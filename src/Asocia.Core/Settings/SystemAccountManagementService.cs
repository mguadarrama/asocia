using Asocia.Core.Members;

namespace Asocia.Core.Settings;

// Caso de uso de Ajustes → Roles para las cuentas técnicas. Las reglas
// viven en SystemAccountManager (módulo de socios); este servicio solo las
// expone con los códigos de SystemAccountError.
public sealed class SystemAccountManagementService(SystemAccountManager accounts)
    : ISystemAccountManagementService
{
    public async Task<SystemAccountError> CreateAsync(
        string? firstName, string? email, CancellationToken ct = default) =>
        (await CreateAccountAsync(firstName, email, ct)).Error;

    public async Task<SystemAccountCreation> CreateAccountAsync(
        string? firstName, string? email, CancellationToken ct = default)
    {
        var (member, error) = await accounts.CreateAsync(firstName, email, ct);
        return new SystemAccountCreation(error, member?.Id);
    }

    public Task<SystemAccountError> SetActiveAsync(
        int memberId, bool active, int? currentMemberId, CancellationToken ct = default) =>
        accounts.SetActiveAsync(memberId, active, currentMemberId, ct);

    public Task<SystemAccountError> DeleteAsync(
        int memberId, int? currentMemberId, CancellationToken ct = default) =>
        accounts.DeleteAsync(memberId, currentMemberId, ct);
}
