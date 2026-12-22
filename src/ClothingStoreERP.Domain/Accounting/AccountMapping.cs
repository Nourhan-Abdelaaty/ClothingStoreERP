namespace ClothingStoreERP.Domain.Accounting;

public sealed class AccountMapping
{
    public const int MappingKeyMaxLength = 100;
    public const int DescriptionMaxLength = 300;
    public const int UserIdMaxLength = 450;

    private AccountMapping()
    {
        MappingKey = null!;
        Description = null!;
        UpdatedByUserId = null!;
    }

    private AccountMapping(
        Guid id,
        string mappingKey,
        Guid accountId,
        string description,
        bool isRequired,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId)
    {
        Id = id;
        MappingKey = mappingKey;
        AccountId = accountId;
        Description = description;
        IsRequired = isRequired;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = updatedByUserId;
    }

    public Guid Id { get; private set; }

    public string MappingKey { get; private set; }

    public Guid AccountId { get; private set; }

    public string Description { get; private set; }

    public bool IsRequired { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public string UpdatedByUserId { get; private set; }

    public static AccountMapping Create(
        Guid id,
        string mappingKey,
        Guid accountId,
        string description,
        bool isRequired,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Account mapping ID cannot be empty.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(mappingKey);
        var normalizedKey = mappingKey.Trim().ToUpperInvariant();
        if (normalizedKey.Length > MappingKeyMaxLength)
        {
            throw new ArgumentException($"Mapping key cannot exceed {MappingKeyMaxLength} characters.", nameof(mappingKey));
        }

        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("Account ID cannot be empty.", nameof(accountId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        var trimmedDescription = description.Trim();
        if (trimmedDescription.Length > DescriptionMaxLength)
        {
            throw new ArgumentException($"Description cannot exceed {DescriptionMaxLength} characters.", nameof(description));
        }

        var trimmedUserId = ValidateUserId(updatedByUserId);

        return new AccountMapping(
            id,
            normalizedKey,
            accountId,
            trimmedDescription,
            isRequired,
            updatedAtUtc,
            trimmedUserId);
    }

    public void RemapAccount(Guid accountId, DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        if (accountId == Guid.Empty)
        {
            throw new ArgumentException("Account ID cannot be empty.", nameof(accountId));
        }

        AccountId = accountId;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = ValidateUserId(updatedByUserId);
    }

    private static string ValidateUserId(string userId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var trimmed = userId.Trim();
        if (trimmed.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", nameof(userId));
        }

        return trimmed;
    }
}
