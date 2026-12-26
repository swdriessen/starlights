using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Starlights.Integration.Drivers.Files;

/// <summary>
/// Injects a single metadata-delete failure for transport retry tests.
/// </summary>
public sealed class FailingFileDeleteInterceptor : DbCommandInterceptor
{
    /// <summary>
    /// Gets or sets whether the next delete fails.
    /// </summary>
    public bool FailNextDelete { get; set; }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (FailNextDelete && command.CommandText.StartsWith("DELETE FROM", StringComparison.Ordinal))
        {
            FailNextDelete = false;
            throw new DbUpdateException("Simulated metadata deletion failure.");
        }
        return ValueTask.FromResult(result);
    }
}
