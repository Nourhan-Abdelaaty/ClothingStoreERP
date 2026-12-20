namespace ClothingStoreERP.Domain.Inventory;

public static class QuantityValidation
{
    public const int MaxScale = 3;
    public const decimal MaxValue = 999_999_999_999_999.999m;

    public static bool HasValidScale(decimal quantity)
    {
        var scale = (decimal.GetBits(quantity)[3] >> 16) & 0xff;
        return scale <= MaxScale;
    }

    public static void EnsureValidScale(decimal quantity, string paramName)
    {
        if (!HasValidScale(quantity))
        {
            throw new ArgumentException("Quantity supports at most three decimal places.", paramName);
        }
    }

    public static void EnsureNonNegative(decimal quantity, string paramName)
    {
        if (quantity < 0m)
        {
            throw new ArgumentOutOfRangeException(paramName, "Quantity cannot be negative.");
        }

        EnsureValidScale(quantity, paramName);

        if (quantity > MaxValue)
        {
            throw new ArgumentOutOfRangeException(paramName, "Quantity exceeds the maximum supported decimal(18,3) value.");
        }
    }

    public static void EnsurePositive(decimal quantity, string paramName)
    {
        if (quantity <= 0m)
        {
            throw new ArgumentOutOfRangeException(paramName, "Quantity must be greater than zero.");
        }

        EnsureValidScale(quantity, paramName);

        if (quantity > MaxValue)
        {
            throw new ArgumentOutOfRangeException(paramName, "Quantity exceeds the maximum supported decimal(18,3) value.");
        }
    }
}
