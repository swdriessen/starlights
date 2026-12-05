using System.Security.Cryptography;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.ContentMigration;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.RuleSets.TEST;

namespace Modules.Characters.Integration.Tests.ContentMigration;

internal sealed class MigrationFixture : IAsyncDisposable
{
    internal readonly Guid Owner = Guid.NewGuid();
    internal readonly Guid Operation = Guid.NewGuid();
    internal readonly CharacterMigrationPair Pair = new("TEST",
        new("neutral-source", "1.0.0", "neutral:character"),
        new("neutral-target", "2.0.0", "neutral:character"), "neutral-policy-v1", 1);
    internal readonly MigrationClock Clock = new();
    internal readonly string DirectoryPath = Path.Combine(AppContext.BaseDirectory, "migration-fixtures", Guid.NewGuid().ToString("N"));
    internal readonly CharacterRulesets Rulesets = new([new TestRuleset()]);
    internal readonly IPersistedCompositionContentValidatorResolver Validators = new Mock<IPersistedCompositionContentValidatorResolver>().Object;
    internal NeutralMigrationPlanner Planner { get; private set; } = null!;
    internal NeutralMigrationPreviewDetailValidator DetailValidator { get; private set; } = null!;
    internal CharacterMigrationDescriptor Descriptor { get; private set; } = null!;
    internal PooledDbContextFactory<CharactersContext> Factory { get; private set; } = null!;
    internal DbContextOptions<CharactersContext> Options { get; private set; } = null!;
    internal Guid CharacterId { get; private set; }
    internal string ConnectionString { get; private set; } = "";
    internal string? OwnedSqlDatabase { get; private set; }
    internal IDataProtectionProvider Protection { get; private set; } = null!;
    internal ServiceProvider KeyServices { get; private set; } = null!;
    private readonly ConcurrentBag<ServiceProvider> _storeServices = [];

