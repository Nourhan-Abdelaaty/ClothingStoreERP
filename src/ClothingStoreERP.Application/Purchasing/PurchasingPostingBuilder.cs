using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Purchasing;

/// <summary>
/// Stable Purchasing PostingKeys (all <= 32 chars so appending ":Reversal" stays within max length 50).
/// </summary>
public static class PurchasingPostingKeys
{
    public const string SourceModule = "Purchasing";
    public const string PurchaseInvoiceDocType = "PurchaseInvoice";
    public const string SupplierPaymentDocType = "SupplierPayment";
    public const string PurchaseReturnDocType = "PurchaseReturn";
    public const string SupplierCreditSettlementDocType = "SupplierCreditSettlement";
    public const string SupplierRefundDocType = "SupplierRefund";

    public const string InvoiceApproval = "InvoiceApproval";
    public const string DiscountAllocation = "DiscountAllocation";
    public const string PaymentPost = "PaymentPost";
    public const string ReturnApproval = "ReturnApproval";
    public const string ReturnDiscountAllocationReversal = "ReturnDiscountAllocationReversal";
    public const string CreditSettlement = "CreditSettlement";
    public const string SupplierRefund = "SupplierRefund";
}

/// <summary>
/// Pure helper building balanced JournalPostingRequest payloads for the centralized IAccountingPostingEngine.
/// Uses logical AccountingMappingKeys only — zero hardcoded GL account codes and zero persistence logic.
/// </summary>
public static class PurchasingPostingBuilder
{
    public static string ResolvePaymentMethodMappingKey(PaymentMethod paymentMethod)
    {
        return paymentMethod switch
        {
            PaymentMethod.Cash => AccountingMappingKeys.CashOnHand,
            PaymentMethod.BankTransfer => AccountingMappingKeys.BankTransfer,
            PaymentMethod.VodafoneCash => AccountingMappingKeys.VodafoneCash,
            _ => throw new ArgumentOutOfRangeException(nameof(paymentMethod), "Unsupported supplier payment method.")
        };
    }

