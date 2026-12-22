namespace ClothingStoreERP.Domain.Inventory;

public sealed class StocktakeSession
{
    public const int ReferenceNumberMaxLength = 50;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private readonly List<StocktakeLine> _lines = [];

    private StocktakeSession()
    {
        ReferenceNumber = null!;
        StartedByUserId = null!;
    }

    private StocktakeSession(
        Guid id,
        Guid warehouseId,
        string referenceNumber,
        string? notes,
        DateTimeOffset startedAtUtc,
        string startedByUserId,
        IEnumerable<StocktakeLine> lines)
    {
        Id = id;
        WarehouseId = warehouseId;
        ReferenceNumber = referenceNumber;
        Status = StocktakeStatus.Draft;
        Notes = notes;
        StartedAtUtc = startedAtUtc;
        StartedByUserId = startedByUserId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    public Guid WarehouseId { get; private set; }

    public string ReferenceNumber { get; private set; }

    public StocktakeStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset StartedAtUtc { get; private set; }

    public string StartedByUserId { get; private set; }

    public DateTimeOffset? PostedAtUtc { get; private set; }

    public string? PostedByUserId { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public IReadOnlyCollection<StocktakeLine> Lines => _lines.AsReadOnly();

    public static StocktakeSession CreateDraft(
        Guid id,
        Guid warehouseId,
        string referenceNumber,
        DateTimeOffset startedAtUtc,
        string startedByUserId,
        IEnumerable<StocktakeLine> lines,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Stocktake Session ID cannot be empty.", nameof(id));
        }

        if (warehouseId == Guid.Empty)
        {
            throw new ArgumentException("Warehouse ID cannot be empty.", nameof(warehouseId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(referenceNumber);
        var trimmedReference = referenceNumber.Trim();
        if (trimmedReference.Length > ReferenceNumberMaxLength)
        {
            throw new ArgumentException($"Reference number cannot exceed {ReferenceNumberMaxLength} characters.", nameof(referenceNumber));
        }

        var trimmedUserId = ValidateUserId(startedByUserId, nameof(startedByUserId));
        var normalizedNotes = NormalizeOptionalNotes(notes);

        ArgumentNullException.ThrowIfNull(lines);
        var lineList = lines.ToList();
        if (lineList.Count == 0)
        {
            throw new ArgumentException("A Stocktake session requires at least one line.", nameof(lines));
        }

        var seenVariantIds = new HashSet<Guid>();
        foreach (var line in lineList)
        {
            ArgumentNullException.ThrowIfNull(line);

            if (line.StocktakeSessionId != id)
            {
                throw new InvalidOperationException("Line session reference does not match this Stocktake session.");
            }

            if (!seenVariantIds.Add(line.ProductVariantId))
            {
                throw new InvalidOperationException("Duplicate Product Variant entries are not allowed within a Stocktake session.");
            }
        }

        return new StocktakeSession(
            id,
            warehouseId,
            trimmedReference,
            normalizedNotes,
            startedAtUtc,
            trimmedUserId,
            lineList);
    }

    public void RecordLineCount(
        Guid productVariantId,
        decimal systemQuantitySnapshot,
        decimal physicalQuantity,
        string? notes = null,
        decimal? totalValue = null)
    {
        EnsureDraft();

        var line = _lines.SingleOrDefault(candidate => candidate.ProductVariantId == productVariantId)
            ?? throw new InvalidOperationException("The specified Product Variant does not belong to this Stocktake session.");

        line.RecordCount(systemQuantitySnapshot, physicalQuantity, notes, totalValue);
    }

    public void RefreshSystemSnapshots(IReadOnlyDictionary<Guid, decimal> currentBalancesByVariant)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(currentBalancesByVariant);

        foreach (var line in _lines)
        {
            if (!currentBalancesByVariant.TryGetValue(line.ProductVariantId, out var currentQuantity))
            {
                throw new InvalidOperationException(
                    $"Missing current balance for Product Variant '{line.ProductVariantId}'.");
            }

            QuantityValidation.EnsureNonNegative(currentQuantity, nameof(currentBalancesByVariant));
        }

        foreach (var line in _lines)
        {
            line.RefreshSystemSnapshot(currentBalancesByVariant[line.ProductVariantId]);
        }
    }

    public void EnsureReadyToPost()
    {
        EnsureDraft();

        if (_lines.Any(line => !line.PhysicalQuantity.HasValue))
        {
            throw new InvalidOperationException("All Stocktake lines must have a physical count before posting.");
        }
    }

    public void Post(
        DateTimeOffset postedAtUtc,
        string postedByUserId,
        IReadOnlyDictionary<Guid, Guid> adjustmentMovementIdsByVariant)
    {
        EnsureReadyToPost();
        ArgumentNullException.ThrowIfNull(adjustmentMovementIdsByVariant);

        var trimmedUserId = ValidateUserId(postedByUserId, nameof(postedByUserId));

        foreach (var line in _lines)
        {
            var variance = line.VarianceQuantity!.Value;
            var hasMovement = adjustmentMovementIdsByVariant.TryGetValue(line.ProductVariantId, out var movementId);

            if (variance == 0m)
            {
                if (hasMovement)
                {
                    throw new InvalidOperationException("Zero-variance Stocktake lines must not have an adjustment movement.");
                }
            }
            else
            {
                if (!hasMovement || movementId == Guid.Empty)
                {
                    throw new InvalidOperationException(
                        $"A valid adjustment movement ID is required for non-zero variance on Product Variant '{line.ProductVariantId}'.");
                }
            }
        }

        foreach (var line in _lines)
        {
            if (line.VarianceQuantity!.Value != 0m)
            {
                line.LinkAdjustmentMovement(adjustmentMovementIdsByVariant[line.ProductVariantId]);
            }
        }

        Status = StocktakeStatus.Posted;
        PostedAtUtc = postedAtUtc;
        PostedByUserId = trimmedUserId;
    }

    public void Cancel(DateTimeOffset cancelledAtUtc, string cancelledByUserId)
    {
        EnsureDraft();

        CancelledAtUtc = cancelledAtUtc;
        CancelledByUserId = ValidateUserId(cancelledByUserId, nameof(cancelledByUserId));
        Status = StocktakeStatus.Cancelled;
    }

    private void EnsureDraft()
    {
        if (Status != StocktakeStatus.Draft)
        {
            throw new InvalidOperationException($"Operation is only allowed when Stocktake session is in Draft status (current: {Status}).");
        }
    }

    private static string ValidateUserId(string userId, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var trimmedUserId = userId.Trim();
        if (trimmedUserId.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", paramName);
        }

        return trimmedUserId;
    }

    private static string? NormalizeOptionalNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var trimmedNotes = notes.Trim();
        if (trimmedNotes.Length > NotesMaxLength)
        {
            throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
        }

        return trimmedNotes;
    }
}
