namespace ClothingStoreERP.Domain.Inventory;

public sealed class OpeningBalanceBatch
{
    public const int BatchNumberMaxLength = 50;
    public const int NotesMaxLength = 1000;
    public const int PerformedByUserIdMaxLength = 450;

    private readonly List<StockMovement> _movements = [];

    private OpeningBalanceBatch()
    {
        BatchNumber = null!;
        PerformedByUserId = null!;
    }

    private OpeningBalanceBatch(
        Guid id,
        Guid warehouseId,
        string batchNumber,
        string? notes,
        DateTimeOffset postedAtUtc,
        string performedByUserId,
        IEnumerable<StockMovement> movements)
    {
        Id = id;
        WarehouseId = warehouseId;
        BatchNumber = batchNumber;
        Notes = notes;
        PostedAtUtc = postedAtUtc;
        PerformedByUserId = performedByUserId;
        _movements.AddRange(movements);
    }

    public Guid Id { get; private set; }

    public Guid WarehouseId { get; private set; }

    public string BatchNumber { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset PostedAtUtc { get; private set; }

    public string PerformedByUserId { get; private set; }

    public IReadOnlyCollection<StockMovement> Movements => _movements.AsReadOnly();

    public static OpeningBalanceBatch Create(
        Guid id,
        Guid warehouseId,
        string batchNumber,
        DateTimeOffset postedAtUtc,
        string performedByUserId,
        IEnumerable<StockMovement> movements,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Batch ID cannot be empty.", nameof(id));
        }

        if (warehouseId == Guid.Empty)
        {
            throw new ArgumentException("Warehouse ID cannot be empty.", nameof(warehouseId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(batchNumber);
        var trimmedBatchNumber = batchNumber.Trim();
        if (trimmedBatchNumber.Length > BatchNumberMaxLength)
        {
            throw new ArgumentException($"Batch number cannot exceed {BatchNumberMaxLength} characters.", nameof(batchNumber));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(performedByUserId);
        var trimmedUserId = performedByUserId.Trim();
        if (trimmedUserId.Length > PerformedByUserIdMaxLength)
        {
            throw new ArgumentException($"Performed-by user ID cannot exceed {PerformedByUserIdMaxLength} characters.", nameof(performedByUserId));
        }

        string? normalizedNotes = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            normalizedNotes = notes.Trim();
            if (normalizedNotes.Length > NotesMaxLength)
            {
                throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
            }
        }

        ArgumentNullException.ThrowIfNull(movements);
        var movementList = movements.ToList();
        if (movementList.Count == 0)
        {
            throw new ArgumentException("An Opening Balance batch requires at least one movement.", nameof(movements));
        }

        var seenVariantIds = new HashSet<Guid>();
        foreach (var movement in movementList)
        {
            ArgumentNullException.ThrowIfNull(movement);

            if (movement.MovementType != StockMovementType.OpeningBalance
                || movement.SourceType != StockMovementSource.OpeningBalance)
            {
                throw new InvalidOperationException("All movements in an Opening Balance batch must be OpeningBalance movements.");
            }

            if (movement.OpeningBalanceBatchId != id)
            {
                throw new InvalidOperationException("Movement batch reference does not match this Opening Balance batch.");
            }

            if (movement.WarehouseId != warehouseId)
            {
                throw new InvalidOperationException("Movement warehouse does not match this Opening Balance batch.");
            }

            if (movement.OccurredAtUtc != postedAtUtc)
            {
                throw new InvalidOperationException("Movement timestamp must match the Opening Balance batch timestamp.");
            }

            if (!string.Equals(movement.PerformedByUserId, trimmedUserId, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Movement acting user must match the Opening Balance batch acting user.");
            }

            if (!seenVariantIds.Add(movement.ProductVariantId))
            {
                throw new InvalidOperationException("Duplicate Product Variant entries are not allowed within an Opening Balance batch.");
            }
        }

        return new OpeningBalanceBatch(
            id,
            warehouseId,
            trimmedBatchNumber,
            normalizedNotes,
            postedAtUtc,
            trimmedUserId,
            movementList);
    }
}
