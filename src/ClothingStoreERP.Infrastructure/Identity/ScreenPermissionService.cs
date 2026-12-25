using System.Security.Claims;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ClothingStoreERP.Infrastructure.Identity;

internal sealed class ScreenPermissionService : IScreenPermissionService
{
    private const string CacheKey = "AUTH-004:RoleScreenPermissions";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private static readonly IReadOnlySet<string> EmptySet = new HashSet<string>(StringComparer.Ordinal);
    private static readonly IReadOnlySet<string> AllScreensSet =
        new HashSet<string>(ScreenPermissionCatalog.AllKeys, StringComparer.Ordinal);

    private readonly ApplicationDbContext _dbContext;
    private readonly IMemoryCache _cache;

    public ScreenPermissionService(
        ApplicationDbContext dbContext,
        IMemoryCache cache)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(cache);

        _dbContext = dbContext;
        _cache = cache;
    }

    public async Task<IReadOnlySet<string>> GetAllowedScreensAsync(
        ClaimsPrincipal? user,
        CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return EmptySet;
        }

        if (user.IsInRole(ScreenPermissions.AdminRoleName))
        {
            return AllScreensSet;
        }

        var roleNames = user.FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value?.Trim().ToUpperInvariant())
            .Where(name => !string.IsNullOrEmpty(name))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (roleNames.Count == 0)
        {
            return EmptySet;
        }

        var map = await GetRolePermissionsMapAsync(cancellationToken);
        var allowed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var normalizedRoleName in roleNames)
        {
            if (normalizedRoleName is null)
            {
                continue;
            }

            if (map.TryGetValue(normalizedRoleName, out var screens))
            {
                allowed.UnionWith(screens);
            }
        }

        return allowed;
    }

    public async Task<bool> HasScreenAsync(
        ClaimsPrincipal? user,
        string screenKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(screenKey))
        {
            return false;
        }

        var allowed = await GetAllowedScreensAsync(user, cancellationToken);
        return allowed.Contains(screenKey);
    }

    public async Task<bool> HasAnyScreenAsync(
        ClaimsPrincipal? user,
        IReadOnlyList<string> screenKeys,
        CancellationToken cancellationToken = default)
    {
        if (screenKeys is null || screenKeys.Count == 0)
        {
            return false;
        }

        var allowed = await GetAllowedScreensAsync(user, cancellationToken);
        return screenKeys.Any(allowed.Contains);
    }

    public void InvalidateCache()
    {
        _cache.Remove(CacheKey);
    }

    private async Task<Dictionary<string, HashSet<string>>> GetRolePermissionsMapAsync(
        CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(CacheKey, out Dictionary<string, HashSet<string>>? cached) && cached is not null)
        {
            return cached;
        }

        var rows = await (
            from r in _dbContext.Roles.AsNoTracking()
            join rc in _dbContext.RoleClaims.AsNoTracking()
                on r.Id equals rc.RoleId into claims
            from rc in claims.DefaultIfEmpty()
            where rc == null || rc.ClaimType == ScreenPermissions.ClaimType
            select new
            {
                NormalizedName = r.NormalizedName ?? string.Empty,
                r.IsSystemRole,
                ClaimValue = rc != null ? rc.ClaimValue : null
            })
            .ToListAsync(cancellationToken);

        var map = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (string.IsNullOrEmpty(row.NormalizedName))
            {
                continue;
            }

            if (!map.TryGetValue(row.NormalizedName, out var set))
            {
                set = new HashSet<string>(StringComparer.Ordinal);
                map[row.NormalizedName] = set;
            }

            if (row.IsSystemRole)
            {
                set.UnionWith(ScreenPermissionCatalog.AllKeys);
            }
            else if (!string.IsNullOrWhiteSpace(row.ClaimValue) && ScreenPermissionCatalog.IsValid(row.ClaimValue))
            {
                set.Add(row.ClaimValue);
            }
        }

        _cache.Set(CacheKey, map, CacheDuration);
        return map;
    }
}
