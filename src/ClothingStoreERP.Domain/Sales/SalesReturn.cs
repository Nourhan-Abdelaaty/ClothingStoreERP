using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

public sealed class SalesReturn
{
    public const string ReturnNumberPrefix = "SRET";

    public const int ReturnNumberMaxLength = 50;
    public const int ReasonMaxLength = 500;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private readonly List<SalesReturnLine> _lines = [];

    private SalesReturn()
    {
        ReturnNumber = null!;
        Reason = null!;
        CreatedByUserId = null!;
    }

    private SalesReturn(
        Guid id,
        string returnNumber,
        Guid salesInvoiceId,
        Guid? customerId,
        Guid? exchangeSalesInvoiceId,
        DateOnly returnDate,
        SalesReturnType returnType,
        string reason,
        string? notes,
        decimal totalReturnAmount,
        decimal cashRefundAmount,
        decimal customerCreditAmount,
        decimal balanceReductionAmount,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<SalesReturnLine> lines)
    {
        Id = id;
        ReturnNumber = returnNumber;
        SalesInvoiceId = salesInvoiceId;
        CustomerId = customerId;
        ExchangeSalesInvoiceId = exchangeSalesInvoiceId;
        ReturnDate = returnDate;
        ReturnType = returnType;
        Status = SalesReturnStatus.Draft;
        Reason = reason;
        Notes = notes;
        TotalReturnAmount = totalReturnAmount;
        CashRefundAmount = cashRefundAmount;
        CustomerCreditAmount = customerCreditAmount;
        BalanceReductionAmount = balanceReductionAmount;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// Required, system-generated unique return number (SRET-{yyyyMMdd}-{id[..8]}).
    /// </summary>
    public string ReturnNumber { get; private set; }

    public Guid SalesInvoiceId { get; private set; }

    public Guid WarehouseId { get; private set; }

    /// <summary>
    /// Optional registered customer ID. Null represents a Walk-in customer (no Customer Credit allowed per EC-01).
    /// </summary>
    public Guid? CustomerId { get; private set; }

    /// <summary>
    /// Bidirectional link to the replacement SalesInvoice for Exchange returns (UD-05).
    /// </summary>
    public Guid? ExchangeSalesInvoiceId { get; private set; }

    public DateOnly ReturnDate { get; private set; }

    public SalesReturnType ReturnType { get; private set; }

    public SalesReturnStatus Status { get; private set; }

    public string Reason { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>
    /// Sum of net discounted line return amounts (UD-04).
    /// </summary>
    public decimal TotalReturnAmount { get; private set; }

    public decimal CashRefundAmount { get; private set; }

    public decimal CustomerCreditAmount { get; private set; }

    public decimal BalanceReductionAmount { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public string? ApprovedByUserId { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public IReadOnlyCollection<SalesReturnLine> Lines => _lines.AsReadOnly();

    public static string GenerateReturnNumber(Guid returnId, DateTimeOffset timestampUtc)
    {
        if (returnId == Guid.Empty)
        {
            throw new ArgumentException("Return ID cannot be empty.", nameof(returnId));
        }

        return $"{ReturnNumberPrefix}-{timestampUtc:yyyyMMdd}-{returnId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static SalesReturn CreateDraft(
        Guid id,
        string returnNumber,
        Guid salesInvoiceId,
        Guid? customerId,
        DateOnly returnDate,
        SalesReturnType returnType,
        string reason,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<SalesReturnLine> lines,
        decimal cashRefundAmount = 0m,
        decimal customerCreditAmount = 0m,
        decimal balanceReductionAmount = 0m,
        Guid? exchangeSalesInvoiceId = null,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Sales Return ID cannot be empty.", nameof(id));
        }

        if (salesInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice ID cannot be empty.", nameof(salesInvoiceId));
        }

        if (customerId.HasValue && customerId.Value == Guid.Empty)
        {
            throw new ArgumentException("Customer ID cannot be an empty GUID.", nameof(customerId));
        }

        if (exchangeSalesInvoiceId.HasValue && exchangeSalesInvoiceId.Value == Guid.Empty)
        {
            throw new ArgumentException("Exchange Sales Invoice ID cannot be an empty GUID.", nameof(exchangeSalesInvoiceId));
        }

        if (!Enum.IsDefined(returnType))
        {
            throw new ArgumentOutOfRangeException(nameof(returnType), "Invalid sales return type.");
        }

        var lineList = ValidateLines(id, lines);
        var totalReturnAmount = MoneyValidation.Round2(lineList.Sum(line => line.ReturnAmount));
        if (totalReturnAmount > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(lines), "Total return amount exceeds the maximum supported decimal(18,2) value.");
        }

        ValidateSettlement(customerId, totalReturnAmount, cashRefundAmount, customerCreditAmount, balanceReductionAmount);

        return new SalesReturn(
            id,
            NormalizeRequired(returnNumber, ReturnNumberMaxLength, nameof(returnNumber)),
            salesInvoiceId,
            customerId,
            exchangeSalesInvoiceId,
            returnDate,
            returnType,
            NormalizeRequired(reason, ReasonMaxLength, nameof(reason)),
            NormalizeOptional(notes, NotesMaxLength, nameof(notes)),
            totalReturnAmount,
            cashRefundAmount,
            customerCreditAmount,
            balanceReductionAmount,
            createdAtUtc,
            NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId)),
            lineList);
    }

