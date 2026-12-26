using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

public readonly record struct SalesInvoiceBalance(
    decimal NetPayable,
    decimal RemainingBalance,
    decimal RefundablePaidAmount);

public sealed class SalesInvoice
{
    public const string DefaultCurrency = "EGP";
    public const string InvoiceNumberPrefix = "SINV";
    public const string DuplicateSkuErrorMessage = "This item has already been added to the invoice.";

    public const int InvoiceNumberMaxLength = 50;
    public const int CurrencyMaxLength = 3;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private readonly List<SalesInvoiceLine> _lines = [];

    private SalesInvoice()
    {
        InvoiceNumber = null!;
        Currency = DefaultCurrency;
        CreatedByUserId = null!;
    }

    private SalesInvoice(
        Guid id,
        string invoiceNumber,
        Guid? customerId,
        SaleType saleType,
        DateOnly invoiceDate,
        DiscountType discountType,
        decimal discountValue,
        decimal subtotal,
        decimal lineDiscountTotal,
        decimal invoiceDiscountAmount,
        decimal discountAmount,
        decimal finalTotal,
        string? notes,
        Guid? exchangeForReturnId,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<SalesInvoiceLine> lines)
    {
        Id = id;
        InvoiceNumber = invoiceNumber;
        CustomerId = customerId;
        SaleType = saleType;
        InvoiceDate = invoiceDate;
        Status = SalesInvoiceStatus.Draft;
        DiscountType = discountType;
        DiscountValue = discountValue;
        Subtotal = subtotal;
        LineDiscountTotal = lineDiscountTotal;
        InvoiceDiscountAmount = invoiceDiscountAmount;
        DiscountAmount = discountAmount;
        FinalTotal = finalTotal;
        Currency = DefaultCurrency;
        Notes = notes;
        ExchangeForReturnId = exchangeForReturnId;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// Required, system-generated unique invoice number (SINV-{yyyyMMdd}-{id[..8]}).
    /// </summary>
    public string InvoiceNumber { get; private set; }

    /// <summary>
    /// Null represents an anonymous Walk-in Customer (Cash sales only; full payment required per UD-01).
    /// </summary>
    public Guid? CustomerId { get; private set; }

    public Guid WarehouseId { get; private set; }

    public SaleType SaleType { get; private set; }

    public DateOnly InvoiceDate { get; private set; }

    public SalesInvoiceStatus Status { get; private set; }

    public DiscountType DiscountType { get; private set; }

    public decimal DiscountValue { get; private set; }

    /// <summary>
    /// Gross sum of all line totals before line-level and invoice-level discounts.
    /// </summary>
    public decimal Subtotal { get; private set; }

    public decimal LineDiscountTotal { get; private set; }

    public decimal InvoiceDiscountAmount { get; private set; }

    /// <summary>
    /// Total discounts = LineDiscountTotal + InvoiceDiscountAmount.
    /// </summary>
    public decimal DiscountAmount { get; private set; }

    public decimal FinalTotal { get; private set; }

    public string Currency { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>
    /// Links a replacement sale invoice back to its originating SalesReturn during an exchange (UD-05).
    /// </summary>
    public Guid? ExchangeForReturnId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public string? ApprovedByUserId { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public IReadOnlyCollection<SalesInvoiceLine> Lines => _lines.AsReadOnly();

    public bool IsWalkIn => !CustomerId.HasValue;

    public static string GenerateInvoiceNumber(Guid invoiceId, DateTimeOffset timestampUtc)
    {
        if (invoiceId == Guid.Empty)
        {
            throw new ArgumentException("Invoice ID cannot be empty.", nameof(invoiceId));
        }

        return $"{InvoiceNumberPrefix}-{timestampUtc:yyyyMMdd}-{invoiceId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static SalesInvoice CreateDraft(
        Guid id,
        string invoiceNumber,
        Guid? customerId,
        SaleType saleType,
        DateOnly invoiceDate,
        DiscountType discountType,
        decimal discountValue,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<SalesInvoiceLine> lines,
        string? notes = null,
        Guid? exchangeForReturnId = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice ID cannot be empty.", nameof(id));
        }

        if (customerId.HasValue && customerId.Value == Guid.Empty)
        {
            throw new ArgumentException("Customer ID cannot be an empty GUID.", nameof(customerId));
        }

        if (exchangeForReturnId.HasValue && exchangeForReturnId.Value == Guid.Empty)
        {
            throw new ArgumentException("Exchange return ID cannot be an empty GUID.", nameof(exchangeForReturnId));
        }

        ValidateSaleTypeAndCustomer(saleType, customerId);

        var normalizedInvoiceNumber = NormalizeRequired(invoiceNumber, InvoiceNumberMaxLength, nameof(invoiceNumber));
        var normalizedNotes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId));
        var lineList = ValidateLines(id, lines);

        var (subtotal, lineDiscountTotal, normalizedDiscountValue, invoiceDiscountAmount, totalDiscount, finalTotal) =
            CalculateTotals(lineList, discountType, discountValue);

        return new SalesInvoice(
            id,
            normalizedInvoiceNumber,
            customerId,
            saleType,
            invoiceDate,
            discountType,
            normalizedDiscountValue,
            subtotal,
            lineDiscountTotal,
            invoiceDiscountAmount,
            totalDiscount,
            finalTotal,
            normalizedNotes,
            exchangeForReturnId,
            createdAtUtc,
            normalizedUserId,
            lineList);
    }