    internal static async Task<MigrationFixture> CreateAsync(bool sqlServer, CancellationToken cancellationToken,
        bool migrationUpgrade = false)
    {
        var fixture = new MigrationFixture();
        Directory.CreateDirectory(fixture.DirectoryPath);
        var services = new ServiceCollection();
        services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(fixture.DirectoryPath, "keys")));
        fixture.KeyServices = services.BuildServiceProvider();
        fixture.Protection = fixture.KeyServices.GetRequiredService<IDataProtectionProvider>();
        fixture.Planner = new(fixture.Pair);
        fixture.DetailValidator = new(fixture.Pair);
        fixture.Descriptor = new(fixture.Pair, Artifact("neutral-source"), Artifact("neutral-target"));
        var builder = new DbContextOptionsBuilder<CharactersContext>();
        try
        {
            if (sqlServer)
            {
                var name = "Starlights_US04_r7_" + Guid.NewGuid().ToString("N");
                const string master = "Server=(localdb)\\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=15";
                await using var connection = new SqlConnection(master);
                await connection.OpenAsync(cancellationToken);
                await using var exists = connection.CreateCommand();
                exists.CommandText = "SELECT COUNT(*) FROM sys.databases WHERE name = @name";
                exists.Parameters.AddWithValue("@name", name);
                if (Convert.ToInt32(await exists.ExecuteScalarAsync(cancellationToken)) != 0)
                {
                    throw new InvalidOperationException("Refusing to use an existing database.");
                }
                await using var create = connection.CreateCommand();
                create.CommandText = $"CREATE DATABASE [{name}]; ALTER DATABASE [{name}] SET READ_COMMITTED_SNAPSHOT ON";
                await create.ExecuteNonQueryAsync(cancellationToken);
                fixture.OwnedSqlDatabase = name;
                Console.WriteLine($"Owned SQL database (verified absent before creation): {name}");
                fixture.ConnectionString = master.Replace("Database=master", $"Database={name}", StringComparison.Ordinal);
                builder.UseSqlServer(fixture.ConnectionString);
            }
            else
            {
                fixture.ConnectionString = $"Data Source={Path.Combine(fixture.DirectoryPath, "state.db")};Default Timeout=1;Pooling=False";
                builder.UseSqlite(fixture.ConnectionString);
            }
            fixture.Options = builder.Options;
            fixture.Factory = new(fixture.Options);
            await using (var setup = new CharactersContext(fixture.Options))
            {
                if (migrationUpgrade)
                {
                    await setup.GetService<IMigrator>().MigrateAsync("20261202132642_CharacterEditOperationUnknownPreview", cancellationToken);
                }
                else
                {
                    await setup.Database.EnsureCreatedAsync(cancellationToken);
                }
            }
            var ruleset = new TestRuleset();
            var character = Character.Create(fixture.Owner, "Neutral migration",
                new(ruleset, fixture.Pair.Source, ruleset.Initialize(fixture.Pair.Source)));
            character.InitializeNavigation("concept");
            fixture.CharacterId = character.Id.Value;
            await new CharacterBuildStore(fixture.Factory, fixture.Rulesets, fixture.Validators,
                NullLogger<CharacterBuildStore>.Instance).CreateAsync(character, cancellationToken);
            await using (var setup = new CharactersContext(fixture.Options))
            {
                await setup.Set<CharacterBuildRecord>().ExecuteUpdateAsync(setters => setters
                    .SetProperty(row => row.Sheet, "old-sheet")
                    .SetProperty(row => row.SheetRevision, 0L), cancellationToken);
            }
            return fixture;
        }
        catch
        {
            await fixture.DisposeAsync();
            throw;
        }
    }

    internal CharacterMigrationStore Store(IEnumerable<ICharacterMigrationPlanner>? planners = null,
        IEnumerable<CharacterMigrationDescriptor>? descriptors = null,
        IDataProtectionProvider? protection = null, DbContextOptions<CharactersContext>? options = null,
        CharacterRulesets? rulesets = null, IPersistedCompositionContentValidatorResolver? validators = null,
        IEnumerable<ICharacterMigrationPreviewDetailValidator>? detailValidators = null)
    {
        var services = new ServiceCollection();
        foreach (var validator in detailValidators ?? [DetailValidator])
        {
            services.AddSingleton(validator);
        }
        var provider = services.BuildServiceProvider();
        _storeServices.Add(provider);
        return new(options is null ? Factory : new PooledDbContextFactory<CharactersContext>(options),
            rulesets ?? Rulesets, validators ?? Validators, descriptors ?? [Descriptor], planners ?? [Planner],
            provider, protection ?? Protection, Clock);
    }

    internal async Task<string> PreviewAsync(CancellationToken cancellationToken)
    {
        var preview = await Store().PreviewAsync(CharacterId, Owner, Operation, Pair, cancellationToken);
        return preview.ApprovalToken ?? throw new InvalidOperationException("The neutral fixture did not produce a token.");
    }

    internal ServiceProvider Services(IEnumerable<ICharacterMigrationPreviewDetailValidator> detailValidators)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDbContextFactory<CharactersContext>>(Factory);
        services.AddSingleton(Rulesets);
        services.AddSingleton(Validators);
        services.AddSingleton(Descriptor);
        services.AddSingleton<ICharacterMigrationPlanner>(Planner);
        foreach (var validator in detailValidators)
        {
            services.AddSingleton(validator);
        }
        services.AddSingleton(Protection);
        services.AddSingleton<TimeProvider>(Clock);
        services.AddTransient<CharacterMigrationStore>();
        return services.BuildServiceProvider();
    }

    internal async Task<string> SnapshotAsync(CancellationToken cancellationToken)
    {
        await using var context = new CharactersContext(Options);
        var build = await context.Set<CharacterBuildRecord>().AsNoTracking().Include(row => row.Character)
            .SingleAsync(cancellationToken);
        var operations = await context.Set<CharacterEditOperationRecord>().AsNoTracking().OrderBy(row => row.OperationId)
            .Select(row => new { row.OperationId, row.Revision, row.Fingerprint, row.FingerprintVersion,
                row.OwnerIdAtAcceptance, row.LifecycleState, row.CapabilityPayload, row.CapabilityPayloadDigest }).ToArrayAsync(cancellationToken);
        return JsonSerializer.Serialize(new
        {
            build.PackId, build.PackVersion, build.CharacterElementId, build.Composition, build.Revision,
            build.Status, build.OperationId, build.Failure, build.Sheet, build.SheetRevision, build.NavigationJson,
            build.Character.OwnerId, build.Character.Name, build.Character.RulesetId, Operations = operations
        });
    }

    internal static CharacterMigrationArtifact Artifact(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new(Convert.ToHexString(SHA256.HashData(bytes)), _ => Task.FromResult(bytes.ToArray()));
    }

    public async ValueTask DisposeAsync()
    {
        if (OwnedSqlDatabase is { } name)
        {
            using var ownedPool = new SqlConnection(ConnectionString);
            SqlConnection.ClearPool(ownedPool);
            await using var connection = new SqlConnection(
                "Server=(localdb)\\MSSQLLocalDB;Database=master;Integrated Security=true;TrustServerCertificate=true;Connect Timeout=15");
            await connection.OpenAsync();
            await using var drop = connection.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]";
            await drop.ExecuteNonQueryAsync();
            OwnedSqlDatabase = null;
        }
        // Retain isolated SQLite/key-ring evidence under the assigned worktree.
        if (KeyServices is not null)
        {
            await KeyServices.DisposeAsync();
        }
        foreach (var services in _storeServices)
        {
            await services.DisposeAsync();
        }
    }
}
