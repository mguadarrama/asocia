namespace Asocia.Core.Members;

// Categorias de los emails del modulo de socios en la cola (OutboxMessage).
// La categoria es una cadena estable que otras consultas usan para saber de
// que va un mensaje.
public static class MemberEmailCategories
{
    public const string Invitation = "invitation";

    public const string EmailChange = "email-change";
}
