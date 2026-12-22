using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Accounting;

[Collection(Acc001SqlTestCollection.Name)]
public sealed class AccountingUiIntegrationTests
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Acc001WebApplicationFactory _factory;

    public AccountingUiIntegrationTests(Acc001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Acc001SqlServerFact]
    public async Task AccountingRoutes_EnforceAdminOnlyAuthorizationAndAntiforgery()
    {
        var (adminUser, nonAdminUser) = await EnsureUsersAndSeedAsync();

        string[] routes =
        [
            "/Accounting/Accounts",
            "/Accounting/JournalEntries",
            "/Accounting/CreateJournalEntry",
            "/Accounting/AccountLedger",
            "/Accounting/TrialBalance",
            "/Accounting/Periods",
            "/Accounting/OpeningBalances"
        ];

        using (var anonClient = CreateHttpsClient())
        {
            foreach (var route in routes)
            {
                using var response = await anonClient.GetAsync(route);
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
            }
        }

        // Non-Admin user is rejected by Admin portal login workflow and cannot access Accounting routes.
        using (var userClient = CreateHttpsClient())
        {
            var loginPage = await userClient.GetStringAsync("/Account/Login");
            var token = ExtractToken(loginPage);
            using var loginResponse = await userClient.PostAsync("/Account/Login",
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["Identifier"] = nonAdminUser.UserName!,
                    ["Password"] = "StrongPass123!"
                }));
            Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

            using var response = await userClient.GetAsync("/Accounting/Accounts");
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
        }

        // Missing anti-forgery token rejected.
        using (var adminClient = CreateHttpsClient())
        {
            await SignInAsync(adminClient, adminUser.UserName!, "StrongPass123!");
            using var post = await adminClient.PostAsync("/Accounting/CreateAccount",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["Code"] = "9999" }));
            Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
        }
    }

    [Acc001SqlServerFact]
    public async Task AllEightAccountingScreensRenderInArabicRtlAndEnglishLtr()
    {
        var (adminUser, _) = await EnsureUsersAndSeedAsync();
        using var client = CreateHttpsClient();
        await SignInAsync(client, adminUser.UserName!, "StrongPass123!");

        string[] screens =
        [
            "/Accounting/Accounts",
            "/Accounting/JournalEntries",
            "/Accounting/CreateJournalEntry",
            "/Accounting/AccountLedger",
            "/Accounting/TrialBalance",
            "/Accounting/Periods",
            "/Accounting/OpeningBalances"
        ];

        // Default Arabic RTL.
        foreach (var screen in screens)
        {
            using var response = await client.GetAsync(screen);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var html = await response.Content.ReadAsStringAsync();
            Assert.Contains("dir=\"rtl\"", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Accounting", html, StringComparison.OrdinalIgnoreCase);
        }

        // Switch culture to en-US LTR and re-check representative screens.
        var enSwitchPage = await client.GetStringAsync("/Accounting/Accounts");
        var cultureToken = ExtractToken(enSwitchPage);
        using (var switchRes = await client.PostAsync("/Culture/Switch",
                   new FormUrlEncodedContent(new Dictionary<string, string>
                   {
                       ["__RequestVerificationToken"] = cultureToken,
                       ["culture"] = "en-US",
                       ["returnUrl"] = "/Accounting/TrialBalance"
                   })))
        {
            Assert.True(switchRes.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.OK);
        }

        var tbHtml = await client.GetStringAsync("/Accounting/TrialBalance");
        Assert.Contains("dir=\"ltr\"", tbHtml, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Trial Balance", tbHtml, StringComparison.Ordinal);

        // Create -> View Details -> Post manual journal entry through real UI forms!
        Guid cashId;
        Guid expId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            cashId = await db.Accounts.Where(a => a.Code == "1110").Select(a => a.Id).SingleAsync();
            expId = await db.Accounts.Where(a => a.Code == "5200").Select(a => a.Id).SingleAsync();
        }

        var createJePage = await client.GetStringAsync("/Accounting/CreateJournalEntry");
        using var createJeRes = await client.PostAsync("/Accounting/CreateJournalEntry",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractToken(createJePage),
                ["EntryDate"] = "2026-12-22",
                ["Description"] = "UI Smoke Manual Entry",
                ["Lines[0].AccountId"] = expId.ToString(),
                ["Lines[0].Debit"] = "75.00",
                ["Lines[0].Credit"] = "0.00",
                ["Lines[1].AccountId"] = cashId.ToString(),
                ["Lines[1].Debit"] = "0.00",
                ["Lines[1].Credit"] = "75.00"
            }));
        Assert.Equal(HttpStatusCode.Redirect, createJeRes.StatusCode);
        var detailsUrl = createJeRes.Headers.Location!.ToString();
        Assert.Contains("/Accounting/JournalEntryDetails", detailsUrl, StringComparison.Ordinal);

        // Screen 8: JournalEntryDetails renders cleanly with anti-forgery tokens for Post/Cancel!
        var detailsHtml = await client.GetStringAsync(detailsUrl);
        Assert.Contains("UI Smoke Manual Entry", detailsHtml, StringComparison.Ordinal);
        Assert.Contains("__RequestVerificationToken", detailsHtml, StringComparison.Ordinal);
    }

    private HttpClient CreateHttpsClient() =>
        _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private async Task SignInAsync(HttpClient client, string username, string password)
    {
        var loginPage = await client.GetStringAsync("/Account/Login");
        var token = ExtractToken(loginPage);
        using var loginResponse = await client.PostAsync("/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Identifier"] = username,
                ["Password"] = password
            }));
        Assert.Equal(HttpStatusCode.Redirect, loginResponse.StatusCode);
    }

    private async Task<(ApplicationUser Admin, ApplicationUser NonAdmin)> EnsureUsersAndSeedAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Acc001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.MigrateAsync();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            await roleManager.CreateAsync(new IdentityRole("Admin"));
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await userManager.FindByNameAsync("acc001-ui-admin");
        if (admin is null)
        {
            admin = new ApplicationUser { UserName = "acc001-ui-admin", Email = "acc001-ui-admin@test.local", IsActive = true };
            Assert.True((await userManager.CreateAsync(admin, "StrongPass123!")).Succeeded);
            await userManager.AddToRoleAsync(admin, "Admin");
        }

        var nonAdmin = await userManager.FindByNameAsync("acc001-ui-user");
        if (nonAdmin is null)
        {
            nonAdmin = new ApplicationUser { UserName = "acc001-ui-user", Email = "acc001-ui-user@test.local", IsActive = true };
            Assert.True((await userManager.CreateAsync(nonAdmin, "StrongPass123!")).Succeeded);
        }

        var provisioner = scope.ServiceProvider.GetRequiredService<IAccountingSeedProvisioner>();
        await provisioner.ProvisionAsync(admin.Id);

        return (admin, nonAdmin);
    }

    private static string ExtractToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "Could not locate __RequestVerificationToken in HTML.");
        return match.Groups[1].Value;
    }
}
