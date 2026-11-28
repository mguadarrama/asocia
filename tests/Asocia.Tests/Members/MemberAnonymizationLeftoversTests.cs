using System.Net;
using Asocia.Core.Banking;
using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Asocia.Infrastructure.Persistence;
using Asocia.Tests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Asocia.Tests.Members;

// Tarea 060: después de anonimizar no puede quedar ninguna copia del nombre,
// el alias ni el email fuera de la ficha. Cubre apuntes de caja, cola de
// emails, reglas de clasificación aprendidas e historial de otros socios.
// Datos inventados.
public sealed class MemberAnonymizationLeftoversTests : IDisposable
{
    private const string OldName = "Jordi Vila Roca";
    private const string OldAlias = "Parella Inventada";
    private const string OldEmail = "baixa.leftovers@example.org";
    private const string NewEmail = "baixa.nova@example.org";

    private readonly TempDataPath _data = new();

    public void Dispose() => _data.Dispose();

    private AsociaWebFactory CreateFactory() => new(_data.Path);

    private static HttpClient NoRedirectClient(AsociaWebFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private sealed record Seed(int MemberId, int AdminId, int CashEntryId, int CashAccountId);

    // Exsocio con nombre, alias, cuota, un cobro en efectivo con el alias
    // copiado en la descripción y la cola de emails ligada a su ficha.
    private static async Task<Seed> SeedAsync(AsociaWebFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);

        var admin = TestData.Member(email: "admin.leftovers@example.org", firstName: "Ada", lastName: "Ministra");
        admin.MemberNumber = 800;
        var member = TestData.Member(
            email: OldEmail, firstName: "Jordi", lastName: "Vila Roca", joinedOn: today.AddYears(-10));
        member.MemberNumber = 801;
        member.Alias = OldAlias;
        member.LeftOn = today.AddDays(-10);
        member.LeaveReason = LeaveReason.Voluntary;
        db.Members.AddRange(admin, member);
        await db.SaveChangesAsync();
        db.MemberRoles.Add(TestData.Role(admin.Id, AppRole.Admin));
        db.MemberPayerAliases.Add(new MemberPayerAlias { MemberId = member.Id, Text = OldAlias });
        await db.SaveChangesAsync();

        var feeType = TestData.FeeType(name: "Cuota inventada");
        db.FeeTypes.Add(feeType);
        await db.SaveChangesAsync();
        var charge = TestData.FeeCharge(member.Id, feeType.Id, amount: 30);
        db.FeeCharges.Add(charge);
        await db.SaveChangesAsync();
        var payment = TestData.FeePayment(charge.Id, 30);
        payment.Notes = "Pagado por " + OldName;
        db.FeePayments.Add(payment);
        await db.SaveChangesAsync();

        var account = new CashAccount
        {
            Name = "Caja inventada",
            OpeningBalance = 0,
            OpeningDate = today.AddYears(-1),
            IsActive = true,
        };
        db.CashAccounts.Add(account);
        await db.SaveChangesAsync();

        // Lo que guardaba la versión anterior: el alias dentro de la
        // descripción del apunte.
        var entry = new CashEntry
        {
            CashAccountId = account.Id,
            Date = today.AddDays(-10),
            Description = "Cuota gener 2027 · " + OldAlias,
            Amount = 30,
            FeePaymentId = payment.Id,
            CreatedAtUtc = now,
        };
        db.CashEntries.Add(entry);
        await db.SaveChangesAsync();

        return new Seed(member.Id, admin.Id, entry.Id, account.Id);
    }

    private static async Task SetRetentionAsync(AsociaWebFactory factory, int? years)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
        var settings = await db.AssociationSettings.FindAsync(1);
        if (settings is null)
        {
            settings = new AssociationSettings { Id = 1, Name = "Asocia" };
            db.AssociationSettings.Add(settings);
        }

