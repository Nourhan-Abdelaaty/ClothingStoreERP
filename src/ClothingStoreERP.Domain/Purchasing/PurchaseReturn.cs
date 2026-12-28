namespace ClothingStoreERP.Domain.Purchasing;

public sealed class PurchaseReturn
{
    public const string ReturnNumberPrefix = "PRET";

    public const int ReturnNumberMaxLength = 50;
    public const int ReasonMaxLength = 500;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private readonly List<PurchaseReturnLine> _lines = [];

    private PurchaseReturn()
    {
        ReturnNumber = null!;
        Reason = null!;
        CreatedByUserId = null!;
    }

    private PurchaseReturn(
        Guid id,
        string returnNumber,
        Guid purchaseInvoiceId,
        Guid supplierId,
        DateOnly returnDate,
        string reason,
        string? notes,
        decimal totalReturnAmount,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<PurchaseReturnLine> lines)
    {
        Id = id;
        ReturnNumber = returnNumber;
        PurchaseInvoiceId = purchaseInvoiceId;
        SupplierId = supplierId;
        ReturnDate = returnDate;
        Status = PurchaseReturnStatus.Draft;
        Reason = reason;
        Notes = notes;
        TotalReturnAmount = totalReturnAmount;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    public string ReturnNumber { get; private set; }

    public Guid PurchaseInvoiceId { get; private set; }

    public Guid SupplierId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public DateOnly ReturnDate { get; private set; }

    public PurchaseReturnStatus Status { get; private set; }

    public string Reason { get; private set; }

    public string? Notes { get; private set; }

    public decimal TotalReturnAmount { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public string? ApprovedByUserId { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public IReadOnlyCollection<PurchaseReturnLine> Lines => _lines.AsReadOnly();

    public static string GenerateReturnNumber(Guid returnId, DateTimeOffset timestampUtc)
    {
        if (returnId == Guid.Empty)
        {
            throw new ArgumentException("Return ID cannot be empty.", nameof(returnId));
        }

        return $"{ReturnNumberPrefix}-{timestampUtc:yyyyMMdd}-{returnId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static PurchaseReturn CreateDraft(
        Guid id,
        string returnNumber,
        Guid purchaseInvoiceId,
        Guid supplierId,
        DateOnly returnDate,
        string reason,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<PurchaseReturnLine> lines,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Purchase Return ID cannot be empty.", nameof(id));
        }

        if (purchaseInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Invoice ID cannot be empty.", nameof(purchaseInvoiceId));
        }

        if (supplierId == Guid.Empty)
        {
            throw new ArgumentException("Supplier ID cannot be empty.", nameof(supplierId));
        }

        var normalizedReturnNumber = NormalizeRequired(returnNumber, ReturnNumberMaxLength, nameof(returnNumber));
        var normalizedReason = NormalizeRequired(reason, ReasonMaxLength, nameof(reason));
        var normalizedNotes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId));
        var lineList = ValidateLines(id, lines);
        var totalReturnAmount = CalculateTotalReturnAmount(lineList);

        return new PurchaseReturn(
            id,
            normalizedReturnNumber,
            purchaseInvoiceId,
            supplierId,
            returnDate,
            normalizedReason,
            normalizedNotes,
            totalReturnAmount,
            createdAtUtc,
            normalizedUserId,
            lineList);
    }

    public void UpdateDraft(
        DateOnly returnDate,
        string reason,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId,
        IEnumerable<PurchaseReturnLine> lines,
        string? notes = null)
    {
        EnsureDraft();

        var normalizedReason = NormalizeRequired(reason, ReasonMaxLength, nameof(reason));
        var normalizedNotes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = NormalizeRequired(updatedByUserId, UserIdMaxLength, nameof(updatedByUserId));
        var lineList = ValidateLines(Id, lines);
        var totalReturnAmount = CalculateTotalReturnAmount(lineList);

        ReturnDate = returnDate;
        Reason = normalizedReason;
        Notes = normalizedNotes;
        TotalReturnAmount = totalReturnAmount;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = normalizedUserId;

        _lines.Clear();
        _lines.AddRange(lineList);
    }

    public void SetWarehouse(Guid warehouseId)
    {
        EnsureDraft();

        if (warehouseId == Guid.Empty)
        {
            throw new ArgumentException("Warehouse ID cannot be empty.", nameof(warehouseId));
        }

        WarehouseId = warehouseId;
    }

    public void ApplyDiscountProration(
        decimal originalInvoiceSubtotal,
        decimal originalInvoiceDiscount,
        decimal totalInvoiceAcceptedQuantity,
        decimal alreadyReturnedQuantity,
        decimal previouslyReversedDiscount)
    {
        EnsureDraft();

        if (originalInvoiceDiscount < 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(originalInvoiceDiscount), "Original invoice discount cannot be negative.");
        }

