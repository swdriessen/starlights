using Aspire.Hosting.Yarp;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.JavaScript;
using Aspire.Hosting.Yarp.Transforms;

if (args is ["--demo-account-terminal"])
{
    return await DemoAccountCommandExtensions.RunTerminalAsync();
}

var verification = args.Contains("--verification", StringComparer.Ordinal);
if (verification && args.Contains("--demo-account-terminal", StringComparer.Ordinal))
{
    Console.Error.WriteLine("The demo account terminal cannot be started in verification mode.");
    return 1;
}

var appHostArgs = args.Where(arg => !string.Equals(arg, "--verification", StringComparison.Ordinal)).ToArray();
var builder = DistributedApplication.CreateBuilder(appHostArgs);
if (verification && !builder.ExecutionContext.IsRunMode)
{
    Console.Error.WriteLine("Verification mode is only available when running the AppHost locally.");
    return 1;
}

var sqlServer = builder.AddSqlServer("sql-server", port: verification ? null : 61070);
if (!verification)
{
    sqlServer.WithLifetime(ContainerLifetime.Persistent)
        .WithDataVolume();
}

var database = sqlServer.AddDatabase("starlights-db", "starlights-db-env");

var application = builder.AddProject<Projects.Starlights_Application>("backend")
    .WithUrls(context => context.Urls.ForEach(url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly))
    .WithScalarCommand()
    .WithScalarUrl()
    .WithReference(database)
    .WaitFor(database);

var files = builder.AddAzureStorage("file-storage")
    .RunAsEmulator(emulator =>
    {
        emulator.WithArgs("--skipApiVersionCheck");
        if (!verification)
        {
            emulator.WithDataVolume();
        }
    })
    .AddBlobs("files");
application.WithReference(files).WaitFor(files);

if (builder.ExecutionContext.IsRunMode)
{
    // Account email always goes to this local inbox, which never forwards it. These environment variables take
    // precedence over any SMTP settings in user secrets.
    var mailpit = builder.AddMailPit("mailpit");
    application.WithReference(mailpit)
        .WaitFor(mailpit)
        .WithEnvironment("Email__Delivery", "Mailpit")
        .WithEnvironment("Identity__Registration__Enabled", "true");

    var migrationResource = builder.AddMigrationsResource("migrations");

    var identity = migrationResource.WithMigrationWorker<Projects.Modules_Identity_MigrationService>("identity-context")
        .WithReference(database)
        .WaitFor(database);

    if (verification)
    {
        var demoPassword = builder.AddParameter("verification-demo-password", secret: true)
            .AsOptional();
        application.WithDemoAccountCommand(builder.Configuration, database.Resource, demoPassword.Resource);
    }
    else
    {
        application.WithDemoAccountCommand(builder.Configuration, database.Resource);
    }

    var fileManagement = migrationResource.WithMigrationWorker<Projects.Modules_FileManagement_MigrationService>("file-management-context")
        .WithReference(database)
        .WithReference(files)
        .WaitForCompletion(identity)
        .WaitFor(files);
    application.WaitForCompletion(fileManagement);

    var characters = migrationResource.WithMigrationWorker<Projects.Modules_Characters_Data_EntityFramework_MigrationService>("characters-context")
        .WithReference(database)
        .WaitForCompletion(identity);

    // wait for the migration services to complete before starting the application
    application.WaitForCompletion(characters);
    application.WaitForCompletion(identity);
}

