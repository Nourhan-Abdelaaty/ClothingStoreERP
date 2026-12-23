using System.Net;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.IntegrationTests.Layout;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClothingStoreERP.IntegrationTests.Dashboard;

public sealed class DashboardIntegrationTests : IClassFixture<DashboardWebApplicationFactory>
{
    private readonly DashboardWebApplicationFactory _factory;

    public DashboardIntegrationTests(DashboardWebApplicationFactory factory)
    {
        _factory = factory;
        _factory.Dashboard.Reset();
        _factory.DatabaseGuard.Reset();
    }

    [Fact]
    public async Task AdminDashboard_RendersPopulatedMetricsInArabicRtl()
    {
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(BuildPopulatedSummary());
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: false);

        Assert.Contains("lang=\"ar-EG\" dir=\"rtl\"", html);
        Assert.Contains("لوحة التحكم", html);
        Assert.Contains("12,450.00", html);
        Assert.Contains("6,200.00", html);
        Assert.Contains("3,100.00", html);
        Assert.Contains("1,950.00", html);
        Assert.Contains("dash-chart-svg", html);
        Assert.Contains("فودافون كاش", html);
        Assert.Contains("SINV-20261220-ABCD1234", html);
        Assert.Contains("SKU-POLO-BLK-M", html);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        Assert.Contains("href=\"/Sales/Pos\"", html);
        Assert.Contains("href=\"/Inventory?StockState=OutOfStock\"", html);
        Assert.Contains("أصناف برصيد موجب بتكلفة صفرية", html);
        Assert.Contains("هذه الأصناف مسموح بها بتكلفة صفرية (جميع المخازن بما في ذلك الأصناف غير النشطة). قد تسجّل المبيعات تكلفة مبيعات صفرية وربحًا إجماليًا أعلى.", html);
        Assert.Contains($"FromDate={monthStart:yyyy-MM-dd}", html);
        Assert.Contains($"AsOfDate={today:yyyy-MM-dd}", html);
        Assert.DoesNotContain("%E2%80%8F", html);
        Assert.Equal(1, _factory.Dashboard.CallCount);
        Assert.Equal(0, _factory.DatabaseGuard.AttemptCount);
    }

    [Fact]
    public async Task AdminDashboard_RendersPopulatedMetricsInEnglishLtr()
    {
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(BuildPopulatedSummary());
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("lang=\"en-US\" dir=\"ltr\"", html);
        Assert.Contains("Dashboard", html);
        Assert.Contains("Net Sales", html);
        Assert.Contains("Net Purchases", html);
        Assert.Contains("Customer Receivables", html);
        Assert.Contains("Supplier Payables", html);
        Assert.Contains("Needs Attention", html);
        Assert.Contains("Zero-cost stock items", html);
        Assert.Contains("These items are allowed with zero cost (all warehouses, including inactive items). Sales may record zero COGS and higher reported gross profit.", html);
        Assert.Contains("href=\"/Inventory\"", html);
        Assert.Contains("Inventory Health", html);
        Assert.Contains(">320<", html);
        Assert.Contains("Sales Collections", html);
        Assert.Contains("Cash collections", html);
        Assert.Contains("Financial Snapshot (GL)", html);
        Assert.Contains("Recent Activity", html);
        Assert.Contains("Out-of-Stock Items", html);
        Assert.Contains("New Sale (POS)", html);
        Assert.Equal(0, _factory.DatabaseGuard.AttemptCount);
    }

    [Fact]
    public async Task AdminDashboard_RendersCleanEmptyStates()
    {
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(BuildEmptySummary());
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("No approved sales or purchases recorded during this period.", html);
        Assert.Contains("All caught up. No pending actions or alerts.", html);
        Assert.DoesNotContain("Zero-cost stock items", html);
        Assert.DoesNotContain("These items are allowed with zero cost", html);
        Assert.Contains("No active cash, bank, or wallet receipts in this period.", html);
        Assert.Contains("No posted journal entries yet.", html);
        Assert.Contains("Manual GL Only", html);
        Assert.Contains("GL integration inactive for: Sales, Purchasing, Inventory.", html);
        Assert.Contains("No transactions recorded yet.", html);
        Assert.Contains("All active variants currently have stock on hand.", html);
    }

    [Fact]
    public async Task AdminDashboard_ShowsPartialGlBadgeAndInactiveModules()
    {
        var partial = BuildEmptySummary() with
        {
            Financial = new DashboardFinancialSnapshot(true, true, true, false, false, 5000m, 1200m, 300m, 900m)
        };
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(partial);
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("Partial GL", html);
        Assert.Contains("GL integration inactive for: Purchasing, Inventory.", html);
        Assert.Contains("Cash & bank balance (as of", html);
    }

    [Fact]
    public async Task AdminDashboard_RendersGracefulErrorAlertOnFailure()
    {
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Failure("DashboardLoadFailure");
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("Unable to load dashboard figures right now.", html);
    }

    [Fact]
    public async Task AdminDashboard_RendersUnavailableIncomeStatementWithoutZeroRows()
    {
        var summary = BuildPopulatedSummary() with
        {
            Financial = new DashboardFinancialSnapshot(
                HasPostedJournalEntries: true,
                IsCutoverDateSet: true,
                IsSalesIntegrationActive: true,
                IsPurchasingIntegrationActive: true,
                IsInventoryIntegrationActive: true,
                CashAndBankBalance: 18500m,
                GrossProfit: 0m,
                OperatingExpenses: 0m,
                NetIncome: 0m,
                IsIncomeStatementAvailable: false)
        };
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(summary);
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("18,500.00", html);
        Assert.Contains("Income statement figures are currently unavailable.", html);
        Assert.DoesNotContain("Adjusted Gross Profit", html);
    }

    [Fact]
    public async Task AdminDashboard_RendersRealZeroProfitWhenIncomeStatementAvailable()
    {
        var summary = BuildPopulatedSummary() with
        {
            Financial = new DashboardFinancialSnapshot(
                HasPostedJournalEntries: true,
                IsCutoverDateSet: true,
                IsSalesIntegrationActive: true,
                IsPurchasingIntegrationActive: true,
                IsInventoryIntegrationActive: true,
                CashAndBankBalance: 1000m,
                GrossProfit: 0m,
                OperatingExpenses: 0m,
                NetIncome: 0m,
                IsIncomeStatementAvailable: true)
        };
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(summary);
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("Adjusted Gross Profit", html);
        Assert.DoesNotContain("Income statement figures are currently unavailable.", html);
    }

    [Fact]
    public async Task AdminDashboard_RendersSeparatedCashCreditRefundMetricsAndFilteredPaymentLinks()
    {
        var summary = BuildPopulatedSummary() with
        {
            Sales = new DashboardSalesSummary(13000m, 550.40m, 12449.60m, 18, 2, 691.64m, 9350m, 3650m, 11000m, CustomerCreditApplied: 800m, CashRefunds: 250.25m),
            Purchasing = new DashboardPurchasingSummary(6500m, 300.75m, 6199.25m, 4, 1, 5000m, SupplierCreditSettlements: 400m, SupplierRefunds: 125m)
        };
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(summary);
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/?preset=Custom&fromDate=2026-12-05&toDate=2026-12-18", english: true);

        Assert.Contains("Cash collections", html);
        Assert.Contains("11,000.00", html);
        Assert.Contains("Cash refunds (sales returns)", html);
        Assert.Contains("250.25", html);
        Assert.Contains("Net cash movement", html);
        Assert.Contains("10,749.75", html);
        Assert.Contains("Customer credit applied", html);
        Assert.Contains("800.00", html);
        Assert.Contains("Supplier credit settlements", html);
        Assert.Contains("400.00", html);
        Assert.Contains("Supplier refunds received", html);
        Assert.Contains("125.00", html);
        Assert.Contains("href=\"/Sales/Payments?FromDate=2026-12-05&ToDate=2026-12-18&Status=Active\"", html);
        Assert.Contains("href=\"/Purchasing/Payments?FromDate=2026-12-05&ToDate=2026-12-18&Status=Active\"", html);
    }

    [Fact]
    public async Task AdminDashboard_RendersSeparatedCashCreditRefundMetricsInArabicRtl()
    {
        var summary = BuildPopulatedSummary() with
        {
            Sales = new DashboardSalesSummary(13000m, 550.40m, 12449.60m, 18, 2, 691.64m, 9350m, 3650m, 11000m, CustomerCreditApplied: 800m, CashRefunds: 250.25m),
            Purchasing = new DashboardPurchasingSummary(6500m, 300.75m, 6199.25m, 4, 1, 5000m, SupplierCreditSettlements: 400m, SupplierRefunds: 125m)
        };
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(summary);
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/?preset=Custom&fromDate=2026-12-05&toDate=2026-12-18", english: false);

        Assert.Contains("التحصيلات النقدية", html);
        Assert.Contains("مرتجعات نقدية للعملاء", html);
        Assert.Contains("صافي الحركة النقدية", html);
        Assert.Contains("رصيد عملاء مُستخدم", html);
        Assert.Contains("تسويات رصيد موردين", html);
        Assert.Contains("مبالغ مستردة من الموردين", html);
    }

    [Fact]
    public async Task AdminDashboard_FormatsDecimalAmountsAndFractionalUnitsWithoutRounding()
    {
        var summary = BuildPopulatedSummary() with
        {
            Sales = new DashboardSalesSummary(13000.95m, 550.40m, 12450.55m, 18, 2, 691.70m, 9350m, 3650.95m, 11800m),
            Purchasing = new DashboardPurchasingSummary(6500.50m, 300.25m, 6200.25m, 4, 1, 5000m),
            Inventory = new DashboardInventorySummary(48500m, 12.500m, 24, 96, 88, 8, 1)
        };
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(summary);
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("Avg 691.70", html);
        Assert.Contains("Returns: 550.40", html);
        Assert.Contains("Returns: 300.25", html);
        Assert.Contains("12,450.55", html);
        Assert.Contains("6,200.25", html);
        Assert.Contains(">12.5<", html);
    }

    [Fact]
    public void DashboardStylesheet_SetsLtrDirectionOnSvgChart()
    {
        var cssPath = Path.Combine(
            Directory.GetCurrentDirectory(),
            "..", "..", "..", "..", "..",
            "src", "ClothingStoreERP.Web", "wwwroot", "css", "site.css");
        var css = File.ReadAllText(Path.GetFullPath(cssPath));

        var selectorIndex = css.IndexOf(".dash-chart-svg {", StringComparison.Ordinal);
        Assert.True(selectorIndex >= 0, "Could not locate .dash-chart-svg rule in site.css.");
        var blockEnd = css.IndexOf('}', selectorIndex);
        Assert.True(blockEnd > selectorIndex);
        var ruleBody = css[selectorIndex..blockEnd];
        Assert.Contains("direction: ltr;", ruleBody);
    }

    [Fact]
    public async Task AdminDashboard_PassesCustomDateFilterToUseCases()
    {
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(BuildEmptySummary());
        using var client = CreateClient(admin: true);

        var html = await GetHtmlAsync(client, "/?preset=Custom&fromDate=2026-12-05&toDate=2026-12-18", english: true);

        Assert.NotNull(_factory.Dashboard.LastCriteria);
        Assert.Equal(new DateOnly(2026, 12, 5), _factory.Dashboard.LastCriteria.FromDate);
        Assert.Equal(new DateOnly(2026, 12, 18), _factory.Dashboard.LastCriteria.ToDate);
        Assert.Contains("2026-12-05", html);
        Assert.Contains("2026-12-18", html);
    }

    [Fact]
    public async Task NonAdminUser_SeesWelcomeOnlyAndDoesNotCallDashboardUseCases()
    {
        _factory.Dashboard.NextResult = DashboardResult<DashboardSummaryResult>.Success(BuildPopulatedSummary());
        using var client = CreateClient(admin: false);

        var html = await GetHtmlAsync(client, "/", english: true);

        Assert.Contains("Welcome to NourERP", html);
        Assert.DoesNotContain("12,450.00", html);
        Assert.DoesNotContain("Net Sales", html);
        Assert.DoesNotContain("href=\"/Sales/Pos\"", html);
        Assert.Equal(0, _factory.Dashboard.CallCount);
        Assert.Equal(0, _factory.DatabaseGuard.AttemptCount);
    }

    private HttpClient CreateClient(bool admin)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });
        client.DefaultRequestHeaders.Add(LayoutTestAuthHandler.UserHeader, admin ? "admin-user" : "staff-user");
        if (admin)
        {
            client.DefaultRequestHeaders.Add(LayoutTestAuthHandler.RoleHeader, "Admin");
        }

        return client;
    }

    private static async Task<string> GetHtmlAsync(HttpClient client, string path, bool english)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", english
            ? $"{ClothingStoreERP.Web.Localization.LanguageCookie.CookieName}=en-US"
            : $"{ClothingStoreERP.Web.Localization.LanguageCookie.CookieName}=ar-EG");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static DashboardSummaryResult BuildPopulatedSummary()
    {
        var from = new DateOnly(2026, 12, 1);
        var to = new DateOnly(2026, 12, 22);
        return new DashboardSummaryResult(
            from,
            to,
            DashboardDefaults.CurrencyCode,
            new DashboardSalesSummary(13000m, 550m, 12450m, 18, 2, 691.67m, 9350m, 3650m, 11800m),
            new DashboardPurchasingSummary(6500m, 300m, 6200m, 4, 1, 5000m),
            new DashboardBalancesSummary(3100m, 5, 250m, 1950m, 2, 0m),
            new DashboardInventorySummary(48500m, 320m, 24, 96, 88, 8, 1),
            new DashboardPendingActions(2, 1, 0, 1, 1, 8, 1),
            new DashboardTrendSeries(
                DashboardTrendGranularity.Daily,
                [
                    new DashboardTrendBucket(new DateOnly(2026, 12, 19), new DateOnly(2026, 12, 19), 4200m, 2000m),
                    new DashboardTrendBucket(new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 20), 8250m, 4200m)
                ]),
            [
                new DashboardPaymentMethodItem(SalesPaymentMethod.Cash, 6800m, 57.6m),
                new DashboardPaymentMethodItem(SalesPaymentMethod.VodafoneCash, 3000m, 25.4m),
                new DashboardPaymentMethodItem(SalesPaymentMethod.BankTransfer, 2000m, 17.0m)
            ],
            new DashboardFinancialSnapshot(true, true, true, true, true, 18500m, 4900m, 1200m, 3700m),
            [
                new DashboardRecentActivityItem(
                    DashboardRecentActivityType.SalesInvoice,
                    Guid.NewGuid(),
                    "SINV-20261220-ABCD1234",
                    "Sara Ahmed",
                    new DateOnly(2026, 12, 20),
                    new DateTimeOffset(2026, 12, 20, 14, 0, 0, TimeSpan.Zero),
                    1450m,
                    "Approved")
            ],
            [
                new DashboardOutOfStockItem(
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    "Cotton Polo Shirt",
                    "SKU-POLO-BLK-M",
                    "M",
                    "Black",
                    450m)
            ]);
    }

    private static DashboardSummaryResult BuildEmptySummary()
    {
        return new DashboardSummaryResult(
            new DateOnly(2026, 12, 1),
            new DateOnly(2026, 12, 22),
            DashboardDefaults.CurrencyCode,
            new DashboardSalesSummary(0m, 0m, 0m, 0, 0, 0m, 0m, 0m, 0m),
            new DashboardPurchasingSummary(0m, 0m, 0m, 0, 0, 0m),
            new DashboardBalancesSummary(0m, 0, 0m, 0m, 0, 0m),
            new DashboardInventorySummary(0m, 0m, 0, 0, 0, 0, 0),
            new DashboardPendingActions(0, 0, 0, 0, 0, 0, 0),
            new DashboardTrendSeries(DashboardTrendGranularity.Daily, []),
            [],
            new DashboardFinancialSnapshot(false, false, false, false, false, 0m, 0m, 0m, 0m),
            [],
            []);
    }
}

