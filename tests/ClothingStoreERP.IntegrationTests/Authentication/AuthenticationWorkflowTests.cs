using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.IntegrationTests.Authentication;

[Collection(Auth003SqlTestCollection.Name)]
public sealed class AuthenticationWorkflowTests
{
    private const string ValidPassword = "Valid-Pass1234";
    private const string GenericFailureText = "Unable to sign in with those details.";

    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Auth003WebApplicationFactory _factory;

    public AuthenticationWorkflowTests(Auth003WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Auth003SqlServerFact]
    public async Task ActiveAdminCanSignInByUsernameOrEmailWithNonPersistentCookie()
    {
        var account = await CreateAccountAsync(isAdmin: true, isActive: true);
        try
        {
            using var usernameClient = CreateClient();
            var usernameToken = await GetAntiforgeryTokenAsync(usernameClient);
            using var usernameResponse = await PostLoginAsync(
                usernameClient,
                usernameToken,
                account.UserName,
                ValidPassword);

            Assert.Equal(HttpStatusCode.Redirect, usernameResponse.StatusCode);
            AssertHomeRedirect(usernameResponse);
            AssertApplicationSessionCookie(usernameResponse);

            using var emailClient = CreateClient();
            var emailToken = await GetAntiforgeryTokenAsync(emailClient);
            using var emailResponse = await PostLoginAsync(
                emailClient,
                emailToken,
                account.Email,
                ValidPassword);

            Assert.Equal(HttpStatusCode.Redirect, emailResponse.StatusCode);
            AssertHomeRedirect(emailResponse);
            AssertApplicationSessionCookie(emailResponse);
        }
        finally
        {
            await DeleteAccountsAsync([account]);
        }
    }

    [Auth003SqlServerFact]
    public async Task CorrectPasswordForNonAdminIsGenericAndIssuesNoCookieOrFailureCount()
    {
        var account = await CreateAccountAsync(isAdmin: false, isActive: true);
        try
        {
            using var client = CreateClient();
            var token = await GetAntiforgeryTokenAsync(client);
            using var response = await PostLoginAsync(client, token, account.UserName, ValidPassword);
            var html = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(GenericFailureText, html);
            Assert.Contains("role=\"alert\"", html);
            AssertNoApplicationSessionCookie(response);
            Assert.Equal(0, await GetAccessFailedCountAsync(account.Id));
        }
        finally
        {
            await DeleteAccountsAsync([account]);
        }
    }

    [Auth003SqlServerFact]
    public async Task InactiveAdminIsRejectedWithoutAuthenticatedCookie()
    {
        var account = await CreateAccountAsync(isAdmin: true, isActive: false);
        try
        {
            using var client = CreateClient();
            var token = await GetAntiforgeryTokenAsync(client);
            using var response = await PostLoginAsync(client, token, account.UserName, ValidPassword);
            var html = await response.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(GenericFailureText, html);
            AssertNoApplicationSessionCookie(response);
        }
        finally
        {
            await DeleteAccountsAsync([account]);
        }
    }

    [Auth003SqlServerFact]
    public async Task IncorrectPasswordsUseIdentityFailureTrackingAndConfiguredLockout()
    {
        var account = await CreateAccountAsync(isAdmin: true, isActive: true);
        try
        {
            using var client = CreateClient();
            var token = await GetAntiforgeryTokenAsync(client);

            for (var attempt = 0; attempt < 5; attempt++)
            {
                using var response = await PostLoginAsync(client, token, account.UserName, "Wrong-Pass1234");
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                AssertNoApplicationSessionCookie(response);
            }

            using var scope = _factory.Services.CreateScope();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await userManager.FindByIdAsync(account.Id);
            Assert.NotNull(user);
            Assert.Equal(5, await userManager.GetAccessFailedCountAsync(user));
            Assert.True(await userManager.IsLockedOutAsync(user));

            var lockoutOptions = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout;
            Assert.Equal(5, lockoutOptions.MaxFailedAccessAttempts);
            Assert.Equal(TimeSpan.FromMinutes(15), lockoutOptions.DefaultLockoutTimeSpan);
        }
        finally
        {
            await DeleteAccountsAsync([account]);
        }
    }

