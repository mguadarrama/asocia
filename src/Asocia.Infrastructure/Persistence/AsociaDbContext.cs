using Asocia.Core.Auth;
using Asocia.Core.Banking;
using Asocia.Core.Email;
using Asocia.Core.Fees;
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

    public DbSet<MagicLinkToken> MagicLinkTokens => Set<MagicLinkToken>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<FeeType> FeeTypes => Set<FeeType>();

    public DbSet<FeeCharge> FeeCharges => Set<FeeCharge>();

    public DbSet<FeePayment> FeePayments => Set<FeePayment>();

    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();

    public DbSet<BankStatementImport> BankStatementImports => Set<BankStatementImport>();

    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HaveConversion<MoneyCentsConverter>();
        configurationBuilder.Properties<decimal?>().HaveConversion<NullableMoneyCentsConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AsociaDbContext).Assembly);

        // Las bajas de socios son bajas logicas (LeftOn); nunca se borra
        // un socio con historial. Todo es Restrict.
        foreach (var foreignKey in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}
