using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Starlights.Modules.Identity;
using Starlights.Modules.Identity.Data;

namespace Modules.Identity.Tests;

[TestClass]
public sealed class IdentityModuleConfigurationTests
{
    [TestMethod]
    public void IdentityStorage_RequiresDatabaseConnection()
    {
        // arrange
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.AddIdentityModule();
        using var host = builder.Build();
        using var scope = host.Services.CreateScope();

        // act
        Action resolve = () => scope.ServiceProvider.GetRequiredService<IdentityContext>();

        // assert
        resolve.Should().Throw<InvalidOperationException>().WithMessage("*Identity*starlights-db*");
    }
}
