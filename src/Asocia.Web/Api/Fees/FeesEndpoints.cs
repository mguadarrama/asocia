using Asocia.Core.Banking.Reconciliation;
using Asocia.Core.Fees;
using Asocia.Core.Members;
using Asocia.Web.Auth;
using Asocia.Web.Localization;
using Asocia.Web.Resources.Fees;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Api.Fees;

// Endpoints de tipos de cuota, cuotas y «mis cuotas». Validan la forma de la
// entrada, comprueban la politica y llaman a los servicios de Core/Fees.
// Nada de reglas de negocio aqui.
public static class FeesEndpoints
{
    public static RouteGroupBuilder MapFeesApi(this RouteGroupBuilder api)
    {
        api.WithApiExceptionTranslator<FeesExceptionTranslator>();

        MapFeeTypes(api);
        MapFeeCharges(api);
        MapReceipts(api);

        api.MapGet("/me/fees", GetMyFeesAsync)
            .RequireAuthorization(Policies.Member)
            .WithName("MeFeesList")
            .WithTags("Fees")
            .Produces<MyFeesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return api;
    }

    private static void MapFeeTypes(RouteGroupBuilder api)
    {
        var types = api.MapGroup("/fee-types")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Fees");

        types.MapGet("", ListFeeTypesAsync)
            .WithName("FeesTypesList")
            .Produces<FeeTypeListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        types.MapGet("/{id:int}", GetFeeTypeAsync)
            .WithName("FeesTypeGet")
            .Produces<FeeTypeResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        types.MapPost("", CreateFeeTypeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesTypeCreate")
            .Produces<FeeTypeSummaryResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        types.MapPut("/{id:int}", UpdateFeeTypeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesTypeUpdate")
            .Produces<FeeTypeSummaryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        types.MapPost("/{id:int}/toggle-active", ToggleFeeTypeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesTypeToggleActive")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        types.MapDelete("/{id:int}", DeleteFeeTypeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesTypeDelete")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        types.MapPost("/{id:int}/assign-to-active-members", AssignFeeTypeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesTypeAssign")
            .Produces<FeeTypeAssignResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static void MapFeeCharges(RouteGroupBuilder api)
    {
        var charges = api.MapGroup("/fee-charges")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Fees");

        charges.MapGet("", ListFeeChargesAsync)
            .WithName("FeesChargesList")
            .Produces<FeeChargeListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        charges.MapGet("/export", ExportFeeChargesAsync)
            .WithName("FeesChargesExport")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        charges.MapGet("/create-form", GetCreateFormAsync)
            .WithName("FeesChargesCreateForm")
            .Produces<FeeChargeCreateFormResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        charges.MapGet("/generate-form", GetGenerateFormAsync)
            .WithName("FeesChargesGenerateForm")
            .Produces<FeeChargeGenerateFormResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        charges.MapGet("/by-member/{memberId:int}", GetChargesByMemberAsync)
            .WithName("FeesChargesByMember")
            .Produces<MemberFeeChargesResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        charges.MapGet("/{id:int}", GetFeeChargeAsync)
            .WithName("FeesChargeGet")
            .Produces<FeeChargeResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        charges.MapPost("", CreateFeeChargeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargeCreate")
            .Produces<FeeChargeCreatedResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        charges.MapPost("/generate", GenerateFeeChargesAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargeGenerate")
            .Produces<FeeChargeGenerationResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // Lo que antes hacia el GET de la lista y el de Revisar ingresos:
        // ahora es una escritura explicita, idempotente y con CSRF.
        charges.MapPost("/ensure-due", EnsureDueFeeChargesAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargesEnsureDue")
            .Produces<FeeChargeEnsureDueResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        // «Emitir recibos pendientes»: recibos para las cuotas ya pagadas
        // que todavía no tienen el suyo. Idempotente.
        charges.MapPost("/emit-pending-receipts", EmitPendingReceiptsAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargesEmitPendingReceipts")
            .Produces<ReceiptEmitPendingResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        charges.MapPost("/{id:int}/cancel", CancelFeeChargeAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargeCancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        charges.MapGet("/{id:int}/payment-form", GetPaymentFormAsync)
            .WithName("FeesChargePaymentForm")
            .Produces<FeeChargePaymentFormResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        charges.MapPost("/{id:int}/payments", RecordPaymentAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargeRecordPayment")
            .Produces<FeePaymentResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        charges.MapDelete("/{id:int}/payments/{paymentId:int}", RemovePaymentAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargeRemovePayment")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        charges.MapPost(
                "/{id:int}/payments/{paymentId:int}/undo-reconciliation",
                UndoReconciliationAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesChargeUndoReconciliation")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static void MapReceipts(RouteGroupBuilder api)
    {
        var receipts = api.MapGroup("/receipts")
            .WithTags("Fees");

        receipts.MapGet("/{id:int}", GetReceiptAsync)
            .RequireAuthorization(Policies.TreasuryRead)
            .WithName("FeesReceiptGet")
            .Produces<ReceiptResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        // La descarga la pide cualquier sesión: el socio, solo los suyos;
        // Tesorería (TreasuryRead), todos. Quien no es dueño ni tesorería
        // recibe un 404, para no confirmar que el recibo existe.
        receipts.MapGet("/{id:int}/pdf", DownloadReceiptPdfAsync)
            .RequireAuthorization(Policies.Member)
            .WithName("FeesReceiptPdf")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        receipts.MapPost("/{id:int}/cancel", CancelReceiptAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("FeesReceiptCancel")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    // --- Tipos de cuota ---------------------------------------------------

    private static async Task<IResult> ListFeeTypesAsync(
        string? show,
        IFeeTypeService types,
        CancellationToken ct)
    {
        var showAll = string.Equals(show, "all", StringComparison.OrdinalIgnoreCase);
        var list = await types.ListAsync(showAll, ct);
        return Results.Ok(new FeeTypeListResponse(
            [.. list.Items.Select(FeesMapping.ToResponse)],
            list.ActiveMembersWithoutFee));
    }

    private static async Task<IResult> GetFeeTypeAsync(
        int id, IFeeTypeService types, CancellationToken ct)
    {
        var feeType = await types.GetAsync(id, ct);
        return feeType is null
            ? ApiResults.NotFound(FeesErrorCodes.TypeNotFound)
            : Results.Ok(feeType.ToResponse());
    }

    private static async Task<IResult> CreateFeeTypeAsync(
        FeeTypeRequest request, IFeeTypeService types, CancellationToken ct)
    {
        var errors = FeesValidation.Validate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var created = await types.CreateAsync(ToCommand(request), ct);
        return Results.Created($"/api/v1/fee-types/{created.Id}", created.ToResponse());
    }

    private static async Task<IResult> UpdateFeeTypeAsync(
        int id, FeeTypeRequest request, IFeeTypeService types, CancellationToken ct)
    {
        var errors = FeesValidation.Validate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        try
        {
            var updated = await types.UpdateAsync(id, ToCommand(request), ct);
            return Results.Ok(updated.ToResponse());
        }
        catch (KeyNotFoundException)
        {
            return ApiResults.NotFound(FeesErrorCodes.TypeNotFound);
        }
    }

    private static async Task<IResult> ToggleFeeTypeAsync(
        int id, IFeeTypeService types, CancellationToken ct)
    {
        // Como la pagina: un id que no existe no da error, la lista sigue
        // igual.
        await types.ToggleActiveAsync(id, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteFeeTypeAsync(
        int id, IFeeTypeService types, CancellationToken ct)
    {
        // Como la pagina: un id que no existe no da error. Uno con cuotas
        // lanza FeeValidationException(TypeHasCharges) y el traductor
        // responde 409 fees.type_has_charges.
        await types.DeleteAsync(id, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> AssignFeeTypeAsync(
        int id, IFeeTypeService types, CancellationToken ct)
    {
        var result = await types.AssignToActiveMembersAsync(id, ct);
        return Results.Ok(new FeeTypeAssignResponse(result.Assigned, result.FeeTypeName));
    }

    private static FeeTypeCommand ToCommand(FeeTypeRequest request) =>
        new(
            request.Name!.Trim(),
            request.Kind!.Value,
            request.Period!.Value,
            request.DefaultAmount!.Value,
            request.Description,
            request.DueDay ?? 10,
            request.EarlyPaymentDays ?? 5);

    // --- Cuotas -----------------------------------------------------------

    private static async Task<IResult> ListFeeChargesAsync(
        string? status,
        int? feeTypeId,
        int? year,
        string? member,
        IFeeChargeQueryService query,
        CancellationToken ct)
    {
        var page = await query.ListAsync(
            new FeeChargeListQuery(status, feeTypeId, year, member), ct);

        return Results.Ok(new FeeChargeListResponse(
            page.Status.ToWireValue(),
            [.. page.FeeTypes.Select(FeesMapping.ToResponse)],
            [.. page.Rows.Select(FeesMapping.ToResponse)],
            new FeeChargeTotalsResponse(
                page.Totals.Count,
                page.Totals.Amount,
                page.Totals.Paid,
                page.Totals.Pending)));
    }

    private static async Task<IResult> ExportFeeChargesAsync(
        string? status,
        int? feeTypeId,
        int? year,
        string? member,
        IFeeChargeQueryService query,
        IStringLocalizer<FeesText> localizer,
        CancellationToken ct)
    {
        var rows = await query.ExportAsync(
            new FeeChargeListQuery(status, feeTypeId, year, member), ct);

        var csv = rows.Select(row => new FeeChargeCsvRow(
            row.MemberNumber ?? 0,
            row.MemberName,
            row.FeeTypeName,
            row.Concept,
            FeeChargeCsvExporter.FormatDate(row.PeriodStart),
            FeeChargeCsvExporter.FormatDate(row.PeriodEnd),
            FeeChargeCsvExporter.FormatAmount(row.Amount),
            FeeChargeCsvExporter.FormatAmount(row.Paid),
            FeeChargeCsvExporter.FormatAmount(row.Pending),
            FeeChargeCsvExporter.FormatDate(row.DueDate),
            StatusLabel(localizer, row)));

        return Results.File(
            FeeChargeCsvExporter.Export(csv),
            "text/csv; charset=utf-8",
            "cuotas.csv");
    }

    private static async Task<IResult> GetCreateFormAsync(
        IFeeChargeQueryService query, CancellationToken ct)
    {
        var form = await query.GetCreateFormAsync(ct);
        return Results.Ok(new FeeChargeCreateFormResponse(
            [.. form.Members.Select(FeesMapping.ToResponse)],
            [.. form.FeeTypes.Select(FeesMapping.ToResponse)]));
    }

    private static async Task<IResult> GetGenerateFormAsync(
        int? feeTypeId,
        int? year,
        string? periodStart,
        IFeeChargeQueryService query,
        CancellationToken ct)
    {
        var form = await query.GetGenerateFormAsync(feeTypeId, year, periodStart, ct);
        return Results.Ok(ToGenerateFormResponse(form));
    }

    private static async Task<IResult> GetChargesByMemberAsync(
        int memberId,
        IMemberDirectoryService members,
        IFeeChargeQueryService query,
        CancellationToken ct)
    {
        var member = await members.GetMemberAsync(memberId, ct);
        if (member is null)
        {
            return ApiResults.NotFound(FeesErrorCodes.For(FeeRuleCode.MemberNotFound));
        }

        var charges = await query.GetByMemberAsync(memberId, ct);
        return Results.Ok(new MemberFeeChargesResponse(
            member.Id,
            member.MemberNumber,
            member.FullName,
            [.. charges.Rows.Select(FeesMapping.ToResponse)],
            charges.TotalPending));
    }

    private static async Task<IResult> GetFeeChargeAsync(
        int id, IFeeChargeQueryService query, CancellationToken ct)
    {
        var charge = await query.GetChargeAsync(id, ct);
        return charge is null
            ? ApiResults.NotFound(FeesErrorCodes.ChargeNotFound)
            : Results.Ok(charge.ToResponse());
    }

    private static async Task<IResult> CreateFeeChargeAsync(
        FeeChargeCreateRequest request,
        IFeeChargeService charges,
        CancellationToken ct)
    {
        var errors = FeesValidation.Validate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var charge = await charges.CreateAsync(
            new FeeChargeCreateCommand(
                request.MemberId!.Value,
                request.FeeTypeId!.Value,
                request.Amount!.Value,
                request.DueDate!.Value,
                request.Concept!),
            ct);

        return Results.Created(
            $"/api/v1/fee-charges/{charge.Id}",
            new FeeChargeCreatedResponse(charge.Id));
    }

    private static async Task<IResult> GenerateFeeChargesAsync(
        FeeChargeGenerateRequest request,
        IFeeChargeQueryService query,
        IFeeChargeService charges,
        CancellationToken ct)
    {
        var errors = FeesValidation.Validate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        // El periodo se resuelve con el mismo servicio que el formulario: el
        // cliente manda el inicio y el servidor calcula el fin.
        var form = await query.GetGenerateFormAsync(
            request.FeeTypeId,
            request.PeriodStart!.Value.Year,
            request.PeriodStart.Value.ToString("yyyy-MM-dd"),
            ct);

        if (form.SelectedType is null)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["feeTypeId"] = ["not_found"],
            });
        }

        if (form.SelectedRange is null)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["periodStart"] = ["not_found"],
            });
        }

        var result = await charges.GenerateAsync(
            new FeeChargeGenerateCommand(
                form.SelectedType.Id,
                form.SelectedRange.Start,
                form.SelectedRange.End,
                request.DueDate!.Value,
                request.Amount!.Value,
                request.Concept!),
            ct);

        return Results.Ok(new FeeChargeGenerationResponse(
            result.Created, result.AlreadyExisted));
    }

    // Genera los meses de cuota mensual que falten hasta hoy (y el siguiente
    // por adelantado, como el servicio diario) y devuelve cuantos ha creado.
    // Es idempotente: dos llamadas seguidas dejan las mismas cuotas.
    private static async Task<IResult> EnsureDueFeeChargesAsync(
        TimeProvider timeProvider,
        LocalTime clock,
        IRecurringFeeService recurring,
        CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(
            clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        var created = await recurring.EnsureChargesAsync(today, ct);
        return Results.Ok(new FeeChargeEnsureDueResponse(created));
    }

    private static async Task<IResult> CancelFeeChargeAsync(
        int id,
        FeeChargeCancelRequest request,
        IFeeChargeService charges,
        CancellationToken ct)
    {
        var errors = FeesValidation.Validate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        try
        {
            await charges.CancelAsync(new FeeChargeCancelCommand(id, request.Reason!), ct);
        }
        catch (KeyNotFoundException)
        {
            return ApiResults.NotFound(FeesErrorCodes.ChargeNotFound);
        }
        catch (InvalidOperationException exception) when (exception is not FeeValidationException)
        {
            // Como la pagina: la cuota ya estaba anulada. Las reglas
            // (FeeValidationException) las traduce FeesExceptionTranslator.
            return ApiResults.Conflict(FeesErrorCodes.ChargeAlreadyCancelled);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> GetPaymentFormAsync(
        int id,
        IFeeChargeQueryService query,
        TimeProvider timeProvider,
        LocalTime clock,
        CancellationToken ct)
    {
        var charge = await query.GetChargeAsync(id, ct);
        if (charge is null)
        {
            return ApiResults.NotFound(FeesErrorCodes.ChargeNotFound);
        }

        var today = DateOnly.FromDateTime(
            clock.ToLocal(timeProvider.GetUtcNow().UtcDateTime));
        var suggested = charge.Status != FeeChargeStatus.Cancelled && charge.Pending > 0
            ? charge.Pending
            : (decimal?)null;

        return Results.Ok(new FeeChargePaymentFormResponse(
            charge.ToResponse(), suggested, today));
    }

    private static async Task<IResult> RecordPaymentAsync(
        int id,
        FeePaymentRequest request,
        ICurrentMember current,
        IFeeChargeService charges,
        CancellationToken ct)
    {
        var errors = FeesValidation.Validate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        try
        {
            var payment = await charges.RecordPaymentAsync(
                new FeePaymentCommand(
                    id,
                    request.Amount!.Value,
                    request.PaidOn!.Value,
                    request.Method!.Value,
                    RecordedByMemberId: current.MemberId,
                    Notes: string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                    AllowOverpayment: request.AllowOverpayment),
                ct);

            return Results.Created(
                $"/api/v1/fee-charges/{id}/payments/{payment.Id}",
                new FeePaymentResponse(
                    payment.Id,
                    payment.Amount,
                    payment.PaidOn,
                    payment.Method,
                    payment.BankTransactionId,
                    payment.Notes));
        }
        catch (KeyNotFoundException)
        {
            return ApiResults.NotFound(FeesErrorCodes.ChargeNotFound);
        }
    }

    private static async Task<IResult> RemovePaymentAsync(
        int id,
        int paymentId,
        IFeeChargeService charges,
        CancellationToken ct)
    {
        try
        {
            await charges.RemovePaymentAsync(paymentId, ct);
        }
        catch (KeyNotFoundException)
        {
            // Como la pagina: si ya no existe, el estado deseado.
        }

        return Results.NoContent();
    }

    private static async Task<IResult> UndoReconciliationAsync(
        int id,
        int paymentId,
        IFeeChargeQueryService query,
        IPaymentReconciliationService reconciliation,
        CancellationToken ct)
    {
        var transactionId = await query.GetPaymentBankTransactionIdAsync(paymentId, ct);
        if (transactionId is null)
        {
            return ApiResults.NotFound(FeesErrorCodes.PaymentNotFound);
        }

        try
        {
            await reconciliation.UndoAsync(transactionId.Value, ct);
        }
        catch (ReconciliationException)
        {
            // Como la pagina: no se puede deshacer y se queda la ficha.
            return ApiResults.NotFound(FeesErrorCodes.ReconciliationNotAvailable);
        }

        return Results.NoContent();
    }

    // --- Recibos --------------------------------------------------------

    private static async Task<IResult> EmitPendingReceiptsAsync(
        IReceiptService receipts, CancellationToken ct)
    {
        var emitted = await receipts.EmitPendingAsync(ct);
        return Results.Ok(new ReceiptEmitPendingResponse(emitted));
    }

    private static async Task<IResult> GetReceiptAsync(
        int id, IReceiptService receipts, CancellationToken ct)
    {
        var receipt = await receipts.GetDetailsAsync(id, ct);
        return receipt is null
            ? ApiResults.NotFound(FeesErrorCodes.ReceiptNotFound)
            : Results.Ok(receipt.ToResponse());
    }

    private static async Task<IResult> CancelReceiptAsync(
        int id,
        ReceiptCancelRequest request,
        IReceiptService receipts,
        CancellationToken ct)
    {
        var errors = FeesValidation.Validate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        try
        {
            await receipts.CancelAsync(new ReceiptCancelCommand(id, request.Reason!), ct);
        }
        catch (KeyNotFoundException)
        {
            return ApiResults.NotFound(FeesErrorCodes.ReceiptNotFound);
        }
        catch (InvalidOperationException)
        {
            return ApiResults.Conflict(FeesErrorCodes.ReceiptAlreadyCancelled);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> DownloadReceiptPdfAsync(
        int id,
        ICurrentMember current,
        IReceiptService receipts,
        IReceiptPdfGenerator pdf,
        IStringLocalizer<FeesText> localizer,
        CancellationToken ct)
    {
        var details = await receipts.GetDetailsAsync(id, ct);
        if (details is null)
        {
            return ApiResults.NotFound(FeesErrorCodes.ReceiptNotFound);
        }

        var isOwn = current.MemberId == details.MemberId;
        var isTreasuryRead = current.IsInRole(AppRole.Treasurer)
            || current.IsInRole(AppRole.Secretary)
            || current.IsInRole(AppRole.President)
            || current.IsInRole(AppRole.Admin);
        if (!isOwn && !isTreasuryRead)
        {
            return ApiResults.NotFound(FeesErrorCodes.ReceiptNotFound);
        }

        var document = ReceiptPresenter.Build(details, localizer);
        return Results.File(
            pdf.Generate(document),
            "application/pdf",
            $"recibo-{details.Number}.pdf");
    }

    // --- Mis cuotas -------------------------------------------------------

    private static async Task<IResult> GetMyFeesAsync(
        ICurrentMember current,
        IMemberDirectoryService members,
        IFeeChargeQueryService query,
        CancellationToken ct)
    {
        var memberId = current.MemberId;
        if (memberId is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        // GetMemberAsync devuelve null para las cuentas tecnicas: no son
        // socias y no tienen cuotas que ver, asi que la lista va vacia.
        var member = await members.GetMemberAsync(memberId.Value, ct);
        if (member is null)
        {
            return Results.Ok(new MyFeesResponse([], 0));
        }

        var charges = await query.GetByMemberAsync(member.Id, ct);
        return Results.Ok(new MyFeesResponse(
            [.. charges.Rows.Select(FeesMapping.ToMyResponse)],
            charges.TotalPending));
    }

    // --- Ayudas -----------------------------------------------------------

    private static FeeChargeGenerateFormResponse ToGenerateFormResponse(
        FeeChargeGenerateForm form)
    {
        var hasPreview = form.HasPreview && form.SelectedType is not null
            && form.SelectedRange is not null;

        return new FeeChargeGenerateFormResponse(
            [.. form.FeeTypes.Select(FeesMapping.ToResponse)],
            form.SelectedType?.ToResponse(),
            [.. form.PeriodRanges.Select(FeesMapping.ToResponse)],
            form.SelectedRange?.ToResponse(),
            form.Year,
            form.CurrentYear,
            form.HasPreview,
            form.ToCreate,
            form.AlreadyExisted,
            hasPreview ? DefaultConcept(form.SelectedType!, form.SelectedRange!) : null,
            hasPreview ? form.SelectedType!.DefaultAmount : null,
            hasPreview ? form.SelectedRange!.End : null);
    }

    // Mismo texto inicial que pone la pagina de generacion.
    private static string DefaultConcept(FeeTypeOption feeType, FeePeriodRange range) =>
        feeType.Period == FeePeriod.Annual
            ? $"{feeType.Name} {range.Start.Year}"
            : $"{feeType.Name} {range.Start:MM/yyyy}\u2013{range.End:MM/yyyy}";

    private static string StatusLabel(
        IStringLocalizer<FeesText> localizer, FeeChargeItem row)
    {
        var label = localizer[$"Status_{row.Status}"].Value;
        return row.Overdue ? $"{label} ({localizer["Charges_Overdue"].Value})" : label;
    }
}
