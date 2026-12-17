using Asocia.Core.Audit;
using Asocia.Core.Auth;
using Asocia.Core.Banking;
using Asocia.Core.Email;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace Asocia.Infrastructure.Persistence;

// Contexto de la base de datos. Un DbSet por entidad.
public class AsociaDbContext(DbContextOptions<AsociaDbContext> options) : DbContext(options)
{
    public DbSet<AssociationSettings> AssociationSettings => Set<AssociationSettings>();

    public DbSet<Member> Members => Set<Member>();

    public DbSet<MemberRole> MemberRoles => Set<MemberRole>();

    public DbSet<MemberPayerAlias> MemberPayerAliases => Set<MemberPayerAlias>();

    public DbSet<MemberHistoryEntry> MemberHistoryEntries => Set<MemberHistoryEntry>();

    public DbSet<CapitalContribution> CapitalContributions => Set<CapitalContribution>();

    public DbSet<MagicLinkToken> MagicLinkTokens => Set<MagicLinkToken>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<FeeType> FeeTypes => Set<FeeType>();

    public DbSet<FeeCharge> FeeCharges => Set<FeeCharge>();

    public DbSet<FeePayment> FeePayments => Set<FeePayment>();

    public DbSet<Receipt> Receipts => Set<Receipt>();

    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();

    public DbSet<BankStatementImport> BankStatementImports => Set<BankStatementImport>();

    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();

    public DbSet<LedgerCategory> LedgerCategories => Set<LedgerCategory>();

    public DbSet<CategoryRule> CategoryRules => Set<CategoryRule>();

    public DbSet<CashAccount> CashAccounts => Set<CashAccount>();

    public DbSet<CashEntry> CashEntries => Set<CashEntry>();

    public DbSet<SupportingDocument> SupportingDocuments => Set<SupportingDocument>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HaveConversion<MoneyCentsConverter>();
        configurationBuilder.Properties<decimal?>().HaveConversion<NullableMoneyCentsConverter>();
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    // Todas las formas de guardar pasan por las sobrecargas con
    // acceptAllChangesOnSuccess, asi que la validacion vive ahi.
    public override int SaveChanges() => SaveChanges(true);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RejectLocalDates();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        SaveChangesAsync(true, cancellationToken);

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RejectLocalDates();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    // Los instantes se guardan en UTC. Un DateTime Local es un error de
    // programacion: se rechaza en lugar de guardar una hora ambigua.
    private void RejectLocalDates()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            foreach (var property in entry.Properties)
            {
                var type = property.Metadata.ClrType;
                if (type != typeof(DateTime) && type != typeof(DateTime?))
                {
                    continue;
                }

                if (property.CurrentValue is DateTime value && value.Kind == DateTimeKind.Local)
                {
                    throw new ArgumentException(
                        $"La propiedad {property.Metadata.Name} tiene Kind = Local; los instantes se guardan en UTC.",
                        nameof(value));
                }
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AsociaDbContext).Assembly);

        // Las bajas de socios son bajas logicas (LeftOn); nunca se borra
        // un socio con historial. Todo es Restrict salvo lo que una
        // configuracion haya marcado como SetNull a proposito (por ejemplo,
        // el socio destinatario de un email de la cola).
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            if (foreignKey.DeleteBehavior != DeleteBehavior.SetNull)
            {
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
            }
        }
    }
}
