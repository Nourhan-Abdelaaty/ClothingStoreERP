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
