using Microsoft.AspNetCore.Authorization;

namespace ClothingStoreERP.Web.Authentication;

public static class ScreenPermissionPolicyNames
{
    public const string SinglePrefix = "screen:";
    public const string AnyPrefix = "screens_any:";

    public static string ForSingle(string screenKey) => SinglePrefix + screenKey;
    public static string ForAny(params string[] screenKeys) => AnyPrefix + string.Join('|', screenKeys);
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class HasScreenPermissionAttribute : AuthorizeAttribute
{
    public HasScreenPermissionAttribute(string screenKey)
        : base(ScreenPermissionPolicyNames.ForSingle(screenKey))
    {
        ScreenKey = screenKey;
    }

    public string ScreenKey { get; }
}

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class HasAnyScreenPermissionAttribute : AuthorizeAttribute
{
    public HasAnyScreenPermissionAttribute(params string[] screenKeys)
        : base(ScreenPermissionPolicyNames.ForAny(screenKeys))
    {
        ScreenKeys = screenKeys;
    }

    public string[] ScreenKeys { get; }
}
