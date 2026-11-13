namespace Asocia.Web.Pages.Ledger.CashAccounts;

// Datos de alta y edicion de una caja de efectivo. El nombre es unico y de
// 100 caracteres como maximo; el saldo inicial se escribe como texto para
// aceptar coma o punto.
public sealed class CashAccountInput
{
    public string Name { get; set; } = "";

    public string? OpeningBalanceText { get; set; }

    public DateOnly? OpeningDate { get; set; }

    public bool IsActive { get; set; } = true;
}
