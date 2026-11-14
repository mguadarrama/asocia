using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Members_MemberNumber",
                table: "Members");

            migrationBuilder.AlterColumn<int>(
                name: "MemberNumber",
                table: "Members",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<bool>(
                name: "IsSystemAccount",
                table: "Members",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Members_MemberNumber",
                table: "Members",
                column: "MemberNumber",
                unique: true,
                filter: "\"MemberNumber\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Members_MemberNumber",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "IsSystemAccount",
                table: "Members");

            migrationBuilder.AlterColumn<int>(
                name: "MemberNumber",
                table: "Members",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Members_MemberNumber",
                table: "Members",
                column: "MemberNumber",
                unique: true);
        }
    }
}
