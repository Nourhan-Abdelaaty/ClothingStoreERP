using System.Security.Claims;

namespace ClothingStoreERP.Application.Authentication;

public sealed record RoleSummaryResult(
    string Id,
    string Name,
    string? Description,
    bool IsSystemRole,
    int ScreenCount,
    int UserCount);

public sealed record RoleDetailsResult(
    string Id,
    string Name,
    string? Description,
    bool IsSystemRole,
    IReadOnlyList<string> ScreenKeys);

public sealed record RoleOptionResult(
    string Id,
    string Name,
    bool IsSystemRole);

public sealed record CreateRoleInput(
    string Name,
    string? Description,
    IReadOnlyList<string> ScreenKeys);

public sealed record UpdateRoleInput(
    string RoleId,
    string Name,
    string? Description,
    IReadOnlyList<string> ScreenKeys);

public interface IRoleManagementWorkflow
{
    Task<UserManagementResult<IReadOnlyList<RoleSummaryResult>>> GetRolesAsync(
        CancellationToken cancellationToken = default);

    Task<UserManagementResult<RoleDetailsResult>> GetRoleAsync(
        string roleId,
        CancellationToken cancellationToken = default);

    Task<UserManagementResult<string>> CreateRoleAsync(
        CreateRoleInput input,
        CancellationToken cancellationToken = default);

    Task<UserManagementResult> UpdateRoleAsync(
        UpdateRoleInput input,
        CancellationToken cancellationToken = default);

    Task<UserManagementResult> DeleteRoleAsync(
        string roleId,
        CancellationToken cancellationToken = default);
}

public interface IScreenPermissionService
{
    Task<IReadOnlySet<string>> GetAllowedScreensAsync(
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default);

    Task<bool> HasScreenAsync(
        ClaimsPrincipal? user,
        string screenKey,
        CancellationToken cancellationToken = default);

    Task<bool> HasAnyScreenAsync(
        ClaimsPrincipal? user,
        IReadOnlyList<string> screenKeys,
        CancellationToken cancellationToken = default);

    void InvalidateCache();
}
