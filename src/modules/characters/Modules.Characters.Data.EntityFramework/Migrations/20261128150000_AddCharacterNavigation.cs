using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Starlights.Modules.Characters.Data.EntityFramework.Migrations;

[DbContext(typeof(CharactersContext))]
[Migration("20261128150000_AddCharacterNavigation")]
public sealed class AddCharacterNavigation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "navigation_json",
            schema: "characters",
            table: "character_build",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "navigation_json",
            schema: "characters",
            table: "character_build");
    }
}
