namespace ClothingStoreERP.Domain.Purchasing;

public enum PurchaseInvoiceStatus
{
    Draft = 1,
    Approved = 2,
    Cancelled = 3
}

public enum DiscountType
{
    None = 0,
    FixedAmount = 1,
    Percentage = 2
}

public enum PaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    VodafoneCash = 3
}

public enum SupplierPaymentStatus
{
    Active = 1,
    Voided = 2
}

public enum PurchaseReturnStatus
{
    Draft = 1,
    Approved = 2,
    Cancelled = 3
}

public enum SupplierRefundStatus
{
    Active = 1,
    Voided = 2
}

public enum SupplierCreditEntryType
{
    ReturnOverpaymentCredit = 1,
    InvoiceSettlement = 2,
    RefundPayout = 3,
    OpeningBalance = 4,
    RefundVoidReversal = 5
}

public enum SupplierCreditDirection
{
    Credit = 1,
    Debit = 2
}
