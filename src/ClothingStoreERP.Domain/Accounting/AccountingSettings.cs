namespace ClothingStoreERP.Domain.Accounting;

public sealed class AccountingSettings
{
    public const int SingletonId = 1;
    public const string DefaultCurrency = "EGP";
    public const int CalendarFiscalYearStartMonth = 1;
    public const int CurrencyMaxLength = 3;
    public const int UserIdMaxLength = 450;

    private AccountingSettings()
    {
        Currency = DefaultCurrency;
        UpdatedByUserId = null!;
    }

    private AccountingSettings(
        int id,
        DateOnly? cutoverDate,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId)
    {
        Id = id;
        CutoverDate = cutoverDate;
        FiscalYearStartMonth = CalendarFiscalYearStartMonth;
        Currency = DefaultCurrency;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = updatedByUserId;
    }

    public int Id { get; private set; }

    public DateOnly? CutoverDate { get; private set; }

    public int FiscalYearStartMonth { get; private set; }

    public string Currency { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public string UpdatedByUserId { get; private set; }

    public static AccountingSettings CreateDefault(DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        return new AccountingSettings(
            SingletonId,
            cutoverDate: new DateOnly(updatedAtUtc.Year, CalendarFiscalYearStartMonth, 1),
            updatedAtUtc,
            ValidateUserId(updatedByUserId));
    }

    public void SetCutoverDate(DateOnly cutoverDate, DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        if (cutoverDate == default)
        {
            throw new ArgumentException("Cutover date is required.", nameof(cutoverDate));
        }

        if (cutoverDate.Year < AccountingPeriod.MinFiscalYear || cutoverDate.Year > AccountingPeriod.MaxFiscalYear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(cutoverDate),
                $"Cutover date year must be between {AccountingPeriod.MinFiscalYear} and {AccountingPeriod.MaxFiscalYear}.");
        }

        CutoverDate = cutoverDate;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = ValidateUserId(updatedByUserId);
    }

    private static string ValidateUserId(string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var trimmed = userId.Trim();
        if (trimmed.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", nameof(userId));
        }

        return trimmed;
    }
}
