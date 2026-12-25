using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Identity;

internal sealed class IdentityRoleManagementWorkflow : IRoleManagementWorkflow
{
    private readonly RoleManager<ApplicationRole> _roleManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly IScreenPermissionService _screenPermissions;
    private readonly ILogger<IdentityRoleManagementWorkflow> _logger;

    public IdentityRoleManagementWorkflow(
        RoleManager<ApplicationRole> roleManager,
        ApplicationDbContext dbContext,
        IScreenPermissionService screenPermissions,
        ILogger<IdentityRoleManagementWorkflow> logger)
    {
        ArgumentNullException.ThrowIfNull(roleManager);
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(screenPermissions);
        ArgumentNullException.ThrowIfNull(logger);

        _roleManager = roleManager;
        _dbContext = dbContext;
        _screenPermissions = screenPermissions;
        _logger = logger;
    }

    public async Task<UserManagementResult<IReadOnlyList<RoleSummaryResult>>> GetRolesAsync(
        CancellationToken cancellationToken = default)
    {
        var roles = await _dbContext.Roles
            .AsNoTracking()
            .OrderByDescending(r => r.IsSystemRole)
            .ThenBy(r => r.Name)
            .ToListAsync(cancellationToken);

        var claimCounts = await _dbContext.RoleClaims
            .AsNoTracking()
            .Where(rc => rc.ClaimType == ScreenPermissions.ClaimType)
            .GroupBy(rc => rc.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, StringComparer.Ordinal, cancellationToken);

        var userCounts = await _dbContext.UserRoles
            .AsNoTracking()
            .GroupBy(ur => ur.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, StringComparer.Ordinal, cancellationToken);

        var allCount = ScreenPermissionCatalog.AllKeys.Count;
        var summaries = roles.Select(role => new RoleSummaryResult(
            role.Id,
            role.Name ?? string.Empty,
            role.Description,
            role.IsSystemRole,
            role.IsSystemRole ? allCount : claimCounts.GetValueOrDefault(role.Id),
            userCounts.GetValueOrDefault(role.Id)))
            .ToList();

        return UserManagementResult<IReadOnlyList<RoleSummaryResult>>.Success(summaries);
    }

