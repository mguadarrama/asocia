namespace Asocia.Core.Banking.Matching;

// Función pura: recibe un movimiento y los socios candidatos (activos, con
// sus alias y sus deudas pendientes) y devuelve como mucho las 3 mejores
// sugerencias ordenadas por puntuación. Sin base de datos: los candidatos
// los carga quien llama, una sola vez por petición. Singleton.
public interface IPaymentMatcher
{
    IReadOnlyList<PaymentSuggestion> Suggest(
        BankTransaction transaction,
        IReadOnlyList<PaymentCandidate> candidates);
}
