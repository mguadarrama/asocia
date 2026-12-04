using Asocia.Core.Members;
using Microsoft.AspNetCore.Http;

namespace Asocia.Web.Api.Members;

// Traduccion de los resultados y errores de validacion del modulo a
// respuestas de la API. Los errores de campo van como validation.failed
// con codigos (nunca textos); los estados globales del registro tienen su
// propio codigo estable para que React pueda reaccionar.
internal static class MembersResults
{
    // Error de validacion con una o varias reglas incumplidas.
    public static IResult FromValidation(MemberValidationException exception)
    {
        // Una unica regla que describe un estado del registro (no un campo
        // del formulario) tiene su propio codigo: AlreadyLeft, AlreadyActive,
        // Anonymized... Aunque el servicio la asocie a un campo, React no
        // debe pintarla como error de ese campo.
        if (exception.Violations is [{ Code: var code }]
            && GlobalError(code) is { } global)
        {
            return global;
        }

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var group in exception.Violations.GroupBy(v => FieldKey(v.Field)))
        {
            errors[group.Key] = [.. group.Select(v => Code(v.Code))];
        }

        return ApiResults.Validation(errors);
    }

    // La baja devuelve un codigo en lugar de lanzar: el ultimo administrador
    // activo no se puede dar de baja.
    public static IResult? FromLeaveResult(MemberRuleCode? code) => code switch
    {
        null => null,
        MemberRuleCode.LastActiveAdmin =>
            ApiResults.Conflict(MemberErrorCodes.LastActiveAdmin),
        MemberRuleCode.SystemAccount =>
            ApiResults.NotFound(MemberErrorCodes.NotFound),
        _ => ApiResults.Validation(new Dictionary<string, string[]>
        {
            ["member"] = [Code(code.Value)],
        }),
    };

    // La conversion en cuenta tecnica devuelve el motivo por el que no se
    // puede hacer; ninguno es una excepcion.
    public static IResult? FromConvertResult(SystemAccountError error) => error switch
    {
        SystemAccountError.None => null,
        SystemAccountError.NotFound => ApiResults.NotFound(MemberErrorCodes.NotFound),
        SystemAccountError.AlreadySystemAccount =>
            ApiResults.NotFound(MemberErrorCodes.NotFound),
        SystemAccountError.NotAdmin =>
            ApiResults.Conflict(MemberErrorCodes.NotAdmin),
        SystemAccountError.MemberHasData =>
            ApiResults.Conflict(MemberErrorCodes.MemberHasData),
        _ => ApiResults.Conflict(MemberErrorCodes.SystemAccountError),
    };

    private static IResult? GlobalError(MemberRuleCode code) => code switch
    {
        MemberRuleCode.InvalidHeaders =>
            ApiResults.Problem(StatusCodes.Status400BadRequest, MemberErrorCodes.InvalidHeaders),
        MemberRuleCode.EmptyFile =>
            ApiResults.Problem(StatusCodes.Status400BadRequest, MemberErrorCodes.EmptyFile),
        MemberRuleCode.AlreadyExists =>
            ApiResults.Conflict(MemberErrorCodes.AlreadyExists),
        MemberRuleCode.AlreadyLeft =>
            ApiResults.Conflict(MemberErrorCodes.AlreadyLeft),
        MemberRuleCode.AlreadyActive =>
            ApiResults.Conflict(MemberErrorCodes.AlreadyActive),
        MemberRuleCode.Anonymized =>
            ApiResults.Conflict(MemberErrorCodes.Anonymized),
        MemberRuleCode.LastActiveAdmin =>
            ApiResults.Conflict(MemberErrorCodes.LastActiveAdmin),
        MemberRuleCode.SystemAccount =>
            ApiResults.NotFound(MemberErrorCodes.NotFound),
        _ => null,
    };

    // Las claves de validation.failed van en camelCase; una regla global
    // (sin campo) usa "member".
    internal static string FieldKey(string field) =>
        field.Length == 0
            ? "member"
            : char.ToLowerInvariant(field[0]) + field[1..];

    // Mismos nombres que el enum, en snake_case y estables.
    internal static string Code(MemberRuleCode code) => code switch
    {
        MemberRuleCode.Required => "required",
        MemberRuleCode.TooLong => "too_long",
        MemberRuleCode.InvalidEmail => "invalid_email",
        MemberRuleCode.EmailRequired => "email_required",
        MemberRuleCode.EmailTaken => "email_taken",
        MemberRuleCode.EmailBelongsToSystemAccount => "email_belongs_to_system_account",
        MemberRuleCode.EmailRequiresBoard => "email_requires_board",
        MemberRuleCode.NumberTaken => "number_taken",
        MemberRuleCode.NumberOutOfRange => "number_out_of_range",
        MemberRuleCode.InvalidNumber => "invalid_number",
        MemberRuleCode.InvalidDate => "invalid_date",
        MemberRuleCode.DuplicateInFile => "duplicate_in_file",
        MemberRuleCode.AlreadyExists => "already_exists",
        MemberRuleCode.JoinedInFuture => "joined_in_future",
        MemberRuleCode.LeftInFuture => "left_in_future",
        MemberRuleCode.LeftBeforeJoined => "left_before_joined",
        MemberRuleCode.RecurringFeeTypeInvalid => "recurring_fee_type_invalid",
        MemberRuleCode.RecurringFeeAmountPositive => "recurring_fee_amount_positive",
        MemberRuleCode.RecurringFeeAmountDecimals => "recurring_fee_amount_decimals",
        MemberRuleCode.LeaveReasonRequired => "leave_reason_required",
        MemberRuleCode.AlreadyLeft => "already_left",
        MemberRuleCode.AlreadyActive => "already_active",
        MemberRuleCode.LastActiveAdmin => "last_active_admin",
        MemberRuleCode.InvalidHeaders => "invalid_headers",
        MemberRuleCode.EmptyFile => "empty_file",
        MemberRuleCode.Anonymized => "anonymized",
        MemberRuleCode.SystemAccount => "system_account",
        _ => "unknown",
    };
}
