using Aspire.Hosting.Dotnet;

#pragma warning disable IDE0130 // Namespace does not match folder structure
namespace Aspire.Hosting;
#pragma warning restore IDE0130 // Namespace does not match folder structure

public static class MigrationsResourceExtensions
{
    /// <summary>
    /// Adds a migrations resource to the distributed application builder.
    /// </summary>
    public static IResourceBuilder<MigrationsResource> AddMigrationsResource(this IDistributedApplicationBuilder builder, string name)
    {
        var resource = new MigrationsResource(name);
        var resourceBuilder = builder.AddResource(resource);

        return resourceBuilder;
    }

    /// <summary>
    /// Adds a migration worker project to the migrations resource.
    /// </summary>
    public static IResourceBuilder<DotnetProjectResource> WithMigrationWorker(
        this IResourceBuilder<MigrationsResource> migrationBuilder,
        string name,
        string projectPath)
    {
        var projectBuilder = migrationBuilder.ApplicationBuilder.AddDotnetProject(name, projectPath)
            .WithParentRelationship(migrationBuilder.Resource);

        return projectBuilder;
    }
}
