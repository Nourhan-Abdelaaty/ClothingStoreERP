namespace ClothingStoreERP.Domain.Inventory;

public sealed class StockTransfer
{
    public const string TransferNumberPrefix = "TRF";
    public const int TransferNumberMaxLength = 50;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private readonly List<StockTransferLine> _lines = [];

    private StockTransfer()
    {
        TransferNumber = null!;
        CreatedByUserId = null!;
    }

    private StockTransfer(
        Guid id,
        string transferNumber,
        Guid fromWarehouseId,
        Guid toWarehouseId,
        DateOnly transferDate,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<StockTransferLine> lines)
    {
        Id = id;
        TransferNumber = transferNumber;
        FromWarehouseId = fromWarehouseId;
        ToWarehouseId = toWarehouseId;
        TransferDate = transferDate;
        Status = StockTransferStatus.Draft;
        Notes = notes;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    public string TransferNumber { get; private set; }

    public Guid FromWarehouseId { get; private set; }

    public Guid ToWarehouseId { get; private set; }

    public DateOnly TransferDate { get; private set; }

    public StockTransferStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? PostedAtUtc { get; private set; }

    public string? PostedByUserId { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public IReadOnlyCollection<StockTransferLine> Lines => _lines.AsReadOnly();

    public static string GenerateTransferNumber(Guid transferId, DateTimeOffset timestampUtc)
    {
        if (transferId == Guid.Empty)
        {
            throw new ArgumentException("Transfer ID cannot be empty.", nameof(transferId));
        }

        return $"{TransferNumberPrefix}-{timestampUtc:yyyyMMdd}-{transferId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static StockTransfer CreateDraft(
        Guid fromWarehouseId,
        Guid toWarehouseId,
        DateOnly transferDate,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<StockTransferLine> lines)
    {
        if (fromWarehouseId == Guid.Empty)
        {
            throw new ArgumentException("Source warehouse ID cannot be empty.", nameof(fromWarehouseId));
        }

        if (toWarehouseId == Guid.Empty)
        {
            throw new ArgumentException("Destination warehouse ID cannot be empty.", nameof(toWarehouseId));
        }

        if (fromWarehouseId == toWarehouseId)
        {
            throw new ArgumentException("Source and destination warehouses must be different.", nameof(toWarehouseId));
        }

        var normalizedUserId = NormalizeRequiredUserId(createdByUserId, nameof(createdByUserId));
        var normalizedNotes = NormalizeOptionalNotes(notes);
        var lineList = lines?.ToList() ?? throw new ArgumentNullException(nameof(lines));

        if (lineList.Count == 0)
        {
            throw new ArgumentException("At least one transfer line is required.", nameof(lines));
        }

        if (lineList.Select(l => l.ProductVariantId).Distinct().Count() != lineList.Count)
        {
            throw new InvalidOperationException("Duplicate product variants are not allowed in the same stock transfer.");
        }

        var id = Guid.NewGuid();
        var transferNumber = GenerateTransferNumber(id, createdAtUtc);

        foreach (var line in lineList)
        {
            line.AssignTransfer(id);
        }

        return new StockTransfer(
            id,
            transferNumber,
            fromWarehouseId,
            toWarehouseId,
            transferDate,
            normalizedNotes,
            createdAtUtc,
            normalizedUserId,
            lineList);
    }

    public void Post(DateTimeOffset postedAtUtc, string postedByUserId)
    {
        if (Status != StockTransferStatus.Draft)
        {
            throw new InvalidOperationException("Only draft stock transfers can be posted.");
        }

        Status = StockTransferStatus.Posted;
        PostedAtUtc = postedAtUtc;
        PostedByUserId = NormalizeRequiredUserId(postedByUserId, nameof(postedByUserId));
    }

    public void Cancel(DateTimeOffset cancelledAtUtc, string cancelledByUserId)
    {
        if (Status != StockTransferStatus.Draft)
        {
            throw new InvalidOperationException("Only draft stock transfers can be cancelled.");
        }

        Status = StockTransferStatus.Cancelled;
        CancelledAtUtc = cancelledAtUtc;
        CancelledByUserId = NormalizeRequiredUserId(cancelledByUserId, nameof(cancelledByUserId));
    }

    private static string NormalizeRequiredUserId(string userId, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId, paramName);
        var trimmed = userId.Trim();
        if (trimmed.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", paramName);
        }

        return trimmed;
    }

    private static string? NormalizeOptionalNotes(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes))
        {
            return null;
        }

        var trimmed = notes.Trim();
        if (trimmed.Length > NotesMaxLength)
        {
            throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
        }

        return trimmed;
    }
}
