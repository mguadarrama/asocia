namespace Asocia.Core.Fees;

// Datos de la entidad que se copian en un recibo, y la fecha de emisión en
// la zona horaria de la asociación (la del año del número).
public sealed record ReceiptIssuer(
    string EntityName,
    string? EntityTaxId,
    string? DefaultCulture,
    DateOnly IssuedOn);

// Puerto de salida con los datos del emisor de un recibo. Lo implementa
// EfReceiptIssuerProvider leyendo los ajustes con el AsociaDbContext del
// scope (dentro de la transacción de la emisión, sin crear la fila): si
// todavía no hay ajustes, el nombre sale vacío y la zona es la de por
// defecto (AssociationTimeZones.Pinned).
public interface IReceiptIssuerProvider
{
    Task<ReceiptIssuer> GetAsync(DateTime issuedAtUtc, CancellationToken ct = default);
}
