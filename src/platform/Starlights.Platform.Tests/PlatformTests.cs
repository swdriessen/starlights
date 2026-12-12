using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Starlights.Platform.Hosting;
using Starlights.Platform.Tests.Helpers;

namespace Starlights.Platform.Tests;

[TestClass]
public sealed class PlatformTests
{
    private readonly Mock<IEmptyVerificationService> _mockService = new();

    [TestMethod]
    public void AddStarlightsPlatform()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();

        // Act
        builder.AddStarlightsPlatform();

        // Assert
        var app = builder.Build();
        var emptyModule = app.Services.GetService<EmptyModule>();
        emptyModule.Should().NotBeNull();
    }

    [TestMethod]
    public void AddStarlightsPlatform_DisableModuleDiscovery()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();

        // Act
        builder.AddStarlightsPlatform(options => options.IsDiscoveryEnabled = false);

        // Assert
        var app = builder.Build();
        var emptyModule = app.Services.GetService<EmptyModule>();
        emptyModule.Should().BeNull();
    }

    [TestMethod]
    public void AddStarlightsPlatform_ShouldConfigurePlatformModule()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();

        // Act
        builder.AddStarlightsPlatform();

        // Assert
        var app = builder.Build();
        var emptyService = app.Services.GetService<EmptyModule.EmptyService>();
        emptyService.Should().NotBeNull("the empty service should be registered by the empty module");
    }

    [TestMethod]
    public void AddStarlightsPlatform_ShouldInvokePlatformServicesExtension()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(_mockService.Object);

        // Act
        builder.AddStarlightsPlatform();

        // Assert
        _mockService.Verify(mock => mock.TestConfigureServices(It.IsAny<EmptyServiceExtension>()),
            Times.Exactly(3), $"the {nameof(EmptyServiceExtension)} should be invoked during platform initialization");
    }

    [TestMethod]
    public void AddStarlightsPlatform_ShouldInvokePlatformApplicationExtension()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(_mockService.Object);
        builder.AddStarlightsPlatform();
        var app = builder.Build();

        // Act
        app.UseStarlightsPlatform();

        // Assert
        _mockService.Verify(mock => mock.TestConfigureApplication(It.IsAny<EmptyApplicationExtension>()),
            Times.Exactly(3), $"the {nameof(EmptyApplicationExtension)} should be invoked during platform initialization");
    }

    [TestMethod]
    public void AddStarlightsPlatform_ShouldInvokePlatformServicesExtensionInOrder()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(_mockService.Object);

        // Act
        builder.AddStarlightsPlatform();

        // Assert
        _mockService.Invocations.Select(i => i.Arguments[0].GetType().Name)
            .Should().ContainInOrder(nameof(BeforeEmptyServiceExtension), nameof(EmptyServiceExtension), nameof(AfterEmptyServiceExtension));
    }

    [TestMethod]
    public void AddStarlightsPlatform_ShouldInvokePlatformApplicationExtensionInOrder()
    {
        // Arrange
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddSingleton(_mockService.Object);
        builder.AddStarlightsPlatform();
        var app = builder.Build();

        // Act
        app.UseStarlightsPlatform();

        // Assert
        _mockService.Invocations.Select(i => i.Arguments[0].GetType().Name)
            .Should().ContainInOrder(nameof(BeforeEmptyApplicationExtension), nameof(EmptyApplicationExtension), nameof(AfterEmptyApplicationExtension));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ExplicitComponents_ActivateOnlySelectedComponentsInBothPhases(bool discovery)
    {
        // arrange
        var builder = Host.CreateApplicationBuilder();
        var applications = new List<string>();
        builder.Services.AddSingleton(applications);

        // act
        builder.AddStarlightsPlatform(options =>
        {
            options.IsDiscoveryEnabled = discovery;
            options.AdditionalAssemblies.Add(typeof(SelectedComponent).Assembly);
            options.AddComponent<SelectedComponent>();
        });
        using var host = builder.Build();
        host.UseStarlightsPlatform(options => options.IsDiscoveryEnabled = discovery);

        // assert
        host.Services.GetServices<SelectedService>().Should().ContainSingle();
        host.Services.GetServices<UnselectedService>().Should().BeEmpty();
        applications.Should().Equal("selected");
        Action repeat = () => host.UseStarlightsPlatform(options => options.IsDiscoveryEnabled = discovery);
        repeat.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public void ExplicitComponents_RejectDuplicateSelection()
    {
        // arrange
        var builder = Host.CreateApplicationBuilder();

        // act
        Action configure = () => builder.AddStarlightsPlatform(options =>
        {
            options.AddComponent<SelectedComponent>();
            options.AddComponent<SelectedComponent>();
        });

        // assert
        configure.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void AddStarlightsPlatform_RejectsRepeatedInitialization(bool firstSelectsComponent, bool secondSelectsComponent)
    {
        // arrange
        var builder = Host.CreateApplicationBuilder();
        builder.AddStarlightsPlatform(options =>
        {
            if (firstSelectsComponent)
            {
                options.AddComponent<SelectedComponent>();
            }
        });

        // act
        Action repeat = () => builder.AddStarlightsPlatform(options =>
        {
            if (secondSelectsComponent)
            {
                options.AddComponent<SelectedComponent>();
            }
        });

        // assert
        repeat.Should().Throw<InvalidOperationException>();
    }

    public sealed class SelectedComponent : IExplicitPlatformComponent
    {
        public int RegistrationOrder => 500;

        public void ConfigureServices(IHostApplicationBuilder builder)
        {
            builder.Services.AddSingleton(new SelectedService());
        }

        public void UseComponent(IHost host)
        {
            host.Services.GetRequiredService<List<string>>().Add("selected");
        }
    }

    public sealed class UnselectedComponent : IExplicitPlatformComponent
    {
        public int RegistrationOrder => 500;

        public void ConfigureServices(IHostApplicationBuilder builder)
        {
            builder.Services.AddSingleton(new UnselectedService());
        }

        public void UseComponent(IHost host)
        {
            host.Services.GetRequiredService<List<string>>().Add("unselected");
        }
    }

    private sealed class SelectedService;

    private sealed class UnselectedService;
}
