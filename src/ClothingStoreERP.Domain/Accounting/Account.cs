namespace ClothingStoreERP.Domain.Accounting;

public sealed class Account
{
    public const int CodeMaxLength = 30;
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 500;
    public const int UserIdMaxLength = 450;

    private Account()
    {
        Code = null!;
        NameEn = null!;
        NameAr = null!;
        CreatedByUserId = null!;
    }

    private Account(
        Guid id,
        string code,
        string nameEn,
        string nameAr,
        Guid? parentAccountId,
        AccountType accountType,
        NormalBalance normalBalance,
        bool isPostable,
        bool isSystemAccount,
        string? description,
        DateTimeOffset createdAtUtc,
        string createdByUserId)
    {
        Id = id;
        Code = code;
        NameEn = nameEn;
        NameAr = nameAr;
        ParentAccountId = parentAccountId;
        AccountType = accountType;
        NormalBalance = normalBalance;
        IsPostable = isPostable;
        IsSystemAccount = isSystemAccount;
        IsActive = true;
        Description = description;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; private set; }

    public string Code { get; private set; }

    public string NameEn { get; private set; }

    public string NameAr { get; private set; }

    public Guid? ParentAccountId { get; private set; }

    public AccountType AccountType { get; private set; }

    public NormalBalance NormalBalance { get; private set; }

    public bool IsPostable { get; private set; }

    public bool IsSystemAccount { get; private set; }

    public bool IsActive { get; private set; }

    public string? Description { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string CreatedByUserId { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    public string? UpdatedByUserId { get; private set; }

    public string GetCodeComparisonKey()
    {
        return Code.ToUpperInvariant();
    }

    public static Account Create(
        Guid id,
        string code,
        string nameEn,
        string nameAr,
        AccountType accountType,
        NormalBalance normalBalance,
        bool isPostable,
        bool isSystemAccount,
        DateTimeOffset createdAtUtc,
        string createdByUserId,
        Guid? parentAccountId = null,
        AccountType? parentAccountType = null,
        bool? parentIsPostable = null,
        string? description = null)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Account ID cannot be empty.", nameof(id));
        }

        var normalizedCode = ValidateCode(code);
        var normalizedNameEn = ValidateName(nameEn, nameof(nameEn));
        var normalizedNameAr = ValidateName(nameAr, nameof(nameAr));
        ValidateAccountType(accountType);
        ValidateNormalBalance(normalBalance);
        var normalizedDescription = NormalizeOptionalDescription(description);
        var normalizedUserId = ValidateUserId(createdByUserId, nameof(createdByUserId));

        ValidateParentRelationship(
            id,
            parentAccountId,
            parentAccountType,
            parentIsPostable,
            accountType);

        return new Account(
            id,
            normalizedCode,
            normalizedNameEn,
            normalizedNameAr,
            parentAccountId,
            accountType,
            normalBalance,
            isPostable,
            isSystemAccount,
            normalizedDescription,
            createdAtUtc,
            normalizedUserId);
    }

    public void UpdateDetails(
        string nameEn,
        string nameAr,
        string? description,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId)
    {
        NameEn = ValidateName(nameEn, nameof(nameEn));
        NameAr = ValidateName(nameAr, nameof(nameAr));
        Description = NormalizeOptionalDescription(description);
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = ValidateUserId(updatedByUserId, nameof(updatedByUserId));
    }

    public void ChangeCode(
        string newCode,
        bool hasPostedLines,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId)
    {
        var normalizedCode = ValidateCode(newCode);
        if (string.Equals(Code, normalizedCode, StringComparison.Ordinal))
        {
            return;
        }

        if (IsSystemAccount)
        {
            throw new InvalidOperationException("System account codes cannot be modified.");
        }

        if (hasPostedLines)
        {
            throw new InvalidOperationException("Account code cannot be modified after journal lines have been posted to it.");
        }

        Code = normalizedCode;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = ValidateUserId(updatedByUserId, nameof(updatedByUserId));
    }

