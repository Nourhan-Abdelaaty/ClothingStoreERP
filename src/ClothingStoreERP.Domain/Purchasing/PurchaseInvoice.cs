namespace ClothingStoreERP.Domain.Purchasing;

public readonly record struct PurchaseInvoiceBalance(
    decimal NetPayable,
    decimal RemainingBalance,
    decimal CreditDueInformational);

public sealed class PurchaseInvoice
{
    public const string DefaultCurrency = "EGP";
    public const string InvoiceNumberPrefix = "PINV";

    public const int InvoiceNumberMaxLength = 50;
    public const int SupplierInvoiceNumberMaxLength = 100;
    public const int CurrencyMaxLength = 3;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private readonly List<PurchaseInvoiceLine> _lines = [];

    private PurchaseInvoice()
    {
        InvoiceNumber = null!;
        Currency = DefaultCurrency;
        CreatedByUserId = null!;
    }

    private PurchaseInvoice(
        Guid id,
        string invoiceNumber,
        Guid supplierId,
        string? supplierInvoiceNumber,
        DateOnly invoiceDate,
        DiscountType discountType,
        decimal discountValue,
        decimal subtotal,
        decimal discountAmount,
        decimal finalTotal,
        decimal initialPaidAmount,
        PaymentMethod? initialPaymentMethod,
        string? initialPaymentReferenceNumber,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<PurchaseInvoiceLine> lines)
    {
        Id = id;
        InvoiceNumber = invoiceNumber;
        SupplierId = supplierId;
        SupplierInvoiceNumber = supplierInvoiceNumber;
        InvoiceDate = invoiceDate;
        Status = PurchaseInvoiceStatus.Draft;
        DiscountType = discountType;
        DiscountValue = discountValue;
        Subtotal = subtotal;
        DiscountAmount = discountAmount;
        FinalTotal = finalTotal;
        InitialPaidAmount = initialPaidAmount;
        InitialPaymentMethod = initialPaymentMethod;
        InitialPaymentReferenceNumber = initialPaymentReferenceNumber;
        Currency = DefaultCurrency;
        Notes = notes;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        _lines.AddRange(lines);
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// Required, system-generated unique invoice number (PINV-{yyyyMMdd}-{id[..8]}).
    /// </summary>
    public string InvoiceNumber { get; private set; }

    public Guid SupplierId { get; private set; }

    public Guid WarehouseId { get; private set; }

    /// <summary>
    /// Optional, manually entered supplier invoice reference number.
    /// </summary>
    public string? SupplierInvoiceNumber { get; private set; }

    public DateOnly InvoiceDate { get; private set; }

    public PurchaseInvoiceStatus Status { get; private set; }

    public DiscountType DiscountType { get; private set; }

    public decimal DiscountValue { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal DiscountAmount { get; private set; }

    public decimal FinalTotal { get; private set; }

    /// <summary>
    /// Optional initial payment amount entered on a Draft invoice (0..FinalTotal).
    /// Converted into a real SupplierPayment atomically upon invoice approval.
    /// </summary>
    public decimal InitialPaidAmount { get; private set; }

    /// <summary>
    /// Payment method for the initial payment; required when InitialPaidAmount > 0.
    /// </summary>
    public PaymentMethod? InitialPaymentMethod { get; private set; }

    /// <summary>
    /// Optional reference number for the initial payment (BankTransfer / VodafoneCash only; cleared for Cash or zero paid).
    /// </summary>
    public string? InitialPaymentReferenceNumber { get; private set; }

    public string Currency { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }

    public DateTimeOffset? ApprovedAtUtc { get; private set; }

    public string? ApprovedByUserId { get; private set; }

    public DateTimeOffset? CancelledAtUtc { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public IReadOnlyCollection<PurchaseInvoiceLine> Lines => _lines.AsReadOnly();

    public static string GenerateInvoiceNumber(Guid invoiceId, DateTimeOffset timestampUtc)
    {
        if (invoiceId == Guid.Empty)
        {
            throw new ArgumentException("Invoice ID cannot be empty.", nameof(invoiceId));
        }

        return $"{InvoiceNumberPrefix}-{timestampUtc:yyyyMMdd}-{invoiceId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static PurchaseInvoice CreateDraft(
        Guid id,
        string invoiceNumber,
        Guid supplierId,
        DateOnly invoiceDate,
        DiscountType discountType,
        decimal discountValue,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<PurchaseInvoiceLine> lines,
        string? supplierInvoiceNumber = null,
        string? notes = null,
        decimal initialPaidAmount = 0m,
        PaymentMethod? initialPaymentMethod = null,
        string? initialPaymentReferenceNumber = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Purchase Invoice ID cannot be empty.", nameof(id));
        }

        if (supplierId == Guid.Empty)
        {
            throw new ArgumentException("Supplier ID cannot be empty.", nameof(supplierId));
        }

        var normalizedInvoiceNumber = NormalizeRequired(invoiceNumber, InvoiceNumberMaxLength, nameof(invoiceNumber));
        var normalizedSupplierInvoiceNumber = NormalizeOptional(supplierInvoiceNumber, SupplierInvoiceNumberMaxLength, nameof(supplierInvoiceNumber));
        var normalizedNotes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId));
        var lineList = ValidateLines(id, lines);

        var (subtotal, normalizedDiscountValue, discountAmount, finalTotal) =
            CalculateTotals(lineList, discountType, discountValue);

        var (normalizedPaidAmount, normalizedPaymentMethod, normalizedReferenceNumber) =
            ValidateInitialPayment(initialPaidAmount, initialPaymentMethod, initialPaymentReferenceNumber, finalTotal);

        return new PurchaseInvoice(
            id,
            normalizedInvoiceNumber,
            supplierId,
            normalizedSupplierInvoiceNumber,
            invoiceDate,
            discountType,
            normalizedDiscountValue,
            subtotal,
            discountAmount,
            finalTotal,
            normalizedPaidAmount,
            normalizedPaymentMethod,
            normalizedReferenceNumber,
            normalizedNotes,
            createdAtUtc,
            normalizedUserId,
            lineList);
    }