    public async Task<UserManagementResult<RoleDetailsResult>> GetRoleAsync(
        string roleId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roleId))
        {
            return UserManagementResult<RoleDetailsResult>.NotFound("RoleNotFound");
        }

        var role = await _dbContext.Roles
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == roleId, cancellationToken);

        if (role is null)
        {
            return UserManagementResult<RoleDetailsResult>.NotFound("RoleNotFound");
        }

        IReadOnlyList<string> screenKeys;
        if (role.IsSystemRole)
        {
            screenKeys = ScreenPermissionCatalog.AllKeys;
        }
        else
        {
            var rawKeys = await _dbContext.RoleClaims
                .AsNoTracking()
                .Where(rc => rc.RoleId == role.Id && rc.ClaimType == ScreenPermissions.ClaimType)
                .Select(rc => rc.ClaimValue ?? string.Empty)
                .ToListAsync(cancellationToken);

            screenKeys = rawKeys
                .Where(ScreenPermissionCatalog.IsValid)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        return UserManagementResult<RoleDetailsResult>.Success(new RoleDetailsResult(
            role.Id,
            role.Name ?? string.Empty,
            role.Description,
            role.IsSystemRole,
            screenKeys));
    }

    public async Task<UserManagementResult<string>> CreateRoleAsync(
        CreateRoleInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        var name = input.Name?.Trim() ?? string.Empty;
        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            return UserManagementResult<string>.Validation(new UserManagementError("ValidationRequired", "Name"));
        }

        var existing = await _roleManager.FindByNameAsync(name);
        if (existing is not null)
        {
            return UserManagementResult<string>.Conflict("DuplicateRoleName", "Name");
        }

        var validScreens = NormalizeValidScreenKeys(input.ScreenKeys);

        var role = new ApplicationRole(name)
        {
            Description = description,
            IsSystemRole = false
        };

        var strategy = _dbContext.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            var createResult = await _roleManager.CreateAsync(role);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return createResult.Errors.Any(e => e.Code == "DuplicateRoleName")
                    ? UserManagementResult<string>.Conflict("DuplicateRoleName", "Name")
                    : UserManagementResult<string>.Failure();
            }

            foreach (var key in validScreens)
            {
                var claimResult = await _roleManager.AddClaimAsync(role, new Claim(ScreenPermissions.ClaimType, key));
                if (!claimResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return UserManagementResult<string>.Failure();
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return UserManagementResult<string>.Success(role.Id);
        });

        if (result.Succeeded)
        {
            _screenPermissions.InvalidateCache();
            _logger.LogInformation("Role created with {ScreenCount} assigned screens.", validScreens.Count);
        }

        return result;
    }

    public async Task<UserManagementResult> UpdateRoleAsync(
        UpdateRoleInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(input.RoleId))
        {
            return UserManagementResult.NotFound("RoleNotFound");
        }

        var role = await _roleManager.FindByIdAsync(input.RoleId);
        if (role is null)
        {
            return UserManagementResult.NotFound("RoleNotFound");
        }

        if (role.IsSystemRole)
        {
            return UserManagementResult.ForbiddenRule("SystemRoleProtected");
        }

        var name = input.Name?.Trim() ?? string.Empty;
        var description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return UserManagementResult.Validation(new UserManagementError("ValidationRequired", "Name"));
        }

        var duplicate = await _roleManager.FindByNameAsync(name);
        if (duplicate is not null && !string.Equals(duplicate.Id, role.Id, StringComparison.Ordinal))
        {
            return UserManagementResult.Conflict("DuplicateRoleName", "Name");
        }

        var targetScreens = NormalizeValidScreenKeys(input.ScreenKeys);

        var strategy = _dbContext.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

            role.Name = name;
            role.Description = description;
            var updateResult = await _roleManager.UpdateAsync(role);
            if (!updateResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return updateResult.Errors.Any(e => e.Code == "DuplicateRoleName")
                    ? UserManagementResult.Conflict("DuplicateRoleName", "Name")
                    : UserManagementResult.Failure();
            }

            var existingClaims = await _roleManager.GetClaimsAsync(role);
            var existingScreenClaims = existingClaims
                .Where(c => c.Type == ScreenPermissions.ClaimType)
                .ToList();

            var existingSet = existingScreenClaims
                .Select(c => c.Value)
                .ToHashSet(StringComparer.Ordinal);
            var targetSet = targetScreens.ToHashSet(StringComparer.Ordinal);

            foreach (var claim in existingScreenClaims.Where(c => !targetSet.Contains(c.Value)))
            {
                var removeResult = await _roleManager.RemoveClaimAsync(role, claim);
                if (!removeResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return UserManagementResult.Failure();
                }
            }

            foreach (var key in targetScreens.Where(k => !existingSet.Contains(k)))
            {
                var addResult = await _roleManager.AddClaimAsync(role, new Claim(ScreenPermissions.ClaimType, key));
                if (!addResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return UserManagementResult.Failure();
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return UserManagementResult.Success();
        });

        if (result.Succeeded)
        {
            _screenPermissions.InvalidateCache();
            _logger.LogInformation("Role updated with {ScreenCount} assigned screens.", targetScreens.Count);
        }

        return result;
    }

    public async Task<UserManagementResult> DeleteRoleAsync(
        string roleId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(roleId))
        {
            return UserManagementResult.NotFound("RoleNotFound");
        }

        var role = await _roleManager.FindByIdAsync(roleId);
        if (role is null)
        {
            return UserManagementResult.NotFound("RoleNotFound");
        }

        if (role.IsSystemRole)
        {
            return UserManagementResult.ForbiddenRule("SystemRoleProtected");
        }

        var isInUse = await _dbContext.UserRoles
            .AsNoTracking()
            .AnyAsync(ur => ur.RoleId == role.Id, cancellationToken);

        if (isInUse)
        {
            return UserManagementResult.ForbiddenRule("RoleInUse");
        }

        var deleteResult = await _roleManager.DeleteAsync(role);
        if (!deleteResult.Succeeded)
        {
            return UserManagementResult.Failure();
        }

        _screenPermissions.InvalidateCache();
        _logger.LogInformation("Unused custom role deleted.");
        return UserManagementResult.Success();
    }

    private static List<string> NormalizeValidScreenKeys(IReadOnlyList<string>? keys)
    {
        if (keys is null || keys.Count == 0)
        {
            return [];
        }

        return keys
            .Where(ScreenPermissionCatalog.IsValid)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}
