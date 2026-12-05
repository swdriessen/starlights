using AwesomeAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Starlights.Modules.Characters.Data;
using Starlights.Modules.Characters.Data.EntityFramework;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Domain.Classes;

namespace Modules.Characters.Integration.Tests.ContentMigration;

[TestClass]
public sealed class CharacterMigrationLockingTests(TestContext testContext)
{
    [TestMethod]
    public async Task SqlServerRcsi_PreviewReadsOneProtectedSnapshotAfterConcurrentWriter()
    {
        // arrange
        await using var fixture = await MigrationFixture.CreateAsync(true, testContext.CancellationToken);
        await using var writer = new CharactersContext(fixture.Options);
        await using var transaction = await writer.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, testContext.CancellationToken);
        var build = await writer.Set<Starlights.Modules.Characters.Data.EntityFramework.Building.CharacterBuildRecord>()
            .SingleAsync(testContext.CancellationToken);
        build.Revision = 1;
        writer.Add(ClassComponent.Create(new CharacterId(fixture.CharacterId)));
        await writer.SaveChangesAsync(testContext.CancellationToken);

        // act
        var previewTask = Task.Run(() => fixture.Store().PreviewAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, fixture.Pair, testContext.CancellationToken), testContext.CancellationToken);
        await WaitForOwnedDatabaseLockAsync(fixture);
        await transaction.CommitAsync(testContext.CancellationToken);
        var preview = await previewTask;

        // assert
        preview.ApprovalToken.Should().BeNull();
        preview.Context.Should().BeNull();
        preview.Issues.Should().ContainSingle(issue => issue.Blocking);
        await using var verify = new CharactersContext(fixture.Options);
        (await verify.Set<Starlights.Modules.Characters.Data.EntityFramework.Building.CharacterBuildRecord>()
            .SingleAsync(testContext.CancellationToken)).Revision.Should().Be(1);
        (await verify.Set<ClassComponent>().CountAsync(testContext.CancellationToken)).Should().Be(1);
        (await verify.Set<Starlights.Modules.Characters.Data.EntityFramework.Building.CharacterEditOperationRecord>()
            .CountAsync(testContext.CancellationToken)).Should().Be(0);
    }

    [TestMethod]
    public async Task SqlServerRcsi_SameOperationWaitsForSerialization_ThenRechecksReceiptBeforeExpiry()
    {
        await using var fixture = await MigrationFixture.CreateAsync(true, testContext.CancellationToken);
        var olderToken = await fixture.PreviewAsync(testContext.CancellationToken);
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(5);
        var newerToken = await fixture.PreviewAsync(testContext.CancellationToken);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Planner.OnPlan = async cancellationToken =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
        };
        var first = Task.Run(() => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, newerToken, testContext.CancellationToken), testContext.CancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), testContext.CancellationToken);
        var second = Task.Run(() => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, olderToken, testContext.CancellationToken), testContext.CancellationToken);
        try
        {
            await WaitForOwnedDatabaseLockAsync(fixture);
            fixture.Clock.Now = fixture.Clock.Now.AddMinutes(6);
        }
        finally
        {
            release.TrySetResult();
        }
        var receipts = await Task.WhenAll(first, second);
        receipts[0].Should().Be(receipts[1]);
        fixture.Planner.Calls.Should().Be(3);
        await using var verify = new CharactersContext(fixture.Options);
        (await verify.Set<Starlights.Modules.Characters.Data.EntityFramework.Building.CharacterEditOperationRecord>()
            .CountAsync(testContext.CancellationToken)).Should().Be(1);
    }

    [TestMethod]
    public async Task SqlServerRcsi_LegacyWriterBeforeAbsenceReadWins_ApprovalIsNoWrite()
    {
        await using var fixture = await MigrationFixture.CreateAsync(true, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        await using var writer = new CharactersContext(fixture.Options);
        await using var writerTransaction = await writer.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, testContext.CancellationToken);
        writer.Add(ClassComponent.Create(new CharacterId(fixture.CharacterId)));
        await writer.SaveChangesAsync(testContext.CancellationToken);
        var confirm = Task.Run(() => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken), testContext.CancellationToken);
        await WaitForOwnedDatabaseLockAsync(fixture);
        await writerTransaction.CommitAsync(testContext.CancellationToken);
        Func<Task> approval = async () => await confirm;
        await approval.Should().ThrowAsync<CharacterOperationConflictException>();
        await using var verify = new CharactersContext(fixture.Options);
        var build = await verify.Set<Starlights.Modules.Characters.Data.EntityFramework.Building.CharacterBuildRecord>()
            .SingleAsync(testContext.CancellationToken);
        build.Revision.Should().Be(0);
        build.PackId.Should().Be(fixture.Pair.Source.PackId);
        build.Sheet.Should().Be("old-sheet");
        (await verify.Set<ClassComponent>().CountAsync(testContext.CancellationToken)).Should().Be(1);
    }

    [TestMethod]
    public async Task SqlServerRcsi_ProtectedAbsenceRangeBlocksConcurrentInsert_AndSupportedWriterRejectsAfterCommit()
    {
        await using var fixture = await MigrationFixture.CreateAsync(true, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Planner.OnPlan = async cancellationToken =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
        };
        var confirm = Task.Run(() => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken), testContext.CancellationToken);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10), testContext.CancellationToken);
        try
        {
            await using var competing = new SqlConnection(fixture.ConnectionString);
            await competing.OpenAsync(testContext.CancellationToken);
            await using var insert = competing.CreateCommand();
            insert.CommandTimeout = 1;
            insert.CommandText = "INSERT INTO [characters].[component_class] ([id],[parent_character]) VALUES (@id,@parent)";
            insert.Parameters.AddWithValue("@id", Guid.NewGuid());
            insert.Parameters.AddWithValue("@parent", fixture.CharacterId);
            Func<Task> attempt = () => insert.ExecuteNonQueryAsync(testContext.CancellationToken);
            (await attempt.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(-2);
        }
        finally
        {
            release.TrySetResult();
        }
        await confirm;
        await using var writer = new CharactersContext(fixture.Options);
        writer.Add(ClassComponent.Create(new CharacterId(fixture.CharacterId)));
        Func<Task> supportedInsert = () => writer.SaveChangesAsync(testContext.CancellationToken);
        await supportedInsert.Should().ThrowAsync<InvalidOperationException>();
        (await writer.Set<ClassComponent>().CountAsync(testContext.CancellationToken)).Should().Be(0);
    }

    [TestMethod]
    public async Task SQLiteExistingLegacyAuthority_IsBlockingWithoutAnyMigrationWrite()
    {
        await using var fixture = await MigrationFixture.CreateAsync(false, testContext.CancellationToken);
        var token = await fixture.PreviewAsync(testContext.CancellationToken);
        await using var writer = new CharactersContext(fixture.Options);
        writer.Add(ClassComponent.Create(new CharacterId(fixture.CharacterId)));
        await writer.SaveChangesAsync(testContext.CancellationToken);
        var before = await fixture.SnapshotAsync(testContext.CancellationToken);
        (await fixture.Store().PreviewAsync(fixture.CharacterId, fixture.Owner, fixture.Operation,
            fixture.Pair, testContext.CancellationToken)).ApprovalToken.Should().BeNull();
        Func<Task> confirm = () => fixture.Store().ConfirmAsync(fixture.CharacterId, fixture.Owner,
            fixture.Operation, token, testContext.CancellationToken);
        await confirm.Should().ThrowAsync<CharacterOperationConflictException>();
        (await fixture.SnapshotAsync(testContext.CancellationToken)).Should().Be(before);
    }

    private async Task WaitForOwnedDatabaseLockAsync(MigrationFixture fixture)
    {
        await using var monitor = new SqlConnection(fixture.ConnectionString);
        await monitor.OpenAsync(testContext.CancellationToken);
        await using var query = monitor.CreateCommand();
        query.CommandText = """
            SELECT COUNT(*) FROM sys.dm_exec_requests
            WHERE [database_id] = DB_ID(@name) AND [wait_type] LIKE 'LCK_M_%';
            """;
        query.Parameters.AddWithValue("@name", fixture.OwnedSqlDatabase!);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (Convert.ToInt32(await query.ExecuteScalarAsync(testContext.CancellationToken)) == 0)
        {
            if (DateTimeOffset.UtcNow >= deadline)
            {
                throw new TimeoutException("No lock wait was observed in the exact owned database.");
            }
            await Task.Delay(25, testContext.CancellationToken);
        }
        await using var rcsi = monitor.CreateCommand();
        rcsi.CommandText = "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE name = @name";
        rcsi.Parameters.AddWithValue("@name", fixture.OwnedSqlDatabase!);
        Convert.ToBoolean(await rcsi.ExecuteScalarAsync(testContext.CancellationToken)).Should().BeTrue();
    }
}
