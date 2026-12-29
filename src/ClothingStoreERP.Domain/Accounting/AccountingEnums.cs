namespace ClothingStoreERP.Domain.Accounting;

public enum AccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5
}

public enum NormalBalance
{
    Debit = 1,
    Credit = 2
}

public enum AccountingPeriodStatus
{
    Open = 1,
    Closed = 2
}

public enum PeriodAuditAction
{
    Created = 1,
    Closed = 2,
    Reopened = 3
}

public enum JournalEntryType
{
    Manual = 1,
    Automatic = 2,
    OpeningBalance = 3,
    Reversal = 4,
    Closing = 5
}

public enum JournalEntryStatus
{
    Draft = 1,
    Posted = 2,
    Cancelled = 3
}

public enum DiscountPostingRole
{
    None = 0,
    Recognition = 1,
    Allocation = 2,
    Reversal = 3
}

public enum OpeningBalanceSubledgerType
{
    GeneralLedger = 1,
    Customer = 2,
    Supplier = 3,
    Inventory = 4,
    CustomerCredit = 5,
    SupplierCredit = 6
}
