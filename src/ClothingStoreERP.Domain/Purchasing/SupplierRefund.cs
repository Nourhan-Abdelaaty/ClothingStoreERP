namespace ClothingStoreERP.Domain.Purchasing;

/// <summary>
/// Separate document recording an actual cash/bank/VodafoneCash refund received from a supplier (ACC-OQ-06).
/// Approving a Purchase Return never implies a cash refund.
/// </summary>
public sealed class SupplierRefund
{
    public const string DefaultCurrency = "EGP";
    public const string RefundNumberPrefix = "SREF";

    public const int RefundNumberMaxLength = 50;
    public const int CurrencyMaxLength = 3;
    public const int ReferenceNumberMaxLength = 100;
    public const int NotesMaxLength = 1000;
    public const int VoidReasonMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private SupplierRefund()
    {
        RefundNumber = null!;
        Currency = DefaultCurrency;
        CreatedByUserId = null!;
    }

    private SupplierRefund(
        Guid id,
        string refundNumber,
        Guid supplierId,
        Guid? purchaseReturnId,
        decimal amount,
        DateOnly refundDate,
        PaymentMethod paymentMethod,
        string? referenceNumber,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        Id = id;
        RefundNumber = refundNumber;
        SupplierId = supplierId;
        PurchaseReturnId = purchaseReturnId;
        Amount = amount;
        Currency = DefaultCurrency;
        RefundDate = refundDate;
        PaymentMethod = paymentMethod;
        Status = SupplierRefundStatus.Active;
        ReferenceNumber = referenceNumber;
        Notes = notes;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public string RefundNumber { get; private set; }

    public Guid SupplierId { get; private set; }

    public Guid? PurchaseReturnId { get; private set; }

    public decimal Amount { get; private set; }

    public string Currency { get; private set; }

    public DateOnly RefundDate { get; private set; }

    public PaymentMethod PaymentMethod { get; private set; }

    public SupplierRefundStatus Status { get; private set; } = SupplierRefundStatus.Active;

    public string? ReferenceNumber { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? VoidedAtUtc { get; private set; }

    public string? VoidedByUserId { get; private set; }

    public string? VoidReason { get; private set; }

    public void Void(string reason, DateTimeOffset voidedAtUtc, string voidedByUserId)
    {
        if (Status == SupplierRefundStatus.Voided)
        {
            throw new InvalidOperationException("Supplier refund is already voided.");
        }

        VoidReason = NormalizeRequired(reason, VoidReasonMaxLength, nameof(reason));
        VoidedByUserId = NormalizeRequired(voidedByUserId, UserIdMaxLength, nameof(voidedByUserId));
        VoidedAtUtc = voidedAtUtc;
        Status = SupplierRefundStatus.Voided;
    }

    public static string GenerateRefundNumber(Guid refundId, DateTimeOffset timestampUtc)
    {
        if (refundId == Guid.Empty)
        {
            throw new ArgumentException("Refund ID cannot be empty.", nameof(refundId));
        }

        return $"{RefundNumberPrefix}-{timestampUtc:yyyyMMdd}-{refundId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static SupplierRefund Create(
        Guid id,
        string refundNumber,
        Guid supplierId,
        decimal amount,
        DateOnly refundDate,
        PaymentMethod paymentMethod,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        Guid? purchaseReturnId = null,
        string? referenceNumber = null,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Supplier Refund ID cannot be empty.", nameof(id));
        }

        if (supplierId == Guid.Empty)
        {
            throw new ArgumentException("Supplier ID cannot be empty.", nameof(supplierId));
        }

        if (purchaseReturnId.HasValue && purchaseReturnId.Value == Guid.Empty)
        {
            throw new ArgumentException("Purchase Return ID cannot be empty when supplied.", nameof(purchaseReturnId));
        }

        if (refundDate == default)
        {
            throw new ArgumentException("Refund date is required.", nameof(refundDate));
        }

        if (!Enum.IsDefined(paymentMethod))
        {
            throw new ArgumentOutOfRangeException(nameof(paymentMethod), "Invalid payment method.");
        }

        MoneyValidation.EnsurePositive(amount, nameof(amount));

        var trimmedNumber = NormalizeRequired(refundNumber, RefundNumberMaxLength, nameof(refundNumber));
        var trimmedUserId = NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId));

        var normalizedRef = paymentMethod == PaymentMethod.Cash
            ? null
            : NormalizeOptional(referenceNumber, ReferenceNumberMaxLength, nameof(referenceNumber));
        var normalizedNotes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));

        return new SupplierRefund(
            id,
            trimmedNumber,
            supplierId,
            purchaseReturnId,
            amount,
            refundDate,
            paymentMethod,
            normalizedRef,
            normalizedNotes,
            createdAtUtc,
            trimmedUserId);
    }

    private static string NormalizeRequired(string value, int maxLength, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);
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