        if (originalInvoiceDiscount == 0m)
        {
            foreach (var line in _lines)
            {
                line.ApplyDiscountProration(0m);
            }

            TotalReturnAmount = CalculateTotalReturnAmount(_lines);
            return;
        }

        if (originalInvoiceSubtotal <= 0m)
        {
            throw new InvalidOperationException("Original invoice subtotal must be positive when invoice discount is positive.");
        }

        var remainingDiscount = MoneyValidation.Round2(originalInvoiceDiscount - previouslyReversedDiscount);
        if (remainingDiscount < 0m)
        {
            throw new InvalidOperationException("Previously reversed discount exceeds the original invoice discount.");
        }

        var currentPositiveReturnQty = _lines
            .Where(l => l.GrossReturnAmount > 0m)
            .Sum(l => l.ReturnQuantity);
        var isFinalReturn = totalInvoiceAcceptedQuantity > 0m
            && (alreadyReturnedQuantity + currentPositiveReturnQty) == totalInvoiceAcceptedQuantity;

        var orderedLines = _lines.OrderBy(l => l.PurchaseInvoiceLineId).ToList();
        var lastPositiveLineIndex = -1;
        for (var i = 0; i < orderedLines.Count; i++)
        {
            if (orderedLines[i].GrossReturnAmount > 0m)
            {
                lastPositiveLineIndex = i;
            }
        }

        decimal allocatedSoFar = 0m;

        for (var i = 0; i < orderedLines.Count; i++)
        {
            var line = orderedLines[i];
            if (line.GrossReturnAmount <= 0m)
            {
                line.ApplyDiscountProration(0m);
                continue;
            }

            var isLastPositiveLine = i == lastPositiveLineIndex;
            decimal share;

            if (isFinalReturn && isLastPositiveLine)
            {
                share = MoneyValidation.Round2(remainingDiscount - allocatedSoFar);
            }
            else
            {
                share = MoneyValidation.Round2(originalInvoiceDiscount * line.GrossReturnAmount / originalInvoiceSubtotal);
                var maxRemaining = MoneyValidation.Round2(remainingDiscount - allocatedSoFar);
                if (share > maxRemaining)
                {
                    share = maxRemaining;
                }
            }

            if (share < 0m)
            {
                share = 0m;
            }
            else if (share > line.GrossReturnAmount)
            {
                share = line.GrossReturnAmount;
            }

            line.ApplyDiscountProration(share);
            allocatedSoFar = MoneyValidation.Round2(allocatedSoFar + share);
        }