public sealed class FakeDashboardUseCases : IDashboardUseCases
{
    public DashboardResult<DashboardSummaryResult>? NextResult { get; set; }

    public DashboardCriteria? LastCriteria { get; private set; }

    public int CallCount { get; private set; }

    public void Reset()
    {
        NextResult = null;
        LastCriteria = null;
        CallCount = 0;
    }

    public Task<DashboardResult<DashboardSummaryResult>> GetSummaryAsync(
        DashboardCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        LastCriteria = criteria;
        var result = NextResult ?? DashboardResult<DashboardSummaryResult>.Success(
            new DashboardSummaryResult(
                criteria.FromDate,
                criteria.ToDate,
                DashboardDefaults.CurrencyCode,
                new DashboardSalesSummary(0m, 0m, 0m, 0, 0, 0m, 0m, 0m, 0m),
                new DashboardPurchasingSummary(0m, 0m, 0m, 0, 0, 0m),
                new DashboardBalancesSummary(0m, 0, 0m, 0m, 0, 0m),
                new DashboardInventorySummary(0m, 0m, 0, 0, 0, 0, 0),
                new DashboardPendingActions(0, 0, 0, 0, 0, 0, 0),
                new DashboardTrendSeries(DashboardTrendGranularity.Daily, []),
                [],
                new DashboardFinancialSnapshot(false, false, false, false, false, 0m, 0m, 0m, 0m),
                [],
                []));
        return Task.FromResult(result);
    }
}

