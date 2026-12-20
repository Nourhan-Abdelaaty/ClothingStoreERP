namespace ClothingStoreERP.Domain.Purchasing;

public static class MoneyValidation
{
    public const int MaxScale = 2;
    public const decimal MaxValue = 9_999_999_999_999_999.99m;

    public static bool HasValidScale(decimal amount)
    {
        var scale = (decimal.GetBits(amount)[3] >> 16) & 0xff;
        return scale <= MaxScale;
    }

    public static void EnsureValidScale(decimal amount, string paramName)
    {
        if (!HasValidScale(amount))
        {
            throw new ArgumentException("Monetary values support at most two decimal places.", paramName);
        }
    }

    public static void EnsureNonNegative(decimal amount, string paramName)
    {
        if (amount < 0m)
        {
            throw new ArgumentOutOfRangeException(paramName, "Amount cannot be negative.");
        }

        EnsureValidScale(amount, paramName);

        if (amount > MaxValue)
        {
            throw new ArgumentOutOfRangeException(paramName, "Amount exceeds the maximum supported decimal(18,2) value.");
        }
    }

    public static void EnsurePositive(decimal amount, string paramName)
    {
        if (amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(paramName, "Amount must be greater than zero.");
        }

        EnsureValidScale(amount, paramName);

        if (amount > MaxValue)
        {
            throw new ArgumentOutOfRangeException(paramName, "Amount exceeds the maximum supported decimal(18,2) value.");
        }
    }

    public static decimal Round2(decimal value)
    {
        return Math.Round(value, MaxScale, MidpointRounding.AwayFromZero);
    }
}