    public void LinkExchangeSalesInvoice(Guid exchangeSalesInvoiceId)
    {
        if (ReturnType != SalesReturnType.Exchange)
        {
            throw new InvalidOperationException("Only Exchange returns can be linked to a replacement sales invoice.");
        }

        if (exchangeSalesInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Exchange Sales Invoice ID cannot be empty.", nameof(exchangeSalesInvoiceId));
        }

        if (ExchangeSalesInvoiceId.HasValue && ExchangeSalesInvoiceId.Value != exchangeSalesInvoiceId)
        {
            throw new InvalidOperationException("This return is already linked to a different replacement sales invoice.");
        }

        ExchangeSalesInvoiceId = exchangeSalesInvoiceId;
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

    public void Approve(DateTimeOffset approvedAtUtc, string approvedByUserId, decimal refundablePaidAmount)
    {
        EnsureDraft();
        MoneyValidation.EnsureNonNegative(refundablePaidAmount, nameof(refundablePaidAmount));

        if (CashRefundAmount > refundablePaidAmount)
        {
            throw new InvalidOperationException("Cash refund cannot exceed the refundable amount actually paid.");
        }

        // EC-01: Walk-in customers can never receive Customer Credit.
        if (!CustomerId.HasValue && CustomerCreditAmount > 0m)
        {
            throw new InvalidOperationException("Walk-in customers cannot retain an exchange difference as Customer Credit.");
        }

        ApprovedByUserId = NormalizeRequired(approvedByUserId, UserIdMaxLength, nameof(approvedByUserId));
        ApprovedAtUtc = approvedAtUtc;
        Status = SalesReturnStatus.Approved;
    }

    public void Cancel(DateTimeOffset cancelledAtUtc, string cancelledByUserId)
    {
        EnsureDraft();

        CancelledByUserId = NormalizeRequired(cancelledByUserId, UserIdMaxLength, nameof(cancelledByUserId));
        CancelledAtUtc = cancelledAtUtc;
        Status = SalesReturnStatus.Cancelled;
    }

    private void EnsureDraft()
    {
        if (Status != SalesReturnStatus.Draft)
        {
            throw new InvalidOperationException(
                $"Operation is only allowed when Sales Return is in Draft status (current: {Status}).");
        }
    }

    private static void ValidateSettlement(
        Guid? customerId,
        decimal totalReturnAmount,
        decimal cashRefundAmount,
        decimal customerCreditAmount,
        decimal balanceReductionAmount)
    {
        MoneyValidation.EnsureNonNegative(cashRefundAmount, nameof(cashRefundAmount));
        MoneyValidation.EnsureNonNegative(customerCreditAmount, nameof(customerCreditAmount));
        MoneyValidation.EnsureNonNegative(balanceReductionAmount, nameof(balanceReductionAmount));

        // EC-01: Walk-in customers cannot retain excess as Customer Credit.
        if (!customerId.HasValue && customerCreditAmount > 0m)
        {
            throw new InvalidOperationException("Walk-in customers cannot retain an exchange difference as Customer Credit.");
        }

        if (cashRefundAmount + customerCreditAmount + balanceReductionAmount > totalReturnAmount)
        {
            throw new InvalidOperationException("Combined refund, customer credit, and balance reduction cannot exceed total return amount.");
        }
    }

    private static List<SalesReturnLine> ValidateLines(Guid returnId, IEnumerable<SalesReturnLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var lineList = lines.ToList();
        if (lineList.Count == 0)
        {
            throw new ArgumentException("A Sales Return requires at least one line.", nameof(lines));
        }

        var seenInvoiceLineIds = new HashSet<Guid>();
        foreach (var line in lineList)
        {
            ArgumentNullException.ThrowIfNull(line);

            if (line.SalesReturnId != returnId)
            {
                throw new InvalidOperationException("Line return reference does not match this Sales Return.");
            }

            if (!seenInvoiceLineIds.Add(line.SalesInvoiceLineId))
            {
                throw new InvalidOperationException("Duplicate Sales Invoice Line entries are not allowed within a Sales Return.");
            }
        }

        return lineList;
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
