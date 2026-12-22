namespace ClothingStoreERP.Domain.Accounting;

public sealed class JournalNumberSequence
{
    private JournalNumberSequence()
    {
    }

    private JournalNumberSequence(int fiscalYear, int lastNumber, DateTimeOffset updatedAtUtc)
    {
        FiscalYear = fiscalYear;
        LastNumber = lastNumber;
        UpdatedAtUtc = updatedAtUtc;
    }

    public int FiscalYear { get; private set; }

    public int LastNumber { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static JournalNumberSequence Create(int fiscalYear, DateTimeOffset updatedAtUtc)
    {
        if (fiscalYear < AccountingPeriod.MinFiscalYear || fiscalYear > AccountingPeriod.MaxFiscalYear)
        {
            throw new ArgumentOutOfRangeException(
                nameof(fiscalYear),
                $"Fiscal year must be between {AccountingPeriod.MinFiscalYear} and {AccountingPeriod.MaxFiscalYear}.");
        }

        return new JournalNumberSequence(fiscalYear, lastNumber: 0, updatedAtUtc);
    }

    public string AllocateNext(DateTimeOffset updatedAtUtc)
    {
        if (LastNumber == int.MaxValue)
        {
            throw new InvalidOperationException($"Journal number sequence overflow for fiscal year {FiscalYear}.");
        }

        LastNumber += 1;
        UpdatedAtUtc = updatedAtUtc;
        return JournalEntry.FormatEntryNumber(FiscalYear, LastNumber);
    }
}
