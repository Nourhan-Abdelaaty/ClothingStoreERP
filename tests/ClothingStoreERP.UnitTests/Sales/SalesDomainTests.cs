using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.UnitTests.Sales;

public sealed class SalesDomainTests
{
    private static readonly DateTimeOffset BaseTimestamp =
        new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly BaseDate = new(2026, 12, 21);
    private const string ActingUserId = "user-admin-001";

    [Fact]
    public void SalesEnumsExposeApprovedValuesAndDoNotPollutePurchasingPaymentMethod()
    {
        Assert.Equal([SaleType.Cash, SaleType.Credit], Enum.GetValues<SaleType>());
        Assert.Equal(
            [SalesInvoiceStatus.Draft, SalesInvoiceStatus.Approved, SalesInvoiceStatus.Cancelled],
            Enum.GetValues<SalesInvoiceStatus>());
        Assert.Equal(
            [
                SalesPaymentMethod.Cash,
                SalesPaymentMethod.BankTransfer,
                SalesPaymentMethod.VodafoneCash,
                SalesPaymentMethod.CustomerCredit
            ],
            Enum.GetValues<SalesPaymentMethod>());
        Assert.Equal(
            [PaymentMethod.Cash, PaymentMethod.BankTransfer, PaymentMethod.VodafoneCash],
            Enum.GetValues<PaymentMethod>());
    }

    [Fact]
    public void CustomerDefaultsCreditLimitToZeroAndEnforcesCreditRules()
    {
        var customer = Customer.Create("  Ahmed Ali  ", BaseTimestamp, ActingUserId);

        Assert.Equal("Ahmed Ali", customer.Name);
        Assert.Equal("AHMED ALI", customer.GetNameComparisonKey());
        Assert.Equal(0m, customer.CreditLimit);
        Assert.True(customer.IsActive);
        Assert.True(customer.CanIncurDebt(0m, 0m));
        Assert.False(customer.CanIncurDebt(0m, 100m));

        customer.ChangeCreditLimit(1000m, BaseTimestamp.AddMinutes(5), ActingUserId);
        Assert.Equal(1000m, customer.CreditLimit);
        Assert.Equal(600m, customer.CalculateAvailableCredit(400m));
        Assert.True(customer.CanIncurDebt(400m, 600m));
        Assert.False(customer.CanIncurDebt(400m, 600.01m));

        // Reducing credit limit below existing debt is allowed; new debt is blocked.
        customer.ChangeCreditLimit(300m, BaseTimestamp.AddMinutes(10), ActingUserId);
        Assert.Equal(-100m, customer.CalculateAvailableCredit(400m));
        Assert.False(customer.CanIncurDebt(400m, 1m));
        Assert.True(customer.CanIncurDebt(400m, 0m));

        Assert.Throws<ArgumentOutOfRangeException>(() => Customer.Create("Bad", BaseTimestamp, ActingUserId, creditLimit: -1m));
    }

    [Fact]
    public void DocumentNumbersFollowApprovedPrefixesAndFormat()
    {
        var id = Guid.Parse("12345678-90ab-cdef-1234-567890abcdef");

        Assert.Equal("SINV-20261221-12345678", SalesInvoice.GenerateInvoiceNumber(id, BaseTimestamp));
        Assert.Equal("SRET-20261221-12345678", SalesReturn.GenerateReturnNumber(id, BaseTimestamp));
        Assert.Equal("SPAY-20261221-12345678", SalesPayment.GeneratePaymentNumber(id, BaseTimestamp));
    }

