using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Starlights.Modules.Characters.Domain.Characters;

namespace Starlights.Integration.Harness.Tests;

internal sealed class CharacterCreationCommitFailure : SaveChangesInterceptor
{
    /// <summary>
    /// Gets the identity whose creation was rejected before committing.
    /// </summary>
    public Guid AttemptedCharacterId { get; private set; }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        var context = eventData.Context ?? throw new InvalidOperationException("The failing commit requires its context.");
        var creation = context.ChangeTracker.Entries<Character>().SingleOrDefault(entry => entry.State == EntityState.Added);
        if (creation is null)
        {
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
        AttemptedCharacterId = creation.Entity.Id.Value;
        throw new IOException("Simulated Character creation commit failure.");
    }
}
