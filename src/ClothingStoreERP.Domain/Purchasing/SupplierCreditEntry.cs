namespace ClothingStoreERP.Domain.Purchasing;

/// <summary>
/// Immutable append-only supplier credit ledger entry (ACC-OQ-06).
/// Distinguishes supplier credit balances from cash refunds.
/// </summary>
public sealed class SupplierCreditEntry
{
    public const int NotesMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private SupplierCreditEntry()
    {
        PerformedByUserId = null!;
    }

    private SupplierCreditEntry(
        Guid id,
        Guid supplierId,
        SupplierCreditEntryType entryType,
        SupplierCreditDirection direction,
        decimal amount,
        Guid? purchaseReturnId,
        Guid? purchaseInvoiceId,
        Guid? supplierRefundId,
        string? notes,
        DateTimeOffset occurredAtUtc,
        string performedByUserId)
    {
        Id = id;
        SupplierId = supplierId;
        EntryType = entryType;
        Direction = direction;
        Amount = amount;
        PurchaseReturnId = purchaseReturnId;
        PurchaseInvoiceId = purchaseInvoiceId;
        SupplierRefundId = supplierRefundId;
        Notes = notes;
        OccurredAtUtc = occurredAtUtc;
        PerformedByUserId = performedByUserId;
    }

    public Guid Id { get; private set; }

    public Guid SupplierId { get; private set; }

    public SupplierCreditEntryType EntryType { get; private set; }

    public SupplierCreditDirection Direction { get; private set; }

    public decimal Amount { get; private set; }

    public Guid? PurchaseReturnId { get; private set; }

    public Guid? PurchaseInvoiceId { get; private set; }

    public Guid? SupplierRefundId { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    public string PerformedByUserId { get; private set; }

    public decimal SignedAmount =>
        Direction == SupplierCreditDirection.Credit ? Amount : -Amount;

    public static SupplierCreditEntry CreateReturnCredit(
        Guid supplierId,
        decimal amount,
        Guid purchaseReturnId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (purchaseReturnId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Return ID cannot be empty.", nameof(purchaseReturnId));
        }

        return CreateInternal(
            supplierId,
            SupplierCreditEntryType.ReturnOverpaymentCredit,
            SupplierCreditDirection.Credit,
            amount,
            purchaseReturnId,
            purchaseInvoiceId: null,
            supplierRefundId: null,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static SupplierCreditEntry CreateInvoiceSettlement(
        Guid supplierId,
        decimal amount,
        Guid purchaseInvoiceId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (purchaseInvoiceId == Guid.Empty)
        {
            throw new ArgumentException("Purchase Invoice ID cannot be empty.", nameof(purchaseInvoiceId));
        }

        return CreateInternal(
            supplierId,
            SupplierCreditEntryType.InvoiceSettlement,
            SupplierCreditDirection.Debit,
            amount,
            purchaseReturnId: null,
            purchaseInvoiceId,
            supplierRefundId: null,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static SupplierCreditEntry CreateRefundPayout(
        Guid supplierId,
        decimal amount,
        Guid supplierRefundId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (supplierRefundId == Guid.Empty)
        {
            throw new ArgumentException("Supplier Refund ID cannot be empty.", nameof(supplierRefundId));
        }

        return CreateInternal(
            supplierId,
            SupplierCreditEntryType.RefundPayout,
            SupplierCreditDirection.Debit,
            amount,
            purchaseReturnId: null,
            purchaseInvoiceId: null,
            supplierRefundId,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static SupplierCreditEntry CreateRefundVoidReversal(
        Guid supplierId,
        decimal amount,
        Guid supplierRefundId,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        if (supplierRefundId == Guid.Empty)
        {
            throw new ArgumentException("Supplier Refund ID cannot be empty.", nameof(supplierRefundId));
        }

        return CreateInternal(
            supplierId,
            SupplierCreditEntryType.RefundVoidReversal,
            SupplierCreditDirection.Credit,
            amount,
            purchaseReturnId: null,
            purchaseInvoiceId: null,
            supplierRefundId,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    public static SupplierCreditEntry CreateOpeningBalance(
        Guid supplierId,
        SupplierCreditDirection direction,
        decimal amount,
        DateTimeOffset occurredAtUtc,
        string performedByUserId,
        string? notes = null)
    {
        return CreateInternal(
            supplierId,
            SupplierCreditEntryType.OpeningBalance,
            direction,
            amount,
            purchaseReturnId: null,
            purchaseInvoiceId: null,
            supplierRefundId: null,
            notes,
            occurredAtUtc,
            performedByUserId);
    }

    private static SupplierCreditEntry CreateInternal(
        Guid supplierId,
        SupplierCreditEntryType entryType,
        SupplierCreditDirection direction,
        decimal amount,
        Guid? purchaseReturnId,
        Guid? purchaseInvoiceId,
        Guid? supplierRefundId,
        string? notes,
        DateTimeOffset occurredAtUtc,
        string performedByUserId)
    {
        if (supplierId == Guid.Empty)
        {
            throw new ArgumentException("Supplier ID cannot be empty.", nameof(supplierId));
        }

        MoneyValidation.EnsurePositive(amount, nameof(amount));

        ArgumentException.ThrowIfNullOrWhiteSpace(performedByUserId);
        var trimmedUserId = performedByUserId.Trim();
        if (trimmedUserId.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", nameof(performedByUserId));
        }

        string? normalizedNotes = null;
        if (!string.IsNullOrWhiteSpace(notes))
        {
            normalizedNotes = notes.Trim();
            if (normalizedNotes.Length > NotesMaxLength)
            {
                throw new ArgumentException($"Notes cannot exceed {NotesMaxLength} characters.", nameof(notes));
            }
        }

        return new SupplierCreditEntry(
            Guid.NewGuid(),
            supplierId,
            entryType,
            direction,
            amount,
            purchaseReturnId,
            purchaseInvoiceId,
            supplierRefundId,
            normalizedNotes,
            occurredAtUtc,
            trimmedUserId);
    }
}
