using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;

namespace Asocia.Infrastructure.Settings;

// Adaptador de SystemAccountService (módulo de socios) para Ajustes → Roles:
// mantiene las reglas donde están y quita el AsociaDbContext de la página.
public sealed class SystemAccountManagementService(
    AsociaDbContext db, TimeProvider timeProvider) : ISystemAccountManagementService
{
    public async Task<SystemAccountError> CreateAsync(
        string? firstName, string? email, CancellationToken ct = default) =>
        (await CreateAccountAsync(firstName, email, ct)).Error;

    public async Task<SystemAccountCreation> CreateAccountAsync(
        string? firstName, string? email, CancellationToken ct = default)
    {
        var (member, error) = await SystemAccountService.CreateAsync(
            db, timeProvider, firstName, email, ct);
        return new SystemAccountCreation(error, member?.Id);
    }

    public Task<SystemAccountError> SetActiveAsync(
        int memberId, bool active, int? currentMemberId, CancellationToken ct = default) =>
        SystemAccountService.SetActiveAsync(
            db, timeProvider, memberId, active, currentMemberId, ct);

    public Task<SystemAccountError> DeleteAsync(
        int memberId, int? currentMemberId, CancellationToken ct = default) =>
        SystemAccountService.DeleteAsync(db, memberId, currentMemberId, ct);
}