if (builder.ExecutionContext.IsRunMode)
{
    var frontendWorkspace = builder.AddJavaScriptApp("frontend-workspace", "../../frontend", "build:packages")
        .WithNpm(install: true, installArgs: ["--no-save", "--no-audit", "--no-fund"]);

    var characterBuilder = builder.AddJavaScriptApp("app-character-builder", "../../frontend/apps/builder-app", "dev:prepared")
        .WithNpm(install: false)
        .WithEnvironment("BROWSER", "none")
        .WithHttpEndpoint(env: "PORT")
        .WithUrl("http://starlights.dev.localhost/builder", "Builder through gateway")
        .WithExternalHttpEndpoints()
        .WithReference(application)
        .WaitForCompletion(frontendWorkspace);

    var account = builder.AddJavaScriptApp("app-account", "../../frontend/apps/account-app", "dev")
        .WithNpm(install: false)
        .WithEnvironment("BROWSER", "none")
        .WithHttpEndpoint(env: "PORT")
        .WithUrl("http://starlights.dev.localhost/account", "Account through gateway")
        .WithExternalHttpEndpoints()
        .WaitForCompletion(frontendWorkspace);

    var landingPage = builder.AddJavaScriptApp("app-landing-page", "../../frontend/apps/landing-page", "dev")
        .WithNpm(install: false)
        .WithEnvironment("BROWSER", "none")
        .WithHttpEndpoint(env: "PORT")
        .WithUrl("http://starlights.dev.localhost", "Landing through gateway")
        .WithExternalHttpEndpoints()
        .WithReference(application)
        .WaitForCompletion(frontendWorkspace);

    var showcase = builder.AddJavaScriptApp("app-showcase", "../../frontend/apps/showcase", "dev")
        .WithNpm(install: false)
        .WithEnvironment("BROWSER", "none")
        .WithHttpEndpoint(env: "PORT")
        .WithExternalHttpEndpoints()
        .WithReference(application)
        .WaitFor(application)
        .WaitForCompletion(frontendWorkspace);

    if (!verification)
    {
        landingPage.WithEnvironment("VITE_SHOWCASE_URL", showcase.GetEndpoint("http"));
    }

    var proxy = builder.AddYarp("local-proxy")
        .WithHostPort(verification ? null : 80)
        .WithConfiguration(yarp =>
        {
            yarp.AddRoute("/api/{**catch-all}", application);
            yarp.AddRoute("/account", account).WithTransformPathSet("/account/");
            yarp.AddRoute("/account/{**catch-all}", account);
            yarp.AddRoute("/builder", characterBuilder).WithTransformPathSet("/builder/");
            yarp.AddRoute("/builder/{**catch-all}", characterBuilder);
            yarp.AddRoute("/", landingPage);
            yarp.AddRoute("/{**catch-all:regex(^(?!homebrew(/|$)).*)}", landingPage);
        });

    if (verification)
    {
        application.WithEnvironment("Identity__Links__PublicBaseUrl",
            ReferenceExpression.Create($"{proxy.GetEndpoint("http")}/account"));
    }
    else
    {
        application.WithEnvironment("Identity__Links__PublicBaseUrl", "http://starlights.dev.localhost/account");
    }

    if (!verification)
    {
        builder.AddJavaScriptApp("app-content-manager", "../../frontend/apps/content-manager", "dev")
            .WithNpm(install: false)
            .WithEnvironment("BROWSER", "none")
            .WithHttpEndpoint(env: "PORT")
            .WithExternalHttpEndpoints()
            .WithReference(application)
            .WaitFor(application)
            .WaitForCompletion(frontendWorkspace);
    }
}

if (builder.ExecutionContext.IsRunMode && !verification)
{
    // this section allows access to the frontend from outside the local network using a developer tunnel
    // this does not start the tunnel automatically, the tunnel must be started explicitly
    // when the dev tunnel becomes available, the frontend will start automatically

    var tunnel = builder.AddDevTunnel("dev-tunnel")
        .WithAnonymousAccess()
        .WithExplicitStart();

    var app = builder.AddJavaScriptApp("dev-tunnel-react-builder-app", "../../frontend/apps/builder-app", "dev:prepared")
        .WithNpm(install: false)
        .WithIconName("Cloud", IconVariant.Regular)
        .WithHttpEndpoint(env: "PORT")
        .WithExternalHttpEndpoints()
        .WithReference(application, tunnel)
        .WithParentRelationship(tunnel)
        .WaitFor(application)
        .WaitForCompletion(builder.CreateResourceBuilder<JavaScriptAppResource>("frontend-workspace"));

    tunnel.WithReference(application);
    tunnel.WithReference(app);
}

builder.Build().Run();
return 0;