namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Sales;

internal static class SalesModelConstants
{
    public const string NormalizedNameColumn = "NormalizedName";
    public const string NormalizedComparisonCollation = "Latin1_General_100_BIN2";
    public const string RowVersionColumn = "RowVersion";

    public const string CustomersTable = "Customers";
    public const string SalesInvoicesTable = "SalesInvoices";
    public const string SalesInvoiceLinesTable = "SalesInvoiceLines";
    public const string SalesPaymentsTable = "SalesPayments";
    public const string SalesPaymentMethodLinesTable = "SalesPaymentMethodLines";
    public const string SalesReturnsTable = "SalesReturns";
    public const string SalesReturnLinesTable = "SalesReturnLines";
    public const string CustomerCreditEntriesTable = "CustomerCreditEntries";

    public const string CustomerNormalizedNameUniqueIndex = "UX_Customers_NormalizedName";
    public const string SalesInvoiceNumberUniqueIndex = "UX_SalesInvoices_InvoiceNumber";
    public const string SalesInvoiceCustomerDateIndex = "IX_SalesInvoices_CustomerId_InvoiceDate";
    public const string SalesInvoiceStatusDateIndex = "IX_SalesInvoices_Status_InvoiceDate";
    public const string SalesInvoiceExchangeReturnIndex = "IX_SalesInvoices_ExchangeForReturnId";
    public const string SalesInvoiceLineInvoiceVariantUniqueIndex = "UX_SalesInvoiceLines_SalesInvoiceId_ProductVariantId";
    public const string SalesPaymentNumberUniqueIndex = "UX_SalesPayments_PaymentNumber";
    public const string SalesPaymentInvoiceStatusIndex = "IX_SalesPayments_SalesInvoiceId_Status";
    public const string SalesPaymentCustomerDateIndex = "IX_SalesPayments_CustomerId_PaymentDate";
    public const string SalesReturnNumberUniqueIndex = "UX_SalesReturns_ReturnNumber";
    public const string SalesReturnInvoiceDateIndex = "IX_SalesReturns_SalesInvoiceId_ReturnDate";
    public const string SalesReturnExchangeInvoiceIndex = "IX_SalesReturns_ExchangeSalesInvoiceId";
    public const string SalesReturnLineReturnInvoiceLineUniqueIndex = "UX_SalesReturnLines_SalesReturnId_SalesInvoiceLineId";
    public const string CustomerCreditEntryCustomerDateIndex = "IX_CustomerCreditEntries_CustomerId_OccurredAtUtc";
    public const string CustomerCreditEntryPaymentTypeUniqueIndex = "UX_CustomerCreditEntries_SalesPaymentId_EntryType";
    public const string CustomerCreditEntryReturnTypeUniqueIndex = "UX_CustomerCreditEntries_SalesReturnId_EntryType";

    public const string CustomerCreditLimitNonNegativeCheckConstraint = "CK_Customers_CreditLimit_NonNegative";
    public const string SalesInvoiceSubtotalNonNegativeCheckConstraint = "CK_SalesInvoices_Subtotal_NonNegative";
    public const string SalesInvoiceDiscountNonNegativeCheckConstraint = "CK_SalesInvoices_DiscountAmount_NonNegative";
    public const string SalesInvoiceDiscountWithinSubtotalCheckConstraint = "CK_SalesInvoices_DiscountAmount_WithinSubtotal";
    public const string SalesInvoiceFinalTotalNonNegativeCheckConstraint = "CK_SalesInvoices_FinalTotal_NonNegative";
    public const string SalesInvoiceCreditRequiresCustomerCheckConstraint = "CK_SalesInvoices_CreditRequiresCustomer";
    public const string SalesInvoiceLineQuantityPositiveCheckConstraint = "CK_SalesInvoiceLines_Quantity_Positive";
    public const string SalesInvoiceLineUnitPriceNonNegativeCheckConstraint = "CK_SalesInvoiceLines_UnitPrice_NonNegative";
    public const string SalesInvoiceLineDiscountNonNegativeCheckConstraint = "CK_SalesInvoiceLines_LineDiscountAmount_NonNegative";
    public const string SalesInvoiceLineDiscountWithinGrossCheckConstraint = "CK_SalesInvoiceLines_LineDiscountAmount_WithinGross";
    public const string SalesInvoiceLineNetNonNegativeCheckConstraint = "CK_SalesInvoiceLines_NetLineTotal_NonNegative";
    public const string SalesPaymentTotalPositiveCheckConstraint = "CK_SalesPayments_TotalAmount_Positive";
    public const string SalesPaymentMethodLineAmountPositiveCheckConstraint = "CK_SalesPaymentMethodLines_Amount_Positive";
    public const string SalesReturnTotalNonNegativeCheckConstraint = "CK_SalesReturns_TotalReturnAmount_NonNegative";
    public const string SalesReturnCashRefundNonNegativeCheckConstraint = "CK_SalesReturns_CashRefundAmount_NonNegative";
    public const string SalesReturnCustomerCreditNonNegativeCheckConstraint = "CK_SalesReturns_CustomerCreditAmount_NonNegative";
    public const string SalesReturnBalanceReductionNonNegativeCheckConstraint = "CK_SalesReturns_BalanceReductionAmount_NonNegative";
    public const string SalesReturnWalkInNoCreditCheckConstraint = "CK_SalesReturns_WalkInNoCustomerCredit";
    public const string CustomerCreditEntryAmountPositiveCheckConstraint = "CK_CustomerCreditEntries_Amount_Positive";
}