    /// <summary>
    /// Builds Stage 1 (InvoiceApproval) JE:
    /// Dr INVENTORY (Subtotal)
    /// Cr ACCOUNTS_PAYABLE (FinalTotal, omitted if 0.00 on 100%-discounted invoices)
    /// Cr PURCHASE_DISCOUNTS (DiscountAmount, omitted if 0.00)
    /// Returns null if Subtotal == 0.00 (skip zero-total JE, e.g. rejected-only or zero-price invoices).
    /// </summary>
    public static JournalPostingRequest? BuildInvoiceRecognitionRequest(
        PurchaseInvoice invoice,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        if (invoice.Subtotal <= 0m)
        {
            return null;
        }

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Inventory,
                Debit: invoice.Subtotal,
                Credit: 0m,
                Description: $"Purchase invoice {invoice.InvoiceNumber} gross inventory receipt",
                SupplierId: invoice.SupplierId)
        };

        if (invoice.FinalTotal > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.AccountsPayable,
                Debit: 0m,
                Credit: invoice.FinalTotal,
                Description: $"Purchase invoice {invoice.InvoiceNumber} net payable",
                SupplierId: invoice.SupplierId));
        }

        var role = DiscountPostingRole.None;
        if (invoice.DiscountAmount > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.PurchaseDiscounts,
                Debit: 0m,
                Credit: invoice.DiscountAmount,
                Description: $"Purchase discount recognized on {invoice.InvoiceNumber}",
                SupplierId: invoice.SupplierId));
            role = DiscountPostingRole.Recognition;
        }

        return new JournalPostingRequest(
            EntryDate: invoice.InvoiceDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Purchase Invoice {invoice.InvoiceNumber}",
            SourceModule: PurchasingPostingKeys.SourceModule,
            SourceDocumentType: PurchasingPostingKeys.PurchaseInvoiceDocType,
            SourceDocumentId: invoice.Id,
            SourceDocumentNumber: invoice.InvoiceNumber,
            PostingKey: PurchasingPostingKeys.InvoiceApproval,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines,
            DiscountPostingRole: role);
    }

    public static JournalPostingRequest BuildImmediateDiscountAllocationRequest(
        PurchaseInvoice invoice,
        Guid recognitionJournalEntryId,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        MoneyValidation.EnsurePositive(invoice.DiscountAmount, nameof(invoice.DiscountAmount));

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.PurchaseDiscounts,
                Debit: invoice.DiscountAmount,
                Credit: 0m,
                Description: $"Immediate discount allocation for {invoice.InvoiceNumber}",
                SupplierId: invoice.SupplierId),
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Inventory,
                Debit: 0m,
                Credit: invoice.DiscountAmount,
                Description: $"Net cost discount allocation for {invoice.InvoiceNumber}",
                SupplierId: invoice.SupplierId)
        };

        return new JournalPostingRequest(
            EntryDate: invoice.InvoiceDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Immediate Purchase Discount Allocation {invoice.InvoiceNumber}",
            SourceModule: PurchasingPostingKeys.SourceModule,
            SourceDocumentType: PurchasingPostingKeys.PurchaseInvoiceDocType,
            SourceDocumentId: invoice.Id,
            SourceDocumentNumber: invoice.InvoiceNumber,
            PostingKey: PurchasingPostingKeys.DiscountAllocation,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines,
            ReferenceJournalEntryId: recognitionJournalEntryId,
            DiscountPostingRole: DiscountPostingRole.Allocation);
    }

    public static JournalPostingRequest BuildSupplierPaymentRequest(
        SupplierPayment payment,
        string invoiceNumber,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var tenderKey = ResolvePaymentMethodMappingKey(payment.PaymentMethod);
        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.AccountsPayable,
                Debit: payment.Amount,
                Credit: 0m,
                Description: $"Supplier payment {payment.PaymentNumber} for {invoiceNumber}",
                SupplierId: payment.SupplierId),
            new(
                AccountId: null,
                MappingKey: tenderKey,
                Debit: 0m,
                Credit: payment.Amount,
                Description: $"Supplier payment {payment.PaymentNumber} via {payment.PaymentMethod}",
                SupplierId: payment.SupplierId)
        };

        return new JournalPostingRequest(
            EntryDate: payment.PaymentDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Supplier Payment {payment.PaymentNumber} ({invoiceNumber})",
            SourceModule: PurchasingPostingKeys.SourceModule,
            SourceDocumentType: PurchasingPostingKeys.SupplierPaymentDocType,
            SourceDocumentId: payment.Id,
            SourceDocumentNumber: payment.PaymentNumber,
            PostingKey: PurchasingPostingKeys.PaymentPost,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }

    /// <summary>
    /// JE A for Purchase Return approval (ACC-OQ-07, ACC-OQ-09):
    /// Dr Accounts Payable (payableReduction) + Dr Supplier Credit Receivable (supplierCredit)
    /// + Dr Purchase Discounts Received (proratedDiscount) / Cr Inventory (grossReturn).
    /// Zero PPV, zero assumed cash refund. Returns null when grossReturnAmount == 0.00.
    /// </summary>
    public static JournalPostingRequest? BuildReturnApprovalRequest(
        PurchaseReturn purchaseReturn,
        decimal payableReductionAmount,
        decimal supplierCreditAmount,
        decimal proratedDiscountAmount,
        decimal grossReturnAmount,
        Guid? recognitionJournalEntryId,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(purchaseReturn);

        if (grossReturnAmount <= 0m)
        {
            return null;
        }

        var lines = new List<JournalPostingLineRequest>();
        if (payableReductionAmount > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.AccountsPayable,
                Debit: payableReductionAmount,
                Credit: 0m,
                Description: $"AP reduction from purchase return {purchaseReturn.ReturnNumber}",
                SupplierId: purchaseReturn.SupplierId));
        }

        if (supplierCreditAmount > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.SupplierCreditReceivable,
                Debit: supplierCreditAmount,
                Credit: 0m,
                Description: $"Supplier credit from over-returned {purchaseReturn.ReturnNumber}",
                SupplierId: purchaseReturn.SupplierId));
        }

        if (proratedDiscountAmount > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.PurchaseDiscounts,
                Debit: proratedDiscountAmount,
                Credit: 0m,
                Description: $"Prorated purchase discount reversal for {purchaseReturn.ReturnNumber}",
                SupplierId: purchaseReturn.SupplierId));
        }

        lines.Add(new JournalPostingLineRequest(
            AccountId: null,
            MappingKey: AccountingMappingKeys.Inventory,
            Debit: 0m,
            Credit: grossReturnAmount,
            Description: $"Inventory returned via {purchaseReturn.ReturnNumber}",
            SupplierId: purchaseReturn.SupplierId));

        return new JournalPostingRequest(
            EntryDate: purchaseReturn.ReturnDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Purchase Return {purchaseReturn.ReturnNumber}",
            SourceModule: PurchasingPostingKeys.SourceModule,
            SourceDocumentType: PurchasingPostingKeys.PurchaseReturnDocType,
            SourceDocumentId: purchaseReturn.Id,
            SourceDocumentNumber: purchaseReturn.ReturnNumber,
            PostingKey: PurchasingPostingKeys.ReturnApproval,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines,
            ReferenceJournalEntryId: recognitionJournalEntryId,
            DiscountPostingRole: proratedDiscountAmount > 0m ? DiscountPostingRole.Reversal : DiscountPostingRole.None);
    }

    /// <summary>
    /// JE B for Purchase Return discount allocation reversal (keeps 5110 clearing balance at 0.00).
    /// </summary>
    public static JournalPostingRequest BuildReturnDiscountAllocationReversalRequest(
        PurchaseReturn purchaseReturn,
        decimal proratedDiscountAmount,
        Guid? allocationJournalEntryId,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(purchaseReturn);
        MoneyValidation.EnsurePositive(proratedDiscountAmount, nameof(proratedDiscountAmount));

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Inventory,
                Debit: proratedDiscountAmount,
                Credit: 0m,
                Description: $"Discount allocation reversal for {purchaseReturn.ReturnNumber}",
                SupplierId: purchaseReturn.SupplierId),
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.PurchaseDiscounts,
                Debit: 0m,
                Credit: proratedDiscountAmount,
                Description: $"Discount clearing offset for {purchaseReturn.ReturnNumber}",
                SupplierId: purchaseReturn.SupplierId)
        };

        return new JournalPostingRequest(
            EntryDate: purchaseReturn.ReturnDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Purchase Return Discount Allocation Reversal {purchaseReturn.ReturnNumber}",
            SourceModule: PurchasingPostingKeys.SourceModule,
            SourceDocumentType: PurchasingPostingKeys.PurchaseReturnDocType,
            SourceDocumentId: purchaseReturn.Id,
            SourceDocumentNumber: purchaseReturn.ReturnNumber,
            PostingKey: PurchasingPostingKeys.ReturnDiscountAllocationReversal,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines,
            ReferenceJournalEntryId: allocationJournalEntryId,
            DiscountPostingRole: DiscountPostingRole.Allocation);
    }

    public static JournalPostingRequest BuildSupplierCreditSettlementRequest(
        SupplierCreditEntry settlementEntry,
        string invoiceNumber,
        DateOnly settlementDate,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(settlementEntry);

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.AccountsPayable,
                Debit: settlementEntry.Amount,
                Credit: 0m,
                Description: $"Supplier credit settlement on {invoiceNumber}",
                SupplierId: settlementEntry.SupplierId),
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.SupplierCreditReceivable,
                Debit: 0m,
                Credit: settlementEntry.Amount,
                Description: $"Supplier credit applied to {invoiceNumber}",
                SupplierId: settlementEntry.SupplierId)
        };

        return new JournalPostingRequest(
            EntryDate: settlementDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Supplier Credit Settlement ({invoiceNumber})",
            SourceModule: PurchasingPostingKeys.SourceModule,
            SourceDocumentType: PurchasingPostingKeys.SupplierCreditSettlementDocType,
            SourceDocumentId: settlementEntry.Id,
            SourceDocumentNumber: invoiceNumber,
            PostingKey: PurchasingPostingKeys.CreditSettlement,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }

    public static JournalPostingRequest BuildSupplierRefundRequest(
        SupplierRefund refund,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(refund);

        var tenderKey = ResolvePaymentMethodMappingKey(refund.PaymentMethod);
        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: tenderKey,
                Debit: refund.Amount,
                Credit: 0m,
                Description: $"Supplier refund {refund.RefundNumber} via {refund.PaymentMethod}",
                SupplierId: refund.SupplierId),
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.SupplierCreditReceivable,
                Debit: 0m,
                Credit: refund.Amount,
                Description: $"Supplier credit cleared by refund {refund.RefundNumber}",
                SupplierId: refund.SupplierId)
        };

        return new JournalPostingRequest(
            EntryDate: refund.RefundDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Supplier Refund {refund.RefundNumber}",
            SourceModule: PurchasingPostingKeys.SourceModule,
            SourceDocumentType: PurchasingPostingKeys.SupplierRefundDocType,
            SourceDocumentId: refund.Id,
            SourceDocumentNumber: refund.RefundNumber,
            PostingKey: PurchasingPostingKeys.SupplierRefund,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }
}
