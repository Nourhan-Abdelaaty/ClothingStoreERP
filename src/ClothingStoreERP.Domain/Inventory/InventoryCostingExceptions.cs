namespace ClothingStoreERP.Domain.Inventory;

public sealed class InvalidInventoryCostStateException : InvalidOperationException
{
    public InvalidInventoryCostStateException(string message)
        : base(message)
    {
    }
}

public sealed class NegativeInventoryValueException : InvalidOperationException
{
    public NegativeInventoryValueException(decimal currentRemainingValue, decimal attemptedDeduction, decimal remainingQuantity)
        : base($"Inventory value would become invalid after deduction. Current value: {currentRemainingValue:F2}, deduction: {attemptedDeduction:F2}, remaining quantity: {remainingQuantity:0.###}.")
    {
        CurrentRemainingValue = currentRemainingValue;
        AttemptedDeduction = attemptedDeduction;
        RemainingQuantity = remainingQuantity;
    }

    public decimal CurrentRemainingValue { get; }
    public decimal AttemptedDeduction { get; }
    public decimal RemainingQuantity { get; }
}

public sealed class CostBasisRequiredException : InvalidOperationException
{
    public CostBasisRequiredException(string message)
        : base(message)
    {
    }
}

public sealed class OriginalCostUnavailableException : InvalidOperationException
{
    public OriginalCostUnavailableException(string message)
        : base(message)
    {
    }
}

public sealed record StockMovementCostResult(
    decimal BalanceAfter,
    decimal UnitCostSnapshot,
    decimal TotalCost,
    decimal ValueBalanceAfter);
