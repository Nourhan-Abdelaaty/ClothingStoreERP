using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ClothingStoreERP.IntegrationTests.Localization;

public sealed class LanguageSwitchIntegrationTests : IClassFixture<LanguageCultureWebApplicationFactory>
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly LanguageCultureWebApplicationFactory _factory;

    public LanguageSwitchIntegrationTests(LanguageCultureWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PostSuccessSetsPlainOneYearHttpOnlyLaxLanguageCookie()
    {
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/Privacy",
            ["__RequestVerificationToken"] = token
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Privacy", response.Headers.Location?.OriginalString);

        var setCookie = AssertSetCookie(response);
        Assert.Contains("ClothingStoreERP.Language=en-US", setCookie, StringComparison.Ordinal);
        Assert.DoesNotContain("c=", setCookie, StringComparison.Ordinal);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("max-age=315", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.False(setCookie.Contains("ClothingStoreERP.Language=ar-EG", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ArabicPostSetsExactArabicPlainCookie()
    {
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "ar-EG",
            ["returnUrl"] = "/",
            ["__RequestVerificationToken"] = token
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("ClothingStoreERP.Language=ar-EG", AssertSetCookie(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCultureSwitchIsRejectedAndSetsNoCookie()
    {
        using var client = CreateClient();
        using var response = await client.GetAsync("/Culture/Switch?culture=en-US&returnUrl=%2FPrivacy");

        Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
        AssertNoLanguageCookie(response);
    }

    [Fact]
    public async Task MissingAntiforgeryTokenIsRejectedAndSetsNoCookie()
    {
        using var client = CreateClient();
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/Privacy"
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoLanguageCookie(response);
    }

    [Fact]
    public async Task InvalidAntiforgeryTokenIsRejectedAndSetsNoCookie()
    {
        using var client = CreateClient();
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/Privacy",
            ["__RequestVerificationToken"] = "invalid-token"
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        AssertNoLanguageCookie(response);
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    [InlineData("fr-FR")]
    [InlineData("en-US ")]
    [InlineData("c=ar-EG|uic=en-US")]
    [InlineData("")]
    public async Task InvalidCultureSetsNoLanguageCookie(string culture)
    {
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = culture,
            ["returnUrl"] = "/",
            ["__RequestVerificationToken"] = token
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        AssertNoLanguageCookie(response);
    }

    [Theory]
    [InlineData("https://attacker.example/steal")]
    [InlineData("//attacker.example/steal")]
    [InlineData("\\\\attacker.example\\steal")]
    [InlineData("http:attacker.example")]
    [InlineData("not a local url")]
    public async Task UnsafeReturnUrlFallsBackToRoot(string returnUrl)
    {
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = returnUrl,
            ["__RequestVerificationToken"] = token
        }));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        Assert.Contains("ClothingStoreERP.Language=en-US", AssertSetCookie(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SwitchingCultureDoesNotIssueOrInvalidateAuthenticationCookie()
    {
        using var client = CreateClient();
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/",
            ["__RequestVerificationToken"] = token
        }));

        Assert.Contains("ClothingStoreERP.Language=en-US", AssertSetCookie(response), StringComparison.Ordinal);
        Assert.DoesNotContain(response.Headers, header =>
            header.Key.Equals("Set-Cookie", StringComparison.OrdinalIgnoreCase)
            && header.Value.Any(value => value.Contains(".AspNetCore.Identity.Application", StringComparison.OrdinalIgnoreCase)));

        using var protectedResponse = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.Redirect, protectedResponse.StatusCode);
    }

    [Fact]
    public async Task ProductionCookieIncludesSecureAttribute()
    {
        using var factory = new ProductionLanguageCultureWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/",
            ["__RequestVerificationToken"] = token
        }));

        Assert.Contains("; secure", AssertSetCookie(response), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DevelopmentHttpCookieOmitsSecureAttribute()
    {
        using var factory = new HttpDevelopmentLanguageCultureWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("http://localhost")
        });
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/",
            ["__RequestVerificationToken"] = token
        }));

        Assert.DoesNotContain("; secure", AssertSetCookie(response), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DevelopmentHttpsCookieIncludesSecureAttribute()
    {
        using var factory = new HttpDevelopmentLanguageCultureWebApplicationFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        var token = await GetAntiforgeryTokenAsync(client);
        using var response = await client.PostAsync("/Culture/Switch", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["culture"] = "en-US",
            ["returnUrl"] = "/",
            ["__RequestVerificationToken"] = token
        }));

        Assert.Contains("; secure", AssertSetCookie(response), StringComparison.OrdinalIgnoreCase);
    }

    private HttpClient CreateClient()
        => _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/Account/Login");
        var html = await response.Content.ReadAsStringAsync();
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "The login response did not contain an antiforgery token.");
        return match.Groups[1].Value;
    }

    private static string AssertSetCookie(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var values));
        return string.Join("; ", values);
    }

    private static void AssertNoLanguageCookie(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return;
        }

        Assert.DoesNotContain(values, value =>
            value.Contains("ClothingStoreERP.Language", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class ProductionLanguageCultureWebApplicationFactory : LanguageCultureWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        base.ConfigureWebHost(builder);
    }
}

public sealed class HttpDevelopmentLanguageCultureWebApplicationFactory : LanguageCultureWebApplicationFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        base.ConfigureWebHost(builder);
    }
}
