using Microsoft.Playwright;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Starlights.Integration.E2E.Tests.Hosting;

internal sealed class E2EHostBuilder(TestContext testContext)
{
    private readonly List<string> _requiredResources = [];
    private string? _endpointResource;
    private string? _hostName;
    private string? _videoFileName;
    private ViewportSize _viewport = new() { Width = 1280, Height = 720 };
    private bool _enableDashboard;
    private E2EApplication? _sharedApplication;
    private IIntegrationHost? _integrationHost;
    private int? _slowMo;

    internal E2EHostBuilder WithLandingApp()
    {
        return WithEndpoint("local-proxy", "landing.dev.localhost").WaitForResource("backend");
    }

    internal E2EHostBuilder WithBuilderApp()
    {
        return WithEndpoint("app-character-builder");
    }

    internal E2EHostBuilder WithApplication(E2EApplication application)
    {
        ArgumentNullException.ThrowIfNull(application);
        _sharedApplication = application;
        return this;
    }

    internal E2EHostBuilder WithIntegrationHost(IIntegrationHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _integrationHost = host;
        return this;
    }

    internal E2EHostBuilder WithDashboard()
    {
        _enableDashboard = true;
        return this;
    }

    internal E2EHostBuilder WithEndpoint(string resourceName, string? hostName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);
        _endpointResource = resourceName;
        _hostName = hostName;
        return this;
    }

    internal E2EHostBuilder WaitForResource(string resourceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceName);
        _requiredResources.Add(resourceName);
        return this;
    }

    internal E2EHostBuilder WithVideo(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        _videoFileName = fileName;
        return this;
    }

    internal E2EHostBuilder WithViewport(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        _viewport = new() { Width = width, Height = height };
        return this;
    }

    internal E2EHostBuilder WithSlowMo(int milliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(milliseconds);
        _slowMo = milliseconds;
        return this;
    }

    internal Task<E2EApplication> BuildApplicationAsync(CancellationToken cancellationToken = default)
    {
        if (_sharedApplication is not null || _integrationHost is not null)
        {
            throw new InvalidOperationException("A shared test host is already supplied.");
        }

        if (_endpointResource is null)
        {
            throw new InvalidOperationException("Select an E2E endpoint with WithEndpoint().");
        }

        return E2EApplication.StartAsync(_endpointResource, _hostName, _requiredResources.ToArray(),
            _enableDashboard, cancellationToken);
    }

    internal async Task<E2EHost> BuildAsync(CancellationToken cancellationToken = default)
    {
        if (_sharedApplication is null && _integrationHost is null && _endpointResource is null)
        {
            throw new InvalidOperationException("Select an E2E endpoint with WithEndpoint().");
        }

        if ((_sharedApplication is not null || _integrationHost is not null)
            && (_endpointResource is not null || _requiredResources.Count > 0 || _enableDashboard))
        {
            throw new InvalidOperationException("Configure the endpoint, readiness and dashboard on the shared host.");
        }

        if (_videoFileName is null)
        {
            throw new InvalidOperationException("Set the E2E recording name with WithVideo().");
        }

        var host = new E2EHost(testContext, _videoFileName, _viewport, _enableDashboard, _slowMo);
        try
        {
            await host.StartAsync(_endpointResource, _hostName, _requiredResources.ToArray(),
                _sharedApplication, _integrationHost, cancellationToken);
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
                throw new AggregateException("E2E host setup and cleanup failed.", setupError, cleanupError);
            }

            throw;
        }
    }
}