    [Fact]
    public void SalesInvoiceLineSupportsFixedAndPercentageDiscounts()
    {
        var invoiceId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        var fixedLine = SalesInvoiceLine.Create(
            invoiceId, productId, variantId, "SKU-1", "Shirt", 2m, 250m, DiscountType.FixedAmount, 50m);
        Assert.Equal(500m, fixedLine.GrossLineTotal);
        Assert.Equal(50m, fixedLine.LineDiscountAmount);
        Assert.Equal(450m, fixedLine.NetLineTotal);

        var pctLine = SalesInvoiceLine.Create(
            invoiceId, productId, Guid.NewGuid(), "SKU-2", "Pants", 1m, 400m, DiscountType.Percentage, 12.5m);
        Assert.Equal(400m, pctLine.GrossLineTotal);
        Assert.Equal(50m, pctLine.LineDiscountAmount);
        Assert.Equal(350m, pctLine.NetLineTotal);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SalesInvoiceLine.Create(invoiceId, productId, variantId, "SKU-1", "Shirt", 1m, 100m, DiscountType.FixedAmount, 100.01m));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SalesInvoiceLine.Create(invoiceId, productId, variantId, "SKU-1", "Shirt", 1m, 100m, DiscountType.Percentage, 101m));
    }

    [Fact]
    public void SalesInvoiceRejectsDuplicateSkuLinesWithoutAutoMerging()
    {
        var invoiceId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var sharedVariantId = Guid.NewGuid();

        var line1 = SalesInvoiceLine.Create(invoiceId, productId, sharedVariantId, "SKU-DUP", "Jacket", 1m, 500m);
        var line2 = SalesInvoiceLine.Create(invoiceId, productId, sharedVariantId, "SKU-DUP", "Jacket", 2m, 500m);

        var ex = Assert.Throws<InvalidOperationException>(() => SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            customerId: null,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [line1, line2]));

        Assert.Equal("This item has already been added to the invoice.", ex.Message);
    }

    [Fact]
    public void WalkInCustomerCannotMakeCreditSaleAndMustPayInFull()
    {
        var invoiceId = Guid.NewGuid();
        var line = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", "T-Shirt", 2m, 150m);

        Assert.Throws<InvalidOperationException>(() => SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            customerId: null,
            SaleType.Credit,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [line]));

        var cashInvoice = SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            customerId: null,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [line]);

        Assert.True(cashInvoice.IsWalkIn);
        Assert.Throws<InvalidOperationException>(() => cashInvoice.Approve(BaseTimestamp, ActingUserId, paymentAmountAtApproval: 299.99m));
        Assert.Throws<InvalidOperationException>(() => cashInvoice.Approve(BaseTimestamp, ActingUserId, paymentAmountAtApproval: 0m));

        cashInvoice.Approve(BaseTimestamp, ActingUserId, paymentAmountAtApproval: 300m);
        Assert.Equal(SalesInvoiceStatus.Approved, cashInvoice.Status);

        // Approved invoices are immutable.
        Assert.Throws<InvalidOperationException>(() => cashInvoice.Cancel(BaseTimestamp, ActingUserId));
    }

    [Fact]
    public void SalesInvoiceCalculatesNetDiscountedReturnAmountsProportionally()
    {
        var invoiceId = Guid.NewGuid();
        var line1 = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", "Item 1", 2m, 100m);
        var line2 = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-2", "Item 2", 1m, 100m);

        // Subtotal = 300, invoice fixed discount = 30 (10% effective), final = 270.
        var invoice = SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            Guid.NewGuid(),
            SaleType.Cash,
            BaseDate,
            DiscountType.FixedAmount,
            30m,
            BaseTimestamp,
            ActingUserId,
            [line1, line2]);

        Assert.Equal(300m, invoice.Subtotal);
        Assert.Equal(30m, invoice.InvoiceDiscountAmount);
        Assert.Equal(270m, invoice.FinalTotal);

        // Line 1 effective total = 180; Line 2 effective total = 90.
        Assert.Equal(180m, invoice.GetEffectiveNetLineTotal(line1.Id));
        Assert.Equal(90m, invoice.GetEffectiveNetLineTotal(line2.Id));

        // Partial return of 1 unit of line 1 returns 90 (never undiscounted 100).
        var firstReturn = invoice.CalculateReturnAmountForLine(line1.Id, 1m, 0m, 0m);
        Assert.Equal(90m, firstReturn);

        var secondReturn = invoice.CalculateReturnAmountForLine(line1.Id, 1m, 1m, firstReturn);
        Assert.Equal(90m, secondReturn);

        Assert.Throws<InvalidOperationException>(() =>
            invoice.CalculateReturnAmountForLine(line1.Id, 1m, 2m, 180m));
    }

    [Fact]
    public void SalesPaymentSupportsSplitMethodsVoidAndBlocksWalkInCustomerCredit()
    {
        var paymentId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var customerId = Guid.NewGuid();

        var cashLine = SalesPaymentMethodLine.Create(paymentId, SalesPaymentMethod.Cash, 200m, "IGNORED");
        var bankLine = SalesPaymentMethodLine.Create(paymentId, SalesPaymentMethod.BankTransfer, 300m, "  TRX-123  ");
        var creditLine = SalesPaymentMethodLine.Create(paymentId, SalesPaymentMethod.CustomerCredit, 100m, "IGNORED");

        Assert.Null(cashLine.ReferenceNumber);
        Assert.Equal("TRX-123", bankLine.ReferenceNumber);
        Assert.Null(creditLine.ReferenceNumber);

        var payment = SalesPayment.Create(
            paymentId,
            SalesPayment.GeneratePaymentNumber(paymentId, BaseTimestamp),
            invoiceId,
            customerId,
            BaseDate,
            BaseTimestamp,
            ActingUserId,
            [cashLine, bankLine, creditLine]);

        Assert.Equal(600m, payment.TotalAmount);
        Assert.Equal(100m, payment.CustomerCreditAmount);
        Assert.Equal(SalesPaymentStatus.Active, payment.Status);

        Assert.Throws<ArgumentException>(() => payment.Void("   ", BaseTimestamp, ActingUserId));
        payment.Void("Customer request", BaseTimestamp.AddHours(1), ActingUserId);
        Assert.Equal(SalesPaymentStatus.Voided, payment.Status);
        Assert.Equal("Customer request", payment.VoidReason);
        Assert.Throws<InvalidOperationException>(() => payment.Void("Again", BaseTimestamp.AddHours(2), ActingUserId));

        // Walk-in customer cannot use CustomerCredit.
        var walkInPaymentId = Guid.NewGuid();
        var walkInCreditLine = SalesPaymentMethodLine.Create(walkInPaymentId, SalesPaymentMethod.CustomerCredit, 50m);
        Assert.Throws<InvalidOperationException>(() => SalesPayment.Create(
            walkInPaymentId,
            SalesPayment.GeneratePaymentNumber(walkInPaymentId, BaseTimestamp),
            invoiceId,
            customerId: null,
            BaseDate,
            BaseTimestamp,
            ActingUserId,
            [walkInCreditLine]));
    }

    [Fact]
    public void SalesReturnEnforcesWalkInCashOnlyRefundAndRefundCap()
    {
        var returnId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var line = SalesReturnLine.Create(returnId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 150m);

        // EC-01: Walk-in cannot retain exchange difference as Customer Credit.
        Assert.Throws<InvalidOperationException>(() => SalesReturn.CreateDraft(
            returnId,
            SalesReturn.GenerateReturnNumber(returnId, BaseTimestamp),
            invoiceId,
            customerId: null,
            BaseDate,
            SalesReturnType.Exchange,
            "Size exchange",
            BaseTimestamp,
            ActingUserId,
            [line],
            cashRefundAmount: 0m,
            customerCreditAmount: 50m));

        // Walk-in cash refund allowed, capped at refundable paid amount.
        var walkInReturn = SalesReturn.CreateDraft(
            returnId,
            SalesReturn.GenerateReturnNumber(returnId, BaseTimestamp),
            invoiceId,
            customerId: null,
            BaseDate,
            SalesReturnType.Exchange,
            "Size exchange",
            BaseTimestamp,
            ActingUserId,
            [line],
            cashRefundAmount: 100m);

        Assert.Throws<InvalidOperationException>(() => walkInReturn.Approve(BaseTimestamp, ActingUserId, refundablePaidAmount: 99m));
        walkInReturn.Approve(BaseTimestamp, ActingUserId, refundablePaidAmount: 100m);
        Assert.Equal(SalesReturnStatus.Approved, walkInReturn.Status);

        // Registered customer may retain excess as Customer Credit and link replacement invoice.
        var regReturnId = Guid.NewGuid();
        var regLine = SalesReturnLine.Create(regReturnId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-2", 1m, 200m);
        var regReturn = SalesReturn.CreateDraft(
            regReturnId,
            SalesReturn.GenerateReturnNumber(regReturnId, BaseTimestamp),
            invoiceId,
            customerId: Guid.NewGuid(),
            BaseDate,
            SalesReturnType.Exchange,
            "Color exchange",
            BaseTimestamp,
            ActingUserId,
            [regLine],
            customerCreditAmount: 75m);

        var exchangeInvoiceId = Guid.NewGuid();
        regReturn.LinkExchangeSalesInvoice(exchangeInvoiceId);
        Assert.Equal(exchangeInvoiceId, regReturn.ExchangeSalesInvoiceId);
    }

    [Fact]
    public void CustomerCreditEntryRequiresRegisteredCustomerAndTracksSignedAmounts()
    {
        var customerId = Guid.NewGuid();
        var returnId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        var credit = CustomerCreditEntry.CreateExchangeCredit(
            customerId, 150m, returnId, invoiceId, BaseTimestamp, ActingUserId, "Cheaper replacement");
        var usage = CustomerCreditEntry.CreatePaymentUsage(
            customerId, 100m, paymentId, invoiceId, BaseTimestamp.AddDays(1), ActingUserId);
        var reversal = CustomerCreditEntry.CreatePaymentVoidReversal(
            customerId, 100m, paymentId, invoiceId, BaseTimestamp.AddDays(2), ActingUserId, "Voided payment");

        Assert.Equal(150m, credit.SignedAmount);
        Assert.Equal(-100m, usage.SignedAmount);
        Assert.Equal(100m, reversal.SignedAmount);
        Assert.Equal(150m, credit.SignedAmount + usage.SignedAmount + reversal.SignedAmount);

        Assert.Throws<ArgumentException>(() =>
            CustomerCreditEntry.CreateReturnCredit(Guid.Empty, 50m, returnId, BaseTimestamp, ActingUserId));
    }

    [Fact]
    public void StockMovementCreatesSalesIssueAndSalesReturnEntries()
    {
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var returnId = Guid.NewGuid();

        var issue = StockMovement.CreateSalesIssue(
            warehouseId, productId, variantId, "SKU-SALE", 2m, 8m, invoiceId, BaseTimestamp, ActingUserId);
        Assert.Equal(StockMovementType.SalesIssue, issue.MovementType);
        Assert.Equal(StockMovementDirection.Decrease, issue.Direction);
        Assert.Equal(StockMovementSource.SalesInvoice, issue.SourceType);
        Assert.Equal(invoiceId, issue.SalesInvoiceId);
        Assert.Null(issue.SalesReturnId);
        Assert.Equal(-2m, issue.SignedQuantityDelta);

        var ret = StockMovement.CreateSalesReturn(
            warehouseId, productId, variantId, "SKU-SALE", 1m, 9m, returnId, BaseTimestamp, ActingUserId);
        Assert.Equal(StockMovementType.SalesReturn, ret.MovementType);
        Assert.Equal(StockMovementDirection.Increase, ret.Direction);
        Assert.Equal(StockMovementSource.SalesReturn, ret.SourceType);
        Assert.Equal(returnId, ret.SalesReturnId);
        Assert.Null(ret.SalesInvoiceId);
        Assert.Equal(1m, ret.SignedQuantityDelta);

        Assert.Throws<ArgumentException>(() => StockMovement.CreateSalesIssue(
            warehouseId, productId, variantId, "SKU-SALE", 2m, 8m, Guid.Empty, BaseTimestamp, ActingUserId));
        Assert.Throws<ArgumentException>(() => StockMovement.CreateSalesReturn(
            warehouseId, productId, variantId, "SKU-SALE", 1m, 9m, Guid.Empty, BaseTimestamp, ActingUserId));
    }

    [Fact]
    public void InvoiceDiscountAllocationHandlesRoundingRemainderAcrossThreeLines()
    {
        var invoiceId = Guid.NewGuid();
        var l1 = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", "Item 1", 1m, 100m);
        var l2 = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-2", "Item 2", 1m, 100m);
        var l3 = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-3", "Item 3", 1m, 100m);

        var invoice = SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            Guid.NewGuid(),
            SaleType.Cash,
            BaseDate,
            DiscountType.FixedAmount,
            10m,
            BaseTimestamp,
            ActingUserId,
            [l1, l2, l3]);

        var e1 = invoice.GetEffectiveNetLineTotal(l1.Id);
        var e2 = invoice.GetEffectiveNetLineTotal(l2.Id);
        var e3 = invoice.GetEffectiveNetLineTotal(l3.Id);

        // Largest-remainder (Hamilton) tie-breaking assigns the 0.01 residual deterministically to the highest LineId.
        var maxLineId = new[] { l1.Id, l2.Id, l3.Id }.Max();
        Assert.Equal(l1.Id == maxLineId ? 96.66m : 96.67m, e1);
        Assert.Equal(l2.Id == maxLineId ? 96.66m : 96.67m, e2);
        Assert.Equal(l3.Id == maxLineId ? 96.66m : 96.67m, e3);
        Assert.Equal(invoice.FinalTotal, e1 + e2 + e3);
    }

    [Fact]
    public void CombinedLineAndInvoiceDiscountPartialReturnUsesEffectiveNetPrice()
    {
        var invoiceId = Guid.NewGuid();
        // Line 1: 2 x 100 = 200, 10% line discount = 20 -> NetLineTotal = 180
        var l1 = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", "Item 1", 2m, 100m, DiscountType.Percentage, 10m);
        // Line 2: 1 x 120 = 120, fixed 20 line discount -> NetLineTotal = 100
        var l2 = SalesInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-2", "Item 2", 1m, 120m, DiscountType.FixedAmount, 20m);

        // NetSubtotal = 280; Invoice 10% discount = 28; FinalTotal = 252
        var invoice = SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            Guid.NewGuid(),
            SaleType.Cash,
            BaseDate,
            DiscountType.Percentage,
            10m,
            BaseTimestamp,
            ActingUserId,
            [l1, l2]);

        Assert.Equal(320m, invoice.Subtotal);
        Assert.Equal(40m, invoice.LineDiscountTotal);
        Assert.Equal(28m, invoice.InvoiceDiscountAmount);
        Assert.Equal(68m, invoice.DiscountAmount);
        Assert.Equal(252m, invoice.FinalTotal);

        // Effective line 1 = 180 - 18 = 162 -> 1 of 2 units returns 81 (never gross 100 or line-net 90)
        Assert.Equal(162m, invoice.GetEffectiveNetLineTotal(l1.Id));
        Assert.Equal(81m, invoice.CalculateReturnAmountForLine(l1.Id, 1m, 0m, 0m));
        Assert.Equal(81m, invoice.CalculateReturnAmountForLine(l1.Id, 1m, 1m, 81m));
        // Effective line 2 = 100 - 10 = 90
        Assert.Equal(90m, invoice.GetEffectiveNetLineTotal(l2.Id));
    }

    [Fact]
    public void UpdateDraftRejectsDuplicateSkusWalkInCreditAndApprovedMutations()
    {
        var invoiceId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var line = SalesInvoiceLine.Create(invoiceId, productId, variantId, "SKU-1", "Coat", 1m, 500m);

        var invoice = SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            customerId,
            SaleType.Credit,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [line]);

        // Duplicate SKU on UpdateDraft is rejected without merging.
        var dup1 = SalesInvoiceLine.Create(invoiceId, productId, variantId, "SKU-1", "Coat", 1m, 500m);
        var dup2 = SalesInvoiceLine.Create(invoiceId, productId, variantId, "SKU-1", "Coat", 2m, 500m);
        var dupEx = Assert.Throws<InvalidOperationException>(() => invoice.UpdateDraft(
            customerId, SaleType.Credit, BaseDate, DiscountType.None, 0m, BaseTimestamp.AddMinutes(5), ActingUserId, [dup1, dup2]));
        Assert.Equal("This item has already been added to the invoice.", dupEx.Message);

        // Switching Credit invoice to Walk-in is rejected.
        Assert.Throws<InvalidOperationException>(() => invoice.UpdateDraft(
            customerId: null, SaleType.Credit, BaseDate, DiscountType.None, 0m, BaseTimestamp.AddMinutes(5), ActingUserId, [line]));

        invoice.Approve(BaseTimestamp.AddMinutes(10), ActingUserId, paymentAmountAtApproval: 0m);
        Assert.Throws<InvalidOperationException>(() => invoice.UpdateDraft(
            customerId, SaleType.Credit, BaseDate, DiscountType.None, 0m, BaseTimestamp.AddMinutes(15), ActingUserId, [line]));
    }

    [Fact]
    public void SalesPaymentRejectsEmptyAndMismatchedMethodLines()
    {
        var paymentId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => SalesPayment.Create(
            paymentId,
            SalesPayment.GeneratePaymentNumber(paymentId, BaseTimestamp),
            invoiceId,
            Guid.NewGuid(),
            BaseDate,
            BaseTimestamp,
            ActingUserId,
            []));

        var foreignLine = SalesPaymentMethodLine.Create(Guid.NewGuid(), SalesPaymentMethod.Cash, 100m);
        Assert.Throws<InvalidOperationException>(() => SalesPayment.Create(
            paymentId,
            SalesPayment.GeneratePaymentNumber(paymentId, BaseTimestamp),
            invoiceId,
            Guid.NewGuid(),
            BaseDate,
            BaseTimestamp,
            ActingUserId,
            [foreignLine]));
    }

    [Fact]
    public void SalesReturnValidatesSettlementCapAndExchangeLinkingRules()
    {
        var returnId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var customerId = Guid.NewGuid();
        var line = SalesReturnLine.Create(returnId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 100m);

        // Combined settlement > total return amount rejected.
        Assert.Throws<InvalidOperationException>(() => SalesReturn.CreateDraft(
            returnId,
            SalesReturn.GenerateReturnNumber(returnId, BaseTimestamp),
            invoiceId,
            customerId,
            BaseDate,
            SalesReturnType.RefundOnly,
            "Defect",
            BaseTimestamp,
            ActingUserId,
            [line],
            cashRefundAmount: 60m,
            customerCreditAmount: 30m,
            balanceReductionAmount: 20m));

        // Non-exchange return cannot be linked to a replacement invoice.
        var refundOnly = SalesReturn.CreateDraft(
            returnId,
            SalesReturn.GenerateReturnNumber(returnId, BaseTimestamp),
            invoiceId,
            customerId,
            BaseDate,
            SalesReturnType.RefundOnly,
            "Defect",
            BaseTimestamp,
            ActingUserId,
            [line],
            cashRefundAmount: 100m);
        Assert.Throws<InvalidOperationException>(() => refundOnly.LinkExchangeSalesInvoice(Guid.NewGuid()));

        // Exchange return cannot be linked to a second different replacement invoice.
        var exchangeId = Guid.NewGuid();
        var exchangeLine = SalesReturnLine.Create(exchangeId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-2", 1m, 100m);
        var exchange = SalesReturn.CreateDraft(
            exchangeId,
            SalesReturn.GenerateReturnNumber(exchangeId, BaseTimestamp),
            invoiceId,
            customerId,
            BaseDate,
            SalesReturnType.Exchange,
            "Size",
            BaseTimestamp,
            ActingUserId,
            [exchangeLine],
            cashRefundAmount: 50m);
        var firstReplacement = Guid.NewGuid();
        exchange.LinkExchangeSalesInvoice(firstReplacement);
        exchange.LinkExchangeSalesInvoice(firstReplacement); // idempotent same ID
        Assert.Throws<InvalidOperationException>(() => exchange.LinkExchangeSalesInvoice(Guid.NewGuid()));
    }

    [Fact]
    public void ExchangeOffsetAccountingHandlesHigherLowerAndEqualReplacements()
    {
        var customerId = Guid.NewGuid();
        var origReturnId = Guid.NewGuid();

        // 1. Higher-priced replacement: 500 EGP return, 700 EGP replacement, 200 EGP paid.
        var higherId = Guid.NewGuid();
        var higherLine = SalesInvoiceLine.Create(higherId, Guid.NewGuid(), Guid.NewGuid(), "SKU-H", "Jacket", 1m, 700m);
        var higherInv = SalesInvoice.CreateDraft(
            higherId,
            SalesInvoice.GenerateInvoiceNumber(higherId, BaseTimestamp),
            customerId,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [higherLine],
            exchangeForReturnId: origReturnId);
        var higherOffset = Math.Min(500m, higherInv.FinalTotal);
        Assert.Equal(500m, higherOffset);
        var higherBal = higherInv.CalculateBalance(totalReturned: 0m, totalActivePaid: 200m, totalCashRefunded: 0m, exchangeOffsetApplied: higherOffset);
        Assert.Equal(200m, higherBal.NetPayable);
        Assert.Equal(0m, higherBal.RemainingBalance); // No duplicate payment possible!

        // 2. Lower-priced replacement: 500 EGP return, 350 EGP replacement, 150 EGP refunded/credited.
        var lowerId = Guid.NewGuid();
        var lowerLine = SalesInvoiceLine.Create(lowerId, Guid.NewGuid(), Guid.NewGuid(), "SKU-L", "Shirt", 1m, 350m);
        var lowerInv = SalesInvoice.CreateDraft(
            lowerId,
            SalesInvoice.GenerateInvoiceNumber(lowerId, BaseTimestamp),
            customerId,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [lowerLine],
            exchangeForReturnId: origReturnId);
        var lowerOffset = Math.Min(500m, lowerInv.FinalTotal);
        Assert.Equal(350m, lowerOffset);
        var lowerBal = lowerInv.CalculateBalance(totalReturned: 0m, totalActivePaid: 0m, totalCashRefunded: 0m, exchangeOffsetApplied: lowerOffset);
        Assert.Equal(0m, lowerBal.NetPayable);
        Assert.Equal(0m, lowerBal.RemainingBalance);

        // 3. Equal-priced replacement: 500 EGP return, 500 EGP replacement.
        var equalId = Guid.NewGuid();
        var equalLine = SalesInvoiceLine.Create(equalId, Guid.NewGuid(), Guid.NewGuid(), "SKU-E", "Pants", 1m, 500m);
        var equalInv = SalesInvoice.CreateDraft(
            equalId,
            SalesInvoice.GenerateInvoiceNumber(equalId, BaseTimestamp),
            customerId,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [equalLine],
            exchangeForReturnId: origReturnId);
        var equalOffset = Math.Min(500m, equalInv.FinalTotal);
        Assert.Equal(500m, equalOffset);
        var equalBal = equalInv.CalculateBalance(totalReturned: 0m, totalActivePaid: 0m, totalCashRefunded: 0m, exchangeOffsetApplied: equalOffset);
        Assert.Equal(0m, equalBal.NetPayable);
        Assert.Equal(0m, equalBal.RemainingBalance);

        // Balance never goes negative even if caller over-supplies offset.
        var clamped = equalInv.CalculateBalance(totalReturned: 0m, totalActivePaid: 100m, totalCashRefunded: 0m, exchangeOffsetApplied: 500m);
        Assert.Equal(0m, clamped.RemainingBalance);
        Assert.Equal(0m, clamped.NetPayable);
    }

    [Fact]
    public void ExchangeOffsetStatementEntryTypeIsDistinctFromPaymentsAndCredit()
    {
        var values = Enum.GetValues<ClothingStoreERP.Application.Sales.CustomerStatementEntryType>();
        Assert.Contains(ClothingStoreERP.Application.Sales.CustomerStatementEntryType.ExchangeOffset, values);
        Assert.NotEqual(
            ClothingStoreERP.Application.Sales.CustomerStatementEntryType.CustomerPayment,
            ClothingStoreERP.Application.Sales.CustomerStatementEntryType.ExchangeOffset);
    }

    [Fact]
    public void GetEffectiveNetLineTotal_IsOrderIndependentAndNeverOverRefundsFinalTotal()
    {
        var productId = Guid.NewGuid();

        // Case 1: 3 x 100.00, invoice discount 10.00 (FinalTotal = 290.00) in shuffled line order.
        var inv1Id = Guid.NewGuid();
        var l1 = SalesInvoiceLine.Create(inv1Id, productId, Guid.NewGuid(), "S1", "P", 1m, 100m);
        var l2 = SalesInvoiceLine.Create(inv1Id, productId, Guid.NewGuid(), "S2", "P", 1m, 100m);
        var l3 = SalesInvoiceLine.Create(inv1Id, productId, Guid.NewGuid(), "S3", "P", 1m, 100m);
        var invA = SalesInvoice.CreateDraft(inv1Id, "SINV-A", null, SaleType.Cash, BaseDate, DiscountType.FixedAmount, 10m, BaseTimestamp, ActingUserId, [l1, l2, l3]);
        var invB = SalesInvoice.CreateDraft(inv1Id, "SINV-A", null, SaleType.Cash, BaseDate, DiscountType.FixedAmount, 10m, BaseTimestamp, ActingUserId, [l3, l1, l2]);
        Assert.Equal(invA.GetEffectiveNetLineTotal(l1.Id), invB.GetEffectiveNetLineTotal(l1.Id));
        Assert.Equal(invA.GetEffectiveNetLineTotal(l2.Id), invB.GetEffectiveNetLineTotal(l2.Id));
        Assert.Equal(invA.GetEffectiveNetLineTotal(l3.Id), invB.GetEffectiveNetLineTotal(l3.Id));
        Assert.Equal(290.00m, invA.GetEffectiveNetLineTotal(l1.Id) + invA.GetEffectiveNetLineTotal(l2.Id) + invA.GetEffectiveNetLineTotal(l3.Id));

        // Case 2: 5 x 0.01, invoice discount 0.02 (FinalTotal = 0.03) — previously refunded 0.04.
        var inv2Id = Guid.NewGuid();
        var pennyLines = Enumerable.Range(1, 5)
            .Select(i => SalesInvoiceLine.Create(inv2Id, productId, Guid.NewGuid(), $"S{i}", "P", 1m, 0.01m))
            .ToList();
        var inv2 = SalesInvoice.CreateDraft(inv2Id, "SINV-2", null, SaleType.Cash, BaseDate, DiscountType.FixedAmount, 0.02m, BaseTimestamp, ActingUserId, pennyLines);
        Assert.Equal(0.03m, pennyLines.Sum(l => inv2.GetEffectiveNetLineTotal(l.Id)));

        // Case 3: 5 x 100.00 + 1 x 0.01, invoice discount 1.02 (FinalTotal = 498.99) — previously refunded 499.00.
        var inv3Id = Guid.NewGuid();
        var bagLines = Enumerable.Range(1, 5)
            .Select(i => SalesInvoiceLine.Create(inv3Id, productId, Guid.NewGuid(), $"I{i}", "Item", 1m, 100m))
            .ToList();
        bagLines.Add(SalesInvoiceLine.Create(inv3Id, productId, Guid.NewGuid(), "BAG", "Bag", 1m, 0.01m));
        var inv3 = SalesInvoice.CreateDraft(inv3Id, "SINV-3", null, SaleType.Cash, BaseDate, DiscountType.FixedAmount, 1.02m, BaseTimestamp, ActingUserId, bagLines);
        Assert.Equal(498.99m, bagLines.Sum(l => inv3.GetEffectiveNetLineTotal(l.Id)));
        Assert.All(bagLines, l => Assert.InRange(inv3.GetEffectiveNetLineTotal(l.Id), 0m, l.NetLineTotal));
    }
}
