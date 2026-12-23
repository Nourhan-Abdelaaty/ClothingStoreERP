using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClothingStoreERP.UnitTests.Sales;

public sealed class SalesStoreFixesTests
{
    private static readonly DateTimeOffset BaseTimestamp = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly BaseDate = new(2026, 12, 23);
    private const string AdminUserId = "admin-user-001";

    private sealed class UnusedPostingEngine : IAccountingPostingEngine
    {
        public Task<PostingResult> PostAsync(JournalPostingRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Posting engine should not be invoked in unit tests.");

        public Task<PostingResult> ReverseAsync(JournalReversalRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Posting engine should not be invoked in unit tests.");

        public Task<AccountingResult<Guid>> ResolveAccountIdAsync(string mappingKey, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Posting engine should not be invoked in unit tests.");
    }

    private static SalesStore CreateStore()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=UnitOnly_NeverConnected;Trusted_Connection=True;")
            .Options;
        return new SalesStore(
            new ApplicationDbContext(options),
            new UnusedPostingEngine(),
            NullLogger<SalesStore>.Instance);
    }

    private static SalesInvoiceLine CreateLine(Guid invoiceId, string sku, decimal? cogsAmount)
    {
        var line = SalesInvoiceLine.Create(
            invoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            sku,
            $"Item {sku}",
            quantity: 1m,
            unitPrice: 250m);

        if (cogsAmount.HasValue)
        {
            line.RecordCogsAmount(cogsAmount.Value);
        }

        return line;
    }

    // --- F-01: DbUpdateException mapping ---

    [Fact]
    public void MapDbUpdateFailure_ReturnsConflictWithoutExposingDatabaseDetails()
    {
        var store = CreateStore();
        var ex = new DbUpdateException(
            "Violation of UNIQUE KEY constraint 'UX_Secret_Table'.",
            new InvalidOperationException("Duplicate key value is (secret-value)."));

        var nonGeneric = store.MapDbUpdateFailure("ApproveInvoiceDraft", ex);
        Assert.Equal(SalesOutcome.Conflict, nonGeneric.Outcome);
        var error = Assert.Single(nonGeneric.Errors!);
        Assert.Equal("ConcurrencyConflict", error.Code);
        Assert.Equal("A uniqueness or persistence conflict occurred.", error.Message);
        Assert.DoesNotContain("UX_Secret_Table", error.Message);
        Assert.DoesNotContain("secret-value", error.Message);

        var generic = store.MapDbUpdateFailure<Guid>("CompletePosSale", ex);
        Assert.Equal(SalesOutcome.Conflict, generic.Outcome);
        Assert.Equal(Guid.Empty, generic.Value);
        var genericError = Assert.Single(generic.Errors!);
        Assert.Equal("ConcurrencyConflict", genericError.Code);
        Assert.Equal("A uniqueness or persistence conflict occurred.", genericError.Message);
        Assert.DoesNotContain("UX_Secret_Table", genericError.Message);
    }

    // --- F-03: Original COGS validation scoped to returned lines ---

    [Fact]
    public void ValidateOriginalLineCostsForReturn_AllowsCostedLineWhenUnreturnedSiblingIsNull()
    {
        var invoiceId = Guid.NewGuid();
        var costedLine = CreateLine(invoiceId, "SKU-COSTED", 200m);
        var legacyNullSibling = CreateLine(invoiceId, "SKU-LEGACY", null);

        var (succeeded, knownCogs) = SalesStore.ValidateOriginalLineCostsForReturn(
            [costedLine, legacyNullSibling],
            new HashSet<Guid> { costedLine.Id });

        Assert.True(succeeded);
        Assert.Equal(200m, knownCogs);
    }

    [Fact]
    public void ValidateOriginalLineCostsForReturn_FailsClosedWhenReturnedLineIsNull()
    {
        var invoiceId = Guid.NewGuid();
        var costedLine = CreateLine(invoiceId, "SKU-COSTED", 200m);
        var legacyNullLine = CreateLine(invoiceId, "SKU-LEGACY", null);

        var (succeeded, knownCogs) = SalesStore.ValidateOriginalLineCostsForReturn(
            [costedLine, legacyNullLine],
            new HashSet<Guid> { legacyNullLine.Id });

        Assert.False(succeeded);
        Assert.Equal(0m, knownCogs);
    }

    [Fact]
    public void ValidateOriginalLineCostsForReturn_AllowsZeroCostLine()
    {
        var invoiceId = Guid.NewGuid();
        var zeroCostLine = CreateLine(invoiceId, "SKU-ZERO", 0m);
        var nullSibling = CreateLine(invoiceId, "SKU-NULL", null);

        var (okOnlyZero, cogsOnlyZero) = SalesStore.ValidateOriginalLineCostsForReturn(
            [zeroCostLine],
            new HashSet<Guid> { zeroCostLine.Id });
        Assert.True(okOnlyZero);
        Assert.Equal(0m, cogsOnlyZero);

        var (okWithNullSibling, cogsWithNullSibling) = SalesStore.ValidateOriginalLineCostsForReturn(
            [zeroCostLine, nullSibling],
            new HashSet<Guid> { zeroCostLine.Id });
        Assert.True(okWithNullSibling);
        Assert.Equal(0m, cogsWithNullSibling);

        var costedSibling = CreateLine(invoiceId, "SKU-PAID", 150m);
        var (okWithPaidSibling, cogsWithPaidSibling) = SalesStore.ValidateOriginalLineCostsForReturn(
            [zeroCostLine, costedSibling],
            new HashSet<Guid> { zeroCostLine.Id });
        Assert.True(okWithPaidSibling);
        Assert.Equal(150m, cogsWithPaidSibling);
    }

    // --- F-04: Inactive customer validation skipped for zero-difference exchange with no credit usage ---

    [Theory]
    [InlineData(true, 0, 0, false)]
    [InlineData(true, 50, 0, true)]
    [InlineData(true, 0, 100, true)]
    [InlineData(true, 50, 25, true)]
    [InlineData(false, 0, 0, false)]
    [InlineData(false, 50, 0, false)]
    public void RequiresCustomerCreditValidation_MatchesExpectedEligibilityRule(
        bool hasCustomer,
        decimal unpaidDifference,
        decimal replacementCreditPaid,
        bool expected)
    {
        var actual = SalesStore.RequiresCustomerCreditValidation(
            hasCustomer,
            unpaidDifference,
            replacementCreditPaid);

        Assert.Equal(expected, actual);
    }

    // --- F-06: Replacement invoice SaleType classification ---

    [Fact]
    public void ResolveReplacementInvoiceSaleType_HandlesAllApprovedExchangeCases()
    {
        // 1. Cash original invoice with fully paid replacement difference -> Cash.
        Assert.Equal(
            SaleType.Cash,
            SalesStore.ResolveReplacementInvoiceSaleType(hasCustomer: true, SaleType.Cash, unpaidDifference: 0m));

        // 2. Cash original invoice with partially unpaid replacement difference -> Credit.
        Assert.Equal(
            SaleType.Credit,
            SalesStore.ResolveReplacementInvoiceSaleType(hasCustomer: true, SaleType.Cash, unpaidDifference: 120m));

        // 3. Credit original invoice exchange -> Credit regardless of unpaid difference.
        Assert.Equal(
            SaleType.Credit,
            SalesStore.ResolveReplacementInvoiceSaleType(hasCustomer: true, SaleType.Credit, unpaidDifference: 0m));
        Assert.Equal(
            SaleType.Credit,
            SalesStore.ResolveReplacementInvoiceSaleType(hasCustomer: true, SaleType.Credit, unpaidDifference: 75m));

        // 4. Walk-in cheaper replacement -> Cash.
        Assert.Equal(
            SaleType.Cash,
            SalesStore.ResolveReplacementInvoiceSaleType(hasCustomer: false, SaleType.Cash, unpaidDifference: 0m));
    }

    [Fact]
    public void SetDraftSaleType_UpdatesDraftAndEnforcesCustomerAndDraftInvariants()
    {
        var customerId = Guid.NewGuid();
        var regInvoiceId = Guid.NewGuid();
        var regInvoice = SalesInvoice.CreateDraft(
            regInvoiceId,
            SalesInvoice.GenerateInvoiceNumber(regInvoiceId, BaseTimestamp),
            customerId,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            AdminUserId,
            [CreateLine(regInvoiceId, "SKU-REP", 100m)]);

        regInvoice.SetDraftSaleType(SaleType.Credit);
        Assert.Equal(SaleType.Credit, regInvoice.SaleType);

        regInvoice.Approve(BaseTimestamp, AdminUserId, paymentAmountAtApproval: 50m);
        Assert.Throws<InvalidOperationException>(() => regInvoice.SetDraftSaleType(SaleType.Cash));

        var walkInId = Guid.NewGuid();
        var walkInInvoice = SalesInvoice.CreateDraft(
            walkInId,
            SalesInvoice.GenerateInvoiceNumber(walkInId, BaseTimestamp),
            customerId: null,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            AdminUserId,
            [CreateLine(walkInId, "SKU-WI", 100m)]);

        Assert.Throws<InvalidOperationException>(() => walkInInvoice.SetDraftSaleType(SaleType.Credit));
    }
}
