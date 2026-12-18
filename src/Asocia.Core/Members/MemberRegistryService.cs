using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Asocia.Core.Common;
using Asocia.Core.Fees;
using Asocia.Core.Settings;

namespace Asocia.Core.Members;

// Escrituras del registro de socios: valida las reglas (unicidad
// incluida), cambia estados y deja entradas en el historial.
// Las lecturas (lista y ficha) van por IMemberDirectoryService.
//
// Todos los puertos comparten el AsociaDbContext del scope: la consulta de
// IRoleAssignmentService.IsLastActiveAdminAsync y las cuotas de
// IFeeChargeRepository caen dentro de la transacción de la baja. «Hoy» se
// pide antes de abrirla.
public sealed class MemberRegistryService(
    IMemberRepository members,
    IUnitOfWork unitOfWork,
    TimeProvider time,
    IAssociationClock clock,
    IRoleAssignmentService roles,
    IFeeChargeRepository charges,
    IMemberEmailChangeNotifier emailChangeNotifier,
    SystemAccountManager systemAccounts) : IMemberRegistryService
{
    public async Task<Member> CreateAsync(Member member, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(member);

        MemberRules.Normalize(member);
        var violations = MemberRules.ValidateMember(member, await TodayAsync(ct)).ToList();
        if (member.Email is not null
            && await members.EmailExistsAsync(member.Email, ct: ct))
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.EmailTaken));
        }

        if (member.MemberNumber is { } newNumber
            && await members.MemberNumberExistsAsync(newNumber, ct: ct))
        {
            violations.Add(new(nameof(Member.MemberNumber), MemberRuleCode.NumberTaken));
        }

        if (violations.Count > 0)
        {
            throw new MemberValidationException(violations);
        }

        var now = time.GetUtcNow().UtcDateTime;
        if (string.IsNullOrEmpty(member.SecurityStamp))
        {
            member.SecurityStamp = Guid.NewGuid().ToString("N");
        }

        member.CreatedAtUtc = now;
        member.UpdatedAtUtc = now;
        members.Add(member);

        await SaveOrThrowAlreadyExistsAsync(ct);

        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Joined,
        });
        await unitOfWork.SaveChangesAsync(ct);
        return member;
    }

    public async Task<IReadOnlyList<string>> UpdateAsync(
        int memberId,
        Member values,
        CancellationToken ct = default,
        bool actorIsBoard = false,
        int? byMemberId = null)
    {
        ArgumentNullException.ThrowIfNull(values);

        var member = await members.FindAsync(memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        MemberRules.EnsureNotAnonymized(member);
        MemberRules.Normalize(values);
        var oldEmail = member.Email;
        var emailChanged = !string.Equals(member.Email, values.Email, StringComparison.Ordinal);
        var violations = MemberRules.ValidateMember(values, await TodayAsync(ct)).ToList();

        // El email es la llave del login. En una ficha con cargo solo lo
        // puede cambiar un miembro de la Junta: si no, un secretario podria
        // quedarse con la cuenta de un tesorero, un presidente o otro
        // administrador.
        if (emailChanged && !actorIsBoard
            && await members.HasRolesAsync(memberId, ct))
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.EmailRequiresBoard));
        }

        if (values.Email is not null
            && await members.EmailExistsAsync(values.Email, memberId, ct))
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.EmailTaken));
        }

        if (values.MemberNumber is { } updatedNumber
            && await members.MemberNumberExistsAsync(updatedNumber, memberId, ct))
        {
            violations.Add(new(nameof(Member.MemberNumber), MemberRuleCode.NumberTaken));
        }

        if (violations.Count > 0)
        {
            throw new MemberValidationException(violations);
        }

        var changed = MemberChanges.Detect(member, values);
        member.MemberNumber = values.MemberNumber;
        member.FirstName = values.FirstName;
        member.LastName = values.LastName;
        member.Email = values.Email;
        member.Phone = values.Phone;
        member.NationalId = values.NationalId;
        member.Alias = values.Alias;
        member.CoHolderName = values.CoHolderName;
        member.JoinedOn = values.JoinedOn;
        var now = time.GetUtcNow().UtcDateTime;
        member.UpdatedAtUtc = now;

        if (emailChanged)
        {
            // El email es la llave del login: al cambiarlo se invalida la
            // sesion (SecurityStamp) y los enlaces pendientes, en la misma
            // operacion de guardado.
            member.SecurityStamp = Guid.NewGuid().ToString("N");
            await members.RevokePendingMagicLinksAsync(member.Id, now, ct);
        }

        await SaveOrThrowAlreadyExistsAsync(ct);

        if (changed.Count > 0)
        {
            members.AddHistoryEntry(new MemberHistoryEntry
            {
                MemberId = member.Id,
                OccurredAtUtc = member.UpdatedAtUtc,
                Kind = MemberHistoryKind.DataChanged,
                ByMemberId = byMemberId,
                // Solo los nombres de los campos, nunca los valores (RGPD).
                Details = string.Join(", ", changed),
            });
            await unitOfWork.SaveChangesAsync(ct);
        }

        // El email es la llave del login. Si la ficha tiene un cargo, se avisa
        // al email antiguo para que quien lo pierda lo sepa y pueda reaccionar.
        if (emailChanged
            && oldEmail is not null
            && await members.HasRolesAsync(memberId, ct))
        {
            await emailChangeNotifier.NotifyAsync(member, oldEmail, ct);
        }

        return changed;
    }

    public async Task ChangeEmailAsync(
        int memberId,
        string? email,
        int actorMemberId,
        bool actorIsBoard,
        CancellationToken ct = default)
    {
        // Se reutiliza la edicion completa con el resto de la ficha igual:
        // asi valen las mismas reglas (formato, unicidad, EmailRequiresBoard,
        // historial, SecurityStamp y enlaces pendientes) en un solo sitio.
        var current = await members.FindUntrackedAsync(memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        var values = new Member
        {
            MemberNumber = current.MemberNumber,
            FirstName = current.FirstName,
            LastName = current.LastName,
            Email = email,
            Phone = current.Phone,
            NationalId = current.NationalId,
            Alias = current.Alias,
            CoHolderName = current.CoHolderName,
            Notes = current.Notes,
            JoinedOn = current.JoinedOn,
            IsSystemAccount = current.IsSystemAccount,
        };

        await UpdateAsync(memberId, values, ct, actorIsBoard, byMemberId: actorMemberId);
    }

    public async Task<MemberRuleCode?> LeaveAsync(int memberId, DateOnly leftOn, LeaveReason reason, CancellationToken ct = default)
    {
        // La comprobacion del ultimo administrador y la escritura van en la
        // misma transaccion de escritura, que se abre antes de contar. Con
        // BEGIN IMMEDIATE (el inicio de transaccion de SQLite por defecto en
        // EF Core), dos bajas simultaneas se serializan: la segunda ya ve el
        // resultado de la primera y no puede quitar al otro administrador.
        // La fecha de hoy se lee antes: el proveedor de ajustes usa su propio
        // DbContext y no debe esperar al bloqueo de escritura de SQLite.
        var today = await clock.TodayAsync(ct);
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        var member = await members.FindAsync(memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        // Una cuenta tecnica no es un socio: no se da de baja desde el
        // registro, solo se desactiva en Ajustes -> Roles.
        if (member.IsSystemAccount)
        {
            return MemberRuleCode.SystemAccount;
        }

        MemberRules.EnsureNotAnonymized(member);
        if (!member.IsActive)
        {
            throw new MemberValidationException([new(nameof(Member.LeftOn), MemberRuleCode.AlreadyLeft)]);
        }

        var violations = MemberRules.ValidateLeave(member, leftOn, today);
        if (violations.Count > 0)
        {
            throw new MemberValidationException(violations);
        }

        // Sin ningun administrador activo la asociacion se queda sin
        // gobierno: la baja del ultimo Admin se rechaza con un resultado
        // (no con excepcion). La regla vive en IRoleAssignmentService para
        // no duplicarla aqui.
        if (await roles.IsLastActiveAdminAsync(memberId, ct))
        {
            return MemberRuleCode.LastActiveAdmin;
        }

        var now = time.GetUtcNow().UtcDateTime;

        // La transaccion abierta al principio cubre tambien la baja, la
        // revocacion de enlaces y la anulacion de cuotas posteriores.
        member.LeftOn = leftOn;
        member.LeaveReason = reason;
        // La baja invalida la sesion del socio.
        member.SecurityStamp = Guid.NewGuid().ToString("N");
        member.UpdatedAtUtc = now;

        // Y tambien los enlaces magicos pendientes: si el socio se reingresa
        // antes de que caduquen, el enlace pedido antes de la baja no puede
        // volver a valer. Se revocan en la misma transaccion que la baja.
        await members.RevokePendingMagicLinksAsync(member.Id, now, ct);

        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Left,
            Details = reason.ToString(),
        });

        // Un exsocio no ocupa cargos: la baja le quita los roles. Si vuelve,
        // entra como socio y el administrador le asigna lo que toque.
        await RemoveRolesAsync(member, now, ct);

        // Los meses posteriores a la baja que no tienen pagos se anulan en
        // la misma transaccion. Los que tienen dinero encima se quedan: el
        // dinero ya entro y anular el cargo descuadraria la caja.
        await CancelMonthlyChargesAfterLeaveAsync(member.Id, leftOn, now, ct);

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return null;
    }

    public async Task UpdateLeaveAsync(int memberId, DateOnly leftOn, LeaveReason reason, CancellationToken ct = default)
    {
        var member = await members.FindAsync(memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        MemberRules.EnsureNotAnonymized(member);
        if (member.IsActive)
        {
            throw new MemberValidationException([new(nameof(Member.LeftOn), MemberRuleCode.AlreadyActive)]);
        }

        // La baja corregida no puede empezar antes del alta. Es la misma
        // regla (y el mismo codigo) que se usa al dar de baja.
        if (leftOn < member.JoinedOn)
        {
            throw new MemberValidationException([new(nameof(Member.LeftOn), MemberRuleCode.LeftBeforeJoined)]);
        }

        var previousLeftOn = member.LeftOn!.Value;
        var now = time.GetUtcNow().UtcDateTime;

        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);

        member.LeftOn = leftOn;
        member.LeaveReason = reason;
        member.UpdatedAtUtc = now;

        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.LeaveUpdated,
            Details = $"{FormatDate(previousLeftOn)} → {FormatDate(leftOn)}; {reason}",
        });

        // Al adelantar la baja, los meses que ya no le tocan se anulan. Los
        // que tienen algun pago se dejan como estan: el dinero ya entro y
        // anular el cargo descuadraria la caja.
        await CancelMonthlyChargesAfterLeaveAsync(member.Id, leftOn, now, ct);

        // Y al retrasarla, los meses que vuelven a estar dentro del periodo
        // de alta se rehabilitan (solo los que anulo la baja).
        await ReactivateMonthlyChargesAsync(member.Id, member.JoinedOn, member.LeftOn, ct);

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task RejoinAsync(int memberId, DateOnly joinedOn, CancellationToken ct = default)
    {
        var member = await members.FindAsync(memberId, ct)
            ?? throw new KeyNotFoundException($"No existe el socio {memberId}.");

        // Una cuenta tecnica no se reingresa: se activa en Ajustes -> Roles.
        if (member.IsSystemAccount)
        {
            throw new MemberValidationException(
                [new(string.Empty, MemberRuleCode.SystemAccount)]);
        }

        MemberRules.EnsureNotAnonymized(member);
        if (member.IsActive)
        {
            throw new MemberValidationException([new(nameof(Member.JoinedOn), MemberRuleCode.AlreadyActive)]);
        }

        // Sin email no hay login: un socio readmitido tiene que poder entrar.
        if (member.Email is null)
        {
            throw new MemberValidationException([new(nameof(Member.Email), MemberRuleCode.EmailRequired)]);
        }

        var violations = MemberRules.ValidateRejoin(joinedOn, await clock.TodayAsync(ct));
        if (violations.Count > 0)
        {
            throw new MemberValidationException(violations);
        }

        // El numero de socio se conserva; solo se renueva la fecha de alta.
        var now = time.GetUtcNow().UtcDateTime;
        member.JoinedOn = joinedOn;
        member.LeftOn = null;
        member.LeaveReason = null;
        member.UpdatedAtUtc = now;

        // Los meses que anulo la baja y ahora vuelven a estar dentro del
        // periodo de alta se rehabilitan. Una cuota anulada a mano no.
        await ReactivateMonthlyChargesAsync(member.Id, member.JoinedOn, member.LeftOn, ct);

        // Las bajas anteriores a esta regla conservaban los roles: el
        // reingreso nunca devuelve un cargo.
        await RemoveRolesAsync(member, now, ct);

        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.Rejoined,
            Details = joinedOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        });
        await unitOfWork.SaveChangesAsync(ct);
    }

    public Task<MemberRuleCode?> LeaveAsync(
        MemberLeaveCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return LeaveAsync(command.MemberId, command.LeftOn, command.Reason, ct);
    }

    public Task UpdateLeaveAsync(
        MemberLeaveUpdateCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return UpdateLeaveAsync(command.MemberId, command.LeftOn, command.Reason, ct);
    }

    public Task RejoinAsync(
        MemberRejoinCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return RejoinAsync(command.MemberId, command.JoinedOn, ct);
    }

    public Task<bool> CanConvertToSystemAccountAsync(
        int memberId, CancellationToken ct = default) =>
        systemAccounts.CanConvertAsync(memberId, ct);

    public Task<SystemAccountError> ConvertToSystemAccountAsync(
        int memberId, CancellationToken ct = default) =>
        systemAccounts.ConvertAsync(memberId, ct);

    public async Task<MemberImportPreview> PreviewImportAsync(string content, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(content);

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
            throw new MemberValidationException([new(string.Empty, MemberRuleCode.InvalidHeaders)]);
        }

        if (records.Count == 0)
        {
            throw new MemberValidationException([new(string.Empty, MemberRuleCode.EmptyFile)]);
        }

        var columns = MapColumns(records[0].Fields);
        if (columns is null)
        {
            throw new MemberValidationException([new(string.Empty, MemberRuleCode.InvalidHeaders)]);
        }

        // Las columnas que no se conocen se aceptan pero no se guardan; la
        // vista previa avisa una sola vez (por ejemplo, con los CSV antiguos).
        var ignoredColumns = records[0].Fields
            .Select(h => h.Trim())
            .Where(h => h.Length > 0 && !MemberCsvParser.IsKnownHeader(h))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var today = await clock.TodayAsync(ct);
        var existingNumbers = await members.ListMemberNumbersAsync(ct);
        var existingEmails = await members.ListEmailsAsync(ct);
        // Una cuenta técnica no es un socio: su email no se puede importar
        // como fila nueva del registro, pero el error es distinto de «ya
        // existe en el registro» para que se entienda qué pasa.
        var systemAccountEmails = await members.ListSystemAccountEmailsAsync(ct);

        var seenNumbers = new HashSet<int>();
        var seenEmails = new HashSet<string>(StringComparer.Ordinal);
        var valid = new List<MemberImportRow>();
        var errors = new List<MemberImportRowError>();

        foreach (var record in records.Skip(1))
        {
            if (record.Fields.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var (row, rowViolations) = BuildRow(record, columns, today);
            if (row is not null)
            {
                if (!seenNumbers.Add(row.MemberNumber))
                {
                    rowViolations.Add(new(nameof(Member.MemberNumber), MemberRuleCode.DuplicateInFile));
                }
                else if (existingNumbers.Contains(row.MemberNumber))
                {
                    rowViolations.Add(new(nameof(Member.MemberNumber), MemberRuleCode.NumberTaken));
                }

                if (row.Email is not null)
                {
                    if (!seenEmails.Add(row.Email))
                    {
                        rowViolations.Add(new(nameof(Member.Email), MemberRuleCode.DuplicateInFile));
                    }
                    else if (systemAccountEmails.Contains(row.Email))
                    {
                        rowViolations.Add(new(
                            nameof(Member.Email), MemberRuleCode.EmailBelongsToSystemAccount));
                    }
                    else if (existingEmails.Contains(row.Email))
                    {
                        rowViolations.Add(new(nameof(Member.Email), MemberRuleCode.EmailTaken));
                    }
                }
            }

            if (row is not null && rowViolations.Count == 0)
            {
                valid.Add(row);
            }
            else
            {
                errors.Add(new MemberImportRowError(
                    record.LineNumber,
                    row is null ? [.. record.Fields] : DescribeRow(record, columns),
                    rowViolations));
            }
        }

        if (valid.Count == 0 && errors.Count == 0)
        {
            throw new MemberValidationException([new(string.Empty, MemberRuleCode.EmptyFile)]);
        }

        return new MemberImportPreview(valid, errors, ignoredColumns);
    }

    public async Task<int> CommitImportAsync(MemberImportPreview preview, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(preview);

        var existingNumbers = await members.ListMemberNumbersAsync(ct);
        var existingEmails = await members.ListEmailsAsync(ct);
        var systemAccountEmails = await members.ListSystemAccountEmailsAsync(ct);

        if (preview.ValidRows.Any(r => existingNumbers.Contains(r.MemberNumber))
            || preview.ValidRows.Any(r => r.Email is not null && existingEmails.Contains(r.Email))
            || preview.ValidRows.Any(r =>
                r.Email is not null && systemAccountEmails.Contains(r.Email)))
        {
            throw new MemberValidationException([new(string.Empty, MemberRuleCode.AlreadyExists)]);
        }

        var now = time.GetUtcNow().UtcDateTime;
        await using var transaction = await unitOfWork.BeginTransactionAsync(ct);
        var added = new List<Member>();
        foreach (var row in preview.ValidRows)
        {
            var member = new Member
            {
                MemberNumber = row.MemberNumber,
                FirstName = row.FirstName,
                LastName = row.LastName,
                Email = row.Email,
                Phone = row.Phone,
                NationalId = row.NationalId,
                JoinedOn = row.JoinedOn,
                Alias = row.Alias,
                CoHolderName = row.CoHolderName,
                Notes = row.Notes,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now,
                UpdatedAtUtc = now,
            };
            members.Add(member);
            added.Add(member);
        }

        await unitOfWork.SaveChangesAsync(ct);

        foreach (var member in added)
        {
            members.AddHistoryEntry(new MemberHistoryEntry
            {
                MemberId = member.Id,
                OccurredAtUtc = now,
                Kind = MemberHistoryKind.Joined,
            });
        }

        await unitOfWork.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return preview.ValidRows.Count;
    }

    // Quita todos los roles del socio con la misma entrada de historial que
    // un cambio desde Ajustes -> Roles. El SecurityStamp lo renueva quien
    // llama (la baja) o no hace falta (el reingreso parte sin sesion).
    private async Task RemoveRolesAsync(Member member, DateTime now, CancellationToken ct)
    {
        var current = await members.ListRolesAsync(member.Id, ct);
        if (current.Count == 0)
        {
            return;
        }

        members.RemoveRoles(current);
        members.AddHistoryEntry(new MemberHistoryEntry
        {
            MemberId = member.Id,
            OccurredAtUtc = now,
            Kind = MemberHistoryKind.RolesChanged,
            Details = "Roles: -",
        });
    }

    private static string FormatDate(DateOnly date) =>
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private Task<DateOnly> TodayAsync(CancellationToken ct) => clock.TodayAsync(ct);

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

        return MemberCsvParser.ExpectedHeaders.Any(h => !map.ContainsKey(h)) ? null : map;
    }

    private static string Field(string[] fields, Dictionary<string, int> columns, string name) =>
        columns.TryGetValue(name, out var i) && i < fields.Length ? fields[i].Trim() : "";

    private static string[] DescribeRow(CsvRecord record, Dictionary<string, int> columns) =>
        [.. MemberCsvParser.ExpectedHeaders.Select(h => Field(record.Fields, columns, h))];

    private static (MemberImportRow? Row, List<MemberRuleViolation> Violations) BuildRow(
        CsvRecord record, Dictionary<string, int> columns, DateOnly today)
    {
        var violations = new List<MemberRuleViolation>();
        var numberText = Field(record.Fields, columns, "MemberNumber");
        var firstName = Field(record.Fields, columns, "FirstName");
        var lastName = Field(record.Fields, columns, "LastName");
        var email = MemberCsvParser.NormalizeEmail(Field(record.Fields, columns, "Email"));
        var phone = MemberRules.BlankToNull(Field(record.Fields, columns, "Phone"));
        var nationalId = MemberRules.BlankToNull(Field(record.Fields, columns, "NationalId"));
        var alias = MemberRules.BlankToNull(Field(record.Fields, columns, "Alias"));
        var coHolderName = MemberRules.BlankToNull(Field(record.Fields, columns, "CoHolderName"));
        var notes = MemberRules.BlankToNull(Field(record.Fields, columns, "Notes"));
        var joinedText = Field(record.Fields, columns, "JoinedOn");

        if (!int.TryParse(numberText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || number <= 0)
        {
            violations.Add(new(nameof(Member.MemberNumber), MemberRuleCode.InvalidNumber));
            return (null, violations);
        }

        MemberRules.CheckRequired(violations, firstName, nameof(Member.FirstName), 100);
        MemberRules.CheckRequired(violations, lastName, nameof(Member.LastName), 150);

        if (email is null)
        {
            // Sin email no hay login: las filas sin email salen como error
            // en la vista previa y no se importan.
            violations.Add(new(nameof(Member.Email), MemberRuleCode.EmailRequired));
        }
        else if (email.Length > 254)
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.TooLong));
        }
        else if (!new EmailAddressAttribute().IsValid(email))
        {
            violations.Add(new(nameof(Member.Email), MemberRuleCode.InvalidEmail));
        }

        var joinedOn = today;
        if (!string.IsNullOrWhiteSpace(joinedText))
        {
            if (!MemberCsvParser.TryParseMemberDate(joinedText, out var parsed))
            {
                violations.Add(new(nameof(Member.JoinedOn), MemberRuleCode.InvalidDate));
            }
            else if (parsed > today)
            {
                violations.Add(new(nameof(Member.JoinedOn), MemberRuleCode.JoinedInFuture));
            }
            else
            {
                joinedOn = parsed;
            }
        }

        MemberRules.CheckOptional(violations, phone, nameof(Member.Phone), 30);
        MemberRules.CheckOptional(violations, nationalId, nameof(Member.NationalId), 20);
        MemberRules.CheckOptional(violations, alias, nameof(Member.Alias), 100);
        MemberRules.CheckOptional(violations, coHolderName, nameof(Member.CoHolderName), 200);
        MemberRules.CheckOptional(violations, notes, nameof(Member.Notes), 2000);

        return (new MemberImportRow(
            record.LineNumber, number,
            firstName.Trim(), lastName.Trim(), email, phone, nationalId,
            joinedOn, coHolderName, alias, notes), violations);
    }

    // Anula (con FeeCancelReasons.AfterLeave) los meses de cuota del socio
    // posteriores al mes de la baja que no están anulados ni tienen pagos.
    // Se guarda con IUnitOfWork, dentro de la transacción de quien llama.
    private async Task CancelMonthlyChargesAfterLeaveAsync(
        int memberId, DateOnly leftOn, DateTime now, CancellationToken ct)
    {
        var recurring = await charges.ListRecurringAsync(memberId, ct);
        foreach (var charge in FeeRules.MonthlyChargesToCancelAfterLeave(recurring, leftOn))
        {
            charge.Cancel(FeeCancelReasons.AfterLeave, now);
        }
    }

    // Rehabilita los meses que anuló una baja y vuelven a estar dentro del
    // periodo de alta, salvo que ese mes ya tenga otra cuota activa. Una
    // cuota anulada a mano no se toca.
    private async Task ReactivateMonthlyChargesAsync(
        int memberId, DateOnly joinedOn, DateOnly? leftOn, CancellationToken ct)
    {
        var recurring = await charges.ListRecurringAsync(memberId, ct);
        foreach (var charge in FeeRules.MonthlyChargesToReactivate(recurring, joinedOn, leftOn))
        {
            charge.ReactivateAfterLeave();
        }
    }

    // Guarda el alta o la edición. Si la base de datos rechaza un email o un
    // número repetido (otra petición los ha guardado a la vez), sale el
    // mismo código que la comprobación previa.
    private async Task SaveOrThrowAlreadyExistsAsync(CancellationToken ct)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (UniqueConstraintException)
        {
            throw new MemberValidationException([new(string.Empty, MemberRuleCode.AlreadyExists)]);
        }
    }
}
