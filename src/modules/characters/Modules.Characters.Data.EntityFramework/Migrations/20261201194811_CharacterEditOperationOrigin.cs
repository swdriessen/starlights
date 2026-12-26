using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Starlights.Modules.Characters.Data.EntityFramework.Migrations;

/// <inheritdoc />
public partial class _20261201194811_CharacterEditOperationOrigin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.AddColumn<string>(
            name: "operation_origin",
            schema: "characters",
            table: "character_edit_operations",
            type: "nvarchar(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "unknown");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations",
            sql: "(\r\n    [lifecycle_state] = 'Accepted'\r\n    AND [revision] IS NOT NULL\r\n    AND [status] IS NOT NULL\r\n    AND [status] IN ('pending', 'ready', 'failed')\r\n    AND (\r\n        (\r\n            [fingerprint_version] = 1\r\n            AND [operation_origin] = 'unknown'\r\n            AND [operation_kind] IS NULL\r\n            AND [expected_revision] IS NULL\r\n            AND [capability_payload] IS NULL\r\n            AND [capability_payload_digest] IS NULL\r\n        )\r\n        OR\r\n        (\r\n            [fingerprint_version] = 2\r\n            AND [operation_origin] IN ('unknown', 'direct', 'preview')\r\n            AND [operation_kind] IS NOT NULL\r\n            AND [expected_revision] IS NOT NULL\r\n            AND [expected_revision] >= 0\r\n            AND [revision] = [expected_revision] + 1\r\n            AND (\r\n                ([capability_payload] IS NULL AND [capability_payload_digest] IS NULL)\r\n                OR ([capability_payload] IS NOT NULL AND [capability_payload_digest] IS NOT NULL)\r\n            )\r\n        )\r\n    )\r\n)\r\nOR\r\n(\r\n    [lifecycle_state] IN ('PreviewReady', 'PreviewStale', 'PreviewCancelled')\r\n    AND [fingerprint_version] = 2\r\n    AND [operation_origin] IN ('unknown', 'preview')\r\n    AND [operation_kind] IS NOT NULL\r\n    AND [expected_revision] IS NOT NULL\r\n    AND [expected_revision] >= 0\r\n    AND [revision] IS NULL\r\n    AND [status] IS NULL\r\n    AND [capability_payload] IS NOT NULL\r\n    AND [capability_payload_digest] IS NOT NULL\r\n)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1
                FROM [characters].[character_edit_operations]
                WHERE [operation_origin] IN ('direct', 'preview')
            )
                THROW 51000, 'Cannot downgrade Character operation origin while known-origin receipts exist.', 1;
            """);

        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "operation_origin",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations",
            sql: "(\r\n    [lifecycle_state] = 'Accepted'\r\n    AND [revision] IS NOT NULL\r\n    AND [status] IS NOT NULL\r\n    AND [status] IN ('pending', 'ready', 'failed')\r\n    AND (\r\n        (\r\n            [fingerprint_version] = 1\r\n            AND [operation_kind] IS NULL\r\n            AND [expected_revision] IS NULL\r\n            AND [capability_payload] IS NULL\r\n            AND [capability_payload_digest] IS NULL\r\n        )\r\n        OR\r\n        (\r\n            [fingerprint_version] = 2\r\n            AND [operation_kind] IS NOT NULL\r\n            AND [expected_revision] IS NOT NULL\r\n            AND [expected_revision] >= 0\r\n            AND [revision] = [expected_revision] + 1\r\n            AND (\r\n                ([capability_payload] IS NULL AND [capability_payload_digest] IS NULL)\r\n                OR ([capability_payload] IS NOT NULL AND [capability_payload_digest] IS NOT NULL)\r\n            )\r\n        )\r\n    )\r\n)\r\nOR\r\n(\r\n    [lifecycle_state] IN ('PreviewReady', 'PreviewStale', 'PreviewCancelled')\r\n    AND [fingerprint_version] = 2\r\n    AND [operation_kind] IS NOT NULL\r\n    AND [expected_revision] IS NOT NULL\r\n    AND [expected_revision] >= 0\r\n    AND [revision] IS NULL\r\n    AND [status] IS NULL\r\n    AND [capability_payload] IS NOT NULL\r\n    AND [capability_payload_digest] IS NOT NULL\r\n)");
    }
}
