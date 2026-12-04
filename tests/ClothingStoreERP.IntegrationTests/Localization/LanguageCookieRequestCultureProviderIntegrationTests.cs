using System.Globalization;
using System.Net;
using ClothingStoreERP.Web.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Localization;

public sealed class LanguageCookieRequestCultureProviderIntegrationTests
    : IClassFixture<LanguageCultureWebApplicationFactory>
{
    private readonly LanguageCultureWebApplicationFactory _factory;

    public LanguageCookieRequestCultureProviderIntegrationTests(LanguageCultureWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task MissingCookieUsesArabicCurrentCultures()
    {
        using var client = CreateClient();
        using var response = await client.GetAsync("/__localization-tests/culture");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ar-EG|ar-EG", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ValidEnglishCookieUsesEnglishCurrentCultures()
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__localization-tests/culture");
        request.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("en-US|en-US", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("ClothingStoreERP.Language=fr-FR")]
    [InlineData("ClothingStoreERP.Language=ar-EG; ClothingStoreERP.Language=en-US")]
    public async Task InvalidOrDuplicateCookieUsesArabic(string cookieHeader)
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__localization-tests/culture");
        request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ar-EG|ar-EG", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task EnglishLoginUsesLtrLayoutAndMinimalShellLanguageSwitch()
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "~/Account/Login".Replace("~/", "/"));
        request.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
        using var response = await client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<html lang=\"en-US\" dir=\"ltr\">", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("bootstrap/dist/css/bootstrap.min.css", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sign in", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("method=\"post\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("value=\"ar-EG\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("value=\"en-US\"", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ArabicLoginUsesRtlLayoutAndLanguageSwitch()
    {
        using var client = CreateClient();
        using var response = await client.GetAsync("/Account/Login");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<html lang=\"ar-EG\" dir=\"rtl\">", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("bootstrap.rtl.min.css", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("method=\"post\"", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task NormalShellEnglishPrivacyHasBilingualSwitcher()
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Home/Privacy");
        request.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
        using var response = await client.SendAsync(request);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Privacy", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Main navigation", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("value=\"ar-EG\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("value=\"en-US\"", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SharedResourceUsesEnglishCultureCookie()
    {
        using var client = CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/__localization-tests/shared-resource");
        request.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Sign in", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SharedResourceUsesArabicDefault()
    {
        using var client = CreateClient();
        using var response = await client.GetAsync("/__localization-tests/shared-resource");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("تسجيل الدخول", await response.Content.ReadAsStringAsync());
    }

    private HttpClient CreateClient()
        => _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
}

public class LanguageCultureWebApplicationFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Server=127.0.0.1,1;Database=Localization_NoDatabase;Integrated Security=True;TrustServerCertificate=True"
            });
        });
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddControllersWithViews().AddApplicationPart(typeof(LocalizationCultureProbeController).Assembly);
        });
    }
}

[Route("__localization-tests")]
public sealed class LocalizationCultureProbeController : Controller
{
    [AllowAnonymous]
    [HttpGet("culture")]
    public IActionResult Culture()
        => Content($"{CultureInfo.CurrentCulture.Name}|{CultureInfo.CurrentUICulture.Name}");

    [AllowAnonymous]
    [HttpGet("shared-resource")]
    public IActionResult SharedResource([FromServices] Microsoft.Extensions.Localization.IStringLocalizer<SharedResource> localizer)
        => Content(localizer["Login_Title"].Value);
}
