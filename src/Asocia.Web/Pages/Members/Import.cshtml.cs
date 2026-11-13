using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Web.Auth;
using Asocia.Web.Resources.Members;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Pages.Members;

// Importacion del listado de socios desde CSV en dos pasos: primero una
// vista previa con los errores de cada fila (sin guardar nada) y, al
// confirmar, la insercion de todas las filas validas en una transaccion.
[Authorize(Policy = Policies.Secretary)]
public sealed class ImportModel(
    AsociaDbContext db,
    TimeProvider timeProvider,
    IMemoryCache cache,
    IStringLocalizer<MembersText> text) : PageModel
{
    private const long MaxFileBytes = 2 * 1024 * 1024;

    [BindProperty]
    public IFormFile? Upload { get; set; }

    [BindProperty]
    public string? Token { get; set; }

    public List<PreviewValidRow> ValidRows { get; private set; } = [];

    public List<PreviewErrorRow> ErrorRows { get; private set; } = [];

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

        List<CsvRecord> records;
        try
        {
            var separator = MemberCsvParser.DetectSeparator(FirstLine(content));
            records = MemberCsvParser.SplitRecords(content, separator)
                .Select(r => r with { Fields = MemberCsvParser.TrimFields(r.Fields) })
                .ToList();
        }
        catch (FormatException)
        {
            ModelState.AddModelError(nameof(Upload), text["Val_BadHeaders"]);
            return Page();
        }

        if (records.Count == 0)
        {
            ModelState.AddModelError(nameof(Upload), text["Val_NoRows"]);
            return Page();
        }

        var header = records[0].Fields;
        var columns = MapColumns(header);
        if (columns is null)
        {
            ModelState.AddModelError(nameof(Upload), text["Val_BadHeaders"]);
            return Page();
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var existingNumbers = (await db.Members.Select(m => m.MemberNumber).ToListAsync(ct)).ToHashSet();
        var existingEmails = (await db.Members
            .Where(m => m.Email != null)
            .Select(m => m.Email!)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

        var seenNumbers = new HashSet<int>();
        var seenEmails = new HashSet<string>(StringComparer.Ordinal);
        var valid = new List<MemberImportRow>();

        foreach (var record in records.Skip(1))
        {
            if (record.Fields.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var errors = new List<string>();
            var row = BuildRow(record, columns, today, errors);

            if (row is not null)
            {
                if (!seenNumbers.Add(row.MemberNumber))
                {
                    errors.Add($"{nameof(Member.MemberNumber)}: {text["Val_DuplicateInFile"]}");
                }
                else if (existingNumbers.Contains(row.MemberNumber))
                {
                    errors.Add($"{nameof(Member.MemberNumber)}: {text["Val_AlreadyExists"]}");
                }

                if (row.Email is not null)
                {
                    if (!seenEmails.Add(row.Email))
                    {
                        errors.Add($"{nameof(Member.Email)}: {text["Val_DuplicateInFile"]}");
                    }
                    else if (existingEmails.Contains(row.Email))
                    {
                        errors.Add($"{nameof(Member.Email)}: {text["Val_AlreadyExists"]}");
                    }
                }
            }

            if (row is not null && errors.Count == 0)
            {
                valid.Add(row);
            }
            else
            {
                ErrorRows.Add(new PreviewErrorRow(record.LineNumber, row is null ? record.Fields : DescribeRow(record, columns), errors));
            }
        }

        if (valid.Count == 0 && ErrorRows.Count == 0)
        {
            ModelState.AddModelError(nameof(Upload), text["Val_NoRows"]);
            return Page();
        }

        HasPreview = true;
        ValidRows = valid.Select(v => new PreviewValidRow(v.LineNumber, v.MemberNumber, v.FirstName, v.LastName, v.Email)).ToList();

        Token = Guid.NewGuid().ToString("N");
        cache.Set(CacheKey(Token), new MemberImportDraft(valid, ErrorRows.Count), TimeSpan.FromMinutes(10));
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Token)
            || !cache.TryGetValue<MemberImportDraft>(CacheKey(Token), out var draft)
            || draft is null)
        {
            ModelState.AddModelError(string.Empty, text["Val_ImportExpired"]);
            return Page();
        }

        cache.Remove(CacheKey(Token));

        var existingNumbers = (await db.Members.Select(m => m.MemberNumber).ToListAsync(ct)).ToHashSet();
        var existingEmails = (await db.Members
            .Where(m => m.Email != null)
            .Select(m => m.Email!)
            .ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);

        if (draft.Rows.Any(r => existingNumbers.Contains(r.MemberNumber))
            || draft.Rows.Any(r => r.Email is not null && existingEmails.Contains(r.Email)))
        {
            ModelState.AddModelError(string.Empty, text["Val_SaveConflict"]);
            return Page();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var row in draft.Rows)
        {
            var member = new Member
            {
                MemberNumber = row.MemberNumber,
                FirstName = row.FirstName,
                LastName = row.LastName,
                Email = row.Email,
                Phone = row.Phone,
                NationalId = row.NationalId,
                BirthDate = row.BirthDate,
                Address = row.Address,
                JoinedOn = row.JoinedOn,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            db.Members.Add(member);
        }

        await db.SaveChangesAsync(ct);

        var memberIds = await db.Members
            .Where(m => draft.Rows.Select(r => r.MemberNumber).Contains(m.MemberNumber))
            .Select(m => m.Id)
            .ToListAsync(ct);
        foreach (var id in memberIds)
        {
            db.MemberHistoryEntries.Add(new MemberHistoryEntry
            {
                MemberId = id,
                OccurredAtUtc = now,
                Kind = MemberHistoryKind.Joined,
            });
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        HasPreview = false;
        ResultMessage = string.Format(text["Import_Result"], draft.Rows.Count, draft.ErrorCount);
        return Page();
    }

    private static string CacheKey(string token) => $"MemberImport:{token}";

    private static string FirstLine(string content)
    {
        var end = content.IndexOf('\n');
        return end < 0 ? content : content[..end];
    }

    // Acepta las columnas documentadas en cualquier orden.
    private static Dictionary<string, int>? MapColumns(string[] header)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Length; i++)
        {
            map[header[i].Trim()] = i;
        }

        if (MemberCsvParser.ExpectedHeaders.Any(h => !map.ContainsKey(h)))
        {
            return null;
        }

        return map;
    }

    private static string Field(string[] fields, Dictionary<string, int> columns, string name) =>
        columns.TryGetValue(name, out var i) && i < fields.Length ? fields[i].Trim() : "";

    private static string[] DescribeRow(CsvRecord record, Dictionary<string, int> columns) =>
        [.. MemberCsvParser.ExpectedHeaders.Select(h => Field(record.Fields, columns, h))];

    private MemberImportRow? BuildRow(
        CsvRecord record,
        Dictionary<string, int> columns,
        DateOnly today,
        List<string> errors)
    {
        var numberText = Field(record.Fields, columns, "MemberNumber");
        var firstName = Field(record.Fields, columns, "FirstName");
        var lastName = Field(record.Fields, columns, "LastName");
        var email = MemberCsvParser.NormalizeEmail(Field(record.Fields, columns, "Email"));
        var phone = NullIfBlank(Field(record.Fields, columns, "Phone"));
        var nationalId = NullIfBlank(Field(record.Fields, columns, "NationalId"));
        var birthText = Field(record.Fields, columns, "BirthDate");
        var address = NullIfBlank(Field(record.Fields, columns, "Address"));
        var joinedText = Field(record.Fields, columns, "JoinedOn");

        if (!int.TryParse(numberText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || number <= 0)
        {
            errors.Add($"{nameof(Member.MemberNumber)}: {text["Val_BadNumber"]}");
            return null;
        }

        if (string.IsNullOrWhiteSpace(firstName) || firstName.Length > 100)
        {
            errors.Add($"{nameof(Member.FirstName)}: {LengthMessage(100, firstName)}");
        }

        if (string.IsNullOrWhiteSpace(lastName) || lastName.Length > 150)
        {
            errors.Add($"{nameof(Member.LastName)}: {LengthMessage(150, lastName)}");
        }

        if (email is not null)
        {
            if (email.Length > 254)
            {
                errors.Add($"{nameof(Member.Email)}: {LengthMessage(254, email)}");
            }
            else if (!new EmailAddressAttribute().IsValid(email))
            {
                errors.Add($"{nameof(Member.Email)}: {text["Val_EmailInvalid"]}");
            }
        }

        DateOnly? birthDate = null;
        if (!string.IsNullOrWhiteSpace(birthText))
        {
            if (!MemberCsvParser.TryParseMemberDate(birthText, out var parsed))
            {
                errors.Add($"{nameof(Member.BirthDate)}: {text["Val_BadDate"]}");
            }
            else if (parsed >= today)
            {
                errors.Add($"{nameof(Member.BirthDate)}: {text["Val_BirthFuture"]}");
            }
            else
            {
                birthDate = parsed;
            }
        }

        var joinedOn = today;
        if (!string.IsNullOrWhiteSpace(joinedText))
        {
            if (!MemberCsvParser.TryParseMemberDate(joinedText, out var parsed))
            {
                errors.Add($"{nameof(Member.JoinedOn)}: {text["Val_BadDate"]}");
            }
            else if (parsed > today)
            {
                errors.Add($"{nameof(Member.JoinedOn)}: {text["Val_JoinedFuture"]}");
            }
            else
            {
                joinedOn = parsed;
            }
        }

        if (phone is not null && phone.Length > 30)
        {
            errors.Add($"{nameof(Member.Phone)}: {LengthMessage(30, phone)}");
        }

        if (nationalId is not null && nationalId.Length > 20)
        {
            errors.Add($"{nameof(Member.NationalId)}: {LengthMessage(20, nationalId)}");
        }

        if (address is not null && address.Length > 300)
        {
            errors.Add($"{nameof(Member.Address)}: {LengthMessage(300, address)}");
        }

        return new MemberImportRow(
            record.LineNumber, number,
            firstName.Trim(), lastName.Trim(), email, phone, nationalId,
            birthDate, address, joinedOn);
    }

    private static string? NullIfBlank(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private string LengthMessage(int maxLength, string value) =>
        string.IsNullOrWhiteSpace(value)
            ? text["Val_Required"].Value
            : string.Format(text["Val_Length"], maxLength);

    public sealed record PreviewValidRow(int LineNumber, int MemberNumber, string FirstName, string LastName, string? Email);

    public sealed record PreviewErrorRow(int LineNumber, string[] Values, List<string> Errors);

    private sealed record MemberImportDraft(List<MemberImportRow> Rows, int ErrorCount);
}
