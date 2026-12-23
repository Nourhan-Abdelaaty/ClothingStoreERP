namespace ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;

internal static class AccountingModelConstants
{
    public const string AccountsTable = "Accounts";
    public const string AccountingPeriodsTable = "AccountingPeriods";
    public const string AccountingPeriodAuditLogsTable = "AccountingPeriodAuditLogs";
    public const string AccountingIntegrationAuditLogsTable = "AccountingIntegrationAuditLogs";
    public const string JournalEntriesTable = "JournalEntries";
    public const string JournalEntryLinesTable = "JournalEntryLines";
    public const string JournalNumberSequencesTable = "JournalNumberSequences";
    public const string AccountMappingsTable = "AccountMappings";
    public const string AccountingSettingsTable = "AccountingSettings";
    public const string OpeningBalanceRecordsTable = "OpeningBalanceRecords";

    public const string NormalizedCodeColumn = "NormalizedCode";
    public const string NormalizedMappingKeyColumn = "NormalizedMappingKey";
    public const string RowVersionColumn = "RowVersion";
    public const string BinaryCollation = "Latin1_General_100_BIN2";

    // Accounts
    public const string AccountNormalizedCodeUniqueIndex = "UX_Accounts_NormalizedCode";
    public const string AccountParentIndex = "IX_Accounts_ParentAccountId";

    // AccountingPeriods
    public const string PeriodAnnualUniqueIndex = "UX_AccountingPeriods_FiscalYear_Annual";
    public const string PeriodMonthlyUniqueIndex = "UX_AccountingPeriods_FiscalYear_Month";
    public const string PeriodDateRangeCheckConstraint = "CK_AccountingPeriods_DateRange";
    public const string PeriodMonthRangeCheckConstraint = "CK_AccountingPeriods_MonthRange";

    // Audit Logs
    public const string PeriodAuditPeriodDateIndex = "IX_AccountingPeriodAuditLogs_PeriodId_PerformedAtUtc";
    public const string IntegrationAuditDateIndex = "IX_AccountingIntegrationAuditLogs_PerformedAtUtc";
    public const string IntegrationAuditTargetInvariantCheckConstraint = "CK_AccountingIntegrationAuditLogs_TargetInvariant";

    // JournalEntries
    public const string JournalEntryNumberUniqueIndex = "UX_JournalEntries_EntryNumber";
    public const string JournalEntrySourceIdempotencyUniqueIndex = "UX_JournalEntries_SourceIdempotency";
    public const string JournalEntryReversalOfUniqueIndex = "UX_JournalEntries_ReversalOf";
    public const string JournalEntryDateStatusIndex = "IX_JournalEntries_EntryDate_Status";
    public const string JournalEntryPeriodIndex = "IX_JournalEntries_AccountingPeriodId";
    public const string JournalEntryTotalsCheckConstraint = "CK_JournalEntries_Totals_NonNegative";
    public const string JournalEntryPostedBalancedCheckConstraint = "CK_JournalEntries_PostedBalanced";
    public const string JournalEntryReversalRefCheckConstraint = "CK_JournalEntries_ReversalRef";

    // JournalEntryLines
    public const string JournalEntryLineNumberUniqueIndex = "UX_JournalEntryLines_JournalEntryId_LineNumber";
    public const string JournalEntryLineAccountIndex = "IX_JournalEntryLines_AccountId";
    public const string JournalEntryLineCustomerIndex = "IX_JournalEntryLines_CustomerId";
    public const string JournalEntryLineSupplierIndex = "IX_JournalEntryLines_SupplierId";
    public const string JournalEntryLineNonNegativeCheckConstraint = "CK_JournalEntryLines_Amounts_NonNegative";
    public const string JournalEntryLineSingleSideCheckConstraint = "CK_JournalEntryLines_SingleSide";
    public const string JournalEntryLineTaxNonNegativeCheckConstraint = "CK_JournalEntryLines_TaxAmount_NonNegative";

    // Sequences
    public const string SequenceNonNegativeCheckConstraint = "CK_JournalNumberSequences_LastNumber_NonNegative";

    // Mappings
    public const string AccountMappingKeyUniqueIndex = "UX_AccountMappings_NormalizedMappingKey";

    // Settings
    public const string SettingsSingletonCheckConstraint = "CK_AccountingSettings_Singleton";
    public const string SettingsFiscalYearStartCheckConstraint = "CK_AccountingSettings_FiscalYearStartMonth";
    public const string SettingsCurrencyCheckConstraint = "CK_AccountingSettings_Currency";

    // OpeningBalanceRecords
    public const string OpeningBalanceSubledgerUniqueIndex = "UX_OpeningBalanceRecords_Subledger_Ref_Cutover";
    public const string OpeningBalanceGeneralLedgerUniqueIndex = "UX_OpeningBalanceRecords_GL_Cutover";
    public const string OpeningBalanceReferenceRuleCheckConstraint = "CK_OpeningBalanceRecords_ReferenceRule";
    public const string OpeningBalanceAmountNonNegativeCheckConstraint = "CK_OpeningBalanceRecords_Amount_NonNegative";
}
