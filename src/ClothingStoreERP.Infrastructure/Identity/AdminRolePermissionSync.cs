using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using Microsoft.AspNetCore.Identity;

namespace ClothingStoreERP.Infrastructure.Identity;

public static class AdminRolePermissionSync
{
    /// <summary>
    /// Idempotently ensures the built-in "Admin" role exists with IsSystemRole = true
    /// and holds all screen permission claims from <see cref="ScreenPermissionCatalog"/>.
    /// Does not create any other roles.
    /// </summary>
    public static async Task<ApplicationRole?> EnsureAdminRoleHasAllScreensAsync(
        RoleManager<ApplicationRole> roleManager,
        bool createIfMissing = false)
    {
        ArgumentNullException.ThrowIfNull(roleManager);

        var adminRole = await roleManager.FindByNameAsync(ScreenPermissions.AdminRoleName);
        if (adminRole is null)
        {
            if (!createIfMissing)
            {
                return null;
            }

            adminRole = new ApplicationRole(ScreenPermissions.AdminRoleName)
            {
                IsSystemRole = true,
                Description = "Full access to all system screens."
            };

            var createResult = await roleManager.CreateAsync(adminRole);
            if (!createResult.Succeeded)
            {
                return null;
            }

            adminRole = await roleManager.FindByNameAsync(ScreenPermissions.AdminRoleName);
            if (adminRole is null)
            {
                return null;
            }
        }
        else if (!adminRole.IsSystemRole)
        {
            adminRole.IsSystemRole = true;
            await roleManager.UpdateAsync(adminRole);
        }

        var existingClaims = await roleManager.GetClaimsAsync(adminRole);
        var existingScreenKeys = existingClaims
            .Where(c => c.Type == ScreenPermissions.ClaimType)
            .Select(c => c.Value)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var key in ScreenPermissionCatalog.AllKeys)
        {
            if (!existingScreenKeys.Contains(key))
            {
                await roleManager.AddClaimAsync(adminRole, new Claim(ScreenPermissions.ClaimType, key));
            }
        }

        return adminRole;
    }
}
