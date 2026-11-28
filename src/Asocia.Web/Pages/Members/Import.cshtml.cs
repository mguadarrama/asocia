using System.Text;
using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

// Importacion del listado de socios desde CSV en dos pasos: primero una
// vista previa con los errores de cada fila (sin guardar nada) y, al
// confirmar, la insercion de todas las filas validas en una transaccion.
// La validacion y la escritura viven en IMemberRegistryService; aqui
// solo queda el formulario, la llamada al servicio y la presentacion.
[Authorize(Policy = Policies.Secretary)]
public sealed class ImportModel(
    IMemoryCache cache,
    IMemberRegistryService registry,
    IStringLocalizer<MembersText> text) : PageModel
{
    private const long MaxFileBytes = 2 * 1024 * 1024;

    [BindProperty]
    public IFormFile? Upload { get; set; }

    [BindProperty]
    public string? Token { get; set; }

    public List<PreviewValidRow> ValidRows { get; private set; } = [];

    public List<PreviewErrorRow> ErrorRows { get; private set; } = [];

    // Columnas de CSV antiguos que la vista previa ha ignorado.
    public List<string> IgnoredColumns { get; private set; } = [];

    public bool HasPreview { get; private set; }

    public string? ResultMessage { get; private set; }

    public IStringLocalizer<MembersText> Text => text;

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostPreviewAsync(CancellationToken ct)
    {
        if (Upload is null || Upload.Length == 0)
        {
            ModelState.AddModelError(nameof(Upload), text["Val_FileRequired"]);
            return Page();
        }

        if (Upload.Length > MaxFileBytes)
        {
            ModelState.AddModelError(nameof(Upload), text["Val_FileTooLarge"]);
            return Page();
        }

        byte[] bytes;
        using (var stream = new MemoryStream())
        {
            await Upload.CopyToAsync(stream, ct);
            bytes = stream.ToArray();
        }

        string content;
        try
        {
            content = MemberCsvParser.Decode(bytes);
        }
        catch (Exception ex) when (ex is DecoderFallbackException or ArgumentException)
        {
            ModelState.AddModelError(nameof(Upload), text["Val_BadHeaders"]);
            return Page();
        }

        MemberImportPreview preview;
        try
        {
            preview = await registry.PreviewImportAsync(content, ct);
        }
        catch (MemberValidationException ex)
        {
            ModelState.AddModelError(nameof(Upload), PreviewErrorMessage(ex));
            return Page();
        }

        HasPreview = true;
        IgnoredColumns = [.. preview.IgnoredColumns];
        ValidRows = preview.ValidRows
            .Select(v => new PreviewValidRow(v.LineNumber, v.MemberNumber, v.FirstName, v.LastName, v.Email, v.Alias))
            .ToList();
        ErrorRows = preview.ErrorRows
            .Select(e => new PreviewErrorRow(
                e.LineNumber,
                e.Values,
                e.Violations.Select(v => $"{v.Field}: {MemberViolationText.ForImportRow(v, text)}").ToList()))
            .ToList();

        Token = Guid.NewGuid().ToString("N");
        cache.Set(CacheKey(Token), preview, TimeSpan.FromMinutes(10));
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Token)
            || !cache.TryGetValue<MemberImportPreview>(CacheKey(Token), out var preview)
            || preview is null)
        {
            ModelState.AddModelError(string.Empty, text["Val_ImportExpired"]);
            return Page();
        }

        cache.Remove(CacheKey(Token));

        int imported;
        try
        {
            imported = await registry.CommitImportAsync(preview, ct);
        }
        catch (MemberValidationException)
        {
            ModelState.AddModelError(string.Empty, text["Val_SaveConflict"]);
            return Page();
        }

        HasPreview = false;
        ResultMessage = string.Format(text["Import_Result"], imported, preview.ErrorRows.Count);
        return Page();
    }

    private static string CacheKey(string token) => $"MemberImport:{token}";

    private string PreviewErrorMessage(MemberValidationException ex)
    {
        var code = ex.Violations.Count > 0 ? ex.Violations[0].Code : MemberRuleCode.InvalidHeaders;
        return code switch
        {
            MemberRuleCode.InvalidHeaders => text["Val_BadHeaders"],
            MemberRuleCode.EmptyFile => text["Val_NoRows"],
            _ => text["Val_SaveConflict"],
        };
    }

    public sealed record PreviewValidRow(int LineNumber, int MemberNumber, string FirstName, string LastName, string? Email, string? Alias);

    public sealed record PreviewErrorRow(int LineNumber, string[] Values, List<string> Errors);
}
