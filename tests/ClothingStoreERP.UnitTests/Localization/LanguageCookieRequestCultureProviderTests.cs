using ClothingStoreERP.Web.Localization;
using Microsoft.AspNetCore.Http;

namespace ClothingStoreERP.UnitTests.Localization;

public sealed class LanguageCookieRequestCultureProviderTests
{
    private readonly LanguageCookieRequestCultureProvider _provider = new();

    [Fact]
    public async Task MissingCookieDefaultsToArabic()
    {
        var result = await ResolveAsync();

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    [Theory]
    [InlineData("ar-EG")]
    [InlineData("en-US")]
    public async Task ExactPlainValueIsAccepted(string value)
    {
        var result = await ResolveAsync($"{LanguageCookieRequestCultureProvider.CookieName}={value}");

        AssertCulture(result, value);
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    [InlineData("fr-FR")]
    [InlineData("en_US")]
    [InlineData(" ARABIC ")]
    [InlineData("c=ar-EG|uic=en-US")]
    [InlineData("\"en-US\"")]
    [InlineData("en-US ")]
    [InlineData("%65n-US")]
    public async Task UnsupportedOrMalformedValueDefaultsToArabic(string value)
    {
        var result = await ResolveAsync($"{LanguageCookieRequestCultureProvider.CookieName}={value}");

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    [Fact]
    public async Task AliasSerializedCookieValueDefaultsToArabic()
    {
        var result = await ResolveAsync(
            $"{LanguageCookieRequestCultureProvider.CookieName}=c=ar-EG|uic=ar-EG");

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    [Theory]
    [InlineData("ClothingStoreERP.Language=ar-EG; ClothingStoreERP.Language=en-US")]
    [InlineData("ClothingStoreERP.Language=en-US; ClothingStoreERP.Language=ar-EG")]
    [InlineData("ClothingStoreERP.Language=en-US; ClothingStoreERP.Language=en-US")]
    public async Task DuplicateCookieNamesDefaultToArabic(string cookieHeader)
    {
        var result = await ResolveAsync(cookieHeader);

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    [Fact]
    public async Task DuplicateCookieNamesAcrossRawHeadersDefaultToArabic()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Append("Cookie", "ClothingStoreERP.Language=ar-EG");
        context.Request.Headers.Append("Cookie", "ClothingStoreERP.Language=en-US");

        var result = await _provider.DetermineProviderCultureResult(context);

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    [Fact]
    public async Task CookieNameWithoutEqualsIsMalformedAndDefaultsToArabic()
    {
        var result = await ResolveAsync("ClothingStoreERP.Language");

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    [Fact]
    public async Task AuthenticationCookieDoesNotProvideCulture()
    {
        var result = await ResolveAsync(".AspNetCore.Identity.Application=encrypted-value");

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    [Fact]
    public async Task QueryAndAcceptLanguageHeadersAreIgnored()
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?culture=en-US&ui-culture=en-US");
        context.Request.Headers.AcceptLanguage = "en-US";

        var result = await _provider.DetermineProviderCultureResult(context);

        AssertCulture(result, SupportedCultures.ArabicEgyptName);
    }

    private async Task<Microsoft.AspNetCore.Localization.ProviderCultureResult?> ResolveAsync(string? cookieHeader = null)
    {
        var context = new DefaultHttpContext();
        if (cookieHeader is not null)
        {
            context.Request.Headers.Cookie = cookieHeader;
        }

        return await _provider.DetermineProviderCultureResult(context);
    }

    private static void AssertCulture(
        Microsoft.AspNetCore.Localization.ProviderCultureResult? result,
        string expectedCulture)
    {
        Assert.NotNull(result);
        Assert.Single(result.Cultures);
        Assert.Single(result.UICultures);
        Assert.Equal(expectedCulture, result.Cultures[0].Value);
        Assert.Equal(expectedCulture, result.UICultures[0].Value);
    }
}
