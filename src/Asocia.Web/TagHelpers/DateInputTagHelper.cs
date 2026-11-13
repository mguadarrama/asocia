using System.Text.Encodings.Web;
using Asocia.Web.Infrastructure.Web;
using Asocia.Web.Resources.Shared;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.TagHelpers;

// <date-input asp-for="LeftOn" />: un campo de fecha de la web.
//
// Se pinta como <input type="text"> con valor dd/mm/aaaa, porque el
// <input type="date"> nativo usa el formato del idioma del navegador (mm/dd/
// yyyy con un navegador en ingles). Se apoya en el generador de campos de MVC
// para conservar el name y el id (que enlazan la etiqueta y el mensaje de
// validacion) y los atributos data-val de la validacion de cliente.
//
// Tambien vale sin asp-for, para los filtros GET que llevan un nombre y un
// valor escritos en la pagina: <date-input id="from" name="from" value="..." />.
[HtmlTargetElement("date-input", Attributes = ForAttributeName, TagStructure = TagStructure.WithoutEndTag)]
[HtmlTargetElement("date-input", TagStructure = TagStructure.WithoutEndTag)]
public sealed class DateInputTagHelper(IHtmlGenerator generator, IStringLocalizer<SharedText> text) : TagHelper
{
    private const string ForAttributeName = "asp-for";

    private static readonly string[] ReservedAttributes = ["asp-for", "type", "name", "value"];

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    [HtmlAttributeName(ForAttributeName)]
    public ModelExpression? For { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(output);

        var tag = For is null ? BuildPlainInput(context) : BuildBoundInput(context);

        var id = tag.Attributes.TryGetValue("id", out var inputId) ? inputId : null;
        AddDateAttributes(tag, id);

        output.TagName = "input";
        output.TagMode = TagMode.SelfClosing;
        output.Attributes.Clear();
        foreach (var attribute in tag.Attributes)
        {
            output.Attributes.Add(new TagHelperAttribute(attribute.Key, attribute.Value));
        }

        if (!string.IsNullOrEmpty(id))
        {
            // El formato tambien se anuncia: el placeholder no lo leen todos
            // los lectores de pantalla.
            output.PostElement.AppendHtml(
                "<span class=\"visually-hidden\" id=\"" + HtmlEncoder.Default.Encode(id + "-hint") + "\">"
                + HtmlEncoder.Default.Encode(text["Date_Placeholder"])
                + "</span>");
        }
    }

    private TagBuilder BuildBoundInput(TagHelperContext context)
    {
        var type = Nullable.GetUnderlyingType(For!.Metadata.ModelType) ?? For.Metadata.ModelType;
        if (type != typeof(DateOnly))
        {
            throw new InvalidOperationException(
                $"date-input solo admite propiedades DateOnly o DateOnly?: {For.Name} es {type.Name}.");
        }

        var tag = generator.GenerateTextBox(
            ViewContext,
            For.ModelExplorer,
            For.Name,
            ValueFor(For),
            format: null,
            ExtraAttributes(context));
        return tag;
    }

    private static TagBuilder BuildPlainInput(TagHelperContext context)
    {
        var tag = new TagBuilder("input");
        foreach (var attribute in context.AllAttributes)
        {
            // El tipo lo impone el campo; asp-for no se pinta nunca.
            if (attribute.Name.Equals(ForAttributeName, StringComparison.OrdinalIgnoreCase)
                || attribute.Name.Equals("type", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            tag.MergeAttribute(attribute.Name, attribute.Value?.ToString() ?? "");
        }

        return tag;
    }

    private static Dictionary<string, object?> ExtraAttributes(TagHelperContext context)
    {
        var attributes = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var attribute in context.AllAttributes)
        {
            if (ReservedAttributes.Contains(attribute.Name, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            attributes[attribute.Name] = attribute.Value;
        }

        return attributes;
    }

    // Tras un envio no valido se conserva lo que ha escrito la persona, igual
    // que hace el campo de texto de MVC.
    private string? ValueFor(ModelExpression expression)
    {
        if (!string.IsNullOrEmpty(expression.Name)
            && ViewContext.ViewData.ModelState.TryGetValue(expression.Name, out var entry)
            && entry.AttemptedValue is { Length: > 0 } attempted)
        {
            return attempted;
        }

        return expression.Model is DateOnly date ? DateText.Format(date) : null;
    }

    private void AddDateAttributes(TagBuilder tag, string? id)
    {
        tag.MergeAttribute("type", "text");
        tag.MergeAttribute("placeholder", text["Date_Placeholder"]);
        tag.MergeAttribute("pattern", DateText.InputPattern);
        tag.MergeAttribute("inputmode", "numeric");
        tag.MergeAttribute("autocomplete", "off");
        tag.AddCssClass("date-input");

        if (!string.IsNullOrEmpty(id))
        {
            tag.MergeAttribute("aria-describedby", id + "-hint");
        }
    }
}
