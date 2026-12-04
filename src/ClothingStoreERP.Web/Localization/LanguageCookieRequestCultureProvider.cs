using Microsoft.AspNetCore.Localization;

namespace ClothingStoreERP.Web.Localization;

public sealed class LanguageCookieRequestCultureProvider : RequestCultureProvider
{
    public const string CookieName = LanguageCookie.CookieName;

    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var cookieNameOccurrences = 0;
        string? value = null;

        foreach (var rawHeader in httpContext.Request.Headers.Cookie)
        {
            if (rawHeader is null)
            {
                continue;
            }

            var segments = rawHeader.Split(';', StringSplitOptions.None);
            for (var segmentIndex = 0; segmentIndex < segments.Length; segmentIndex++)
            {
                var segment = segmentIndex == 0
                    ? segments[segmentIndex]
                    : segments[segmentIndex].TrimStart(' ', '\t');

                var separatorIndex = segment.IndexOf('=');
                if (separatorIndex >= 0)
                {
                    var name = segment[..separatorIndex];
                    if (string.Equals(name, CookieName, StringComparison.Ordinal))
                    {
                        cookieNameOccurrences++;
                        value = segment[(separatorIndex + 1)..];
                    }
                }
                else if (string.Equals(segment, CookieName, StringComparison.Ordinal))
                {
                    cookieNameOccurrences++;
                }
            }
        }

        var cultureName = cookieNameOccurrences == 1
            && (string.Equals(value, SupportedCultures.ArabicEgyptName, StringComparison.Ordinal)
                || string.Equals(value, SupportedCultures.EnglishUnitedStatesName, StringComparison.Ordinal))
                    ? value
                    : SupportedCultures.ArabicEgyptName;

        return Task.FromResult<ProviderCultureResult?>(
            new ProviderCultureResult(cultureName!, cultureName!));
    }
}
