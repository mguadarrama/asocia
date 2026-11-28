namespace Asocia.Core.Banking;

public enum BankTransactionStatus
{
    Unreviewed,
    Matched,
    NotAFee,
    Ignored,

    // Clasificado por el libro de caja. Al final para no cambiar el valor de
    // los estados que ya existian (se guardan como string).
    Categorized,
}
