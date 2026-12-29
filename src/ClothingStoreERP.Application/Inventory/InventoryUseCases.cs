using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Application.Inventory;

public sealed class InventoryUseCases : IInventoryUseCases
{
    private readonly IInventoryStore _store;
    private readonly TimeProvider _timeProvider;

    public InventoryUseCases(IInventoryStore store, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _store = store;
        _timeProvider = timeProvider;
    }

    public async Task<InventoryResult<PagedResult<VariantStockResult>>> SearchBalancesAsync(
        StockBalanceSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<InventoryError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);

            if (!Enum.IsDefined(criteria.StockState))
            {
                errors.Add(new InventoryError("InvalidStockState", nameof(criteria.StockState), "Invalid stock filter state."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult<PagedResult<VariantStockResult>>.Validation(errors.ToArray());
            }

            var normalized = criteria.Sku is null
                ? criteria
                : criteria with { Sku = criteria.Sku.Trim() };

            var result = await _store.SearchBalancesAsync(normalized, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<VariantStockResult>>.Cancelled();
        }
    }

    public async Task<InventoryResult<ProductStockResult>> GetProductStockAsync(
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (productId == Guid.Empty)
            {
                return InventoryResult<ProductStockResult>.Validation(
                    new InventoryError("ProductNotFound", nameof(productId), "Product ID is required."));
            }

            var result = await _store.GetProductStockAsync(productId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<ProductStockResult>.Cancelled();
        }
    }

    public async Task<InventoryResult<VariantStockResult>> GetVariantStockAsync(
        Guid variantId,
        CancellationToken cancellationToken = default,
        Guid? warehouseId = null)
    {
        try
        {
            if (variantId == Guid.Empty)
            {
                return InventoryResult<VariantStockResult>.Validation(
                    new InventoryError("VariantNotFound", nameof(variantId), "Product Variant ID is required."));
            }

            if (warehouseId.HasValue && warehouseId.Value == Guid.Empty)
            {
                return InventoryResult<VariantStockResult>.Validation(
                    new InventoryError("WarehouseNotFound", nameof(warehouseId), "Warehouse ID cannot be empty."));
            }

            var result = await _store.GetVariantStockAsync(variantId, cancellationToken, warehouseId);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<VariantStockResult>.Cancelled();
        }
    }

    public async Task<InventoryResult<PagedResult<StockMovementResult>>> SearchMovementsAsync(
        StockMovementSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        try
        {
            var errors = new List<InventoryError>();
            ValidatePagination(criteria.PageNumber, criteria.PageSize, errors);

            if (criteria.FromUtc.HasValue && criteria.ToUtc.HasValue && criteria.FromUtc.Value > criteria.ToUtc.Value)
            {
                errors.Add(new InventoryError("InvalidDateRange", nameof(criteria.FromUtc), "Start date cannot be later than end date."));
            }

            if (criteria.MovementType.HasValue && !Enum.IsDefined(criteria.MovementType.Value))
            {
                errors.Add(new InventoryError("InvalidMovementType", nameof(criteria.MovementType), "Invalid movement type."));
            }

            if (criteria.Direction.HasValue && !Enum.IsDefined(criteria.Direction.Value))
            {
                errors.Add(new InventoryError("InvalidDirection", nameof(criteria.Direction), "Invalid movement direction."));
            }

            if (criteria.SourceType.HasValue && !Enum.IsDefined(criteria.SourceType.Value))
            {
                errors.Add(new InventoryError("InvalidSourceType", nameof(criteria.SourceType), "Invalid movement source type."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult<PagedResult<StockMovementResult>>.Validation(errors.ToArray());
            }

            var normalized = criteria.Sku is null
                ? criteria
                : criteria with { Sku = criteria.Sku.Trim() };

            var result = await _store.SearchMovementsAsync(normalized, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<StockMovementResult>>.Cancelled();
        }
    }

    public async Task<InventoryResult<WarehouseOptionResult?>> GetDefaultWarehouseAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _store.GetDefaultWarehouseAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<WarehouseOptionResult?>.Cancelled();
        }
    }

    public async Task<InventoryResult<IReadOnlyList<WarehouseSummaryResult>>> ListWarehousesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _store.ListWarehousesAsync(cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<IReadOnlyList<WarehouseSummaryResult>>.Cancelled();
        }
    }

    public async Task<InventoryResult<WarehouseSummaryResult>> GetWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (warehouseId == Guid.Empty)
            {
                return InventoryResult<WarehouseSummaryResult>.NotFound("WarehouseNotFound");
            }

            var result = await _store.GetWarehouseAsync(warehouseId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<WarehouseSummaryResult>.Cancelled();
        }
    }

