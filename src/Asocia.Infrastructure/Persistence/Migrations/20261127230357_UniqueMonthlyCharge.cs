using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Asocia.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UniqueMonthlyCharge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsRecurring",
                table: "FeeCharges",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            // Las cuotas mensuales que ya existen se reconocen por su
            // concepto neutro «yyyy-MM», que solo escribe
            // RecurringFeeService. Las cuotas periódicas generadas a mano
            // llevan un concepto con el nombre del tipo y no se marcan.
            migrationBuilder.Sql(
                """
                UPDATE FeeCharges
                SET IsRecurring = 1
                WHERE PeriodStart IS NOT NULL
                  AND length(Concept) = 7
                  AND Concept GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]'
                  AND substr(Concept, 6, 2) BETWEEN '01' AND '12';
                """);

            // Antes de crear el índice hay que resolver los duplicados que
            // haya dejado el fallo antiguo (mismo socio y mes con dos
            // tipos). No se borra ninguna fila ni ningún pago: se conserva
            // la cuota con más pagos (o la más antigua si empatan) y se
            // anulan las demás, que siguen visibles y conservan sus pagos.
            migrationBuilder.Sql(
                """
                UPDATE FeeCharges
                SET CancelledAtUtc = CURRENT_TIMESTAMP,
                    CancelReason = 'Duplicado de la migración'
                WHERE IsRecurring = 1
                  AND PeriodStart IS NOT NULL
                  AND CancelledAtUtc IS NULL
                  AND Id NOT IN (
                      SELECT Id FROM (
                          SELECT fc.Id,
                                 ROW_NUMBER() OVER (
                                     PARTITION BY fc.MemberId, fc.PeriodStart
                                     ORDER BY (
                                         SELECT COUNT(*) FROM FeePayments p
                                         WHERE p.FeeChargeId = fc.Id
                                     ) DESC,
                                     fc.Id
                                 ) AS RowNumber
                          FROM FeeCharges fc
                          WHERE fc.IsRecurring = 1
                            AND fc.PeriodStart IS NOT NULL
                            AND fc.CancelledAtUtc IS NULL
                      )
                      WHERE RowNumber = 1
                  );
                """);

            migrationBuilder.CreateIndex(
                name: "IX_FeeCharges_Member_Period_Monthly",
                table: "FeeCharges",
                columns: new[] { "MemberId", "PeriodStart" },
                unique: true,
                filter: "IsRecurring = 1 AND PeriodStart IS NOT NULL AND CancelledAtUtc IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_FeeCharges_Member_Period_Monthly",
                table: "FeeCharges");

            migrationBuilder.DropColumn(
                name: "IsRecurring",
                table: "FeeCharges");
        }
    }
}