    public void UpdateDraft(
        Guid supplierId,
        DateOnly invoiceDate,
        DiscountType discountType,
        decimal discountValue,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId,
        IEnumerable<PurchaseInvoiceLine> lines,
        string? supplierInvoiceNumber = null,
        string? notes = null,
        decimal initialPaidAmount = 0m,
        PaymentMethod? initialPaymentMethod = null,
        string? initialPaymentReferenceNumber = null)
    {
        EnsureDraft();

        if (supplierId == Guid.Empty)
        {
            throw new ArgumentException("Supplier ID cannot be empty.", nameof(supplierId));
        }

        var normalizedSupplierInvoiceNumber = NormalizeOptional(supplierInvoiceNumber, SupplierInvoiceNumberMaxLength, nameof(supplierInvoiceNumber));
        var normalizedNotes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        var normalizedUserId = NormalizeRequired(updatedByUserId, UserIdMaxLength, nameof(updatedByUserId));
        var lineList = ValidateLines(Id, lines);

        var (subtotal, normalizedDiscountValue, discountAmount, finalTotal) =
            CalculateTotals(lineList, discountType, discountValue);

        var (normalizedPaidAmount, normalizedPaymentMethod, normalizedReferenceNumber) =
            ValidateInitialPayment(initialPaidAmount, initialPaymentMethod, initialPaymentReferenceNumber, finalTotal);

        SupplierId = supplierId;
        SupplierInvoiceNumber = normalizedSupplierInvoiceNumber;
        InvoiceDate = invoiceDate;
        DiscountType = discountType;
        DiscountValue = normalizedDiscountValue;
        Subtotal = subtotal;
        DiscountAmount = discountAmount;
        FinalTotal = finalTotal;
        InitialPaidAmount = normalizedPaidAmount;
        InitialPaymentMethod = normalizedPaymentMethod;
        InitialPaymentReferenceNumber = normalizedReferenceNumber;
        Notes = normalizedNotes;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = normalizedUserId;

        _lines.Clear();
        _lines.AddRange(lineList);
    }

