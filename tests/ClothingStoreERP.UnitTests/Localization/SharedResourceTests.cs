using System.Globalization;
using System.Xml.Linq;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Web.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ClothingStoreERP.UnitTests.Localization;

public sealed class SharedResourceTests
{
    [Fact]
    public void EveryEnglishKeyHasAnExactArabicKeyAndValue()
    {
        var englishKeys = ReadResourceKeys(FindResourceFile("SharedResource.resx"));
        var arabicKeys = ReadResourceKeys(FindResourceFile("SharedResource.ar-EG.resx"));

        AssertComplete(englishKeys, arabicKeys);
    }

    [Fact]
    public void MissingArabicKeyFailsCompletenessCheckInsteadOfUsingEnglishFallback()
    {
        var englishKeys = new Dictionary<string, string>
        {
            ["Login_Title"] = "Sign in",
            ["Login_Submit"] = "Sign in"
        };
        var incompleteArabicKeys = new Dictionary<string, string>
        {
            ["Login_Title"] = "تسجيل الدخول"
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => AssertComplete(englishKeys, incompleteArabicKeys));

        Assert.Contains("Login_Submit", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("English fallback", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RepresentativeKeysResolveInArabicAndEnglish()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        using var serviceProvider = services.BuildServiceProvider();
        var localizer = serviceProvider.GetRequiredService<IStringLocalizer<SharedResource>>();

        WithCulture("en-US", () =>
        {
            Assert.False(localizer["Login_Title"].ResourceNotFound);
            Assert.Equal("Sign in", localizer["Login_Title"].Value);
            Assert.Equal("Password", localizer["Login_PasswordLabel"].Value);
        });

        WithCulture("ar-EG", () =>
        {
            Assert.False(localizer["Login_Title"].ResourceNotFound);
            Assert.Equal("تسجيل الدخول", localizer["Login_Title"].Value);
            Assert.Equal("كلمة المرور", localizer["Login_PasswordLabel"].Value);
        });
    }

    [Fact]
    public void EveryStockMovementEnumValueResolvesInArabicAndEnglish()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        using var serviceProvider = services.BuildServiceProvider();
        var localizer = serviceProvider.GetRequiredService<IStringLocalizer<SharedResource>>();

        foreach (var culture in new[] { "en-US", "ar-EG" })
        {
            WithCulture(culture, () =>
            {
                foreach (var movementType in Enum.GetValues<StockMovementType>())
                {
                    var localized = localizer[$"Inventory_MovementType_{movementType}"];
                    Assert.False(localized.ResourceNotFound, $"Missing {culture} resource for Inventory_MovementType_{movementType}");
                    Assert.False(string.IsNullOrWhiteSpace(localized.Value));
                }

                foreach (var sourceType in Enum.GetValues<StockMovementSource>())
                {
                    var localized = localizer[$"Inventory_Source_{sourceType}"];
                    Assert.False(localized.ResourceNotFound, $"Missing {culture} resource for Inventory_Source_{sourceType}");
                    Assert.False(string.IsNullOrWhiteSpace(localized.Value));
                }

                foreach (var direction in Enum.GetValues<StockMovementDirection>())
                {
                    var localized = localizer[$"Inventory_Direction_{direction}"];
                    Assert.False(localized.ResourceNotFound, $"Missing {culture} resource for Inventory_Direction_{direction}");
                    Assert.False(string.IsNullOrWhiteSpace(localized.Value));
                }
            });
        }
    }

    private static Dictionary<string, string> ReadResourceKeys(string path)
    {
        var document = XDocument.Load(path);
        var entries = document.Descendants()
            .Where(element => element.Name.LocalName == "data")
            .Select(element =>
            {
                var name = element.Attribute("name")?.Value;
                var value = element.Element(element.Name.Namespace + "value")?.Value;
                return new { Name = name, Value = value };
            })
            .Where(entry => entry.Name is not null)
            .ToList();

        Assert.DoesNotContain(entries.GroupBy(entry => entry.Name), group => group.Count() > 1);

        return entries.ToDictionary(
            entry => entry.Name!,
            entry => entry.Value ?? string.Empty,
            StringComparer.Ordinal);
    }

    private static void AssertComplete(
        IReadOnlyDictionary<string, string> englishKeys,
        IReadOnlyDictionary<string, string> arabicKeys)
    {
        var missingKeys = englishKeys.Keys
            .Where(key => !arabicKeys.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();

        if (missingKeys.Length > 0)
        {
            throw new InvalidOperationException(
                "Missing Arabic shared-resource keys: " + string.Join(", ", missingKeys));
        }

        var extraArabicKeys = arabicKeys.Keys
            .Except(englishKeys.Keys, StringComparer.Ordinal)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();

        if (extraArabicKeys.Length > 0)
        {
            throw new InvalidOperationException(
                "Arabic shared-resource keys without neutral English keys: " + string.Join(", ", extraArabicKeys));
        }
    }

    private static string FindResourceFile(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "src",
                "ClothingStoreERP.Web",
                "Resources",
                fileName);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not locate shared resource file: {fileName}");
    }

    private static void WithCulture(string cultureName, Action action)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUICulture = CultureInfo.CurrentUICulture;

        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUICulture;
        }
    }
}
