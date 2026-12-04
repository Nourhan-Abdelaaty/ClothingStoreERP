using Microsoft.AspNetCore.Http;

namespace ClothingStoreERP.Web.Localization;

public static class LanguageCookie
{
    public const string CookieName = "ClothingStoreERP.Language";

    public static bool IsSupported(string? cultureName)
        => string.Equals(cultureName, SupportedCultures.ArabicEgyptName, StringComparison.Ordinal)
            || string.Equals(cultureName, SupportedCultures.EnglishUnitedStatesName, StringComparison.Ordinal);

    public static CookieOptions CreateOptions(bool secure, DateTimeOffset utcNow)
    {
        var expires = utcNow.AddYears(1);

        return new CookieOptions
        {
            HttpOnly = true,
            IsEssential = false,
            SameSite = SameSiteMode.Lax,
            Secure = secure,
            Expires = expires,
            MaxAge = expires - utcNow
        };
    }
}
