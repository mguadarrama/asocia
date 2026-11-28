using Asocia.Core.Banking;

namespace Asocia.Core.Ledger;

// Orden de los movimientos de una cuenta por fecha y, dentro de cada dia, por
// la cadena que forman sus saldos: el siguiente es el cuyo Balance es el de
// el anterior mas su importe. El extracto de CaixaBank viene del mas reciente
// al mas antiguo, asi que el Id (orden de importacion) no sirve para saber
// cual cierra el dia.
//
// Es puro y sin EF para que lo compartan el informe «Estado de cuentas» y el
// panel de Inicio: los dos tienen que decir el mismo saldo.
public static class BalanceChain
{
    // Devuelve todos los movimientos ordenados. Si el dia de un movimiento no
    // se puede reconstruir, ese dia se ordena por Id (orden de importacion) y
    // se marca chainBroken. balanceMissing avisa de algun movimiento sin
    // saldo importado.
    public static List<BankTransaction> Order(
        IEnumerable<BankTransaction> transactions,
        out bool chainBroken,
        out bool balanceMissing)
    {
        var all = transactions.ToList();
        chainBroken = false;
        balanceMissing = all.Any(t => t.Balance is null);

        var ordered = new List<BankTransaction>(all.Count);
        foreach (var day in all
            .GroupBy(t => t.BookingDate)
            .OrderBy(group => group.Key))
        {
            var dayTransactions = day.ToList();
            if (dayTransactions.Count == 1)
            {
                ordered.Add(dayTransactions[0]);
                continue;
            }

            if (TryOrderDay(dayTransactions, out var dayOrder))
            {
                ordered.AddRange(dayOrder);
            }
            else
            {
                chainBroken = true;
                ordered.AddRange(dayTransactions.OrderBy(t => t.Id));
            }
        }

        return ordered;
    }

    // Reconstruye el orden de un dia: 'next' va despues de 'prev' cuando su
    // Balance es el de 'prev' mas su propio Amount. Tiene que quedar una
    // cadena unica que pase por todos los movimientos del dia.
    private static bool TryOrderDay(
        List<BankTransaction> transactions, out List<BankTransaction> ordered)
    {
        ordered = [];
        if (transactions.Any(t => t.Balance is null))
        {
            return false;
        }

        var successors = new Dictionary<int, int>();
        var predecessors = new Dictionary<int, int>();
        foreach (var next in transactions)
        {
            var previous = transactions
                .Where(candidate => candidate.Id != next.Id
                    && candidate.Balance!.Value + next.Amount == next.Balance!.Value)
                .ToList();
            if (previous.Count > 1)
            {
                return false;
            }

            if (previous.Count == 1)
            {
                var predecessor = previous[0];
                if (successors.ContainsKey(predecessor.Id)
                    || predecessors.ContainsKey(next.Id))
                {
                    return false;
                }

                successors[predecessor.Id] = next.Id;
                predecessors[next.Id] = predecessor.Id;
            }
        }

        var starts = transactions
            .Where(t => !predecessors.ContainsKey(t.Id))
            .ToList();
        if (starts.Count != 1)
        {
            return false;
        }

        var byId = transactions.ToDictionary(t => t.Id);
        var current = starts[0];
        var seen = new HashSet<int>();
        while (true)
        {
            if (!seen.Add(current.Id))
            {
                return false;
            }

            ordered.Add(current);
            if (!successors.TryGetValue(current.Id, out var nextId))
            {
                break;
            }

            current = byId[nextId];
        }

        return ordered.Count == transactions.Count;
    }
}
