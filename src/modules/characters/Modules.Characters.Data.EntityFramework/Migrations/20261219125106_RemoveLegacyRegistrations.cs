using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Starlights.Modules.Characters.Data.EntityFramework.Migrations;

/// <inheritdoc />
public partial class _20261219125106_RemoveLegacyRegistrations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "registration_include_rules",
            schema: "characters");

        migrationBuilder.DropTable(
            name: "registration_selection_rules",
            schema: "characters");

        migrationBuilder.DropTable(
            name: "registration_statistic_rules",
            schema: "characters");

        migrationBuilder.DropTable(
            name: "registration",
            schema: "characters");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "registration",
            schema: "characters",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                associated_element_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                associated_element_name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                associated_element_type = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                character_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                IsProcessed = table.Column<bool>(type: "bit", nullable: false),
                originating_rule_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                parent_registration_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                progression_origin_registration_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_registration", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "registration_include_rules",
            schema: "characters",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                associated_include_rule_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                included_element_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                included_element_name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                parent_registration_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_registration_include_rules", x => x.id);
                table.ForeignKey(
                    name: "FK_registration_include_rules_registration_parent_registration_id",
                    column: x => x.parent_registration_id,
                    principalSchema: "characters",
                    principalTable: "registration",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "registration_selection_rules",
            schema: "characters",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                associated_selection_rule_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                element_type = table.Column<string>(type: "nvarchar(max)", nullable: false),
                name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                parent_registration_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                current_selection = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                current_selection_registration_id = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_registration_selection_rules", x => x.id);
                table.ForeignKey(
                    name: "FK_registration_selection_rules_registration_parent_registration_id",
                    column: x => x.parent_registration_id,
                    principalSchema: "characters",
                    principalTable: "registration",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "registration_statistic_rules",
            schema: "characters",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                associated_statistic_rule_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                friendly_name = table.Column<string>(type: "nvarchar(max)", nullable: true),
                level_requirement = table.Column<int>(type: "int", nullable: false),
                max_value = table.Column<int>(type: "int", nullable: true),
                min_value = table.Column<int>(type: "int", nullable: true),
                name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                parent_registration_id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                stacking_bonus = table.Column<string>(type: "nvarchar(max)", nullable: true),
                value = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_registration_statistic_rules", x => x.id);
                table.ForeignKey(
                    name: "FK_registration_statistic_rules_registration_parent_registration_id",
                    column: x => x.parent_registration_id,
                    principalSchema: "characters",
                    principalTable: "registration",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_registration_character_id",
            schema: "characters",
            table: "registration",
            column: "character_id");

        migrationBuilder.CreateIndex(
            name: "IX_registration_include_rules_parent_registration_id",
            schema: "characters",
            table: "registration_include_rules",
            column: "parent_registration_id");

        migrationBuilder.CreateIndex(
            name: "IX_registration_selection_rules_parent_registration_id",
            schema: "characters",
            table: "registration_selection_rules",
            column: "parent_registration_id");

        migrationBuilder.CreateIndex(
            name: "IX_registration_statistic_rules_parent_registration_id",
            schema: "characters",
            table: "registration_statistic_rules",
            column: "parent_registration_id");
    }
}
