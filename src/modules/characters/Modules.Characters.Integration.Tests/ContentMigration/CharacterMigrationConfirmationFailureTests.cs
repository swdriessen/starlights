using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Data.EntityFramework.Building;

namespace Modules.Characters.Integration.Tests.ContentMigration;

[TestClass]
public sealed class CharacterMigrationConfirmationFailureTests(TestContext testContext)
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task SameOperationTimeoutBeforeSerialization_IsUnknownUntilCompetingCommit_ThenExactReplay(bool sqlServer)
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(sqlServer, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var barrier = new MigrationCommitFault
        {
            BeforeCommit = async cancellationToken =>
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(cancellationToken);
            }
        };
        var firstOptions = new DbContextOptionsBuilder<CharactersContext>(fixture.Options).AddInterceptors(barrier).Options;
        var first = Task.Run(() => fixture.Store(options: firstOptions).ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken), testContext.CancellationToken);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), testContext.CancellationToken);
            await using var timedConnection = sqlServer ? new SqlConnection(fixture.ConnectionString) : null;
            var options = fixture.Options;
            if (timedConnection is not null)
            {
                await timedConnection.OpenAsync(testContext.CancellationToken);
                await using var settings = timedConnection.CreateCommand();
                // Real SQL Server lock timeout, including the adapter's direct Character lock command.
                settings.CommandText = "SET LOCK_TIMEOUT 1000";
                await settings.ExecuteNonQueryAsync(testContext.CancellationToken);
                options = new DbContextOptionsBuilder<CharactersContext>()
                    .UseSqlServer(timedConnection).Options;
            }

            // act - A has updated the build and inserted an uncommitted receipt.
            // B times out while A still owns the Character serialization lock.
            Func<Task> second = () => fixture.Store(options: options).ConfirmAsync(fixture.CharacterId, fixture.Owner,
                fixture.Operation, token, testContext.CancellationToken);
            var unknown = (await second.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>()).Which;

            // assert - an empty RCSI/SQLite receipt lookup is not a known rejection.
            if (sqlServer)
            {
                AssertSqlError(unknown, 1222);
                await AssertRcsiAsync(fixture);
            }
            else
            {
                unknown.InnerException.Should().BeOfType<SqliteException>().Which.SqliteErrorCode.Should().Be(5);
            }
            (await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
                testContext.CancellationToken)).Should().BeNull();
            (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
            first.IsCompleted.Should().BeFalse();
        }
        finally
        {
            release.TrySetResult();
            await first.WaitAsync(TimeSpan.FromSeconds(20), CancellationToken.None);
        }

        // act - A commits; B retains its original ID and token, even after expiry.
        var accepted = await first;
        var committed = await fixture.SnapshotAsync(testContext.CancellationToken);
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(11);
        var resolved = await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken);
        var replay = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);

        // assert
        resolved.Should().Be(accepted);
        replay.Should().Be(accepted);
        replay.OperationId.Should().Be(fixture.Operation);
        replay.AcceptedRevision.Should().Be(1);
        fixture.Planner.Calls.Should().Be(2);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(committed);
        await using var verify = new CharactersContext(fixture.Options);
        (await verify.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(1);
    }

    [TestMethod]
    public async Task SqlServerRcsi_ConfirmationCommandTimeoutAfterWrites_RollsBackBuildAndReceipt_ReportsUnknown()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(true, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        await CreateReceiptLockProbeAsync(fixture);
        await using var blocker = new SqlConnection(fixture.ConnectionString);
        await blocker.OpenAsync(testContext.CancellationToken);
        await using var blockerTransaction = (SqlTransaction)await blocker.BeginTransactionAsync(testContext.CancellationToken);
        await HoldProbeAsync(blocker, blockerTransaction);
        var options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlServer(fixture.ConnectionString, sql => sql.CommandTimeout(2)).Options;
        var confirmation = Task.Run(() => fixture.Store(options: options).ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken), testContext.CancellationToken);
        try
        {
            // act - the receipt INSERT trigger blocks after the target build UPDATE and INSERT.
            await WaitForProbeWaitAsync(fixture, blocker.ServerProcessId, confirmation);
            Func<Task> attempt = async () => await confirmation;
            var unknown = (await attempt.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>()).Which;

            // assert - a real SqlClient command timeout, not an injected exception.
            AssertSqlError(unknown, -2);
        }
        finally
        {
            await blockerTransaction.RollbackAsync(CancellationToken.None);
            await ObserveCompletionAsync(confirmation);
        }
        await AssertRollbackAndReplayAsync(fixture, token, before);
    }

    [TestMethod]
    public async Task SqlServerRcsi_ConfirmationIsRealDeadlockVictimAfterWrites_RollsBackAndReportsUnknown()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(true, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        await CreateReceiptLockProbeAsync(fixture);
        await using var blocker = new SqlConnection(fixture.ConnectionString);
        await blocker.OpenAsync(testContext.CancellationToken);
        await using var blockerTransaction = (SqlTransaction)await blocker.BeginTransactionAsync(testContext.CancellationToken);
        await HoldProbeAsync(blocker, blockerTransaction);
        var confirmation = Task.Run(() => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken), testContext.CancellationToken);
        try
        {
            await WaitForProbeWaitAsync(fixture, blocker.ServerProcessId, confirmation);

            // act - reverse the lock order: migration owns Character/build and wants the probe;
            // this higher-priority transaction owns the probe and now wants Character.
            await using var cycle = blocker.CreateCommand();
            cycle.Transaction = blockerTransaction;
            cycle.CommandTimeout = 15;
            cycle.CommandText = "UPDATE [characters].[character] SET [name] = [name] WHERE [id] = @id";
            cycle.Parameters.AddWithValue("@id", fixture.CharacterId);
            await cycle.ExecuteNonQueryAsync(testContext.CancellationToken);
            Func<Task> attempt = async () => await confirmation;
            var unknown = (await attempt.Should().ThrowAsync<CharacterOperationOutcomeUnknownException>()).Which;

            // assert - SQL Server chose the confirmation as the actual deadlock victim.
            AssertSqlError(unknown, 1205);
        }
        finally
        {
            await blockerTransaction.RollbackAsync(CancellationToken.None);
            await ObserveCompletionAsync(confirmation);
        }
        await AssertRollbackAndReplayAsync(fixture, token, before);
    }

    private async Task AssertRollbackAndReplayAsync(MigrationFixture fixture, string token, string before)
    {
        // assert - fresh contexts prove rollback of pin/composition/revision/navigation/sheet and receipt.
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
        (await fixture.Store().FindReceiptAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            testContext.CancellationToken)).Should().BeNull();
        await using (var verify = new CharactersContext(fixture.Options))
        {
            (await verify.Database.SqlQueryRaw<int>(
                "SELECT [value] AS [Value] FROM [characters].[migration_receipt_lock_probe]")
                .SingleAsync(testContext.CancellationToken)).Should().Be(0);
        }

        // act - reuse the same operation only; no guessed success or new operation identity.
        var receipt = await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken);
        var committed = await fixture.SnapshotAsync(testContext.CancellationToken);
        (await fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            token, testContext.CancellationToken)).Should().Be(receipt);

        // assert
        receipt.OperationId.Should().Be(fixture.Operation);
        receipt.AcceptedRevision.Should().Be(1);
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(committed);
        await using var accepted = new CharactersContext(fixture.Options);
        (await accepted.Set<CharacterEditOperationRecord>().CountAsync(testContext.CancellationToken)).Should().Be(1);
        (await accepted.Database.SqlQueryRaw<int>(
            "SELECT [value] AS [Value] FROM [characters].[migration_receipt_lock_probe]")
            .SingleAsync(testContext.CancellationToken)).Should().Be(1);
    }

    private async Task CreateReceiptLockProbeAsync(MigrationFixture fixture)
    {
        await using var context = new CharactersContext(fixture.Options);
        await context.Database.ExecuteSqlRawAsync("""
            CREATE TABLE [characters].[migration_receipt_lock_probe] ([id] int PRIMARY KEY, [value] int NOT NULL);
            INSERT INTO [characters].[migration_receipt_lock_probe] VALUES (1, 0);
            """, testContext.CancellationToken);
        await context.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER [characters].[migration_receipt_lock_probe_trigger]
            ON [characters].[character_edit_operations] AFTER INSERT AS
            BEGIN
                SET NOCOUNT ON;
                UPDATE [characters].[migration_receipt_lock_probe] SET [value] = [value] + 1 WHERE [id] = 1;
            END
            """, testContext.CancellationToken);
    }

    private async Task HoldProbeAsync(SqlConnection connection, SqlTransaction transaction)
    {
        await using var hold = connection.CreateCommand();
        hold.Transaction = transaction;
        // A higher priority guarantees that the migration, not this owned test transaction, is the victim.
        hold.CommandText = """
            SET DEADLOCK_PRIORITY HIGH;
            UPDATE [characters].[migration_receipt_lock_probe] SET [value] = [value] WHERE [id] = 1;
            """;
        await hold.ExecuteNonQueryAsync(testContext.CancellationToken);
    }

    private async Task WaitForProbeWaitAsync(MigrationFixture fixture, int blocker, Task confirmation)
    {
        await using var monitor = new SqlConnection(fixture.ConnectionString);
        await monitor.OpenAsync(testContext.CancellationToken);
        await using var query = monitor.CreateCommand();
        query.CommandText = """
            SELECT COUNT(*) FROM sys.dm_exec_requests
            WHERE [database_id] = DB_ID(@name) AND [wait_type] LIKE 'LCK_M_%'
                AND [blocking_session_id] = @blocker;
            """;
        query.Parameters.AddWithValue("@name", fixture.OwnedSqlDatabase!);
        query.Parameters.AddWithValue("@blocker", blocker);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (Convert.ToInt32(await query.ExecuteScalarAsync(testContext.CancellationToken)) == 0)
        {
            if (confirmation.IsCompleted)
            {
                await confirmation;
                throw new InvalidOperationException("The confirmation completed before blocking on the owned receipt probe.");
            }
            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException("The confirmation did not block on the owned receipt probe.");
            }
            await Task.Delay(25, testContext.CancellationToken);
        }
        await AssertRcsiAsync(fixture);
    }

    private async Task AssertRcsiAsync(MigrationFixture fixture)
    {
        await using var connection = new SqlConnection(fixture.ConnectionString);
        await connection.OpenAsync(testContext.CancellationToken);
        await using var query = connection.CreateCommand();
        query.CommandText = "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE name = @name";
        query.Parameters.AddWithValue("@name", fixture.OwnedSqlDatabase!);
        Convert.ToBoolean(await query.ExecuteScalarAsync(testContext.CancellationToken)).Should().BeTrue();
    }

    private static void AssertSqlError(Exception exception, int number)
    {
        for (Exception? error = exception; error is not null; error = error.InnerException)
        {
            if (error is SqlException sql)
            {
                sql.Number.Should().Be(number);
                return;
            }
        }
        throw new AssertFailedException("Expected an actual SQL Server provider exception.");
    }

    private static async Task ObserveCompletionAsync(Task confirmation)
    {
        try
        {
            await confirmation.WaitAsync(TimeSpan.FromSeconds(35), CancellationToken.None);
        }
        catch (Exception) when (confirmation.IsCompleted)
        {
            // The test asserted the fault; still observe completion before dropping its owned database.
        }
    }
}