public sealed class DashboardWebApplicationFactory : WebApplicationFactory<Program>
{
    private const string DeadConnectionString =
        "Server=127.0.0.1,1;Database=Dashboard_NoDatabase;Integrated Security=True;TrustServerCertificate=True";

    public FakeDashboardUseCases Dashboard { get; } = new();
    public DatabaseAccessGuard DatabaseGuard { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = DeadConnectionString
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.RemoveAll<IDashboardUseCases>();
            services.AddSingleton<IDashboardUseCases>(Dashboard);

            var contextDescriptors = services
                .Where(descriptor =>
                    descriptor.ServiceType == typeof(DbContextOptions<ApplicationDbContext>)
                    || (descriptor.ServiceType.IsGenericType
                        && descriptor.ServiceType.GetGenericTypeDefinition().Name == "IDbContextOptionsConfiguration`1"
                        && descriptor.ServiceType.GetGenericArguments().Length == 1
                        && descriptor.ServiceType.GetGenericArguments()[0] == typeof(ApplicationDbContext)))
                .ToList();
            foreach (var descriptor in contextDescriptors)
            {
                services.Remove(descriptor);
            }

            services.AddDbContext<ApplicationDbContext>(options => options
                .UseSqlServer(DeadConnectionString)
                .AddInterceptors(DatabaseGuard.CreateConnectionInterceptor(), DatabaseGuard.CreateCommandInterceptor()));

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = LayoutTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = IdentityConstants.ApplicationScheme;
                options.DefaultForbidScheme = LayoutTestAuthHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, LayoutTestAuthHandler>(LayoutTestAuthHandler.SchemeName, _ => { });
        });
    }
}
