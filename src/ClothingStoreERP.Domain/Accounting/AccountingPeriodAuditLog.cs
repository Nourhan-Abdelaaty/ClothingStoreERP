namespace ClothingStoreERP.Domain.Accounting;

public sealed class AccountingPeriodAuditLog
{
    public const int ReasonMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private AccountingPeriodAuditLog()
    {
        PerformedByUserId = null!;
    }

    private AccountingPeriodAuditLog(
        Guid id,
        Guid accountingPeriodId,
        PeriodAuditAction action,
        string? reason,
        DateTimeOffset performedAtUtc,
        string performedByUserId)
    {
        Id = id;
        AccountingPeriodId = accountingPeriodId;
        Action = action;
        Reason = reason;
        PerformedAtUtc = performedAtUtc;
        PerformedByUserId = performedByUserId;
    }

    public Guid Id { get; private set; }

    public Guid AccountingPeriodId { get; private set; }

    public PeriodAuditAction Action { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset PerformedAtUtc { get; private set; }

    public string PerformedByUserId { get; private set; }

    public static AccountingPeriodAuditLog Create(
        Guid accountingPeriodId,
        PeriodAuditAction action,
        DateTimeOffset performedAtUtc,
        string performedByUserId,
        string? reason = null)
    {
        if (accountingPeriodId == Guid.Empty)
        {
            throw new ArgumentException("Accounting Period ID cannot be empty.", nameof(accountingPeriodId));
        }

        if (!Enum.IsDefined(action))
        {
            throw new ArgumentOutOfRangeException(nameof(action), "Invalid period audit action.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(performedByUserId);
        var trimmedUserId = performedByUserId.Trim();
        if (trimmedUserId.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", nameof(performedByUserId));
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

        if (action == PeriodAuditAction.Reopened && string.IsNullOrWhiteSpace(normalizedReason))
        {
            throw new ArgumentException("A reopen reason is required when reopening an accounting period.", nameof(reason));
        }

        return new AccountingPeriodAuditLog(
            Guid.NewGuid(),
            accountingPeriodId,
            action,
            normalizedReason,
            performedAtUtc,
            trimmedUserId);
    }
}
