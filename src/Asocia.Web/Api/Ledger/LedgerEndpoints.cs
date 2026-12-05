using Asocia.Core.Ledger;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Ledger;

// Endpoints de cajas de efectivo. Hacen lo mismo que las páginas Razor de
// Pages/Ledger/CashAccounts: validan la forma de la entrada, comprueban la
// política y llaman a ICashAccountService. Nada de reglas de negocio aquí.
// El resto de grupos está en sus propios ficheros y los mapea MapLedgerApi.
public static class LedgerEndpoints
{
    public static RouteGroupBuilder MapLedgerApi(this RouteGroupBuilder api)
    {
        api.WithApiExceptionTranslator<LedgerExceptionTranslator>();

        MapCashAccounts(api);
        LedgerCashEntriesEndpoints.Map(api);
        LedgerCategoriesEndpoints.Map(api);
        LedgerMovementsEndpoints.Map(api);
        LedgerAccountStatementEndpoints.Map(api);
        LedgerExportEndpoints.Map(api);

        return api;
    }

    private static void MapCashAccounts(RouteGroupBuilder api)
    {
        var accounts = api.MapGroup("/cash-accounts")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Ledger");

        accounts.MapGet("", ListCashAccountsAsync)
            .WithName("LedgerCashAccountsList")
            .Produces<CashAccountListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        accounts.MapGet("/{id:int}", GetCashAccountAsync)
            .WithName("LedgerCashAccountsGet")
            .Produces<CashAccountResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        accounts.MapPost("", CreateCashAccountAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCashAccountsCreate")
            .Produces<CashAccountResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        accounts.MapPut("/{id:int}", UpdateCashAccountAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCashAccountsUpdate")
            .Produces<CashAccountResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        accounts.MapPost("/{id:int}/toggle-active", ToggleCashAccountAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCashAccountsToggleActive")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> ListCashAccountsAsync(
        ICashAccountService accounts, CancellationToken ct)
    {
        var rows = await accounts.ListAsync(ct);
        return Results.Ok(new CashAccountListResponse(
            [.. rows.Select(LedgerMapping.ToResponse)]));
    }

    private static async Task<IResult> GetCashAccountAsync(
        int id, ICashAccountService accounts, CancellationToken ct)
    {
        var account = await accounts.GetAsync(id, ct);
        return account is null
            ? ApiResults.NotFound(LedgerErrorCodes.CashAccountNotFound)
            : Results.Ok(account.ToResponse());
    }

    private static async Task<IResult> CreateCashAccountAsync(
        CashAccountRequest request, ICashAccountService accounts, CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCashAccount(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var created = await accounts.CreateAsync(ToCommand(request), ct);
        return Results.Created($"/api/v1/cash-accounts/{created.Id}", created.ToResponse());
    }

    private static async Task<IResult> UpdateCashAccountAsync(
        int id, CashAccountRequest request, ICashAccountService accounts, CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCashAccount(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var updated = await accounts.UpdateAsync(id, ToCommand(request), ct);
        return Results.Ok(updated.ToResponse());
    }

    private static async Task<IResult> ToggleCashAccountAsync(
        int id, ICashAccountService accounts, CancellationToken ct)
    {
        // Como la página: un id que no existe no da error.
        await accounts.ToggleActiveAsync(id, ct);
        return Results.NoContent();
    }

    private static CashAccountCommand ToCommand(CashAccountRequest request) =>
        new(
            request.Name!.Trim(),
            request.OpeningBalance!.Value,
            request.OpeningDate!.Value,
            request.IsActive ?? true);
}
