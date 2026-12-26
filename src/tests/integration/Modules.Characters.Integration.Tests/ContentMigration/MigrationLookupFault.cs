using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Modules.Characters.Integration.Tests.ContentMigration;

internal sealed class MigrationLookupFault(Func<bool> enabled) : DbCommandInterceptor
{
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (enabled() && command.CommandText.Contains("character_edit_operations", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Injected receipt lookup outage.");
        }
        return ValueTask.FromResult(result);
    }
}
