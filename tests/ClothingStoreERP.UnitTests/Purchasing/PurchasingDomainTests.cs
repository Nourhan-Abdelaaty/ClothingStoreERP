using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.UnitTests.Purchasing;

public sealed class PurchasingDomainTests
{
    private static readonly DateTimeOffset BaseTimestamp =
        new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly BaseDate = new(2026, 12, 20);
    private const string ActingUserId = "user-admin-001";

    // --- T-01: StockMovement Purchasing Extensions ---

    [Fact]
    public void StockMovement_CreatePurchaseReceipt_SetsApprovedDefaultsAndReference()
    {
        var invoiceId = Guid.NewGuid();
        var warehouseId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        var movement = StockMovement.CreatePurchaseReceipt(
            warehouseId,
            productId,
            variantId,
            " SKU-100 ",
            quantity: 5.250m,
            balanceAfter: 15.250m,
            purchaseInvoiceId: invoiceId,
            occurredAtUtc: BaseTimestamp,
            performedByUserId: ActingUserId);

        Assert.Equal(StockMovementType.PurchaseReceipt, movement.MovementType);
        Assert.Equal(StockMovementDirection.Increase, movement.Direction);
        Assert.Equal(StockMovementSource.PurchaseInvoice, movement.SourceType);
        Assert.Equal(invoiceId, movement.PurchaseInvoiceId);
        Assert.Null(movement.PurchaseReturnId);
        Assert.Null(movement.OpeningBalanceBatchId);
        Assert.Null(movement.StocktakeSessionId);
        Assert.Equal("SKU-100", movement.SkuSnapshot);
        Assert.Equal(5.250m, movement.SignedQuantityDelta);
        Assert.Equal(StockMovement.DefaultPurchaseReceiptReason, movement.Reason);
    }

    [Fact]
    public void StockMovement_CreatePurchaseReturn_SetsApprovedDefaultsAndReference()
    {
        var returnId = Guid.NewGuid();
        var movement = StockMovement.CreatePurchaseReturn(
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-200",
            quantity: 2.500m,
            balanceAfter: 7.500m,
            purchaseReturnId: returnId,
            occurredAtUtc: BaseTimestamp,
            performedByUserId: ActingUserId,
            reason: "Defective batch");

        Assert.Equal(StockMovementType.PurchaseReturn, movement.MovementType);
        Assert.Equal(StockMovementDirection.Decrease, movement.Direction);
        Assert.Equal(StockMovementSource.PurchaseReturn, movement.SourceType);
        Assert.Equal(returnId, movement.PurchaseReturnId);
        Assert.Null(movement.PurchaseInvoiceId);
        Assert.Equal(-2.500m, movement.SignedQuantityDelta);
        Assert.Equal("Defective batch", movement.Reason);
    }

    [Fact]
    public void StockMovement_PurchasingFactories_RejectEmptySourceIds()
    {
        Assert.Throws<ArgumentException>(() => StockMovement.CreatePurchaseReceipt(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 1m, Guid.Empty, BaseTimestamp, ActingUserId));

        Assert.Throws<ArgumentException>(() => StockMovement.CreatePurchaseReturn(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 0m, Guid.Empty, BaseTimestamp, ActingUserId));
    }

    // --- T-02: Enums, MoneyValidation, Supplier ---

