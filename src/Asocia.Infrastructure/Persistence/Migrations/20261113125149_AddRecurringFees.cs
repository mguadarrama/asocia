using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRecurringFees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "RecurringFeeAmount",
                table: "Members",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecurringFeeTypeId",
                table: "Members",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DueDay",
                table: "FeeTypes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<int>(
                name: "EarlyPaymentDays",
                table: "FeeTypes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.CreateIndex(
                name: "IX_Members_RecurringFeeTypeId",
                table: "Members",
                column: "RecurringFeeTypeId");

            migrationBuilder.AddForeignKey(
                name: "FK_Members_FeeTypes_RecurringFeeTypeId",
                table: "Members",
                column: "RecurringFeeTypeId",
                principalTable: "FeeTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Members_FeeTypes_RecurringFeeTypeId",
                table: "Members");

            migrationBuilder.DropIndex(
                name: "IX_Members_RecurringFeeTypeId",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "RecurringFeeAmount",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "RecurringFeeTypeId",
                table: "Members");

            migrationBuilder.DropColumn(
                name: "DueDay",
                table: "FeeTypes");

            migrationBuilder.DropColumn(
                name: "EarlyPaymentDays",
                table: "FeeTypes");
        }
    }
}
