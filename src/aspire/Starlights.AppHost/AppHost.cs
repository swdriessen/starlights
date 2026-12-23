using Aspire.Hosting.Yarp;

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
    var characterBuilder = builder.AddJavaScriptApp("app-character-builder", "../../frontend/apps/builder-app", "dev")
        .WithEnvironment("BROWSER", "none")
        .WithHttpEndpoint(env: "PORT")
        .WithUrl("http://builder.dev.localhost", "builder.dev.localhost")
        .WithExternalHttpEndpoints()
        .WithReference(application)
        .WaitFor(application);

    var landingPage = builder.AddJavaScriptApp("app-landing-page", "../../frontend/apps/landing-page", "dev")
        .WithEnvironment("BROWSER", "none")
        .WithHttpEndpoint(env: "PORT")
        .WithUrl("http://landing.dev.localhost", "landing.dev.localhost")
        .WithExternalHttpEndpoints()
        .WithReference(application)
        .WaitFor(application);

    var showcase = builder.AddJavaScriptApp("app-showcase", "../../frontend/apps/showcase", "dev")
        .WithEnvironment("BROWSER", "none")
        .WithHttpEndpoint(env: "PORT")
        .WithExternalHttpEndpoints()
        .WithReference(application)
        .WaitFor(application);

    if (verification)
    {
        landingPage.WithEnvironment("VITE_CHARACTER_BUILDER_URL", characterBuilder.GetEndpoint("http"))
            .WithNpm(install: false);
        showcase.WithNpm(install: false);
        application.WithEnvironment("Identity__Links__PublicBaseUrl", characterBuilder.GetEndpoint("http"));
    }
    else
    {
        landingPage.WithEnvironment("VITE_CHARACTER_BUILDER_URL", "http://builder.dev.localhost")
            .WithEnvironment("VITE_SHOWCASE_URL", showcase.GetEndpoint("http"));
        application.WithEnvironment("Identity__Links__PublicBaseUrl", "http://builder.dev.localhost");
    }

    builder.AddYarp("local-proxy")
        .WithHostPort(verification ? null : 80)
        .WithConfiguration(yarp =>
        {
            yarp.AddRoute(landingPage)
                .WithMatchHosts("landing.dev.localhost");

            yarp.AddRoute(characterBuilder)
                .WithMatchHosts("builder.dev.localhost");
        })
        .WaitFor(landingPage)
        .WaitFor(characterBuilder);

    if (verification)
    {
        characterBuilder.WithNpm(install: false);
    }
    else
    {
        builder.AddJavaScriptApp("app-content-manager", "../../frontend/apps/content-manager", "dev")
            .WithEnvironment("BROWSER", "none")
            .WithHttpEndpoint(env: "PORT")
            .WithExternalHttpEndpoints()
            .WithReference(application)
            .WaitFor(application);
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

    var app = builder.AddJavaScriptApp("dev-tunnel-react-builder-app", "../../frontend/apps/builder-app", "dev")
        .WithIconName("Cloud", IconVariant.Regular)
        .WithHttpEndpoint(env: "PORT")
        .WithExternalHttpEndpoints()
        .WithReference(application, tunnel)
        .WithParentRelationship(tunnel)
        .WaitFor(application);

    tunnel.WithReference(application);
    tunnel.WithReference(app);
}

builder.Build().Run();
return 0;