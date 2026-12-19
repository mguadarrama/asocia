using Asocia.Core.Banking;

namespace Asocia.Infrastructure.Banking.Parsers;

// Fachada de la regla de saldos, que vive en Core (BankStatementRules) para
// que el caso de uso de importación la use sin depender de Infrastructure.
// Se mantiene para los tests de los parsers.
public static class BalanceChecker
{
    public static int? FirstIncoherentRow(IReadOnlyList<ParsedTransaction> transactions) =>
        BankStatementRules.FirstIncoherentRow(transactions);
}