    public void Approve(DateTimeOffset approvedAtUtc, string approvedByUserId)
    {
        EnsureDraft();

        ApprovedByUserId = NormalizeRequired(approvedByUserId, UserIdMaxLength, nameof(approvedByUserId));
        ApprovedAtUtc = approvedAtUtc;
        Status = PurchaseInvoiceStatus.Approved;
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

    public void Cancel(DateTimeOffset cancelledAtUtc, string cancelledByUserId)
    {
        EnsureDraft();

        CancelledByUserId = NormalizeRequired(cancelledByUserId, UserIdMaxLength, nameof(cancelledByUserId));
        CancelledAtUtc = cancelledAtUtc;
        Status = PurchaseInvoiceStatus.Cancelled;
    }

    public string? GetSupplierInvoiceNumberComparisonKey()
    {
        return SupplierInvoiceNumber is null ? null : SupplierInvoiceNumber.Trim().ToUpperInvariant();
    }

    public PurchaseInvoiceBalance CalculateBalance(decimal totalReturned, decimal totalPaid)
    {
        MoneyValidation.EnsureNonNegative(totalReturned, nameof(totalReturned));
        MoneyValidation.EnsureNonNegative(totalPaid, nameof(totalPaid));

        var netPayable = Math.Max(0m, FinalTotal - totalReturned);
        var remainingBalance = Math.Max(0m, FinalTotal - totalReturned - totalPaid);
        var creditDueInformational = Math.Max(0m, totalReturned + totalPaid - FinalTotal);

        return new PurchaseInvoiceBalance(netPayable, remainingBalance, creditDueInformational);
    }

    private void EnsureDraft()
    {
        if (Status != PurchaseInvoiceStatus.Draft)
        {
            throw new InvalidOperationException(
                $"Operation is only allowed when Purchase Invoice is in Draft status (current: {Status}).");
        }
    }

    private static List<PurchaseInvoiceLine> ValidateLines(Guid invoiceId, IEnumerable<PurchaseInvoiceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var lineList = lines.ToList();
        if (lineList.Count == 0)
        {
            throw new ArgumentException("A Purchase Invoice requires at least one line.", nameof(lines));
        }

        var seenVariantIds = new HashSet<Guid>();
        foreach (var line in lineList)
        {
            ArgumentNullException.ThrowIfNull(line);

            if (line.PurchaseInvoiceId != invoiceId)
            {
                throw new InvalidOperationException("Line invoice reference does not match this Purchase Invoice.");
            }

            if (!seenVariantIds.Add(line.ProductVariantId))
            {
                throw new InvalidOperationException("Duplicate Product Variant entries are not allowed within a Purchase Invoice.");
            }
        }

        return lineList;
    }

    private static (decimal Subtotal, decimal DiscountValue, decimal DiscountAmount, decimal FinalTotal)
        CalculateTotals(IReadOnlyList<PurchaseInvoiceLine> lines, DiscountType discountType, decimal discountValue)
    {
        if (!Enum.IsDefined(discountType))
        {
            throw new ArgumentOutOfRangeException(nameof(discountType), "Invalid discount type.");
        }

        var subtotal = MoneyValidation.Round2(lines.Sum(line => line.LineTotal));
        if (subtotal > MoneyValidation.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(lines), "Invoice subtotal exceeds the maximum supported decimal(18,2) value.");
        }

        decimal normalizedValue;
        decimal discountAmount;

        switch (discountType)
        {
            case DiscountType.None:
                normalizedValue = 0m;
                discountAmount = 0m;
                break;

            case DiscountType.FixedAmount:
                MoneyValidation.EnsureNonNegative(discountValue, nameof(discountValue));
                if (discountValue > subtotal)
                {
                    throw new ArgumentOutOfRangeException(nameof(discountValue), "Fixed discount cannot exceed invoice subtotal.");
                }

                normalizedValue = discountValue;
                discountAmount = discountValue;
                break;

            case DiscountType.Percentage:
                MoneyValidation.EnsureNonNegative(discountValue, nameof(discountValue));
                if (discountValue > 100m)
                {
                    throw new ArgumentOutOfRangeException(nameof(discountValue), "Percentage discount must be between 0 and 100.");
                }

                normalizedValue = discountValue;
                discountAmount = MoneyValidation.Round2(subtotal * discountValue / 100m);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(discountType), "Invalid discount type.");
        }

        var finalTotal = subtotal - discountAmount;
        if (finalTotal < 0m)
        {
            throw new InvalidOperationException("Invoice final total cannot be negative.");
        }

        return (subtotal, normalizedValue, discountAmount, finalTotal);
    }

    private static (decimal PaidAmount, PaymentMethod? Method, string? ReferenceNumber) ValidateInitialPayment(
        decimal initialPaidAmount,
        PaymentMethod? initialPaymentMethod,
        string? initialPaymentReferenceNumber,
        decimal finalTotal)
    {
        MoneyValidation.EnsureNonNegative(initialPaidAmount, nameof(initialPaidAmount));

        if (initialPaidAmount > finalTotal)
        {
            throw new ArgumentOutOfRangeException(
                nameof(initialPaidAmount),
                "Initial paid amount cannot exceed the invoice total.");
        }

        if (initialPaidAmount == 0m)
        {
            return (0m, null, null);
        }

        if (!initialPaymentMethod.HasValue || !Enum.IsDefined(initialPaymentMethod.Value))
        {
            throw new ArgumentException(
                "A valid payment method is required when initial paid amount is greater than zero.",
                nameof(initialPaymentMethod));
        }

        if (initialPaymentMethod.Value == PaymentMethod.Cash)
        {
            return (initialPaidAmount, initialPaymentMethod.Value, null);
        }

        var normalizedReference = NormalizeOptional(
            initialPaymentReferenceNumber,
            SupplierPayment.ReferenceNumberMaxLength,
            nameof(initialPaymentReferenceNumber));

        return (initialPaidAmount, initialPaymentMethod.Value, normalizedReference);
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
