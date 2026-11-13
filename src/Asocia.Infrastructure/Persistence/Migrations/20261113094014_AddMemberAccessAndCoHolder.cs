using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMemberAccessAndCoHolder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CoHolderName",
                table: "Members",
                type: "TEXT",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InvitedAtUtc",
                table: "Members",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastLoginAtUtc",
                table: "Members",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CoHolderName",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "InvitedAtUtc",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "LastLoginAtUtc",
                table: "Members");
        }
    }
}
