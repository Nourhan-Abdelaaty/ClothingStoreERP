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
    /// Prorates a purchase invoice's net discounted FinalTotal across accepted lines.
    /// Last accepted line absorbs any 0.01 rounding residual so Sum(NetCost) == FinalTotal exactly.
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

        var ordered = acceptedLines.OrderBy(l => l.LineId).ToList();
        var lastPositiveLineIndex = -1;
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].LineTotal > 0m)
            {
                lastPositiveLineIndex = i;
            }
        }

        decimal allocatedSoFar = 0m;

        for (var i = 0; i < ordered.Count; i++)
        {
            var line = ordered[i];
            if (line.LineTotal <= 0m)
            {
                result[line.LineId] = 0m;
                continue;
            }

            var isLastPositive = i == lastPositiveLineIndex;
            decimal netCost;

            if (isLastPositive)
            {
                netCost = MoneyValidation.Round2(invoiceFinalTotal - allocatedSoFar);
            }
            else
            {
                var shareOfDiscount = MoneyValidation.Round2(invoiceDiscountAmount * line.LineTotal / invoiceSubtotal);
                netCost = MoneyValidation.Round2(line.LineTotal - shareOfDiscount);
            }

            if (netCost < 0m)
            {
                throw new InvalidOperationException("Prorated net line cost cannot be negative.");
            }

            result[line.LineId] = netCost;
            allocatedSoFar = MoneyValidation.Round2(allocatedSoFar + netCost);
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
