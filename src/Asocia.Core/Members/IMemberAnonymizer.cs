namespace Asocia.Core.Members;

// Borrado de los datos personales de un exsocio (derecho de supresión del
// RGPD) conservando la contabilidad. La implementación vive en
// Infrastructure/Members y trabaja siempre en una transacción.
public interface IMemberAnonymizer
{
    // atMemberRequest: el administrador ha marcado que el exsocio pidió que
    // se borren sus datos (derecho de supresión). Solo con esa marca se
    // permite adelantar la anonimización al plazo de conservación; sin ella,
    // el socio tiene que haberlo superado.
    Task AnonymizeAsync(
        int memberId,
        int adminMemberId,
        bool atMemberRequest = false,
        CancellationToken ct = default);

    // Igual que el anterior, con el comando del formulario: incluye el
    // número de socio escrito para confirmar, que el servicio revalida.
    Task AnonymizeAsync(
        MemberAnonymizationCommand command,
        CancellationToken ct = default);

    // Varias anonimizaciones en una sola transacción (botón «Anonimizar
    // todos»). Si una falla, no se guarda ninguna.
    Task<int> AnonymizeManyAsync(
        IReadOnlyCollection<int> memberIds,
        int adminMemberId,
        CancellationToken ct = default);
}
