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

    /// <summary>
    /// Deterministically allocates a discount across positive line amounts using the
    /// largest-remainder (Hamilton) method in integer piasters (0.01 units).
    /// Guarantees for every line: 0 &lt;= share &lt;= lineAmount,
    /// and Sum(share) == min(discountAmount, Sum(positive lineAmounts)).
    /// Tie-breaking uses ascending LineId so results are independent of database load order.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> AllocateProportionalDiscount(
        IReadOnlyList<(Guid LineId, decimal Amount)> lines,
        decimal discountAmount)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var result = new Dictionary<Guid, decimal>(lines.Count);
        if (lines.Count == 0)
        {
            return result;
        }

        if (discountAmount < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(discountAmount), "Discount amount cannot be negative.");
        }

        var ordered = lines
            .OrderBy(l => l.LineId)
            .ToList();

        var totalPositive = 0m;
        foreach (var line in ordered)
        {
            var rounded = Round2(line.Amount);
            if (rounded > 0m)
            {
                totalPositive += rounded;
            }
            else
            {
                result[line.LineId] = 0m;
            }
        }

        var roundedDiscount = Round2(discountAmount);
        if (roundedDiscount == 0m || totalPositive == 0m)
        {
            foreach (var line in ordered)
            {
                result[line.LineId] = 0m;
            }

            return result;
        }

        if (roundedDiscount >= totalPositive)
        {
            foreach (var line in ordered)
            {
                var rounded = Round2(line.Amount);
                result[line.LineId] = rounded > 0m ? rounded : 0m;
            }

            return result;
        }

        var targetPiasters = Math.Round(roundedDiscount * 100m, 0, MidpointRounding.AwayFromZero);
        var entries = new List<(Guid LineId, decimal LinePiasters, decimal FloorPiasters, decimal Remainder)>(ordered.Count);
        var allocatedFloorPiasters = 0m;

        foreach (var line in ordered)
        {
            var roundedLine = Round2(line.Amount);
            if (roundedLine <= 0m)
            {
                continue;
            }

            var linePiasters = Math.Round(roundedLine * 100m, 0, MidpointRounding.AwayFromZero);
            var exactQuota = targetPiasters <= 1_000_000_000_000m && roundedLine <= 1_000_000_000_000m
                ? targetPiasters * roundedLine / totalPositive
                : targetPiasters * (roundedLine / totalPositive);

            var floor = decimal.Floor(exactQuota);
            decimal remainder;
            if (floor >= linePiasters)
            {
                floor = linePiasters;
                remainder = 0m;
            }
            else
            {
                remainder = exactQuota - floor;
            }

            entries.Add((line.LineId, linePiasters, floor, remainder));
            allocatedFloorPiasters += floor;
        }

        var shares = new Dictionary<Guid, decimal>(entries.Count);
        foreach (var entry in entries)
        {
            shares[entry.LineId] = entry.FloorPiasters;
        }

        var leftover = targetPiasters - allocatedFloorPiasters;
        if (leftover > 0m)
        {
            var byRemainder = entries
                .Where(e => e.FloorPiasters < e.LinePiasters)
                .OrderByDescending(e => e.Remainder)
                .ThenByDescending(e => e.LineId);

            foreach (var entry in byRemainder)
            {
                if (leftover <= 0m)
                {
                    break;
                }

                shares[entry.LineId] += 1m;
                leftover -= 1m;
            }
        }

        foreach (var kvp in shares)
        {
            result[kvp.Key] = kvp.Value / 100m;
        }

        return result;
    }
}
