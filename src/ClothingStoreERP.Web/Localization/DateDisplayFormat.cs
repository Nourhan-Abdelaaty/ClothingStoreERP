using System.Globalization;

namespace ClothingStoreERP.Web.Localization;

public static class DateDisplayFormat
{
    public const string DatePattern = "dd/MM/yyyy";
    public const string DateTimePattern = "dd/MM/yyyy HH:mm:ss";

    public static string FormatDate(DateOnly value) =>
        value.ToString(DatePattern, CultureInfo.InvariantCulture);

    public static string FormatDate(DateOnly? value) =>
        value.HasValue ? FormatDate(value.Value) : string.Empty;

    public static string FormatDate(DateTime value) =>
        value.ToString(DatePattern, CultureInfo.InvariantCulture);

    public static string FormatDate(DateTimeOffset value) =>
        value.ToString(DatePattern, CultureInfo.InvariantCulture);

    public static string FormatDateTime(DateTimeOffset value) =>
        value.ToString(DateTimePattern, CultureInfo.InvariantCulture);

    public static string FormatDateTime(DateTime value) =>
        value.ToString(DateTimePattern, CultureInfo.InvariantCulture);
}
