using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Sales;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Accounting;

namespace ClothingStoreERP.UnitTests.Sales;

public sealed class SalesAccountingIntegrationTests
{
    private static readonly DateTimeOffset BaseUtc = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly BaseDate = new(2026, 12, 22);
    private const string AdminId = "admin-user-1";

    [Fact]
    public void PostingKeysAreDistinctAndLeaveRoomForReversalSuffix()
    {
        string[] keys =
        [
            SalesPostingKeys.InvoiceRevenue,
            SalesPostingKeys.InvoiceCogs,
            SalesPostingKeys.PaymentPost,
            SalesPostingKeys.SalesReturnRevenue,
            SalesPostingKeys.SalesReturnCogsReversal
        ];

        Assert.Equal(keys.Length, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.All(keys, key =>
        {
            Assert.False(string.IsNullOrWhiteSpace(key));
            Assert.True(key.Length <= JournalEntry.PostingKeyMaxLength - ":Reversal".Length,
                $"PostingKey '{key}' exceeds safe reversal length.");
        });
    }

    [Fact]
    public void ResolvePaymentMethodMappingKeyMapsAllApprovedMethods()
    {
        Assert.Equal(AccountingMappingKeys.CashOnHand, SalesPostingBuilder.ResolvePaymentMethodMappingKey(SalesPaymentMethod.Cash));
        Assert.Equal(AccountingMappingKeys.BankTransfer, SalesPostingBuilder.ResolvePaymentMethodMappingKey(SalesPaymentMethod.BankTransfer));
        Assert.Equal(AccountingMappingKeys.VodafoneCash, SalesPostingBuilder.ResolvePaymentMethodMappingKey(SalesPaymentMethod.VodafoneCash));
        Assert.Equal(AccountingMappingKeys.CustomerCreditLiability, SalesPostingBuilder.ResolvePaymentMethodMappingKey(SalesPaymentMethod.CustomerCredit));
    }

    [Fact]
    public void InvoiceRevenueAndCogsCombineDiscountsTo4120AndPassEngineValidation()
    {
        var customerId = Guid.NewGuid();
        var invoiceId = Guid.NewGuid();
        var line = SalesInvoiceLine.Create(
            invoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-SAL-1",
            "Jacket",
            quantity: 2m,
            unitPrice: 500m,
            lineDiscountType: DiscountType.FixedAmount,
            lineDiscountValue: 60m);
        line.RecordCogsAmount(550m);

        var invoice = SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseUtc),
            customerId,
            SaleType.Credit,
            BaseDate,
            DiscountType.FixedAmount,
            discountValue: 40m,
            BaseUtc,
            AdminId,
            [line]);

