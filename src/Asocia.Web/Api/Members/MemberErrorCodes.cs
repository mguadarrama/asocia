namespace Asocia.Web.Api.Members;

// Codigos estables de error del modulo de socios. React elige el texto con
// el codigo; nunca se devuelven frases traducidas. La lista completa esta
// documentada en docs/agentes/socios-plataforma.md.
public static class MemberErrorCodes
{
    // El socio no existe o es una cuenta tecnica (las cuentas tecnicas no
    // son socios y dan 404, igual que en las paginas).
    public const string NotFound = "members.not_found";

    // Baja rechazada: es el ultimo administrador activo.
    public const string LastActiveAdmin = "members.last_active_admin";

    // El CSV no se puede leer o no trae todas las cabeceras.
    public const string InvalidHeaders = "members.invalid_headers";

    // El CSV esta vacio o no tiene ninguna fila de datos.
    public const string EmptyFile = "members.empty_file";

    // La vista previa ha caducado o el token no vale.
    public const string ImportExpired = "members.import_expired";

    // Código común de la API (no lleva prefijo de módulo): el cuerpo de la
    // petición supera el límite del endpoint.
    public const string RequestTooLarge = "request.too_large";

    // Estados del registro que impiden la accion.
    public const string AlreadyExists = "members.already_exists";
    public const string AlreadyLeft = "members.already_left";
    public const string AlreadyActive = "members.already_active";
    public const string Anonymized = "members.anonymized";

    // Anonimizacion (RGPD).
    public const string ConfirmationMismatch = "members.confirmation_mismatch";
    public const string NotLeft = "members.not_left";
    public const string AlreadyAnonymized = "members.already_anonymized";
    public const string RetentionNotElapsed = "members.retention_not_elapsed";
    public const string AdminNotActive = "members.admin_not_active";

    // Conversion en cuenta tecnica.
    public const string NotAdmin = "members.not_admin";
    public const string MemberHasData = "members.member_has_data";
    public const string SystemAccountError = "members.system_account_error";
}
