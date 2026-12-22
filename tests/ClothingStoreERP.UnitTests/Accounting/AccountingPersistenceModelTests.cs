using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ClothingStoreERP.UnitTests.Accounting;

public sealed class AccountingPersistenceModelTests
{
    private static readonly DateTimeOffset BaseTimestamp = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly BaseDate = new(2026, 12, 22);
    private const string AdminUserId = "user-admin-001";

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly_NeverConnected;Trusted_Connection=True;")
            .Options;
        return new ApplicationDbContext(options);
    }

    [Fact]
    public void AccountingEntitiesUseExpectedTablesKeysAndRestrictDeleteBehavior()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var expectedTables = new Dictionary<Type, string>
        {
            [typeof(Account)] = "Accounts",
            [typeof(AccountingPeriod)] = "AccountingPeriods",
            [typeof(AccountingPeriodAuditLog)] = "AccountingPeriodAuditLogs",
            [typeof(JournalEntry)] = "JournalEntries",
            [typeof(JournalEntryLine)] = "JournalEntryLines",
            [typeof(JournalNumberSequence)] = "JournalNumberSequences",
            [typeof(AccountMapping)] = "AccountMappings",
            [typeof(AccountingSettings)] = "AccountingSettings",
            [typeof(OpeningBalanceRecord)] = "OpeningBalanceRecords"
        };

        foreach (var (clrType, expectedTable) in expectedTables)
        {
            var entityType = model.FindEntityType(clrType);
            Assert.NotNull(entityType);
            Assert.Equal(expectedTable, entityType.GetTableName());

            var pk = entityType.FindPrimaryKey();
            Assert.NotNull(pk);
            Assert.All(pk.Properties, p => Assert.Equal(ValueGenerated.Never, p.ValueGenerated));

            foreach (var fk in entityType.GetForeignKeys())
            {
                Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
            }
        }
    }

    [Fact]
    public void DecimalPrecisionConcurrencyTokensAndNormalizedKeysAreConfigured()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var account = model.FindEntityType(typeof(Account))!;
        Assert.True(account.FindProperty("RowVersion")!.IsConcurrencyToken);
        Assert.Equal("Latin1_General_100_BIN2", account.FindProperty(AccountingModelConstants.NormalizedCodeColumn)!.GetCollation());

        var mapping = model.FindEntityType(typeof(AccountMapping))!;
        Assert.True(mapping.FindProperty("RowVersion")!.IsConcurrencyToken);
        Assert.Equal("Latin1_General_100_BIN2", mapping.FindProperty(AccountingModelConstants.NormalizedMappingKeyColumn)!.GetCollation());

        var je = model.FindEntityType(typeof(JournalEntry))!;
        Assert.Equal(18, je.FindProperty(nameof(JournalEntry.TotalDebit))!.GetPrecision());
        Assert.Equal(2, je.FindProperty(nameof(JournalEntry.TotalDebit))!.GetScale());
        Assert.Equal(18, je.FindProperty(nameof(JournalEntry.TotalCredit))!.GetPrecision());
        Assert.Equal(2, je.FindProperty(nameof(JournalEntry.TotalCredit))!.GetScale());
        Assert.True(je.FindProperty("RowVersion")!.IsConcurrencyToken);

        var line = model.FindEntityType(typeof(JournalEntryLine))!;
        Assert.Equal(18, line.FindProperty(nameof(JournalEntryLine.Debit))!.GetPrecision());
        Assert.Equal(2, line.FindProperty(nameof(JournalEntryLine.Debit))!.GetScale());
        Assert.Equal(18, line.FindProperty(nameof(JournalEntryLine.Credit))!.GetPrecision());
        Assert.Equal(2, line.FindProperty(nameof(JournalEntryLine.Credit))!.GetScale());
        Assert.Equal(18, line.FindProperty(nameof(JournalEntryLine.TaxAmount))!.GetPrecision());
        Assert.Equal(2, line.FindProperty(nameof(JournalEntryLine.TaxAmount))!.GetScale());

        var opening = model.FindEntityType(typeof(OpeningBalanceRecord))!;
        Assert.Equal(18, opening.FindProperty(nameof(OpeningBalanceRecord.Amount))!.GetPrecision());
        Assert.Equal(2, opening.FindProperty(nameof(OpeningBalanceRecord.Amount))!.GetScale());

        Assert.True(model.FindEntityType(typeof(AccountingPeriod))!.FindProperty("RowVersion")!.IsConcurrencyToken);
        Assert.True(model.FindEntityType(typeof(JournalNumberSequence))!.FindProperty("RowVersion")!.IsConcurrencyToken);
        Assert.True(model.FindEntityType(typeof(AccountingSettings))!.FindProperty("RowVersion")!.IsConcurrencyToken);
    }

    [Fact]
    public void RequiredUniqueFilteredIndexesAndCheckConstraintsExist()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var account = model.FindEntityType(typeof(Account))!;
        Assert.Contains(account.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.AccountNormalizedCodeUniqueIndex && i.IsUnique);

        var period = model.FindEntityType(typeof(AccountingPeriod))!;
        Assert.Contains(period.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.PeriodAnnualUniqueIndex && i.IsUnique && i.GetFilter() == "[Month] IS NULL");
        Assert.Contains(period.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.PeriodMonthlyUniqueIndex && i.IsUnique && i.GetFilter() == "[Month] IS NOT NULL");
        Assert.Contains(period.GetCheckConstraints(), c => c.Name == AccountingModelConstants.PeriodDateRangeCheckConstraint);
        Assert.Contains(period.GetCheckConstraints(), c => c.Name == AccountingModelConstants.PeriodMonthRangeCheckConstraint);

        var je = model.FindEntityType(typeof(JournalEntry))!;
        Assert.Contains(je.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.JournalEntryNumberUniqueIndex && i.IsUnique && i.GetFilter() == "[EntryNumber] IS NOT NULL");
        Assert.Contains(je.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.JournalEntrySourceIdempotencyUniqueIndex && i.IsUnique && i.GetFilter() == "[SourceDocumentId] IS NOT NULL AND [IsReversal] = 0 AND [Status] = 2");
        Assert.Contains(je.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.JournalEntryReversalOfUniqueIndex && i.IsUnique && i.GetFilter() == "[ReversalOfJournalEntryId] IS NOT NULL");
        Assert.Contains(je.GetCheckConstraints(), c => c.Name == AccountingModelConstants.JournalEntryPostedBalancedCheckConstraint);
        Assert.Contains(je.GetCheckConstraints(), c => c.Name == AccountingModelConstants.JournalEntryReversalRefCheckConstraint);

        var line = model.FindEntityType(typeof(JournalEntryLine))!;
        Assert.Contains(line.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.JournalEntryLineNumberUniqueIndex && i.IsUnique);
        Assert.Contains(line.GetCheckConstraints(), c => c.Name == AccountingModelConstants.JournalEntryLineSingleSideCheckConstraint);
        Assert.Contains(line.GetCheckConstraints(), c => c.Name == AccountingModelConstants.JournalEntryLineNonNegativeCheckConstraint);

        var opening = model.FindEntityType(typeof(OpeningBalanceRecord))!;
        Assert.Contains(opening.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.OpeningBalanceSubledgerUniqueIndex && i.IsUnique);
        Assert.Contains(opening.GetIndexes(), i => i.GetDatabaseName() == AccountingModelConstants.OpeningBalanceGeneralLedgerUniqueIndex && i.IsUnique);
        Assert.Contains(opening.GetCheckConstraints(), c => c.Name == AccountingModelConstants.OpeningBalanceReferenceRuleCheckConstraint);

        var settings = model.FindEntityType(typeof(AccountingSettings))!;
        Assert.Contains(settings.GetCheckConstraints(), c => c.Name == AccountingModelConstants.SettingsSingletonCheckConstraint);
        Assert.Contains(settings.GetCheckConstraints(), c => c.Name == AccountingModelConstants.SettingsFiscalYearStartCheckConstraint);
        Assert.Contains(settings.GetCheckConstraints(), c => c.Name == AccountingModelConstants.SettingsCurrencyCheckConstraint);
    }

    [Fact]
    public void ApplyAccountingNormalizedKeysPopulatesShadowColumns()
    {
        using var context = CreateDbContext();
        var account = Account.Create(Guid.NewGuid(), "acc-1a", "Test", "اختبار", AccountType.Expense, NormalBalance.Debit, true, false, BaseTimestamp, AdminUserId);
        var mapping = AccountMapping.Create(Guid.NewGuid(), "cash_on_hand", account.Id, "Cash", true, BaseTimestamp, AdminUserId);

        context.Accounts.Add(account);
        context.AccountMappings.Add(mapping);
        context.ApplyAccountingNormalizedKeys();

        Assert.Equal("ACC-1A", context.Entry(account).Property<string>(AccountingModelConstants.NormalizedCodeColumn).CurrentValue);
        Assert.Equal("CASH_ON_HAND", context.Entry(mapping).Property<string>(AccountingModelConstants.NormalizedMappingKeyColumn).CurrentValue);
    }

    [Fact]
    public void ImmutabilityGuardsAllowNewPostedEntriesAndBlockModificationsToPersistedPostedEntriesAndAuditLogs()
    {
        using var context = CreateDbContext();
        var jeId = Guid.NewGuid();
        var posted = JournalEntry.CreatePostedAutomatic(
            jeId,
            "JE-2026-000001",
            BaseDate,
            Guid.NewGuid(),
            JournalEntryType.Automatic,
            "Test posted",
            "Purchasing",
            "PurchaseInvoice",
            Guid.NewGuid(),
            "PINV-20261222-ABCDEF01",
            "InvoiceApproval",
            BaseTimestamp,
            AdminUserId,
            [
                JournalEntryLine.Create(jeId, 1, Guid.NewGuid(), "1130", "Inventory", 100m, 0m),
                JournalEntryLine.Create(jeId, 2, Guid.NewGuid(), "2110", "AP", 0m, 100m)
            ]);

        // Adding a brand new posted entry + lines must succeed.
        context.JournalEntries.Add(posted);
        context.GuardJournalEntryImmutability();

        // Simulate persisted posted entry (and its persisted lines) being modified or deleted.
        context.Entry(posted).State = EntityState.Unchanged;
        foreach (var childLine in posted.Lines)
        {
            context.Entry(childLine).State = EntityState.Unchanged;
        }

        context.Entry(posted).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => context.GuardJournalEntryImmutability());

        // Line modification on a persisted posted entry must also be blocked.
        var firstLine = posted.Lines.First();
        context.Entry(posted).State = EntityState.Unchanged;
        context.Entry(firstLine).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => context.GuardJournalEntryImmutability());

        // Deleting a persisted posted entry (without active child tracking) must be blocked by the guard.
        using var deleteContext = CreateDbContext();
        var deleteEntryId = Guid.NewGuid();
        var deleteEntry = JournalEntry.CreatePostedAutomatic(
            deleteEntryId,
            "JE-2026-000002",
            BaseDate,
            Guid.NewGuid(),
            JournalEntryType.Automatic,
            "Delete test",
            "Purchasing",
            "PurchaseInvoice",
            Guid.NewGuid(),
            "PINV-2",
            "InvoiceApproval",
            BaseTimestamp,
            AdminUserId,
            [
                JournalEntryLine.Create(deleteEntryId, 1, Guid.NewGuid(), "1130", "Inventory", 100m, 0m),
                JournalEntryLine.Create(deleteEntryId, 2, Guid.NewGuid(), "2110", "AP", 0m, 100m)
            ]);
        deleteContext.Attach(deleteEntry);
        foreach (var l in deleteEntry.Lines.ToList())
        {
            deleteContext.Entry(l).State = EntityState.Detached;
        }
        deleteContext.Entry(deleteEntry).State = EntityState.Deleted;
        Assert.Throws<InvalidOperationException>(() => deleteContext.GuardJournalEntryImmutability());

        // Simulate immutable audit log modification.
        var log = AccountingPeriodAuditLog.Create(Guid.NewGuid(), PeriodAuditAction.Closed, BaseTimestamp, AdminUserId, "Closed");
        context.AccountingPeriodAuditLogs.Add(log);
        context.GuardAccountingPeriodAuditLogImmutability();

        context.Entry(log).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => context.GuardAccountingPeriodAuditLogImmutability());
    }

    [Fact]
    public void PostingEngineValidationEnforcesXorRequiredSourceDocumentIdBalanceAndMaxValue()
    {
        var accId = Guid.NewGuid();

        var missingDocId = new JournalPostingRequest(
            BaseDate,
            JournalEntryType.Automatic,
            "Missing doc id",
            "Purchasing",
            "PurchaseInvoice",
            SourceDocumentId: null,
            "PINV-1",
            "InvoiceApproval",
            BaseTimestamp,
            AdminUserId,
            [
                new JournalPostingLineRequest(accId, null, 100m, 0m),
                new JournalPostingLineRequest(null, AccountingMappingKeys.AccountsPayable, 0m, 100m)
            ]);

        var docIdErr = AccountingPostingEngine.ValidatePostingRequest(missingDocId);
        Assert.NotNull(docIdErr);
        Assert.Contains(docIdErr!.Errors!, e => e.Code == "SourceDocumentIdRequired");

        var xorViolation = new JournalPostingRequest(
            BaseDate,
            JournalEntryType.Automatic,
            "XOR violations",
            "Purchasing",
            "PurchaseInvoice",
            Guid.NewGuid(),
            "PINV-1",
            "InvoiceApproval",
            BaseTimestamp,
            AdminUserId,
            [
                new JournalPostingLineRequest(accId, AccountingMappingKeys.Inventory, 100m, 0m),
                new JournalPostingLineRequest(null, null, 0m, 90m)
            ]);

        var xorErr = AccountingPostingEngine.ValidatePostingRequest(xorViolation);
        Assert.NotNull(xorErr);
        Assert.Contains(xorErr!.Errors!, e => e.Code == "AccountAndMappingMutuallyExclusive");
        Assert.Contains(xorErr.Errors!, e => e.Code == "AccountOrMappingRequired");
        Assert.Contains(xorErr.Errors!, e => e.Code == "UnbalancedJournalEntry");

        var overflow = MoneyValidation.MaxValue + 0.01m;
        var maxErr = AccountingPostingEngine.ValidatePostingRequest(new JournalPostingRequest(
            BaseDate,
            JournalEntryType.Automatic,
            "Overflow",
            "Purchasing",
            "PurchaseInvoice",
            Guid.NewGuid(),
            "PINV-1",
            "InvoiceApproval",
            BaseTimestamp,
            AdminUserId,
            [
                new JournalPostingLineRequest(accId, null, overflow, 0m),
                new JournalPostingLineRequest(null, AccountingMappingKeys.AccountsPayable, 0m, overflow)
            ]));
        Assert.NotNull(maxErr);
        Assert.Contains(maxErr!.Errors!, e => e.Code == "InvalidDebitAmount");
        Assert.Contains(maxErr.Errors!, e => e.Code == "InvalidCreditAmount");

        var valid = new JournalPostingRequest(
            BaseDate,
            JournalEntryType.Automatic,
            "Valid posting",
            "Purchasing",
            "PurchaseInvoice",
            Guid.NewGuid(),
            "PINV-1",
            "InvoiceApproval",
            BaseTimestamp,
            AdminUserId,
            [
                new JournalPostingLineRequest(null, AccountingMappingKeys.Inventory, 100m, 0m),
                new JournalPostingLineRequest(null, AccountingMappingKeys.AccountsPayable, 0m, 100m)
            ]);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(valid));
    }

    [Fact]
    public void OpeningBalanceSummaryAmountUsesBalancedJournalTotalDebitNotUnsignedLineSum()
    {
        var supplierId = Guid.NewGuid();
        var jeId = Guid.NewGuid();
        var lines = new AccountingOpeningBalanceLineInput[]
        {
            new(null, AccountingMappingKeys.CashOnHand, 5000m, 0m, OpeningBalanceSubledgerType.GeneralLedger),
            new(null, AccountingMappingKeys.AccountsPayable, 0m, 2000m, OpeningBalanceSubledgerType.Supplier, supplierId),
            new(null, AccountingMappingKeys.OpeningBalanceEquity, 0m, 3000m, OpeningBalanceSubledgerType.GeneralLedger)
        };

        var postedEntry = JournalEntry.CreatePostedAutomatic(
            jeId,
            "JE-2026-000001",
            BaseDate,
            Guid.NewGuid(),
            JournalEntryType.OpeningBalance,
            "Cutover Opening Balances",
            "Accounting",
            "OpeningBalance",
            Guid.NewGuid(),
            "OB-20260101",
            "OpeningBalance:20260101",
            BaseTimestamp,
            AdminUserId,
            [
                JournalEntryLine.Create(jeId, 1, Guid.NewGuid(), "1110", "Cash on Hand", 5000m, 0m),
                JournalEntryLine.Create(jeId, 2, Guid.NewGuid(), "2110", "Accounts Payable", 0m, 2000m, supplierId: supplierId),
                JournalEntryLine.Create(jeId, 3, Guid.NewGuid(), "3900", "Opening Balance Equity", 0m, 3000m)
            ]);

        // Journal itself remains balanced at 5,000.00 = 5,000.00.
        Assert.Equal(5000m, postedEntry.TotalDebit);
        Assert.Equal(5000m, postedEntry.TotalCredit);

        var summary = AccountingStore.ComputeOpeningBalanceSummaryAmounts(lines, postedEntry.TotalDebit);

        // GeneralLedger summary stores balanced journal TotalDebit (5,000.00), NOT 5,000 + 3,000 = 8,000.00.
        Assert.Equal(5000m, summary.GeneralLedgerAmount);

        // Subledger summary preserves the single-sided Supplier amount (2,000.00).
        var supplierSummary = Assert.Single(summary.SubledgerLines);
        Assert.Equal(OpeningBalanceSubledgerType.Supplier, supplierSummary.SubledgerType);
        Assert.Equal(supplierId, supplierSummary.ReferenceEntityId);
        Assert.Equal(2000m, supplierSummary.Amount);
    }
}
