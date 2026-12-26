using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Starlights.Modules.Characters.Data.EntityFramework.Migrations;

/// <inheritdoc />
public partial class _20261201071831_CharacterEditOperationLifecycleCompatibility : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_character_edit_operations_character_id_revision",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.AlterColumn<string>(
            name: "status",
            schema: "characters",
            table: "character_edit_operations",
            type: "nvarchar(20)",
            maxLength: 20,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(20)",
            oldMaxLength: 20);

        migrationBuilder.AlterColumn<long>(
            name: "revision",
            schema: "characters",
            table: "character_edit_operations",
            type: "bigint",
            nullable: true,
            oldClrType: typeof(long),
            oldType: "bigint");

        migrationBuilder.AddColumn<string>(
            name: "capability_payload",
            schema: "characters",
            table: "character_edit_operations",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "capability_payload_digest",
            schema: "characters",
            table: "character_edit_operations",
            type: "nvarchar(64)",
            maxLength: 64,
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "expected_revision",
            schema: "characters",
            table: "character_edit_operations",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "fingerprint_version",
            schema: "characters",
            table: "character_edit_operations",
            type: "int",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<string>(
            name: "lifecycle_state",
            schema: "characters",
            table: "character_edit_operations",
            type: "nvarchar(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Accepted");

        migrationBuilder.AddColumn<string>(
            name: "operation_kind",
            schema: "characters",
            table: "character_edit_operations",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_character_edit_operations_character_id_revision",
            schema: "characters",
            table: "character_edit_operations",
            columns: new[] { "character_id", "revision" },
            unique: true,
            filter: "[revision] IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_fingerprint_version",
            schema: "characters",
            table: "character_edit_operations",
            sql: "[fingerprint_version] IN (1, 2)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations",
            sql: """
                (
                    [lifecycle_state] = 'Accepted'
                    AND [revision] IS NOT NULL
                    AND [status] IS NOT NULL
                    AND [status] IN ('pending', 'ready', 'failed')
                    AND (
                        (
                            [fingerprint_version] = 1
                            AND [operation_kind] IS NULL
                            AND [expected_revision] IS NULL
                            AND [capability_payload] IS NULL
                            AND [capability_payload_digest] IS NULL
                        )
                        OR
                        (
                            [fingerprint_version] = 2
                            AND [operation_kind] IS NOT NULL
                            AND [expected_revision] IS NOT NULL
                            AND [expected_revision] >= 0
                            AND [revision] = [expected_revision] + 1
                            AND (
                                ([capability_payload] IS NULL AND [capability_payload_digest] IS NULL)
                                OR ([capability_payload] IS NOT NULL AND [capability_payload_digest] IS NOT NULL)
                            )
                        )
                    )
                )
                OR
                (
                    [lifecycle_state] IN ('PreviewReady', 'PreviewStale', 'PreviewCancelled')
                    AND [fingerprint_version] = 2
                    AND [operation_kind] IS NOT NULL
                    AND [expected_revision] IS NOT NULL
                    AND [expected_revision] >= 0
                    AND [revision] IS NULL
                    AND [status] IS NULL
                    AND [capability_payload] IS NOT NULL
                    AND [capability_payload_digest] IS NOT NULL
                )
                """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1
                FROM [characters].[character_edit_operations]
                WHERE [fingerprint_version] <> 1
                    OR [revision] IS NULL
                    OR [status] IS NULL
            )
                THROW 51000, 'Cannot downgrade Character operation lifecycle while v2 or preview receipts exist.', 1;
            """);

        migrationBuilder.DropIndex(
            name: "IX_character_edit_operations_character_id_revision",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_fingerprint_version",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "capability_payload",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "capability_payload_digest",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "expected_revision",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "fingerprint_version",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "lifecycle_state",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "operation_kind",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.AlterColumn<string>(
            name: "status",
            schema: "characters",
            table: "character_edit_operations",
            type: "nvarchar(20)",
            maxLength: 20,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(20)",
            oldMaxLength: 20,
            oldNullable: true);

        migrationBuilder.AlterColumn<long>(
            name: "revision",
            schema: "characters",
            table: "character_edit_operations",
            type: "bigint",
            nullable: false,
            oldClrType: typeof(long),
            oldType: "bigint",
            oldNullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_character_edit_operations_character_id_revision",
            schema: "characters",
            table: "character_edit_operations",
            columns: new[] { "character_id", "revision" },
            unique: true);
    }
}
