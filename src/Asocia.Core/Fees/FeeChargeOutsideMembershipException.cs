namespace Asocia.Core.Fees;

// El mes pedido cae antes del alta o después de la baja del socio. Las
// páginas lo traducen; el mensaje es solo para los tests y el registro.
public sealed class FeeChargeOutsideMembershipException(int memberId, DateOnly month)
    : InvalidOperationException(
        $"El mes {month:yyyy-MM} está fuera del periodo de alta del socio {memberId}.")
{
    public int MemberId { get; } = memberId;

    public DateOnly Month { get; } = month;
}