    public async Task<InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>> ListWarehouseResponsibleUserOptionsAsync(
        string? includeUserId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var normalizedUserId = string.IsNullOrWhiteSpace(includeUserId) ? null : includeUserId.Trim();
            var result = await _store.ListWarehouseResponsibleUserOptionsAsync(normalizedUserId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<IReadOnlyList<WarehouseUserOptionResult>>.Cancelled();
        }
    }

    public async Task<InventoryResult<Guid>> CreateWarehouseAsync(
        CreateWarehouseInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<InventoryError>();
            var normalizedCode = ValidateWarehouseCode(input.Code, errors);
            var normalizedName = ValidateWarehouseName(input.Name, errors);
            var normalizedUserId = ValidateOptionalResponsibleUserId(input.ResponsibleUserId, errors);

            if (errors.Count > 0)
            {
                return InventoryResult<Guid>.Validation(errors.ToArray());
            }

            var result = await _store.CreateWarehouseAsync(
                new CreateWarehouseInput(normalizedCode, normalizedName, normalizedUserId),
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<Guid>.Cancelled();
        }
    }

    public async Task<InventoryResult> UpdateWarehouseAsync(
        UpdateWarehouseInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<InventoryError>();
            if (input.Id == Guid.Empty)
            {
                return InventoryResult.NotFound("WarehouseNotFound");
            }

            var normalizedCode = ValidateWarehouseCode(input.Code, errors);
            var normalizedName = ValidateWarehouseName(input.Name, errors);
            var normalizedUserId = ValidateOptionalResponsibleUserId(input.ResponsibleUserId, errors);

            if (errors.Count > 0)
            {
                return InventoryResult.Validation(errors.ToArray());
            }

            return await _store.UpdateWarehouseAsync(
                new UpdateWarehouseInput(input.Id, normalizedCode, normalizedName, normalizedUserId),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult> SetWarehouseActiveAsync(
        Guid warehouseId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (warehouseId == Guid.Empty)
            {
                return InventoryResult.NotFound("WarehouseNotFound");
            }

            return await _store.SetWarehouseActiveAsync(warehouseId, isActive, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult> SetDefaultWarehouseAsync(
        Guid warehouseId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (warehouseId == Guid.Empty)
            {
                return InventoryResult.NotFound("WarehouseNotFound");
            }

            return await _store.SetDefaultWarehouseAsync(warehouseId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult<PagedResult<StockTransferSummaryResult>>> ListStockTransfersAsync(
        StockTransferStatus? status = null,
        Guid? warehouseId = null,
        int pageNumber = 1,
        int pageSize = InventoryDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<InventoryError>();
            ValidatePagination(pageNumber, pageSize, errors);

            if (status.HasValue && !Enum.IsDefined(status.Value))
            {
                errors.Add(new InventoryError("InvalidTransferStatus", nameof(status), "Invalid stock transfer status."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult<PagedResult<StockTransferSummaryResult>>.Validation(errors.ToArray());
            }

            var result = await _store.ListStockTransfersAsync(status, warehouseId, pageNumber, pageSize, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<StockTransferSummaryResult>>.Cancelled();
        }
    }

    public async Task<InventoryResult<StockTransferDetailResult>> GetStockTransferAsync(
        Guid transferId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (transferId == Guid.Empty)
            {
                return InventoryResult<StockTransferDetailResult>.NotFound("StockTransferNotFound");
            }

            var result = await _store.GetStockTransferAsync(transferId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<StockTransferDetailResult>.Cancelled();
        }
    }

    public async Task<InventoryResult<Guid>> CreateStockTransferAsync(
        CreateStockTransferInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);
            var normalizedNotes = ValidateOptionalNotes(input.Notes, StockTransfer.NotesMaxLength, nameof(input.Notes), errors);

            if (input.FromWarehouseId == Guid.Empty)
            {
                errors.Add(new InventoryError("WarehouseRequired", nameof(input.FromWarehouseId), "Source warehouse is required."));
            }

            if (input.ToWarehouseId == Guid.Empty)
            {
                errors.Add(new InventoryError("WarehouseRequired", nameof(input.ToWarehouseId), "Destination warehouse is required."));
            }

            if (input.FromWarehouseId != Guid.Empty && input.FromWarehouseId == input.ToWarehouseId)
            {
                errors.Add(new InventoryError("SameSourceAndDestinationWarehouse", nameof(input.ToWarehouseId), "Source and destination warehouses must be different."));
            }

            List<StockTransferLineInput>? normalizedLines = null;
            if (input.Lines is null || input.Lines.Count == 0)
            {
                errors.Add(new InventoryError("AtLeastOneLine", nameof(input.Lines), "At least one SKU line is required."));
            }
            else
            {
                normalizedLines = new List<StockTransferLineInput>(input.Lines.Count);
                var seenVariantIds = new HashSet<Guid>();
                for (var index = 0; index < input.Lines.Count; index++)
                {
                    var line = input.Lines[index];
                    if (line is null)
                    {
                        errors.Add(new InventoryError("VariantNotFound", $"Lines[{index}].ProductVariantId", "Transfer line cannot be empty."));
                        continue;
                    }

                    if (line.ProductVariantId == Guid.Empty)
                    {
                        errors.Add(new InventoryError("VariantNotFound", $"Lines[{index}].ProductVariantId", "A Product Variant is required."));
                    }
                    else if (!seenVariantIds.Add(line.ProductVariantId))
                    {
                        errors.Add(new InventoryError("DuplicateVariantLine", $"Lines[{index}].ProductVariantId", "Duplicate SKU lines are not allowed in the same transfer."));
                    }

                    ValidatePositiveQuantity(line.Quantity, $"Lines[{index}].Quantity", errors);
                    var lineNotes = ValidateOptionalNotes(line.Notes, StockTransferLine.NotesMaxLength, $"Lines[{index}].Notes", errors);
                    normalizedLines.Add(line with { Notes = lineNotes });
                }
            }

            if (errors.Count > 0)
            {
                return InventoryResult<Guid>.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            var draftResult = await _store.CreateStockTransferDraftAsync(
                input with { Notes = normalizedNotes, Lines = normalizedLines! },
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);

            draftResult = EnsureSucceededHasValue(draftResult);
            if (draftResult.Outcome != InventoryOutcome.Succeeded || !input.PostImmediately)
            {
                return draftResult;
            }

            var postResult = await _store.ExecuteStockTransferPostingAsync(
                draftResult.Value,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);

            if (postResult.Outcome == InventoryOutcome.Succeeded)
            {
                return draftResult;
            }

            // Clean up the newly created draft transfer so PostImmediately failures never leave an orphaned Draft.
            await _store.CancelStockTransferAsync(
                draftResult.Value,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);

            return new InventoryResult<Guid>(postResult.Outcome, Guid.Empty, postResult.Errors);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<Guid>.Cancelled();
        }
    }

    public async Task<InventoryResult> PostStockTransferAsync(
        Guid transferId,
        string postedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(postedByUserId, nameof(postedByUserId), errors);

            if (transferId == Guid.Empty)
            {
                errors.Add(new InventoryError("StockTransferNotFound", nameof(transferId), "Stock transfer ID is required."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            return await _store.ExecuteStockTransferPostingAsync(
                transferId,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult> CancelStockTransferAsync(
        Guid transferId,
        string cancelledByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(cancelledByUserId, nameof(cancelledByUserId), errors);

            if (transferId == Guid.Empty)
            {
                errors.Add(new InventoryError("StockTransferNotFound", nameof(transferId), "Stock transfer ID is required."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            return await _store.CancelStockTransferAsync(
                transferId,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>> ListOpeningBalanceBatchesAsync(
        int pageNumber = 1,
        int pageSize = InventoryDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default,
        Guid? warehouseId = null)
    {
        try
        {
            var errors = new List<InventoryError>();
            ValidatePagination(pageNumber, pageSize, errors);
            if (errors.Count > 0)
            {
                return InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>.Validation(errors.ToArray());
            }

            var result = await _store.ListOpeningBalanceBatchesAsync(pageNumber, pageSize, cancellationToken, warehouseId);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<OpeningBalanceBatchSummaryResult>>.Cancelled();
        }
    }

    public async Task<InventoryResult<OpeningBalanceBatchDetailResult>> GetOpeningBalanceBatchAsync(
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (batchId == Guid.Empty)
            {
                return InventoryResult<OpeningBalanceBatchDetailResult>.NotFound("OpeningBalanceBatchNotFound");
            }

            var result = await _store.GetOpeningBalanceBatchAsync(batchId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<OpeningBalanceBatchDetailResult>.Cancelled();
        }
    }

    public async Task<InventoryResult<PagedResult<StocktakeSessionSummaryResult>>> ListStocktakeSessionsAsync(
        StocktakeStatus? status = null,
        int pageNumber = 1,
        int pageSize = InventoryDefaults.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<InventoryError>();
            ValidatePagination(pageNumber, pageSize, errors);

            if (status.HasValue && !Enum.IsDefined(status.Value))
            {
                errors.Add(new InventoryError("InvalidStocktakeStatus", nameof(status), "Invalid stocktake status."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult<PagedResult<StocktakeSessionSummaryResult>>.Validation(errors.ToArray());
            }

            var result = await _store.ListStocktakeSessionsAsync(status, pageNumber, pageSize, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<PagedResult<StocktakeSessionSummaryResult>>.Cancelled();
        }
    }

    public async Task<InventoryResult<StocktakeSessionDetailResult>> GetStocktakeSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (sessionId == Guid.Empty)
            {
                return InventoryResult<StocktakeSessionDetailResult>.NotFound("StocktakeNotFound");
            }

            var result = await _store.GetStocktakeSessionAsync(sessionId, cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<StocktakeSessionDetailResult>.Cancelled();
        }
    }

    public async Task<InventoryResult<Guid>> PostManualAdjustmentAsync(
        ManualAdjustmentInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);

            if (input.ProductVariantId == Guid.Empty)
            {
                errors.Add(new InventoryError("VariantNotFound", nameof(input.ProductVariantId), "A Product Variant is required."));
            }

            if (!Enum.IsDefined(input.Direction))
            {
                errors.Add(new InventoryError("InvalidDirection", nameof(input.Direction), "Invalid adjustment direction."));
            }

            ValidatePositiveQuantity(input.Quantity, nameof(input.Quantity), errors);

            string normalizedReason = string.Empty;
            if (string.IsNullOrWhiteSpace(input.Reason))
            {
                errors.Add(new InventoryError("ReasonRequired", nameof(input.Reason), "Adjustment reason is required."));
            }
            else
            {
                normalizedReason = input.Reason.Trim();
                if (normalizedReason.Length > StockMovement.ReasonMaxLength)
                {
                    errors.Add(new InventoryError("ReasonTooLong", nameof(input.Reason), $"Reason cannot exceed {StockMovement.ReasonMaxLength} characters."));
                }
            }

            var normalizedNotes = ValidateOptionalNotes(input.Notes, StockMovement.NotesMaxLength, nameof(input.Notes), errors);

            if (input.Direction == StockMovementDirection.Increase)
            {
                if (!input.TotalValue.HasValue)
                {
                    errors.Add(new InventoryError("CostBasisRequired", nameof(input.TotalValue), "Total value is required for manual stock increases."));
                }
                else if (input.TotalValue.Value < 0m || input.TotalValue.Value > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(input.TotalValue.Value))
                {
                    errors.Add(new InventoryError("InvalidTotalValue", nameof(input.TotalValue), "Total value must be a non-negative decimal(18,2) amount."));
                }
            }
            else if (input.AdjustmentCategory.HasValue && !Enum.IsDefined(input.AdjustmentCategory.Value))
            {
                errors.Add(new InventoryError("InvalidAdjustmentCategory", nameof(input.AdjustmentCategory), "Invalid adjustment category."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult<Guid>.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            var normalizedInput = input with
            {
                Reason = normalizedReason,
                Notes = normalizedNotes
            };

            var result = await _store.ExecuteManualAdjustmentAsync(
                normalizedInput,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<Guid>.Cancelled();
        }
    }

    public async Task<InventoryResult<Guid>> PostOpeningBalanceBatchAsync(
        CreateOpeningBalanceBatchInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(performedByUserId, nameof(performedByUserId), errors);
            var normalizedNotes = ValidateOptionalNotes(input.Notes, OpeningBalanceBatch.NotesMaxLength, nameof(input.Notes), errors);

            if (input.Lines is null || input.Lines.Count == 0)
            {
                errors.Add(new InventoryError("AtLeastOneLine", nameof(input.Lines), "At least one SKU line is required."));
            }
            else
            {
                var seenVariantIds = new HashSet<Guid>();
                for (var index = 0; index < input.Lines.Count; index++)
                {
                    var line = input.Lines[index];
                    if (line is null)
                    {
                        errors.Add(new InventoryError("VariantNotFound", $"Lines[{index}].ProductVariantId", "Opening balance line cannot be empty."));
                        continue;
                    }

                    if (line.ProductVariantId == Guid.Empty)
                    {
                        errors.Add(new InventoryError("VariantNotFound", $"Lines[{index}].ProductVariantId", "A Product Variant is required."));
                    }
                    else if (!seenVariantIds.Add(line.ProductVariantId))
                    {
                        errors.Add(new InventoryError(
                            "DuplicateVariantLine",
                            $"Lines[{index}].ProductVariantId",
                            "Duplicate SKU lines are not allowed in the same Opening Balance batch."));
                    }

                    ValidatePositiveQuantity(line.Quantity, $"Lines[{index}].Quantity", errors);

                    if (!line.TotalValue.HasValue)
                    {
                        errors.Add(new InventoryError("CostBasisRequired", $"Lines[{index}].TotalValue", "Total value is required for opening balance lines."));
                    }
                    else if (line.TotalValue.Value < 0m || line.TotalValue.Value > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(line.TotalValue.Value))
                    {
                        errors.Add(new InventoryError("InvalidTotalValue", $"Lines[{index}].TotalValue", "Total value must be a non-negative decimal(18,2) amount."));
                    }
                }
            }

            if (errors.Count > 0)
            {
                return InventoryResult<Guid>.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            var normalizedInput = input with { Notes = normalizedNotes };

            var result = await _store.ExecuteOpeningBalanceBatchAsync(
                normalizedInput,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<Guid>.Cancelled();
        }
    }

    public async Task<InventoryResult<Guid>> CreateStocktakeDraftAsync(
        CreateStocktakeInput input,
        string startedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(startedByUserId, nameof(startedByUserId), errors);
            var normalizedNotes = ValidateOptionalNotes(input.Notes, StocktakeSession.NotesMaxLength, nameof(input.Notes), errors);

            if (!Enum.IsDefined(input.ScopeType))
            {
                errors.Add(new InventoryError("InvalidStocktakeScope", nameof(input.ScopeType), "Invalid stocktake scope."));
            }
            else if (input.ScopeType == StocktakeScopeType.Subset)
            {
                var hasFilter =
                    (input.ProductIds is { Count: > 0 })
                    || (input.CategoryIds is { Count: > 0 })
                    || (input.BrandIds is { Count: > 0 })
                    || (input.ProductVariantIds is { Count: > 0 });

                if (!hasFilter)
                {
                    errors.Add(new InventoryError(
                        "InvalidStocktakeScope",
                        nameof(input.ScopeType),
                        "Select at least one Product, Category, Brand, or SKU for a subset stocktake."));
                }
            }

            if (errors.Count > 0)
            {
                return InventoryResult<Guid>.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            var normalizedInput = input with { Notes = normalizedNotes };

            var result = await _store.CreateStocktakeDraftAsync(
                normalizedInput,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);
            return EnsureSucceededHasValue(result);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult<Guid>.Cancelled();
        }
    }

    public async Task<InventoryResult> SaveStocktakeCountsAsync(
        SaveStocktakeCountsInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        try
        {
            var errors = new List<InventoryError>();

            if (input.SessionId == Guid.Empty)
            {
                errors.Add(new InventoryError("StocktakeNotFound", nameof(input.SessionId), "Stocktake session ID is required."));
            }

            List<StocktakeCountLineInput>? normalizedLines = null;
            if (input.Lines is null || input.Lines.Count == 0)
            {
                errors.Add(new InventoryError("AtLeastOneLine", nameof(input.Lines), "At least one stocktake count line is required."));
            }
            else
            {
                normalizedLines = new List<StocktakeCountLineInput>(input.Lines.Count);
                var seenVariantIds = new HashSet<Guid>();

                for (var index = 0; index < input.Lines.Count; index++)
                {
                    var line = input.Lines[index];
                    if (line is null)
                    {
                        errors.Add(new InventoryError("VariantNotFound", $"Lines[{index}].ProductVariantId", "Stocktake count line cannot be empty."));
                        continue;
                    }

                    if (line.ProductVariantId == Guid.Empty)
                    {
                        errors.Add(new InventoryError("VariantNotFound", $"Lines[{index}].ProductVariantId", "A Product Variant is required."));
                    }
                    else if (!seenVariantIds.Add(line.ProductVariantId))
                    {
                        errors.Add(new InventoryError(
                            "DuplicateVariantLine",
                            $"Lines[{index}].ProductVariantId",
                            "Duplicate SKU lines are not allowed in a stocktake count submission."));
                    }

                    ValidateNonNegativePhysicalQuantity(line.PhysicalQuantity, $"Lines[{index}].PhysicalQuantity", errors);
                    if (line.TotalValue.HasValue && (line.TotalValue.Value < 0m || line.TotalValue.Value > MoneyValidation.MaxValue || !MoneyValidation.HasValidScale(line.TotalValue.Value)))
                    {
                        errors.Add(new InventoryError("InvalidTotalValue", $"Lines[{index}].TotalValue", "Total value must be a non-negative decimal(18,2) amount."));
                    }
                    var lineNotes = ValidateOptionalNotes(line.Notes, StocktakeLine.NotesMaxLength, $"Lines[{index}].Notes", errors);
                    normalizedLines.Add(line with { Notes = lineNotes });
                }
            }

            if (errors.Count > 0)
            {
                return InventoryResult.Validation(errors.ToArray());
            }

            return await _store.SaveStocktakeCountsAsync(
                input with { Lines = normalizedLines! },
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult> RefreshStocktakeSnapshotsAsync(
        Guid sessionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (sessionId == Guid.Empty)
            {
                return InventoryResult.NotFound("StocktakeNotFound");
            }

            return await _store.RefreshStocktakeSnapshotsAsync(sessionId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult> PostStocktakeAsync(
        Guid sessionId,
        string postedByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(postedByUserId, nameof(postedByUserId), errors);

            if (sessionId == Guid.Empty)
            {
                errors.Add(new InventoryError("StocktakeNotFound", nameof(sessionId), "Stocktake session ID is required."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            return await _store.ExecuteStocktakePostingAsync(
                sessionId,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    public async Task<InventoryResult> CancelStocktakeAsync(
        Guid sessionId,
        string cancelledByUserId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<InventoryError>();
            var normalizedUserId = ValidateUserId(cancelledByUserId, nameof(cancelledByUserId), errors);

            if (sessionId == Guid.Empty)
            {
                errors.Add(new InventoryError("StocktakeNotFound", nameof(sessionId), "Stocktake session ID is required."));
            }

            if (errors.Count > 0)
            {
                return InventoryResult.Validation(errors.ToArray());
            }

            var operationTimestampUtc = _timeProvider.GetUtcNow();
            return await _store.CancelStocktakeAsync(
                sessionId,
                normalizedUserId,
                operationTimestampUtc,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return InventoryResult.Cancelled();
        }
    }

    private static void ValidatePagination(int pageNumber, int pageSize, List<InventoryError> errors)
    {
        if (pageNumber < 1)
        {
            errors.Add(new InventoryError("InvalidPageNumber", nameof(pageNumber), "Page number must be at least 1."));
        }

        if (pageSize < 1 || pageSize > InventoryDefaults.MaxPageSize)
        {
            errors.Add(new InventoryError(
                "InvalidPageSize",
                nameof(pageSize),
                $"Page size must be between 1 and {InventoryDefaults.MaxPageSize}."));
        }
    }

    private static void ValidatePositiveQuantity(decimal quantity, string field, List<InventoryError> errors)
    {
        if (quantity <= 0m)
        {
            errors.Add(new InventoryError("QuantityPositive", field, "Quantity must be greater than zero."));
            return;
        }

        if (!QuantityValidation.HasValidScale(quantity))
        {
            errors.Add(new InventoryError("QuantityScale", field, "Quantity supports at most three decimal places."));
            return;
        }

        if (quantity > QuantityValidation.MaxValue)
        {
            errors.Add(new InventoryError("QuantityOutOfRange", field, "Quantity exceeds the maximum supported decimal(18,3) value."));
        }
    }

    private static void ValidateNonNegativePhysicalQuantity(decimal quantity, string field, List<InventoryError> errors)
    {
        if (quantity < 0m)
        {
            errors.Add(new InventoryError("PhysicalQuantityNonNegative", field, "Physical quantity cannot be negative."));
            return;
        }

        if (!QuantityValidation.HasValidScale(quantity))
        {
            errors.Add(new InventoryError("QuantityScale", field, "Quantity supports at most three decimal places."));
            return;
        }

        if (quantity > QuantityValidation.MaxValue)
        {
            errors.Add(new InventoryError("QuantityOutOfRange", field, "Quantity exceeds the maximum supported decimal(18,3) value."));
        }
    }

    private static string ValidateUserId(string userId, string field, List<InventoryError> errors)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            errors.Add(new InventoryError("UserIdRequired", field, "Acting user ID is required."));
            return string.Empty;
        }

        var trimmed = userId.Trim();
        if (trimmed.Length > StockMovement.PerformedByUserIdMaxLength)
        {
            errors.Add(new InventoryError(
                "UserIdTooLong",
                field,
                $"Acting user ID cannot exceed {StockMovement.PerformedByUserIdMaxLength} characters."));
        }

        return trimmed;
    }

    private static string ValidateWarehouseCode(string? code, List<InventoryError> errors)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            errors.Add(new InventoryError("WarehouseCodeRequired", nameof(CreateWarehouseInput.Code), "Warehouse code is required."));
            return string.Empty;
        }

        var trimmed = code.Trim();
        if (trimmed.Length > Warehouse.CodeMaxLength)
        {
            errors.Add(new InventoryError("WarehouseCodeTooLong", nameof(CreateWarehouseInput.Code), $"Warehouse code cannot exceed {Warehouse.CodeMaxLength} characters."));
        }

        return trimmed;
    }

    private static string ValidateWarehouseName(string? name, List<InventoryError> errors)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            errors.Add(new InventoryError("WarehouseNameRequired", nameof(CreateWarehouseInput.Name), "Warehouse name is required."));
            return string.Empty;
        }

        var trimmed = name.Trim();
        if (trimmed.Length > Warehouse.NameMaxLength)
        {
            errors.Add(new InventoryError("WarehouseNameTooLong", nameof(CreateWarehouseInput.Name), $"Warehouse name cannot exceed {Warehouse.NameMaxLength} characters."));
        }

        return trimmed;
    }

    private static string? ValidateOptionalResponsibleUserId(string? userId, List<InventoryError> errors)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var trimmed = userId.Trim();
        if (trimmed.Length > Warehouse.UserIdMaxLength)
        {
            errors.Add(new InventoryError("ResponsibleUserIdTooLong", nameof(CreateWarehouseInput.ResponsibleUserId), $"Responsible user ID cannot exceed {Warehouse.UserIdMaxLength} characters."));
        }

        return trimmed;
    }

    private static string? ValidateOptionalNotes(string? notes, int maxLength, string field, List<InventoryError> errors)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var trimmed = notes.Trim();
        if (trimmed.Length > maxLength)
        {
            errors.Add(new InventoryError("NotesTooLong", field, $"Notes cannot exceed {maxLength} characters."));
        }

        return trimmed;
    }

    private static InventoryResult<T> EnsureSucceededHasValue<T>(InventoryResult<T> result)
    {
        if (result.Outcome == InventoryOutcome.Succeeded && result.Value is null)
        {
            return InventoryResult<T>.Failure("InventoryPersistenceFailure");
        }

        return result;
    }
}
