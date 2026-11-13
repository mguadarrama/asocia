namespace Asocia.Core.Members;

// Orden natural para el listado de socios: las secuencias de dígitos se
// comparan como números («2/1» va antes que «10/1»), el resto por ordinal.
// Los nulos van al final (los socios sin alias). Función pura para poder
// probarla sin base de datos (SQLite no ordena así solo).
public sealed class NaturalStringComparer : IComparer<string?>
{
    public static readonly NaturalStringComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return 1;
        }

        if (y is null)
        {
            return -1;
        }

        var i = 0;
        var j = 0;
        while (i < x.Length && j < y.Length)
        {
            var dx = char.IsAsciiDigit(x[i]);
            var dy = char.IsAsciiDigit(y[j]);
            if (dx && dy)
            {
                var ix = i;
                while (ix < x.Length && char.IsAsciiDigit(x[ix]))
                {
                    ix++;
                }

                var jx = j;
                while (jx < y.Length && char.IsAsciiDigit(y[jx]))
                {
                    jx++;
                }

                // Sin ceros a la izquierda: más dígitos = número mayor.
                var nx = x.Substring(i, ix - i).TrimStart('0');
                var ny = y.Substring(j, jx - j).TrimStart('0');
                if (nx.Length != ny.Length)
                {
                    return nx.Length.CompareTo(ny.Length);
                }

                var cmp = string.Compare(nx, ny, StringComparison.Ordinal);
                if (cmp != 0)
                {
                    return cmp;
                }

                // Mismo valor: menos ceros a la izquierda primero.
                if (ix - i != jx - j)
                {
                    return (ix - i).CompareTo(jx - j);
                }

                i = ix;
                j = jx;
            }
            else
            {
                var cmp = x[i].CompareTo(y[j]);
                if (cmp != 0)
                {
                    return cmp;
                }

                i++;
                j++;
            }
        }

        if (i < x.Length)
        {
            return 1;
        }

        if (j < y.Length)
        {
            return -1;
        }

        return 0;
    }
}
