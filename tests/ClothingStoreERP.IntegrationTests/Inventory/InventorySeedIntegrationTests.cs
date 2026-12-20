using System.Net;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClothingStoreERP.IntegrationTests.Inventory;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class Inv001SqlTestCollection : ICollectionFixture<Inv001WebApplicationFactory>
{
    public const string Name = "INV-001 isolated SQL tests";
}

[Collection(Inv001SqlTestCollection.Name)]
public sealed class InventorySeedIntegrationTests
{
    private static readonly Regex AntiforgeryTokenPattern = new(
        "<input[^>]*name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly Inv001WebApplicationFactory _factory;

    public InventorySeedIntegrationTests(Inv001WebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Inv001SqlServerFact]
    public async Task MigrationLeavesIdentityAndCatalogIntactAndSeedProvisionsDefaultWarehouseSecurely()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Inv001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

            var pending = await db.Database.GetPendingMigrationsAsync();
            Assert.Empty(pending);

            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
            Assert.Contains("20261128205347_IdentityFoundationInitial", applied);
            Assert.Contains("20261216150732_CatalogFoundation", applied);
            Assert.Contains("20261219223557_InventoryFoundation", applied);

            // Reset warehouses only (safe on empty test DB or after prior run without stock rows).
            var hasDependentData = await db.StockMovements.AnyAsync()
                || await db.StockBalances.AnyAsync()
                || await db.OpeningBalanceBatches.AnyAsync()
                || await db.StocktakeSessions.AnyAsync();
            if (!hasDependentData)
            {
                await db.Warehouses.ExecuteDeleteAsync();
            }
        }

