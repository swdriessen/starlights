using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace Starlights.Integration.E2E.Tests.Hosting;

internal sealed class E2EApplication : IAsyncDisposable
{
    private readonly Stack<Func<ValueTask>> _cleanupActions = new();
    private Uri? _address;
    private Uri? _dashboardAddress;
    private DistributedApplication? _application;

    internal Uri Address => _address ?? throw new InvalidOperationException("The E2E endpoint is not initialized.");

    internal Uri DashboardAddress => _dashboardAddress
        ?? throw new InvalidOperationException("Enable the Aspire dashboard with WithDashboard().");

    internal Uri GetEndpoint(string resourceName)
    {
        return (_application ?? throw new InvalidOperationException("The E2E application is not started."))
            .GetEndpoint(resourceName, "http");
    }

    internal static async Task<E2EApplication> StartAsync(string endpointResource, string? hostName,
        IReadOnlyList<string> requiredResources, bool enableDashboard, CancellationToken cancellationToken)
    {
        var host = new E2EApplication();
        try
        {
            await host.StartCoreAsync(endpointResource, hostName, requiredResources, enableDashboard, cancellationToken);
            return host;
        }
        catch (Exception setupError)
        {
            try
            {
                await host.DisposeAsync();
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException("E2E application setup and cleanup failed.", setupError, cleanupError);
            }

            throw;
        }
    }

    private async Task StartCoreAsync(string endpointResource, string? hostName,
        IReadOnlyList<string> requiredResources, bool enableDashboard, CancellationToken cancellationToken)
    {
        var options = new DistributedApplicationTestingBuilderOptions { EnableDashboard = enableDashboard };
        var builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.Starlights_AppHost>(options, ["--verification"], cancellationToken);
        _cleanupActions.Push(builder.DisposeAsync);
        if (enableDashboard)
        {
            // Testing defaults disable the parameter editor and interactive resource commands.
            builder.Configuration["ASPIRE_INTERACTIVITY_ENABLED"] = "true";
        }

        var application = await builder.BuildAsync(cancellationToken);
        _cleanupActions.Push(application.DisposeAsync);
        await application.StartAsync(cancellationToken);
        _application = application;
        foreach (var resource in requiredResources)
        {
            await application.ResourceNotifications.WaitForResourceHealthyAsync(resource, cancellationToken);
        }

        await application.ResourceNotifications.WaitForResourceHealthyAsync(endpointResource, cancellationToken);
        var address = application.GetEndpoint(endpointResource, "http");
        _address = hostName is null ? address : new UriBuilder(address) { Host = hostName }.Uri;
        if (enableDashboard)
        {
            _dashboardAddress = await application.GetDashboardUrlAsync(cancellationToken);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        List<Exception> errors = [];
        while (_cleanupActions.TryPop(out var cleanup))
        {
            try
            {
                await cleanup();
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        if (errors.Count > 0)
        {
            throw new AggregateException("E2E application cleanup failed.", errors);
        }
    }
}
