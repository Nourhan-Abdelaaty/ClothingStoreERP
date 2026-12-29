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

    public static void EnsureValidFractionPolicy(decimal quantity, bool allowFractions, string paramName)
    {
        if (!allowFractions && quantity != decimal.Truncate(quantity))
        {
            throw new ArgumentException("Fractional quantities are not allowed for the selected unit of measure.", paramName);
        }
    }

    public static decimal ComputeBaseQuantity(decimal quantity, decimal conversionFactor, string paramName = "quantity")
    {
        EnsurePositive(conversionFactor, nameof(conversionFactor));
        var baseQuantity = Math.Round(quantity * conversionFactor, MaxScale, MidpointRounding.AwayFromZero);
        if (quantity > 0m && baseQuantity == 0m)
        {
            throw new ArgumentOutOfRangeException(paramName, "Converted base quantity rounds to zero; increase the quantity or check the conversion factor.");
        }

        if (baseQuantity > MaxValue)
        {
            throw new ArgumentOutOfRangeException(paramName, "Converted base quantity exceeds the maximum supported decimal(18,3) value.");
        }

        return baseQuantity;
    }
}
