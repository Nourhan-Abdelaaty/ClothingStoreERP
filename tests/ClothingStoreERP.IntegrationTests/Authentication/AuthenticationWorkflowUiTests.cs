using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ClothingStoreERP.IntegrationTests.Authentication;

public sealed class AuthenticationWorkflowUiTests : IClassFixture<Auth003WebApplicationFactory>
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Auth003WebApplicationFactory _factory;

    public AuthenticationWorkflowUiTests(Auth003WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task LoginPageRendersBrandedResponsiveFormWithoutSharedNavigation()
    {
        using var client = CreateClient();
        using var response = await client.GetAsync("/Account/Login");
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<html lang=\"ar-EG\" dir=\"rtl\">", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("name=\"viewport\"", html);
        var bootstrapStylesheet = html.IndexOf("href=\"/lib/bootstrap/dist/css/bootstrap.rtl.min.css", StringComparison.Ordinal);
        var applicationStylesheet = html.IndexOf("href=\"/css/site.css", StringComparison.Ordinal);
        Assert.True(bootstrapStylesheet >= 0 && applicationStylesheet > bootstrapStylesheet);
        Assert.Contains("اسم المستخدم أو البريد الإلكتروني", html);
        Assert.Contains("for=\"Identifier\"", html);
        Assert.Contains("name=\"Identifier\"", html);
        Assert.Contains("autocomplete=\"username\"", html);
        Assert.Contains("for=\"Password\"", html);
        Assert.Contains("type=\"password\"", html);
        Assert.Contains("autocomplete=\"current-password\"", html);
        Assert.Contains("aria-describedby=\"Identifier-error\"", html);
        Assert.Contains("aria-describedby=\"Password-error\"", html);
        Assert.Contains("class=\"login-card card border-0 shadow-lg\"", html);
        Assert.Contains("Clothing Store ERP", html);
        Assert.Contains("data-password-toggle", html);
        Assert.Contains("aria-label=\"إظهار كلمة المرور\"", html);
        Assert.Contains("مرحبًا بعودتك", html);
        Assert.Contains("سجّل الدخول لإدارة عمليات متجرك", html);
        Assert.Contains("كل التفاصيل", html);
        Assert.Contains("d-none d-lg-flex", html);
        Assert.DoesNotContain("aria-label=\"Toggle navigation\"", html);
        Assert.DoesNotContain("navbar", html);
        Assert.DoesNotContain("Log out", html);
        Assert.DoesNotContain("Privacy", html);
        Assert.DoesNotContain("Learn about", html);
        Assert.DoesNotContain("Register", html);
        Assert.DoesNotContain("Reset password", html);
    }

    [Fact]
    public async Task LocalBootstrapAndApplicationAssetsAreServedWithContent()
    {
        using var client = CreateClient();

        using var bootstrapCss = await client.GetAsync("/lib/bootstrap/dist/css/bootstrap.min.css");
        var bootstrapContent = await bootstrapCss.Content.ReadAsStringAsync();
        using var siteCss = await client.GetAsync("/css/site.css");
        var siteContent = await siteCss.Content.ReadAsStringAsync();
        using var bootstrapJs = await client.GetAsync("/lib/bootstrap/dist/js/bootstrap.bundle.min.js");
        var bootstrapScript = await bootstrapJs.Content.ReadAsStringAsync();
        using var siteJs = await client.GetAsync("/js/site.js");
        var siteScript = await siteJs.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, bootstrapCss.StatusCode);
        Assert.StartsWith("text/css", bootstrapCss.Content.Headers.ContentType?.MediaType);
        Assert.Contains(".container", bootstrapContent);
        Assert.Equal(HttpStatusCode.OK, siteCss.StatusCode);
        Assert.StartsWith("text/css", siteCss.Content.Headers.ContentType?.MediaType);
        Assert.Contains(".auth-brand-panel", siteContent);
        Assert.Equal(HttpStatusCode.OK, bootstrapJs.StatusCode);
        Assert.Contains("Bootstrap", bootstrapScript);
        Assert.Equal(HttpStatusCode.OK, siteJs.StatusCode);
        Assert.Contains("data-password-toggle", siteScript);
    }

    [Fact]
    public async Task AnonymousRootRequestIsChallengedToLoginWithLocalReturnPath()
    {
        using var client = CreateClient();
        using var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
        Assert.Contains("ReturnUrl=%2F", response.Headers.Location.Query, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LoginPostUsesExistingGlobalAntiforgeryValidation()
    {
        using var client = CreateClient();
        using var missingToken = await client.PostAsync(
            "/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Identifier"] = "admin",
                ["Password"] = "not-a-real-password"
            }));
        Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);

        using var invalidToken = await client.PostAsync(
            "/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Identifier"] = "admin",
                ["Password"] = "not-a-real-password",
                ["__RequestVerificationToken"] = "invalid"
            }));
        Assert.Equal(HttpStatusCode.BadRequest, invalidToken.StatusCode);

        var token = await GetAntiforgeryTokenAsync(client);
        using var validToken = await client.PostAsync(
            "/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Identifier"] = "admin",
                ["Password"] = string.Empty,
                ["__RequestVerificationToken"] = token
            }));
        var html = WebUtility.HtmlDecode(await validToken.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, validToken.StatusCode);
        Assert.Contains("أدخل كلمة المرور", html);
        Assert.Contains("id=\"Password-error\"", html);
        Assert.Contains("aria-describedby=\"Password-error\"", html);
        Assert.DoesNotContain("not-a-real-password", html);
    }

    [Fact]
    public async Task AccessDeniedPageReturnsForbiddenWithoutChangingOtherErrorStatuses()
    {
        using var client = CreateClient();

        using var forbidden = await client.GetAsync("/Account/AccessDenied");
        var forbiddenHtml = WebUtility.HtmlDecode(await forbidden.Content.ReadAsStringAsync());
        using var notFound = await client.GetAsync("/__auth003-tests/not-found");
        var notFoundHtml = WebUtility.HtmlDecode(await notFound.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Contains("تم رفض الوصول", forbiddenHtml);
        Assert.Contains("ليست لديك الصلاحية للوصول إلى هذه الصفحة", forbiddenHtml);
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        Assert.DoesNotContain("Access Denied", notFoundHtml);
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
        Assert.True(match.Success, "The Login form must contain the MVC antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }
}
