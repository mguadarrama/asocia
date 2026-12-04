using Asocia.Core.Ledger;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Ledger;

// Endpoints de las categorías del libro y de las reglas aprendidas. Hacen lo
// mismo que Pages/Ledger/Categories y Pages/Ledger/Rules: validan la forma de
// la entrada y llaman a los servicios de Core/Ledger. Nada de reglas de
// negocio aquí.
internal static class LedgerCategoriesEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        MapCategories(api);
        MapRules(api);
    }

    private static void MapCategories(RouteGroupBuilder api)
    {
        var categories = api.MapGroup("/ledger-categories")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Ledger");

        categories.MapGet("", ListCategoriesAsync)
            .WithName("LedgerCategoriesList")
            .Produces<LedgerCategoryListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        categories.MapGet("/next-sort-order", GetNextSortOrderAsync)
            .WithName("LedgerCategoriesNextSortOrder")
            .Produces<LedgerCategorySortOrderResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        categories.MapGet("/{id:int}", GetCategoryAsync)
            .WithName("LedgerCategoriesGet")
            .Produces<LedgerCategoryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        categories.MapPost("", CreateCategoryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCategoriesCreate")
            .Produces<LedgerCategoryResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict);

        categories.MapPut("/{id:int}", UpdateCategoryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCategoriesUpdate")
            .Produces<LedgerCategoryResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        categories.MapPost("/{id:int}/toggle-active", ToggleCategoryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCategoriesToggleActive")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static void MapRules(RouteGroupBuilder api)
    {
        var rules = api.MapGroup("/category-rules")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Ledger");

        rules.MapGet("", ListRulesAsync)
            .WithName("LedgerCategoryRulesList")
            .Produces<CategoryRuleListResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        rules.MapPut("/{id:int}/category", ChangeRuleCategoryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCategoryRulesChangeCategory")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        rules.MapDelete("/{id:int}", DeleteRuleAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerCategoryRulesDelete")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> ListCategoriesAsync(
        ILedgerCategoryService categories, CancellationToken ct)
    {
        var list = await categories.ListAsync(ct);
        return Results.Ok(new LedgerCategoryListResponse(
            [.. list.Select(LedgerMapping.ToResponse)]));
    }

    private static async Task<IResult> GetNextSortOrderAsync(
        LedgerCategoryKind? kind, ILedgerCategoryService categories, CancellationToken ct)
    {
        if (kind is null)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["kind"] = ["required"],
            });
        }

        var sortOrder = await categories.GetNextSortOrderAsync(kind.Value, ct);
        return Results.Ok(new LedgerCategorySortOrderResponse(sortOrder));
    }

    private static async Task<IResult> GetCategoryAsync(
        int id, ILedgerCategoryService categories, CancellationToken ct)
    {
        var category = await categories.GetAsync(id, ct);
        return category is null
            ? ApiResults.NotFound(LedgerErrorCodes.CategoryNotFound)
            : Results.Ok(category.ToResponse());
    }

    private static async Task<IResult> CreateCategoryAsync(
        LedgerCategoryCreateRequest request,
        ILedgerCategoryService categories,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCategoryCreate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        // Como el formulario de alta: si no llega el orden, se usa el
        // siguiente hueco del tipo.
        var sortOrder = request.SortOrder
            ?? await categories.GetNextSortOrderAsync(request.Kind!.Value, ct);

        var created = await categories.CreateAsync(
            new LedgerCategoryCommand(
                request.Name!.Trim(),
                request.Kind!.Value,
                sortOrder,
                request.IsActive ?? true),
            ct);

        return Results.Created(
            $"/api/v1/ledger-categories/{created.Id}", created.ToResponse());
    }

    private static async Task<IResult> UpdateCategoryAsync(
        int id,
        LedgerCategoryUpdateRequest request,
        ILedgerCategoryService categories,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCategoryUpdate(request);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var updated = await categories.UpdateAsync(
            id,
            new LedgerCategoryUpdateCommand(
                request.Name!.Trim(),
                request.SortOrder ?? 0,
                request.IsActive ?? true),
            ct);

        return Results.Ok(updated.ToResponse());
    }

    private static async Task<IResult> ToggleCategoryAsync(
        int id, ILedgerCategoryService categories, CancellationToken ct)
    {
        // Como la página: un id que no existe no da error.
        await categories.ToggleActiveAsync(id, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ListRulesAsync(
        ICategorizationService categorization, CancellationToken ct)
    {
        var rules = await categorization.GetRulesAsync(ct);
        return Results.Ok(new CategoryRuleListResponse(
            [.. rules.Select(LedgerMapping.ToResponse)]));
    }

    private static async Task<IResult> ChangeRuleCategoryAsync(
        int id,
        CategoryRuleCategoryRequest request,
        ICategorizationService categorization,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCategoryId(request.CategoryId, "categoryId");
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        await categorization.ChangeRuleCategoryAsync(id, request.CategoryId!.Value, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteRuleAsync(
        int id, ICategorizationService categorization, CancellationToken ct)
    {
        // Como la página: un id que ya no existe no da error.
        await categorization.DeleteRuleAsync(id, ct);
        return Results.NoContent();
    }
}