        // Verify security checks on /seed and /seed/warehouse using a dedicated factory
        // so the InitialSetup rate limiter (5 req/min) does not block the provisioning flow below.
        await using (var securityFactory = new Inv001WebApplicationFactory())
        {
            using (var httpClient = securityFactory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("http://localhost")
            }))
            {
                using var httpGet = await httpClient.GetAsync("/seed");
                Assert.Equal(HttpStatusCode.BadRequest, httpGet.StatusCode);

                using var httpPost = await httpClient.PostAsync("/seed/warehouse", new FormUrlEncodedContent([]));
                Assert.Equal(HttpStatusCode.BadRequest, httpPost.StatusCode);
            }

            using var unauthClient = securityFactory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                HandleCookies = true,
                BaseAddress = new Uri("https://localhost")
            });

            using (var unauthorizedGet = await unauthClient.GetAsync("/seed"))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, unauthorizedGet.StatusCode);
            }

            using (var unauthorizedPost = await unauthClient.PostAsync("/seed/warehouse", new FormUrlEncodedContent([])))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, unauthorizedPost.StatusCode);
            }

            using (var badToken = await unauthClient.GetAsync("/seed?token=invalid-token"))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, badToken.StatusCode);
            }

            // Missing antiforgery token on authorized session must return 400 BadRequest.
            using (var secExchange = await unauthClient.GetAsync($"/seed?token={Inv001WebApplicationFactory.SeedAccessToken}"))
            {
                Assert.Equal(HttpStatusCode.Redirect, secExchange.StatusCode);
                Assert.Equal("/seed", secExchange.Headers.Location!.OriginalString);
            }

            using (var missingCsrf = await unauthClient.PostAsync("/seed/warehouse", new FormUrlEncodedContent([])))
            {
                Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
            }

            // Verify the InitialSetup rate limiter (5 req/min) rejects excessive requests with 429.
            HttpStatusCode lastStatus = HttpStatusCode.OK;
            for (var i = 0; i < 6; i++)
            {
                using var probe = await unauthClient.GetAsync("/seed");
                lastStatus = probe.StatusCode;
                if (lastStatus == HttpStatusCode.TooManyRequests)
                {
                    break;
                }
            }

            Assert.Equal(HttpStatusCode.TooManyRequests, lastStatus);
        }

        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = true,
            BaseAddress = new Uri("https://localhost")
        });

        // Token exchange sets session and redirects to /seed.
        using (var exchange = await client.GetAsync($"/seed?token={Inv001WebApplicationFactory.SeedAccessToken}"))
        {
            Assert.Equal(HttpStatusCode.Redirect, exchange.StatusCode);
            Assert.Equal("/seed", exchange.Headers.Location!.OriginalString);
            AssertSecurityHeaders(exchange);
        }

        // Verify GET /seed does not create a warehouse and renders both Admin & Warehouse sections.
        using var seedPage = await client.GetAsync("/seed");
        Assert.Equal(HttpStatusCode.OK, seedPage.StatusCode);
        AssertSecurityHeaders(seedPage);
        var seedHtml = WebUtility.HtmlDecode(await seedPage.Content.ReadAsStringAsync());

        // Read-only inventory query must report DefaultWarehouseMissing when absent.
        bool warehouseExistsInitially;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            warehouseExistsInitially = await db.Warehouses.AsNoTracking().AnyAsync(w => w.IsDefault);
            if (!warehouseExistsInitially)
            {
                Assert.Contains("action=\"/seed/warehouse\"", seedHtml, StringComparison.OrdinalIgnoreCase);

                var inventory = scope.ServiceProvider.GetRequiredService<IInventoryUseCases>();
                var balances = await inventory.SearchBalancesAsync(new StockBalanceSearchCriteria());
                Assert.Equal(InventoryOutcome.Failure, balances.Outcome);
                Assert.Equal("DefaultWarehouseMissing", Assert.Single(balances.Errors!).Code);

                var workflow = scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>();
                Assert.Equal(DefaultWarehouseSetupAvailability.Available, await workflow.CheckAvailabilityAsync());
            }
            else
            {
                // When already provisioned, the /seed page must still render the Warehouse status section.
                Assert.Contains("المخزن الافتراضي للمخزون", seedHtml);
            }
        }

        if (!warehouseExistsInitially)
        {
            var token = ExtractAntiforgeryToken(seedHtml);

            // First POST /seed/warehouse provisions (or returns exists if already provisioned).
            using (var provisionResponse = await client.PostAsync("/seed/warehouse", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            })))
            {
                Assert.Equal(HttpStatusCode.OK, provisionResponse.StatusCode);
                AssertSecurityHeaders(provisionResponse);
            }

            // Repeated POST /seed/warehouse is idempotent (NoOp).
            using (var repeatResponse = await client.PostAsync("/seed/warehouse", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token
            })))
            {
                Assert.Equal(HttpStatusCode.OK, repeatResponse.StatusCode);
            }
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var defaultWarehouses = await db.Warehouses.AsNoTracking().Where(w => w.IsDefault).ToListAsync();
            var warehouse = Assert.Single(defaultWarehouses);
            Assert.Equal("MAIN", warehouse.Code);
            Assert.Equal("Main Warehouse", warehouse.Name);
            Assert.True(warehouse.IsActive);

            var workflow = scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>();
            Assert.Equal(DefaultWarehouseSetupAvailability.Exists, await workflow.CheckAvailabilityAsync());
        }
    }

    [Inv001SqlServerFact]
    public async Task ConcurrentDefaultWarehouseProvisioningCreatesExactlyOneWarehouse()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await Inv001SqlServerFactAttribute.AssertConnectedToDedicatedTestDatabaseAsync(db);

            // Only clear Warehouses when there are no dependent rows.
            var hasDependentData = await db.StockMovements.AnyAsync()
                || await db.StockBalances.AnyAsync()
                || await db.OpeningBalanceBatches.AnyAsync()
                || await db.StocktakeSessions.AnyAsync();
            if (!hasDependentData)
            {
                await db.Warehouses.ExecuteDeleteAsync();
            }
        }

        var tasks = Enumerable.Range(0, 6).Select(async _ =>
        {
            using var scope = _factory.Services.CreateScope();
            var workflow = scope.ServiceProvider.GetRequiredService<IDefaultWarehouseSetupWorkflow>();
            return await workflow.ProvisionAsync();
        }).ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.Contains(
            r.Outcome,
            new[] { DefaultWarehouseProvisioningOutcome.Created, DefaultWarehouseProvisioningOutcome.NoOp }));
        Assert.True(results.Count(r => r.Outcome == DefaultWarehouseProvisioningOutcome.Created) <= 1);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var count = await db.Warehouses.AsNoTracking().CountAsync(w => w.IsDefault && w.IsActive);
            Assert.Equal(1, count);
        }
    }

    private static string ExtractAntiforgeryToken(string html)
    {
        var match = AntiforgeryTokenPattern.Match(html);
        Assert.True(match.Success, "Expected antiforgery token input on /seed page.");
        return match.Groups[1].Value;
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.Equal("no-store, no-cache", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.True(response.Headers.Contains("Content-Security-Policy"));
    }
}