        settings.AnonymizeAfterYears = years;
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<IAssociationSettingsProvider>().Invalidate();
    }

    private static async Task AnonymizeAsync(AsociaWebFactory factory, Seed seed)
    {
        using var scope = factory.Services.CreateScope();
        var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
        // Sin plazo configurado, hace falta la marca de petición del exsocio.
        await anonymizer.AnonymizeAsync(seed.MemberId, seed.AdminId, atMemberRequest: true);
    }

    // 2a. Un apunte de caja nuevo no copia el nombre: la vista lo saca de la
    // ficha enlazada.
    [Fact]
    public async Task CashFeePayment_DoesNotCopyTheMemberName_InTheDescription()
    {
        using var factory = CreateFactory();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var member = TestData.Member(email: "caja.nou@example.org", firstName: "Nuria", lastName: "Sala");
            member.Alias = "Nuri";
            db.Members.Add(member);
            await db.SaveChangesAsync();

            var feeType = TestData.FeeType(
                name: "Cuota mensual inventada",
                kind: FeeKind.Periodic,
                period: FeePeriod.Monthly,
                defaultAmount: 25);
            db.FeeTypes.Add(feeType);
            await db.SaveChangesAsync();
            member.RecurringFeeTypeId = feeType.Id;
            await db.SaveChangesAsync();

            var account = new CashAccount
            {
                Name = "Caja inventada",
                OpeningBalance = 0,
                OpeningDate = new DateOnly(2027, 1, 1),
                IsActive = true,
            };
            db.CashAccounts.Add(account);
            await db.SaveChangesAsync();

            var recurring = scope.ServiceProvider.GetRequiredService<Core.Fees.IRecurringFeeService>();
            await recurring.EnsureChargesAsync(new DateOnly(2027, 4, 1));
            var cash = scope.ServiceProvider.GetRequiredService<Core.Ledger.ICashBookService>();
            var entries = await cash.RecordFeeCashPaymentAsync(
                member.Id, new DateOnly(2027, 4, 1), 25, new DateOnly(2027, 4, 5), account.Id, member.Id);

            var entry = Assert.Single(entries);
            Assert.DoesNotContain("Nuria", entry.Description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Sala", entry.Description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Nuri", entry.Description, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Cuota", entry.Description, StringComparison.Ordinal);
        }
    }

    // 2a. Al anonimizar, la descripción guardada del apunte antiguo pierde el
    // nombre; la ficha enlazada sigue dando el texto «Exsocio nº X».
    [Fact]
    public async Task Anonymize_RewritesCashEntryDescriptions_AndCashPageShowsAnonymizedLabel()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);
        await SetRetentionAsync(factory, null);

        await AnonymizeAsync(factory, seed);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var entry = await db.CashEntries.SingleAsync(e => e.Id == seed.CashEntryId);
            Assert.DoesNotContain(OldAlias, entry.Description, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Jordi", entry.Description, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(30, entry.Amount);
            Assert.NotNull(entry.FeePaymentId);

            // Las notas libres del pago tampoco se quedan.
            var payment = await db.FeePayments.SingleAsync(p => p.Id == entry.FeePaymentId);
            Assert.Null(payment.Notes);
            Assert.Equal(30, payment.Amount);
        }

        using var client = NoRedirectClient(factory);
        var html = await MembersTestHelper.GetStringAsync(client, seed.AdminId, "/Ledger/Cash/Index");
        Assert.Contains("Exsocio nº 801", html, StringComparison.Ordinal);
        Assert.DoesNotContain(OldAlias, html, StringComparison.Ordinal);
    }

    // 2b. Si el socio cambió de email, el mensaje encolado a la dirección
    // anterior se borra igualmente: la cola se enlaza a la ficha.
    [Fact]
    public async Task Anonymize_DeletesQueuedEmails_AddressedToAPreviousEmail()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);
        await SetRetentionAsync(factory, null);

        // La cola real enlaza el mensaje a la ficha al encolarlo.
        using (var scope = factory.Services.CreateScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IEmailQueue>();
            await queue.EnqueueAsync(
                new EmailMessage(OldEmail, OldName, "Aviso inventado", "<p>Aviso</p>", "Aviso", "notice"),
                EmailPriority.Normal);

            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var queued = await db.OutboxMessages.OrderByDescending(o => o.Id).FirstAsync();
            Assert.Equal(seed.MemberId, queued.MemberId);

            // El socio cambió de email: el mensaje sigue en la cola con la
            // dirección anterior.
            var member = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
            member.Email = NewEmail;
            await db.SaveChangesAsync();
        }

        await AnonymizeAsync(factory, seed);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            Assert.Equal(0, await db.OutboxMessages.CountAsync(o => o.ToAddress == OldEmail));
            Assert.Equal(0, await db.OutboxMessages.CountAsync(o => o.MemberId == seed.MemberId));
        }
    }

    // 2c. Las reglas de clasificación que guardan el nombre o el alias del
    // socio se borran; las de una empresa se quedan.
    [Fact]
    public async Task Anonymize_DeletesLearnedRules_KeyedByAName_AndKeepsCompanyRules()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);
        await SetRetentionAsync(factory, null);

        int companyRuleId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var category = new LedgerCategory
            {
                Name = "Categoria inventada",
                Kind = LedgerCategoryKind.Expense,
                IsActive = true,
            };
            db.LedgerCategories.Add(category);
            await db.SaveChangesAsync();

            var now = factory.Time.GetUtcNow().UtcDateTime;
            db.CategoryRules.Add(new CategoryRule
            {
                CategoryId = category.Id,
                MovementKey = TransactionFingerprint.Normalize(OldName),
                CreatedAtUtc = now,
            });
            db.CategoryRules.Add(new CategoryRule
            {
                CategoryId = category.Id,
                MovementKey = TransactionFingerprint.Normalize(OldAlias),
                CreatedAtUtc = now,
            });
            db.CategoryRules.Add(new CategoryRule
            {
                CategoryId = category.Id,
                MovementKey = "TRANSFER IMMEDIATA",
                DetailsKey = TransactionFingerprint.Normalize(OldAlias),
                CreatedAtUtc = now,
            });
            var company = new CategoryRule
            {
                CategoryId = category.Id,
                MovementKey = "ENDESA ENERGIA",
                CreatedAtUtc = now,
            };
            db.CategoryRules.Add(company);
            await db.SaveChangesAsync();
            companyRuleId = company.Id;
        }

        await AnonymizeAsync(factory, seed);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var rules = await db.CategoryRules.AsNoTracking().ToListAsync();
            var rule = Assert.Single(rules);
            Assert.Equal(companyRuleId, rule.Id);
            Assert.Equal("ENDESA ENERGIA", rule.MovementKey);
        }
    }

    // 2d. El nombre del administrador que anonimizó a otro socio no puede
    // quedar en el historial ajeno: se guarda su id y la vista saca el nombre
    // de la ficha.
    [Fact]
    public async Task Anonymize_AnAdmin_RemovesItsName_FromAnotherMembersHistory()
    {
        using var factory = CreateFactory();
        var seed = await SeedAsync(factory);
        // Baja bien pasada la retención: el primer administrador anonimiza
        // al exsocio por el camino normal, sin la marca de petición.
        await SetRetentionAsync(factory, 5);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var victim = await db.Members.SingleAsync(m => m.Id == seed.MemberId);
            victim.LeftOn = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime).AddYears(-6);
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            await anonymizer.AnonymizeAsync(seed.MemberId, seed.AdminId);
        }

        // Y después es él quien se da de baja y lo anonimiza otro Admin.
        int secondAdminId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var firstAdmin = await db.Members.SingleAsync(m => m.Id == seed.AdminId);
            firstAdmin.LeftOn = DateOnly.FromDateTime(factory.Time.GetUtcNow().UtcDateTime);
            firstAdmin.LeaveReason = LeaveReason.Voluntary;

            var second = TestData.Member(email: "admin2.leftovers@example.org", firstName: "Biel", lastName: "Roca");
            second.MemberNumber = 802;
            db.Members.Add(second);
            await db.SaveChangesAsync();
            db.MemberRoles.Add(TestData.Role(second.Id, AppRole.Admin));
            await db.SaveChangesAsync();
            secondAdminId = second.Id;
        }

        using (var scope = factory.Services.CreateScope())
        {
            var anonymizer = scope.ServiceProvider.GetRequiredService<IMemberAnonymizer>();
            await anonymizer.AnonymizeAsync(seed.AdminId, secondAdminId, atMemberRequest: true);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AsociaDbContext>();
            var history = await db.MemberHistoryEntries
                .AsNoTracking()
                .Where(h => h.MemberId == seed.MemberId)
                .ToListAsync();
            var entry = Assert.Single(history);
            Assert.Equal(MemberHistoryKind.Anonymized, entry.Kind);
            Assert.Null(entry.Details);
            Assert.Equal(seed.AdminId, entry.ByMemberId);

            var everything = string.Join(
                " | ",
                await db.MemberHistoryEntries.AsNoTracking().Select(h => h.Details ?? "").ToListAsync());
            Assert.DoesNotContain("Ada Ministra", everything, StringComparison.OrdinalIgnoreCase);
        }

        using var client = NoRedirectClient(factory);
        var html = await MembersTestHelper.GetStringAsync(client, secondAdminId, $"/Members/Details/{seed.MemberId}");
        Assert.Contains("Exsocio nº 800", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Ada Ministra", html, StringComparison.Ordinal);
    }
}
