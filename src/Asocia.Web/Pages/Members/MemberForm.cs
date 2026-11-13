using Asocia.Core.Members;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

// Campos del formulario de alta y edicion de socios.
public sealed class MemberFormInput
{
    public int MemberNumber { get; set; }

    public string FirstName { get; set; } = "";

    public string LastName { get; set; } = "";

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? NationalId { get; set; }

    public DateOnly? BirthDate { get; set; }

    public string? Address { get; set; }

    public string? Alias { get; set; }

    public string? CoHolderName { get; set; }

    public DateOnly JoinedOn { get; set; }

    // Casilla «enviar invitación»: en el alta invita al socio nuevo; en la
    // edición solo invita si el email ha cambiado.
    public bool SendInvitation { get; set; } = true;

    public Member ToMember() => new()
    {
        MemberNumber = MemberNumber,
        FirstName = FirstName?.Trim() ?? "",
        LastName = LastName?.Trim() ?? "",
        Email = Email,
        Phone = Phone,
        NationalId = NationalId,
        BirthDate = BirthDate,
        Address = Address,
        Alias = Alias,
        CoHolderName = CoHolderName,
        JoinedOn = JoinedOn,
    };
}

// La validacion del formulario usa las mismas reglas del servicio
// (MemberRules) y traduce los codigos con los .resx. La unicidad la
// comprueba el servicio y llega como MemberValidationException.
public static class MemberFormValidator
{
    public static void Validate(
        MemberFormInput input,
        DateOnly today,
        IStringLocalizer<MembersText> text,
        ModelStateDictionary modelState)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(modelState);

        foreach (var violation in MemberRules.ValidateMember(input.ToMember(), today))
        {
            modelState.AddModelError(
                $"Input.{violation.Field}",
                MemberViolationText.ForForm(violation, text));
        }
    }

    public static void AddServiceErrors(
        MemberValidationException exception,
        string prefix,
        IStringLocalizer<MembersText> text,
        ModelStateDictionary modelState)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentNullException.ThrowIfNull(modelState);

        foreach (var violation in exception.Violations)
        {
            var key = violation.Field == ""
                || violation.Code is MemberRuleCode.AlreadyLeft or MemberRuleCode.AlreadyActive
                ? string.Empty
                : prefix + violation.Field;
            modelState.AddModelError(key, MemberViolationText.ForForm(violation, text));
        }
    }
}

// Traduce los codigos de regla del servicio con los .resx: en el
// formulario los duplicados dicen "ya registrado", en la importacion
// dicen "ya existe en el registro".
public static class MemberViolationText
{
    public static string ForForm(MemberRuleViolation violation, IStringLocalizer<MembersText> text)
    {
        var message = violation.Code switch
        {
            MemberRuleCode.Required => text["Val_Required"],
            MemberRuleCode.TooLong => string.Format(text["Val_Length"], MaxLength(violation.Field)),
            MemberRuleCode.InvalidEmail => text["Val_EmailInvalid"],
            MemberRuleCode.EmailRequired => text["Val_EmailRequired"],
            MemberRuleCode.EmailTaken => text["Val_EmailTaken"],
            MemberRuleCode.NumberTaken => text["Val_NumberTaken"],
            MemberRuleCode.NumberOutOfRange => text["Val_NumberRange"],
            MemberRuleCode.JoinedInFuture => text["Val_JoinedFuture"],
            MemberRuleCode.BirthNotInPast => text["Val_BirthFuture"],
            MemberRuleCode.LeftInFuture => text["Val_LeftFuture"],
            MemberRuleCode.LeftBeforeJoined => text["Val_LeftBeforeJoined"],
            MemberRuleCode.LeaveReasonRequired => text["Val_LeaveReasonRequired"],
            MemberRuleCode.AlreadyLeft => text["Val_AlreadyLeft"],
            MemberRuleCode.AlreadyActive => text["Val_AlreadyActive"],
            MemberRuleCode.LastActiveAdmin => text["Val_LastActiveAdmin"],
            _ => text["Val_SaveConflict"],
        };
        return message;
    }

    public static string ForImportRow(MemberRuleViolation violation, IStringLocalizer<MembersText> text)
    {
        var message = violation.Code switch
        {
            MemberRuleCode.Required => text["Val_Required"],
            MemberRuleCode.TooLong => string.Format(text["Val_Length"], MaxLength(violation.Field)),
            MemberRuleCode.InvalidEmail => text["Val_EmailInvalid"],
            MemberRuleCode.EmailRequired => text["Val_EmailRequired"],
            MemberRuleCode.EmailTaken or MemberRuleCode.NumberTaken or MemberRuleCode.AlreadyExists
                => text["Val_AlreadyExists"],
            MemberRuleCode.InvalidNumber => text["Val_BadNumber"],
            MemberRuleCode.InvalidDate => text["Val_BadDate"],
            MemberRuleCode.DuplicateInFile => text["Val_DuplicateInFile"],
            MemberRuleCode.JoinedInFuture => text["Val_JoinedFuture"],
            MemberRuleCode.BirthNotInPast => text["Val_BirthFuture"],
            _ => text["Val_SaveConflict"],
        };
        return message;
    }

    private static int MaxLength(string field) => field switch
    {
        nameof(Member.FirstName) => 100,
        nameof(Member.LastName) => 150,
        nameof(Member.Email) => 254,
        nameof(Member.Phone) => 30,
        nameof(Member.NationalId) => 20,
        nameof(Member.Address) => 300,
        nameof(Member.Alias) => 100,
        nameof(Member.CoHolderName) => 200,
        _ => 0,
    };
}
