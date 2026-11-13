namespace Asocia.Core.Ledger;

// Resultado de IAccountStatementReport. Todos los importes van en el signo
// natural del dinero: los gastos se guardan en positivo (como magnitud) y
// los traspasos con su signo neto.
public sealed record AccountStatementReport(
    DateOnly From,
    DateOnly To,
    IReadOnlyList<AccountBalance> BankBalances,
    IReadOnlyList<AccountBalance> CashBalances,
    IReadOnlyList<MonthlyStatement> Months,
    IReadOnlyList<CategoryTotal> IncomeTotals,
    IReadOnlyList<CategoryTotal> ExpenseTotals,
    decimal Transfers,
    IReadOnlyList<MonthDetail> Details,
    IReadOnlyList<AccountStatementWarning> Warnings)
{
    public decimal OpeningBank => BankBalances.Sum(b => b.Opening);

    public decimal ClosingBank => BankBalances.Sum(b => b.Closing);

    public decimal OpeningCash => CashBalances.Sum(b => b.Opening);

    public decimal ClosingCash => CashBalances.Sum(b => b.Closing);

    public decimal OpeningTotal => OpeningBank + OpeningCash;

    public decimal ClosingTotal => ClosingBank + ClosingCash;
}

// Saldo de una cuenta (banco o caja) al inicio y al cierre del periodo.
public sealed record AccountBalance(string Name, decimal Opening, decimal Closing);

// Una fila del resumen mensual. Cada mes incluye los ingresos, los gastos,
// los traspasos (neto) y el saldo al cierre; los importes de gastos van en
// positivo y los traspasos con su signo.
public sealed record MonthlyStatement(
    DateOnly Month,
    decimal BankIncomes,
    decimal BankExpenses,
    decimal BankTransfers,
    decimal BankClosing,
    decimal CashIncomes,
    decimal CashExpenses,
    decimal CashTransfers,
    decimal CashClosing)
{
    public decimal Incomes => BankIncomes + CashIncomes;

    public decimal Expenses => BankExpenses + CashExpenses;

    public decimal Transfers => BankTransfers + CashTransfers;

    public decimal Closing => BankClosing + CashClosing;
}

public enum CategoryTotalKind
{
    // Categoria propia de la asociacion (Name tiene su nombre).
    Category,

    // Ingresos de cuotas: los movimientos Matched del banco y los cobros de
    // cuota en efectivo, agrupados en una sola fila.
    MemberFees,

    // Movimientos sin categoria.
    Unclassified,
}

public sealed record CategoryTotal(CategoryTotalKind Kind, string? Name, decimal Amount);

public enum AccountStatementWarningKind
{
    // Un dia con varios movimientos cuyo orden no se ha podido reconstruir
    // con los saldos: se ha usado el orden de importacion (Id).
    BankChainNotReconstructed,

    // Hay movimientos del banco sin saldo (Balance null).
    BankBalanceMissing,
}

// Aviso del informe. El texto se traduce en la pagina a partir de Kind;
// AccountName dice a que cuenta se refiere.
public sealed record AccountStatementWarning(
    AccountStatementWarningKind Kind,
    string AccountName);

// Movimiento del banco en el detalle del mes. MemberAlias/MemberFullName
// solo tienen valor cuando el movimiento esta emparejado con una cuota;
// CoverageConcepts son los conceptos de esos pagos (para componer los meses
// con el mismo formato que el listado del banco).
public sealed record BankMovementRow(
    DateOnly Date,
    string Movement,
    string Details,
    decimal Amount,
    string? MemberAlias,
    string? MemberFullName,
    IReadOnlyList<string> CoverageConcepts,
    string? CategoryName);

// Apunte de caja en el detalle del mes: categoria propia o, si es un cobro
// de cuota en efectivo, el nombre del socio.
public sealed record CashMovementRow(
    DateOnly Date,
    string Description,
    decimal Amount,
    string? CategoryName,
    string? MemberName);

public sealed record MonthDetail(
    DateOnly Month,
    IReadOnlyList<BankMovementRow> BankMovements,
    IReadOnlyList<CashMovementRow> CashMovements);
