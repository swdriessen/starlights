using System.Data.Common;
using Microsoft.EntityFrameworkCore.Storage;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;

internal sealed class MigrationTransaction(IDbContextTransaction transaction, DbTransaction? owned = null) : IAsyncDisposable
{
    internal Task CommitAsync(CancellationToken cancellationToken)
    {
        return transaction.CommitAsync(cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await transaction.DisposeAsync();
        }
        finally
        {
            if (owned is not null)
            {
                await owned.DisposeAsync();
            }
        }
    }
}
