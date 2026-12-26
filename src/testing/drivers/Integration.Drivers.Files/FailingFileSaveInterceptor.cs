using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Starlights.Integration.Drivers.Files;

/// <summary>
/// Injects a single metadata-save failure for transport compensation tests.
/// </summary>
public sealed class FailingFileSaveInterceptor : SaveChangesInterceptor
{
    /// <summary>
    /// Gets or sets whether the next save fails.
    /// </summary>
    public bool FailNextSave { get; set; }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (FailNextSave)
        {
            FailNextSave = false;
            throw new DbUpdateException("Simulated metadata persistence failure.");
        }
        return ValueTask.FromResult(result);
    }
}
