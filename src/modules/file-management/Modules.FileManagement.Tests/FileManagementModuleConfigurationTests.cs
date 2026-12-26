using AwesomeAssertions;
using Azure.Storage.Blobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Starlights.Modules.FileManagement;
using Starlights.Modules.FileManagement.Data;

namespace Modules.FileManagement.Tests;

[TestClass]
public sealed class FileManagementModuleConfigurationTests
{
    [TestMethod]
    public void FileStorage_RequiresDatabaseConnection()
    {
        // arrange
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.AddFileManagementModule();
        using var host = builder.Build();
        using var scope = host.Services.CreateScope();

        // act
        Action resolve = () => scope.ServiceProvider.GetRequiredService<FileManagementContext>();

        // assert
        resolve.Should().Throw<InvalidOperationException>().WithMessage("*FileManagement*starlights-db*");
    }

    [TestMethod]
    public void FileStorage_RequiresBlobConnection()
    {
        // arrange
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.AddFileManagementModule();
        using var host = builder.Build();

        // act
        Action resolve = () => host.Services.GetRequiredService<BlobContainerClient>();

        // assert
        resolve.Should().Throw<InvalidOperationException>().WithMessage("*FileManagement*files*");
    }
}
