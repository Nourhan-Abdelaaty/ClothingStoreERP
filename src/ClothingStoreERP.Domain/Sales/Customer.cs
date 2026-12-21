using ClothingStoreERP.Domain.Purchasing;

namespace ClothingStoreERP.Domain.Sales;

public sealed class Customer
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 254;
    public const int AddressMaxLength = 500;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private Customer()
    {
        Name = null!;
        CreatedByUserId = null!;
    }

    private Customer(
        Guid id,
        string name,
        string? phone,
        string? email,
        string? address,
        string? notes,
        decimal creditLimit,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        Id = id;
        Name = name;
        Phone = phone;
        Email = email;
        Address = address;
        Notes = notes;
        CreditLimit = creditLimit;
        IsActive = true;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Address { get; private set; }

    public string? Notes { get; private set; }

    /// <summary>
    /// Configurable credit limit in EGP. Defaults to 0.00m.
    /// May be increased or decreased at any time (even below current outstanding debt).
    /// </summary>
    public decimal CreditLimit { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }

    public static Customer Create(
        string name,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        decimal creditLimit = 0m,
        string? phone = null,
        string? email = null,
        string? address = null,
        string? notes = null)
    {
        MoneyValidation.EnsureNonNegative(creditLimit, nameof(creditLimit));

        return new Customer(
            Guid.NewGuid(),
            NormalizeRequired(name, NameMaxLength, nameof(name)),
            NormalizeOptional(phone, PhoneMaxLength, nameof(phone)),
            NormalizeOptional(email, EmailMaxLength, nameof(email)),
            NormalizeOptional(address, AddressMaxLength, nameof(address)),
            NormalizeOptional(notes, NotesMaxLength, nameof(notes)),
            creditLimit,
            createdAtUtc,
            NormalizeRequired(createdByUserId, UserIdMaxLength, nameof(createdByUserId)));
    }

    public void UpdateDetails(
        string name,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId,
        string? phone = null,
        string? email = null,
        string? address = null,
        string? notes = null)
    {
        Name = NormalizeRequired(name, NameMaxLength, nameof(name));
        Phone = NormalizeOptional(phone, PhoneMaxLength, nameof(phone));
        Email = NormalizeOptional(email, EmailMaxLength, nameof(email));
        Address = NormalizeOptional(address, AddressMaxLength, nameof(address));
        Notes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = NormalizeRequired(updatedByUserId, UserIdMaxLength, nameof(updatedByUserId));
    }

    public void ChangeCreditLimit(decimal newCreditLimit, DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        MoneyValidation.EnsureNonNegative(newCreditLimit, nameof(newCreditLimit));

        CreditLimit = newCreditLimit;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = NormalizeRequired(updatedByUserId, UserIdMaxLength, nameof(updatedByUserId));
    }

    public void Activate(DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        UpdatedByUserId = NormalizeRequired(updatedByUserId, UserIdMaxLength, nameof(updatedByUserId));
        UpdatedAtUtc = updatedAtUtc;
        IsActive = true;
    }

    public void Deactivate(DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        UpdatedByUserId = NormalizeRequired(updatedByUserId, UserIdMaxLength, nameof(updatedByUserId));
        UpdatedAtUtc = updatedAtUtc;
        IsActive = false;
    }

    public decimal CalculateAvailableCredit(decimal currentOutstanding)
    {
        MoneyValidation.EnsureNonNegative(currentOutstanding, nameof(currentOutstanding));
        return CreditLimit - currentOutstanding;
    }

    public bool CanIncurDebt(decimal currentOutstanding, decimal additionalUnpaidAmount)
    {
        MoneyValidation.EnsureNonNegative(currentOutstanding, nameof(currentOutstanding));
        MoneyValidation.EnsureNonNegative(additionalUnpaidAmount, nameof(additionalUnpaidAmount));

        if (additionalUnpaidAmount == 0m)
        {
            return true;
        }

        if (CreditLimit <= 0m)
        {
            return false;
        }

        return additionalUnpaidAmount <= CreditLimit - currentOutstanding;
    }

    public string GetNameComparisonKey()
    {
        return Name.Trim().ToUpperInvariant();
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
