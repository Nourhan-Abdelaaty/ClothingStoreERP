namespace ClothingStoreERP.Application.Accounting;

public enum AccountingIntegrationSetupOutcome
{
    Succeeded,
    ValidationFailed,
    Forbidden,
    Conflict,
    NotFound,
    Failure,
    Cancelled
}

public sealed record AccountingIntegrationSetupError(
    string Code,
    string? Field = null,
    string? Message = null);

public sealed record AccountingIntegrationSetupResult(
    AccountingIntegrationSetupOutcome Outcome,
    IReadOnlyList<AccountingIntegrationSetupError>? Errors = null)
{
    public bool Succeeded => Outcome == AccountingIntegrationSetupOutcome.Succeeded;

    public static AccountingIntegrationSetupResult Success() =>
        new(AccountingIntegrationSetupOutcome.Succeeded);

    public static AccountingIntegrationSetupResult Validation(params AccountingIntegrationSetupError[] errors) =>
        new(AccountingIntegrationSetupOutcome.ValidationFailed, errors);

    public static AccountingIntegrationSetupResult Forbidden(string code, string? message = null) =>
        new(AccountingIntegrationSetupOutcome.Forbidden, [new AccountingIntegrationSetupError(code, null, message)]);

    public static AccountingIntegrationSetupResult NotFound(string code, string? message = null) =>
        new(AccountingIntegrationSetupOutcome.NotFound, [new AccountingIntegrationSetupError(code, null, message)]);

    public static AccountingIntegrationSetupResult Conflict(string code, string? field = null, string? message = null) =>
        new(AccountingIntegrationSetupOutcome.Conflict, [new AccountingIntegrationSetupError(code, field, message)]);

    public static AccountingIntegrationSetupResult Failure(string code, string? message = null) =>
        new(AccountingIntegrationSetupOutcome.Failure, [new AccountingIntegrationSetupError(code, null, message)]);

    public static AccountingIntegrationSetupResult Cancelled() =>
        new(AccountingIntegrationSetupOutcome.Cancelled);
}

public sealed record AccountingIntegrationSetupResult<T>(
    AccountingIntegrationSetupOutcome Outcome,
    T? Value = default,
    IReadOnlyList<AccountingIntegrationSetupError>? Errors = null)
{
    public bool Succeeded => Outcome == AccountingIntegrationSetupOutcome.Succeeded;

    public static AccountingIntegrationSetupResult<T> Success(T value) =>
        new(AccountingIntegrationSetupOutcome.Succeeded, value);

    public static AccountingIntegrationSetupResult<T> NotFound(string code, string? message = null) =>
        new(AccountingIntegrationSetupOutcome.NotFound, default, [new AccountingIntegrationSetupError(code, null, message)]);

    public static AccountingIntegrationSetupResult<T> Failure(string code, string? message = null) =>
        new(AccountingIntegrationSetupOutcome.Failure, default, [new AccountingIntegrationSetupError(code, null, message)]);

    public static AccountingIntegrationSetupResult<T> Cancelled() =>
        new(AccountingIntegrationSetupOutcome.Cancelled);
}

public sealed record AccountingIntegrationMappingIssueDto(
    string MappingKey,
    string IssueCode);

public sealed record AccountingIntegrationDocumentSummaryDto(
    string DocumentType,
    int Count,
    DateOnly? EarliestDate,
    DateOnly? LatestDate,
    int PostCutoverCount);

public sealed record AccountingIntegrationModuleStatusDto(
    string ModuleKey,
    bool IsActive,
    int PostedJournalEntryCount,
    int OperationalDocumentCount,
    DateOnly? EarliestDocumentDate,
    DateOnly? LatestDocumentDate,
    int PostCutoverDocumentCount,
    IReadOnlyList<AccountingIntegrationDocumentSummaryDto> DocumentBreakdown,
    IReadOnlyList<AccountingIntegrationMappingIssueDto> MappingIssues,
    bool IsReadyForActivation,
    IReadOnlyList<string> BlockingCodes);

public sealed record AccountingIntegrationAuditLogDto(
    Guid Id,
    int Action,
    bool PreviousPurchasingActive,
    bool PreviousSalesActive,
    bool PreviousInventoryActive,
    bool NewPurchasingActive,
    bool NewSalesActive,
    bool NewInventoryActive,
    DateOnly? CutoverDateSnapshot,
    string ReadinessSummary,
    string? Reason,
    DateTimeOffset PerformedAtUtc,
    string PerformedByUserId);

public sealed record AccountingIntegrationReadinessDto(
    bool HasSettingsRow,
    DateOnly? CutoverDate,
    bool HasCutoverDate,
    bool CutoverAnnualPeriodOpen,
    bool CutoverMonthlyPeriodOpen,
    DateOnly CurrentUtcDate,
    bool CurrentAnnualPeriodOpen,
    bool CurrentMonthlyPeriodOpen,
    bool IsPurchasingActive,
    bool IsSalesActive,
    bool IsInventoryActive,
    string RowVersionBase64,
    IReadOnlyList<AccountingIntegrationMappingIssueDto> FoundationMappingIssues,
    IReadOnlyList<AccountingIntegrationModuleStatusDto> Modules,
    IReadOnlyList<string> GlobalActivationBlockingCodes,
    IReadOnlyList<string> GlobalDeactivationBlockingCodes,
    bool CanActivateAll,
    bool CanDeactivateAll,
    IReadOnlyList<AccountingIntegrationAuditLogDto> RecentAuditLogs)
{
    public bool AllActive => IsPurchasingActive && IsSalesActive && IsInventoryActive;

    public bool AllInactive => !IsPurchasingActive && !IsSalesActive && !IsInventoryActive;

    public bool IsMixedState => !AllActive && !AllInactive;
}

public sealed record UpdateAccountingIntegrationFlagsInput(
    bool PurchasingActive,
    bool SalesActive,
    bool InventoryActive,
    string RowVersionBase64,
    bool Confirmed,
    string? Reason = null);

public interface IAccountingIntegrationSetupWorkflow
{
    Task<AccountingIntegrationSetupResult<AccountingIntegrationReadinessDto>> GetReadinessAsync(
        CancellationToken cancellationToken = default);

    Task<AccountingIntegrationSetupResult> UpdateFlagsAsync(
        UpdateAccountingIntegrationFlagsInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default);
}
