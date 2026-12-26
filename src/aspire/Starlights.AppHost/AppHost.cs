using Starlights.AppHost.Extensions;

var integrationContext = new IntegrationContext(args);
var builder = DistributedApplication.CreateBuilder(integrationContext.SanitizeArgs());

if (integrationContext.IsIntegrationMode && !builder.ExecutionContext.IsRunMode)
{
    Console.Error.WriteLine("Integration mode is only available when running the AppHost locally.");
    return 1;
}

var admin = builder.AddParameter("admin-password", secret: true);
admin.WithTags(["parameters"]);

// configure the SQL server
var sqlServer = builder.AddSqlServer("sql-server", port: integrationContext.IsIntegrationMode ? null : 61070)
    .ConfigureWhen(integrationContext.IsNormalMode, server =>
    {
        // in integration mode, we don't persist the database
        server.WithLifetime(ContainerLifetime.Persistent)
            .WithDataVolume();
    })
    .WithTags(["persistence"]);

var database = sqlServer.AddDatabase("starlights-db", "starlights-db-env")
                        .WithTags(["persistence"]);

// configure the file storage
var files = builder.AddAzureStorage("file-storage")
    .RunAsEmulator(emulator =>
    {
        emulator.WithArgs("--skipApiVersionCheck");
        emulator.ConfigureWhen(integrationContext.IsNormalMode, em => em.WithDataVolume());
    })
    .AddBlobs("files")
    .WithTags(["persistence"]);

// configure the API backend
var application = builder.AddDotnetProject("backend", @"../../apps/Starlights.Application")
    .WithUrls(context => context.Urls.ForEach(url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly))
    .WithScalarCommand()
    .WithScalarUrl()
    .WithReference(database)
    .WaitFor(database)
    .WithReference(files)
    .WaitFor(files)
    .WithTags(["api"]);

// configure local SMTP for development
if (builder.ExecutionContext.IsRunMode)
{
    // Account email always goes to this local inbox, which never forwards it. These environment variables take
    // precedence over any SMTP settings in user secrets.
    var mailpit = builder.AddMailPit("mailpit");
    application.WithReference(mailpit)
        .WaitFor(mailpit)
        .WithEnvironment("Email__Delivery", "Mailpit")
        .WithEnvironment("Identity__Registration__Enabled", "true");
}

// local development configuration
if (builder.ExecutionContext.IsRunMode)
{
    var migrationResource = builder.AddMigrationsResource("migrations");

    var identity = migrationResource.WithMigrationWorker("identity-context", "../../modules/identity/Modules.Identity.MigrationService/Modules.Identity.MigrationService.csproj")
        .WithReference(database)
        .WaitFor(database);

    var fileManagement = migrationResource.WithMigrationWorker("file-management-context", "../../modules/file-management/Modules.FileManagement.MigrationService/Modules.FileManagement.MigrationService.csproj")
        .WithReference(database)
        .WithReference(files)
        .WaitForCompletion(identity)
        .WaitFor(files);

    var characters = migrationResource.WithMigrationWorker("characters-context", "../../modules/characters/Modules.Characters.Data.EntityFramework.MigrationService/Modules.Characters.Data.EntityFramework.MigrationService.csproj")
        .WithReference(database)
        .WaitForCompletion(identity);

    // wait for the migration services to complete before starting the application
    application.WaitForCompletion(fileManagement);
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

    if (!integrationContext.IsIntegrationMode)
    {
        landingPage.WithEnvironment("VITE_SHOWCASE_URL", showcase.GetEndpoint("http"));
    }

    var proxy = builder.AddYarp("local-proxy")
        .WithHostPort(integrationContext.IsIntegrationMode ? null : 80)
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

    if (integrationContext.IsIntegrationMode)
    {
        application.WithEnvironment("Identity__Links__PublicBaseUrl",
            ReferenceExpression.Create($"{proxy.GetEndpoint("http")}/account"));
    }
    else
    {
        application.WithEnvironment("Identity__Links__PublicBaseUrl", "http://starlights.dev.localhost/account");
    }

    if (!integrationContext.IsIntegrationMode)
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

if (builder.ExecutionContext.IsRunMode && !integrationContext.IsIntegrationMode)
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

