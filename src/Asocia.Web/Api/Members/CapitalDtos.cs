using Asocia.Core.Members;

namespace Asocia.Web.Api.Members;

// Codigos estables del capital social (modulo de cooperativas). React elige
// el texto con el codigo; nunca se devuelven frases traducidas.
public static class CapitalErrorCodes
{
    // La entidad de la instalacion no es una cooperativa: el modulo no esta
    // activo. No es un 500: es un estado de la instalacion.
    public const string Disabled = "capital.disabled";

    public const string NotFound = "capital.not_found";

    // La operacion dejaria el saldo del socio por debajo de cero.
    public const string NegativeBalance = "capital.negative_balance";

    // Entrada invalida que la API no habia filtrado (peticion manipulada).
    // Los formularios reciben antes validation.failed con su campo.
    public const string Invalid = "capital.invalid";
}

// Un movimiento de capital social tal como lo devuelve la API.
public sealed record CapitalEntryResponse(
    int Id,
    DateOnly EntryDate,
    decimal Amount,
    string? Concept,
    int? RecordedByMemberId,
    string? RecordedByName,
    DateTime CreatedAtUtc);

// El capital de un socio: sus movimientos y el saldo.
public sealed record MemberCapitalResponse(
    int MemberId,
    decimal Balance,
    IReadOnlyList<CapitalEntryResponse> Entries);

// El total de cada socio en el listado general.
public sealed record CapitalMemberBalanceResponse(
    int MemberId,
    int? MemberNumber,
    string FullName,
    decimal Balance);

// Listado general: total por socio y total de la entidad.
public sealed record CapitalOverviewResponse(
    IReadOnlyList<CapitalMemberBalanceResponse> Items,
    decimal Total);

// Alta y correccion. EntryDate y Amount son nullables para devolver
// validation.failed por campo; el servicio los revalida igualmente.
public sealed record CapitalEntryRequest(
    DateOnly? EntryDate,
    decimal? Amount,
    string? Concept)
{
    public CapitalEntryCommand ToCommand(int memberId, int? recordedByMemberId) =>
        new(
            memberId,
            EntryDate!.Value,
            Amount!.Value,
            Concept,
            recordedByMemberId);
}

internal static class CapitalMapper
{
    public static CapitalEntryResponse ToResponse(CapitalEntry entry) =>
        new(
            entry.Id,
            entry.EntryDate,
            entry.Amount,
            entry.Concept,
            entry.RecordedByMemberId,
            entry.RecordedByName,
            entry.CreatedAtUtc);

    public static MemberCapitalResponse ToResponse(MemberCapital capital) =>
        new(
            capital.MemberId,
            capital.Balance,
            [.. capital.Entries.Select(ToResponse)]);

    public static CapitalOverviewResponse ToResponse(CapitalOverview overview) =>
        new(
            [
                .. overview.Items.Select(item => new CapitalMemberBalanceResponse(
                    item.MemberId, item.MemberNumber, item.FullName, item.Balance)),
            ],
            overview.Total);
}
