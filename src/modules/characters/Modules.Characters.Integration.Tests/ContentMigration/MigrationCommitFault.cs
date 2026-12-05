using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Modules.Characters.Integration.Tests.ContentMigration;

internal sealed class MigrationCommitFault : DbTransactionInterceptor
{
    internal bool FailBeforeCommit { get; init; }
    internal bool FailAfterCommit { get; init; }
    internal bool Committed { get; private set; }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (FailBeforeCommit)
        {
            throw new InvalidOperationException("Injected uncertain commit response before commit.");
        }
        return ValueTask.FromResult(result);
    }

    public override Task TransactionCommittedAsync(DbTransaction transaction,
        TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Committed = true;
        if (FailAfterCommit)
        {
            throw new InvalidOperationException("Injected lost response after commit.");
        }
        return Task.CompletedTask;
    }
}
