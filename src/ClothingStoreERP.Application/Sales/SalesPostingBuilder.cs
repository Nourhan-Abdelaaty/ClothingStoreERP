using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;

namespace ClothingStoreERP.Application.Sales;

/// <summary>
/// Stable Sales PostingKeys (all <= 23 chars so appending ":Reversal" stays within max length 50).
/// </summary>
public static class SalesPostingKeys
{
    public const string SourceModule = "Sales";
    public const string SalesInvoiceDocType = "SalesInvoice";
    public const string SalesPaymentDocType = "SalesPayment";
    public const string SalesReturnDocType = "SalesReturn";

    public const string InvoiceRevenue = "InvoiceRevenue";
    public const string InvoiceCogs = "InvoiceCogs";
    public const string PaymentPost = "PaymentPost";
    public const string SalesReturnRevenue = "SalesReturnRevenue";
    public const string SalesReturnCogsReversal = "SalesReturnCogsReversal";
}

/// <summary>
/// Pure helper building balanced JournalPostingRequest payloads for the centralized IAccountingPostingEngine.
/// Uses logical AccountingMappingKeys only — zero hardcoded GL account codes and zero persistence logic.
/// Implements approved Phase 8 rules (C-01, UQ-01, UQ-02, zero-amount omission/skipping, 100%-discount COGS, EC-01).
/// </summary>
public static class SalesPostingBuilder
{
    public static string ResolvePaymentMethodMappingKey(SalesPaymentMethod paymentMethod)
    {
        return paymentMethod switch
        {
            SalesPaymentMethod.Cash => AccountingMappingKeys.CashOnHand,
            SalesPaymentMethod.BankTransfer => AccountingMappingKeys.BankTransfer,
            SalesPaymentMethod.VodafoneCash => AccountingMappingKeys.VodafoneCash,
            SalesPaymentMethod.CustomerCredit => AccountingMappingKeys.CustomerCreditLiability,
            _ => throw new ArgumentOutOfRangeException(nameof(paymentMethod), "Unsupported sales payment method.")
        };
    }