    public void UpdateDraft(
        Guid? customerId,
        SaleType saleType,
        DateOnly invoiceDate,
        DiscountType discountType,
        decimal discountValue,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId,
        IEnumerable<SalesInvoiceLine> lines,
        string? notes = null)
    {
        EnsureDraft();

        if (customerId.HasValue && customerId.Value == Guid.Empty)
        {
            throw new ArgumentException("Customer ID cannot be an empty GUID.", nameof(customerId));
        }

        ValidateSaleTypeAndCustomer(saleType, customerId);

        var normalizedNotes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = NormalizeRequired(updatedByUserId, UserIdMaxLength, nameof(updatedByUserId));
        var lineList = ValidateLines(Id, lines);

        var (subtotal, lineDiscountTotal, normalizedDiscountValue, invoiceDiscountAmount, totalDiscount, finalTotal) =
            CalculateTotals(lineList, discountType, discountValue);

        CustomerId = customerId;
        SaleType = saleType;
        InvoiceDate = invoiceDate;
        DiscountType = discountType;
        DiscountValue = normalizedDiscountValue;
        Subtotal = subtotal;
        LineDiscountTotal = lineDiscountTotal;
        InvoiceDiscountAmount = invoiceDiscountAmount;
        DiscountAmount = totalDiscount;
        FinalTotal = finalTotal;
        Notes = normalizedNotes;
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

    public void Approve(DateTimeOffset approvedAtUtc, string approvedByUserId, decimal paymentAmountAtApproval = 0m)
    {
        EnsureDraft();
        MoneyValidation.EnsureNonNegative(paymentAmountAtApproval, nameof(paymentAmountAtApproval));

        if (paymentAmountAtApproval > FinalTotal)
        {
            throw new InvalidOperationException("Payment amount cannot exceed the invoice final total.");
        }

        // UD-01: Walk-in customers must pay the full invoice amount at completion/approval.
        if (IsWalkIn && paymentAmountAtApproval != FinalTotal)
        {
            throw new InvalidOperationException("Walk-in customers must pay the full invoice amount.");
        }

        ApprovedByUserId = NormalizeRequired(approvedByUserId, UserIdMaxLength, nameof(approvedByUserId));
        ApprovedAtUtc = approvedAtUtc;
        Status = SalesInvoiceStatus.Approved;
    }

    public void Cancel(DateTimeOffset cancelledAtUtc, string cancelledByUserId)
    {
        EnsureDraft();

        CancelledByUserId = NormalizeRequired(cancelledByUserId, UserIdMaxLength, nameof(cancelledByUserId));
        CancelledAtUtc = cancelledAtUtc;
        Status = SalesInvoiceStatus.Cancelled;
    }

    public void SetDraftSaleType(SaleType saleType)
    {
        EnsureDraft();
        ValidateSaleTypeAndCustomer(saleType, CustomerId);
        SaleType = saleType;
    }

    public SalesInvoiceBalance CalculateBalance(
        decimal totalReturned,
        decimal totalActivePaid,
        decimal totalCashRefunded = 0m,
        decimal exchangeOffsetApplied = 0m)
    {
        MoneyValidation.EnsureNonNegative(totalReturned, nameof(totalReturned));
        MoneyValidation.EnsureNonNegative(totalActivePaid, nameof(totalActivePaid));
        MoneyValidation.EnsureNonNegative(totalCashRefunded, nameof(totalCashRefunded));
        MoneyValidation.EnsureNonNegative(exchangeOffsetApplied, nameof(exchangeOffsetApplied));

        var netPayable = Math.Max(0m, FinalTotal - totalReturned - exchangeOffsetApplied);
        var remainingBalance = Math.Max(0m, FinalTotal - totalReturned - totalActivePaid - exchangeOffsetApplied);
        var refundablePaidAmount = Math.Max(0m, totalActivePaid - totalCashRefunded);

        return new SalesInvoiceBalance(netPayable, remainingBalance, refundablePaidAmount);
    }

    /// <summary>
    /// Computes the net effective monetary value of a line after BOTH line-level and
    /// proportionally allocated invoice-level discounts (UD-04).
    /// Rounding remainder is assigned deterministically to the last line with positive net total.
    /// </summary>
    public decimal GetEffectiveNetLineTotal(Guid salesInvoiceLineId)
    {
        var line = _lines.SingleOrDefault(candidate => candidate.Id == salesInvoiceLineId)
            ?? throw new InvalidOperationException("Sales Invoice Line does not belong to this invoice.");

        var netSubtotal = _lines.Sum(candidate => candidate.NetLineTotal);
        if (netSubtotal == 0m || InvoiceDiscountAmount == 0m)
        {
            return line.NetLineTotal;
        }

        var positiveLines = _lines.Where(candidate => candidate.NetLineTotal > 0m).ToList();
        decimal allocatedSoFar = 0m;

        for (var i = 0; i < positiveLines.Count; i++)
        {
            var current = positiveLines[i];
            decimal share;

            if (i == positiveLines.Count - 1)
            {
                share = InvoiceDiscountAmount - allocatedSoFar;
            }
            else
            {
                share = MoneyValidation.Round2(InvoiceDiscountAmount * (current.NetLineTotal / netSubtotal));
                allocatedSoFar += share;
            }

            if (current.Id == salesInvoiceLineId)
            {
                return Math.Max(0m, current.NetLineTotal - share);
            }
        }

        return line.NetLineTotal;
    }

    /// <summary>
    /// Calculates the net discounted return amount for a partial or full quantity of a line (UD-04).
    /// Absorbs rounding remainder when returning the final remaining quantity of that line.
    /// </summary>
    public decimal CalculateReturnAmountForLine(
        Guid salesInvoiceLineId,
        decimal requestedReturnQuantity,
        decimal alreadyReturnedQuantity,
        decimal alreadyReturnedAmount)
    {
        var line = _lines.SingleOrDefault(candidate => candidate.Id == salesInvoiceLineId)
            ?? throw new InvalidOperationException("Sales Invoice Line does not belong to this invoice.");

        QuantityValidation.EnsurePositive(requestedReturnQuantity, nameof(requestedReturnQuantity));
        QuantityValidation.EnsureNonNegative(alreadyReturnedQuantity, nameof(alreadyReturnedQuantity));
        MoneyValidation.EnsureNonNegative(alreadyReturnedAmount, nameof(alreadyReturnedAmount));

        if (alreadyReturnedQuantity + requestedReturnQuantity > line.Quantity)
        {
            throw new InvalidOperationException("Total returned quantity cannot exceed the original sold quantity.");
        }

        var effectiveLineTotal = GetEffectiveNetLineTotal(salesInvoiceLineId);

        if (alreadyReturnedQuantity + requestedReturnQuantity == line.Quantity)
        {
            return Math.Max(0m, effectiveLineTotal - alreadyReturnedAmount);
        }

        var proportionalAmount = MoneyValidation.Round2(effectiveLineTotal * (requestedReturnQuantity / line.Quantity));
        var remainingReturnableAmount = Math.Max(0m, effectiveLineTotal - alreadyReturnedAmount);

        return Math.Min(proportionalAmount, remainingReturnableAmount);
    }

    private void EnsureDraft()
    {
        if (Status != SalesInvoiceStatus.Draft)
        {
            throw new InvalidOperationException(
                $"Operation is only allowed when Sales Invoice is in Draft status (current: {Status}).");
        }
    }

    private static void ValidateSaleTypeAndCustomer(SaleType saleType, Guid? customerId)
    {
        if (!Enum.IsDefined(saleType))
        {
            throw new ArgumentOutOfRangeException(nameof(saleType), "Invalid sale type.");
        }

        // UD-01: Walk-in customers cannot make credit sales.
        if (saleType == SaleType.Credit && !customerId.HasValue)
        {
            throw new InvalidOperationException("Credit sales require a registered customer.");
        }
    }

    private static List<SalesInvoiceLine> ValidateLines(Guid invoiceId, IEnumerable<SalesInvoiceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var lineList = lines.ToList();
        if (lineList.Count == 0)
        {
            throw new ArgumentException("A Sales Invoice requires at least one line.", nameof(lines));
        }

        var seenVariantIds = new HashSet<Guid>();
        foreach (var line in lineList)
        {
            ArgumentNullException.ThrowIfNull(line);

            if (line.SalesInvoiceId != invoiceId)
            {
                throw new InvalidOperationException("Line invoice reference does not match this Sales Invoice.");
            }

            // UD-08: Reject duplicate Product Variant/SKU lines; never auto-merge.
            if (!seenVariantIds.Add(line.ProductVariantId))
            {
                throw new InvalidOperationException(DuplicateSkuErrorMessage);
            }
        }

        return lineList;
    }

    private static (
        decimal Subtotal,
        decimal LineDiscountTotal,
        decimal DiscountValue,
        decimal InvoiceDiscountAmount,
        decimal TotalDiscount,
        decimal FinalTotal)
        CalculateTotals(IReadOnlyList<SalesInvoiceLine> lines, DiscountType discountType, decimal discountValue)
    {
        if (!Enum.IsDefined(discountType))
        {
            throw new ArgumentOutOfRangeException(nameof(discountType), "Invalid discount type.");
        }

        var subtotal = MoneyValidation.Round2(lines.Sum(line => line.GrossLineTotal));
        var lineDiscountTotal = MoneyValidation.Round2(lines.Sum(line => line.LineDiscountAmount));
        var netSubtotal = subtotal - lineDiscountTotal;

        if (subtotal > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(lines), "Invoice subtotal exceeds the maximum supported decimal(18,2) value.");
        }

        decimal normalizedValue;
        decimal invoiceDiscountAmount;

        switch (discountType)
        {
            case DiscountType.None:
                normalizedValue = 0m;
                invoiceDiscountAmount = 0m;
                break;

            case DiscountType.FixedAmount:
                MoneyValidation.EnsureNonNegative(discountValue, nameof(discountValue));
                if (discountValue > netSubtotal)
                {
                    throw new ArgumentOutOfRangeException(nameof(discountValue), "Total discounts cannot exceed the invoice subtotal.");
                }

                normalizedValue = discountValue;
                invoiceDiscountAmount = discountValue;
                break;

            case DiscountType.Percentage:
                MoneyValidation.EnsureNonNegative(discountValue, nameof(discountValue));
                if (discountValue > 100m)
                {
                    throw new ArgumentOutOfRangeException(nameof(discountValue), "Percentage discount must be between 0 and 100.");
                }

                normalizedValue = discountValue;
                invoiceDiscountAmount = MoneyValidation.Round2(netSubtotal * discountValue / 100m);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(discountType), "Invalid discount type.");
        }

        var totalDiscount = lineDiscountTotal + invoiceDiscountAmount;
        if (totalDiscount > subtotal)
        {
            throw new InvalidOperationException("Total discounts cannot exceed the invoice subtotal.");
        }

        var finalTotal = subtotal - totalDiscount;
        if (finalTotal < 0m)
        {
            throw new InvalidOperationException("Invoice final total cannot be negative.");
        }

        return (subtotal, lineDiscountTotal, normalizedValue, invoiceDiscountAmount, totalDiscount, finalTotal);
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
