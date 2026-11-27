using System.Text.RegularExpressions;
using Asocia.Core.Members;
using Asocia.Infrastructure.Members;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Ledger;
using Asocia.Tests.Members;
using Asocia.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Shared;

// Tarea 053: todas las acciones se ven como botones, naveguen (<a class="button">)
// o envien un formulario (<button class="button">). Estos tests recorren las
// paginas principales con un administrador y comprueban las variantes del
// sistema: primario, secundario, peligro y pequeño. Siguen siendo enlaces de
// texto la paginacion, «Ver todos», el nombre de un socio y los enlaces dentro
// del texto corrido.
public sealed class ActionButtonsTests : IDisposable
{
    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task Members_UseButtons_ForTheHeaderActionsAndTheRowActions()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia1@example.org", number: 2);

        var list = await MembersTestHelper.GetStringAsync(client, adminId, "/Members");

        // Cabecera: un primario y el resto secundarios.
        AssertLink(list, "Nueva alta", primary: true);
        AssertLink(list, "Importar", primary: false, "secondary");
        AssertLink(list, "Exportar CSV", primary: false, "secondary");

        // Acciones de fila: siempre pequenas y secundarias.
        AssertLink(list, "Ver", primary: false, "secondary", "small");
        AssertLink(list, "Editar", primary: false, "secondary", "small");

