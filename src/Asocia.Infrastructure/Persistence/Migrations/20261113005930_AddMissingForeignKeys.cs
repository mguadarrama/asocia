using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMissingForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_MemberHistoryEntries_ByMemberId",
                table: "MemberHistoryEntries",
                column: "ByMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_FeePayments_BankTransactionId",
                table: "FeePayments",
                column: "BankTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_FeePayments_RecordedByMemberId",
                table: "FeePayments",
                column: "RecordedByMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_BankTransactions_ReviewedByMemberId",
                table: "BankTransactions",
                column: "ReviewedByMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_BankStatementImports_ImportedByMemberId",
                table: "BankStatementImports",
                column: "ImportedByMemberId");

            migrationBuilder.AddForeignKey(
                name: "FK_BankStatementImports_Members_ImportedByMemberId",
                table: "BankStatementImports",
                column: "ImportedByMemberId",
                principalTable: "Members",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BankTransactions_Members_ReviewedByMemberId",
                table: "BankTransactions",
                column: "ReviewedByMemberId",
                principalTable: "Members",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FeePayments_BankTransactions_BankTransactionId",
                table: "FeePayments",
                column: "BankTransactionId",
                principalTable: "BankTransactions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FeePayments_Members_RecordedByMemberId",
                table: "FeePayments",
                column: "RecordedByMemberId",
                principalTable: "Members",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MemberHistoryEntries_Members_ByMemberId",
                table: "MemberHistoryEntries",
                column: "ByMemberId",
                principalTable: "Members",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BankStatementImports_Members_ImportedByMemberId",
                table: "BankStatementImports");

            migrationBuilder.DropForeignKey(
                name: "FK_BankTransactions_Members_ReviewedByMemberId",
                table: "BankTransactions");

            migrationBuilder.DropForeignKey(
                name: "FK_FeePayments_BankTransactions_BankTransactionId",
                table: "FeePayments");

            migrationBuilder.DropForeignKey(
                name: "FK_FeePayments_Members_RecordedByMemberId",
                table: "FeePayments");

            migrationBuilder.DropForeignKey(
                name: "FK_MemberHistoryEntries_Members_ByMemberId",
                table: "MemberHistoryEntries");

            migrationBuilder.DropIndex(
                name: "IX_MemberHistoryEntries_ByMemberId",
                table: "MemberHistoryEntries");

            migrationBuilder.DropIndex(
                name: "IX_FeePayments_BankTransactionId",
                table: "FeePayments");

            migrationBuilder.DropIndex(
                name: "IX_FeePayments_RecordedByMemberId",
                table: "FeePayments");

            migrationBuilder.DropIndex(
                name: "IX_BankTransactions_ReviewedByMemberId",
                table: "BankTransactions");

            migrationBuilder.DropIndex(
                name: "IX_BankStatementImports_ImportedByMemberId",
                table: "BankStatementImports");
        }
    }
}
