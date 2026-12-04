using Asocia.Core.Ledger;
using Asocia.Web.Auth;

namespace Asocia.Web.Api.Ledger;

// Endpoints de Clasificar (cola de pendientes) y de Movimientos (los ya
// clasificados). Hacen lo mismo que Pages/Ledger/Classify y
// Pages/Ledger/Movements: validan la forma de la entrada, comprueban la
// política y llaman a los servicios de Core/Ledger. Nada de reglas de
// negocio aquí.
internal static class LedgerMovementsEndpoints
{
    // La cola de Clasificar muestra 25 tarjetas por página
    // (LedgerMovementQueryService.PageSize).
    private const int ClassificationPageSize = 25;

    public static void Map(RouteGroupBuilder api)
    {
        var movements = api.MapGroup("/ledger-movements")
            .RequireAuthorization(Policies.TreasuryRead)
            .WithTags("Ledger");

        movements.MapGet("", ListMovementsAsync)
            .WithName("LedgerMovementsList")
            .Produces<ClassifiedMovementsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        movements.MapGet("/pending", GetPendingAsync)
            .WithName("LedgerMovementsPending")
            .Produces<ClassificationQueueResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        movements.MapPost("/classify-suggestions", ApplySuggestionsAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerMovementsApplySuggestions")
            .Produces<ApplySuggestionsResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        movements.MapPost("/{id:int}/classify", ClassifyAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerMovementsClassify")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        movements.MapPost("/{id:int}/unclassify", UnclassifyAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerMovementsUnclassify")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        movements.MapPut("/{id:int}/category", ChangeMovementCategoryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerMovementsChangeCategory")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        movements.MapDelete("/{id:int}/category", RemoveMovementCategoryAsync)
            .RequireAuthorization(Policies.Treasury)
            .WithName("LedgerMovementsRemoveCategory")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> GetPendingAsync(
        int? accountId,
        LedgerMovementKind? kind,
        int? pageNumber,
        ILedgerMovementQueryService movements,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidatePaging(accountId, pageNumber);
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var queue = await movements.GetClassificationQueueAsync(
            new ClassificationQueueQuery(
                accountId,
                (kind ?? LedgerMovementKind.All).ToQueryValue(),
                pageNumber),
            ct);

        return Results.Ok(queue.ToResponse(ClassificationPageSize));
    }

    private static async Task<IResult> ClassifyAsync(
        int id,
        ClassifyMovementRequest request,
        ICategorizationService categorization,
        ICurrentMember current,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCategoryId(request.CategoryId, "categoryId");
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        await categorization.ClassifyAsync(
            id, request.CategoryId!.Value, request.Learn ?? RuleScope.None, reviewer.Value, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> UnclassifyAsync(
        int id, ICategorizationService categorization, CancellationToken ct)
    {
        await categorization.UnclassifyAsync(id, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ApplySuggestionsAsync(
        ICategorizationService categorization,
        ICurrentMember current,
        CancellationToken ct)
    {
        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        var count = await categorization.ApplySuggestionsAsync(reviewer.Value, ct);
        return Results.Ok(new ApplySuggestionsResponse(count));
    }

    private static async Task<IResult> ListMovementsAsync(
        int? year, int? categoryId, ILedgerMovementQueryService movements, CancellationToken ct)
    {
        if (categoryId is <= 0)
        {
            return ApiResults.Validation(new Dictionary<string, string[]>
            {
                ["categoryId"] = ["invalid"],
            });
        }

        var movementsPage = await movements.GetClassifiedAsync(year, categoryId, ct);
        return Results.Ok(movementsPage.ToResponse());
    }

    private static async Task<IResult> ChangeMovementCategoryAsync(
        int id,
        MovementCategoryRequest request,
        ICategorizationService categorization,
        ICurrentMember current,
        CancellationToken ct)
    {
        var errors = LedgerValidation.ValidateCategoryId(request.CategoryId, "categoryId");
        if (errors.Count > 0)
        {
            return ApiResults.Validation(errors);
        }

        var reviewer = current.MemberId;
        if (reviewer is null)
        {
            return ApiResults.Unauthorized(ApiErrorCodes.AuthRequired);
        }

        // Cambiar la categoría desde Movimientos no aprende regla, igual que
        // la página (RuleScope.None).
        await categorization.ClassifyAsync(
            id, request.CategoryId!.Value, RuleScope.None, reviewer.Value, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoveMovementCategoryAsync(
        int id, ICategorizationService categorization, CancellationToken ct)
    {
        await categorization.UnclassifyAsync(id, ct);
        return Results.NoContent();
    }
}
