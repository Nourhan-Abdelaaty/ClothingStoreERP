namespace ClothingStoreERP.Domain.Purchasing;

public sealed class SupplierPayment
{
    public const string DefaultCurrency = "EGP";
    public const string PaymentNumberPrefix = "PAY";

    public const int PaymentNumberMaxLength = 50;
    public const int CurrencyMaxLength = 3;
    public const int ReferenceNumberMaxLength = 100;
    public const int NotesMaxLength = 1000;
    public const int VoidReasonMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private SupplierPayment()
    {
        PaymentNumber = null!;
        Currency = DefaultCurrency;
        CreatedByUserId = null!;
    }

    private SupplierPayment(
        Guid id,
        string paymentNumber,
        Guid purchaseInvoiceId,
        Guid supplierId,
        decimal amount,
        DateOnly paymentDate,
        PaymentMethod paymentMethod,
        string? referenceNumber,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        Id = id;
        PaymentNumber = paymentNumber;
        PurchaseInvoiceId = purchaseInvoiceId;
        SupplierId = supplierId;
        Amount = amount;
        Currency = DefaultCurrency;
        PaymentDate = paymentDate;
        PaymentMethod = paymentMethod;
        Status = SupplierPaymentStatus.Active;
        ReferenceNumber = referenceNumber;
        Notes = notes;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public string PaymentNumber { get; private set; }

    public Guid PurchaseInvoiceId { get; private set; }

    public Guid SupplierId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public DateOnly PaymentDate { get; private set; }

    public PaymentMethod PaymentMethod { get; private set; }

    public SupplierPaymentStatus Status { get; private set; }

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? VoidedAtUtc { get; private set; }

    public string? VoidedByUserId { get; private set; }

    public string? VoidReason { get; private set; }

    public static string GeneratePaymentNumber(Guid paymentId, DateTimeOffset timestampUtc)
    {
        if (paymentId == Guid.Empty)
        {
            throw new ArgumentException("Payment ID cannot be empty.", nameof(paymentId));
        }

        return $"{PaymentNumberPrefix}-{timestampUtc:yyyyMMdd}-{paymentId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static SupplierPayment Create(
        Guid id,
        string paymentNumber,
        Guid purchaseInvoiceId,
        Guid supplierId,
        decimal amount,
        DateOnly paymentDate,
        PaymentMethod paymentMethod,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        string? referenceNumber = null,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Payment ID cannot be empty.", nameof(id));
        }

        if (purchaseInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Invoice ID cannot be empty.", nameof(purchaseInvoiceId));
        }

        if (supplierId == Guid.Empty)
        {
            throw new ArgumentException("Supplier ID cannot be empty.", nameof(supplierId));
        }

        MoneyValidation.EnsurePositive(amount, nameof(amount));

        if (!Enum.IsDefined(paymentMethod))
        {
            throw new ArgumentOutOfRangeException(nameof(paymentMethod), "Invalid payment method.");
        }

        var normalizedReference = paymentMethod == PaymentMethod.Cash
            ? null
            : NormalizeOptional(referenceNumber, ReferenceNumberMaxLength, nameof(referenceNumber));

        return new SupplierPayment(
            id,
            NormalizeRequired(paymentNumber, PaymentNumberMaxLength, nameof(paymentNumber)),
            purchaseInvoiceId,
            supplierId,
            amount,
            paymentDate,
            paymentMethod,
            normalizedReference,
            NormalizeOptional(notes, NotesMaxLength, nameof(notes)),
            createdAtUtc,
            NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId)));
    }

    public void Void(string reason, DateTimeOffset voidedAtUtc, string voidedByUserId)
    {
        if (Status == SupplierPaymentStatus.Voided)
        {
            throw new InvalidOperationException("Supplier payment is already voided.");
        }

        VoidReason = NormalizeRequired(reason, VoidReasonMaxLength, nameof(reason));
        VoidedByUserId = NormalizeRequired(voidedByUserId, UserIdMaxLength, nameof(voidedByUserId));
        VoidedAtUtc = voidedAtUtc;
        Status = SupplierPaymentStatus.Voided;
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
