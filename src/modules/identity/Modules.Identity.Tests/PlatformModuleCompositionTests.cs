using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Starlights.Application;
using Starlights.Modules.Characters.Endpoints;
using Starlights.Modules.FileManagement;
using Starlights.Modules.Identity;
using Starlights.Platform.Hosting;

namespace Modules.Identity.Tests;

[TestClass]
public sealed class PlatformModuleCompositionTests
{
    [TestMethod]
    [DataRow("identity")]
    [DataRow("files")]
    [DataRow("characters")]
    public void DirectRegistration_RejectsDuplicates(string module)
    {
        // arrange
        var builder = WebApplication.CreateBuilder();
        RegisterDirect(builder, module);

        // act
        Action repeat = () => RegisterDirect(builder, module);

        // assert
        repeat.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow("identity", false)]
    [DataRow("identity", true)]
    [DataRow("files", false)]
    [DataRow("files", true)]
    [DataRow("characters", false)]
    [DataRow("characters", true)]
    public void DirectAndPlatformRegistrations_RejectDuplicates(string module, bool platformFirst)
    {
        // arrange
        var builder = WebApplication.CreateBuilder();

        // act
        Action direct = () => RegisterDirect(builder, module);
        Action platform = () => builder.AddStarlightsPlatform(options =>
        {
            options.IsDiscoveryEnabled = false;
            Select(options, module);
        });
        if (platformFirst)
        {
            platform();
        }
        else
        {
            direct();
        }

        // assert
        (platformFirst ? direct : platform).Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow("identity", false)]
    [DataRow("identity", true)]
    [DataRow("files", false)]
    [DataRow("files", true)]
    [DataRow("characters", false)]
    [DataRow("characters", true)]
    public async Task DirectAndPlatformMappings_RejectDuplicates(string module, bool platformFirst)
    {
        // arrange
        var builder = WebApplication.CreateBuilder();
        RegisterDirect(builder, module);
        await using var app = builder.Build();
        var component = Component(module);
        Action direct = () => MapDirect(app, module);
        Action platform = () => component.UseComponent(app);
        if (platformFirst)
        {
            platform();
        }
        else
        {
            direct();
        }

        // act
        var repeat = platformFirst ? direct : platform;

        // assert
        repeat.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    [DataRow("identity")]
    [DataRow("files")]
    [DataRow("characters")]
    public void PlatformMappings_RejectNonWebHosts(string module)
    {
        // arrange
        using var host = Host.CreateApplicationBuilder().Build();
        var component = Component(module);

        // act
        Action use = () => component.UseComponent(host);

        // assert
        use.Should().Throw<InvalidOperationException>();
    }

    [TestMethod]
    public async Task AccountCommand_HandlesInvalidArgumentsWithoutWebModuleStartup()
    {
        // act
        var result = await Program.Main(["accounts"]);

        // assert
        result.Should().Be(1);
    }

    private static void RegisterDirect(WebApplicationBuilder builder, string module)
    {
        switch (module)
        {
            case "identity":
                builder.AddIdentityModule();
                break;
            case "files":
                builder.AddFileManagementModule();
                break;
            case "characters":
                builder.Services.AddCharacterWorkflows();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(module));
        }
    }

    private static void Select(PlatformBuilderOptions options, string module)
    {
        switch (module)
        {
            case "identity":
                options.AddComponent<IdentityPlatformComponent>();
                break;
            case "files":
                options.AddComponent<FileManagementPlatformComponent>();
                break;
            case "characters":
                options.AddComponent<CharacterPlatformComponent>();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(module));
        }
    }

    private static void MapDirect(WebApplication app, string module)
    {
        switch (module)
        {
            case "identity":
                app.UseIdentityApiProtection();
                app.MapIdentity();
                break;
            case "files":
                app.MapFileManagement();
                break;
            case "characters":
                app.MapCharacters();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(module));
        }
    }

    private static IPlatformApplicationComponent Component(string module)
    {
        return module switch
        {
            "identity" => new IdentityPlatformComponent(),
            "files" => new FileManagementPlatformComponent(),
            "characters" => new CharacterPlatformComponent(),
            _ => throw new ArgumentOutOfRangeException(nameof(module))
        };
    }
}
