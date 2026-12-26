using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Starlights.Modules.Identity.Migrations;

/// <inheritdoc />
public partial class _20261223222628_SelfServiceAccounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "EmailIndex",
            schema: "identity",
            table: "AspNetUsers");

        migrationBuilder.AddColumn<DateTime>(
            name: "RegistrationExpiresAtUtc",
            schema: "identity",
            table: "AspNetUsers",
            type: "datetime2",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            schema: "identity",
            table: "AspNetUsers",
            column: "NormalizedEmail",
            unique: true,
            filter: "[NormalizedEmail] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_AspNetUsers_RegistrationExpiresAtUtc",
            schema: "identity",
            table: "AspNetUsers",
            column: "RegistrationExpiresAtUtc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "EmailIndex",
            schema: "identity",
            table: "AspNetUsers");

        migrationBuilder.DropIndex(
            name: "IX_AspNetUsers_RegistrationExpiresAtUtc",
            schema: "identity",
            table: "AspNetUsers");

        migrationBuilder.DropColumn(
            name: "RegistrationExpiresAtUtc",
            schema: "identity",
            table: "AspNetUsers");

        migrationBuilder.CreateIndex(
            name: "EmailIndex",
            schema: "identity",
            table: "AspNetUsers",
            column: "NormalizedEmail");
    }
}
