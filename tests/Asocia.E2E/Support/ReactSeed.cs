using Asocia.Core.Banking;
using Asocia.Core.Fees;
using Asocia.Core.Ledger;
using Asocia.Core.Members;
using Asocia.Infrastructure.Persistence;

namespace Asocia.E2E.Support;

// Datos inventados que necesitan los recorridos de la app de React. Todos los
// nombres, emails, IBAN e importes son ficticios (AGENTS.md, seccion 4).
public static class ReactSeed
{
    // Fecha "ahora" de los tests: FakeTimeProvider arranca el 2027-04-01.
    public static readonly DateTime Now = new(2027, 4, 1, 12, 0, 0, DateTimeKind.Utc);

    public static readonly DateOnly Today = new(2027, 4, 1);

    // Ficheros de ejemplo inventados que ya usan los tests de importacion.
    public static string FixturePath(string name)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Asocia.slnx")))
        {
            directory = directory.Parent;
        }

        if (directory is null)
        {
            throw new InvalidOperationException("No se encontro la raiz del repositorio (Asocia.slnx).");
        }

        return Path.Combine(directory.FullName, "tests", "Asocia.Tests", "Fixtures", "Banking", name);
    }

    public static Member AddMember(
        AsociaDbContext db,
        int memberNumber,
        string firstName,
        string lastName,
        string email,
        DateOnly joinedOn,
        params AppRole[] roles)
    {
        var member = new Member
        {
            MemberNumber = memberNumber,
            FirstName = firstName,
            LastName = lastName,
            Email = email,
            JoinedOn = joinedOn,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = Now,
            UpdatedAtUtc = Now,
        };

        db.Members.Add(member);
        db.SaveChanges();

        foreach (var role in roles)
        {
            db.MemberRoles.Add(new MemberRole { MemberId = member.Id, Role = role });
        }

        db.SaveChanges();
        return member;
    }

    public static FeeType AddFeeType(
        AsociaDbContext db,
        string name,
        decimal amount,
        FeeKind kind = FeeKind.Periodic,
        FeePeriod period = FeePeriod.Monthly)
    {
        var feeType = new FeeType
        {
            Name = name,
            Kind = kind,
            Period = period,
            DefaultAmount = amount,
            IsActive = true,
            DueDay = 10,
            EarlyPaymentDays = 0,
        };

        db.FeeTypes.Add(feeType);
        db.SaveChanges();
        return feeType;
    }

    // Cuota mensual ya emitida (enero de 2027) para verla en «Mis cuotas» y
    // para que el emparejador la proponga. IsRecurring queda a false: no hay
    // cuota mensual automatica asignada al socio, asi que no se generan mas
    // meses y el recorrido es determinista.
    public static FeeCharge AddPendingCharge(
        AsociaDbContext db,
        Member member,
        FeeType feeType,
        decimal amount,
        string concept = "2027-01")
    {
        var charge = new FeeCharge
        {
            MemberId = member.Id,
            FeeTypeId = feeType.Id,
            Concept = concept,
            PeriodStart = new DateOnly(2027, 1, 1),
            PeriodEnd = new DateOnly(2027, 1, 31),
            Amount = amount,
            DueDate = new DateOnly(2027, 1, 10),
            CreatedAtUtc = Now,
            IsRecurring = false,
        };

        db.FeeCharges.Add(charge);
        db.SaveChanges();
        return charge;
    }

    // Cuenta de banco con un unico ingreso pendiente de revisar. El nombre del
    // ordenante va en «Més dades», como en el extracto de CaixaBank.
    public static BankTransaction AddIncome(
        AsociaDbContext db,
        BankAccount account,
        DateOnly bookingDate,
        decimal amount,
        string payerName,
        string movement = "TRANSFER IMMEDIATA")
    {
        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "extracte-inventat.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = Now,
            TotalRows = 1,
            NewRows = 1,
            FirstBookingDate = bookingDate,
            LastBookingDate = bookingDate,
        };

        db.BankStatementImports.Add(import);
        db.SaveChanges();

        var transaction = new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
            BookingDate = bookingDate,
            ValueDate = bookingDate,
            Movement = movement,
            Details = payerName,
            Amount = amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        };

        db.BankTransactions.Add(transaction);
        db.SaveChanges();
        return transaction;
    }

    // Gasto del banco sin clasificar, con el texto en Moviment como en el
    // extracto de CaixaBank.
    public static BankTransaction AddExpense(
        AsociaDbContext db,
        BankAccount account,
        DateOnly bookingDate,
        decimal amount,
        string movement,
        string details = "")
    {
        var import = new BankStatementImport
        {
            BankAccountId = account.Id,
            OriginalFileName = "extracte-inventat.xls",
            FileSha256 = Guid.NewGuid().ToString("N"),
            ImportedAtUtc = Now,
            TotalRows = 1,
            NewRows = 1,
            FirstBookingDate = bookingDate,
            LastBookingDate = bookingDate,
        };

        db.BankStatementImports.Add(import);
        db.SaveChanges();

        var transaction = new BankTransaction
        {
            BankAccountId = account.Id,
            ImportId = import.Id,
            BookingDate = bookingDate,
            ValueDate = bookingDate,
            Movement = movement,
            Details = details,
            Amount = -amount,
            Fingerprint = Guid.NewGuid().ToString("N"),
            Status = BankTransactionStatus.Unreviewed,
        };

        db.BankTransactions.Add(transaction);
        db.SaveChanges();
        return transaction;
    }

    public static LedgerCategory AddCategory(
        AsociaDbContext db,
        string name,
        LedgerCategoryKind kind = LedgerCategoryKind.Expense)
    {
        var category = new LedgerCategory
        {
            Name = name,
            Kind = kind,
            IsActive = true,
        };

        db.LedgerCategories.Add(category);
        db.SaveChanges();
        return category;
    }

    public static BankAccount AddBankAccount(AsociaDbContext db, string displayName)
    {
        var account = new BankAccount
        {
            DisplayName = displayName,
            Iban = "ES0000000000000000000000",
            ParserKey = "caixabank",
            CreatedAtUtc = Now,
        };

        db.BankAccounts.Add(account);
        db.SaveChanges();
        return account;
    }
}
