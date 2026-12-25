using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.Web.Authentication;

public sealed class ScreenPermissionRequirement : IAuthorizationRequirement
{
    public ScreenPermissionRequirement(IReadOnlyList<string> screenKeys)
    {
        ScreenKeys = screenKeys;
    }

    public IReadOnlyList<string> ScreenKeys { get; }
}

public sealed class ScreenPermissionPolicyProvider : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallbackPolicyProvider;

    public ScreenPermissionPolicyProvider(IOptions<AuthorizationOptions> options)
    {
        _fallbackPolicyProvider = new DefaultAuthorizationPolicyProvider(options);
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() =>
        _fallbackPolicyProvider.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() =>
        _fallbackPolicyProvider.GetFallbackPolicyAsync();

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(ScreenPermissionPolicyNames.SinglePrefix, StringComparison.Ordinal))
        {
            var screenKey = policyName[ScreenPermissionPolicyNames.SinglePrefix.Length..];
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new ScreenPermissionRequirement([screenKey]))
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        if (policyName.StartsWith(ScreenPermissionPolicyNames.AnyPrefix, StringComparison.Ordinal))
        {
            var raw = policyName[ScreenPermissionPolicyNames.AnyPrefix.Length..];
            var screenKeys = raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var policy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new ScreenPermissionRequirement(screenKeys))
                .Build();
            return Task.FromResult<AuthorizationPolicy?>(policy);
        }

        return _fallbackPolicyProvider.GetPolicyAsync(policyName);
    }
}