        var revReq = SalesPostingBuilder.BuildInvoiceRevenueRequest(invoice, BaseUtc, AdminId);
        Assert.NotNull(revReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(revReq!));
        Assert.Equal(SalesPostingKeys.SourceModule, revReq!.SourceModule);
        Assert.Equal(SalesPostingKeys.SalesInvoiceDocType, revReq.SourceDocumentType);
        Assert.Equal(SalesPostingKeys.InvoiceRevenue, revReq.PostingKey);
        Assert.Equal(900m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.AccountsReceivable).Debit);
        // UQ-02: Line (60) + Invoice (40) = 100 combined on SALES_DISCOUNTS (4120).
        Assert.Equal(100m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SalesDiscounts).Debit);
        Assert.Equal(1000m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SalesRevenue).Credit);
        Assert.All(revReq.Lines, l =>
        {
            Assert.Null(l.AccountId);
            Assert.NotNull(l.MappingKey);
            Assert.Equal(customerId, l.CustomerId);
        });

        var cogsReq = SalesPostingBuilder.BuildInvoiceCogsRequest(invoice, BaseUtc, AdminId);
        Assert.NotNull(cogsReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(cogsReq!));
        Assert.Equal(SalesPostingKeys.InvoiceCogs, cogsReq!.PostingKey);
        Assert.Equal(550m, cogsReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Cogs).Debit);
        Assert.Equal(550m, cogsReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Inventory).Credit);
    }

    [Fact]
    public void HundredPercentDiscountedInvoiceOmitsArLineAndStillGeneratesCogsEntry()
    {
        var invoiceId = Guid.NewGuid();
        var line = SalesInvoiceLine.Create(
            invoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-FREE-1",
            "Promo Shirt",
            quantity: 1m,
            unitPrice: 200m);
        line.RecordCogsAmount(85.50m);

        var invoice = SalesInvoice.CreateDraft(
            invoiceId,
            SalesInvoice.GenerateInvoiceNumber(invoiceId, BaseUtc),
            customerId: null,
            SaleType.Cash,
            BaseDate,
            DiscountType.Percentage,
            discountValue: 100m,
            BaseUtc,
            AdminId,
            [line]);

        Assert.Equal(0m, invoice.FinalTotal);

        var revReq = SalesPostingBuilder.BuildInvoiceRevenueRequest(invoice, BaseUtc, AdminId);
        Assert.NotNull(revReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(revReq!));
        Assert.DoesNotContain(revReq!.Lines, l => l.MappingKey == AccountingMappingKeys.AccountsReceivable);
        Assert.Equal(200m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SalesDiscounts).Debit);
        Assert.Equal(200m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SalesRevenue).Credit);

        var cogsReq = SalesPostingBuilder.BuildInvoiceCogsRequest(invoice, BaseUtc, AdminId);
        Assert.NotNull(cogsReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(cogsReq!));
        Assert.Equal(85.50m, cogsReq!.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Cogs).Debit);
        Assert.Equal(85.50m, cogsReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Inventory).Credit);
    }

    [Fact]
    public void ZeroTotalEntriesAreSkippedAndMissingCostSnapshotsBlock()
    {
        var zeroPriceInvoiceId = Guid.NewGuid();
        var zeroLine = SalesInvoiceLine.Create(
            zeroPriceInvoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-ZERO",
            "Sample",
            quantity: 1m,
            unitPrice: 0m);
        zeroLine.RecordCogsAmount(0m);
        var zeroInvoice = SalesInvoice.CreateDraft(
            zeroPriceInvoiceId,
            SalesInvoice.GenerateInvoiceNumber(zeroPriceInvoiceId, BaseUtc),
            customerId: null,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseUtc,
            AdminId,
            [zeroLine]);

        Assert.Null(SalesPostingBuilder.BuildInvoiceRevenueRequest(zeroInvoice, BaseUtc, AdminId));
        Assert.Null(SalesPostingBuilder.BuildInvoiceCogsRequest(zeroInvoice, BaseUtc, AdminId));

        var uncostedInvoiceId = Guid.NewGuid();
        var uncostedLine = SalesInvoiceLine.Create(
            uncostedInvoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-NOCOST",
            "Legacy",
            quantity: 1m,
            unitPrice: 100m);
        var uncostedInvoice = SalesInvoice.CreateDraft(
            uncostedInvoiceId,
            SalesInvoice.GenerateInvoiceNumber(uncostedInvoiceId, BaseUtc),
            customerId: null,
            SaleType.Cash,
            BaseDate,
            DiscountType.None,
            0m,
            BaseUtc,
            AdminId,
            [uncostedLine]);

        Assert.Throws<OriginalCostUnavailableException>(() =>
            SalesPostingBuilder.BuildInvoiceCogsRequest(uncostedInvoice, BaseUtc, AdminId));

        var uncostedReturnId = Guid.NewGuid();
        var uncostedRetLine = SalesReturnLine.Create(
            uncostedReturnId,
            uncostedLine.Id,
            uncostedLine.ProductId,
            uncostedLine.ProductVariantId,
            uncostedLine.SkuSnapshot,
            1m,
            100m);
        var uncostedReturn = SalesReturn.CreateDraft(
            uncostedReturnId,
            SalesReturn.GenerateReturnNumber(uncostedReturnId, BaseUtc),
            uncostedInvoiceId,
            customerId: null,
            BaseDate,
            SalesReturnType.RefundOnly,
            "Defect",
            BaseUtc,
            AdminId,
            [uncostedRetLine],
            cashRefundAmount: 100m);

        Assert.Throws<OriginalCostUnavailableException>(() =>
            SalesPostingBuilder.BuildSalesReturnCogsReversalRequest(uncostedReturn, BaseUtc, AdminId));
    }

    [Fact]
    public void SplitCustomerPaymentBuildsBalancedTenderLinesAndPreservesCustomerId()
    {
        var customerId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var payment = SalesPayment.Create(
            paymentId,
            SalesPayment.GeneratePaymentNumber(paymentId, BaseUtc),
            Guid.NewGuid(),
            customerId,
            BaseDate,
            BaseUtc,
            AdminId,
            [
                SalesPaymentMethodLine.Create(paymentId, SalesPaymentMethod.Cash, 400m),
                SalesPaymentMethodLine.Create(paymentId, SalesPaymentMethod.BankTransfer, 300m, "TRX-1"),
                SalesPaymentMethodLine.Create(paymentId, SalesPaymentMethod.VodafoneCash, 50m, "VF-9"),
                SalesPaymentMethodLine.Create(paymentId, SalesPaymentMethod.CustomerCredit, 150m)
            ]);

        var req = SalesPostingBuilder.BuildSalesPaymentRequest(payment, "SINV-20261222-TEST0001", BaseUtc, AdminId);
        Assert.NotNull(req);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(req!));
        Assert.Equal(400m, req!.Lines.Single(l => l.MappingKey == AccountingMappingKeys.CashOnHand).Debit);
        Assert.Equal(300m, req.Lines.Single(l => l.MappingKey == AccountingMappingKeys.BankTransfer).Debit);
        Assert.Equal(50m, req.Lines.Single(l => l.MappingKey == AccountingMappingKeys.VodafoneCash).Debit);
        Assert.Equal(150m, req.Lines.Single(l => l.MappingKey == AccountingMappingKeys.CustomerCreditLiability).Debit);
        Assert.Equal(900m, req.Lines.Single(l => l.MappingKey == AccountingMappingKeys.AccountsReceivable).Credit);
        Assert.All(req.Lines, l => Assert.Equal(customerId, l.CustomerId));
    }

    [Fact]
    public void SalesReturnCombinedAndWalkInSettlementsUse1110CashAndSavedReversedCogs()
    {
        // Registered combined RefundOnly: 200 AR + 250 Cash (1110) + 150 CustomerCredit (2120) = 600
        var customerId = Guid.NewGuid();
        var retId = Guid.NewGuid();
        var retLine = SalesReturnLine.Create(retId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-R1", 2m, 600m);
        retLine.RecordReversedCogsAmount(320.45m);

        var combinedReturn = SalesReturn.CreateDraft(
            retId,
            SalesReturn.GenerateReturnNumber(retId, BaseUtc),
            Guid.NewGuid(),
            customerId,
            BaseDate,
            SalesReturnType.RefundOnly,
            "Size mismatch",
            BaseUtc,
            AdminId,
            [retLine],
            cashRefundAmount: 250m,
            customerCreditAmount: 150m,
            balanceReductionAmount: 200m);

        var revReq = SalesPostingBuilder.BuildSalesReturnRevenueRequest(combinedReturn, 0m, null, BaseUtc, AdminId);
        Assert.NotNull(revReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(revReq!));
        Assert.Equal(600m, revReq!.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SalesReturns).Debit);
        Assert.Equal(200m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.AccountsReceivable).Credit);
        Assert.Equal(250m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.CashOnHand).Credit);
        Assert.Equal(150m, revReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.CustomerCreditLiability).Credit);

        var cogsReq = SalesPostingBuilder.BuildSalesReturnCogsReversalRequest(combinedReturn, BaseUtc, AdminId);
        Assert.NotNull(cogsReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(cogsReq!));
        Assert.Equal(320.45m, cogsReq!.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Inventory).Debit);
        Assert.Equal(320.45m, cogsReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Cogs).Credit);

        // Walk-in cash-only RefundOnly: CustomerId = null, zero CustomerCreditLiability line
        var walkInId = Guid.NewGuid();
        var walkInLine = SalesReturnLine.Create(walkInId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-W1", 1m, 300m);
        walkInLine.RecordReversedCogsAmount(0m);
        var walkInReturn = SalesReturn.CreateDraft(
            walkInId,
            SalesReturn.GenerateReturnNumber(walkInId, BaseUtc),
            Guid.NewGuid(),
            customerId: null,
            BaseDate,
            SalesReturnType.RefundOnly,
            "Changed mind",
            BaseUtc,
            AdminId,
            [walkInLine],
            cashRefundAmount: 300m);

        var walkInRev = SalesPostingBuilder.BuildSalesReturnRevenueRequest(walkInReturn, 0m, null, BaseUtc, AdminId);
        Assert.NotNull(walkInRev);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(walkInRev!));
        Assert.DoesNotContain(walkInRev!.Lines, l => l.MappingKey == AccountingMappingKeys.CustomerCreditLiability);
        Assert.Equal(300m, walkInRev.Lines.Single(l => l.MappingKey == AccountingMappingKeys.CashOnHand).Credit);
        Assert.All(walkInRev.Lines, l => Assert.Null(l.CustomerId));
        Assert.Null(SalesPostingBuilder.BuildSalesReturnCogsReversalRequest(walkInReturn, BaseUtc, AdminId));
    }

    [Theory]
    [InlineData(600, 400, 200, 0, 0)] // Cheaper exchange: 400 offset + 200 cash refund
    [InlineData(500, 500, 0, 0, 0)]   // Even exchange: 500 offset
    [InlineData(600, 800, 0, 0, 0)]   // More expensive exchange: 600 offset (200 paid separately)
    [InlineData(600, 300, 100, 100, 100)] // Combined exchange offset + AR reduction + cash + credit
    public void ExchangeReturnCreditsArWithBalanceReductionPlusExchangeOffset(
        decimal returnTotal,
        decimal replacementTotal,
        decimal cashRefund,
        decimal customerCredit,
        decimal balanceReduction)
    {
        var customerId = Guid.NewGuid();
        var retId = Guid.NewGuid();
        var retLine = SalesReturnLine.Create(retId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-EX", 1m, returnTotal);
        var exchangeReturn = SalesReturn.CreateDraft(
            retId,
            SalesReturn.GenerateReturnNumber(retId, BaseUtc),
            Guid.NewGuid(),
            customerId,
            BaseDate,
            SalesReturnType.Exchange,
            "Exchange size",
            BaseUtc,
            AdminId,
            [retLine],
            cashRefundAmount: cashRefund,
            customerCreditAmount: customerCredit,
            balanceReductionAmount: balanceReduction);

        var exchangeApplied = Math.Min(returnTotal, replacementTotal);
        var req = SalesPostingBuilder.BuildSalesReturnRevenueRequest(
            exchangeReturn,
            exchangeApplied,
            "SINV-20261222-REPL0001",
            BaseUtc,
            AdminId);

        Assert.NotNull(req);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(req!));
        Assert.Equal(returnTotal, req!.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SalesReturns).Debit);

        var arCredits = req.Lines
            .Where(l => l.MappingKey == AccountingMappingKeys.AccountsReceivable)
            .Sum(l => l.Credit);
        Assert.Equal(balanceReduction + exchangeApplied, arCredits);

        // Net AR on replacement invoice + exchange offset + difference payment = 0.00 when paid in full
        var differencePaid = Math.Max(0m, replacementTotal - returnTotal);
        var netReplacementAr = replacementTotal - exchangeApplied - differencePaid;
        Assert.Equal(0m, netReplacementAr);
    }

    [Fact]
    public void ExchangeSettlementMismatchThrowsInsteadOfBuildingUnbalancedEntry()
    {
        var retId = Guid.NewGuid();
        var retLine = SalesReturnLine.Create(retId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-BAD", 1m, 600m);
        var exchangeReturn = SalesReturn.CreateDraft(
            retId,
            SalesReturn.GenerateReturnNumber(retId, BaseUtc),
            Guid.NewGuid(),
            customerId: null,
            BaseDate,
            SalesReturnType.Exchange,
            "Bad offset",
            BaseUtc,
            AdminId,
            [retLine],
            cashRefundAmount: 0m);

        // Missing exchangeValueApplied (0 instead of 600) must throw.
        Assert.Throws<InvalidOperationException>(() =>
            SalesPostingBuilder.BuildSalesReturnRevenueRequest(exchangeReturn, 0m, null, BaseUtc, AdminId));
    }

    [Fact]
    public void ArReconciliationExchangeOffsetSubtractsOnlyBidirectionallyVerifiedPairs()
    {
        var inv1 = Guid.NewGuid();
        var ret1 = Guid.NewGuid();
        var inv2 = Guid.NewGuid();
        var ret2 = Guid.NewGuid();
        var mismatchedInv = Guid.NewGuid();
        var mismatchedRet = Guid.NewGuid();
        var otherInv = Guid.NewGuid();

        var totalOffset = AccountingStore.ComputeVerifiedExchangeOffsetTotal(
            [
                (inv1, ret1, 400m),          // cheaper: min(600, 400) = 400
                (inv2, ret2, 800m),          // more expensive: min(600, 800) = 600
                (mismatchedInv, mismatchedRet, 500m) // one-sided link: ignored!
            ],
            [
                (ret1, inv1, 600m),
                (ret2, inv2, 600m),
                (mismatchedRet, otherInv, 500m)
            ]);

        Assert.Equal(1000m, totalOffset);

        // Full-history AR formula check:
        // Original inv1 = 600 (paid 600) -> AR 0
        // Replacement inv1 (400) + cash refund 200 (offset 400) -> GL AR = 400 - 400 = 0
        // Replacement inv2 (800) + diff payment 200 (offset 600) -> GL AR = 800 - 600 - 200 = 0
        var invTotal = 600m + 400m + 800m;
        var payTotal = 600m + 200m;
        var retBalanceReduction = 0m;
        var subBal = invTotal - payTotal - retBalanceReduction - totalOffset;
        Assert.Equal(0m, subBal);
    }
}
