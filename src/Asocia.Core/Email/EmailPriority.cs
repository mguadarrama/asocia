namespace Asocia.Core.Email;

// Excepcion a la regla de guardar los enums como texto: la cola ordena
// por Priority en SQL (ORDER BY Priority) para que los enlaces magicos
// salgan antes que los avisos masivos. Como texto, "Bulk" < "High" <
// "Normal" y saldrian primero los masivos; como entero, 0 < 1 < 2.
public enum EmailPriority
{
    High = 0,
    Normal = 1,
    Bulk = 2,
}
