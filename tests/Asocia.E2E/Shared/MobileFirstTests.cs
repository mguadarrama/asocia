using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.E2E.Support;
using Asocia.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace Asocia.E2E.Shared;

// Tarea 054: el CSS es mobile first. En un móvil de 390 px ninguna pantalla
// desborda, las tablas largas se leen como tarjetas (con la etiqueta de su
// columna delante, sacada de data-label) y todo botón mide 44 px de alto como
// mínimo. A 1280 px las mismas tablas vuelven a ser tablas y las acciones de
// fila recuperan su tamaño compacto.
public sealed class MobileFirstTests(ITestOutputHelper output) : IAsyncLifetime
{
    private KestrelFactory? _factory;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private string _baseUrl = "";
    private int _adminId;
    private int _memberId;
    private int _accountId;

    public async Task InitializeAsync()
    {
        _factory = new KestrelFactory();
        using var starter = _factory.CreateClient();
        _baseUrl = starter.BaseAddress?.ToString()
            ?? throw new InvalidOperationException("Kestrel no publico su direccion.");
        output.WriteLine($"base={_baseUrl}");

        (_adminId, _memberId, _accountId) = await SeedAsync(_factory.Services);

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync();
    }

    public async Task DisposeAsync()
    {
        if (_browser is not null)
        {
            await _browser.DisposeAsync();
        }

        _playwright?.Dispose();

        var dataPath = _factory?.DataPath;
        _factory?.Dispose();

        if (dataPath is not null)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dataPath, recursive: true);
        }
    }

    [Fact]
    public async Task MainPages_At390px_HaveNoHorizontalScroll()
    {
        var (page, trace) = await OpenAsync(390, 844, nameof(MainPages_At390px_HaveNoHorizontalScroll));
        await using var _ = trace;

        var pages = new (string Name, string Url)[]
        {
            ("Inicio", "Index"),
            ("Socios", "Members"),
            ("Ficha del socio", $"Members/Details/{_memberId}"),
            ("Movimientos del banco", $"Banking?accountId={_accountId}"),
            ("Caja", "Ledger/Cash"),
            ("Quien debe que", "Fees/Charges"),
            ("Revisar ingresos", "Banking/Reconcile"),
            ("Ajustes, roles", "Settings/Roles"),
        };

        foreach (var item in pages)
        {
            await page.GotoAsync(_baseUrl + item.Url);
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            var overflow = await page.EvaluateAsync<int>(
                "document.documentElement.scrollWidth - document.documentElement.clientWidth");
            Assert.True(overflow <= 0, $"«{item.Name}» desborda {overflow}px a 390px de ancho.");
        }

        trace.MarkPassed();
    }

    [Fact]
    public async Task Roles_At390px_SystemAccountButtonsAreBigEnough()
    {
        var (page, trace) = await OpenAsync(390, 844, nameof(Roles_At390px_SystemAccountButtonsAreBigEnough));
        await using var _ = trace;

        await page.GotoAsync($"{_baseUrl}Settings/Roles");
        await page.GetByText("Tecnica E2E").First.WaitForAsync();

        var overflow = await page.EvaluateAsync<int>(
            "document.documentElement.scrollWidth - document.documentElement.clientWidth");
        Assert.True(overflow <= 0, $"«Ajustes, roles» desborda {overflow}px a 390px de ancho.");

        var count = await page.Locator("td.row-actions button").CountAsync();
        Assert.True(count >= 2, $"Se esperaban las acciones de la cuenta tecnica y hay {count}.");

        var small = await page.EvaluateAsync<string[]>(
            @"() => [...document.querySelectorAll('td.row-actions button')]
                .filter(el => el.getBoundingClientRect().width > 0)
                .filter(el => el.getBoundingClientRect().height < 44)
                .map(el => '«' + el.textContent.trim() + '» ' + el.getBoundingClientRect().height.toFixed(1) + 'px')");
        Assert.True(
            small.Length == 0,
            $"En Ajustes, roles hay botones de cuentas tecnicas de menos de 44 px: {string.Join(", ", small)}.");

        trace.MarkPassed();
    }

    [Fact]
    public async Task MovementsAndCash_At390px_AreCardsWithTheirColumnLabel()
    {
        var (page, trace) = await OpenAsync(390, 844, nameof(MovementsAndCash_At390px_AreCardsWithTheirColumnLabel));
        await using var _ = trace;

        await page.GotoAsync($"{_baseUrl}Banking?accountId={_accountId}");
        await page.GetByText("QUOTA 2027 SOCI 2").First.WaitForAsync();
        await AssertCardsAsync(page, "Movimientos del banco");

        await page.GotoAsync($"{_baseUrl}Ledger/Cash");
        await page.GetByText("Gasolina").First.WaitForAsync();
        await AssertCardsAsync(page, "Caja");

        trace.MarkPassed();
    }

    [Fact]
    public async Task ButtonsAndFields_At390px_AreBigEnoughForAFinger()
    {
        var (page, trace) = await OpenAsync(390, 844, nameof(ButtonsAndFields_At390px_AreBigEnoughForAFinger));
        await using var _ = trace;

        foreach (var url in new[] { "Ledger/Cash", $"Members/Details/{_memberId}" })
        {
            await page.GotoAsync(_baseUrl + url);
            await page.Locator(".content").First.WaitForAsync();

            var small = await page.EvaluateAsync<string[]>(
                @"() => [...document.querySelectorAll('.content button, .content .button')]
                    .filter(el => {
                        const r = el.getBoundingClientRect();
                        return r.width > 0 && r.height > 0;
                    })
                    .filter(el => el.getBoundingClientRect().height < 44)
                    .map(el => '«' + el.textContent.trim() + '» ' + el.getBoundingClientRect().height.toFixed(1) + 'px')");
            Assert.True(
                small.Length == 0,
                $"En {url} hay botones de menos de 44 px de alto: {string.Join(", ", small)}.");

            var smallText = await page.EvaluateAsync<string[]>(
                @"() => [...document.querySelectorAll('.content input, .content select, .content textarea')]
                    .filter(el => {
                        const r = el.getBoundingClientRect();
                        return r.width > 0 && r.height > 0;
                    })
                    .filter(el => parseFloat(getComputedStyle(el).fontSize) < 16)
                    .map(el => (el.id || el.name || el.tagName) + ': ' + getComputedStyle(el).fontSize)");
            Assert.True(
                smallText.Length == 0,
                $"En {url} hay campos con menos de 16 px de letra: {string.Join(", ", smallText)}.");
        }

        trace.MarkPassed();
    }

    [Fact]
    public async Task MenuSummariesAndPanelLinks_At390px_AreBigEnoughForAFinger()
    {
        var (page, trace) = await OpenAsync(390, 844, nameof(MenuSummariesAndPanelLinks_At390px_AreBigEnoughForAFinger));
        await using var _ = trace;
        await page.GotoAsync(_baseUrl + "Index");
        await page.Locator(".site-nav > summary").ClickAsync();
        await page.Locator(".nav-group > summary", new PageLocatorOptions { HasText = "Tesorería" }).First.ClickAsync();
        await page.Locator(".nav-panel").First.WaitForAsync();

        var small = await page.EvaluateAsync<string[]>(
            @"() => [...document.querySelectorAll('.site-nav > summary, .nav-group > summary, .nav-panel .nav-link')]
                .filter(el => {
                    const r = el.getBoundingClientRect();
                    return r.width > 0 && r.height > 0;
                })
                .filter(el => el.getBoundingClientRect().height < 44)
                .map(el => '«' + el.textContent.trim() + '» ' + el.getBoundingClientRect().height.toFixed(1) + 'px')");
        Assert.True(small.Length == 0, $"Hay enlaces del menú de menos de 44 px: {string.Join(", ", small)}.");

        trace.MarkPassed();
    }

    [Fact]
    public async Task SameTables_At1280px_AreNormalTablesWithCompactRowActions()
    {
        var (page, trace) = await OpenAsync(1280, 800, nameof(SameTables_At1280px_AreNormalTablesWithCompactRowActions));
        await using var _ = trace;

        foreach (var url in new[]
                 {
                     "Members",
                     $"Banking?accountId={_accountId}",
                     "Ledger/Cash",
                     "Fees/Charges",
                 })
        {
            await page.GotoAsync(_baseUrl + url);
            await page.Locator("table.stack").First.WaitForAsync();

            var cells = await page.EvaluateAsync<string[]>(
                @"() => [...document.querySelectorAll('table.stack tbody td')]
                    .map(td => getComputedStyle(td).display)
                    .filter(display => display !== 'table-cell')");
            Assert.True(
                cells.Length == 0,
                $"En {url} hay {cells.Length} celdas que no son table-cell a 1280 px: {string.Join(", ", cells.Distinct())}.");

            var labels = await page.EvaluateAsync<int>(
                @"() => [...document.querySelectorAll('table.stack tbody td')]
                    .filter(td => getComputedStyle(td, '::before').content !== 'none').length");
            Assert.Equal(0, labels);

            var actions = await page.EvaluateAsync<string[]>(
                @"() => [...document.querySelectorAll('table.stack td.row-actions .button, table.stack td.row-actions button')]
                    .filter(el => el.getBoundingClientRect().width > 0)
                    .filter(el => el.getBoundingClientRect().height >= 40)
                    .map(el => '«' + el.textContent.trim() + '» ' + el.getBoundingClientRect().height.toFixed(1) + 'px')");
            Assert.True(
                actions.Length == 0,
                $"En {url} las acciones de fila no son compactas: {string.Join(", ", actions)}.");
        }

        trace.MarkPassed();
    }

    private async Task<(IPage Page, PlaywrightTrace Trace)> OpenAsync(int width, int height, string testName)
    {
        var context = await _browser!.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = width, Height = height },
        });
        var page = await context.NewPageAsync();
        var trace = await PlaywrightTrace.StartAsync(page.Context, testName);
        await Login.LoginAsAsync(page, _adminId);
        return (page, trace);
    }

    private static async Task AssertCardsAsync(IPage page, string name)
    {
        var bad = await page.EvaluateAsync<string[]>(
            @"() => [...document.querySelectorAll('table.stack tbody tr')].flatMap(tr =>
                [...tr.querySelectorAll('td')].map(td => {
                    const display = getComputedStyle(td).display;
                    const label = td.dataset.label || '';
                    const shown = getComputedStyle(td, '::before').content;
                    return { display, label, shown, visible: td.getBoundingClientRect().height > 0 };
                }))
                .filter(td => td.visible)
                .filter(td => td.display === 'table-cell'
                    || !td.label
                    || td.shown === 'none'
                    || !td.shown.includes(td.label))
                .map(td => '(' + td.display + ') ' + td.label + ' -> ' + td.shown)");
        Assert.True(bad.Length == 0, $"En «{name}» las filas no son tarjetas con etiqueta: {string.Join("; ", bad.Take(5))}");
    }

    private static async Task<(int AdminId, int MemberId, int AccountId)> SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = new DateTime(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);

        var admin = new Member
        {
            MemberNumber = 1,
            FirstName = "Ada",
            LastName = "Ministra Prova",
            Email = "admin@example.org",
            Phone = "600000001",
            JoinedOn = new DateOnly(2026, 1, 10),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        var member = new Member
        {
            MemberNumber = 2,
            FirstName = "Jordi",
            LastName = "Vila Prova",
            Email = "jordi@example.org",
            Phone = "600000002",
            Alias = "Jordi V.",
            JoinedOn = new DateOnly(2026, 1, 10),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.AddRange(admin, member);
        await db.SaveChangesAsync();

        foreach (var role in new[] { AppRole.Admin, AppRole.Treasurer, AppRole.Secretary, AppRole.President })
        {
            db.MemberRoles.Add(new MemberRole { MemberId = admin.Id, Role = role });
        }

        // Cuenta tecnica inventada para que Ajustes > Roles tenga acciones de
        // fila en el movil.
        var systemAccount = new Member
        {
            IsSystemAccount = true,
            FirstName = "Tecnica",
            LastName = "E2E",
            Email = "sistema@example.org",
            JoinedOn = new DateOnly(2026, 1, 10),
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Members.Add(systemAccount);

        await db.SaveChangesAsync();
        db.MemberRoles.Add(new MemberRole { MemberId = systemAccount.Id, Role = AppRole.Admin });

        await db.SaveChangesAsync();

        var account = new BankAccount
        {
            DisplayName = "Cuenta principal",
            Iban = "ES0000000000000000000099",
            ParserKey = "caixabank",
            CreatedAtUtc = now,
        };
        db.BankAccounts.Add(account);
        await db.SaveChangesAsync();

        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "moviments-inventats.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = now,
        };
        db.BankStatementImports.Add(import);
        await db.SaveChangesAsync();

        AddTransaction(db, account.Id, import.Id, new DateOnly(2027, 3, 28), 60, 1520, "TRANSF AL SEU FAVOR");
        AddTransaction(db, account.Id, import.Id, new DateOnly(2027, 3, 20), -24.5m, 1460, "REBUT");
        AddTransaction(db, account.Id, import.Id, new DateOnly(2027, 3, 15), -30, 1484.5m, "REBUT");
        await db.SaveChangesAsync();

        var feeType = new FeeType
        {
            Name = "Cuota anual",
            Kind = FeeKind.Periodic,
            Period = FeePeriod.Annual,
            DefaultAmount = 60,
            IsActive = true,
            DueDay = 10,
        };
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();

        foreach (var owner in new[] { admin, member })
        {
            db.FeeCharges.Add(new FeeCharge
            {
                MemberId = owner.Id,
                FeeTypeId = feeType.Id,
                Concept = "Cuota 2027",
                PeriodStart = new DateOnly(2027, 1, 1),
                PeriodEnd = new DateOnly(2027, 12, 31),
                Amount = 60,
                DueDate = new DateOnly(2027, 3, 10),
                CreatedAtUtc = now,
            });
        }

        var cash = new CashAccount
        {
            Name = "Caja de la sede",
            OpeningBalance = 100,
            OpeningDate = new DateOnly(2027, 1, 1),
            IsActive = true,
        };
        db.CashAccounts.Add(cash);
        await db.SaveChangesAsync();

        db.CashEntries.Add(new CashEntry
        {
            CashAccountId = cash.Id,
            Date = new DateOnly(2027, 2, 20),
            Description = "Gasolina",
            Amount = -20,
            CreatedAtUtc = now,
        });
        db.CashEntries.Add(new CashEntry
        {
            CashAccountId = cash.Id,
            Date = new DateOnly(2027, 3, 2),
            Description = "Venta de camisetas",
            Amount = 50,
            CreatedAtUtc = now,
        });
        await db.SaveChangesAsync();

        return (admin.Id, member.Id, account.Id);
    }

    private static void AddTransaction(
        AsociaDbContext db,
        int accountId,
        int importId,
        DateOnly date,
        decimal amount,
        decimal balance,
        string movement)
    {
        db.BankTransactions.Add(new BankTransaction
        {
            BankAccountId = accountId,
            ImportId = importId,
            BookingDate = date,
            ValueDate = date,
            Movement = movement,
            Details = amount > 0 ? "QUOTA 2027 SOCI 2" : "MANTENIMENT LOCAL",
            Amount = amount,
            Balance = balance,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        });
    }
}
