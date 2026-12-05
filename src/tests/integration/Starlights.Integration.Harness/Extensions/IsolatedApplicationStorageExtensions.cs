using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.FileManagement.Data;
using Starlights.Modules.Identity.Data;

namespace Starlights.Integration.Extensions;

/// <summary>
/// Configures isolated application storage for integration hosts.
/// </summary>
public static class IsolatedApplicationStorageExtensions
{
    /// <summary>
    /// Initializes and configures test-owned application storage before host startup.
    /// Calls using the same directory must initialize sequentially.
    /// </summary>
    public static async Task<IntegrationHostBuilder> WithIsolatedApplicationStorageAsync(
        this IntegrationHostBuilder builder,
        string directory,
        CancellationToken cancellationToken,
        string? sqlCharactersConnectionString = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        cancellationToken.ThrowIfCancellationRequested();
        directory = Path.GetFullPath(directory);
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"The test storage directory does not exist: {directory}");
        }

        string SqliteConnection(string fileName)
        {
            return new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(directory, fileName),
                Pooling = false
            }.ToString();
        }

        var identityConnection = SqliteConnection("identity.db");
        var characterConnection = SqliteConnection("characters.db");
        var fileConnection = SqliteConnection("files.db");

        await using (var identity = new IdentityContext(
            new DbContextOptionsBuilder<IdentityContext>().UseSqlite(identityConnection).Options))
        {
            await identity.Database.EnsureCreatedAsync(cancellationToken);
        }

        var charactersOptions = new DbContextOptionsBuilder<CharactersContext>();
        if (string.IsNullOrWhiteSpace(sqlCharactersConnectionString))
        {
            charactersOptions.UseSqlite(characterConnection);
        }
        else
        {
            charactersOptions.UseSqlServer(sqlCharactersConnectionString);
        }

        await using (var characters = new CharactersContext(charactersOptions.Options))
        {
            if (string.IsNullOrWhiteSpace(sqlCharactersConnectionString))
            {
                await characters.Database.EnsureCreatedAsync(cancellationToken);
            }
            else
            {
                await characters.Database.MigrateAsync(cancellationToken);
            }
        }

        await using (var files = new FileManagementContext(
            new DbContextOptionsBuilder<FileManagementContext>().UseSqlite(fileConnection).Options))
        {
            await files.Database.EnsureCreatedAsync(cancellationToken);
        }

        return builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<CharactersContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<CharactersContext>>();
            services.AddDbContextFactory<CharactersContext>((provider, options) =>
            {
                if (string.IsNullOrWhiteSpace(sqlCharactersConnectionString))
                {
                    options.UseSqlite(characterConnection);
                }
                else
                {
                    options.UseSqlServer(sqlCharactersConnectionString);
                }

                options.AddInterceptors(provider.GetRequiredService<CharacterOwnershipInterceptor>());
            });
            services.RemoveAll<DbContextOptions<IdentityContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<IdentityContext>>();
            services.AddDbContext<IdentityContext>(options => options.UseSqlite(identityConnection));
            services.RemoveAll<DbContextOptions<FileManagementContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<FileManagementContext>>();
            services.AddDbContext<FileManagementContext>(options => options.UseSqlite(fileConnection));
        });
    }
}
