using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Starlights.Modules.Characters.Data.EntityFramework;

namespace Starlights.Modules.Characters.Integration.Tests;

[TestClass]
public sealed class CharacterEditOperationLifecycleTests(TestContext testContext)
{
    [TestMethod]
    public async Task CompatibilityMigration_PreservesLegacyReceiptsAndAllowsOnlyUnacceptedNullRevisions()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(testContext.CancellationToken);
        var options = new DbContextOptionsBuilder<CharactersContext>()
            .UseSqlite(connection)
            .Options;
        await using var context = new CharactersContext(options);

        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE "character_edit_operations" (
                "character_id" TEXT NOT NULL,
                "operation_id" TEXT NOT NULL,
                "revision" INTEGER NOT NULL,
                "fingerprint" TEXT NOT NULL,
                "status" TEXT NOT NULL,
                "failure" TEXT NULL,
                "sheet" TEXT NULL,
                CONSTRAINT "PK_character_edit_operations" PRIMARY KEY ("character_id", "operation_id")
            );
            CREATE UNIQUE INDEX "IX_character_edit_operations_character_id_revision"
                ON "character_edit_operations" ("character_id", "revision");
            CREATE INDEX "IX_character_edit_operations_status"
                ON "character_edit_operations" ("status");
            CREATE TABLE "character_build" (
                "character_id" TEXT NOT NULL PRIMARY KEY
            );
            """,
            testContext.CancellationToken);

        var characterId = Guid.NewGuid();
        await context.Database.ExecuteSqlRawAsync(
            """INSERT INTO "character_build" ("character_id") VALUES ({0})""",
            [characterId.ToString()],
            testContext.CancellationToken);
        var legacyRows = new[]
        {
            new LegacyOperation(Guid.NewGuid(), 41, new string('A', 64), "pending", null, null),
            new LegacyOperation(Guid.NewGuid(), 42, new string('B', 64), "ready", null, """{"cached":true}"""),
            new LegacyOperation(Guid.NewGuid(), 43, new string('C', 64), "failed", "kept failure", null)
        };
        foreach (var legacy in legacyRows)
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "character_edit_operations"
                    ("character_id", "operation_id", "revision", "fingerprint", "status", "failure", "sheet")
                VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6})
                """,
                [characterId.ToString(), legacy.OperationId.ToString(), legacy.Revision, legacy.Fingerprint,
                    legacy.Status, legacy.Failure, legacy.Sheet],
                testContext.CancellationToken);
        }

        var migrations = context.GetService<IMigrationsAssembly>();
        var migration = migrations.Migrations
            .Single(pair => pair.Key == "20261201071831_CharacterEditOperationLifecycleCompatibility");
        var instance = migrations.CreateMigration(migration.Value, context.Database.ProviderName!);
        var addedColumns = instance.UpOperations.OfType<AddColumnOperation>()
            .ToDictionary(operation => operation.Name, StringComparer.Ordinal);
        addedColumns["fingerprint_version"].DefaultValue.Should().Be(1);
        addedColumns["lifecycle_state"].DefaultValue.Should().Be("Accepted");
        var nullableChanges = instance.UpOperations.OfType<AlterColumnOperation>()
            .ToDictionary(operation => operation.Name, StringComparer.Ordinal);
        nullableChanges["revision"].IsNullable.Should().BeTrue();
        nullableChanges["status"].IsNullable.Should().BeTrue();
        var filteredRevisionIndex = instance.UpOperations.OfType<CreateIndexOperation>()
            .Single(operation => operation.Name == "IX_character_edit_operations_character_id_revision");
        filteredRevisionIndex.IsUnique.Should().BeTrue();
        filteredRevisionIndex.Filter.Should().Be("[revision] IS NOT NULL");
        instance.UpOperations.OfType<DropTableOperation>().Should().BeEmpty();
        instance.UpOperations.OfType<DeleteDataOperation>().Should().BeEmpty();
        instance.UpOperations.OfType<UpdateDataOperation>().Should().BeEmpty();

        // SQLite cannot execute the SQL Server nvarchar(max) type emitted for the
        // production provider, so perform the equivalent table rebuild in its native syntax.
        await context.Database.ExecuteSqlRawAsync(
            """
            DROP INDEX "IX_character_edit_operations_character_id_revision";
            DROP INDEX "IX_character_edit_operations_status";
            CREATE TABLE "character_edit_operations_new" (
                "character_id" TEXT NOT NULL,
                "operation_id" TEXT NOT NULL,
                "revision" INTEGER NULL,
                "fingerprint" TEXT NOT NULL,
                "status" TEXT NULL,
                "failure" TEXT NULL,
                "sheet" TEXT NULL,
                "fingerprint_version" INTEGER NOT NULL DEFAULT 1,
                "operation_kind" TEXT NULL,
                "expected_revision" INTEGER NULL,
                "lifecycle_state" TEXT NOT NULL DEFAULT 'Accepted',
                "capability_payload" TEXT NULL,
                "capability_payload_digest" TEXT NULL,
                CONSTRAINT "PK_character_edit_operations" PRIMARY KEY ("character_id", "operation_id"),
                CONSTRAINT "FK_character_edit_operations_character_build_character_id"
                    FOREIGN KEY ("character_id") REFERENCES "character_build" ("character_id") ON DELETE CASCADE,
                CONSTRAINT "CK_character_edit_operations_fingerprint_version"
                    CHECK ("fingerprint_version" IN (1, 2)),
                CONSTRAINT "CK_character_edit_operations_lifecycle"
                    CHECK (
                        (
                            "lifecycle_state" = 'Accepted'
                            AND "revision" IS NOT NULL
                            AND "status" IS NOT NULL
                            AND "status" IN ('pending', 'ready', 'failed')
                            AND (
                                (
                                    "fingerprint_version" = 1
                                    AND "operation_kind" IS NULL
                                    AND "expected_revision" IS NULL
                                    AND "capability_payload" IS NULL
                                    AND "capability_payload_digest" IS NULL
                                )
                                OR
                                (
                                    "fingerprint_version" = 2
                                    AND "operation_kind" IS NOT NULL
                                    AND "expected_revision" IS NOT NULL
                                    AND "expected_revision" >= 0
                                    AND "revision" = "expected_revision" + 1
                                    AND (
                                        ("capability_payload" IS NULL AND "capability_payload_digest" IS NULL)
                                        OR ("capability_payload" IS NOT NULL AND "capability_payload_digest" IS NOT NULL)
                                    )
                                )
                            )
                        )
                        OR
                        (
                            "lifecycle_state" IN ('PreviewReady', 'PreviewStale', 'PreviewCancelled')
                            AND "fingerprint_version" = 2
                            AND "operation_kind" IS NOT NULL
                            AND "expected_revision" IS NOT NULL
                            AND "expected_revision" >= 0
                            AND "revision" IS NULL
                            AND "status" IS NULL
                            AND "capability_payload" IS NOT NULL
                            AND "capability_payload_digest" IS NOT NULL
                        )
                    )
            );
            INSERT INTO "character_edit_operations_new"
                ("character_id", "operation_id", "revision", "fingerprint", "status", "failure", "sheet",
                 "fingerprint_version", "operation_kind", "expected_revision", "lifecycle_state",
                 "capability_payload", "capability_payload_digest")
            SELECT "character_id", "operation_id", "revision", "fingerprint", "status", "failure", "sheet",
                1, NULL, NULL, 'Accepted', NULL, NULL
            FROM "character_edit_operations";
            DROP TABLE "character_edit_operations";
            ALTER TABLE "character_edit_operations_new" RENAME TO "character_edit_operations";
            CREATE INDEX "IX_character_edit_operations_status" ON "character_edit_operations" ("status");
            CREATE UNIQUE INDEX "IX_character_edit_operations_character_id_revision"
                ON "character_edit_operations" ("character_id", "revision")
                WHERE [revision] IS NOT NULL;
            """,
            testContext.CancellationToken);

        foreach (var legacy in legacyRows)
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                """
                SELECT "fingerprint_version", "operation_kind", "lifecycle_state", "expected_revision",
                    "revision", "fingerprint", "status", "failure", "sheet", "capability_payload",
                    "capability_payload_digest"
                FROM "character_edit_operations"
                WHERE "character_id" = $characterId AND "operation_id" = $operationId
                """;
            command.Parameters.AddWithValue("$characterId", characterId.ToString());
            command.Parameters.AddWithValue("$operationId", legacy.OperationId.ToString());
            await using var reader = await command.ExecuteReaderAsync(testContext.CancellationToken);
            (await reader.ReadAsync(testContext.CancellationToken)).Should().BeTrue();
            reader.GetInt32(0).Should().Be(1);
            reader.IsDBNull(1).Should().BeTrue();
            reader.GetString(2).Should().Be("Accepted");
            reader.IsDBNull(3).Should().BeTrue();
            reader.GetInt64(4).Should().Be(legacy.Revision);
            reader.GetString(5).Should().Be(legacy.Fingerprint);
            reader.GetString(6).Should().Be(legacy.Status);
            (reader.IsDBNull(7) ? null : reader.GetString(7)).Should().Be(legacy.Failure);
            (reader.IsDBNull(8) ? null : reader.GetString(8)).Should().Be(legacy.Sheet);
            reader.IsDBNull(9).Should().BeTrue();
            reader.IsDBNull(10).Should().BeTrue();
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT "name", "notnull" FROM pragma_table_info('character_edit_operations')
                WHERE "name" IN ('revision', 'status')
                """;
            await using var reader = await command.ExecuteReaderAsync(testContext.CancellationToken);
            var nullableColumns = new Dictionary<string, long>(StringComparer.Ordinal);
            while (await reader.ReadAsync(testContext.CancellationToken))
            {
                nullableColumns.Add(reader.GetString(0), reader.GetInt64(1));
            }

            nullableColumns.Should().ContainKeys("revision", "status");
            nullableColumns["revision"].Should().Be(0);
            nullableColumns["status"].Should().Be(0);
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT "sql" FROM sqlite_master
                WHERE "type" = 'index'
                    AND "name" = 'IX_character_edit_operations_character_id_revision'
                """;
            var filter = (string?)await command.ExecuteScalarAsync(testContext.CancellationToken);
            filter.Should().NotBeNull().And.Contain("WHERE [revision] IS NOT NULL");
        }

        for (var index = 0; index < 2; index++)
        {
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "character_edit_operations"
                    ("character_id", "operation_id", "revision", "fingerprint", "fingerprint_version",
                     "operation_kind", "expected_revision", "lifecycle_state", "status",
                     "capability_payload", "capability_payload_digest")
                VALUES ({0}, {1}, NULL, {2}, 2, 'dnd-advancement-level-edit', 44, 'PreviewReady',
                    NULL, 'prepared', {3})
                """,
                [characterId.ToString(), Guid.NewGuid().ToString(), new string('D', 64), new string('E', 64)],
                testContext.CancellationToken);
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                SELECT COUNT(*) FROM "character_edit_operations"
                WHERE "character_id" = $characterId AND "revision" IS NULL AND "status" IS NULL
                """;
            command.Parameters.AddWithValue("$characterId", characterId.ToString());
            Convert.ToInt64(await command.ExecuteScalarAsync(testContext.CancellationToken)).Should().Be(2);
        }

        Func<Task> duplicateRevision = async () =>
            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO "character_edit_operations"
                    ("character_id", "operation_id", "revision", "fingerprint", "fingerprint_version",
                     "operation_kind", "expected_revision", "lifecycle_state", "status")
                VALUES ({0}, {1}, 42, {2}, 2, 'dnd-advancement-level-edit', 41, 'Accepted', 'ready')
                """,
                [characterId.ToString(), Guid.NewGuid().ToString(), new string('F', 64)],
                testContext.CancellationToken);
        await duplicateRevision.Should().ThrowAsync<SqliteException>();
    }

    private sealed record LegacyOperation(
        Guid OperationId,
        long Revision,
        string Fingerprint,
        string Status,
        string? Failure,
        string? Sheet);
}
