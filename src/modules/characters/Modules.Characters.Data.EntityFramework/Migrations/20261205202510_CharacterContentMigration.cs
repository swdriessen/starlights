using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Starlights.Modules.Characters.Data.EntityFramework.Migrations;

/// <inheritdoc />
public partial class _20261205202510_CharacterContentMigration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_fingerprint_version",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.AddColumn<Guid>(
            name: "owner_id_at_acceptance",
            schema: "characters",
            table: "character_edit_operations",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_fingerprint_version",
            schema: "characters",
            table: "character_edit_operations",
            sql: "[fingerprint_version] IN (1, 2, 3)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations",
            sql: "(\r\n    [lifecycle_state] = 'Accepted'\r\n    AND [revision] IS NOT NULL\r\n    AND [status] IS NOT NULL\r\n    AND [status] IN ('pending', 'ready', 'failed')\r\n    AND (\r\n        (\r\n            [fingerprint_version] = 1\r\n            AND [operation_origin] = 'unknown'\r\n            AND [operation_kind] IS NULL\r\n            AND [expected_revision] IS NULL\r\n            AND [capability_payload] IS NULL\r\n            AND [capability_payload_digest] IS NULL\r\n        )\r\n        OR\r\n        (\r\n            [fingerprint_version] = 2\r\n            AND [operation_origin] IN ('unknown', 'direct', 'preview')\r\n            AND [operation_kind] IS NOT NULL\r\n            AND [expected_revision] IS NOT NULL\r\n            AND [expected_revision] >= 0\r\n            AND [revision] = [expected_revision] + 1\r\n            AND (\r\n                ([capability_payload] IS NULL AND [capability_payload_digest] IS NULL)\r\n                OR ([capability_payload] IS NOT NULL AND [capability_payload_digest] IS NOT NULL)\r\n            )\r\n        )\r\n        OR\r\n        (\r\n            [fingerprint_version] = 3\r\n            AND [operation_origin] = 'preview'\r\n            AND [operation_kind] = 'character-content-migration:us04-v1'\r\n            AND [owner_id_at_acceptance] IS NOT NULL\r\n            AND [expected_revision] IS NOT NULL\r\n            AND [expected_revision] >= 0\r\n            AND [revision] = [expected_revision] + 1\r\n            AND [capability_payload] IS NOT NULL\r\n            AND [capability_payload_digest] IS NOT NULL\r\n        )\r\n    )\r\n)\r\nOR\r\n(\r\n    [lifecycle_state] IN ('PreviewReady', 'PreviewStale', 'PreviewCancelled')\r\n    AND [fingerprint_version] = 2\r\n    AND [operation_origin] IN ('unknown', 'preview')\r\n    AND [operation_kind] IS NOT NULL\r\n    AND [expected_revision] IS NOT NULL\r\n    AND [expected_revision] >= 0\r\n    AND [revision] IS NULL\r\n    AND [status] IS NULL\r\n    AND [capability_payload] IS NOT NULL\r\n    AND [capability_payload_digest] IS NOT NULL\r\n)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_owner",
            schema: "characters",
            table: "character_edit_operations",
            sql: "([fingerprint_version] IN (1, 2) AND [owner_id_at_acceptance] IS NULL) OR ([fingerprint_version] = 3 AND [owner_id_at_acceptance] IS NOT NULL)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never discard immutable owner/provenance from an accepted v3 receipt.
        // This schema migration is SQL Server-owned; SQLite mechanics use EnsureCreated.
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [characters].[character_edit_operations] WHERE [fingerprint_version] = 3)
                THROW 51001, 'Cannot downgrade while accepted migration receipts exist.', 1;
            """);

        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_fingerprint_version",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropCheckConstraint(
            name: "CK_character_edit_operations_owner",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.DropColumn(
            name: "owner_id_at_acceptance",
            schema: "characters",
            table: "character_edit_operations");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_fingerprint_version",
            schema: "characters",
            table: "character_edit_operations",
            sql: "[fingerprint_version] IN (1, 2)");

        migrationBuilder.AddCheckConstraint(
            name: "CK_character_edit_operations_lifecycle",
            schema: "characters",
            table: "character_edit_operations",
            sql: "(\r\n    [lifecycle_state] = 'Accepted'\r\n    AND [revision] IS NOT NULL\r\n    AND [status] IS NOT NULL\r\n    AND [status] IN ('pending', 'ready', 'failed')\r\n    AND (\r\n        (\r\n            [fingerprint_version] = 1\r\n            AND [operation_origin] = 'unknown'\r\n            AND [operation_kind] IS NULL\r\n            AND [expected_revision] IS NULL\r\n            AND [capability_payload] IS NULL\r\n            AND [capability_payload_digest] IS NULL\r\n        )\r\n        OR\r\n        (\r\n            [fingerprint_version] = 2\r\n            AND [operation_origin] IN ('unknown', 'direct', 'preview')\r\n            AND [operation_kind] IS NOT NULL\r\n            AND [expected_revision] IS NOT NULL\r\n            AND [expected_revision] >= 0\r\n            AND [revision] = [expected_revision] + 1\r\n            AND (\r\n                ([capability_payload] IS NULL AND [capability_payload_digest] IS NULL)\r\n                OR ([capability_payload] IS NOT NULL AND [capability_payload_digest] IS NOT NULL)\r\n            )\r\n        )\r\n    )\r\n)\r\nOR\r\n(\r\n    [lifecycle_state] IN ('PreviewReady', 'PreviewStale', 'PreviewCancelled')\r\n    AND [fingerprint_version] = 2\r\n    AND [operation_origin] IN ('unknown', 'preview')\r\n    AND [operation_kind] IS NOT NULL\r\n    AND [expected_revision] IS NOT NULL\r\n    AND [expected_revision] >= 0\r\n    AND [revision] IS NULL\r\n    AND [status] IS NULL\r\n    AND [capability_payload] IS NOT NULL\r\n    AND [capability_payload_digest] IS NOT NULL\r\n)");
    }
}
