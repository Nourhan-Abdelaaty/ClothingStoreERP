using ClothingStoreERP.Web.Localization;
using Microsoft.AspNetCore.Http;

namespace ClothingStoreERP.UnitTests.Localization;

public sealed class LanguageCookieTests
{
    [Fact]
    public void CookieNameIsDedicatedLanguageCookie()
    {
        Assert.Equal("ClothingStoreERP.Language", LanguageCookie.CookieName);
    }

    [Theory]
    [InlineData("ar-EG", true)]
    [InlineData("en-US", true)]
    [InlineData("ar", false)]
    [InlineData("en", false)]
    [InlineData("fr-FR", false)]
    [InlineData("ar-EG ", false)]
    [InlineData(" en-US", false)]
    [InlineData("c=ar-EG|uic=ar-EG", false)]
    [InlineData(null, false)]
    [InlineData("", false)]
    public void CultureAllowlistAcceptsOnlyExactPlainValues(string? culture, bool supported)
    {
        Assert.Equal(supported, LanguageCookie.IsSupported(culture));
    }

    [Fact]
    public void ProductionOptionsUseHttpOnlyLaxSecureAndOneYearLifetime()
    {
        var now = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

        var options = LanguageCookie.CreateOptions(secure: true, now);

        Assert.True(options.HttpOnly);
        Assert.False(options.IsEssential);
        Assert.Equal(SameSiteMode.Lax, options.SameSite);
        Assert.True(options.Secure);
        Assert.Equal(now.AddYears(1), options.Expires);
        Assert.Equal(options.Expires - now, options.MaxAge);
    }

    [Fact]
    public void DevelopmentHttpOptionsCanOmitSecureAttribute()
    {
        var now = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

        var options = LanguageCookie.CreateOptions(secure: false, now);

        Assert.True(options.HttpOnly);
        Assert.Equal(SameSiteMode.Lax, options.SameSite);
        Assert.False(options.Secure);
        Assert.Equal(now.AddYears(1), options.Expires);
        Assert.Equal(options.Expires - now, options.MaxAge);
    }
}
