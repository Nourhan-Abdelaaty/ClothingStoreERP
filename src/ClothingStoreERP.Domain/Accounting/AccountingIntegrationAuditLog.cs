namespace ClothingStoreERP.Domain.Accounting;

public enum AccountingIntegrationAuditAction
{
    Activated = 1,
    Deactivated = 2
}

public sealed class AccountingIntegrationAuditLog
{
    public const int ReasonMaxLength = 500;
    public const int ReadinessSummaryMaxLength = 2000;
    public const int UserIdMaxLength = 450;

    private AccountingIntegrationAuditLog()
    {
        ReadinessSummary = string.Empty;
        PerformedByUserId = null!;
    }

    private AccountingIntegrationAuditLog(
        Guid id,
        AccountingIntegrationAuditAction action,
        bool previousPurchasingActive,
        bool previousSalesActive,
        bool previousInventoryActive,
        bool newPurchasingActive,
        bool newSalesActive,
        bool newInventoryActive,
        DateOnly? cutoverDateSnapshot,
        string readinessSummary,
        string? reason,
        DateTimeOffset performedAtUtc,
        string performedByUserId)
    {
        Id = id;
        Action = action;
        PreviousPurchasingActive = previousPurchasingActive;
        PreviousSalesActive = previousSalesActive;
        PreviousInventoryActive = previousInventoryActive;
        NewPurchasingActive = newPurchasingActive;
        NewSalesActive = newSalesActive;
        NewInventoryActive = newInventoryActive;
        CutoverDateSnapshot = cutoverDateSnapshot;
        ReadinessSummary = readinessSummary;
        Reason = reason;
        PerformedAtUtc = performedAtUtc;
        PerformedByUserId = performedByUserId;
    }

    public Guid Id { get; private set; }

    public AccountingIntegrationAuditAction Action { get; private set; }

    public bool PreviousPurchasingActive { get; private set; }

    public bool PreviousSalesActive { get; private set; }

    public bool PreviousInventoryActive { get; private set; }

    public bool NewPurchasingActive { get; private set; }

    public bool NewSalesActive { get; private set; }

    public bool NewInventoryActive { get; private set; }

    public DateOnly? CutoverDateSnapshot { get; private set; }

    public string ReadinessSummary { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset PerformedAtUtc { get; private set; }

    public string PerformedByUserId { get; private set; }

    public static AccountingIntegrationAuditLog Create(
        bool previousPurchasingActive,
        bool previousSalesActive,
        bool previousInventoryActive,
        bool newPurchasingActive,
        bool newSalesActive,
        bool newInventoryActive,
        DateOnly? cutoverDateSnapshot,
        string readinessSummary,
        DateTimeOffset performedAtUtc,
        string performedByUserId,
        string? reason = null)
    {
        if (newPurchasingActive != newSalesActive || newSalesActive != newInventoryActive)
        {
            throw new InvalidOperationException("Accounting integration flags must all be active or all be inactive.");
        }

        if (previousPurchasingActive == newPurchasingActive
            && previousSalesActive == newSalesActive
            && previousInventoryActive == newInventoryActive)
        {
            throw new InvalidOperationException("Cannot create an audit log entry when integration flag values did not change.");
        }

        if (newPurchasingActive && !cutoverDateSnapshot.HasValue)
        {
            throw new InvalidOperationException("Cutover date snapshot is required when activating accounting integration.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(performedByUserId);
        var trimmedUserId = performedByUserId.Trim();
        if (trimmedUserId.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", nameof(performedByUserId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(readinessSummary);
        var trimmedSummary = readinessSummary.Trim();
        if (trimmedSummary.Length > ReadinessSummaryMaxLength)
        {
            trimmedSummary = trimmedSummary[..ReadinessSummaryMaxLength];
        }

        string? normalizedReason = null;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            normalizedReason = reason.Trim();
            if (normalizedReason.Length > ReasonMaxLength)
            {
                throw new ArgumentException($"Reason cannot exceed {ReasonMaxLength} characters.", nameof(reason));
            }
        }

        var action = newPurchasingActive
            ? AccountingIntegrationAuditAction.Activated
            : AccountingIntegrationAuditAction.Deactivated;

        return new AccountingIntegrationAuditLog(
            Guid.NewGuid(),
            action,
            previousPurchasingActive,
            previousSalesActive,
            previousInventoryActive,
            newPurchasingActive,
            newSalesActive,
            newInventoryActive,
            cutoverDateSnapshot,
            trimmedSummary,
            normalizedReason,
            performedAtUtc,
            trimmedUserId);
    }
}
