using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Asocia.Infrastructure.Persistence;

// SQLite devuelve los DateTime con Kind = Unspecified. Al leer se marca
// como UTC. Al guardar, el conversor deja el valor tal cual para no romper
// la traduccion a SQL de los filtros sobre fechas (Where, OrderBy...);
// los valores con Kind = Local los rechaza AsociaDbContext al guardar.
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    model => model,
    provider => DateTime.SpecifyKind(provider, DateTimeKind.Utc));

public sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
    model => model,
    provider => provider.HasValue ? DateTime.SpecifyKind(provider.Value, DateTimeKind.Utc) : null);
