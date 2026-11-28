namespace Asocia.Core.Banking.Matching;

// Palabras que el emparejador ignora al comparar el texto del movimiento
// con los nombres de los socios. Están en un solo fichero de datos (este)
// y no repartidas por el código: para ampliar la lista basta añadir líneas
// aquí, en mayúsculas y sin acentos (el normalizador las trata igual).
//
// - MovementWords: tipos de movimiento de CaixaBank y palabras de banca en
//   catalán y castellano; lo que queda tras quitarlas suele ser el
//   ordenante. También sirven para no aprender alias de basura: un alias
//   tiene que traer al menos una palabra que no sea de esta lista.
// - FillerWords: palabras vacías de nombres (DE, DEL, LA...) y de
//   conceptos; aparecen en apellidos ("Puig del Soler") y no identifican.
// - SOCI/SOCIO/NUM no están en ninguna: hacen falta para detectar el
//   número de socio.
public static class MatchingStopwords
{
    public static readonly string[] MovementWords =
    [
        "TRANSF", "TRANSFER", "TRANSFERENCIA", "TRASPAS", "TRASPASO",
        "IMMEDIATA", "INMEDIATA", "REBUT", "RECIBO", "REBUTS",
        "QUOTA", "QUOTES", "CUOTA", "CUOTAS",
        "AL", "SEU", "SEVA", "FAVOR", "SU", "SUS",
        "INGRES", "INGRESO", "INGRESSOS", "ABONO", "ABONAMENT",
        "PAGAMENT", "PAGO", "PAGAMENTS", "PAGOS", "COBRAMENT", "COBRO",
        "DEVOLUCIO", "DEVOLUCION", "RETORN", "REEMBORSAMENT",
        "COMISSIO", "COMISION", "RECARREC", "RECARGO",
        "DOMICILIACIO", "DOMICILIACION", "DOMICILIAT", "DOMICILIADO",
        "EFECTIU", "EFECTIVO", "METALLIC", "METALICO",
        "BANC", "BANCO", "BANCARI", "BANCARIO", "CAIXA",
    ];

    public static readonly string[] FillerWords =
    [
        "DE", "DEL", "DELS", "LA", "LES", "EL", "ELS",
        "I", "Y", "E", "EN", "A", "AMB", "CON", "PER", "POR",
        "PARA", "UN", "UNA", "UNO", "UNS", "UNES", "UNOS", "UNAS",
        "LOS", "LAS", "LO", "L", "D",
    ];

    public static readonly string[] Words =
        [.. MovementWords, .. FillerWords];
}
