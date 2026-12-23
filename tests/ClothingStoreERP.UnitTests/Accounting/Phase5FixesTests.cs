using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClothingStoreERP.UnitTests.Accounting;

public sealed class Phase5FixesTests
{
    private static readonly DateTimeOffset BaseTimestamp = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private const string AdminUserId = "admin-user-001";

    private static AccountingStore CreateStore()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=UnitOnly_NeverConnected;Trusted_Connection=True;")
            .Options;
        return new AccountingStore(
            new ApplicationDbContext(options),
            new AccountingPostingEngine(
                new ApplicationDbContext(options),
                NullLogger<AccountingPostingEngine>.Instance),
            NullLogger<AccountingStore>.Instance);
    }

    // --- P5-F01: Account mapping AccountType validation ---

    [Theory]
    [InlineData(AccountingMappingKeys.CashOnHand, AccountType.Asset)]
    [InlineData(AccountingMappingKeys.Inventory, AccountType.Asset)]
    [InlineData(AccountingMappingKeys.AccountsPayable, AccountType.Liability)]
    [InlineData(AccountingMappingKeys.CustomerCreditLiability, AccountType.Liability)]
    [InlineData(AccountingMappingKeys.OwnersCapital, AccountType.Equity)]
    [InlineData(AccountingMappingKeys.RetainedEarnings, AccountType.Equity)]
    [InlineData(AccountingMappingKeys.OpeningBalanceEquity, AccountType.Equity)]
    [InlineData(AccountingMappingKeys.SalesRevenue, AccountType.Revenue)]
    [InlineData(AccountingMappingKeys.SalesDiscounts, AccountType.Revenue)]
    [InlineData(AccountingMappingKeys.Cogs, AccountType.Expense)]
    [InlineData(AccountingMappingKeys.PurchaseDiscounts, AccountType.Expense)]
    [InlineData(AccountingMappingKeys.InventoryShortage, AccountType.Expense)]
    public void ValidateMappingAccountType_AcceptsMatchingAccountTypes(string mappingKey, AccountType validType)
    {
        var error = AccountingStore.ValidateMappingAccountType(mappingKey, validType);
        Assert.Null(error);
    }

    [Theory]
    [InlineData(AccountingMappingKeys.Inventory, AccountType.Expense)]
    [InlineData(AccountingMappingKeys.AccountsPayable, AccountType.Asset)]
    [InlineData(AccountingMappingKeys.OwnersCapital, AccountType.Liability)]
    [InlineData(AccountingMappingKeys.SalesRevenue, AccountType.Expense)]
    [InlineData(AccountingMappingKeys.Cogs, AccountType.Revenue)]
    public void ValidateMappingAccountType_RejectsMismatchedAccountTypes(string mappingKey, AccountType invalidType)
    {
        var error = AccountingStore.ValidateMappingAccountType(mappingKey, invalidType);
        Assert.NotNull(error);
        Assert.Equal("AccountTypeMismatch", error!.Code);
        Assert.Equal("AccountId", error.Field);
    }

    [Fact]
    public void GetExpectedAccountTypeForMappingKey_IsCaseInsensitiveAndReturnsNullForUnknown()
    {
        Assert.Equal(AccountType.Asset, AccountingSeedProvisioner.GetExpectedAccountTypeForMappingKey("inventory"));
        Assert.Null(AccountingSeedProvisioner.GetExpectedAccountTypeForMappingKey("CUSTOM_UNKNOWN_KEY"));
    }

    // --- P5-F02: Restrict Opening Balances to Balance-Sheet accounts ---

    [Theory]
    [InlineData(AccountType.Asset, true)]
    [InlineData(AccountType.Liability, true)]
    [InlineData(AccountType.Equity, true)]
    [InlineData(AccountType.Revenue, false)]
    [InlineData(AccountType.Expense, false)]
    public void OpeningBalanceAccountTypeValidation_PermitsOnlyBalanceSheetAccounts(
        AccountType accountType,
        bool expectedAllowed)
    {
        Assert.Equal(expectedAllowed, AccountingUseCases.IsBalanceSheetAccountType(accountType));

        var error = AccountingStore.ValidateOpeningBalanceAccountType(lineIndex: 1, accountType);
        if (expectedAllowed)
        {
            Assert.Null(error);
        }
        else
        {
            Assert.NotNull(error);
            Assert.Equal("OpeningBalanceAccountTypeNotAllowed", error!.Code);
            Assert.Equal("Lines[1]", error.Field);
        }
    }

    // --- P5-F04: Prevent deactivation of mapped accounts ---

    [Fact]
    public void EvaluateDeactivationMappingGuard_BlocksNonSystemMappedAndPreservesSystemRule()
    {
        var blocked = AccountingStore.EvaluateDeactivationMappingGuard(isSystemAccount: false, isMapped: true);
        Assert.NotNull(blocked);
        Assert.Equal("AccountMappedCannotDeactivate", blocked!.Code);

        var allowed = AccountingStore.EvaluateDeactivationMappingGuard(isSystemAccount: false, isMapped: false);
        Assert.Null(allowed);

        // System accounts pass through to Account.Deactivate so existing AccountRuleViolation protection remains intact.
        var systemPassThrough = AccountingStore.EvaluateDeactivationMappingGuard(isSystemAccount: true, isMapped: true);
        Assert.Null(systemPassThrough);

        var systemAccount = Account.Create(
            Guid.NewGuid(),
            "1110",
            "Cash on Hand",
            "النقدية بالخزينة",
            AccountType.Asset,
            NormalBalance.Debit,
            isPostable: true,
            isSystemAccount: true,
            BaseTimestamp,
            AdminUserId);
        Assert.Throws<InvalidOperationException>(() => systemAccount.Deactivate(BaseTimestamp, AdminUserId));
    }

    // --- P5-F05: Safe DbUpdateException mapping ---

    [Theory]
    [InlineData("ClosePeriod")]
    [InlineData("ReopenPeriod")]
    [InlineData("RemapAccount")]
    public void AccountingMapDbUpdateFailure_ReturnsSafeFailureWithoutLeakingSqlDetails(string operation)
    {
        var store = CreateStore();
        var ex = new DbUpdateException(
            "Internal SQL error on secret_accounting_table.",
            new InvalidOperationException("Constraint UX_Accounting_Secret violated."));

        var result = store.MapDbUpdateFailure(operation, ex);

        Assert.Equal(AccountingOutcome.Failure, result.Outcome);
        var error = Assert.Single(result.Errors!);
        Assert.Equal("AccountingPersistenceFailure", error.Code);
        Assert.DoesNotContain("secret_accounting_table", error.Message ?? string.Empty);
        Assert.DoesNotContain("UX_Accounting_Secret", error.Message ?? string.Empty);
    }

    // --- P5-F06: TrialBalanceResult optional PeriodWarning backwards compatibility ---

    [Fact]
    public void TrialBalanceResult_SupportsOptionalPeriodWarning()
    {
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 12, 31);

        var withoutWarning = new TrialBalanceResult(from, to, 0m, 0m, 0m, 0m, 0m, 0m, true, []);
        Assert.Null(withoutWarning.PeriodWarning);

        var warning = new FinancialReportPeriodWarningDto(true, false, ["2026-12"]);
        var withWarning = new TrialBalanceResult(from, to, 0m, 0m, 100m, 100m, 100m, 100m, true, [], warning);
        Assert.True(withWarning.PeriodWarning!.HasOpenPeriods);
        Assert.Equal(["2026-12"], withWarning.PeriodWarning.AffectedPeriodLabels);
    }
}
