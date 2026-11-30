using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace ClothingStoreERP.IntegrationTests.Authentication;

[Collection(Auth003SqlTestCollection.Name)]
public sealed class AuthenticationWorkflowSecuritySqlTests
{
    private const string ValidPassword = "Valid-Pass1234";
    private const string WrongPassword = "NoEcho-Secret123";

    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Auth003WebApplicationFactory _factory;

    public AuthenticationWorkflowSecuritySqlTests(Auth003WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Auth003SqlServerFact]
    public async Task UnsafeReturnUrlsNeverRedirectOffSiteAndSafeLocalPathIsPreserved()
    {
        var account = await CreateAdminAsync();
        try
        {
            foreach (var unsafeReturnUrl in new[]
            {
                "https://attacker.example/steal",
                "//attacker.example/steal",
                "///attacker.example/steal",
                "\\\\attacker.example\\steal"
            })
            {
                using var client = CreateClient();
                var token = await GetAntiforgeryTokenAsync(client);
                using var response = await PostLoginAsync(
                    client,
                    token,
                    account.UserName,
                    ValidPassword,
                    unsafeReturnUrl);

                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                AssertHomeRedirect(response);
            }

            using var safeClient = CreateClient();
            var safeToken = await GetAntiforgeryTokenAsync(safeClient);
            using var safeResponse = await PostLoginAsync(
                safeClient,
                safeToken,
                account.UserName,
                ValidPassword,
                "/Home/Privacy");

            Assert.Equal(HttpStatusCode.Redirect, safeResponse.StatusCode);
            Assert.Equal("/Home/Privacy", GetLocationPath(safeResponse));
        }
        finally
        {
            await DeleteAccountAsync(account);
        }
    }

    [Auth003SqlServerFact]
    public async Task LoginFailuresDoNotEchoPasswordAndAuthenticatedNavigationOffersOnlyLogout()
    {
        var account = await CreateAdminAsync();
        try
        {
            using var client = CreateClient();
            var loginToken = await GetAntiforgeryTokenAsync(client);
            _factory.LoggerProvider.Clear();
            using var failedResponse = await PostLoginAsync(client, loginToken, account.UserName, WrongPassword);
            var failedHtml = await failedResponse.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, failedResponse.StatusCode);
            Assert.Contains("Unable to sign in with those details.", failedHtml);
            Assert.DoesNotContain(WrongPassword, failedHtml);
            Assert.DoesNotContain(WrongPassword, failedResponse.RequestMessage!.RequestUri!.ToString());
            Assert.DoesNotContain(_factory.LoggerProvider.Messages, message => message.Contains(WrongPassword, StringComparison.Ordinal));
            Assert.Null(failedResponse.Headers.Location);
            AssertNoApplicationCookie(failedResponse);

            using var successClient = CreateClient();
            var successToken = await GetAntiforgeryTokenAsync(successClient);
            using var loginResponse = await PostLoginAsync(successClient, successToken, account.UserName, ValidPassword);
            Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);

