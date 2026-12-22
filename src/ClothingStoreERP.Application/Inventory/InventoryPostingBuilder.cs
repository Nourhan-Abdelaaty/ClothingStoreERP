using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Inventory;

/// <summary>
/// Stable Inventory PostingKeys (all <= 18 chars so appending ":Reversal" stays well within max length 50).
/// </summary>
public static class InventoryPostingKeys
{
    public const string SourceModule = "Inventory";
    public const string OpeningBalanceBatchDocType = "OpeningBalanceBatch";
    public const string ManualAdjustmentDocType = "ManualAdjustment";
    public const string StocktakeSessionDocType = "StocktakeSession";

    public const string OpeningBalancePost = "OpeningBalancePost";
    public const string ManualAdjustment = "ManualAdjustment";
    public const string StocktakeSurplus = "StocktakeSurplus";
    public const string StocktakeShortage = "StocktakeShortage";
}

/// <summary>
/// Pure static helper building balanced JournalPostingRequest payloads for the centralized IAccountingPostingEngine.
/// Uses logical AccountingMappingKeys only — zero hardcoded GL account codes, zero EF/Infrastructure dependencies,
/// and zero MWAC costing calculations.
/// </summary>
public static class InventoryPostingBuilder
{
    /// <summary>
    /// Builds the OpeningBalancePost JE summing TotalCost across all batch movements:
    /// Dr INVENTORY / Cr OPENING_BALANCE_EQUITY.
    /// Throws InvalidInventoryCostStateException if any movement lacks a captured TotalCost.
    /// Returns null when the batch total equals 0.00 (skip zero-total JE).
    /// </summary>
    public static JournalPostingRequest? BuildOpeningBalanceBatchRequest(
        OpeningBalanceBatch batch,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var normalizedUserId = ValidatePerformedByUserId(performedByUserId);

        decimal totalValue = 0m;
        foreach (var movement in batch.Movements)
        {
            if (movement.MovementType != StockMovementType.OpeningBalance
                || movement.SourceType != StockMovementSource.OpeningBalance)
            {
                throw new InvalidOperationException(
                    $"Movement '{movement.Id}' in Opening Balance batch '{batch.BatchNumber}' is not an OpeningBalance movement.");
            }

            totalValue += RequireNonNegativeCost(movement, $"opening balance movement '{movement.Id}'");
        }

        totalValue = MoneyValidation.Round2(totalValue);
        if (totalValue <= 0m)
        {
            return null;
        }

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.Inventory,
                Debit: totalValue,
                Credit: 0m,
                Description: $"Inventory opening balance batch {batch.BatchNumber}"),
            new(
                AccountId: null,
                MappingKey: AccountingMappingKeys.OpeningBalanceEquity,
                Debit: 0m,
                Credit: totalValue,
                Description: $"Opening balance equity for batch {batch.BatchNumber}")
        };

        EnsureBalancedPayload(lines);

        return new JournalPostingRequest(
            EntryDate: DateOnly.FromDateTime(postedAtUtc.UtcDateTime),
            EntryType: JournalEntryType.OpeningBalance,
            Description: $"Inventory Opening Balance {batch.BatchNumber}",
            SourceModule: InventoryPostingKeys.SourceModule,
            SourceDocumentType: InventoryPostingKeys.OpeningBalanceBatchDocType,
            SourceDocumentId: batch.Id,
            SourceDocumentNumber: batch.BatchNumber,
            PostingKey: InventoryPostingKeys.OpeningBalancePost,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: normalizedUserId,
            Lines: lines,
            Notes: batch.Notes);
    }

    /// <summary>
    /// Builds the ManualAdjustment JE for a single ManualAdjustment movement:
    /// - Increase: Dr INVENTORY / Cr INVENTORY_SURPLUS
    /// - Decrease (Shortage, default): Dr INVENTORY_SHORTAGE / Cr INVENTORY
    /// - Decrease (WriteOff): Dr INVENTORY_ADJUSTMENT / Cr INVENTORY
    /// Throws InvalidInventoryCostStateException if TotalCost is missing.
    /// Returns null when TotalCost equals 0.00 (skip zero-total JE).
    /// </summary>
    public static JournalPostingRequest? BuildManualAdjustmentRequest(
        StockMovement movement,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(movement);
        var normalizedUserId = ValidatePerformedByUserId(performedByUserId);

        if (movement.MovementType != StockMovementType.ManualAdjustment
            || movement.SourceType != StockMovementSource.ManualAdjustment)
        {
            throw new InvalidOperationException(
                $"Movement '{movement.Id}' must be a ManualAdjustment movement with SourceType ManualAdjustment.");
        }

        var totalCost = RequireNonNegativeCost(movement, $"manual adjustment movement '{movement.Id}'");
        if (totalCost <= 0m)
        {
            return null;
        }

        var (debitKey, creditKey, label) = ResolveManualAdjustmentAccounts(movement.Direction, movement.AdjustmentCategory);

        var lines = new List<JournalPostingLineRequest>
        {
            new(
                AccountId: null,
                MappingKey: debitKey,
                Debit: totalCost,
                Credit: 0m,
                Description: $"{label} for SKU {movement.SkuSnapshot}"),
            new(
                AccountId: null,
                MappingKey: creditKey,
                Debit: 0m,
                Credit: totalCost,
                Description: $"{label} for SKU {movement.SkuSnapshot}")
        };

        EnsureBalancedPayload(lines);

        return new JournalPostingRequest(
            EntryDate: DateOnly.FromDateTime(postedAtUtc.UtcDateTime),
            EntryType: JournalEntryType.Automatic,
            Description: $"{label} ({movement.SkuSnapshot})",
            SourceModule: InventoryPostingKeys.SourceModule,
            SourceDocumentType: InventoryPostingKeys.ManualAdjustmentDocType,
            SourceDocumentId: movement.Id,
            SourceDocumentNumber: null,
            PostingKey: InventoryPostingKeys.ManualAdjustment,
            PostedAtUtc: postedAtUtc,
            PerformedByUserId: normalizedUserId,
            Lines: lines,
            Notes: movement.Notes);
    }

    /// <summary>
    /// Builds 0, 1, or 2 immutable Stocktake posting requests for a StocktakeSession:
    /// - StocktakeSurplus (when total surplus > 0.00): Dr INVENTORY / Cr INVENTORY_SURPLUS
    /// - StocktakeShortage (when total shortage > 0.00): Dr INVENTORY_SHORTAGE / Cr INVENTORY
    /// Zero-value movements and zero-total groups are omitted/skipped.
    /// Throws InvalidInventoryCostStateException if any variance movement lacks TotalCost.
    /// </summary>
    public static IReadOnlyList<JournalPostingRequest> BuildStocktakeRequests(
        StocktakeSession session,
        IReadOnlyCollection<StockMovement> varianceMovements,
        DateTimeOffset postedAtUtc,
        string performedByUserId)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(varianceMovements);
        var normalizedUserId = ValidatePerformedByUserId(performedByUserId);

        decimal surplusTotal = 0m;
        decimal shortageTotal = 0m;

        foreach (var movement in varianceMovements)
        {
            ArgumentNullException.ThrowIfNull(movement);

            if (movement.MovementType != StockMovementType.ManualAdjustment
                || movement.SourceType != StockMovementSource.Stocktake
                || movement.StocktakeSessionId != session.Id)
            {
                throw new InvalidOperationException(
                    $"Movement '{movement.Id}' does not belong to stocktake session '{session.ReferenceNumber}'.");
            }

            var cost = RequireNonNegativeCost(movement, $"stocktake movement '{movement.Id}'");
            if (cost == 0m)
            {
                continue;
            }

            switch (movement.Direction)
            {
                case StockMovementDirection.Increase:
                    surplusTotal += cost;
                    break;
                case StockMovementDirection.Decrease:
                    shortageTotal += cost;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(varianceMovements),
                        $"Unsupported stocktake movement direction '{movement.Direction}'.");
            }
        }

        surplusTotal = MoneyValidation.Round2(surplusTotal);
        shortageTotal = MoneyValidation.Round2(shortageTotal);

        var entryDate = DateOnly.FromDateTime(postedAtUtc.UtcDateTime);
        var requests = new List<JournalPostingRequest>(capacity: 2);

        if (surplusTotal > 0m)
        {
            var surplusLines = new List<JournalPostingLineRequest>
            {
                new(
                    AccountId: null,
                    MappingKey: AccountingMappingKeys.Inventory,
                    Debit: surplusTotal,
                    Credit: 0m,
                    Description: $"Stocktake surplus inventory adjustment {session.ReferenceNumber}"),
                new(
                    AccountId: null,
                    MappingKey: AccountingMappingKeys.InventorySurplus,
                    Debit: 0m,
                    Credit: surplusTotal,
                    Description: $"Stocktake surplus gain {session.ReferenceNumber}")
            };

            EnsureBalancedPayload(surplusLines);

            requests.Add(new JournalPostingRequest(
                EntryDate: entryDate,
                EntryType: JournalEntryType.Automatic,
                Description: $"Stocktake Surplus {session.ReferenceNumber}",
                SourceModule: InventoryPostingKeys.SourceModule,
                SourceDocumentType: InventoryPostingKeys.StocktakeSessionDocType,
                SourceDocumentId: session.Id,
                SourceDocumentNumber: session.ReferenceNumber,
                PostingKey: InventoryPostingKeys.StocktakeSurplus,
                PostedAtUtc: postedAtUtc,
                PerformedByUserId: normalizedUserId,
                Lines: surplusLines,
                Notes: session.Notes));
        }

        if (shortageTotal > 0m)
        {
            var shortageLines = new List<JournalPostingLineRequest>
            {
                new(
                    AccountId: null,
                    MappingKey: AccountingMappingKeys.InventoryShortage,
                    Debit: shortageTotal,
                    Credit: 0m,
                    Description: $"Stocktake shortage {session.ReferenceNumber}"),
                new(
                    AccountId: null,
                    MappingKey: AccountingMappingKeys.Inventory,
                    Debit: 0m,
                    Credit: shortageTotal,
                    Description: $"Stocktake shortage inventory reduction {session.ReferenceNumber}")
            };

            EnsureBalancedPayload(shortageLines);

            requests.Add(new JournalPostingRequest(
                EntryDate: entryDate,
                EntryType: JournalEntryType.Automatic,
                Description: $"Stocktake Shortage {session.ReferenceNumber}",
                SourceModule: InventoryPostingKeys.SourceModule,
                SourceDocumentType: InventoryPostingKeys.StocktakeSessionDocType,
                SourceDocumentId: session.Id,
                SourceDocumentNumber: session.ReferenceNumber,
                PostingKey: InventoryPostingKeys.StocktakeShortage,
                PostedAtUtc: postedAtUtc,
                PerformedByUserId: normalizedUserId,
                Lines: shortageLines,
                Notes: session.Notes));
        }

        return requests;
    }

    private static (string DebitKey, string CreditKey, string Label) ResolveManualAdjustmentAccounts(
        StockMovementDirection direction,
        AdjustmentCategory? adjustmentCategory)
    {
        if (direction == StockMovementDirection.Increase)
        {
            return (
                AccountingMappingKeys.Inventory,
                AccountingMappingKeys.InventorySurplus,
                "Inventory manual adjustment increase");
        }

        if (direction == StockMovementDirection.Decrease)
        {
            var resolvedCategory = adjustmentCategory ?? AdjustmentCategory.Shortage;
            return resolvedCategory switch
            {
                AdjustmentCategory.Shortage => (
                    AccountingMappingKeys.InventoryShortage,
                    AccountingMappingKeys.Inventory,
                    "Inventory manual adjustment shortage"),
                AdjustmentCategory.WriteOff => (
                    AccountingMappingKeys.InventoryAdjustment,
                    AccountingMappingKeys.Inventory,
                    "Inventory manual adjustment write-off"),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(adjustmentCategory),
                    "Unsupported inventory adjustment category.")
            };
        }

        throw new ArgumentOutOfRangeException(nameof(direction), "Unsupported stock movement direction.");
    }

    private static decimal RequireNonNegativeCost(StockMovement movement, string context)
    {
        if (!movement.TotalCost.HasValue)
        {
            throw new InvalidInventoryCostStateException(
                $"Cannot build accounting entry for {context} (SKU '{movement.SkuSnapshot}') because TotalCost is missing.");
        }

        var cost = MoneyValidation.Round2(movement.TotalCost.Value);
        MoneyValidation.EnsureNonNegative(cost, nameof(movement.TotalCost));
        return cost;
    }

    private static string ValidatePerformedByUserId(string performedByUserId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(performedByUserId);
        return performedByUserId.Trim();
    }

    private static void EnsureBalancedPayload(IReadOnlyList<JournalPostingLineRequest> lines)
    {
        if (lines.Count < 2)
        {
            throw new InvalidOperationException("A posting request must contain at least two lines.");
        }

        decimal totalDebit = 0m;
        decimal totalCredit = 0m;

        foreach (var line in lines)
        {
            if (line.AccountId.HasValue || string.IsNullOrWhiteSpace(line.MappingKey))
            {
                throw new InvalidOperationException("Inventory posting lines must use logical MappingKey only (AccountId must be null).");
            }

            MoneyValidation.EnsureNonNegative(line.Debit, nameof(line.Debit));
            MoneyValidation.EnsureNonNegative(line.Credit, nameof(line.Credit));

            var hasDebit = line.Debit > 0m;
            var hasCredit = line.Credit > 0m;
            if (hasDebit == hasCredit)
            {
                throw new InvalidOperationException("Every inventory posting line must have strictly one positive side (either Debit or Credit).");
            }

            totalDebit += line.Debit;
            totalCredit += line.Credit;
        }

        totalDebit = MoneyValidation.Round2(totalDebit);
        totalCredit = MoneyValidation.Round2(totalCredit);

        if (totalDebit <= 0m || totalDebit != totalCredit)
        {
            throw new InvalidOperationException(
                $"Inventory posting payload is unbalanced (Debit: {totalDebit:F2}, Credit: {totalCredit:F2}).");
        }
    }
}
