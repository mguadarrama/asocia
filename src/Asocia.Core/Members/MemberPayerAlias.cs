namespace Asocia.Core.Members;

// Otros nombres con los que llegan los pagos de un socio (su pareja,
// una empresa...). Se aprenden al confirmar emparejamientos.
public sealed class MemberPayerAlias
{
    public int Id { get; set; }

    public int MemberId { get; set; }

    private string _text = "";

    public string Text
    {
        get => _text;
        set => _text = value.Trim().ToLowerInvariant();
    }

    public Member? Member { get; set; }
}
