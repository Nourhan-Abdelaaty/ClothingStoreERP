namespace ClothingStoreERP.Domain.Inventory;

public sealed class Warehouse
{
    public const int CodeMaxLength = 50;
    public const int NameMaxLength = 200;

    private Warehouse()
    {
        Code = null!;
        Name = null!;
    }

    private Warehouse(Guid id, string code, string name, bool isDefault, bool isActive)
    {
        Id = id;
        Code = code;
        Name = name;
        IsDefault = isDefault;
        IsActive = isActive;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; }

    public string Name { get; private set; }

    public bool IsDefault { get; private set; }

    public bool IsActive { get; private set; }

    public static Warehouse Create(string code, string name, bool isDefault = false, bool isActive = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var trimmedCode = code.Trim();
        if (trimmedCode.Length > CodeMaxLength)
        {
            throw new ArgumentException($"Warehouse code cannot exceed {CodeMaxLength} characters.", nameof(code));
        }

        var trimmedName = name.Trim();
        if (trimmedName.Length > NameMaxLength)
        {
            throw new ArgumentException($"Warehouse name cannot exceed {NameMaxLength} characters.", nameof(name));
        }

        if (isDefault && !isActive)
        {
            throw new ArgumentException("The default warehouse must be active.", nameof(isActive));
        }

        return new Warehouse(Guid.NewGuid(), trimmedCode, trimmedName, isDefault, isActive);
    }

    public string GetCodeComparisonKey()
    {
        return Code.ToUpperInvariant();
    }
}
