namespace Asocia.Core.Members;

// Aviso al email antiguo cuando se cambia el correo de una persona con
// cargo. La implementacion vive en la web porque compone el email con los
// textos del modulo; el registro de socios solo sabe cuando toca avisar.
public interface IMemberEmailChangeNotifier
{
    Task NotifyAsync(Member member, string oldEmail, CancellationToken ct = default);
}
