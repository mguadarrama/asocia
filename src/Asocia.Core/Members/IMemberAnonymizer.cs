namespace Asocia.Core.Members;

// Borrado de los datos personales de un exsocio (derecho de supresión del
// RGPD) conservando la contabilidad. La implementación vive en
// Infrastructure/Members y trabaja siempre en una transacción.
public interface IMemberAnonymizer
{
    Task AnonymizeAsync(int memberId, int adminMemberId, CancellationToken ct = default);

    // Varias anonimizaciones en una sola transacción (botón «Anonimizar
    // todos»). Si una falla, no se guarda ninguna.
    Task<int> AnonymizeManyAsync(
        IReadOnlyCollection<int> memberIds,
        int adminMemberId,
        CancellationToken ct = default);
}