        TotalReturnAmount = CalculateTotalReturnAmount(_lines);
    }

    /// <summary>
    /// Prorates invoice-level discount strictly against each original invoice line's exact received
    /// discount share (matching InventoryCosting.ProratePurchaseInvoiceNetCosts), absorbing rounding
    /// residuals on the final return of each individual invoice line so partial returns never leave
    /// ±0.01 drift or trigger NegativeInventoryValueException.
    /// </summary>
    public void ApplyPerLineDiscountProration(
        IReadOnlyDictionary<Guid, decimal> receivedDiscountByInvoiceLineId,
        IReadOnlyDictionary<Guid, decimal> acceptedQuantityByInvoiceLineId,
        IReadOnlyDictionary<Guid, decimal> alreadyReturnedQuantityByInvoiceLineId,
        IReadOnlyDictionary<Guid, decimal> previouslyReversedDiscountByInvoiceLineId)
    {
        EnsureDraft();
        ArgumentNullException.ThrowIfNull(receivedDiscountByInvoiceLineId);
        ArgumentNullException.ThrowIfNull(acceptedQuantityByInvoiceLineId);
        ArgumentNullException.ThrowIfNull(alreadyReturnedQuantityByInvoiceLineId);
        ArgumentNullException.ThrowIfNull(previouslyReversedDiscountByInvoiceLineId);

        var allocatedQtyByLine = new Dictionary<Guid, decimal>();
        var allocatedDiscountByLine = new Dictionary<Guid, decimal>();

        foreach (var line in _lines.OrderBy(l => l.PurchaseInvoiceLineId).ThenBy(l => l.Id))
        {
            if (line.GrossReturnAmount <= 0m)
            {
                line.ApplyDiscountProration(0m);
                continue;
            }

            if (!receivedDiscountByInvoiceLineId.TryGetValue(line.PurchaseInvoiceLineId, out var receivedDiscount)
                || receivedDiscount <= 0m)
            {
                line.ApplyDiscountProration(0m);
                continue;
            }

            if (!acceptedQuantityByInvoiceLineId.TryGetValue(line.PurchaseInvoiceLineId, out var acceptedQty)
                || acceptedQty <= 0m)
            {
                line.ApplyDiscountProration(0m);
                continue;
            }

            var priorQty = alreadyReturnedQuantityByInvoiceLineId.GetValueOrDefault(line.PurchaseInvoiceLineId)
                           + allocatedQtyByLine.GetValueOrDefault(line.PurchaseInvoiceLineId);
            var priorDiscount = previouslyReversedDiscountByInvoiceLineId.GetValueOrDefault(line.PurchaseInvoiceLineId)
                                + allocatedDiscountByLine.GetValueOrDefault(line.PurchaseInvoiceLineId);
            var remainingDiscount = MoneyValidation.Round2(receivedDiscount - priorDiscount);
            if (remainingDiscount < 0m)
            {
                throw new InvalidOperationException(
                    $"Previously reversed discount ({priorDiscount:F2}) exceeds the received discount share ({receivedDiscount:F2}) for invoice line '{line.PurchaseInvoiceLineId}'.");
            }

            var returnedAfter = priorQty + line.ReturnQuantity;
            decimal share;
            if (returnedAfter == acceptedQty)
            {
                // Final return of this invoice line absorbs any penny residual so exact received net cost is reversed.
                share = remainingDiscount;
            }
            else
            {
                share = MoneyValidation.Round2(receivedDiscount * line.ReturnQuantity / acceptedQty);
                if (share > remainingDiscount)
                {
                    share = remainingDiscount;
                }
            }

            if (share < 0m)
            {
                share = 0m;
            }
            else if (share > line.GrossReturnAmount)
            {
                share = line.GrossReturnAmount;
            }

            line.ApplyDiscountProration(share);
            allocatedQtyByLine[line.PurchaseInvoiceLineId] = allocatedQtyByLine.GetValueOrDefault(line.PurchaseInvoiceLineId) + line.ReturnQuantity;
            allocatedDiscountByLine[line.PurchaseInvoiceLineId] = MoneyValidation.Round2(allocatedDiscountByLine.GetValueOrDefault(line.PurchaseInvoiceLineId) + share);
        }

        TotalReturnAmount = CalculateTotalReturnAmount(_lines);
    }

    public decimal GrossTotalReturnAmount => MoneyValidation.Round2(_lines.Sum(line => line.GrossReturnAmount));

    public decimal TotalProratedDiscountAmount => MoneyValidation.Round2(_lines.Sum(line => line.ProratedDiscountAmount));

    public void Approve(DateTimeOffset approvedAtUtc, string approvedByUserId)
    {
        EnsureDraft();

        ApprovedByUserId = NormalizeRequired(approvedByUserId, UserIdMaxLength, nameof(approvedByUserId));
        ApprovedAtUtc = approvedAtUtc;
        Status = PurchaseReturnStatus.Approved;
    }

    public void Cancel(DateTimeOffset cancelledAtUtc, string cancelledByUserId)
    {
        EnsureDraft();

        CancelledByUserId = NormalizeRequired(cancelledByUserId, UserIdMaxLength, nameof(cancelledByUserId));
        CancelledAtUtc = cancelledAtUtc;
        Status = PurchaseReturnStatus.Cancelled;
    }

    private void EnsureDraft()
    {
        if (Status != PurchaseReturnStatus.Draft)
        {
            throw new InvalidOperationException(
                $"Operation is only allowed when Purchase Return is in Draft status (current: {Status}).");
        }
    }

    private static List<PurchaseReturnLine> ValidateLines(Guid returnId, IEnumerable<PurchaseReturnLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var lineList = lines.ToList();
        if (lineList.Count == 0)
        {
            throw new ArgumentException("A Purchase Return requires at least one line.", nameof(lines));
        }

        var seenInvoiceLineIds = new HashSet<Guid>();
        foreach (var line in lineList)
        {
            ArgumentNullException.ThrowIfNull(line);

            if (line.PurchaseReturnId != returnId)
            {
                throw new InvalidOperationException("Line return reference does not match this Purchase Return.");
            }

            if (!seenInvoiceLineIds.Add(line.PurchaseInvoiceLineId))
            {
                throw new InvalidOperationException("Duplicate Purchase Invoice Line entries are not allowed within a Purchase Return.");
            }
        }

        return lineList;
    }

    private static decimal CalculateTotalReturnAmount(IReadOnlyList<PurchaseReturnLine> lines)
    {
        var total = MoneyValidation.Round2(lines.Sum(line => line.ReturnAmount));
        if (total > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(lines), "Total return amount exceeds the maximum supported decimal(18,2) value.");
        }

        return total;
    }

    private static string NormalizeRequired(string value, int maxLength, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }

    private static string? NormalizeOptional(string? value, int maxLength, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > maxLength)
        {
            throw new ArgumentException($"Value cannot exceed {maxLength} characters.", paramName);
        }

        return trimmed;
    }
}