    [Fact]
    public void PurchasingEnums_ExposeApprovedValuesOnly()
    {
        Assert.Equal([PurchaseInvoiceStatus.Draft, PurchaseInvoiceStatus.Approved, PurchaseInvoiceStatus.Cancelled], Enum.GetValues<PurchaseInvoiceStatus>());
        Assert.Equal([DiscountType.None, DiscountType.FixedAmount, DiscountType.Percentage], Enum.GetValues<DiscountType>());
        Assert.Equal([PaymentMethod.Cash, PaymentMethod.BankTransfer, PaymentMethod.VodafoneCash], Enum.GetValues<PaymentMethod>());
        Assert.Equal([SupplierPaymentStatus.Active, SupplierPaymentStatus.Voided], Enum.GetValues<SupplierPaymentStatus>());
        Assert.Equal([PurchaseReturnStatus.Draft, PurchaseReturnStatus.Approved, PurchaseReturnStatus.Cancelled], Enum.GetValues<PurchaseReturnStatus>());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("10")]
    [InlineData("10.5")]
    [InlineData("123.45")]
    public void MoneyValidation_AcceptsValidDecimal18Scale2(string raw)
    {
        var amount = decimal.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(MoneyValidation.HasValidScale(amount));
        MoneyValidation.EnsureNonNegative(amount, "amount");
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1.234")]
    public void MoneyValidation_RejectsInvalidNonNegativeValues(string raw)
    {
        var amount = decimal.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
        Assert.ThrowsAny<ArgumentException>(() => MoneyValidation.EnsureNonNegative(amount, "amount"));
    }

    [Fact]
    public void MoneyValidation_Round2_UsesAwayFromZero()
    {
        Assert.Equal(1.01m, MoneyValidation.Round2(1.005m));
        Assert.Equal(2.35m, MoneyValidation.Round2(2.345m));
    }

    [Fact]
    public void Supplier_TrimsOuterWhitespaceAndPreservesInternalSpaces()
    {
        var supplier = Supplier.Create(
            "  Al  Nour Textiles  ",
            BaseTimestamp,
            ActingUserId,
            phone: " 01000000000 ",
            email: " info@example.com ",
            address: " Cairo ",
            notes: " Cotton vendor ");

        Assert.True(supplier.IsActive);
        Assert.Equal("Al  Nour Textiles", supplier.Name);
        Assert.Equal("AL  NOUR TEXTILES", supplier.GetNameComparisonKey());
        Assert.Equal("01000000000", supplier.Phone);
        Assert.Equal("info@example.com", supplier.Email);
        Assert.Equal("Cairo", supplier.Address);
        Assert.Equal("Cotton vendor", supplier.Notes);
    }

    [Fact]
    public void Supplier_DeactivateAndActivate_ToggleStatusWithoutHardDelete()
    {
        var supplier = Supplier.Create("Delta Apparel", BaseTimestamp, ActingUserId);
        supplier.Deactivate(BaseTimestamp.AddMinutes(5), ActingUserId);
        Assert.False(supplier.IsActive);
        Assert.NotNull(supplier.UpdatedAtUtc);

        supplier.Activate(BaseTimestamp.AddMinutes(10), ActingUserId);
        Assert.True(supplier.IsActive);
    }

    [Fact]
    public void Supplier_RejectsBlankName()
    {
        Assert.ThrowsAny<ArgumentException>(() => Supplier.Create("   ", BaseTimestamp, ActingUserId));
    }

    // --- T-03: PurchaseInvoice & PurchaseInvoiceLine ---

    [Fact]
    public void PurchaseInvoice_LineTotal_ExcludesRejectedQuantities()
    {
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(
            invoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-A",
            quantity: 10m,
            acceptedQuantity: 7.500m,
            rejectedQuantity: 2.500m,
            unitPurchasePrice: 100.00m,
            rejectionReason: "Stained");

        var invoice = PurchaseInvoice.CreateDraft(
            invoiceId,
            PurchaseInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            Guid.NewGuid(),
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [line]);

        Assert.Equal(750.00m, line.LineTotal);
        Assert.Equal(750.00m, invoice.Subtotal);
        Assert.Equal(0m, invoice.DiscountAmount);
        Assert.Equal(750.00m, invoice.FinalTotal);
        Assert.Null(invoice.SupplierInvoiceNumber);
        Assert.Null(invoice.GetSupplierInvoiceNumberComparisonKey());
        Assert.StartsWith($"PINV-{BaseTimestamp:yyyyMMdd}-", invoice.InvoiceNumber);
    }

    [Fact]
    public void PurchaseInvoiceLine_RejectsBreakdownMismatchAndMissingRejectionReason()
    {
        Assert.Throws<ArgumentException>(() => PurchaseInvoiceLine.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-A", 10m, 7m, 2m, 50m, "Damaged"));

        Assert.Throws<ArgumentException>(() => PurchaseInvoiceLine.Create(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-A", 10m, 8m, 2m, 50m, rejectionReason: null));
    }

    [Fact]
    public void PurchaseInvoice_OptionalSupplierInvoiceNumber_TrimsAndNormalizes()
    {
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-A", 1m, 1m, 0m, 200m);

        var invoice = PurchaseInvoice.CreateDraft(
            invoiceId,
            PurchaseInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            Guid.NewGuid(),
            BaseDate,
            DiscountType.None,
            0m,
            BaseTimestamp,
            ActingUserId,
            [line],
            supplierInvoiceNumber: "  sup-inv-001  ");

        Assert.Equal("sup-inv-001", invoice.SupplierInvoiceNumber);
        Assert.Equal("SUP-INV-001", invoice.GetSupplierInvoiceNumberComparisonKey());
    }

    [Fact]
    public void PurchaseInvoice_Discounts_ValidateBoundsAndCalculateTotals()
    {
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-A", 10m, 10m, 0m, 100m);

        var pctInvoice = PurchaseInvoice.CreateDraft(
            invoiceId,
            PurchaseInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            Guid.NewGuid(),
            BaseDate,
            DiscountType.Percentage,
            12.5m,
            BaseTimestamp,
            ActingUserId,
            [line]);

        Assert.Equal(1000m, pctInvoice.Subtotal);
        Assert.Equal(125m, pctInvoice.DiscountAmount);
        Assert.Equal(875m, pctInvoice.FinalTotal);

        var fixedInvoiceId = Guid.NewGuid();
        var fixedLine = PurchaseInvoiceLine.Create(fixedInvoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-B", 2m, 2m, 0m, 250m);
        var fixedInvoice = PurchaseInvoice.CreateDraft(
            fixedInvoiceId,
            PurchaseInvoice.GenerateInvoiceNumber(fixedInvoiceId, BaseTimestamp),
            Guid.NewGuid(),
            BaseDate,
            DiscountType.FixedAmount,
            500m,
            BaseTimestamp,
            ActingUserId,
            [fixedLine]);

        Assert.Equal(0m, fixedInvoice.FinalTotal);

        Assert.Throws<ArgumentOutOfRangeException>(() => PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-X", Guid.NewGuid(), BaseDate, DiscountType.Percentage, 100.01m, BaseTimestamp, ActingUserId, [line]));

        Assert.Throws<ArgumentOutOfRangeException>(() => PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-Y", Guid.NewGuid(), BaseDate, DiscountType.FixedAmount, 1000.01m, BaseTimestamp, ActingUserId, [line]));
    }

    [Fact]
    public void PurchaseInvoice_RejectsEmptyOrDuplicateVariantLines()
    {
        var invoiceId = Guid.NewGuid();
        var variantId = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-1", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, []));

        var l1 = PurchaseInvoiceLine.Create(invoiceId, Guid.NewGuid(), variantId, "SKU-1", 1m, 1m, 0m, 10m);
        var l2 = PurchaseInvoiceLine.Create(invoiceId, Guid.NewGuid(), variantId, "SKU-1", 2m, 2m, 0m, 10m);

        Assert.Throws<InvalidOperationException>(() => PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-2", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [l1, l2]));
    }

    [Fact]
    public void PurchaseInvoice_Lifecycle_ApprovedAndCancelledAreImmutable()
    {
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 1m, 0m, 100m);
        var invoice = PurchaseInvoice.CreateDraft(
            invoiceId, PurchaseInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp), Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line]);

        invoice.Approve(BaseTimestamp.AddMinutes(5), ActingUserId);
        Assert.Equal(PurchaseInvoiceStatus.Approved, invoice.Status);
        Assert.Throws<InvalidOperationException>(() => invoice.Approve(BaseTimestamp.AddMinutes(6), ActingUserId));
        Assert.Throws<InvalidOperationException>(() => invoice.Cancel(BaseTimestamp.AddMinutes(6), ActingUserId));
        Assert.Throws<InvalidOperationException>(() => invoice.UpdateDraft(
            Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp.AddMinutes(6), ActingUserId, [line]));
    }

    [Fact]
    public void PurchaseInvoice_CalculateBalance_ComputesRemainingAndCreditDueInformational()
    {
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 10m, 10m, 0m, 100m);
        var invoice = PurchaseInvoice.CreateDraft(
            invoiceId, PurchaseInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp), Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line]);

        // Unpaid, return reduces outstanding balance
        var afterReturnOnly = invoice.CalculateBalance(totalReturned: 300m, totalPaid: 0m);
        Assert.Equal(700m, afterReturnOnly.NetPayable);
        Assert.Equal(700m, afterReturnOnly.RemainingBalance);
        Assert.Equal(0m, afterReturnOnly.CreditDueInformational);

        // Fully paid (1000) then return (250) => informational credit due 250
        var afterFullPayAndReturn = invoice.CalculateBalance(totalReturned: 250m, totalPaid: 1000m);
        Assert.Equal(750m, afterFullPayAndReturn.NetPayable);
        Assert.Equal(0m, afterFullPayAndReturn.RemainingBalance);
        Assert.Equal(250m, afterFullPayAndReturn.CreditDueInformational);

        // Partially paid (800) then return (300) => combined 1100 > 1000 => credit due 100
        var afterPartialPayAndReturn = invoice.CalculateBalance(totalReturned: 300m, totalPaid: 800m);
        Assert.Equal(700m, afterPartialPayAndReturn.NetPayable);
        Assert.Equal(0m, afterPartialPayAndReturn.RemainingBalance);
        Assert.Equal(100m, afterPartialPayAndReturn.CreditDueInformational);
    }

    [Fact]
    public void PurchaseInvoice_InitialPayment_ValidatesBoundsAndMethod()
    {
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 5m, 5m, 0m, 100m);

        var zero = PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-Z", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: 0m, initialPaymentMethod: PaymentMethod.Cash);
        Assert.Equal(0m, zero.InitialPaidAmount);
        Assert.Null(zero.InitialPaymentMethod);

        var partial = PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-P", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: 200m, initialPaymentMethod: PaymentMethod.VodafoneCash);
        Assert.Equal(200m, partial.InitialPaidAmount);
        Assert.Equal(PaymentMethod.VodafoneCash, partial.InitialPaymentMethod);

        Assert.Throws<ArgumentOutOfRangeException>(() => PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-N", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: -1m, initialPaymentMethod: PaymentMethod.Cash));

        Assert.Throws<ArgumentOutOfRangeException>(() => PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-E", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: 500.01m, initialPaymentMethod: PaymentMethod.Cash));

        Assert.Throws<ArgumentException>(() => PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-M", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: 100m, initialPaymentMethod: null));

        // Reference number trimmed (internal whitespace preserved) for BankTransfer / VodafoneCash
        var withRef = PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-R", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: 150m, initialPaymentMethod: PaymentMethod.BankTransfer,
            initialPaymentReferenceNumber: "  TXN  2026-01  ");
        Assert.Equal("TXN  2026-01", withRef.InitialPaymentReferenceNumber);

        // Cash never retains a reference number
        var cashRef = PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-C", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: 150m, initialPaymentMethod: PaymentMethod.Cash,
            initialPaymentReferenceNumber: "SHOULD-CLEAR");
        Assert.Null(cashRef.InitialPaymentReferenceNumber);

        // Zero paid amount never retains a reference number
        var zeroRef = PurchaseInvoice.CreateDraft(
            invoiceId, "PINV-Z2", Guid.NewGuid(), BaseDate, DiscountType.None, 0m, BaseTimestamp, ActingUserId, [line],
            initialPaidAmount: 0m, initialPaymentMethod: PaymentMethod.VodafoneCash,
            initialPaymentReferenceNumber: "SHOULD-CLEAR");
        Assert.Null(zeroRef.InitialPaymentReferenceNumber);
    }

    // --- T-04: SupplierPayment ---

    [Fact]
    public void SupplierPayment_CreateAndVoid_PreservesRecordAndRequiresReason()
    {
        var paymentId = Guid.NewGuid();
        var payment = SupplierPayment.Create(
            paymentId,
            SupplierPayment.GeneratePaymentNumber(paymentId, BaseTimestamp),
            Guid.NewGuid(),
            Guid.NewGuid(),
            amount: 250.50m,
            paymentDate: BaseDate,
            paymentMethod: PaymentMethod.VodafoneCash,
            createdAtUtc: BaseTimestamp,
            createdByUserId: ActingUserId,
            referenceNumber: " VF-123 ",
            notes: " Partial ");

        Assert.StartsWith($"PAY-{BaseTimestamp:yyyyMMdd}-", payment.PaymentNumber);
        Assert.Equal("EGP", payment.Currency);
        Assert.Equal(SupplierPaymentStatus.Active, payment.Status);
        Assert.Equal("VF-123", payment.ReferenceNumber);

        Assert.ThrowsAny<ArgumentException>(() => payment.Void("   ", BaseTimestamp.AddMinutes(1), ActingUserId));

        payment.Void("Entered wrong amount", BaseTimestamp.AddMinutes(2), ActingUserId);
        Assert.Equal(SupplierPaymentStatus.Voided, payment.Status);
        Assert.Equal("Entered wrong amount", payment.VoidReason);
        Assert.Equal(250.50m, payment.Amount);

        Assert.Throws<InvalidOperationException>(() => payment.Void("Second void", BaseTimestamp.AddMinutes(3), ActingUserId));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-10")]
    [InlineData("10.123")]
    public void SupplierPayment_RejectsInvalidAmount(string raw)
    {
        var amount = decimal.Parse(raw, System.Globalization.CultureInfo.InvariantCulture);
        Assert.ThrowsAny<ArgumentException>(() => SupplierPayment.Create(
            Guid.NewGuid(), "PAY-1", Guid.NewGuid(), Guid.NewGuid(), amount, BaseDate, PaymentMethod.Cash, BaseTimestamp, ActingUserId));
    }

    // --- T-05: PurchaseReturn & PurchaseReturnLine ---

    [Fact]
    public void PurchaseReturn_CalculatesReturnAmountAndEnforcesLifecycle()
    {
        var returnId = Guid.NewGuid();
        var line = PurchaseReturnLine.Create(
            returnId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-R1",
            returnQuantity: 2.500m,
            originalInvoiceLineUnitPurchasePrice: 120.00m);

        var purchaseReturn = PurchaseReturn.CreateDraft(
            returnId,
            PurchaseReturn.GenerateReturnNumber(returnId, BaseTimestamp),
            Guid.NewGuid(),
            Guid.NewGuid(),
            BaseDate,
            "Wrong size",
            BaseTimestamp,
            ActingUserId,
            [line]);

        Assert.StartsWith($"PRET-{BaseTimestamp:yyyyMMdd}-", purchaseReturn.ReturnNumber);
        Assert.Equal(300.00m, line.ReturnAmount);
        Assert.Equal(300.00m, purchaseReturn.TotalReturnAmount);
        Assert.Equal(PurchaseReturnStatus.Draft, purchaseReturn.Status);

        purchaseReturn.Approve(BaseTimestamp.AddMinutes(5), ActingUserId);
        Assert.Equal(PurchaseReturnStatus.Approved, purchaseReturn.Status);
        Assert.Throws<InvalidOperationException>(() => purchaseReturn.Cancel(BaseTimestamp.AddMinutes(6), ActingUserId));
        Assert.Throws<InvalidOperationException>(() => purchaseReturn.UpdateDraft(
            BaseDate, "Changed", BaseTimestamp.AddMinutes(6), ActingUserId, [line]));
    }

    [Fact]
    public void PurchaseReturn_RejectsDuplicateInvoiceLinesAndMissingReason()
    {
        var returnId = Guid.NewGuid();
        var invoiceLineId = Guid.NewGuid();
        var l1 = PurchaseReturnLine.Create(returnId, invoiceLineId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 50m);
        var l2 = PurchaseReturnLine.Create(returnId, invoiceLineId, Guid.NewGuid(), Guid.NewGuid(), "SKU-1", 1m, 50m);

        Assert.Throws<InvalidOperationException>(() => PurchaseReturn.CreateDraft(
            returnId, "PRET-1", Guid.NewGuid(), Guid.NewGuid(), BaseDate, "Reason", BaseTimestamp, ActingUserId, [l1, l2]));

        Assert.ThrowsAny<ArgumentException>(() => PurchaseReturn.CreateDraft(
            returnId, "PRET-2", Guid.NewGuid(), Guid.NewGuid(), BaseDate, "   ", BaseTimestamp, ActingUserId, [l1]));
    }

    [Fact]
    public void SupplierPayment_Create_ClearsReferenceNumberForCash_AndKeepsForNonCash()
    {
        var invoiceId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();

        var cashPayment = SupplierPayment.Create(
            Guid.NewGuid(),
            "PAY-1",
            invoiceId,
            supplierId,
            100m,
            BaseDate,
            PaymentMethod.Cash,
            BaseTimestamp,
            ActingUserId,
            referenceNumber: "STALE-REF-123");

        Assert.Null(cashPayment.ReferenceNumber);

        var bankPayment = SupplierPayment.Create(
            Guid.NewGuid(),
            "PAY-2",
            invoiceId,
            supplierId,
            100m,
            BaseDate,
            PaymentMethod.BankTransfer,
            BaseTimestamp,
            ActingUserId,
            referenceNumber: "  TRX-900  ");

        Assert.Equal("TRX-900", bankPayment.ReferenceNumber);
    }

    [Fact]
    public void SupplierRefund_Void_RejectsEmptyOrWhitespaceReason()
    {
        var refund = SupplierRefund.Create(
            Guid.NewGuid(),
            "SREF-1",
            Guid.NewGuid(),
            120m,
            BaseDate,
            PaymentMethod.Cash,
            BaseTimestamp,
            ActingUserId);

        Assert.ThrowsAny<ArgumentException>(() => refund.Void("   ", BaseTimestamp.AddMinutes(5), ActingUserId));
        Assert.Equal(SupplierRefundStatus.Active, refund.Status);
    }
}
