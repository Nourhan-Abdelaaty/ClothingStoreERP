namespace ClothingStoreERP.Domain.Purchasing;

public sealed class Supplier
{
    public const int NameMaxLength = 200;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 254;
    public const int AddressMaxLength = 500;
    public const int NotesMaxLength = 1000;
    public const int UserIdMaxLength = 450;

    private Supplier()
    {
        Name = null!;
        CreatedByUserId = null!;
    }

    private Supplier(
        Guid id,
        string name,
        string? phone,
        string? email,
        string? address,
        string? notes,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        Id = id;
        Name = name;
        Phone = phone;
        Email = email;
        Address = address;
        Notes = notes;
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

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }

    public static Supplier Create(
        string name,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        string? phone = null,
        string? email = null,
        string? address = null,
        string? notes = null)
    {
        var normalizedName = NormalizeRequiredName(name);
        var normalizedUserId = NormalizeRequiredUserId(createdByUserId, nameof(createdByUserId));

        return new Supplier(
            Guid.NewGuid(),
            normalizedName,
            NormalizeOptional(phone, PhoneMaxLength, nameof(phone)),
            NormalizeOptional(email, EmailMaxLength, nameof(email)),
            NormalizeOptional(address, AddressMaxLength, nameof(address)),
            NormalizeOptional(notes, NotesMaxLength, nameof(notes)),
            createdAtUtc,
            normalizedUserId);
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
        Name = NormalizeRequiredName(name);
        Phone = NormalizeOptional(phone, PhoneMaxLength, nameof(phone));
        Email = NormalizeOptional(email, EmailMaxLength, nameof(email));
        Address = NormalizeOptional(address, AddressMaxLength, nameof(address));
        Notes = NormalizeOptional(notes, NotesMaxLength, nameof(notes));
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = NormalizeRequiredUserId(updatedByUserId, nameof(updatedByUserId));
    }

    public void Activate(DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        UpdatedByUserId = NormalizeRequiredUserId(updatedByUserId, nameof(updatedByUserId));
        UpdatedAtUtc = updatedAtUtc;
        IsActive = true;
    }

    public void Deactivate(DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        UpdatedByUserId = NormalizeRequiredUserId(updatedByUserId, nameof(updatedByUserId));
        UpdatedAtUtc = updatedAtUtc;
        IsActive = false;
    }

    public string GetNameComparisonKey()
    {
        return Name.Trim().ToUpperInvariant();
    }

    private static string NormalizeRequiredName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // Trim leading and trailing whitespace only; preserve internal whitespace.
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
        {
            throw new ArgumentException($"Supplier name cannot exceed {NameMaxLength} characters.", nameof(name));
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

    private static string NormalizeRequiredUserId(string userId, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var trimmed = userId.Trim();
        if (trimmed.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", paramName);
        }

        return trimmed;
    }
}
