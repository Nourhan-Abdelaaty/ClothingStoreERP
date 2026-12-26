using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.UnitTests.Sales;

public sealed class SalesUseCasesTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 21, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 21);
    private const string ActingUserId = "admin-001";

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => FixedNow;
    }

    private sealed class FakeSalesStore : ISalesStore
    {
        public int Calls { get; private set; }
        public DateTimeOffset? LastTimestamp { get; private set; }
        public string? LastUserId { get; private set; }
        public object? LastInput { get; private set; }
        public SalesResult VoidResult { get; set; } = SalesResult.Success();
        public SalesResult<Guid> GuidResult { get; set; } = SalesResult<Guid>.Success(Guid.NewGuid());
        public bool ReturnNullValueOnSuccess { get; set; }

        public Task<SalesResult<VariantLookupResult>> LookupVariantAsync(string query, Guid? warehouseId = null, CancellationToken ct = default)
        {
            Calls++;
            LastInput = query;
            return Task.FromResult(ReturnNullValueOnSuccess
                ? SalesResult<VariantLookupResult>.Success(null!)
                : SalesResult<VariantLookupResult>.NotFound("VariantNotFound"));
        }

        public Task<SalesResult<PagedResult<CustomerResult>>> SearchCustomersAsync(CustomerSearchCriteria criteria, CancellationToken ct)
        {
            Calls++;
            LastInput = criteria;
            return Task.FromResult(SalesResult<PagedResult<CustomerResult>>.Success(
                new PagedResult<CustomerResult>([], criteria.PageNumber, criteria.PageSize, 0)));
        }

        public Task<SalesResult<CustomerResult>> GetCustomerAsync(Guid customerId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(SalesResult<CustomerResult>.NotFound("CustomerNotFound"));
        }

        public Task<SalesResult<Guid>> CreateCustomerAsync(CreateCustomerInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(GuidResult);
        }

        public Task<SalesResult> UpdateCustomerAsync(UpdateCustomerInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(SalesResult.Success());
        }

        public Task<SalesResult> UpdateCustomerCreditLimitAsync(UpdateCustomerCreditLimitInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(SalesResult.Success());
        }

        public Task<SalesResult> SetCustomerActiveAsync(Guid customerId, bool isActive, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(SalesResult.Success());
        }

        public Task<SalesResult<PagedResult<SalesInvoiceSummaryResult>>> SearchInvoicesAsync(SalesInvoiceSearchCriteria criteria, CancellationToken ct)
        {
            Calls++;
            LastInput = criteria;
            return Task.FromResult(SalesResult<PagedResult<SalesInvoiceSummaryResult>>.Success(
                new PagedResult<SalesInvoiceSummaryResult>([], criteria.PageNumber, criteria.PageSize, 0)));
        }

        public Task<SalesResult<SalesInvoiceDetailResult>> GetInvoiceAsync(Guid invoiceId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(SalesResult<SalesInvoiceDetailResult>.NotFound("InvoiceNotFound"));
        }

        public Task<SalesResult<Guid>> CreateInvoiceDraftAsync(CreateSalesInvoiceDraftInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(GuidResult);
        }

        public Task<SalesResult> UpdateInvoiceDraftAsync(UpdateSalesInvoiceDraftInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(SalesResult.Success());
        }

        public Task<SalesResult> ApproveInvoiceDraftAsync(ApproveSalesInvoiceInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(SalesResult.Success());
        }

        public Task<SalesResult> CancelInvoiceDraftAsync(Guid invoiceId, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(SalesResult.Success());
        }

        public Task<SalesResult<Guid>> CompletePosSaleAsync(CompletePosSaleInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(GuidResult);
        }

        public Task<SalesResult<PagedResult<SalesPaymentResult>>> SearchPaymentsAsync(SalesPaymentSearchCriteria criteria, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(SalesResult<PagedResult<SalesPaymentResult>>.Success(
                new PagedResult<SalesPaymentResult>([], criteria.PageNumber, criteria.PageSize, 0)));
        }

        public Task<SalesResult<Guid>> RecordPaymentAsync(RecordSalesPaymentInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(GuidResult);
        }

        public Task<SalesResult> VoidPaymentAsync(VoidSalesPaymentInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(VoidResult);
        }

        public Task<SalesResult<PagedResult<SalesReturnSummaryResult>>> SearchReturnsAsync(SalesReturnSearchCriteria criteria, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(SalesResult<PagedResult<SalesReturnSummaryResult>>.Success(
                new PagedResult<SalesReturnSummaryResult>([], criteria.PageNumber, criteria.PageSize, 0)));
        }

        public Task<SalesResult<SalesReturnDetailResult>> GetReturnAsync(Guid returnId, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(SalesResult<SalesReturnDetailResult>.NotFound("ReturnNotFound"));
        }

        public Task<SalesResult<Guid>> CreateAndApproveReturnAsync(CreateSalesReturnInput input, DateTimeOffset ts, string userId, CancellationToken ct)
        {
            Calls++;
            LastInput = input;
            LastTimestamp = ts;
            LastUserId = userId;
            return Task.FromResult(GuidResult);
        }

        public Task<SalesResult<CustomerStatementResult>> GetCustomerStatementAsync(CustomerStatementCriteria criteria, CancellationToken ct)
        {
            Calls++;
            LastInput = criteria;
            return Task.FromResult(SalesResult<CustomerStatementResult>.NotFound("CustomerNotFound"));
        }
    }

    private static (SalesUseCases UseCases, FakeSalesStore Store) CreateSut()
    {
        var store = new FakeSalesStore();
        return (new SalesUseCases(store, new FixedTimeProvider()), store);
    }

    [Fact]
    public async Task LookupVariantRejectsBlankQueryAndTrimsInput()
    {
        var (sut, store) = CreateSut();

        var blank = await sut.LookupVariantAsync("   ");
        Assert.Equal(SalesOutcome.ValidationFailed, blank.Outcome);
        Assert.Equal(0, store.Calls);

        await sut.LookupVariantAsync("  SKU-100  ");
        Assert.Equal("SKU-100", store.LastInput);
    }

    [Fact]
    public async Task CreateCustomerValidatesAndNormalizesFieldsAndUsesTimeProvider()
    {
        var (sut, store) = CreateSut();

        var invalid = await sut.CreateCustomerAsync(new CreateCustomerInput("  ", -5m), ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, invalid.Outcome);
        Assert.Equal(0, store.Calls);

        var ok = await sut.CreateCustomerAsync(
            new CreateCustomerInput("  Mona Hassan  ", 500m, "  0100  ", "  ", "  Cairo  ", "  VIP  "),
            "  admin-001  ");

        Assert.Equal(SalesOutcome.Succeeded, ok.Outcome);
        Assert.Equal(FixedNow, store.LastTimestamp);
        Assert.Equal("admin-001", store.LastUserId);
        var saved = Assert.IsType<CreateCustomerInput>(store.LastInput);
        Assert.Equal("Mona Hassan", saved.Name);
        Assert.Equal("0100", saved.Phone);
        Assert.Null(saved.Email);
        Assert.Equal("Cairo", saved.Address);
        Assert.Equal("VIP", saved.Notes);
    }

    [Fact]
    public async Task CreateInvoiceDraftAndUpdateRejectDuplicateSkuWithExactMessage()
    {
        var (sut, store) = CreateSut();
        var variantId = Guid.NewGuid();
        var dupLines = new[]
        {
            new SalesInvoiceLineInput(variantId, 1m),
            new SalesInvoiceLineInput(variantId, 2m)
        };

        var create = await sut.CreateInvoiceDraftAsync(
            new CreateSalesInvoiceDraftInput(Guid.NewGuid(), SaleType.Cash, Today, DiscountType.None, 0m, dupLines),
            ActingUserId);

        Assert.Equal(SalesOutcome.ValidationFailed, create.Outcome);
        Assert.Contains(create.Errors!, e => e.Code == "DuplicateSkuInInvoice" && e.Message == "This item has already been added to the invoice.");
        Assert.Equal(0, store.Calls);

        var update = await sut.UpdateInvoiceDraftAsync(
            new UpdateSalesInvoiceDraftInput(Guid.NewGuid(), Guid.NewGuid(), SaleType.Cash, Today, DiscountType.None, 0m, dupLines),
            ActingUserId);

        Assert.Equal(SalesOutcome.ValidationFailed, update.Outcome);
        Assert.Contains(update.Errors!, e => e.Code == "DuplicateSkuInInvoice" && e.Message == "This item has already been added to the invoice.");
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task CreateInvoiceDraftAndPosRejectNegativeUnitPriceAndForwardValidOverride()
    {
        var (sut, store) = CreateSut();
        var variantId = Guid.NewGuid();
        var invalidLines = new[] { new SalesInvoiceLineInput(variantId, 1m, UnitPrice: -5m) };

        var badDraft = await sut.CreateInvoiceDraftAsync(
            new CreateSalesInvoiceDraftInput(null, SaleType.Cash, Today, DiscountType.None, 0m, invalidLines),
            ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, badDraft.Outcome);
        Assert.Contains(badDraft.Errors!, e => e.Code == "InvalidUnitPrice");

        var badPos = await sut.CompletePosSaleAsync(
            new CompletePosSaleInput(null, SaleType.Cash, Today, DiscountType.None, 0m, invalidLines, []),
            ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, badPos.Outcome);
        Assert.Contains(badPos.Errors!, e => e.Code == "InvalidUnitPrice");
        Assert.Equal(0, store.Calls);

        var validLines = new[] { new SalesInvoiceLineInput(variantId, 2m, UnitPrice: 175.50m) };
        var okPos = await sut.CompletePosSaleAsync(
            new CompletePosSaleInput(null, SaleType.Cash, Today, DiscountType.None, 0m, validLines, []),
            ActingUserId);
        Assert.Equal(SalesOutcome.Succeeded, okPos.Outcome);
        var saved = Assert.IsType<CompletePosSaleInput>(store.LastInput);
        Assert.Equal(175.50m, saved.Lines[0].UnitPrice);
    }

    [Fact]
    public async Task CompletePosSaleRejectsWalkInCreditAndWalkInCustomerCreditPaymentAndClearsCashRefs()
    {
        var (sut, store) = CreateSut();
        var variantId = Guid.NewGuid();
        var line = new[] { new SalesInvoiceLineInput(variantId, 1m) };

        var creditWalkIn = await sut.CompletePosSaleAsync(
            new CompletePosSaleInput(null, SaleType.Credit, Today, DiscountType.None, 0m, line, []),
            ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, creditWalkIn.Outcome);
        Assert.Contains(creditWalkIn.Errors!, e => e.Code == "CreditSaleRequiresCustomer");

        var customerCreditWalkIn = await sut.CompletePosSaleAsync(
            new CompletePosSaleInput(
                null,
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                line,
                [new PaymentMethodAllocationInput(SalesPaymentMethod.CustomerCredit, 100m)]),
            ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, customerCreditWalkIn.Outcome);
        Assert.Contains(customerCreditWalkIn.Errors!, e => e.Code == "CustomerCreditRequiresCustomer");
        Assert.Equal(0, store.Calls);

        var ok = await sut.CompletePosSaleAsync(
            new CompletePosSaleInput(
                Guid.NewGuid(),
                SaleType.Cash,
                Today,
                DiscountType.None,
                0m,
                line,
                [
                    new PaymentMethodAllocationInput(SalesPaymentMethod.Cash, 100m, "SHOULD-BE-CLEARED"),
                    new PaymentMethodAllocationInput(SalesPaymentMethod.VodafoneCash, 50m, "  VF-99  ")
                ]),
            ActingUserId);

        Assert.Equal(SalesOutcome.Succeeded, ok.Outcome);
        var saved = Assert.IsType<CompletePosSaleInput>(store.LastInput);
        Assert.Null(saved.Payments[0].ReferenceNumber);
        Assert.Equal("VF-99", saved.Payments[1].ReferenceNumber);
    }

    [Fact]
    public async Task RecordPaymentRejectsEmptyMethodsAndVoidPaymentRequiresReason()
    {
        var (sut, store) = CreateSut();

        var empty = await sut.RecordPaymentAsync(
            new RecordSalesPaymentInput(Guid.NewGuid(), Today, []),
            ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, empty.Outcome);
        Assert.Contains(empty.Errors!, e => e.Code == "PaymentMethodsRequired");

        var voidNoReason = await sut.VoidPaymentAsync(new VoidSalesPaymentInput(Guid.NewGuid(), "   "), ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, voidNoReason.Outcome);
        Assert.Contains(voidNoReason.Errors!, e => e.Code == "VoidReasonRequired");
        Assert.Equal(0, store.Calls);

        var voidOk = await sut.VoidPaymentAsync(new VoidSalesPaymentInput(Guid.NewGuid(), "  Wrong amount  "), ActingUserId);
        Assert.Equal(SalesOutcome.Succeeded, voidOk.Outcome);
        Assert.Equal("Wrong amount", Assert.IsType<VoidSalesPaymentInput>(store.LastInput).Reason);
    }

    [Fact]
    public async Task CreateAndApproveReturnValidatesExchangeReplacementLinesAndDuplicateReturnLines()
    {
        var (sut, store) = CreateSut();
        var invLineId = Guid.NewGuid();

        var missingReplacement = await sut.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                Guid.NewGuid(),
                Today,
                SalesReturnType.Exchange,
                "Size exchange",
                [new SalesReturnLineInput(invLineId, 1m)]),
            ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, missingReplacement.Outcome);
        Assert.Contains(missingReplacement.Errors!, e => e.Code == "ReplacementLinesRequired");

        var dupReturnLines = await sut.CreateAndApproveReturnAsync(
            new CreateSalesReturnInput(
                Guid.NewGuid(),
                Today,
                SalesReturnType.RefundOnly,
                "Defective",
                [new SalesReturnLineInput(invLineId, 1m), new SalesReturnLineInput(invLineId, 1m)]),
            ActingUserId);
        Assert.Equal(SalesOutcome.ValidationFailed, dupReturnLines.Outcome);
        Assert.Contains(dupReturnLines.Errors!, e => e.Code == "DuplicateReturnLine");
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task StatementAndSearchValidateDateRangeAndPagination()
    {
        var (sut, store) = CreateSut();

        var badStatement = await sut.GetCustomerStatementAsync(
            new CustomerStatementCriteria(Guid.NewGuid(), Today, Today.AddDays(-1)));
        Assert.Equal(SalesOutcome.ValidationFailed, badStatement.Outcome);
        Assert.Contains(badStatement.Errors!, e => e.Code == "InvalidDateRange");

        var badPage = await sut.SearchInvoicesAsync(new SalesInvoiceSearchCriteria(PageNumber: 0, PageSize: 500));
        Assert.Equal(SalesOutcome.ValidationFailed, badPage.Outcome);
        Assert.Equal(2, badPage.Errors!.Count);
        Assert.Equal(0, store.Calls);
    }
}
