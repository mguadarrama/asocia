using Asocia.Core.Members;

namespace Asocia.Infrastructure.Members;

// Nombres de antes de la tarea 272 para los valores del registro
// anonimizado, que usan los tests de integración. El caso de uso es
// MemberAnonymizationService (Core) y los valores viven en
// MemberAnonymization. Se puede retirar en la tarea 276.
public static class MemberAnonymizer
{
    public const string AnonymizedFirstName = MemberAnonymization.AnonymizedFirstName;

    public static string AnonymizedLastName(int? memberNumber) =>
        MemberAnonymization.AnonymizedLastName(memberNumber);

    public static string AnonymousEmail(int memberId) =>
        MemberAnonymization.AnonymousEmail(memberId);
}