            using var homeResponse = await successClient.GetAsync("/");
            var homeHtml = await homeResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.OK, homeResponse.StatusCode);
            Assert.Contains("Log out", homeHtml);
            Assert.DoesNotContain("asp-action=\"Login\"", homeHtml);

            var logoutToken = ExtractAntiforgeryToken(homeHtml);
            using var getLogout = await successClient.GetAsync("/Account/Logout");
            Assert.False(getLogout.IsSuccessStatusCode);
            using var stillSignedIn = await successClient.GetAsync("/__auth003-tests/admin");
            Assert.Equal(HttpStatusCode.OK, stillSignedIn.StatusCode);

            using var missingToken = await successClient.PostAsync("/Account/Logout", new FormUrlEncodedContent([]));
            Assert.Equal(HttpStatusCode.BadRequest, missingToken.StatusCode);
            using var invalidToken = await successClient.PostAsync(
                "/Account/Logout",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = "invalid"
                }));
            Assert.Equal(HttpStatusCode.BadRequest, invalidToken.StatusCode);

            using var logoutResponse = await successClient.PostAsync(
                "/Account/Logout",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = logoutToken
                }));
            Assert.Equal(HttpStatusCode.Redirect, logoutResponse.StatusCode);
            Assert.Equal("/Account/Login", GetLocationPath(logoutResponse));
            AssertApplicationCookieDeleted(logoutResponse);

            using var protectedAfterLogout = await successClient.GetAsync("/__auth003-tests/admin");
            Assert.Equal(HttpStatusCode.Redirect, protectedAfterLogout.StatusCode);
            Assert.StartsWith("/Account/Login", GetLocationPath(protectedAfterLogout), StringComparison.Ordinal);
        }
        finally
        {
            await DeleteAccountAsync(account);
        }
    }

    private async Task<AccountFixture> CreateAdminAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (await roleManager.FindByNameAsync("Admin") is null)
        {
            var roleResult = await roleManager.CreateAsync(new IdentityRole("Admin"));
            if (!roleResult.Succeeded)
            {
                throw new InvalidOperationException("The isolated AUTH-003 test database could not create the Admin test role.");
            }

            _factory.CreatedAdminRole = true;
        }

        var suffix = Guid.NewGuid().ToString("N");
        var user = new ApplicationUser
        {
            UserName = $"auth003-{suffix}",
            Email = $"auth003-{suffix}@example.test",
            IsActive = true,
            LockoutEnabled = true
        };
        var createResult = await userManager.CreateAsync(user, ValidPassword);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException("The isolated AUTH-003 test database could not create a test account.");
        }

        var addRoleResult = await userManager.AddToRoleAsync(user, "Admin");
        if (!addRoleResult.Succeeded)
        {
            await userManager.DeleteAsync(user);
            throw new InvalidOperationException("The isolated AUTH-003 test database could not assign the Admin test role.");
        }

        return new AccountFixture(user.Id, user.UserName!);
    }

    private async Task DeleteAccountAsync(AccountFixture account)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var user = await userManager.FindByIdAsync(account.Id);
        if (user is not null)
        {
            var result = await userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException("The isolated AUTH-003 test database could not remove a test account.");
            }
        }

        if (_factory.CreatedAdminRole)
        {
            var role = await roleManager.FindByNameAsync("Admin");
            if (role is not null && (await userManager.GetUsersInRoleAsync("Admin")).Count == 0)
            {
                var result = await roleManager.DeleteAsync(role);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException("The isolated AUTH-003 test database could not remove the test Admin role.");
                }

                _factory.CreatedAdminRole = false;
            }
        }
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
        return ExtractAntiforgeryToken(html);
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "The form must contain the MVC antiforgery token.");
        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    private static Task<HttpResponseMessage> PostLoginAsync(
        HttpClient client,
        string token,
        string identifier,
        string password,
        string? returnUrl = null)
        => client.PostAsync(
            "/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Identifier"] = identifier,
                ["Password"] = password,
                ["ReturnUrl"] = returnUrl ?? string.Empty,
                ["__RequestVerificationToken"] = token
            }));

    private void AssertNoApplicationCookie(HttpResponseMessage response)
    {
        var cookieName = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme)
            .Cookie.Name!;
        if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            Assert.DoesNotContain(setCookies, value => value.StartsWith(cookieName + "=", StringComparison.Ordinal));
        }
    }

    private void AssertApplicationCookieDeleted(HttpResponseMessage response)
    {
        var cookieName = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme)
            .Cookie.Name!;
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var setCookies));
        Assert.Contains(setCookies!, value => value.StartsWith(cookieName + "=", StringComparison.Ordinal)
            && (value.Contains("expires=", StringComparison.OrdinalIgnoreCase)
                || value.Contains("max-age=0", StringComparison.OrdinalIgnoreCase)));
    }

    private static void AssertHomeRedirect(HttpResponseMessage response)
    {
        var path = GetLocationPath(response);
        Assert.True(path is "/" or "/Home/Index", $"Expected Home/Index redirect, got '{path}'.");
        if (response.Headers.Location?.IsAbsoluteUri == true)
        {
            Assert.Equal("localhost", response.Headers.Location.Host);
        }
    }

    private static string GetLocationPath(HttpResponseMessage response)
    {
        Assert.NotNull(response.Headers.Location);
        return response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.AbsolutePath
            : response.Headers.Location.OriginalString;
    }

    private sealed record AccountFixture(string Id, string UserName);
}
