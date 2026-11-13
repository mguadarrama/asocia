using System.ComponentModel.DataAnnotations;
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

    public DateOnly JoinedOn { get; set; }
}

// Validacion manual (en lugar de DataAnnotations con mensajes fijos) para
// que todos los mensajes salgan de los .resx en los dos idiomas.
// Las claves llevan el prefijo de la propiedad [BindProperty] ("Input"),
// no el nombre del tipo, para que asp-validation-for las encuentre.
public static class MemberFormValidator
{
    private const string Prefix = "Input";
    public static void Validate(
        MemberFormInput input,
        DateOnly today,
        IStringLocalizer<MembersText> text,
        ModelStateDictionary modelState)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(modelState);

        if (input.MemberNumber <= 0)
        {
            modelState.AddModelError($"{Prefix}.{nameof(MemberFormInput.MemberNumber)}", text["Val_NumberRange"]);
        }

        CheckRequired(input.FirstName, nameof(MemberFormInput.FirstName), 100, text, modelState);
        CheckRequired(input.LastName, nameof(MemberFormInput.LastName), 150, text, modelState);
        CheckOptional(input.Phone, nameof(MemberFormInput.Phone), 30, text, modelState);
        CheckOptional(input.NationalId, nameof(MemberFormInput.NationalId), 20, text, modelState);
        CheckOptional(input.Address, nameof(MemberFormInput.Address), 300, text, modelState);

        var email = MemberCsvParser.NormalizeEmail(input.Email);
        if (email is not null)
        {
            if (email.Length > 254)
            {
                modelState.AddModelError(
                    $"{Prefix}.{nameof(MemberFormInput.Email)}",
                    string.Format(text["Val_Length"], 254));
            }
            else if (!new EmailAddressAttribute().IsValid(email))
            {
                modelState.AddModelError(
                    $"{Prefix}.{nameof(MemberFormInput.Email)}",
                    text["Val_EmailInvalid"]);
            }
        }

        if (input.JoinedOn > today)
        {
            modelState.AddModelError(
                $"{Prefix}.{nameof(MemberFormInput.JoinedOn)}",
                text["Val_JoinedFuture"]);
        }

        if (input.BirthDate.HasValue && input.BirthDate.Value >= today)
        {
            modelState.AddModelError(
                $"{Prefix}.{nameof(MemberFormInput.BirthDate)}",
                text["Val_BirthFuture"]);
        }
    }

    private static void CheckRequired(
        string value,
        string property,
        int maxLength,
        IStringLocalizer<MembersText> text,
        ModelStateDictionary modelState)
    {
        var key = $"{Prefix}.{property}";
        if (string.IsNullOrWhiteSpace(value))
        {
            modelState.AddModelError(key, text["Val_Required"]);
        }
        else if (value.Trim().Length > maxLength)
        {
            modelState.AddModelError(key, string.Format(text["Val_Length"], maxLength));
        }
    }

    private static void CheckOptional(
        string? value,
        string property,
        int maxLength,
        IStringLocalizer<MembersText> text,
        ModelStateDictionary modelState)
    {
        if (!string.IsNullOrWhiteSpace(value) && value.Trim().Length > maxLength)
        {
            modelState.AddModelError(
                $"{Prefix}.{property}",
                string.Format(text["Val_Length"], maxLength));
        }
    }
}
