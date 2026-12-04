namespace Asocia.Web.Api.Settings;

// Codigos estables de error del modulo de ajustes. Van en ingles, con
// puntos y nunca se traducen: React elige el texto a partir del codigo.
// El prefijo "settings." cubre ajustes, roles, privacidad y la cola de
// emails (Ajustes → Emails), igual que el modulo.
public static class SettingsErrorCodes
{
    // Ajustes de la asociacion.
    public const string NameRequired = "settings.name_required";
    public const string NameTooLong = "settings.name_too_long";
    public const string ShortNameTooLong = "settings.short_name_too_long";
    public const string TaxIdTooLong = "settings.tax_id_too_long";
    public const string ContactEmailTooLong = "settings.contact_email_too_long";
    public const string ContactEmailInvalid = "settings.contact_email_invalid";
    public const string CultureInvalid = "settings.culture_invalid";
    public const string EntityKindInvalid = "settings.entity_kind_invalid";
    public const string TimeZoneInvalid = "settings.time_zone_invalid";
    public const string AnonymizeAfterYearsInvalid =
        "settings.anonymize_after_years_invalid";
    public const string LogoTooBig = "settings.logo_too_big";
    public const string LogoInvalidType = "settings.logo_invalid_type";

    // Código común de la API (no lleva prefijo de módulo): el cuerpo de la
    // petición supera el límite del endpoint.
    public const string RequestTooLarge = "request.too_large";

    // Roles y cuentas tecnicas.
    public const string MemberNotFound = "settings.member_not_found";
    public const string LastAdmin = "settings.last_admin";
    public const string SystemAccountOnlyAdmin = "settings.system_account_only_admin";
    public const string SystemAccountNotFound = "settings.system_account_not_found";
    public const string NotSystemAccount = "settings.not_system_account";
    public const string EmailTaken = "settings.email_taken";
    public const string OwnAccount = "settings.own_account";
    public const string SystemAccountHasData = "settings.system_account_has_data";
    public const string NotAdmin = "settings.not_admin";
    public const string AlreadySystemAccount = "settings.already_system_account";
    public const string MemberHasData = "settings.member_has_data";

    // Privacidad y anonimizacion.
    public const string ConfirmationMismatch = "settings.confirmation_mismatch";
    public const string PrivacyNoticeTooLong = "settings.privacy_notice_too_long";
    public const string MemberNotLeft = "settings.member_not_left";
    public const string MemberAlreadyAnonymized = "settings.member_already_anonymized";
    public const string AnonymizationAdminInvalid =
        "settings.anonymization_admin_invalid";
    public const string NotAMember = "settings.not_a_member";
    public const string RetentionNotElapsed = "settings.retention_not_elapsed";
}
