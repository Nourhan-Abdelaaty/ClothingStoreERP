namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Expenses;

internal static class ExpenseModelConstants
{
    public const string ExpensesTable = "Expenses";

    public const string ExpenseNumberUniqueIndex = "UX_Expenses_ExpenseNumber";
    public const string ExpenseDateStatusIndex = "IX_Expenses_ExpenseDate_Status";
    public const string ExpenseAccountDateIndex = "IX_Expenses_ExpenseAccountId_ExpenseDate";
    public const string ExpenseJournalEntryIndex = "IX_Expenses_JournalEntryId";
    public const string ExpenseReversalJournalEntryIndex = "IX_Expenses_ReversalJournalEntryId";
    public const string ExpenseAmountPositiveCheckConstraint = "CK_Expenses_Amount_Positive";
}
