using System.Text.RegularExpressions;
using ClothingStoreERP.Web.Resources;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Localization;

public static partial class JournalDescriptionLocalizer
{
    private static readonly (string Prefix, string ResourceKey, bool StripTrailingParen)[] HeaderPatterns =
    [
        // Longer / more specific prefixes first
        ("Purchase Return Discount Allocation Reversal ", "Accounting_HeaderDesc_PurchaseReturnDiscountAllocReversal", false),
        ("Immediate Purchase Discount Allocation ", "Accounting_HeaderDesc_PurchaseImmediateDiscountAlloc", false),
        ("Inventory manual adjustment increase (", "Accounting_HeaderDesc_InvManualAdjIncrease", true),
        ("Inventory manual adjustment shortage (", "Accounting_HeaderDesc_InvManualAdjShortage", true),
        ("Inventory manual adjustment write-off (", "Accounting_HeaderDesc_InvManualAdjWriteOff", true),
        ("Sales Return COGS Reversal ", "Accounting_HeaderDesc_SalesReturnCogsReversal", false),
        ("Supplier Credit Settlement (", "Accounting_HeaderDesc_SupplierCreditSettlement", true),
        ("Inventory Opening Balance ", "Accounting_HeaderDesc_InvOpeningBalance", false),
        ("Sales Invoice COGS ", "Accounting_HeaderDesc_SalesInvoiceCogs", false),
        ("Stocktake Surplus ", "Accounting_HeaderDesc_StocktakeSurplus", false),
        ("Stocktake Shortage ", "Accounting_HeaderDesc_StocktakeShortage", false),
        ("Purchase Invoice ", "Accounting_HeaderDesc_PurchaseInvoice", false),
        ("Purchase Return ", "Accounting_HeaderDesc_PurchaseReturn", false),
        ("Supplier Payment ", "Accounting_HeaderDesc_SupplierPayment", false),
        ("Supplier Refund ", "Accounting_HeaderDesc_SupplierRefund", false),
        ("Customer Payment ", "Accounting_HeaderDesc_CustomerPayment", false),
        ("Sales Invoice ", "Accounting_HeaderDesc_SalesInvoice", false),
        ("Sales Return ", "Accounting_HeaderDesc_SalesReturn", false),
        ("Expense ", "Accounting_HeaderDesc_Expense", false),
    ];

    private static readonly (string Prefix, string Suffix, string ResourceKey)[] LinePrefixSuffixPatterns =
    [
        // Longer / more specific prefixes first
        ("Inventory manual adjustment increase for SKU ", "", "Accounting_LineDesc_InvManualAdjIncrease"),
        ("Inventory manual adjustment shortage for SKU ", "", "Accounting_LineDesc_InvManualAdjShortage"),
        ("Inventory manual adjustment write-off for SKU ", "", "Accounting_LineDesc_InvManualAdjWriteOff"),
        ("Customer credit issued from sales return ", "", "Accounting_LineDesc_CustomerCreditFromSalesReturn"),
        ("Prorated purchase discount reversal for ", "", "Accounting_LineDesc_ProratedDiscountReversal"),
        ("Stocktake shortage inventory reduction ", "", "Accounting_LineDesc_StocktakeShortageInvReduction"),
        ("Stocktake surplus inventory adjustment ", "", "Accounting_LineDesc_StocktakeSurplusInvAdj"),
        ("Exchange offset from sales return ", "", "Accounting_LineDesc_ExchangeOffsetFromSalesReturn"),
        ("Inventory issued for sales invoice ", "", "Accounting_LineDesc_InventoryIssuedForSalesInvoice"),
        ("Inventory restored from sales return ", "", "Accounting_LineDesc_InventoryRestoredSalesReturn"),
        ("Purchase discount recognized on ", "", "Accounting_LineDesc_PurchaseDiscountRecognized"),
        ("Supplier credit cleared by refund ", "", "Accounting_LineDesc_SupplierCreditClearedByRefund"),
        ("Supplier credit from over-returned ", "", "Accounting_LineDesc_SupplierCreditOverReturn"),
        ("Immediate discount allocation for ", "", "Accounting_LineDesc_ImmediateDiscountAlloc"),
        ("Net cost discount allocation for ", "", "Accounting_LineDesc_NetCostDiscountAlloc"),
        ("Discount allocation reversal for ", "", "Accounting_LineDesc_DiscountAllocReversal"),
        ("AP reduction from purchase return ", "", "Accounting_LineDesc_ApReductionPurchaseReturn"),
        ("AR reduction from sales return ", "", "Accounting_LineDesc_ArReductionSalesReturn"),
        ("COGS reversed from sales return ", "", "Accounting_LineDesc_CogsReversedSalesReturn"),
        ("Opening balance equity for batch ", "", "Accounting_LineDesc_OpeningBalanceEquity"),
        ("Discount clearing offset for ", "", "Accounting_LineDesc_DiscountClearingOffset"),
        ("Inventory opening balance batch ", "", "Accounting_LineDesc_InvOpeningBalance"),
        ("Supplier credit settlement on ", "", "Accounting_LineDesc_SupplierCreditSettlementOn"),
        ("Cash refund for sales return ", "", "Accounting_LineDesc_CashRefundSalesReturn"),
        ("Supplier credit applied to ", "", "Accounting_LineDesc_SupplierCreditAppliedTo"),
        ("Inventory returned via ", "", "Accounting_LineDesc_InventoryReturnedVia"),
        ("Stocktake surplus gain ", "", "Accounting_LineDesc_StocktakeSurplusGain"),
        ("COGS for sales invoice ", "", "Accounting_LineDesc_CogsForSalesInvoice"),
        ("Purchase invoice ", " gross inventory receipt", "Accounting_LineDesc_PurchaseInvoiceGrossInv"),
        ("Purchase invoice ", " net payable", "Accounting_LineDesc_PurchaseInvoiceNetPayable"),
        ("Sales discounts on ", "", "Accounting_LineDesc_SalesDiscountsOn"),
        ("Sales revenue for ", "", "Accounting_LineDesc_SalesRevenueFor"),
        ("Stocktake shortage ", "", "Accounting_LineDesc_StocktakeShortage"),
        ("Sales invoice ", " receivable", "Accounting_LineDesc_SalesInvoiceReceivable"),
        ("Sales return ", "", "Accounting_LineDesc_SalesReturn"),
    ];

