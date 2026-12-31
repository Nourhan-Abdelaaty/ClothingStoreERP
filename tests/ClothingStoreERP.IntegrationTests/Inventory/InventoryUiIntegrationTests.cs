using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Inventory;

[Collection(Inv001SqlTestCollection.Name)]
public sealed class InventoryUiIntegrationTests
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Inv001WebApplicationFactory _factory;

    public InventoryUiIntegrationTests(Inv001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Inv001SqlServerFact]
    public async Task InventoryRoutesEnforceAdminOnlyAuthorizationAndAntiforgery()
    {
        var (adminId, nonAdminId) = await EnsureUsersAsync();

        // Anonymous -> 302 to /Account/Login
        using (var anonClient = CreateHttpsClient())
        {
            using var response = await anonClient.GetAsync("/Inventory");
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/Account/Login", response.Headers.Location!.AbsolutePath);
        }

        // Non-Admin -> 403 Forbidden
        using (var userClient = CreateHttpsClient())
        {
            await SignInAsync(userClient, nonAdminId);
            using var response = await userClient.GetAsync("/Inventory");
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }

        // Admin POST without antiforgery token -> 400 BadRequest
        using (var adminClient = CreateHttpsClient())
        {
            await SignInAsync(adminClient, adminId);
            using var post = await adminClient.PostAsync("/Inventory/Adjust", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["ProductVariantId"] = Guid.NewGuid().ToString(),
                ["Direction"] = "Increase",
                ["Quantity"] = "1",
                ["Reason"] = "No CSRF token"
            }));
            Assert.Equal(HttpStatusCode.BadRequest, post.StatusCode);
        }
    }

    [Inv001SqlServerFact]
    public async Task IndexShowsDefaultWarehouseMissingWithoutSideEffectsAndPagesAt25ActiveSkus()
    {
        var (adminId, _) = await EnsureUsersAsync();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Inv001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

            // Seed 27 active SKUs only if fewer than 26 exist, so paging (page size 25) is guaranteed.
            var activeCount = await db.ProductVariants.CountAsync(v => v.IsActive && v.Product!.IsActive);
            if (activeCount < 27)
            {
                var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
                var suffix = Guid.NewGuid().ToString("N")[..8];
                var cat = await catalog.CreateCategoryAsync($"UiCat-{suffix}");
                Assert.Equal(CatalogOutcome.Succeeded, cat.Outcome);
                var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
                var variants = Enumerable.Range(1, 27 - activeCount)
                    .Select(i => new CreateVariantInput($"UIPG-{suffix}-{i:D2}", 50m, null, "M", "White", BaseUnitId: baseUnitId))
                    .ToList();
                var prod = await catalog.CreateProductAsync(new CreateProductInput($"UiPageProd-{suffix}", cat.Value, null, null, variants));
                Assert.Equal(CatalogOutcome.Succeeded, prod.Outcome);
            }

            // Ensure warehouse exists check: only test missing banner when no dependent rows block cleanup.
            var hasDependentData = await db.StockMovements.AnyAsync()
                || await db.StockBalances.AnyAsync()
                || await db.OpeningBalanceBatches.AnyAsync()
                || await db.StocktakeSessions.AnyAsync();
            if (!hasDependentData)
            {
                await db.Warehouses.ExecuteDeleteAsync();

                using var clientNoWh = CreateHttpsClient();
                await SignInAsync(clientNoWh, adminId);
                using var missingResp = await clientNoWh.GetAsync("/Inventory");
                Assert.Equal(HttpStatusCode.OK, missingResp.StatusCode);
                Assert.False(await db.Warehouses.AnyAsync(w => w.IsDefault));
                var missingHtml = WebUtility.HtmlDecode(await missingResp.Content.ReadAsStringAsync());
                Assert.Contains("/seed", missingHtml, StringComparison.OrdinalIgnoreCase);
            }

            var workflow = scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>();
            await workflow.ProvisionAsync();
        }

        using var adminClient = CreateHttpsClient();
        await SignInAsync(adminClient, adminId);
        adminClient.DefaultRequestHeaders.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");

        using var page1 = await adminClient.GetAsync("/Inventory");
        Assert.Equal(HttpStatusCode.OK, page1.StatusCode);
        var html = WebUtility.HtmlDecode(await page1.Content.ReadAsStringAsync());
        Assert.Contains("Stock Balances", html);
        Assert.Contains("PageNumber=2", html, StringComparison.OrdinalIgnoreCase);
    }

    [Inv001SqlServerFact]
    public async Task EndToEndInventoryWorkflowsAndLocalizedErrorsWorkInArabicAndEnglish()
    {
        var (adminId, _) = await EnsureUsersAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid productId;
        Guid variantId;
        string sku = $"UI-SKU-{suffix}";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Inv001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);
            await scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>().ProvisionAsync();

            var catalog = scope.ServiceProvider.GetRequiredService<ICatalogUseCases>();
            var cat = await catalog.CreateCategoryAsync($"UiFlowCat-{suffix}");
            Assert.Equal(CatalogOutcome.Succeeded, cat.Outcome);
            var baseUnitId = await ClothingStoreERP.IntegrationTests.Catalog.CatalogTestBaseUnit.EnsureActiveUnitIdAsync(catalog);
            var prod = await catalog.CreateProductAsync(new CreateProductInput(
                $"UiFlowProd-{suffix}",
                cat.Value,
                "UI integration",
                null,
                [new CreateVariantInput(sku, 120m, null, "L", "Navy", BaseUnitId: baseUnitId)]));
            Assert.Equal(CatalogOutcome.Succeeded, prod.Outcome);
            productId = prod.Value;

            variantId = await db.ProductVariants.AsNoTracking()
                .Where(v => EF.Property<Guid>(v, "ProductId") == productId && v.Sku == sku)
                .Select(v => v.Id)
                .SingleAsync();
        }

        using var client = CreateHttpsClient();
        await SignInAsync(client, adminId);

        // 1. Opening Balance batch via MVC form (also verify rendered __Invariant markers for ar-EG decimals).
        using (var obGet = await client.GetAsync("/Inventory/CreateOpeningBalance"))
        {
            Assert.Equal(HttpStatusCode.OK, obGet.StatusCode);
            var obHtml = WebUtility.HtmlDecode(await obGet.Content.ReadAsStringAsync());
            Assert.Contains("<input type=\"hidden\" name=\"__Invariant\" value=\"Lines[0].Quantity\" />", obHtml);
            Assert.Contains("<input type=\"hidden\" name=\"__Invariant\" value=\"Lines[__index__].Quantity\" />", obHtml);
        }

        var obToken = await GetAntiforgeryTokenAsync(client, "/Inventory/CreateOpeningBalance");
        using (var obPost = await client.PostAsync("/Inventory/CreateOpeningBalance", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = obToken,
            ["Notes"] = $"UI OB {suffix}",
            ["Lines[0].ProductVariantId"] = variantId.ToString(),
            ["Lines[0].Quantity"] = "10.500",
            ["__Invariant"] = "Lines[0].Quantity"
        })))
        {
            var obBody = obPost.StatusCode == HttpStatusCode.Redirect ? string.Empty : WebUtility.HtmlDecode(await obPost.Content.ReadAsStringAsync());
            var mainIdx = obBody.IndexOf("<main", StringComparison.OrdinalIgnoreCase);
            var snippet = mainIdx >= 0 ? obBody[mainIdx..Math.Min(obBody.Length, mainIdx + 2000)] : (obBody.Length > 2000 ? obBody[..2000] : obBody);
            Assert.True(obPost.StatusCode == HttpStatusCode.Redirect, $"Expected Redirect but got {obPost.StatusCode}. Body snippet: {snippet}");
            Assert.Contains("/Inventory/OpeningBalanceDetails", obPost.Headers.Location!.OriginalString, StringComparison.OrdinalIgnoreCase);
        }

        // 2. Manual Adjustment exceeding available stock in ar-EG (default RTL).
        var adjTokenAr = await GetAntiforgeryTokenAsync(client, $"/Inventory/Adjust?variantId={variantId}");
        using (var badAdjAr = await client.PostAsync("/Inventory/Adjust", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = adjTokenAr,
            ["ProductVariantId"] = variantId.ToString(),
            ["Direction"] = nameof(StockMovementDirection.Decrease),
            ["Quantity"] = "25.000",
            ["__Invariant"] = "Quantity",
            ["Reason"] = "Excess decrease AR"
        })))
        {
            Assert.Equal(HttpStatusCode.OK, badAdjAr.StatusCode);
            var arHtml = WebUtility.HtmlDecode(await badAdjAr.Content.ReadAsStringAsync());
            Assert.Contains("<html lang=\"ar-EG\" dir=\"rtl\">", arHtml, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(sku, arHtml);
            Assert.Contains("10.5", arHtml);
        }

        // 3. Same error in en-US (LTR).
        using (var enRequest = new HttpRequestMessage(HttpMethod.Get, $"/Inventory/Adjust?variantId={variantId}"))
        {
            enRequest.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
            using var enGet = await client.SendAsync(enRequest);
            var enFormHtml = WebUtility.HtmlDecode(await enGet.Content.ReadAsStringAsync());
            Assert.Contains("<html lang=\"en-US\" dir=\"ltr\">", enFormHtml, StringComparison.OrdinalIgnoreCase);
            var adjTokenEn = ExtractAntiforgeryToken(enFormHtml);

            using var badAdjEnPost = new HttpRequestMessage(HttpMethod.Post, "/Inventory/Adjust")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = adjTokenEn,
                    ["ProductVariantId"] = variantId.ToString(),
                    ["Direction"] = nameof(StockMovementDirection.Decrease),
                    ["Quantity"] = "25.000",
                    ["__Invariant"] = "Quantity",
                    ["Reason"] = "Excess decrease EN"
                })
            };
            badAdjEnPost.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
            using var badAdjEn = await client.SendAsync(badAdjEnPost);
            Assert.Equal(HttpStatusCode.OK, badAdjEn.StatusCode);
            var enHtml = WebUtility.HtmlDecode(await badAdjEn.Content.ReadAsStringAsync());
            Assert.Contains("Insufficient stock", enHtml, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(sku, enHtml);
        }

        // 4. Ledger shows the opening balance movement.
        using (var ledger = await client.GetAsync($"/Inventory/Movements?productVariantId={variantId}"))
        {
            Assert.Equal(HttpStatusCode.OK, ledger.StatusCode);
            var ledgerHtml = WebUtility.HtmlDecode(await ledger.Content.ReadAsStringAsync());
            Assert.Contains(sku, ledgerHtml);
        }

        // 5. Stocktake drift error rendered via MVC UI.
        Guid sessionId;
        using (var scope = _factory.Services.CreateScope())
        {
            var inv = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
            var draft = await inv.CreateStocktakeDraftAsync(
                new CreateStocktakeInput(StocktakeScopeType.Subset, ProductIds: [productId]),
                adminId);
            Assert.Equal(InventoryOutcome.Succeeded, draft.Outcome);
            sessionId = draft.Value;

            Assert.Equal(InventoryOutcome.Succeeded, (await inv.SaveStocktakeCountsAsync(
                new SaveStocktakeCountsInput(sessionId, [new StocktakeCountLineInput(variantId, 11.000m)]))).Outcome);

            // Drift balance 10.500 -> 9.500.
            Assert.Equal(InventoryOutcome.Succeeded, (await inv.PostManualAdjustmentAsync(
                new ManualAdjustmentInput(variantId, StockMovementDirection.Decrease, 1.000m, "Cause drift"), adminId)).Outcome);
        }

        using var stGet = await client.GetAsync($"/Inventory/StocktakeDetails?id={sessionId}");
        Assert.Equal(HttpStatusCode.OK, stGet.StatusCode);
        var stHtml = WebUtility.HtmlDecode(await stGet.Content.ReadAsStringAsync());
        Assert.Contains("<input type=\"hidden\" name=\"__Invariant\" value=\"Lines[0].PhysicalQuantity\" />", stHtml);
        var stToken = ExtractAntiforgeryToken(stHtml);
        using (var postDrift = await client.PostAsync("/Inventory/PostStocktake", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = stToken,
            ["sessionId"] = sessionId.ToString()
        })))
        {
            Assert.Equal(HttpStatusCode.OK, postDrift.StatusCode);
            var driftHtml = WebUtility.HtmlDecode(await postDrift.Content.ReadAsStringAsync());
            Assert.Contains(sku, driftHtml);
            Assert.Contains("9.5", driftHtml);
        }
    }

    private HttpClient CreateHttpsClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("https://localhost")
    });

    private static async Task SignInAsync(HttpClient client, string userId)
    {
        using var response = await client.PostAsync($"__inv001-tests/issue-session/{userId}", content: null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<(string AdminId, string NonAdminId)> EnsureUsersAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!await roleManager.RoleExistsAsync("Admin"))
        {
            var roleRes = await roleManager.CreateAsync(new IdentityRole("Admin"));
            Assert.True(roleRes.Succeeded);
        }

        var admin = await userManager.FindByNameAsync("inv001_admin");
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = "inv001_admin",
                Email = "inv001_admin@example.test",
                IsActive = true
            };
            Assert.True((await userManager.CreateAsync(admin, "InvAdmin!123456")).Succeeded);
            Assert.True((await userManager.AddToRoleAsync(admin, "Admin")).Succeeded);
        }

        var nonAdmin = await userManager.FindByNameAsync("inv001_user");
        if (nonAdmin is null)
        {
            nonAdmin = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = "inv001_user",
                Email = "inv001_user@example.test",
                IsActive = true
            };
            Assert.True((await userManager.CreateAsync(nonAdmin, "InvUser!123456")).Succeeded);
        }

        return (admin.Id, nonAdmin.Id);
    }

    private static async Task<string> GetAntiforgeryTokenAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        return ExtractAntiforgeryToken(html);
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "Expected antiforgery token input in HTML response.");
        return match.Groups[1].Value;
    }
}
