using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPublicHome : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublicAddress",
                table: "AssociationSettings",
                type: "TEXT",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PublicHomeEnabled",
                table: "AssociationSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicPhone",
                table: "AssociationSettings",
                type: "TEXT",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicPresentationCa",
                table: "AssociationSettings",
                type: "TEXT",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicPresentationEs",
                table: "AssociationSettings",
                type: "TEXT",
                maxLength: 4000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PublicAddress",
                table: "AssociationSettings");

            migrationBuilder.DropColumn(
                name: "PublicHomeEnabled",
                table: "AssociationSettings");

            migrationBuilder.DropColumn(
                name: "PublicPhone",
                table: "AssociationSettings");

            migrationBuilder.DropColumn(
                name: "PublicPresentationCa",
                table: "AssociationSettings");

            migrationBuilder.DropColumn(
                name: "PublicPresentationEs",
                table: "AssociationSettings");
        }
    }
}
