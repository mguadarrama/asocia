using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Asocia.Infrastructure.Persistence;

// Guarda los decimal como centimos (INTEGER) con redondeo bancario a 2 decimales.
// SQLite no suma ni ordena bien los decimal.
public sealed class MoneyCentsConverter() : ValueConverter<decimal, long>(
    value => (long)Math.Round(value * 100, MidpointRounding.ToEven),
    cents => cents / 100m);

public sealed class NullableMoneyCentsConverter() : ValueConverter<decimal?, long?>(
    value => value.HasValue ? (long?)Math.Round(value.Value * 100, MidpointRounding.ToEven) : null,
    cents => cents.HasValue ? cents.Value / 100m : null);
