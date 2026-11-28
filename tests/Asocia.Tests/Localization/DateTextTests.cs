using System.Globalization;
using Asocia.Web.Infrastructure.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Primitives;

namespace Asocia.Tests.Localization;

// Tarea 047: las fechas de la web se escriben siempre dd/mm/aaaa, sin
// depender de la cultura del navegador ni de la del servidor.
public sealed class DateTextTests
{
    [Theory]
    [InlineData("5/3/2026")]
    [InlineData("05/03/2026")]
    [InlineData("2026-03-05")]
    public void Binder_AcceptsDayMonthYearAndIso(string raw)
    {
        var context = Bind(raw);

        Assert.True(context.Result.IsModelSet);
        Assert.Equal(new DateOnly(2026, 3, 5), context.Result.Model);
        Assert.All(context.ModelState.Values, entry => Assert.Empty(entry.Errors));
    }

    [Fact]
    public void Binder_WithImpossibleDate_AddsTranslatedError()
    {
        var context = Bind("31/02/2026", culture: "es");

        Assert.False(context.Result.IsModelSet);
        var error = Assert.Single(context.ModelState["LeftOn"]!.Errors);
        Assert.Equal("Fecha no válida. Usa el formato dd/mm/aaaa", error.ErrorMessage);
    }

    [Fact]
    public void Binder_WithImpossibleDate_AddsCatalanError()
    {
        var context = Bind("31/02/2026", culture: "ca");

        var error = Assert.Single(context.ModelState["LeftOn"]!.Errors);
        Assert.Equal("Data no vàlida. Fes servir el format dd/mm/aaaa", error.ErrorMessage);
    }

    [Fact]
    public void Binder_EmptyNullableDate_IsNull()
    {
        var context = Bind("");

        Assert.True(context.Result.IsModelSet);
        Assert.Null(context.Result.Model);
        Assert.All(context.ModelState.Values, entry => Assert.Empty(entry.Errors));
    }

    [Fact]
    public void Binder_MissingValue_LeavesTheModelUnbound()
    {
        var context = Bind(raw: null);

        Assert.False(context.Result.IsModelSet);
        Assert.Empty(context.ModelState);
    }

    [Fact]
    public void Format_DateOnly_IsDayMonthYear()
    {
        Assert.Equal("05/03/2026", DateText.Format(new DateOnly(2026, 3, 5)));
        Assert.Equal("15/03/2026", DateText.Format(new DateOnly(2026, 3, 15)));
    }

    [Fact]
    public void Format_DateTime_IncludesHoursAndMinutes()
    {
        Assert.Equal("05/03/2026 09:07", DateText.Format(new DateTime(2026, 3, 5, 9, 7, 0)));
    }

    private static DefaultModelBindingContext Bind(string? raw, string? culture = null)
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .BuildServiceProvider();

        var localizers = services.GetRequiredService<IStringLocalizerFactory>();
        var binder = new DateOnlyModelBinder(localizers);

        var metadataProvider = new EmptyModelMetadataProvider();
        var values = raw is null
            ? new FormCollection(new Dictionary<string, StringValues>())
            : new FormCollection(new Dictionary<string, StringValues> { ["LeftOn"] = raw });

        var context = new DefaultModelBindingContext
        {
            ModelName = "LeftOn",
            ModelMetadata = metadataProvider.GetMetadataForType(typeof(DateOnly?)),
            ModelState = new ModelStateDictionary(),
            ValueProvider = new FormValueProvider(BindingSource.Form, values, CultureInfo.InvariantCulture),
        };

        using var scope = new CultureScope(culture);
        binder.BindModelAsync(context).GetAwaiter().GetResult();
        return context;
    }

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previous = CultureInfo.CurrentUICulture;

        public CultureScope(string? culture)
        {
            if (culture is not null)
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);
            }
        }

        public void Dispose() => CultureInfo.CurrentUICulture = _previous;
    }
}