    public void Reclassify(
        AccountType newAccountType,
        NormalBalance newNormalBalance,
        bool newIsPostable,
        Guid? newParentAccountId,
        AccountType? parentAccountType,
        bool? parentIsPostable,
        bool hasPostedLines,
        DateTimeOffset updatedAtUtc,
        string updatedByUserId,
        bool hasChildAccounts = false)
    {
        ValidateAccountType(newAccountType);
        ValidateNormalBalance(newNormalBalance);
        var normalizedUserId = ValidateUserId(updatedByUserId, nameof(updatedByUserId));

        var typeChanged = AccountType != newAccountType;
        var normalBalanceChanged = NormalBalance != newNormalBalance;
        var postableChanged = IsPostable != newIsPostable;

        if (IsSystemAccount && (typeChanged || normalBalanceChanged || postableChanged))
        {
            throw new InvalidOperationException(
                "System account classification (type, normal balance, and postability) cannot be altered.");
        }

        if (hasChildAccounts && newIsPostable)
        {
            throw new InvalidOperationException(
                "A group account with child accounts cannot be converted into a postable account.");
        }

        if (hasChildAccounts && typeChanged)
        {
            throw new InvalidOperationException(
                "Account type cannot be changed while the account has child accounts.");
        }

        if (hasPostedLines && (typeChanged || normalBalanceChanged))
        {
            throw new InvalidOperationException(
                "Account type and normal balance cannot be changed once journal lines have been posted to the account.");
        }

        if (hasPostedLines && IsPostable && !newIsPostable)
        {
            throw new InvalidOperationException(
                "A postable account with posted journal lines cannot be converted into a non-postable group account.");
        }

        ValidateParentRelationship(
            Id,
            newParentAccountId,
            parentAccountType,
            parentIsPostable,
            newAccountType);

        AccountType = newAccountType;
        NormalBalance = newNormalBalance;
        IsPostable = newIsPostable;
        ParentAccountId = newParentAccountId;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = normalizedUserId;
    }

    public void Deactivate(DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        if (IsSystemAccount)
        {
            throw new InvalidOperationException("Essential system accounts cannot be deactivated.");
        }

        IsActive = false;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = ValidateUserId(updatedByUserId, nameof(updatedByUserId));
    }

    public void Activate(DateTimeOffset updatedAtUtc, string updatedByUserId)
    {
        IsActive = true;
        UpdatedAtUtc = updatedAtUtc;
        UpdatedByUserId = ValidateUserId(updatedByUserId, nameof(updatedByUserId));
    }

    private static void ValidateParentRelationship(
        Guid accountId,
        Guid? parentAccountId,
        AccountType? parentAccountType,
        bool? parentIsPostable,
        AccountType accountType)
    {
        if (!parentAccountId.HasValue)
        {
            return;
        }

        if (parentAccountId.Value == Guid.Empty)
        {
            throw new ArgumentException("Parent account ID cannot be empty.", nameof(parentAccountId));
        }

        if (parentAccountId.Value == accountId)
        {
            throw new InvalidOperationException("An account cannot be its own parent.");
        }

        if (!parentAccountType.HasValue || !parentIsPostable.HasValue)
        {
            throw new ArgumentException(
                "Parent account type and postability must be supplied when specifying a parent account.",
                nameof(parentAccountType));
        }

        if (parentIsPostable.Value)
        {
            throw new InvalidOperationException("A postable leaf account cannot be used as a parent group account.");
        }

        if (parentAccountType.Value != accountType)
        {
            throw new InvalidOperationException("Child account must have the same AccountType as its parent account.");
        }
    }

    private static string ValidateCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var trimmed = code.Trim();
        if (trimmed.Length > CodeMaxLength)
        {
            throw new ArgumentException($"Account code cannot exceed {CodeMaxLength} characters.", nameof(code));
        }

        return trimmed;
    }

    private static string ValidateName(string name, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name, paramName);
        var trimmed = name.Trim();
        if (trimmed.Length > NameMaxLength)
        {
            throw new ArgumentException($"Account name cannot exceed {NameMaxLength} characters.", paramName);
        }

        return trimmed;
    }

    private static string? NormalizeOptionalDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return null;
        }

        var trimmed = description.Trim();
        if (trimmed.Length > DescriptionMaxLength)
        {
            throw new ArgumentException($"Description cannot exceed {DescriptionMaxLength} characters.", nameof(description));
        }

        return trimmed;
    }

    private static void ValidateAccountType(AccountType accountType)
    {
        if (!Enum.IsDefined(accountType))
        {
            throw new ArgumentOutOfRangeException(nameof(accountType), "Invalid account type.");
        }
    }

    private static void ValidateNormalBalance(NormalBalance normalBalance)
    {
        if (!Enum.IsDefined(normalBalance))
        {
            throw new ArgumentOutOfRangeException(nameof(normalBalance), "Invalid normal balance.");
        }
    }

    private static string ValidateUserId(string userId, string paramName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId, paramName);
        var trimmed = userId.Trim();
        if (trimmed.Length > UserIdMaxLength)
        {
            throw new ArgumentException($"User ID cannot exceed {UserIdMaxLength} characters.", paramName);
        }

        return trimmed;
    }
}