    [Auth003SqlServerFact]
    public async Task LoginFailuresRemainGenericAcrossAccountAndEligibilityStates()
    {
        var accounts = new List<AccountFixture>();
        try
        {
            var inactiveAdmin = await CreateAccountAsync(isAdmin: true, isActive: false);
            accounts.Add(inactiveAdmin);
            var nonAdmin = await CreateAccountAsync(isAdmin: false, isActive: true);
            accounts.Add(nonAdmin);
            var wrongPasswordAdmin = await CreateAccountAsync(isAdmin: true, isActive: true);
            accounts.Add(wrongPasswordAdmin);

            using var client = CreateClient();
            var token = await GetAntiforgeryTokenAsync(client);
            var failures = new List<string>();
            failures.Add(await PostFailureAsync(client, token, "unknown-auth003-account", ValidPassword));
            failures.Add(await PostFailureAsync(client, token, wrongPasswordAdmin.UserName, "Wrong-Pass1234"));
            failures.Add(await PostFailureAsync(client, token, inactiveAdmin.UserName, ValidPassword));
            failures.Add(await PostFailureAsync(client, token, nonAdmin.UserName, ValidPassword));

            Assert.All(failures, html => Assert.Contains(GenericFailureText, html));
            Assert.All(failures, html => Assert.Contains("role=\"alert\"", html));
            Assert.DoesNotContain("inactive", string.Join(' ', failures), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("locked", string.Join(' ', failures), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Admin role", string.Join(' ', failures), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, await GetAccessFailedCountAsync(nonAdmin.Id));
        }
        finally
        {
            await DeleteAccountsAsync(accounts);
        }
    }

    [Auth003SqlServerFact]
    public async Task AnonymousChallengeAndAdminOnlyResourceAuthorizationRemainIndependent()
    {
        var accounts = new List<AccountFixture>();
        try
        {
            var admin = await CreateAccountAsync(isAdmin: true, isActive: true);
            accounts.Add(admin);
            var nonAdmin = await CreateAccountAsync(isAdmin: false, isActive: true);
            accounts.Add(nonAdmin);

            using var anonymousClient = CreateClient();
            using var anonymousResponse = await anonymousClient.GetAsync("/__auth003-tests/admin");
            Assert.Equal(HttpStatusCode.Redirect, anonymousResponse.StatusCode);
            AssertLoginRedirect(anonymousResponse);

            using var adminClient = CreateClient();
            var token = await GetAntiforgeryTokenAsync(adminClient);
            using var loginResponse = await PostLoginAsync(adminClient, token, admin.UserName, ValidPassword);
            Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
            using var authorizedResponse = await adminClient.GetAsync("/__auth003-tests/admin");
            Assert.Equal(HttpStatusCode.OK, authorizedResponse.StatusCode);

            using var unauthorizedClient = CreateClient();
            using var testSignIn = await unauthorizedClient.PostAsync(
                $"/__auth003-tests/issue-non-admin-session/{Uri.EscapeDataString(nonAdmin.Id)}",
                new FormUrlEncodedContent([]));
            Assert.Equal(HttpStatusCode.NoContent, testSignIn.StatusCode);

            using var forbiddenResponse = await unauthorizedClient.GetAsync("/__auth003-tests/admin");
            var forbiddenHtml = await forbiddenResponse.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);
            Assert.Contains("تم رفض الوصول", System.Net.WebUtility.HtmlDecode(forbiddenHtml));
            Assert.NotEqual(HttpStatusCode.OK, forbiddenResponse.StatusCode);
            Assert.NotEqual(HttpStatusCode.Redirect, forbiddenResponse.StatusCode);
            Assert.Null(forbiddenResponse.Headers.Location);
        }
        finally
        {
            await DeleteAccountsAsync(accounts);
        }
    }

    private HttpClient CreateClient()
        => _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    private async Task<AccountFixture> CreateAccountAsync(bool isAdmin, bool isActive)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        if (isAdmin && await roleManager.FindByNameAsync("Admin") is null)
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
            IsActive = isActive,
            LockoutEnabled = true
        };
        var createResult = await userManager.CreateAsync(user, ValidPassword);
        if (!createResult.Succeeded)
        {
            throw new InvalidOperationException("The isolated AUTH-003 test database could not create a test account.");
        }

        if (isAdmin)
        {
            var roleResult = await userManager.AddToRoleAsync(user, "Admin");
            if (!roleResult.Succeeded)
            {
                await userManager.DeleteAsync(user);
                throw new InvalidOperationException("The isolated AUTH-003 test database could not assign the Admin test role.");
            }
        }

        return new AccountFixture(user.Id, user.UserName!, user.Email!);
    }

    private async Task DeleteAccountsAsync(IReadOnlyCollection<AccountFixture> accounts)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var account in accounts)
        {
            var user = await userManager.FindByIdAsync(account.Id);
            if (user is not null)
            {
                var result = await userManager.DeleteAsync(user);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException("The isolated AUTH-003 test database could not remove a test account.");
                }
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

    private async Task<int> GetAccessFailedCountAsync(string userId)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByIdAsync(userId);
        Assert.NotNull(user);
        return await userManager.GetAccessFailedCountAsync(user);
    }

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/Account/Login");
        var html = await response.Content.ReadAsStringAsync();
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "The Login form must contain the MVC antiforgery token.");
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

    private async Task<string> PostFailureAsync(
        HttpClient client,
        string token,
        string identifier,
        string password)
    {
        using var response = await PostLoginAsync(client, token, identifier, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertNoApplicationSessionCookie(response);
        return await response.Content.ReadAsStringAsync();
    }

    private void AssertApplicationSessionCookie(HttpResponseMessage response)
    {
        var cookieName = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme)
            .Cookie.Name!;
        Assert.True(response.Headers.TryGetValues("Set-Cookie", out var setCookies));
        var cookie = Assert.Single(setCookies!, value => value.StartsWith(cookieName + "=", StringComparison.Ordinal));
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("max-age=", cookie, StringComparison.OrdinalIgnoreCase);
    }

    private void AssertNoApplicationSessionCookie(HttpResponseMessage response)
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

    private static void AssertHomeRedirect(HttpResponseMessage response)
    {
        Assert.NotNull(response.Headers.Location);
        var path = response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.AbsolutePath
            : response.Headers.Location.OriginalString;
        Assert.True(path is "/" or "/Home/Index", $"Expected Home/Index redirect, got '{path}'.");
    }

    private static void AssertLoginRedirect(HttpResponseMessage response)
    {
        Assert.NotNull(response.Headers.Location);
        var path = response.Headers.Location!.IsAbsoluteUri
            ? response.Headers.Location.AbsolutePath
            : response.Headers.Location.OriginalString;
        Assert.StartsWith("/Account/Login", path, StringComparison.Ordinal);
    }

    private sealed record AccountFixture(string Id, string UserName, string Email);
}
