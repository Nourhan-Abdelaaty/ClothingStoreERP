namespace ClothingStoreERP.Application.Authentication;

public enum UserManagementOutcome
{
    Succeeded,
    ValidationFailed,
    Conflict,
    NotFound,
    ForbiddenRule,
    Failure
}

public sealed record UserManagementError(
    string Code,
    string? Field = null,
    string? Message = null);

public sealed record UserManagementResult(
    UserManagementOutcome Outcome,
    IReadOnlyList<UserManagementError>? Errors = null)
{
    public bool Succeeded => Outcome == UserManagementOutcome.Succeeded;

    public static UserManagementResult Success() => new(UserManagementOutcome.Succeeded);

    public static UserManagementResult Validation(params UserManagementError[] errors) =>
        new(UserManagementOutcome.ValidationFailed, errors);

    public static UserManagementResult Conflict(string code, string? field = null, string? message = null) =>
        new(UserManagementOutcome.Conflict, [new UserManagementError(code, field, message)]);

    public static UserManagementResult NotFound(string code = "NotFound") =>
        new(UserManagementOutcome.NotFound, [new UserManagementError(code)]);

    public static UserManagementResult ForbiddenRule(string code, string? message = null) =>
        new(UserManagementOutcome.ForbiddenRule, [new UserManagementError(code, null, message)]);

    public static UserManagementResult Failure(string code = "Generic", string? message = null) =>
        new(UserManagementOutcome.Failure, [new UserManagementError(code, null, message)]);
}

public sealed record UserManagementResult<T>(
    UserManagementOutcome Outcome,
    T? Value = default,
    IReadOnlyList<UserManagementError>? Errors = null)
{
    public bool Succeeded => Outcome == UserManagementOutcome.Succeeded;

    public static UserManagementResult<T> Success(T value) =>
        new(UserManagementOutcome.Succeeded, value);

    public static UserManagementResult<T> Validation(params UserManagementError[] errors) =>
        new(UserManagementOutcome.ValidationFailed, default, errors);

    public static UserManagementResult<T> Conflict(string code, string? field = null, string? message = null) =>
        new(UserManagementOutcome.Conflict, default, [new UserManagementError(code, field, message)]);

    public static UserManagementResult<T> NotFound(string code = "NotFound") =>
        new(UserManagementOutcome.NotFound, default, [new UserManagementError(code)]);

    public static UserManagementResult<T> ForbiddenRule(string code, string? message = null) =>
        new(UserManagementOutcome.ForbiddenRule, default, [new UserManagementError(code, null, message)]);

    public static UserManagementResult<T> Failure(string code = "Generic", string? message = null) =>
        new(UserManagementOutcome.Failure, default, [new UserManagementError(code, null, message)]);
}

public sealed record UserSummaryResult(
    string Id,
    string UserName,
    string? Email,
    bool IsActive,
    bool IsLockedOut,
    DateTimeOffset? LockoutEndUtc,
    bool IsAdmin,
    string? RoleId = null,
    string? RoleName = null);

public sealed record CreateAdminUserInput(
    string UserName,
    string? Email,
    string Password,
    string? RoleId = null);

public sealed record UpdateUserInput(
    string UserId,
    string? Email,
    string RoleId);

public sealed record ResetUserPasswordInput(
    string UserId,
    string NewPassword,
    bool UnlockAccount);

public interface IUserManagementWorkflow
{
    Task<UserManagementResult> ChangeOwnPasswordAsync(
        string userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default);

    Task<UserManagementResult<IReadOnlyList<UserSummaryResult>>> GetUsersAsync(
        CancellationToken cancellationToken = default);

    Task<UserManagementResult<UserSummaryResult>> GetUserAsync(
        string userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RoleOptionResult>> GetRolesForSelectionAsync(
        CancellationToken cancellationToken = default);

    Task<UserManagementResult<string>> CreateAdminUserAsync(
        CreateAdminUserInput input,
        CancellationToken cancellationToken = default);

    Task<UserManagementResult> UpdateUserAsync(
        UpdateUserInput input,
        string currentUserId,
        CancellationToken cancellationToken = default);

    Task<UserManagementResult> SetUserActiveAsync(
        string targetUserId,
        bool isActive,
        string currentUserId,
        CancellationToken cancellationToken = default);

    Task<UserManagementResult> ResetPasswordAsync(
        ResetUserPasswordInput input,
        string currentUserId,
        CancellationToken cancellationToken = default);
}
