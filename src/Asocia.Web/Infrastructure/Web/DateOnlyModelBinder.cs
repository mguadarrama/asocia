using Asocia.Web.Resources.Shared;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Asocia.Web.Infrastructure.Web;

// Binder de DateOnly y DateOnly? que no depende de la cultura: acepta
// dd/mm/aaaa (con o sin ceros) y aaaa-mm-dd. Una fecha imposible como
// 31/02/2026 da un error de modelo traducido en vez de intentar adivinar.
public sealed class DateOnlyModelBinder(IStringLocalizerFactory localizers) : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var result = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (result == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, result);
        var value = result.FirstValue;

        if (string.IsNullOrWhiteSpace(value))
        {
            // Un campo opcional vacio es un valor valido (sin fecha).
            if (bindingContext.ModelMetadata.IsReferenceOrNullableType)
            {
                bindingContext.Result = ModelBindingResult.Success(null);
            }
            else
            {
                AddInvalidDateError(bindingContext);
            }

            return Task.CompletedTask;
        }

        if (DateText.TryParse(value, out var date))
        {
            bindingContext.Result = ModelBindingResult.Success(date);
            return Task.CompletedTask;
        }

        AddInvalidDateError(bindingContext);
        return Task.CompletedTask;
    }

    private void AddInvalidDateError(ModelBindingContext bindingContext)
    {
        var text = localizers.Create(typeof(ValidationText));
        bindingContext.ModelState.TryAddModelError(
            bindingContext.ModelName, text["ModelBinding_InvalidDate"]);
        bindingContext.Result = ModelBindingResult.Failed();
    }
}

public sealed class DateOnlyModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var type = Nullable.GetUnderlyingType(context.Metadata.ModelType) ?? context.Metadata.ModelType;
        if (type != typeof(DateOnly))
        {
            return null;
        }

        var localizers = context.Services.GetRequiredService<IStringLocalizerFactory>();
        return new DateOnlyModelBinder(localizers);
    }
}
