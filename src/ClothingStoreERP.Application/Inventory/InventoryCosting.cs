using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Inventory;

/// <summary>
/// Single cohesive MWAC costing helper shared across Inventory, Purchasing, and Sales (Phase 7).
/// Eliminates duplicated discount-proration, residual-absorption, and cost-reversal logic.
/// </summary>
public static class InventoryCosting
{
    /// <summary>
    /// Prorates a purchase invoice's net discounted FinalTotal across accepted lines using
    /// deterministic largest-remainder (Hamilton) allocation sorted by LineId.
    /// Guarantees 0 &lt;= NetCost &lt;= LineTotal for every line and Sum(NetCost) == FinalTotal exactly.
    /// </summary>
    public static IReadOnlyDictionary<Guid, decimal> ProratePurchaseInvoiceNetCosts(
        IReadOnlyList<(Guid LineId, decimal LineTotal)> acceptedLines,
        decimal invoiceSubtotal,
        decimal invoiceDiscountAmount,
        decimal invoiceFinalTotal)
    {
        ArgumentNullException.ThrowIfNull(acceptedLines);
        var result = new Dictionary<Guid, decimal>(acceptedLines.Count);
        if (acceptedLines.Count == 0)
        {
            return result;
        }

        if (invoiceDiscountAmount < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(invoiceDiscountAmount), "Invoice discount cannot be negative.");
        }

        if (invoiceFinalTotal < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(invoiceFinalTotal), "Invoice final total cannot be negative.");
        }

        if (invoiceDiscountAmount == 0m)
        {
            foreach (var line in acceptedLines)
            {
                result[line.LineId] = MoneyValidation.Round2(line.LineTotal);
            }

            return result;
        }

        if (invoiceSubtotal <= 0m)
        {
            throw new InvalidOperationException("Invoice subtotal must be positive when prorating an invoice-level discount.");
        }

        var sumPositive = acceptedLines
            .Where(l => l.LineTotal > 0m)
            .Sum(l => MoneyValidation.Round2(l.LineTotal));

        var roundedFinalTotal = MoneyValidation.Round2(invoiceFinalTotal);
        if (roundedFinalTotal > sumPositive)
        {
            throw new InvalidOperationException("Invoice final total cannot exceed the sum of accepted line totals.");
        }

        var discountToAllocate = MoneyValidation.Round2(sumPositive - roundedFinalTotal);
        var discountShares = MoneyValidation.AllocateProportionalDiscount(acceptedLines, discountToAllocate);

        foreach (var line in acceptedLines)
        {
            var roundedLine = MoneyValidation.Round2(line.LineTotal);
            if (roundedLine <= 0m)
            {
                result[line.LineId] = 0m;
                continue;
            }

            var share = discountShares[line.LineId];
            var netCost = MoneyValidation.Round2(roundedLine - share);
            result[line.LineId] = netCost;
        }

        return result;
    }

    /// <summary>
    /// Computes the exact original COGS reversal for a Sales Return line using the original SalesInvoiceLine.CogsAmount.
    /// Final remaining return of the line absorbs any penny residual so cumulative reversed COGS equals original CogsAmount.
    /// Blocks with OriginalCostUnavailableException if the original sale has no captured CogsAmount.
    /// </summary>
    public static decimal ComputeSalesReturnReversedCogs(
        decimal? originalLineCogsAmount,
        decimal originalLineQuantity,
        decimal alreadyReturnedQuantity,
        decimal previouslyReversedCogs,
        decimal currentReturnQuantity)
    {
        if (!originalLineCogsAmount.HasValue)
        {
            throw new OriginalCostUnavailableException(
                "Original sale line does not have a captured COGS amount. Cannot silently fall back to current MWAC.");
        }

        if (originalLineQuantity <= 0m || currentReturnQuantity <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(currentReturnQuantity), "Quantities must be positive.");
        }

        var totalReturnedAfter = alreadyReturnedQuantity + currentReturnQuantity;
        if (totalReturnedAfter > originalLineQuantity)
        {
            throw new InvalidOperationException("Return quantity exceeds original sold quantity.");
        }

        var remainingCogs = MoneyValidation.Round2(originalLineCogsAmount.Value - previouslyReversedCogs);
        if (remainingCogs < 0m)
        {
            throw new InvalidOperationException("Previously reversed COGS exceeds the original line COGS amount.");
        }

        // Final return absorbs any penny residual so cumulative reversed COGS equals originalLineCogsAmount exactly.
        if (totalReturnedAfter == originalLineQuantity)
        {
            return remainingCogs;
        }

        var prorated = MoneyValidation.Round2(originalLineCogsAmount.Value * currentReturnQuantity / originalLineQuantity);
        return Math.Min(prorated, remainingCogs);
    }
}
