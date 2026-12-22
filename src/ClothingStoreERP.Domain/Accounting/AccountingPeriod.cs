namespace ClothingStoreERP.Domain.Accounting;

public sealed class AccountingPeriod
{
    public const int MinFiscalYear = 2000;
    public const int MaxFiscalYear = 9999;
    public const int ReopenReasonMaxLength = AccountingPeriodAuditLog.ReasonMaxLength;
    public const int UserIdMaxLength = 450;

    private AccountingPeriod()
    {
    }

    private AccountingPeriod(
        Guid id,
        int fiscalYear,
        int? month,
        Guid? parentAnnualPeriodId,
        DateOnly startDate,
        DateOnly endDate)
    {
        Id = id;
        FiscalYear = fiscalYear;
        Month = month;
        ParentAnnualPeriodId = parentAnnualPeriodId;
        StartDate = startDate;
        EndDate = endDate;
        Status = AccountingPeriodStatus.Open;
    }

    public Guid Id { get; private set; }

    public int FiscalYear { get; private set; }

    /// <summary>
    /// Null for Annual periods; 1..12 for Monthly periods (calendar year per ACC-OQ-05).
    /// </summary>
    public int? Month { get; private set; }

    public Guid? ParentAnnualPeriodId { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly EndDate { get; private set; }

    public AccountingPeriodStatus Status { get; private set; }

    public DateTimeOffset? ClosedAtUtc { get; private set; }

    public string? ClosedByUserId { get; private set; }

    public DateTimeOffset? ReopenedAtUtc { get; private set; }

    public string? ReopenedByUserId { get; private set; }

    public string? LastReopenReason { get; private set; }

    public bool IsAnnual => !Month.HasValue;

    public bool IsOpen => Status == AccountingPeriodStatus.Open;

    public bool ContainsDate(DateOnly date)
    {
        return date >= StartDate && date <= EndDate;
    }

    public static (AccountingPeriod Period, AccountingPeriodAuditLog AuditLog) CreateAnnual(
        Guid id,
        int fiscalYear,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Period ID cannot be empty.", nameof(id));
        }

        ValidateFiscalYear(fiscalYear);
        var normalizedUserId = ValidateUserId(createdByUserId, nameof(createdByUserId));

        // Approved ACC-OQ-05: Calendar fiscal year January 1 - December 31.
        var startDate = new DateOnly(fiscalYear, 1, 1);
        var endDate = new DateOnly(fiscalYear, 12, 31);

        var period = new AccountingPeriod(
            id,
            fiscalYear,
            month: null,
            parentAnnualPeriodId: null,
            startDate,
            endDate);

        var auditLog = AccountingPeriodAuditLog.Create(
            id,
            PeriodAuditAction.Created,
            createdAtUtc,
            normalizedUserId,
            $"Annual period {fiscalYear} created.");

        return (period, auditLog);
    }

    public static (AccountingPeriod Period, AccountingPeriodAuditLog AuditLog) CreateMonthly(
        Guid id,
        int fiscalYear,
        int month,
        Guid parentAnnualPeriodId,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Period ID cannot be empty.", nameof(id));
        }

        ValidateFiscalYear(fiscalYear);
        if (month < 1 || month > 12)
        {
            throw new ArgumentOutOfRangeException(nameof(month), "Month must be between 1 and 12.");
        }

        if (parentAnnualPeriodId == Guid.Empty)
        {
            throw new ArgumentException("Parent annual period ID cannot be empty.", nameof(parentAnnualPeriodId));
        }

        var normalizedUserId = ValidateUserId(createdByUserId, nameof(createdByUserId));

        var startDate = new DateOnly(fiscalYear, month, 1);
        var endDate = new DateOnly(fiscalYear, month, DateTime.DaysInMonth(fiscalYear, month));

        var period = new AccountingPeriod(
            id,
            fiscalYear,
            month,
            parentAnnualPeriodId,
            startDate,
            endDate);

        var auditLog = AccountingPeriodAuditLog.Create(
            id,
            PeriodAuditAction.Created,
            createdAtUtc,
            normalizedUserId,
            $"Monthly period {fiscalYear}-{month:D2} created.");

        return (period, auditLog);
    }

    public AccountingPeriodAuditLog Close(
        bool hasOpenMonthlyPeriods,
        DateTimeOffset closedAtUtc,
        string closedByUserId,
        string? notes = null)
    {
        var normalizedUserId = ValidateUserId(closedByUserId, nameof(closedByUserId));

        if (Status == AccountingPeriodStatus.Closed)
        {
            throw new InvalidOperationException("Accounting period is already closed.");
        }

        if (IsAnnual && hasOpenMonthlyPeriods)
        {
            throw new InvalidOperationException(
                $"Annual period {FiscalYear} cannot be closed while one or more monthly periods remain open.");
        }

        Status = AccountingPeriodStatus.Closed;
        ClosedAtUtc = closedAtUtc;
        ClosedByUserId = normalizedUserId;

        return AccountingPeriodAuditLog.Create(
            Id,
            PeriodAuditAction.Closed,
            closedAtUtc,
            normalizedUserId,
            notes);
    }

    public AccountingPeriodAuditLog Reopen(
        string reason,
        bool isParentAnnualClosed,
        DateTimeOffset reopenedAtUtc,
        string reopenedByUserId)
    {
        var normalizedUserId = ValidateUserId(reopenedByUserId, nameof(reopenedByUserId));

        if (Status == AccountingPeriodStatus.Open)
        {
            throw new InvalidOperationException("Accounting period is already open.");
        }

        if (!IsAnnual && isParentAnnualClosed)
        {
            throw new InvalidOperationException(
                $"Monthly period {FiscalYear}-{Month:D2} cannot be reopened while annual period {FiscalYear} is closed.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var trimmedReason = reason.Trim();
        if (trimmedReason.Length > ReopenReasonMaxLength)
        {
            throw new ArgumentException($"Reopen reason cannot exceed {ReopenReasonMaxLength} characters.", nameof(reason));
        }

        Status = AccountingPeriodStatus.Open;
        ReopenedAtUtc = reopenedAtUtc;
        ReopenedByUserId = normalizedUserId;
        LastReopenReason = trimmedReason;

        return AccountingPeriodAuditLog.Create(
            Id,
            PeriodAuditAction.Reopened,
            reopenedAtUtc,
            normalizedUserId,
            trimmedReason);
    }

    private static void ValidateFiscalYear(int fiscalYear)
    {
        if (fiscalYear < MinFiscalYear || fiscalYear > MaxFiscalYear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fiscalYear),
                $"Fiscal year must be between {MinFiscalYear} and {MaxFiscalYear}.");
        }
    }

    private static string ValidateUserId(string userId, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId, paramName);
        var trimmed = userId.Trim();
        if (trimmed.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", paramName);
        }

        return trimmed;
    }
}
