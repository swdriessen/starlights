using Microsoft.EntityFrameworkCore;
using Starlights.Platform.Components.Data.EntityFramework;
using Starlights.Platform.Data;
using Starlights.Modules.Characters.Data.EntityFramework.Building;
using Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;
using Starlights.Modules.Characters.Domain.Classes;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Modules.Characters.Data.EntityFramework;

public class CharactersContext : DbContext, IPersistenceContext
{
    public CharactersContext(DbContextOptions<CharactersContext> options)
       : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("characters");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CharactersContext).Assembly);

        // create extension method for this...
        modelBuilder.ApplyConfiguration(new EventMessageTypeConfiguration());
        modelBuilder.Entity<EventMessage>().ToTable("event_messages");
    }

    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        return SaveChangesAsync(acceptAllChangesOnSuccess, CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <inheritdoc />
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        bool IsWholeCharacterDeleted(CharacterId id)
        {
            return ChangeTracker.Entries<Character>().Any(character =>
                character.State == EntityState.Deleted && character.Entity.Id == id);
        }

        foreach (var entry in ChangeTracker.Entries<CharacterEditOperationRecord>())
        {
            if (entry.State == EntityState.Added && entry.Entity.RetainedAsEvidence
                || entry.State == EntityState.Modified
                    && !entry.OriginalValues.GetValue<bool>(nameof(CharacterEditOperationRecord.RetainedAsEvidence))
                    && entry.Entity.RetainedAsEvidence)
            {
                throw new InvalidOperationException("Only a validated confirmation can retain operation evidence.");
            }
            if (entry.State == EntityState.Deleted
                && entry.OriginalValues.GetValue<bool>(nameof(CharacterEditOperationRecord.RetainedAsEvidence))
                && !IsWholeCharacterDeleted(entry.Entity.CharacterId))
            {
                throw new InvalidOperationException("Referenced operation evidence is retained for the Character's lifetime.");
            }
            if (entry.State == EntityState.Modified
                && entry.OriginalValues.GetValue<bool>(nameof(CharacterEditOperationRecord.RetainedAsEvidence))
                && entry.Properties.Any(property => property.IsModified && property.Metadata.Name is not
                    (nameof(CharacterEditOperationRecord.Status) or nameof(CharacterEditOperationRecord.Sheet)
                        or nameof(CharacterEditOperationRecord.Failure))))
            {
                throw new InvalidOperationException("Referenced operation evidence is immutable.");
            }
        }
        foreach (var build in ChangeTracker.Entries<CharacterBuildRecord>()
            .Where(entry => entry.State == EntityState.Deleted && !IsWholeCharacterDeleted(entry.Entity.CharacterId)))
        {
            if (await Set<CharacterEditOperationRecord>().AnyAsync(operation =>
                operation.CharacterId == build.Entity.CharacterId && operation.RetainedAsEvidence, cancellationToken))
            {
                throw new InvalidOperationException("A build with retained operation evidence cannot be deleted independently.");
            }
        }
        foreach (var entry in ChangeTracker.Entries<CharacterEditOperationRecord>()
            .Where(entry => entry.State == EntityState.Deleted
                && entry.OriginalValues.GetValue<int>(nameof(CharacterEditOperationRecord.FingerprintVersion)) == 3))
        {
            if (!ChangeTracker.Entries<Character>().Any(character =>
                character.State == EntityState.Deleted && character.Entity.Id == entry.Entity.CharacterId))
            {
                throw new InvalidOperationException("Migration receipts are retained for the Character's lifetime.");
            }
        }
        foreach (var entry in ChangeTracker.Entries<CharacterEditOperationRecord>()
            .Where(entry => entry.State == EntityState.Modified && entry.OriginalValues.GetValue<int>(nameof(CharacterEditOperationRecord.FingerprintVersion)) == 3))
        {
            if (entry.Properties.Any(property => property.IsModified && property.Metadata.Name is not
                (nameof(CharacterEditOperationRecord.Status) or nameof(CharacterEditOperationRecord.Sheet)
                    or nameof(CharacterEditOperationRecord.Failure))))
            {
                throw new InvalidOperationException("Accepted migration provenance and outcome are immutable.");
            }
        }
        var parents = ChangeTracker.Entries<ClassComponent>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified)
            .Select(entry => entry.Entity.ParentCharacter.Value).Distinct().Order().ToArray();
        if (parents.Length == 0 || !Database.IsRelational())
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        var ownsTransaction = Database.CurrentTransaction is null;
        await using var ownedTransaction = ownsTransaction
            ? await MigrationLocks.BeginAsync(this, cancellationToken) : null;
        foreach (var parent in parents)
        {
            await MigrationLocks.LockCharacterAsync(this, parent, cancellationToken);
            if (await Set<CharacterEditOperationRecord>().AnyAsync(record =>
                record.CharacterId == new CharacterId(parent) && record.FingerprintVersion == 3, cancellationToken))
            {
                throw new InvalidOperationException("A migrated Character cannot acquire legacy class authority.");
            }
        }
        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (ownedTransaction is not null)
        {
            await ownedTransaction.CommitAsync(cancellationToken);
        }
        return saved;
    }
}
