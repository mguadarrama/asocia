using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCapitalSocial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EntityKind",
                table: "AssociationSettings",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Association");

            migrationBuilder.CreateTable(
                name: "CapitalContributions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    MemberId = table.Column<int>(type: "INTEGER", nullable: false),
                    EntryDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Amount = table.Column<long>(type: "INTEGER", nullable: false),
                    Concept = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    RecordedByMemberId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CapitalContributions", x => x.Id);
                    table.CheckConstraint("CK_CapitalContributions_NotZero", "Amount <> 0");
                    table.ForeignKey(
                        name: "FK_CapitalContributions_Members_MemberId",
                        column: x => x.MemberId,
                        principalTable: "Members",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CapitalContributions_Members_RecordedByMemberId",
                        column: x => x.RecordedByMemberId,
                        principalTable: "Members",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CapitalContributions_MemberId",
                table: "CapitalContributions",
                column: "MemberId");

            migrationBuilder.CreateIndex(
                name: "IX_CapitalContributions_RecordedByMemberId",
                table: "CapitalContributions",
                column: "RecordedByMemberId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CapitalContributions");

            migrationBuilder.DropColumn(
                name: "EntityKind",
                table: "AssociationSettings");
        }
    }
}
