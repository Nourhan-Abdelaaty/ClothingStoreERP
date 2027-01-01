using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Application.Purchasing;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Infrastructure.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ClothingStoreERP.UnitTests.Purchasing;

public sealed class PurchasingAccountingIntegrationTests
{
    private static readonly DateTimeOffset BaseTimestamp = new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly BaseDate = new(2026, 12, 22);
    private const string AdminUserId = "user-admin-001";

    private static ApplicationDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly_NeverConnected;Trusted_Connection=True;")
            .Options;
        return new ApplicationDbContext(options);
    }

    private static PurchaseInvoice CreateSampleInvoice(
        decimal qty = 10m,
        decimal unitPrice = 100m,
        DiscountType discountType = DiscountType.FixedAmount,
        decimal discountValue = 100m,
        decimal initialPaid = 0m,
        PaymentMethod? initialMethod = null)
    {
        var invoiceId = Guid.NewGuid();
        var line = PurchaseInvoiceLine.Create(
            invoiceId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "SKU-001",
            quantity: qty,
            acceptedQuantity: qty,
            rejectedQuantity: 0m,
            unitPurchasePrice: unitPrice);

        return PurchaseInvoice.CreateDraft(
            invoiceId,
            PurchaseInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp),
            Guid.NewGuid(),
            BaseDate,
            discountType,
            discountValue,
            BaseTimestamp,
            AdminUserId,
            [line],
            initialPaidAmount: initialPaid,
            initialPaymentMethod: initialMethod);
    }

    [Fact]
    public void PostingKeysFitMaxLengthWithReversalSuffix()
    {
        var keys = new[]
        {
            PurchasingPostingKeys.InvoiceApproval,
            PurchasingPostingKeys.DiscountAllocation,
            PurchasingPostingKeys.PaymentPost,
            PurchasingPostingKeys.ReturnApproval,
            PurchasingPostingKeys.ReturnDiscountAllocationReversal,
            PurchasingPostingKeys.CreditSettlement,
            PurchasingPostingKeys.SupplierRefund
        };

        Assert.All(keys, key =>
        {
            Assert.False(string.IsNullOrWhiteSpace(key));
            Assert.True(key.Length + ":Reversal".Length <= JournalEntry.PostingKeyMaxLength);
        });
    }

    [Fact]
    public void InvoiceApprovalGeneratesBalancedRecognitionAndImmediateAllocationAndSeparateInitialPayment()
    {
        var invoice = CreateSampleInvoice(qty: 10m, unitPrice: 100m, DiscountType.FixedAmount, 100m, initialPaid: 400m, PaymentMethod.BankTransfer);
        invoice.Approve(BaseTimestamp, AdminUserId);

        // Stage 1: Recognition JE (Dr Inventory 1000 / Cr AP 900 / Cr PurchaseDiscounts 100)
        var recReq = PurchasingPostingBuilder.BuildInvoiceRecognitionRequest(invoice, BaseTimestamp, AdminUserId)!;
        Assert.NotNull(recReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(recReq));
        Assert.Equal(PurchasingPostingKeys.InvoiceApproval, recReq.PostingKey);
        Assert.Equal(DiscountPostingRole.Recognition, recReq.DiscountPostingRole);
        Assert.Equal(1000m, recReq.Lines.Sum(l => l.Debit));
        Assert.Equal(1000m, recReq.Lines.Sum(l => l.Credit));
        Assert.Contains(recReq.Lines, l => l.MappingKey == AccountingMappingKeys.Inventory && l.Debit == 1000m);
        Assert.Contains(recReq.Lines, l => l.MappingKey == AccountingMappingKeys.AccountsPayable && l.Credit == 900m);
        Assert.Contains(recReq.Lines, l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts && l.Credit == 100m);

        // Stage 2: Immediate 100% Allocation JE (Dr PurchaseDiscounts 100 / Cr Inventory 100)
        var recJeId = Guid.NewGuid();
        var allocReq = PurchasingPostingBuilder.BuildImmediateDiscountAllocationRequest(invoice, recJeId, BaseTimestamp, AdminUserId);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(allocReq));
        Assert.Equal(invoice.Id, allocReq.SourceDocumentId);
        Assert.Equal(PurchasingPostingKeys.DiscountAllocation, allocReq.PostingKey);
        Assert.NotEqual(recReq.PostingKey, allocReq.PostingKey);
        Assert.Equal(DiscountPostingRole.Allocation, allocReq.DiscountPostingRole);
        Assert.Equal(recJeId, allocReq.ReferenceJournalEntryId);
        Assert.Equal(100m, allocReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts).Debit);
        Assert.Equal(100m, allocReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Inventory).Credit);

        // Separate Initial Payment JE (Dr AP 400 / Cr BankTransfer 400)
        var payment = SupplierPayment.Create(
            Guid.NewGuid(),
            SupplierPayment.GeneratePaymentNumber(Guid.NewGuid(), BaseTimestamp),
            invoice.Id,
            invoice.SupplierId,
            400m,
            invoice.InvoiceDate,
            PaymentMethod.BankTransfer,
            BaseTimestamp,
            AdminUserId,
            referenceNumber: "BNK-100");
        var payReq = PurchasingPostingBuilder.BuildSupplierPaymentRequest(payment, invoice.InvoiceNumber, BaseTimestamp, AdminUserId);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(payReq));
        Assert.Equal(PurchasingPostingKeys.SupplierPaymentDocType, payReq.SourceDocumentType);
        Assert.Equal(payment.Id, payReq.SourceDocumentId);
        Assert.Equal(PurchasingPostingKeys.PaymentPost, payReq.PostingKey);
        Assert.Equal(400m, payReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.AccountsPayable).Debit);
        Assert.Equal(400m, payReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.BankTransfer).Credit);
    }

    [Fact]
    public void PurchaseReturnProratesDiscountAcrossPartialAndMultipleReturnsWithFinalResidualAbsorption()
    {
        // 3 units x 333.33 = 999.99 gross; 100.00 invoice discount -> 899.99 net
        var invoiceId = Guid.NewGuid();
        var invLine = PurchaseInvoiceLine.Create(
            invoiceId, Guid.NewGuid(), Guid.NewGuid(), "SKU-R1",
            quantity: 3m, acceptedQuantity: 3m, rejectedQuantity: 0m, unitPurchasePrice: 333.33m);
        var invoice = PurchaseInvoice.CreateDraft(
            invoiceId, PurchaseInvoice.GenerateInvoiceNumber(invoiceId, BaseTimestamp), Guid.NewGuid(),
            BaseDate, DiscountType.FixedAmount, 100m, BaseTimestamp, AdminUserId, [invLine]);
        invoice.Approve(BaseTimestamp, AdminUserId);

        // Return 1st unit (partial)
        var ret1Id = Guid.NewGuid();
        var ret1 = PurchaseReturn.CreateDraft(
            ret1Id, PurchaseReturn.GenerateReturnNumber(ret1Id, BaseTimestamp), invoiceId, invoice.SupplierId,
            BaseDate, "Defective 1", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.Create(ret1Id, invLine.Id, invLine.ProductId, invLine.ProductVariantId, "SKU-R1", 1m, 333.33m)]);
        ret1.ApplyPerLineDiscountProration(
            new Dictionary<Guid, decimal> { [invLine.Id] = invoice.DiscountAmount },
            new Dictionary<Guid, decimal> { [invLine.Id] = 3m },
            new Dictionary<Guid, decimal>(),
            new Dictionary<Guid, decimal>());
        Assert.Equal(333.33m, ret1.Lines.Single().GrossReturnAmount);
        Assert.Equal(33.33m, ret1.Lines.Single().ProratedDiscountAmount);
        Assert.Equal(300.00m, ret1.Lines.Single().ReturnAmount);

        // Return 2nd unit (partial)
        var ret2Id = Guid.NewGuid();
        var ret2 = PurchaseReturn.CreateDraft(
            ret2Id, PurchaseReturn.GenerateReturnNumber(ret2Id, BaseTimestamp), invoiceId, invoice.SupplierId,
            BaseDate, "Defective 2", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.Create(ret2Id, invLine.Id, invLine.ProductId, invLine.ProductVariantId, "SKU-R1", 1m, 333.33m)]);
        ret2.ApplyPerLineDiscountProration(
            new Dictionary<Guid, decimal> { [invLine.Id] = invoice.DiscountAmount },
            new Dictionary<Guid, decimal> { [invLine.Id] = 3m },
            new Dictionary<Guid, decimal> { [invLine.Id] = 1m },
            new Dictionary<Guid, decimal> { [invLine.Id] = 33.33m });
        Assert.Equal(33.33m, ret2.Lines.Single().ProratedDiscountAmount);
        Assert.Equal(300.00m, ret2.Lines.Single().ReturnAmount);

        // Return 3rd unit (FINAL — absorbs 0.01 residual -> 33.34 discount reversed!)
        var ret3Id = Guid.NewGuid();
        var ret3 = PurchaseReturn.CreateDraft(
            ret3Id, PurchaseReturn.GenerateReturnNumber(ret3Id, BaseTimestamp), invoiceId, invoice.SupplierId,
            BaseDate, "Defective 3", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.Create(ret3Id, invLine.Id, invLine.ProductId, invLine.ProductVariantId, "SKU-R1", 1m, 333.33m)]);
        ret3.ApplyPerLineDiscountProration(
            new Dictionary<Guid, decimal> { [invLine.Id] = invoice.DiscountAmount },
            new Dictionary<Guid, decimal> { [invLine.Id] = 3m },
            new Dictionary<Guid, decimal> { [invLine.Id] = 2m },
            new Dictionary<Guid, decimal> { [invLine.Id] = 66.66m });
        Assert.Equal(33.34m, ret3.Lines.Single().ProratedDiscountAmount);
        Assert.Equal(299.99m, ret3.Lines.Single().ReturnAmount);

        // Exact cumulative equality (zero residual penny drift!).
        Assert.Equal(invoice.DiscountAmount, ret1.TotalProratedDiscountAmount + ret2.TotalProratedDiscountAmount + ret3.TotalProratedDiscountAmount);
        Assert.Equal(invoice.FinalTotal, ret1.TotalReturnAmount + ret2.TotalReturnAmount + ret3.TotalReturnAmount);
    }

    [Fact]
    public void PurchaseReturnGeneratesJeAAndJeBWithZeroPpvAndSupportsSupplierCreditSplit()
    {
        // Return 2 units of 100.00 gross with 20.00 prorated discount -> 180.00 net (100 AP + 80 SupplierCredit)
        var retId = Guid.NewGuid();
        var invId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var invLineId = Guid.NewGuid();
        var ret = PurchaseReturn.CreateDraft(
            retId, PurchaseReturn.GenerateReturnNumber(retId, BaseTimestamp), invId, supplierId,
            BaseDate, "Damaged goods", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.CreateWithDiscount(retId, invLineId, Guid.NewGuid(), Guid.NewGuid(), "SKU-X", 2m, 100m, proratedDiscountAmount: 20m)]);

        var recJeId = Guid.NewGuid();
        var allocJeId = Guid.NewGuid();

        // JE A: Dr AP 100 + Dr SupplierCredit 80 + Dr PurchaseDiscounts 20 / Cr Inventory 200
        var jeA = PurchasingPostingBuilder.BuildReturnApprovalRequest(
            ret, payableReductionAmount: 100m, supplierCreditAmount: 80m, proratedDiscountAmount: 20m,
            grossReturnAmount: 200m, recJeId, BaseTimestamp, AdminUserId)!;
        Assert.NotNull(jeA);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(jeA));
        Assert.Equal(PurchasingPostingKeys.ReturnApproval, jeA.PostingKey);
        Assert.Equal(DiscountPostingRole.Reversal, jeA.DiscountPostingRole);
        Assert.Equal(recJeId, jeA.ReferenceJournalEntryId);
        Assert.Equal(200m, jeA.Lines.Sum(l => l.Debit));
        Assert.Equal(200m, jeA.Lines.Sum(l => l.Credit));
        Assert.DoesNotContain(jeA.Lines, l => l.MappingKey == AccountingMappingKeys.CashOnHand);

        // JE B: Dr Inventory 20 / Cr PurchaseDiscounts 20
        var jeB = PurchasingPostingBuilder.BuildReturnDiscountAllocationReversalRequest(
            ret, proratedDiscountAmount: 20m, allocJeId, BaseTimestamp, AdminUserId);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(jeB));
        Assert.Equal(ret.Id, jeB.SourceDocumentId);
        Assert.Equal(PurchasingPostingKeys.ReturnDiscountAllocationReversal, jeB.PostingKey);
        Assert.NotEqual(jeA.PostingKey, jeB.PostingKey);
        Assert.Equal(DiscountPostingRole.Allocation, jeB.DiscountPostingRole);
        Assert.Equal(allocJeId, jeB.ReferenceJournalEntryId);

        // Net effect: 5110 clearing = +20 - 20 = 0.00; Inventory net credit = 200 - 20 = 180.00; PPV = 0.00.
        var disc5110Net = jeA.Lines.Concat(jeB.Lines)
            .Where(l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts)
            .Sum(l => l.Debit - l.Credit);
        var inv1130NetCredit = jeA.Lines.Concat(jeB.Lines)
            .Where(l => l.MappingKey == AccountingMappingKeys.Inventory)
            .Sum(l => l.Credit - l.Debit);
        Assert.Equal(0m, disc5110Net);
        Assert.Equal(180m, inv1130NetCredit);
    }

    [Fact]
    public void SupplierCreditSettlementAndRefundProduceDistinctBalancedEntries()
    {
        var supplierId = Guid.NewGuid();
        var invId = Guid.NewGuid();

        var creditIssued = SupplierCreditEntry.CreateReturnCredit(supplierId, 500m, Guid.NewGuid(), BaseTimestamp, AdminUserId);
        var settlement = SupplierCreditEntry.CreateInvoiceSettlement(supplierId, 200m, invId, BaseTimestamp, AdminUserId);
        var refundId = Guid.NewGuid();
        var refund = SupplierRefund.Create(
            refundId, SupplierRefund.GenerateRefundNumber(refundId, BaseTimestamp),
            supplierId, 300m, BaseDate, PaymentMethod.VodafoneCash, BaseTimestamp, AdminUserId,
            referenceNumber: "VF-900");
        var payout = SupplierCreditEntry.CreateRefundPayout(supplierId, 300m, refundId, BaseTimestamp, AdminUserId);

        // Ledger balance = +500 - 200 - 300 = 0.00
        Assert.Equal(0m, creditIssued.SignedAmount + settlement.SignedAmount + payout.SignedAmount);

        var settleReq = PurchasingPostingBuilder.BuildSupplierCreditSettlementRequest(settlement, "PINV-2", BaseDate, BaseTimestamp, AdminUserId);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(settleReq));
        Assert.Equal(200m, settleReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.AccountsPayable).Debit);
        Assert.Equal(200m, settleReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SupplierCreditReceivable).Credit);

        var refundReq = PurchasingPostingBuilder.BuildSupplierRefundRequest(refund, BaseTimestamp, AdminUserId);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(refundReq));
        Assert.Equal(300m, refundReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.VodafoneCash).Debit);
        Assert.Equal(300m, refundReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.SupplierCreditReceivable).Credit);

        // Cash refund clears ReferenceNumber per convention.
        var cashRefund = SupplierRefund.Create(
            Guid.NewGuid(), "SREF-20261222-ABCDEF01", supplierId, 50m, BaseDate,
            PaymentMethod.Cash, BaseTimestamp, AdminUserId, referenceNumber: "SHOULD-CLEAR");
        Assert.Null(cashRefund.ReferenceNumber);
    }

    [Fact]
    public void SupplierCreditEntryAndRefundPersistenceModelAndImmutabilityGuardAreConfigured()
    {
        using var context = CreateDbContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        var creditType = model.FindEntityType(typeof(SupplierCreditEntry))!;
        Assert.Equal(PurchasingModelConstants.SupplierCreditEntriesTable, creditType.GetTableName());
        Assert.All(creditType.GetForeignKeys(), fk => Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior));
        Assert.Contains(creditType.GetIndexes(), i => i.GetDatabaseName() == PurchasingModelConstants.SupplierCreditEntryReturnTypeUniqueIndex && i.IsUnique);
        Assert.Contains(creditType.GetIndexes(), i => i.GetDatabaseName() == PurchasingModelConstants.SupplierCreditEntryRefundTypeUniqueIndex && i.IsUnique);

        var refundType = model.FindEntityType(typeof(SupplierRefund))!;
        Assert.Equal(PurchasingModelConstants.SupplierRefundsTable, refundType.GetTableName());
        Assert.True(refundType.FindProperty("RowVersion")!.IsConcurrencyToken);
        Assert.Contains(refundType.GetIndexes(), i => i.GetDatabaseName() == PurchasingModelConstants.SupplierRefundNumberUniqueIndex && i.IsUnique);

        var retLineType = model.FindEntityType(typeof(PurchaseReturnLine))!;
        Assert.Equal(18, retLineType.FindProperty(nameof(PurchaseReturnLine.GrossReturnAmount))!.GetPrecision());
        Assert.Equal(2, retLineType.FindProperty(nameof(PurchaseReturnLine.GrossReturnAmount))!.GetScale());
        Assert.Equal(18, retLineType.FindProperty(nameof(PurchaseReturnLine.ProratedDiscountAmount))!.GetPrecision());
        Assert.Equal(2, retLineType.FindProperty(nameof(PurchaseReturnLine.ProratedDiscountAmount))!.GetScale());

        // Immutability guard blocks update/delete on SupplierCreditEntry.
        var entry = SupplierCreditEntry.CreateReturnCredit(Guid.NewGuid(), 100m, Guid.NewGuid(), BaseTimestamp, AdminUserId);
        context.SupplierCreditEntries.Add(entry);
        context.GuardSupplierCreditEntryImmutability();

        context.Entry(entry).State = EntityState.Modified;
        Assert.Throws<InvalidOperationException>(() => context.GuardSupplierCreditEntryImmutability());
        context.Entry(entry).State = EntityState.Deleted;
        Assert.Throws<InvalidOperationException>(() => context.GuardSupplierCreditEntryImmutability());
    }

    [Fact]
    public void PurchaseReturnDiscountProrationBlocksInvalidBasisAndHandlesZeroDiscount()
    {
        var retId = Guid.NewGuid();
        var invId = Guid.NewGuid();
        var supplierId = Guid.NewGuid();
        var invLineId = Guid.NewGuid();

        var retWithInvalidBasis = PurchaseReturn.CreateDraft(
            retId, PurchaseReturn.GenerateReturnNumber(retId, BaseTimestamp), invId, supplierId,
            BaseDate, "Invalid basis", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.Create(retId, invLineId, Guid.NewGuid(), Guid.NewGuid(), "SKU-INV", 1m, 100m)]);

        // Previously reversed discount exceeding received discount share must throw.
        Assert.Throws<InvalidOperationException>(() =>
            retWithInvalidBasis.ApplyPerLineDiscountProration(
                new Dictionary<Guid, decimal> { [invLineId] = 10m },
                new Dictionary<Guid, decimal> { [invLineId] = 1m },
                new Dictionary<Guid, decimal>(),
                new Dictionary<Guid, decimal> { [invLineId] = 15m }));

        // Zero-discount invoice sets ProratedDiscountAmount = 0 and ReturnAmount = GrossReturnAmount.
        retWithInvalidBasis.ApplyPerLineDiscountProration(
            new Dictionary<Guid, decimal> { [invLineId] = 0m },
            new Dictionary<Guid, decimal> { [invLineId] = 1m },
            new Dictionary<Guid, decimal>(),
            new Dictionary<Guid, decimal>());
        Assert.Equal(100m, retWithInvalidBasis.Lines.Single().GrossReturnAmount);
        Assert.Equal(0m, retWithInvalidBasis.Lines.Single().ProratedDiscountAmount);
        Assert.Equal(100m, retWithInvalidBasis.Lines.Single().ReturnAmount);
    }

    [Fact]
    public void DistinctPostingKeysPreventIntraDocumentCollisionsAndPreserveDiscountRoles()
    {
        var invoice = CreateSampleInvoice(qty: 10m, unitPrice: 100m, DiscountType.FixedAmount, 100m);
        invoice.Approve(BaseTimestamp, AdminUserId);

        var rec = PurchasingPostingBuilder.BuildInvoiceRecognitionRequest(invoice, BaseTimestamp, AdminUserId)!;
        Assert.NotNull(rec);
        var alloc = PurchasingPostingBuilder.BuildImmediateDiscountAllocationRequest(invoice, Guid.NewGuid(), BaseTimestamp, AdminUserId);

        // Same SourceDocumentId, distinct PostingKeys, distinct DiscountPostingRoles.
        Assert.Equal(rec.SourceDocumentId, alloc.SourceDocumentId);
        Assert.Equal(rec.SourceDocumentType, alloc.SourceDocumentType);
        Assert.NotEqual(rec.PostingKey, alloc.PostingKey);
        Assert.Equal(DiscountPostingRole.Recognition, rec.DiscountPostingRole);
        Assert.Equal(DiscountPostingRole.Allocation, alloc.DiscountPostingRole);

        // Zero-discount invoice has DiscountPostingRole.None.
        var noDiscInvoice = CreateSampleInvoice(qty: 5m, unitPrice: 100m, DiscountType.None, 0m);
        noDiscInvoice.Approve(BaseTimestamp, AdminUserId);
        var noDiscRec = PurchasingPostingBuilder.BuildInvoiceRecognitionRequest(noDiscInvoice, BaseTimestamp, AdminUserId)!;
        Assert.NotNull(noDiscRec);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(noDiscRec));
        Assert.Equal(DiscountPostingRole.None, noDiscRec.DiscountPostingRole);
        Assert.DoesNotContain(noDiscRec.Lines, l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts);

        // Purchase return JE A and JE B share SourceDocumentId with distinct PostingKeys and roles.
        var retId = Guid.NewGuid();
        var ret = PurchaseReturn.CreateDraft(
            retId, PurchaseReturn.GenerateReturnNumber(retId, BaseTimestamp), invoice.Id, invoice.SupplierId,
            BaseDate, "Partial return", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.CreateWithDiscount(retId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-001", 2m, 100m, 20m)]);
        var jeA = PurchasingPostingBuilder.BuildReturnApprovalRequest(ret, 180m, 0m, 20m, 200m, Guid.NewGuid(), BaseTimestamp, AdminUserId)!;
        Assert.NotNull(jeA);
        var jeB = PurchasingPostingBuilder.BuildReturnDiscountAllocationReversalRequest(ret, 20m, Guid.NewGuid(), BaseTimestamp, AdminUserId);
        Assert.Equal(jeA.SourceDocumentId, jeB.SourceDocumentId);
        Assert.Equal(jeA.SourceDocumentType, jeB.SourceDocumentType);
        Assert.NotEqual(jeA.PostingKey, jeB.PostingKey);
        Assert.Equal(DiscountPostingRole.Reversal, jeA.DiscountPostingRole);
        Assert.Equal(DiscountPostingRole.Allocation, jeB.DiscountPostingRole);
    }

    [Fact]
    public void MixedCostReturnUsesOriginalInvoiceNetCostNotPooledMwac()
    {
        // ACC-OQ-09 example:
        // Existing stock: 10 x 80 = 800; New invoice: 10 x 100 gross less 100 discount = 900 net (90/unit).
        // Return 2 units from the new invoice -> valuation = 2 x 90 = 180 (NOT 2 x 85 pooled MWAC = 170).
        var invoice = CreateSampleInvoice(qty: 10m, unitPrice: 100m, DiscountType.FixedAmount, 100m);
        invoice.Approve(BaseTimestamp, AdminUserId);
        var origLine = invoice.Lines.Single();

        var retId = Guid.NewGuid();
        var ret = PurchaseReturn.CreateDraft(
            retId, PurchaseReturn.GenerateReturnNumber(retId, BaseTimestamp), invoice.Id, invoice.SupplierId,
            BaseDate, "Mixed-cost return", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.Create(retId, origLine.Id, origLine.ProductId, origLine.ProductVariantId, origLine.SkuSnapshot, 2m, origLine.UnitPurchasePrice)]);
        ret.ApplyPerLineDiscountProration(
            new Dictionary<Guid, decimal> { [origLine.Id] = invoice.DiscountAmount },
            new Dictionary<Guid, decimal> { [origLine.Id] = 10m },
            new Dictionary<Guid, decimal>(),
            new Dictionary<Guid, decimal>());

        Assert.Equal(200m, ret.GrossTotalReturnAmount);
        Assert.Equal(20m, ret.TotalProratedDiscountAmount);
        Assert.Equal(180m, ret.TotalReturnAmount);

        var jeA = PurchasingPostingBuilder.BuildReturnApprovalRequest(ret, 180m, 0m, 20m, 200m, Guid.NewGuid(), BaseTimestamp, AdminUserId)!;
        Assert.NotNull(jeA);
        var jeB = PurchasingPostingBuilder.BuildReturnDiscountAllocationReversalRequest(ret, 20m, Guid.NewGuid(), BaseTimestamp, AdminUserId);
        var netInventoryCredit = jeA.Lines.Concat(jeB.Lines)
            .Where(l => l.MappingKey == AccountingMappingKeys.Inventory)
            .Sum(l => l.Credit - l.Debit);
        Assert.Equal(180m, netInventoryCredit);
        Assert.Equal(180m, jeA.Lines.Single(l => l.MappingKey == AccountingMappingKeys.AccountsPayable).Debit);
    }

    [Fact]
    public async Task SupplierCreditSettlementAndRefundUseCasesValidateInputs()
    {
        var store = new NoOpPurchasingStore();
        var useCases = new PurchasingUseCases(store, TimeProvider.System);

        var badSettlement = await useCases.SettleSupplierCreditAsync(
            new SettleSupplierCreditInput(Guid.Empty, -10m, default, null),
            performedByUserId: "",
            CancellationToken.None);
        Assert.Equal(PurchasingOutcome.ValidationFailed, badSettlement.Outcome);
        Assert.NotNull(badSettlement.Errors);
        Assert.Contains(badSettlement.Errors!, e => e.Code == "InvoiceIdRequired");
        Assert.Contains(badSettlement.Errors!, e => e.Code == "InvalidPaymentAmount");
        Assert.Contains(badSettlement.Errors!, e => e.Code == "SettlementDateRequired");
        Assert.Contains(badSettlement.Errors!, e => e.Code == "UserRequired");

        var badRefund = await useCases.RecordSupplierRefundAsync(
            new RecordSupplierRefundInput(Guid.Empty, 0m, default, (PaymentMethod)999, Guid.Empty, "REF", null),
            performedByUserId: "",
            CancellationToken.None);
        Assert.Equal(PurchasingOutcome.ValidationFailed, badRefund.Outcome);
        Assert.NotNull(badRefund.Errors);
        Assert.Contains(badRefund.Errors!, e => e.Code == "SupplierIdRequired");
        Assert.Contains(badRefund.Errors!, e => e.Code == "InvalidReturnId");
        Assert.Contains(badRefund.Errors!, e => e.Code == "InvalidRefundAmount");
        Assert.Contains(badRefund.Errors!, e => e.Code == "RefundDateRequired");
        Assert.Contains(badRefund.Errors!, e => e.Code == "InvalidPaymentMethod");
        Assert.Contains(badRefund.Errors!, e => e.Code == "UserRequired");

        // Valid Cash refund normalizes ReferenceNumber to null before calling store.
        var okCashRefund = await useCases.RecordSupplierRefundAsync(
            new RecordSupplierRefundInput(Guid.NewGuid(), 150m, BaseDate, PaymentMethod.Cash, null, "SHOULD-CLEAR", "Cash back"),
            performedByUserId: AdminUserId,
            CancellationToken.None);
        Assert.Equal(PurchasingOutcome.Succeeded, okCashRefund.Outcome);
        Assert.Null(store.LastRefundInput!.ReferenceNumber);
    }

    [Fact]
    public void FullyDiscountedAndZeroSubtotalPurchaseInvoicesAndZeroReturnsHandleZeroValuesSafely()
    {
        // 100%-discounted invoice: Subtotal 500, Discount 500, FinalTotal 0 -> omits AP line, balanced Stage 1 + Stage 2.
        var fullDiscInvoice = CreateSampleInvoice(qty: 5m, unitPrice: 100m, DiscountType.Percentage, 100m);
        fullDiscInvoice.Approve(BaseTimestamp, AdminUserId);
        Assert.Equal(500m, fullDiscInvoice.Subtotal);
        Assert.Equal(500m, fullDiscInvoice.DiscountAmount);
        Assert.Equal(0m, fullDiscInvoice.FinalTotal);

        var recReq = PurchasingPostingBuilder.BuildInvoiceRecognitionRequest(fullDiscInvoice, BaseTimestamp, AdminUserId)!;
        Assert.NotNull(recReq);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(recReq));
        Assert.DoesNotContain(recReq.Lines, l => l.MappingKey == AccountingMappingKeys.AccountsPayable);
        Assert.Equal(500m, recReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Inventory).Debit);
        Assert.Equal(500m, recReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts).Credit);
        Assert.Equal(DiscountPostingRole.Recognition, recReq.DiscountPostingRole);

        var allocReq = PurchasingPostingBuilder.BuildImmediateDiscountAllocationRequest(fullDiscInvoice, Guid.NewGuid(), BaseTimestamp, AdminUserId);
        Assert.Null(AccountingPostingEngine.ValidatePostingRequest(allocReq));
        Assert.Equal(500m, allocReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts).Debit);
        Assert.Equal(500m, allocReq.Lines.Single(l => l.MappingKey == AccountingMappingKeys.Inventory).Credit);
        Assert.Equal(0m, recReq.Lines.Concat(allocReq.Lines).Where(l => l.MappingKey == AccountingMappingKeys.PurchaseDiscounts).Sum(l => l.Debit - l.Credit));
        Assert.Equal(0m, recReq.Lines.Concat(allocReq.Lines).Where(l => l.MappingKey == AccountingMappingKeys.Inventory).Sum(l => l.Debit - l.Credit));

        // Rejected-only invoice: Subtotal 0, Discount 0, FinalTotal 0 -> returns null (skip zero-total JE).
        var rejectedOnlyId = Guid.NewGuid();
        var rejectedLine = PurchaseInvoiceLine.Create(
            rejectedOnlyId, Guid.NewGuid(), Guid.NewGuid(), "SKU-REJ",
            quantity: 3m, acceptedQuantity: 0m, rejectedQuantity: 3m, unitPurchasePrice: 100m,
            rejectionReason: "Damaged on arrival");
        var rejectedInvoice = PurchaseInvoice.CreateDraft(
            rejectedOnlyId, PurchaseInvoice.GenerateInvoiceNumber(rejectedOnlyId, BaseTimestamp), Guid.NewGuid(),
            BaseDate, DiscountType.None, 0m, BaseTimestamp, AdminUserId, [rejectedLine]);
        rejectedInvoice.Approve(BaseTimestamp, AdminUserId);
        Assert.Equal(0m, rejectedInvoice.Subtotal);
        Assert.Null(PurchasingPostingBuilder.BuildInvoiceRecognitionRequest(rejectedInvoice, BaseTimestamp, AdminUserId));

        // Zero-gross return: returns null (skip zero-total JE).
        var zeroRetId = Guid.NewGuid();
        var zeroRet = PurchaseReturn.CreateDraft(
            zeroRetId, PurchaseReturn.GenerateReturnNumber(zeroRetId, BaseTimestamp), fullDiscInvoice.Id, fullDiscInvoice.SupplierId,
            BaseDate, "Free replacement", BaseTimestamp, AdminUserId,
            [PurchaseReturnLine.Create(zeroRetId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "SKU-ZERO", 1m, 0m)]);
        Assert.Null(PurchasingPostingBuilder.BuildReturnApprovalRequest(zeroRet, 0m, 0m, 0m, 0m, null, BaseTimestamp, AdminUserId));
    }

    [Fact]
    public void IntBug01_EffectiveReturnedPayableReduction_AlignsInvoiceBalanceWithGlAfterPaymentVoidAndCreditSettlement()
    {
        // Reported sequence:
        // 1. Invoice FinalTotal = 900.00 (400 paid + 180 return + 320 paid => 0 remaining).
        // 2. Second return 450.00 creates ReturnOverpaymentCredit = 450.00 (total returned = 630.00).
        // 3. Void initial 400.00 payment => total active paid = 320.00.
        var invoice = CreateSampleInvoice(qty: 10m, unitPrice: 100m, DiscountType.FixedAmount, 100m);
        invoice.Approve(BaseTimestamp, AdminUserId);
        Assert.Equal(900m, invoice.FinalTotal);

        var totalApprovedReturned = 180m + 450m;
        var returnOverpaymentCreditsIssued = 450m;
        var effectiveReturned = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore
            .ComputeEffectiveReturnedPayableReduction(totalApprovedReturned, returnOverpaymentCreditsIssued);
        Assert.Equal(180m, effectiveReturned);

        // Before void: 900 - 180 - 720 = 0.00 remaining; 0.00 informational credit (credit already recorded).
        var beforeVoid = invoice.CalculateBalance(effectiveReturned, totalPaid: 400m + 320m);
        Assert.Equal(720m, beforeVoid.NetPayable);
        Assert.Equal(0m, beforeVoid.RemainingBalance);
        Assert.Equal(0m, beforeVoid.CreditDueInformational);

        // After voiding 400.00 payment: 900 - 180 - 320 = 400.00 remaining (matches GL 2110 & Reconciliation).
        var afterVoid = invoice.CalculateBalance(effectiveReturned, totalPaid: 320m);
        Assert.Equal(720m, afterVoid.NetPayable);
        Assert.Equal(400m, afterVoid.RemainingBalance);
        Assert.Equal(0m, afterVoid.CreditDueInformational);

        // After repaying 400.00 (or settling 400.00 with supplier credit): 0.00 remaining, zero double-counting.
        var afterRepayOrSettle = invoice.CalculateBalance(effectiveReturned, totalPaid: 320m + 400m);
        Assert.Equal(0m, afterRepayOrSettle.RemainingBalance);
        Assert.Equal(0m, afterRepayOrSettle.CreditDueInformational);

        // Guard: if credits ever exceed approved returns (defensive clamp), never produce negative effective returned.
        Assert.Equal(0m, ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore
            .ComputeEffectiveReturnedPayableReduction(100m, 150m));
    }

    [Fact]
    public void SearchInvoicesSummaryBalance_OrdinaryPaymentsOnly_MatchesDetailAndPayableSummary()
    {
        var invoice = CreateSampleInvoice(qty: 10m, unitPrice: 100m, DiscountType.None, 0m);
        invoice.Approve(BaseTimestamp, AdminUserId);

        // Partial ordinary payment (400 / 1000)
        var partialSummary = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.ComputeInvoiceSummaryBalance(
            invoice.FinalTotal, totalReturned: 0m, totalPaid: 400m, totalCreditSettled: 0m, returnOverpaymentCreditsIssued: 0m);
        var partialDetail = invoice.CalculateBalance(totalReturned: 0m, totalPaid: 400m);
        Assert.Equal(partialDetail.NetPayable, partialSummary.NetPayable);
        Assert.Equal(partialDetail.RemainingBalance, partialSummary.RemainingBalance);
        Assert.Equal(partialDetail.CreditDueInformational, partialSummary.CreditDueInformational);
        Assert.Equal(600m, partialSummary.RemainingBalance);
        Assert.Equal(0m, partialSummary.CreditDueInformational);
        Assert.Equal(InvoicePaymentState.PartiallyPaid, partialSummary.PaymentState);

        // Full ordinary payment (1000 / 1000)
        var fullSummary = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.ComputeInvoiceSummaryBalance(
            invoice.FinalTotal, totalReturned: 0m, totalPaid: 1000m, totalCreditSettled: 0m, returnOverpaymentCreditsIssued: 0m);
        var fullDetail = invoice.CalculateBalance(totalReturned: 0m, totalPaid: 1000m);
        Assert.Equal(fullDetail.RemainingBalance, fullSummary.RemainingBalance);
        Assert.Equal(0m, fullSummary.RemainingBalance);
        Assert.Equal(InvoicePaymentState.Paid, fullSummary.PaymentState);
    }

    [Fact]
    public void SearchInvoicesSummaryBalance_PartialAndFullSupplierCreditSettlement_MatchesDetailAndPayableSummary()
    {
        var invoice = CreateSampleInvoice(qty: 10m, unitPrice: 100m, DiscountType.None, 0m);
        invoice.Approve(BaseTimestamp, AdminUserId);

        // Partial supplier credit settlement with zero cash payment (300 / 1000) -> PartiallyPaid
        var partial = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.ComputeInvoiceSummaryBalance(
            invoice.FinalTotal, totalReturned: 0m, totalPaid: 0m, totalCreditSettled: 300m, returnOverpaymentCreditsIssued: 0m);
        var partialDetail = invoice.CalculateBalance(totalReturned: 0m, totalPaid: 300m);
        Assert.Equal(partialDetail.NetPayable, partial.NetPayable);
        Assert.Equal(partialDetail.RemainingBalance, partial.RemainingBalance);
        Assert.Equal(partialDetail.CreditDueInformational, partial.CreditDueInformational);
        Assert.Equal(700m, partial.RemainingBalance);
        Assert.Equal(0m, partial.CreditDueInformational);
        Assert.Equal(InvoicePaymentState.PartiallyPaid, partial.PaymentState);

        // Full settlement via ordinary payment (400) + credit settlement (600) -> Paid
        var full = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.ComputeInvoiceSummaryBalance(
            invoice.FinalTotal, totalReturned: 0m, totalPaid: 400m, totalCreditSettled: 600m, returnOverpaymentCreditsIssued: 0m);
        var fullDetail = invoice.CalculateBalance(totalReturned: 0m, totalPaid: 400m + 600m);
        Assert.Equal(fullDetail.RemainingBalance, full.RemainingBalance);
        Assert.Equal(0m, full.RemainingBalance);
        Assert.Equal(0m, full.CreditDueInformational);
        Assert.Equal(InvoicePaymentState.Paid, full.PaymentState);
    }

    [Fact]
    public void SearchInvoicesSummaryBalance_ReturnOverpaymentCreditAndCreditSettlement_MatchesDetailAndPayableSummary()
    {
        var invoice = CreateSampleInvoice(qty: 10m, unitPrice: 100m, DiscountType.FixedAmount, 100m);
        invoice.Approve(BaseTimestamp, AdminUserId);
        Assert.Equal(900m, invoice.FinalTotal);

        // FinalTotal = 900, approved returns = 630 (180 payable reduction + 450 overpayment credit issued).
        // After voiding 400 payment, active paid = 320 => remaining MUST be 400 (NOT 0, NOT credit due).
        var afterVoid = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.ComputeInvoiceSummaryBalance(
            invoice.FinalTotal,
            totalReturned: 630m,
            totalPaid: 320m,
            totalCreditSettled: 0m,
            returnOverpaymentCreditsIssued: 450m);
        var effectiveReturned = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore
            .ComputeEffectiveReturnedPayableReduction(630m, 450m);
        var afterVoidDetail = invoice.CalculateBalance(effectiveReturned, totalPaid: 320m);
        Assert.Equal(afterVoidDetail.NetPayable, afterVoid.NetPayable);
        Assert.Equal(afterVoidDetail.RemainingBalance, afterVoid.RemainingBalance);
        Assert.Equal(afterVoidDetail.CreditDueInformational, afterVoid.CreditDueInformational);
        Assert.Equal(720m, afterVoid.NetPayable);
        Assert.Equal(400m, afterVoid.RemainingBalance);
        Assert.Equal(0m, afterVoid.CreditDueInformational);
        Assert.Equal(InvoicePaymentState.PartiallyPaid, afterVoid.PaymentState);

        // Partial credit settlement of 150 against the 400 remaining => 250 remaining, PartiallyPaid.
        var afterPartialSettle = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.ComputeInvoiceSummaryBalance(
            invoice.FinalTotal,
            totalReturned: 630m,
            totalPaid: 320m,
            totalCreditSettled: 150m,
            returnOverpaymentCreditsIssued: 450m);
        var afterPartialDetail = invoice.CalculateBalance(effectiveReturned, totalPaid: 320m + 150m);
        Assert.Equal(afterPartialDetail.RemainingBalance, afterPartialSettle.RemainingBalance);
        Assert.Equal(250m, afterPartialSettle.RemainingBalance);
        Assert.Equal(0m, afterPartialSettle.CreditDueInformational);
        Assert.Equal(InvoicePaymentState.PartiallyPaid, afterPartialSettle.PaymentState);

        // Full settlement with remaining 250 credit => 0 remaining, 0 credit due, Paid.
        var afterFullSettle = ClothingStoreERP.Infrastructure.Purchasing.PurchasingStore.ComputeInvoiceSummaryBalance(
            invoice.FinalTotal,
            totalReturned: 630m,
            totalPaid: 320m,
            totalCreditSettled: 400m,
            returnOverpaymentCreditsIssued: 450m);
        var afterFullDetail = invoice.CalculateBalance(effectiveReturned, totalPaid: 320m + 400m);
        Assert.Equal(afterFullDetail.RemainingBalance, afterFullSettle.RemainingBalance);
        Assert.Equal(afterFullDetail.CreditDueInformational, afterFullSettle.CreditDueInformational);
        Assert.Equal(0m, afterFullSettle.RemainingBalance);
        Assert.Equal(0m, afterFullSettle.CreditDueInformational);
        Assert.Equal(InvoicePaymentState.Paid, afterFullSettle.PaymentState);
    }

    private sealed class NoOpPurchasingStore : IPurchasingStore
    {
        public RecordSupplierRefundInput? LastRefundInput { get; private set; }

        public Task<PurchasingResult<Guid>> RecordSupplierRefundAsync(RecordSupplierRefundInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken)
        {
            LastRefundInput = input;
            return Task.FromResult(PurchasingResult<Guid>.Success(Guid.NewGuid()));
        }

        public Task<PurchasingResult> VoidSupplierRefundAsync(VoidSupplierRefundInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) =>
            throw new NotImplementedException();

        public Task<PurchasingResult<SupplierPayableSummaryResult>> GetSupplierPayableSummaryAsync(Guid supplierId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PagedResult<SupplierResult>>> SearchSuppliersAsync(SupplierSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<SupplierResult>> GetSupplierAsync(Guid supplierId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<Guid>> CreateSupplierAsync(CreateSupplierInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> UpdateSupplierAsync(UpdateSupplierInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> SetSupplierActiveStateAsync(Guid supplierId, bool isActive, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PagedResult<PurchaseInvoiceSummaryResult>>> SearchInvoicesAsync(PurchaseInvoiceSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PurchaseInvoiceDetailResult>> GetInvoiceAsync(Guid invoiceId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<Guid>> CreatePurchaseInvoiceDraftAsync(CreatePurchaseInvoiceInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> UpdatePurchaseInvoiceDraftAsync(UpdatePurchaseInvoiceInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> ApprovePurchaseInvoiceAsync(Guid invoiceId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> CancelPurchaseInvoiceAsync(Guid invoiceId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PagedResult<SupplierPaymentResult>>> SearchPaymentsAsync(SupplierPaymentSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<SupplierPaymentResult>> GetPaymentAsync(Guid paymentId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<Guid>> RecordSupplierPaymentAsync(RecordSupplierPaymentInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> VoidSupplierPaymentAsync(VoidSupplierPaymentInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PagedResult<PurchaseReturnSummaryResult>>> SearchReturnsAsync(PurchaseReturnSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PurchaseReturnDetailResult>> GetReturnAsync(Guid returnId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<IReadOnlyList<ReturnableInvoiceLineResult>>> GetReturnableInvoiceLinesAsync(Guid invoiceId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<Guid>> CreatePurchaseReturnDraftAsync(CreatePurchaseReturnInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> UpdatePurchaseReturnDraftAsync(UpdatePurchaseReturnInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> ApprovePurchaseReturnAsync(Guid returnId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<Guid>> CreateAndApprovePurchaseReturnAsync(CreatePurchaseReturnInput input, ImmediateSupplierRefundInput? immediateRefund, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> UpdateAndApprovePurchaseReturnAsync(UpdatePurchaseReturnInput input, ImmediateSupplierRefundInput? immediateRefund, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> ApprovePurchaseReturnWithRefundAsync(Guid returnId, ImmediateSupplierRefundInput? immediateRefund, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult> CancelPurchaseReturnAsync(Guid returnId, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<decimal>> GetSupplierCreditBalanceAsync(Guid supplierId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<IReadOnlyList<SupplierCreditEntryResult>>> GetSupplierCreditEntriesAsync(Guid supplierId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PagedResult<SupplierCreditEntryResult>>> SearchSupplierCreditEntriesAsync(SupplierCreditEntrySearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<Guid>> SettleSupplierCreditAsync(SettleSupplierCreditInput input, DateTimeOffset timestampUtc, string performedByUserId, CancellationToken cancellationToken) => throw new NotImplementedException();
        public Task<PurchasingResult<PagedResult<SupplierRefundResult>>> SearchSupplierRefundsAsync(SupplierRefundSearchCriteria criteria, CancellationToken cancellationToken) => throw new NotImplementedException();
    }
}
