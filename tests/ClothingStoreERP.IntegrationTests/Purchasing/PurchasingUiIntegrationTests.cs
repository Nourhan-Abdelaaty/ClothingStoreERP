using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Purchasing;

[Collection(Pur001SqlTestCollection.Name)]
public sealed class PurchasingUiIntegrationTests
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Pur001WebApplicationFactory _factory;

    public PurchasingUiIntegrationTests(Pur001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Pur001SqlServerFact]
    public async Task PurchasingRoutes_EnforceAdminOnlyAuthorizationAndAntiforgery()
    {
        var (adminUser, nonAdminUser) = await EnsureUsersAsync();

        using (var anonClient = CreateHttpsClient())
        {
            using var response = await anonClient.GetAsync("/Purchasing/Suppliers");
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
        }

        // Non-Admin users cannot sign in via Admin portal login workflow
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

            using var response = await userClient.GetAsync("/Purchasing/Suppliers");
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
        }

        using (var adminClient = CreateHttpsClient())
        {
            await SignInAsync(adminClient, adminUser.UserName!, "StrongPass123!");
            using var post = await adminClient.PostAsync("/Purchasing/CreateSupplier",
                new FormUrlEncodedContent(new Dictionary<string, string> { ["Name"] = "No CSRF" }));
            Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
        }
    }

    [Pur001SqlServerFact]
    public async Task PurchasingUi_RendersArabicRtlAndEnglishLtrAndShowsExactDuplicateSupplierMessage()
    {
        var (adminUser, _) = await EnsureUsersAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var supplierName = $"UiSup {suffix}";

        using var client = CreateHttpsClient();
        await SignInAsync(client, adminUser.UserName!, "StrongPass123!");

        // Create supplier in default Arabic culture (ar-EG, RTL)
        var formPageAr = await client.GetStringAsync("/Purchasing/CreateSupplier");
        Assert.Contains("dir=\"rtl\"", formPageAr, StringComparison.OrdinalIgnoreCase);
        var tokenAr = ExtractToken(formPageAr);

        using (var create = await client.PostAsync("/Purchasing/CreateSupplier",
                   new FormUrlEncodedContent(new Dictionary<string, string>
                   {
                       ["__RequestVerificationToken"] = tokenAr,
                       ["Name"] = supplierName
                   })))
        {
            Assert.Equal(HttpStatusCode.Redirect, create.StatusCode);
        }

        // Attempt duplicate in Arabic => exact approved message
        using (var dupAr = await client.PostAsync("/Purchasing/CreateSupplier",
                   new FormUrlEncodedContent(new Dictionary<string, string>
                   {
                       ["__RequestVerificationToken"] = ExtractToken(await client.GetStringAsync("/Purchasing/CreateSupplier")),
                       ["Name"] = supplierName.ToUpperInvariant()
                   })))
        {
            var body = WebUtility.HtmlDecode(await dupAr.Content.ReadAsStringAsync());
            Assert.Contains("يوجد مورد بهذا الاسم.", body, StringComparison.Ordinal);
        }

        // Switch culture to en-US (LTR) and verify duplicate English message
        await SwitchLanguageAsync(client, "en-US");
        var formPageEn = await client.GetStringAsync("/Purchasing/CreateSupplier");
        Assert.Contains("dir=\"ltr\"", formPageEn, StringComparison.OrdinalIgnoreCase);

        using (var dupEn = await client.PostAsync("/Purchasing/CreateSupplier",
                   new FormUrlEncodedContent(new Dictionary<string, string>
                   {
                       ["__RequestVerificationToken"] = ExtractToken(formPageEn),
                       ["Name"] = $"  {supplierName}  "
                   })))
        {
            var body = WebUtility.HtmlDecode(await dupEn.Content.ReadAsStringAsync());
            Assert.Contains("A supplier with this name already exists.", body, StringComparison.Ordinal);
        }
    }

    private HttpClient CreateHttpsClient()
    {
        return _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });
    }

    private async Task SignInAsync(HttpClient client, string username, string password)
    {
        var loginPage = await client.GetStringAsync("/Account/Login");
        var token = ExtractToken(loginPage);

        using var response = await client.PostAsync("/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["Identifier"] = username,
                ["Password"] = password
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private async Task SwitchLanguageAsync(HttpClient client, string culture)
    {
        var page = await client.GetStringAsync("/Purchasing/Suppliers");
        var token = ExtractToken(page);
        using var response = await client.PostAsync("/Culture/Switch",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token,
                ["culture"] = culture,
                ["returnUrl"] = "/Purchasing/Suppliers"
            }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static string ExtractToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "Could not find antiforgery token in rendered HTML.");
        return match.Groups[1].Value;
    }

    private async Task<(ApplicationUser Admin, ApplicationUser NonAdmin)> EnsureUsersAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await Pur001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
        await db.Database.MigrateAsync();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            await roleManager.CreateAsync(new IdentityRole("Admin"));
        }

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var admin = new ApplicationUser { UserName = $"ui-pur-admin-{suffix}", Email = $"ui-pur-admin-{suffix}@test.local", IsActive = true };
        Assert.True((await userManager.CreateAsync(admin, "StrongPass123!")).Succeeded);
        await userManager.AddToRoleAsync(admin, "Admin");

        var nonAdmin = new ApplicationUser { UserName = $"ui-pur-user-{suffix}", Email = $"ui-pur-user-{suffix}@test.local", IsActive = true };
        Assert.True((await userManager.CreateAsync(nonAdmin, "StrongPass123!")).Succeeded);

        return (admin, nonAdmin);
    }
}
