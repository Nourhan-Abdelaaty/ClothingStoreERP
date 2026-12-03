using System.Globalization;

namespace ClothingStoreERP.Web.Localization;

public static class SupportedCultures
{
    public const string ArabicEgyptName = "ar-EG";
    public const string EnglishUnitedStatesName = "en-US";

    public static readonly CultureInfo ArabicEgypt = CultureInfo.GetCultureInfo(ArabicEgyptName);
    public static readonly CultureInfo EnglishUnitedStates = CultureInfo.GetCultureInfo(EnglishUnitedStatesName);
}
