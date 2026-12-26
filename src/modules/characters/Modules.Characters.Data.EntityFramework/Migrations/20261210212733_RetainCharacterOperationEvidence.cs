using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Starlights.Modules.Characters.Data.EntityFramework.Migrations;

/// <inheritdoc />
public partial class _20261210212733_RetainCharacterOperationEvidence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "retained_as_evidence",
            schema: "characters",
            table: "character_edit_operations",
            type: "bit",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never discard the distinction protecting accepted generated-gain evidence.
        // SQL Server owns schema migrations; SQLite test databases use EnsureCreated.
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [characters].[character_edit_operations] WHERE [retained_as_evidence] = 1)
                THROW 51002, 'Cannot downgrade while retained operation evidence exists.', 1;
            """);

        migrationBuilder.DropColumn(
            name: "retained_as_evidence",
            schema: "characters",
            table: "character_edit_operations");
    }
}
