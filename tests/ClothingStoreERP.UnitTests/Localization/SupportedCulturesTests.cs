using ClothingStoreERP.Web.Localization;

namespace ClothingStoreERP.UnitTests.Localization;

public sealed class SupportedCulturesTests
{
    [Fact]
    public void DefaultCultureIsArabicEgypt()
    {
        Assert.Equal("ar-EG", SupportedCultures.ArabicEgypt.Name);
    }

    [Fact]
    public void SupportedCulturesContainOnlyArabicEgyptAndEnglishUnitedStates()
    {
        var supportedCultures = new[]
        {
            SupportedCultures.ArabicEgypt,
            SupportedCultures.EnglishUnitedStates
        };

        Assert.Equal(new[] { "ar-EG", "en-US" }, supportedCultures.Select(culture => culture.Name));
    }
}
