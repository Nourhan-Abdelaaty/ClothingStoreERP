using ClothingStoreERP.Web.Resources;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.Web.Localization;

public static class SupplierCreditNoteLocalizer
{
    private static readonly (string Prefix, string ResourceKey)[] PrefixPatterns =
    [
        ("Credit from purchase return ", "Purchasing_CreditNote_ReturnCredit"),
        ("Refund for purchase return ", "Purchasing_CreditNote_ReturnRefund"),
        ("Refund payout ", "Purchasing_CreditNote_RefundPayout"),
        ("Refund void reversal ", "Purchasing_CreditNote_RefundVoidReversal"),
        ("Opening balance on ", "Purchasing_CreditNote_OpeningBalance"),
        ("Voided: ", "Purchasing_CreditNote_Voided"),
    ];

    public static string Localize(IStringLocalizer<SharedResource> localizer, string? notes, bool isArabic)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return "-";
        }

        if (!isArabic)
        {
            return notes;
        }

        foreach (var (prefix, resourceKey) in PrefixPatterns)
        {
            if (notes.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var arg = notes[prefix.Length..];
                var localized = localizer[resourceKey];
                return localized.ResourceNotFound ? notes : string.Format(localized.Value, arg);
            }
        }

        return notes;
    }
}
