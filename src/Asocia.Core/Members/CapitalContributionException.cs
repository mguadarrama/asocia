namespace Asocia.Core.Members;

// Motivos por los que no se puede leer o escribir el capital social. El
// servicio devuelve codigos; la API los convierte en codigos estables
// (capital.disabled, capital.negative_balance...) y React los traduce.
public enum CapitalErrorCode
{
    // La entidad de la instalacion es una asociacion: el capital social no
    // esta activo y ninguna ruta del modulo responde con datos.
    Disabled,

    // El socio no existe o es una cuenta tecnica.
    MemberNotFound,

    // El movimiento no existe o no es de ese socio.
    ContributionNotFound,

    // La operacion dejaria el saldo del socio por debajo de cero. Los
    // movimientos no se pueden borrar ni corregir si el socio ya no tiene
    // capital suficiente.
    NegativeBalance,

    // Entradas invalidas que la API ya filtra antes: el servicio las vuelve
    // a comprobar porque la peticion se puede manipular.
    AmountZero,
    AmountDecimals,
    ConceptTooLong,
}

public sealed class CapitalContributionException(CapitalErrorCode code)
    : InvalidOperationException($"El capital social no admite la operacion: {code}.")
{
    public CapitalErrorCode Code { get; } = code;
}
