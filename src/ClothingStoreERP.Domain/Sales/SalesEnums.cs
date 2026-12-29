namespace ClothingStoreERP.Domain.Sales;

public enum SaleType
{
    Cash = 1,
    Credit = 2
}

public enum SalesInvoiceStatus
{
    Draft = 1,
    Approved = 2,
    Cancelled = 3
}

/// <summary>
/// Sales-specific payment methods. Kept separate from Purchasing's PaymentMethod
/// so CustomerCredit is never exposed as a supplier payment method.
/// </summary>
public enum SalesPaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    VodafoneCash = 3,
    CustomerCredit = 4
}

public enum SalesPaymentStatus
{
    Active = 1,
    Voided = 2
}

public enum SalesReturnType
{
    RefundOnly = 1,
    Exchange = 2
}

public enum SalesReturnStatus
{
    Draft = 1,
    Approved = 2,
    Cancelled = 3
}

public enum CustomerCreditEntryType
{
    ReturnCredit = 1,
    ExchangeCredit = 2,
    PaymentUsage = 3,
    PaymentVoidReversal = 4,
    OpeningBalance = 5
}

public enum CustomerCreditDirection
{
    Credit = 1,
    Debit = 2
}
