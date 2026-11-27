namespace Asocia.Core.Fees;

// Motivos de anulación que el código necesita reconocer después. Se guardan
// en FeeCharge.CancelReason; el texto no se enseña al usuario tal cual.
public static class FeeCancelReasons
{
    // Mes posterior a una baja: lo anula la baja o la corrección de la baja
    // y se rehabilita si el socio vuelve a estar de alta en ese mes. Una
    // anulación hecha a mano no se rehabilita nunca.
    public const string AfterLeave = "Posterior a la baja";

    // Duplicados que la migración UniqueMonthlyCharge resuelve antes de
    // crear el índice. No lo usa la aplicación.
    public const string MigrationDuplicate = "Duplicado de la migración";
}
