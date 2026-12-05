using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportingDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SupportingDocuments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    OriginalFileName = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    SizeBytes = table.Column<long>(type: "INTEGER", nullable: false),
                    StoredFileName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    UploadedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UploadedByMemberId = table.Column<int>(type: "INTEGER", nullable: true),
                    Source = table.Column<int>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: true),
                    Amount = table.Column<long>(type: "INTEGER", nullable: true),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    BankTransactionId = table.Column<int>(type: "INTEGER", nullable: true),
                    CashEntryId = table.Column<int>(type: "INTEGER", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportingDocuments", x => x.Id);
                    table.CheckConstraint("CK_SupportingDocuments_OneTarget", "BankTransactionId IS NULL OR CashEntryId IS NULL");
                    table.ForeignKey(
                        name: "FK_SupportingDocuments_BankTransactions_BankTransactionId",
                        column: x => x.BankTransactionId,
                        principalTable: "BankTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportingDocuments_CashEntries_CashEntryId",
                        column: x => x.CashEntryId,
                        principalTable: "CashEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportingDocuments_Members_UploadedByMemberId",
                        column: x => x.UploadedByMemberId,
                        principalTable: "Members",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SupportingDocuments_BankTransactionId",
                table: "SupportingDocuments",
                column: "BankTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportingDocuments_CashEntryId",
                table: "SupportingDocuments",
                column: "CashEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportingDocuments_UploadedAtUtc",
                table: "SupportingDocuments",
                column: "UploadedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_SupportingDocuments_UploadedByMemberId",
                table: "SupportingDocuments",
                column: "UploadedByMemberId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SupportingDocuments");
        }
    }
}
