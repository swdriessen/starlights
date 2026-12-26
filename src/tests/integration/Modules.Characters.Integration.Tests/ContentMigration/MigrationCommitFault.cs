using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Modules.Characters.Integration.Tests.ContentMigration;

internal sealed class MigrationCommitFault : DbTransactionInterceptor
{
    internal bool FailBeforeCommit { get; init; }
    internal bool FailAfterCommit { get; init; }
    internal bool Committed { get; private set; }
    internal Func<CancellationToken, Task>? BeforeCommit { get; init; }

    public override async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (FailBeforeCommit)
        {
            throw new InvalidOperationException("Injected uncertain commit response before commit.");
        }
        if (BeforeCommit is not null)
        {
            await BeforeCommit(cancellationToken);
        }
        return result;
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
