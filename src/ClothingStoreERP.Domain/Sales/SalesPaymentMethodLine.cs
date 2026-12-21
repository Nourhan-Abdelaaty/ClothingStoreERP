using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

public sealed class SalesPaymentMethodLine
{
    public const int ReferenceNumberMaxLength = 100;

    private SalesPaymentMethodLine()
    {
    }

    private SalesPaymentMethodLine(
        Guid id,
        Guid salesPaymentId,
        SalesPaymentMethod paymentMethod,
        decimal amount,
        string? referenceNumber)
    {
        Id = id;
        SalesPaymentId = salesPaymentId;
        PaymentMethod = paymentMethod;
        Amount = amount;
        ReferenceNumber = referenceNumber;
    }

    public Guid Id { get; private set; }

    public Guid SalesPaymentId { get; private set; }

    public SalesPaymentMethod PaymentMethod { get; private set; }

    public decimal Amount { get; private set; }

    /// <summary>
    /// Optional reference number for BankTransfer and VodafoneCash only.
    /// Always null for Cash and CustomerCredit.
    /// </summary>
    public string? ReferenceNumber { get; private set; }

    public static SalesPaymentMethodLine Create(
        Guid salesPaymentId,
        SalesPaymentMethod paymentMethod,
        decimal amount,
        string? referenceNumber = null)
    {
        if (salesPaymentId == Guid.Empty)
        {
            throw new ArgumentException("Sales Payment ID cannot be empty.", nameof(salesPaymentId));
        }

        if (!Enum.IsDefined(paymentMethod))
        {
            throw new ArgumentOutOfRangeException(nameof(paymentMethod), "Invalid sales payment method.");
        }

        MoneyValidation.EnsurePositive(amount, nameof(amount));

        string? normalizedReference = null;
        if (paymentMethod is SalesPaymentMethod.BankTransfer or SalesPaymentMethod.VodafoneCash
            && !string.IsNullOrWhiteSpace(referenceNumber))
        {
            normalizedReference = referenceNumber.Trim();
            if (normalizedReference.Length > ReferenceNumberMaxLength)
            {
                throw new ArgumentException($"Reference number cannot exceed {ReferenceNumberMaxLength} characters.", nameof(referenceNumber));
            }
        }

        return new SalesPaymentMethodLine(
            Guid.NewGuid(),
            salesPaymentId,
            paymentMethod,
            amount,
            normalizedReference);
    }
}
