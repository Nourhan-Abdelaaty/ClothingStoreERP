using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

public sealed class SalesPayment
{
    public const string DefaultCurrency = "EGP";
    public const string PaymentNumberPrefix = "SPAY";

    public const int PaymentNumberMaxLength = 50;
    public const int CurrencyMaxLength = 3;
    public const int NotesMaxLength = 1000;
    public const int VoidReasonMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private readonly List<SalesPaymentMethodLine> _methodLines = [];

    private SalesPayment()
    {
        PaymentNumber = null!;
        Currency = DefaultCurrency;
        CreatedByUserId = null!;
    }

    private SalesPayment(
        Guid id,
        string paymentNumber,
        Guid salesInvoiceId,
        Guid? customerId,
        decimal totalAmount,
        DateOnly paymentDate,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<SalesPaymentMethodLine> methodLines)
    {
        Id = id;
        PaymentNumber = paymentNumber;
        SalesInvoiceId = salesInvoiceId;
        CustomerId = customerId;
        TotalAmount = totalAmount;
        Currency = DefaultCurrency;
        PaymentDate = paymentDate;
        Status = SalesPaymentStatus.Active;
        Notes = notes;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        _methodLines.AddRange(methodLines);
    }

    public Guid Id { get; private set; }

    /// <summary>
    /// Required, system-generated unique payment number (SPAY-{yyyyMMdd}-{id[..8]}).
    /// </summary>
    public string PaymentNumber { get; private set; }

    public Guid SalesInvoiceId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public decimal TotalAmount { get; private set; }

    public string Currency { get; private set; }

    public DateOnly PaymentDate { get; private set; }

    public SalesPaymentStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? VoidedAtUtc { get; private set; }

    public string? VoidedByUserId { get; private set; }

    public string? VoidReason { get; private set; }

    public IReadOnlyCollection<SalesPaymentMethodLine> MethodLines => _methodLines.AsReadOnly();

    public decimal CustomerCreditAmount =>
        _methodLines
            .Where(line => line.PaymentMethod == SalesPaymentMethod.CustomerCredit)
            .Sum(line => line.Amount);

    public static string GeneratePaymentNumber(Guid paymentId, DateTimeOffset timestampUtc)
    {
        if (paymentId == Guid.Empty)
        {
            throw new ArgumentException("Payment ID cannot be empty.", nameof(paymentId));
        }

        return $"{PaymentNumberPrefix}-{timestampUtc:yyyyMMdd}-{paymentId.ToString("N")[..8].ToUpperInvariant()}";
    }

    public static SalesPayment Create(
        Guid id,
        string paymentNumber,
        Guid salesInvoiceId,
        Guid? customerId,
        DateOnly paymentDate,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        IEnumerable<SalesPaymentMethodLine> methodLines,
        string? notes = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Sales Payment ID cannot be empty.", nameof(id));
        }

        if (salesInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Sales Invoice ID cannot be empty.", nameof(salesInvoiceId));
        }

        if (customerId.HasValue && customerId.Value == Guid.Empty)
        {
            throw new ArgumentException("Customer ID cannot be an empty GUID.", nameof(customerId));
        }

        ArgumentNullException.ThrowIfNull(methodLines);
        var lineList = methodLines.ToList();
        if (lineList.Count == 0)
        {
            throw new ArgumentException("A Sales Payment requires at least one payment method line.", nameof(methodLines));
        }

        foreach (var line in lineList)
        {
            ArgumentNullException.ThrowIfNull(line);

            if (line.SalesPaymentId != id)
            {
                throw new InvalidOperationException("Payment method line does not belong to this Sales Payment.");
            }

            // EC-01 / UD-06: CustomerCredit is available only to registered customers.
            if (line.PaymentMethod == SalesPaymentMethod.CustomerCredit && !customerId.HasValue)
            {
                throw new InvalidOperationException("Customer Credit payment method is only available for registered customers.");
            }
        }

        var totalAmount = MoneyValidation.Round2(lineList.Sum(line => line.Amount));
        MoneyValidation.EnsurePositive(totalAmount, nameof(totalAmount));

        return new SalesPayment(
            id,
            NormalizeRequired(paymentNumber, PaymentNumberMaxLength, nameof(paymentNumber)),
            salesInvoiceId,
            customerId,
            totalAmount,
            paymentDate,
            NormalizeOptional(notes, NotesMaxLength, nameof(notes)),
            createdAtUtc,
            NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId)),
            lineList);
    }

    /// <summary>
    /// Voids the payment without deleting it (UD-07). Preserves original record, reason, and audit trail.
    /// </summary>
    public void Void(string reason, DateTimeOffset voidedAtUtc, string voidedByUserId)
    {
        if (Status == SalesPaymentStatus.Voided)
        {
            throw new InvalidOperationException("Sales payment is already voided.");
        }

        VoidReason = NormalizeRequired(reason, VoidReasonMaxLength, nameof(reason));
        VoidedByUserId = NormalizeRequired(voidedByUserId, UserIdMaxLength, nameof(voidedByUserId));
        VoidedAtUtc = voidedAtUtc;
        Status = SalesPaymentStatus.Voided;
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