        // Lo que navega no se convierte en <button>, y el nombre del socio
        // sigue siendo un enlace de texto.
        Assert.DoesNotContain("<button", FindAnchor(list, "Nueva alta"), StringComparison.Ordinal);
        var memberName = FindAnchor(list, "Marta Puig Soler");
        Assert.NotNull(memberName);
        Assert.DoesNotContain("button", string.Join(' ', ClassTokens(memberName!)));
    }

    [Fact]
    public async Task MemberDetails_UseButtons_WithOnePrimaryAndDangerForLeaving()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "socia1@example.org", number: 2);

        var details = await MembersTestHelper.GetStringAsync(client, adminId, $"/Members/Details/{memberId}");

        AssertLink(details, "Editar", primary: true);
        AssertButton(details, "Enviar invitación", primary: false, "secondary");
        AssertLink(details, "Dar de baja", primary: false, "danger");
        AssertLink(details, "Volver a la lista", primary: false, "secondary");

        // El formulario en linea del aviso no rompe la fila: el boton y los
        // enlaces van dentro del mismo contenedor .actions.
        var actions = Regex.Match(details, "class=\"actions\".*?</div>", RegexOptions.Singleline);
        Assert.True(actions.Success, "La ficha no agrupa sus acciones en .actions.");
        Assert.Contains("Dar de baja", actions.Value, StringComparison.Ordinal);
        Assert.Contains("Editar", actions.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FeeTypes_UseButtons_ForCreatingAndForEachRow()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        await SeedFeeTypeAsync(factory);

        var html = await MembersTestHelper.GetStringAsync(client, adminId, "/Fees/Types");

        AssertLink(html, "Nuevo tipo de cuota", primary: true);
        AssertLink(html, "Volver", primary: false, "secondary");
        AssertLink(html, "Editar", primary: false, "secondary", "small");
        AssertButton(html, "Desactivar", primary: false, "secondary", "small");
    }

    [Fact]
    public async Task Banking_UsesButtons_ForFilteringAndClearing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        await LedgerTestHelper.SeedTransactionAsync(factory.Services, amount: -20m);

        // Filtrar es un <button type=submit> primario; Limpiar es un enlace
        // secundario. El enlace sigue siendo un enlace.
        var html = await MembersTestHelper.GetStringAsync(client, adminId, "/Banking?kind=expense");
        AssertButton(html, "Filtrar", primary: true);
        AssertLink(html, "Limpiar", primary: false, "secondary");

        // El nombre del socio dentro del pill es un dato con enlace: texto.
        var row = await MembersTestHelper.GetStringAsync(client, adminId, "/Banking");
        Assert.Contains("Movimientos del banco", row, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cash_UsesButtons_ForThePanelAndTheRowActions()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        await CashTestHelper.SeedCashAccountAsync(factory.Services);

        var html = await MembersTestHelper.GetStringAsync(client, adminId, "/Ledger/Cash");

        AssertButton(html, "Añadir apunte", primary: true);
        AssertButton(html, "Buscar socio", primary: false, "secondary");

        // El desplegable de cobro en efectivo es un summary con aspecto de
        // boton secundario.
        var summary = FindElement(html, "summary", "Cobro de cuota en efectivo");
        Assert.NotNull(summary);
        Assert.Contains("secondary", ClassTokens(summary!));
    }

    [Fact]
    public async Task Categories_UseButtons_ForCreatingAndEditing()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        await LedgerTestHelper.SeedCategoryAsync(factory.Services);

        var html = await MembersTestHelper.GetStringAsync(client, adminId, "/Ledger/Categories");

        AssertLink(html, "Nueva categoría", primary: true);
        AssertLink(html, "Editar", primary: false, "secondary", "small");
        AssertButton(html, "Desactivar", primary: false, "secondary", "small");
    }

    [Fact]
    public async Task Roles_KeepTheSubmitPrimaryByDefault()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);

        var html = await MembersTestHelper.GetStringAsync(client, adminId, "/Settings/Roles");

        // Guardar no lleva modificador: button[type=submit] ya es primario.
        var save = FindElement(html, "button", "Guardar");
        Assert.NotNull(save);
        var tokens = ClassTokens(save!).ToList();
        Assert.DoesNotContain("secondary", tokens);
        Assert.DoesNotContain("danger", tokens);
    }

    [Fact]
    public async Task SystemAccounts_UseSmallRowButtons_AndDangerForDeleting()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        await SeedSystemAccountAsync(factory, "tecnic@example.org");

        var html = await MembersTestHelper.GetStringAsync(client, adminId, "/Settings/Roles");

        AssertButton(html, "Desactivar", primary: false, "secondary", "small");

        var delete = FindElement(html, "button", "Borrar");
        Assert.NotNull(delete);
        var tokens = ClassTokens(delete!).ToList();
        Assert.Contains("button", tokens);
        Assert.Contains("danger", tokens);
        Assert.Contains("small", tokens);
    }

    [Fact]
    public async Task MemberDetails_ConvertToSystemAccount_IsADangerButton()
    {
        using var factory = new AsociaWebFactory(_data.Path);
        var client = factory.CreateClient();
        var adminId = await SeedAdminAsync(factory);
        var memberId = await MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "administradora@example.org", number: 2, roles: AppRole.Admin);

        var details = await MembersTestHelper.GetStringAsync(client, adminId, $"/Members/Details/{memberId}");

        var button = FindElement(details, "button", "Convertir en cuenta técnica");
        Assert.NotNull(button);
        var tokens = ClassTokens(button!).ToList();
        Assert.Contains("button", tokens);
        Assert.Contains("danger", tokens);
    }

    private static Task<int> SeedAdminAsync(AsociaWebFactory factory) =>
        MembersTestHelper.SeedMemberAsync(
            factory.Services, email: "admin@example.org", number: 1, roles: AppRole.Admin);

    private static async Task<int> SeedSystemAccountAsync(AsociaWebFactory factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var (account, error) = await SystemAccountService.CreateAsync(db, time, "Tècnica Prova", email);
        Assert.Equal(SystemAccountError.None, error);
        return account!.Id;
    }

    private static async Task SeedFeeTypeAsync(AsociaWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        db.FeeTypes.Add(TestData.FeeType(name: "Cuota anual"));
        await db.SaveChangesAsync();
    }

    // Un enlace de accion: sigue siendo <a> y lleva .button con sus variantes.
    private static void AssertLink(string html, string text, bool primary, params string[] modifiers)
    {
        var anchor = FindAnchor(html, text);
        Assert.True(anchor is not null, $"No se encontro el enlace «{text}».");
        var tokens = ClassTokens(anchor!).ToList();
        Assert.Contains("button", tokens);
        if (primary)
        {
            Assert.DoesNotContain("secondary", tokens);
            Assert.DoesNotContain("danger", tokens);
        }
        else
        {
            foreach (var modifier in modifiers)
            {
                Assert.Contains(modifier, tokens);
            }
        }
    }

    // Un boton de formulario: lleva .button salvo que sea el submit primario
    // por defecto, que puede ir sin clase.
    private static void AssertButton(string html, string text, bool primary, params string[] modifiers)
    {
        var button = FindElement(html, "button", text);
        Assert.True(button is not null, $"No se encontro el boton «{text}».");
        var tokens = ClassTokens(button!).ToList();
        if (primary)
        {
            Assert.DoesNotContain("secondary", tokens);
            Assert.DoesNotContain("danger", tokens);
            return;
        }

        Assert.Contains("button", tokens);
        foreach (var modifier in modifiers)
        {
            Assert.Contains(modifier, tokens);
        }
    }

    private static string? FindAnchor(string html, string text) =>
        FindElement(html, "a", text);

    private static string? FindElement(string html, string tag, string text)
    {
        var pattern = $"<{tag}\\b(?<attrs>[^>]*)>(?<inner>.*?)</{tag}>";
        foreach (Match match in Regex.Matches(html, pattern, RegexOptions.Singleline))
        {
            var inner = Regex.Replace(match.Groups["inner"].Value, "<[^>]+>", "");
            inner = Regex.Replace(inner, "\\s+", " ").Trim();
            if (string.Equals(inner, text, StringComparison.Ordinal))
            {
                return match.Value;
            }
        }

        return null;
    }

    private static IEnumerable<string> ClassTokens(string element)
    {
        var match = Regex.Match(element, "class=\"(?<classes>[^\"]*)\"");
        return match.Success
            ? match.Groups["classes"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            : [];
    }
}