    /// <summary>
    /// Builds the InvoiceRevenue JE:
    /// Dr ACCOUNTS_RECEIVABLE (FinalTotal, omitted if 0.00)
    /// Dr SALES_DISCOUNTS (combined DiscountAmount per UQ-02, omitted if 0.00)
    /// Cr SALES_REVENUE (Subtotal)
    /// Returns null if Subtotal == 0.00 (skip zero-total JE).
    /// </summary>
    public static JournalPostingRequest? BuildInvoiceRevenueRequest(
        SalesInvoice invoice,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        if (invoice.Subtotal <= 0m)
        {
            return null;
        }

        var lines = new List<JournalPostingLineRequest>();

        if (invoice.FinalTotal > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.AccountsReceivable,
                Debit: invoice.FinalTotal,
                Credit: 0m,
                Description: $"Sales invoice {invoice.InvoiceNumber} receivable",
                CustomerId: invoice.CustomerId));
        }

        if (invoice.DiscountAmount > 0m)
        {
            // UQ-02: LineDiscountTotal + InvoiceDiscountAmount posted combined to 4120 SALES_DISCOUNTS.
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.SalesDiscounts,
                Debit: invoice.DiscountAmount,
                Credit: 0m,
                Description: $"Sales discounts on {invoice.InvoiceNumber}",
                CustomerId: invoice.CustomerId));
        }

        lines.Add(new JournalPostingLineRequest(
            AccountId: null,
            MappingKey: AccountingMappingKeys.SalesRevenue,
            Debit: 0m,
            Credit: invoice.Subtotal,
            Description: $"Sales revenue for {invoice.InvoiceNumber}",
            CustomerId: invoice.CustomerId));

        return new JournalPostingRequest(
            EntryDate: invoice.InvoiceDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Sales Invoice {invoice.InvoiceNumber}",
            SourceModule: SalesPostingKeys.SourceModule,
            SourceDocumentType: SalesPostingKeys.SalesInvoiceDocType,
            SourceDocumentId: invoice.Id,
            SourceDocumentNumber: invoice.InvoiceNumber,
            PostingKey: SalesPostingKeys.InvoiceRevenue,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }

    /// <summary>
    /// Builds the InvoiceCogs JE using the saved SalesInvoiceLine.CogsAmount snapshots.
    /// Evaluated independently of FinalTotal so 100%-discounted invoices still post COGS when COGS > 0.00.
    /// Throws OriginalCostUnavailableException if any line lacks a captured CogsAmount.
    /// Returns null if total COGS == 0.00 (skip zero-total JE).
    /// </summary>
    public static JournalPostingRequest? BuildInvoiceCogsRequest(
        SalesInvoice invoice,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        decimal totalCogs = 0m;
        foreach (var line in invoice.Lines)
        {
            if (!line.CogsAmount.HasValue)
            {
                throw new OriginalCostUnavailableException(
                    $"Sales invoice line '{line.Id}' (SKU '{line.SkuSnapshot}') does not have a captured COGS amount.");
            }

            totalCogs += line.CogsAmount.Value;
        }

        totalCogs = MoneyValidation.Round2(totalCogs);
        if (totalCogs <= 0m)
        {
            return null;
        }

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Cogs,
                Debit: totalCogs,
                Credit: 0m,
                Description: $"COGS for sales invoice {invoice.InvoiceNumber}",
                CustomerId: invoice.CustomerId),
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Inventory,
                Debit: 0m,
                Credit: totalCogs,
                Description: $"Inventory issued for sales invoice {invoice.InvoiceNumber}",
                CustomerId: invoice.CustomerId)
        };

        return new JournalPostingRequest(
            EntryDate: invoice.InvoiceDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Sales Invoice COGS {invoice.InvoiceNumber}",
            SourceModule: SalesPostingKeys.SourceModule,
            SourceDocumentType: SalesPostingKeys.SalesInvoiceDocType,
            SourceDocumentId: invoice.Id,
            SourceDocumentNumber: invoice.InvoiceNumber,
            PostingKey: SalesPostingKeys.InvoiceCogs,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }

    /// <summary>
    /// Builds the PaymentPost JE supporting split tender methods (Cash, BankTransfer, VodafoneCash, CustomerCredit).
    /// Returns null if TotalAmount == 0.00.
    /// </summary>
    public static JournalPostingRequest? BuildSalesPaymentRequest(
        SalesPayment payment,
        string invoiceNumber,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(payment);

        if (payment.TotalAmount <= 0m)
        {
            return null;
        }

        var lines = new List<JournalPostingLineRequest>();
        foreach (var methodLine in payment.MethodLines)
        {
            if (methodLine.Amount <= 0m)
            {
                continue;
            }

            if (methodLine.PaymentMethod == SalesPaymentMethod.CustomerCredit && !payment.CustomerId.HasValue)
            {
                throw new InvalidOperationException("Customer Credit payment method is only available for registered customers.");
            }

            var tenderKey = ResolvePaymentMethodMappingKey(methodLine.PaymentMethod);
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: tenderKey,
                Debit: methodLine.Amount,
                Credit: 0m,
                Description: $"Customer payment {payment.PaymentNumber} via {methodLine.PaymentMethod} for {invoiceNumber}",
                CustomerId: payment.CustomerId));
        }

        lines.Add(new JournalPostingLineRequest(
            AccountId: null,
            MappingKey: AccountingMappingKeys.AccountsReceivable,
            Debit: 0m,
            Credit: payment.TotalAmount,
            Description: $"AR collection {payment.PaymentNumber} for {invoiceNumber}",
            CustomerId: payment.CustomerId));

        return new JournalPostingRequest(
            EntryDate: payment.PaymentDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Customer Payment {payment.PaymentNumber} ({invoiceNumber})",
            SourceModule: SalesPostingKeys.SourceModule,
            SourceDocumentType: SalesPostingKeys.SalesPaymentDocType,
            SourceDocumentId: payment.Id,
            SourceDocumentNumber: payment.PaymentNumber,
            PostingKey: SalesPostingKeys.PaymentPost,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }

    /// <summary>
    /// Builds JE 1 (SalesReturnRevenue) for RefundOnly and Exchange returns:
    /// Dr SALES_RETURNS (TotalReturnAmount)
    /// Cr ACCOUNTS_RECEIVABLE (BalanceReductionAmount, if > 0)
    /// Cr ACCOUNTS_RECEIVABLE (ExchangeValueApplied per C-01, if > 0)
    /// Cr CASH_ON_HAND (CashRefundAmount per UQ-01, if > 0)
    /// Cr CUSTOMER_CREDIT_LIABILITY (CustomerCreditAmount, registered customers only per EC-01, if > 0)
    /// Returns null if TotalReturnAmount == 0.00.
    /// </summary>
    public static JournalPostingRequest? BuildSalesReturnRevenueRequest(
        SalesReturn salesReturn,
        decimal exchangeValueApplied,
        string? exchangeInvoiceNumber,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(salesReturn);
        MoneyValidation.EnsureNonNegative(exchangeValueApplied, nameof(exchangeValueApplied));

        if (!salesReturn.CustomerId.HasValue && salesReturn.CustomerCreditAmount > 0m)
        {
            throw new InvalidOperationException("Walk-in customers cannot receive Customer Credit.");
        }

        if (salesReturn.TotalReturnAmount <= 0m)
        {
            return null;
        }

        var expectedTotalCredits = MoneyValidation.Round2(
            salesReturn.BalanceReductionAmount
            + exchangeValueApplied
            + salesReturn.CashRefundAmount
            + salesReturn.CustomerCreditAmount);

        if (expectedTotalCredits != MoneyValidation.Round2(salesReturn.TotalReturnAmount))
        {
            throw new InvalidOperationException(
                $"Sales return settlement ({expectedTotalCredits:F2}) must equal total return amount ({salesReturn.TotalReturnAmount:F2}).");
        }

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.SalesReturns,
                Debit: salesReturn.TotalReturnAmount,
                Credit: 0m,
                Description: $"Sales return {salesReturn.ReturnNumber}",
                CustomerId: salesReturn.CustomerId)
        };

        if (salesReturn.BalanceReductionAmount > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.AccountsReceivable,
                Debit: 0m,
                Credit: salesReturn.BalanceReductionAmount,
                Description: $"AR reduction from sales return {salesReturn.ReturnNumber}",
                CustomerId: salesReturn.CustomerId));
        }

        if (exchangeValueApplied > 0m)
        {
            // C-01: Exchange offset credits ACCOUNTS_RECEIVABLE directly — no fake payment or CustomerCreditEntry.
            var exchangeDesc = string.IsNullOrWhiteSpace(exchangeInvoiceNumber)
                ? $"Exchange offset from sales return {salesReturn.ReturnNumber}"
                : $"Exchange offset from {salesReturn.ReturnNumber} applied to {exchangeInvoiceNumber}";
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.AccountsReceivable,
                Debit: 0m,
                Credit: exchangeValueApplied,
                Description: exchangeDesc,
                CustomerId: salesReturn.CustomerId));
        }

        if (salesReturn.CashRefundAmount > 0m)
        {
            // UQ-01: CashRefundAmount always credits 1110 CASH_ON_HAND in V1.
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.CashOnHand,
                Debit: 0m,
                Credit: salesReturn.CashRefundAmount,
                Description: $"Cash refund for sales return {salesReturn.ReturnNumber}",
                CustomerId: salesReturn.CustomerId));
        }

        if (salesReturn.CustomerCreditAmount > 0m)
        {
            lines.Add(new JournalPostingLineRequest(
                AccountId: null,
                MappingKey: AccountingMappingKeys.CustomerCreditLiability,
                Debit: 0m,
                Credit: salesReturn.CustomerCreditAmount,
                Description: $"Customer credit issued from sales return {salesReturn.ReturnNumber}",
                CustomerId: salesReturn.CustomerId));
        }

        return new JournalPostingRequest(
            EntryDate: salesReturn.ReturnDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Sales Return {salesReturn.ReturnNumber}",
            SourceModule: SalesPostingKeys.SourceModule,
            SourceDocumentType: SalesPostingKeys.SalesReturnDocType,
            SourceDocumentId: salesReturn.Id,
            SourceDocumentNumber: salesReturn.ReturnNumber,
            PostingKey: SalesPostingKeys.SalesReturnRevenue,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }

    /// <summary>
    /// Builds JE 2 (SalesReturnCogsReversal) strictly from the saved SalesReturnLine.ReversedCogsAmount snapshots.
    /// Never substitutes current MWAC; throws OriginalCostUnavailableException if any line lacks ReversedCogsAmount.
    /// Returns null if total reversed COGS == 0.00 (skip zero-total JE).
    /// </summary>
    public static JournalPostingRequest? BuildSalesReturnCogsReversalRequest(
        SalesReturn salesReturn,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(salesReturn);

        decimal totalReversedCogs = 0m;
        foreach (var line in salesReturn.Lines)
        {
            if (!line.ReversedCogsAmount.HasValue)
            {
                throw new OriginalCostUnavailableException(
                    $"Sales return line '{line.Id}' (SKU '{line.SkuSnapshot}') does not have a saved ReversedCogsAmount.");
            }

            totalReversedCogs += line.ReversedCogsAmount.Value;
        }

        totalReversedCogs = MoneyValidation.Round2(totalReversedCogs);
        if (totalReversedCogs <= 0m)
        {
            return null;
        }

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Inventory,
                Debit: totalReversedCogs,
                Credit: 0m,
                Description: $"Inventory restored from sales return {salesReturn.ReturnNumber}",
                CustomerId: salesReturn.CustomerId),
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Cogs,
                Debit: 0m,
                Credit: totalReversedCogs,
                Description: $"COGS reversed from sales return {salesReturn.ReturnNumber}",
                CustomerId: salesReturn.CustomerId)
        };

        return new JournalPostingRequest(
            EntryDate: salesReturn.ReturnDate,
            EntryType: JournalEntryType.Automatic,
            Description: $"Sales Return COGS Reversal {salesReturn.ReturnNumber}",
            SourceModule: SalesPostingKeys.SourceModule,
            SourceDocumentType: SalesPostingKeys.SalesReturnDocType,
            SourceDocumentId: salesReturn.Id,
            SourceDocumentNumber: salesReturn.ReturnNumber,
            PostingKey: SalesPostingKeys.SalesReturnCogsReversal,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: performedByUserId,
            Lines: lines);
    }
}
