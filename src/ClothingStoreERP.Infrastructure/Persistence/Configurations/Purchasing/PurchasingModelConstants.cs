namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Purchasing;

internal static class PurchasingModelConstants
{
    public const string NormalizedNameColumn = "NormalizedName";
    public const string NormalizedSupplierInvoiceNumberColumn = "NormalizedSupplierInvoiceNumber";
    public const string NormalizedComparisonCollation = "Latin1_General_100_BIN2";
    public const string RowVersionColumn = "RowVersion";

    public const string SuppliersTable = "Suppliers";
    public const string PurchaseInvoicesTable = "PurchaseInvoices";
    public const string PurchaseInvoiceLinesTable = "PurchaseInvoiceLines";
    public const string SupplierPaymentsTable = "SupplierPayments";
    public const string PurchaseReturnsTable = "PurchaseReturns";
    public const string PurchaseReturnLinesTable = "PurchaseReturnLines";
    public const string SupplierCreditEntriesTable = "SupplierCreditEntries";
    public const string SupplierRefundsTable = "SupplierRefunds";

    public const string SupplierNameUniqueIndex = "IX_Suppliers_NormalizedName";
    public const string PurchaseInvoiceNumberUniqueIndex = "IX_PurchaseInvoices_InvoiceNumber";
    public const string PurchaseInvoiceSupplierNumberUniqueIndex = "UX_PurchaseInvoices_Supplier_SupplierInvoiceNumber";
    public const string PurchaseInvoiceSupplierDateIndex = "IX_PurchaseInvoices_SupplierId_InvoiceDate";
    public const string PurchaseInvoiceStatusDateIndex = "IX_PurchaseInvoices_Status_InvoiceDate";
    public const string PurchaseInvoiceLineInvoiceVariantUniqueIndex = "UX_PurchaseInvoiceLines_PurchaseInvoiceId_ProductVariantId";

    public const string SupplierPaymentNumberUniqueIndex = "IX_SupplierPayments_PaymentNumber";
    public const string SupplierPaymentInvoiceStatusIndex = "IX_SupplierPayments_PurchaseInvoiceId_Status";
    public const string SupplierPaymentSupplierDateIndex = "IX_SupplierPayments_SupplierId_PaymentDate";

    public const string PurchaseReturnNumberUniqueIndex = "IX_PurchaseReturns_ReturnNumber";
    public const string PurchaseReturnInvoiceStatusIndex = "IX_PurchaseReturns_PurchaseInvoiceId_Status";
    public const string PurchaseReturnSupplierDateIndex = "IX_PurchaseReturns_SupplierId_ReturnDate";
    public const string PurchaseReturnLineReturnInvoiceLineUniqueIndex = "UX_PurchaseReturnLines_PurchaseReturnId_PurchaseInvoiceLineId";

    public const string PurchaseInvoiceSubtotalNonNegativeCheckConstraint = "CK_PurchaseInvoices_Subtotal_NonNegative";
    public const string PurchaseInvoiceDiscountAmountNonNegativeCheckConstraint = "CK_PurchaseInvoices_DiscountAmount_NonNegative";
    public const string PurchaseInvoiceFinalTotalNonNegativeCheckConstraint = "CK_PurchaseInvoices_FinalTotal_NonNegative";
    public const string PurchaseInvoiceInitialPaidNonNegativeCheckConstraint = "CK_PurchaseInvoices_InitialPaidAmount_NonNegative";
    public const string PurchaseInvoiceInitialPaidWithinTotalCheckConstraint = "CK_PurchaseInvoices_InitialPaidAmount_WithinTotal";

    public const string PurchaseInvoiceLineQuantityPositiveCheckConstraint = "CK_PurchaseInvoiceLines_Quantity_Positive";
    public const string PurchaseInvoiceLineAcceptedNonNegativeCheckConstraint = "CK_PurchaseInvoiceLines_AcceptedQuantity_NonNegative";
    public const string PurchaseInvoiceLineRejectedNonNegativeCheckConstraint = "CK_PurchaseInvoiceLines_RejectedQuantity_NonNegative";
    public const string PurchaseInvoiceLineBreakdownCheckConstraint = "CK_PurchaseInvoiceLines_QuantityBreakdown";
    public const string PurchaseInvoiceLineUnitPriceNonNegativeCheckConstraint = "CK_PurchaseInvoiceLines_UnitPurchasePrice_NonNegative";
    public const string PurchaseInvoiceLineTotalNonNegativeCheckConstraint = "CK_PurchaseInvoiceLines_LineTotal_NonNegative";

    public const string SupplierPaymentAmountPositiveCheckConstraint = "CK_SupplierPayments_Amount_Positive";

    public const string PurchaseReturnTotalNonNegativeCheckConstraint = "CK_PurchaseReturns_TotalReturnAmount_NonNegative";
    public const string PurchaseReturnLineQuantityPositiveCheckConstraint = "CK_PurchaseReturnLines_ReturnQuantity_Positive";
    public const string PurchaseReturnLineUnitPriceNonNegativeCheckConstraint = "CK_PurchaseReturnLines_UnitPurchasePrice_NonNegative";
    public const string PurchaseReturnLineAmountNonNegativeCheckConstraint = "CK_PurchaseReturnLines_ReturnAmount_NonNegative";
    public const string PurchaseReturnLineGrossNonNegativeCheckConstraint = "CK_PurchaseReturnLines_GrossReturnAmount_NonNegative";
    public const string PurchaseReturnLineDiscountNonNegativeCheckConstraint = "CK_PurchaseReturnLines_ProratedDiscountAmount_NonNegative";

    public const string SupplierCreditEntrySupplierDateIndex = "IX_SupplierCreditEntries_SupplierId_OccurredAtUtc";
    public const string SupplierCreditEntryReturnTypeUniqueIndex = "UX_SupplierCreditEntries_PurchaseReturnId_EntryType";
    public const string SupplierCreditEntryRefundTypeUniqueIndex = "UX_SupplierCreditEntries_SupplierRefundId_EntryType";
    public const string SupplierCreditEntryAmountPositiveCheckConstraint = "CK_SupplierCreditEntries_Amount_Positive";

    public const string SupplierRefundNumberUniqueIndex = "IX_SupplierRefunds_RefundNumber";
    public const string SupplierRefundSupplierDateIndex = "IX_SupplierRefunds_SupplierId_RefundDate";
    public const string SupplierRefundAmountPositiveCheckConstraint = "CK_SupplierRefunds_Amount_Positive";
}
