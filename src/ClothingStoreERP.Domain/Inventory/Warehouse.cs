namespace ClothingStoreERP.Domain.Inventory;

public sealed class Warehouse
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;
    public const int UserIdMaxLength = 450;

    private Warehouse()
    {
        Code = null!;
        Name = null!;
    }

    private Warehouse(Guid id, string code, string name, bool isDefault, bool isActive, string? responsibleUserId)
    {
        Id = id;
        Code = code;
        Name = name;
        IsDefault = isDefault;
        IsActive = isActive;
        ResponsibleUserId = responsibleUserId;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public bool IsDefault { get; private set; }

    public bool IsActive { get; private set; }

    public string? ResponsibleUserId { get; private set; }

    public static Warehouse Create(
        string code,
        string name,
        bool isDefault = false,
        bool isActive = true,
        string? responsibleUserId = null)
    {
        var trimmedCode = ValidateCode(code);
        var trimmedName = ValidateName(name);
        var normalizedUserId = NormalizeOptionalUserId(responsibleUserId);

        if (isDefault && !isActive)
        {
            throw new ArgumentException("The default warehouse must be active.", nameof(isActive));
        }

        return new Warehouse(Guid.NewGuid(), trimmedCode, trimmedName, isDefault, isActive, normalizedUserId);
    }

    public void UpdateDetails(string code, string name, string? responsibleUserId)
    {
        Code = ValidateCode(code);
        Name = ValidateName(name);
        ResponsibleUserId = NormalizeOptionalUserId(responsibleUserId);
    }

    public void SetActive(bool isActive)
    {
        if (IsDefault && !isActive)
        {
            throw new InvalidOperationException("The default warehouse cannot be deactivated.");
        }

        IsActive = isActive;
    }

    public void MarkAsDefault()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("An inactive warehouse cannot be set as the default warehouse.");
        }

        IsDefault = true;
    }

    public void ClearDefault()
    {
        IsDefault = false;
    }

    public string GetCodeComparisonKey()
    {
        return Code.ToUpperInvariant();
    }

    private static string ValidateCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var trimmedCode = code.Trim();
        if (trimmedCode.Length > CodeMaxLength)
        {
            throw new ArgumentException($"Warehouse code cannot exceed {CodeMaxLength} characters.", nameof(code));
        }

        return trimmedCode;
    }

    private static string ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var trimmedName = name.Trim();
        if (trimmedName.Length > NameMaxLength)
        {
            throw new ArgumentException($"Warehouse name cannot exceed {NameMaxLength} characters.", nameof(name));
        }

        return trimmedName;
    }

    private static string? NormalizeOptionalUserId(string? responsibleUserId)
    {
        if (string.IsNullOrWhiteSpace(responsibleUserId))
        {
            return null;
        }

        var trimmed = responsibleUserId.Trim();
        if (trimmed.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"Responsible user ID cannot exceed {UserIdMaxLength} characters.", nameof(responsibleUserId));
        }

        return trimmed;
    }
}
