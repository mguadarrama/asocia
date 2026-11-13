namespace Asocia.Core.Ledger;

// Que texto guarda la regla aprendida al clasificar un movimiento.
public enum RuleScope
{
    // No aprender nada esta vez.
    None,

    // Coincidir con Moviment y Mes dades.
    MovementAndDetails,

    // Coincidir solo con Moviment.
    MovementOnly,
}