    public static string LocalizeHeader(IStringLocalizer<SharedResource> localizer, string? description, bool isArabic)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return "-";
        }

        if (!isArabic)
        {
            return description;
        }

        foreach (var (prefix, resourceKey, stripTrailingParen) in HeaderPatterns)
        {
            if (description.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var arg = description[prefix.Length..];
                if (stripTrailingParen && arg.EndsWith(')'))
                {
                    arg = arg[..^1];
                }

                return FormatOrFallback(localizer, resourceKey, description, arg);
            }
        }

        return description;
    }

    public static string LocalizeLine(IStringLocalizer<SharedResource> localizer, string? description, bool isArabic)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return "-";
        }

        if (!isArabic)
        {
            return description;
        }

        // Multi-argument patterns first
        var match = CustomerPaymentViaForRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_CustomerPaymentViaFor", description,
                match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value);
        }

        match = SupplierPaymentForRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_SupplierPaymentFor", description,
                match.Groups[1].Value, match.Groups[2].Value);
        }

        match = SupplierPaymentViaRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_SupplierPaymentVia", description,
                match.Groups[1].Value, match.Groups[2].Value);
        }

        match = SupplierRefundViaRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_SupplierRefundVia", description,
                match.Groups[1].Value, match.Groups[2].Value);
        }

        match = ArCollectionForRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_ArCollectionFor", description,
                match.Groups[1].Value, match.Groups[2].Value);
        }

        match = ExchangeOffsetAppliedToRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_ExchangeOffsetAppliedTo", description,
                match.Groups[1].Value, match.Groups[2].Value);
        }

        match = ExpenseViaRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_ExpenseVia", description,
                match.Groups[1].Value, match.Groups[2].Value);
        }

        match = ExpenseCategoryRegex().Match(description);
        if (match.Success)
        {
            return FormatOrFallback(localizer, "Accounting_LineDesc_ExpenseCategory", description,
                match.Groups[1].Value, match.Groups[2].Value);
        }

        foreach (var (prefix, suffix, resourceKey) in LinePrefixSuffixPatterns)
        {
            if (description.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && (suffix.Length == 0 || description.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
            {
                var endIndex = description.Length - suffix.Length;
                if (endIndex >= prefix.Length)
                {
                    var arg = description[prefix.Length..endIndex];
                    return FormatOrFallback(localizer, resourceKey, description, arg);
                }
            }
        }

        return description;
    }

    private static string FormatOrFallback(
        IStringLocalizer<SharedResource> localizer,
        string resourceKey,
        string fallback,
        params object[] args)
    {
        var localized = localizer[resourceKey];
        return localized.ResourceNotFound ? fallback : string.Format(localized.Value, args);
    }

    [GeneratedRegex(@"^Customer payment (.+) via (.+) for (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex CustomerPaymentViaForRegex();

    [GeneratedRegex(@"^Supplier payment (.+) for (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SupplierPaymentForRegex();

    [GeneratedRegex(@"^Supplier payment (.+) via (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SupplierPaymentViaRegex();

    [GeneratedRegex(@"^Supplier refund (.+) via (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex SupplierRefundViaRegex();

    [GeneratedRegex(@"^AR collection (.+) for (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ArCollectionForRegex();

    [GeneratedRegex(@"^Exchange offset from (.+) applied to (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ExchangeOffsetAppliedToRegex();

    [GeneratedRegex(@"^Expense (.+) via (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ExpenseViaRegex();

    [GeneratedRegex(@"^Expense (.+) - (.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ExpenseCategoryRegex();
}
