namespace ClothingStoreERP.Domain.Expenses;

/// <summary>
/// Supported immediate payment methods for store operating expenses.
/// Kept separate from Purchasing and Sales payment enums to avoid cross-module coupling.
/// </summary>
public enum ExpensePaymentMethod
{
    Cash = 1,
    BankTransfer = 2,
    VodafoneCash = 3
}

public enum ExpenseStatus
{
    Posted = 1,
    Voided = 2
}
