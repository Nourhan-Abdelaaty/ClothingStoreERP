using System.Data.Common;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Catalog;
using ClothingStoreERP.Application.Dashboard;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.IntegrationTests.Catalog;
using ClothingStoreERP.IntegrationTests.Dashboard;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.IntegrationTests.Layout;

public sealed class ApplicationLayoutIntegrationTests : IClassFixture<ApplicationLayoutWebApplicationFactory>
{
    private readonly ApplicationLayoutWebApplicationFactory _factory;

    public ApplicationLayoutIntegrationTests(ApplicationLayoutWebApplicationFactory factory)
    {
        _factory = factory;
        _factory.Catalog.Reset();
        _factory.DatabaseGuard.Reset();
    }

    [Fact]
    public async Task AnonymousNormalShellShowsLoginAndNoSidebar()
    {
        using var client = CreateClient(authenticated: false);

        var (status, html) = await GetHtmlAsync(client, "/Home/Privacy");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("lang=\"ar-EG\" dir=\"rtl\"", html);
        Assert.Contains("class=\"app-header\"", html);
        Assert.Contains("href=\"/Account/Login\"", html);
        Assert.Contains("aria-label=\"التنقل الرئيسي\"", html);
        Assert.Contains("class=\"app-skip-link\"", html);
        Assert.Contains("href=\"#main-content\"", html);
        Assert.Contains("id=\"main-content\" tabindex=\"-1\"", html);
        Assert.DoesNotContain("id=\"app-sidebar\"", html);
        Assert.DoesNotContain("href=\"/Catalog\"", html);
        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task NonAdminUserSeesHomeOnlyAndNoCatalogGroup()
    {
        using var client = CreateClient(admin: false);

        var (status, html) = await GetHtmlAsync(client, "/");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("id=\"app-sidebar\"", html);
        Assert.Contains("href=\"/\"", html);
        Assert.Contains("aria-label=\"التنقل الرئيسي\"", html);
        Assert.Contains("action=\"/Account/Logout\"", html);
        AssertActiveLink(html, "/", expectedActive: true);
        Assert.DoesNotContain("href=\"/Catalog\"", html);
        Assert.DoesNotContain("href=\"/Catalog/Categories\"", html);
        Assert.DoesNotContain("href=\"/Catalog/Brands\"", html);
        Assert.DoesNotContain("كتالوج المنتجات", html);
        Assert.DoesNotContain("data-nav-module=", html);
        Assert.DoesNotContain("data-search-ar=\"دليل الحسابات\"", html);
        Assert.DoesNotContain("data-search-en=\"Point of Sale\"", html);
        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task AdminSeesFullNavigationAndAccessibleShellMarkup()
    {
        using var client = CreateClient();

        var (status, html) = await GetHtmlAsync(client, "/");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("class=\"app-header\"", html);
        Assert.Contains("class=\"offcanvas-lg offcanvas-start app-sidebar\"", html);
        Assert.Contains("id=\"app-sidebar\"", html);
        Assert.Contains("aria-label=\"التنقل الرئيسي\"", html);
        Assert.Contains("aria-label=\"إغلاق التنقل\"", html);
        Assert.Contains("data-bs-dismiss=\"offcanvas\"", html);
        Assert.Contains("data-bs-toggle=\"offcanvas\"", html);
        Assert.Contains("data-bs-target=\"#app-sidebar\"", html);
        Assert.Contains("aria-controls=\"app-sidebar\"", html);
        Assert.Contains("aria-expanded=\"false\"", html);
        Assert.Contains("href=\"/Catalog\"", html);
        Assert.Contains("href=\"/Catalog/Categories\"", html);
        Assert.Contains("href=\"/Catalog/Brands\"", html);
        Assert.Contains(">المنتجات</a>", html);
        Assert.Contains(">الفئات</a>", html);
        Assert.Contains(">العلامات التجارية</a>", html);
        Assert.Contains("id=\"app-sidebar-search\"", html);
        Assert.Contains("role=\"combobox\"", html);
        Assert.Contains("aria-controls=\"app-sidebar-search-results\"", html);
        Assert.Contains("data-sidebar-search-clear", html);
        Assert.Contains("data-sidebar-search-status", html);
        Assert.Contains("لم يتم العثور على شاشات مطابقة", html);
        Assert.Contains("action=\"/Culture/Switch\"", html);
        Assert.Contains("action=\"/Account/Logout\"", html);
        Assert.Contains("href=\"#main-content\"", html);
        Assert.Contains("data-skip-link", html);
        Assert.Contains("id=\"main-content\" tabindex=\"-1\"", html);
        Assert.Contains("class=\"app-skip-link\"", html);
        AssertActiveLink(html, "/", expectedActive: true);
        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task NavigationHasNoLinksToExcludedOrUnimplementedPages()
    {
        using var client = CreateClient();

        var (status, html) = await GetHtmlAsync(client, "/");

        Assert.Equal(HttpStatusCode.OK, status);
        foreach (var href in new[]
                 {
                     "/Home/Privacy", "/seed", "/Home/Error", "/Account/AccessDenied",
                     "/Suppliers", "/POS", "/Reports", "/Purchasing"
                 })
        {
            Assert.DoesNotContain($"href=\"{href}\"", html);
        }

        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task ActiveStateMatchesHomeAndEveryCatalogPage()
    {
        using var client = CreateClient();
        var productId = Guid.NewGuid();
        _factory.Catalog.Products.Add(new CatalogProductResult(
            productId, "Polo", null, Guid.NewGuid(), "Clothing", null, null, true,
            [new CatalogVariantResult(Guid.NewGuid(), "SKU-1", 100m, null, null, null, true)]));

        var (homeStatus, homeHtml) = await GetHtmlAsync(client, "/");
        Assert.Equal(HttpStatusCode.OK, homeStatus);
        AssertActiveLink(homeHtml, "/", expectedActive: true);
        AssertActiveLink(homeHtml, "/Catalog", expectedActive: false);
        AssertSinglePageMarker(homeHtml);

        var (createStatus, createHtml) = await GetHtmlAsync(client, "/Catalog/CreateProduct");
        Assert.Equal(HttpStatusCode.OK, createStatus);
        AssertActiveLink(createHtml, "/Catalog", expectedActive: true);
        AssertActiveLink(createHtml, "/", expectedActive: false);
        AssertSinglePageMarker(createHtml);

        var (detailsStatus, detailsHtml) = await GetHtmlAsync(client, $"/Catalog/Details/{productId}");
        Assert.Equal(HttpStatusCode.OK, detailsStatus);
        AssertActiveLink(detailsHtml, "/Catalog", expectedActive: true);
        AssertSinglePageMarker(detailsHtml);

        var (categoriesStatus, categoriesHtml) = await GetHtmlAsync(client, "/Catalog/Categories");
        Assert.Equal(HttpStatusCode.OK, categoriesStatus);
        AssertActiveLink(categoriesHtml, "/Catalog/Categories", expectedActive: true);
        AssertActiveLink(categoriesHtml, "/Catalog", expectedActive: false);
        AssertSinglePageMarker(categoriesHtml);

        var (brandsStatus, brandsHtml) = await GetHtmlAsync(client, "/Catalog/Brands");
        Assert.Equal(HttpStatusCode.OK, brandsStatus);
        AssertActiveLink(brandsHtml, "/Catalog/Brands", expectedActive: true);
        AssertActiveLink(brandsHtml, "/Catalog", expectedActive: false);
        AssertSinglePageMarker(brandsHtml);

        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task EnglishCultureRendersLtrShellAndEnglishLabels()
    {
        using var client = CreateClient();

        var (status, html) = await GetHtmlAsync(client, "/", english: true);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("lang=\"en-US\" dir=\"ltr\"", html);
        Assert.Contains("aria-label=\"Main navigation\"", html);
        Assert.Contains("aria-label=\"Close navigation\"", html);
        Assert.Contains("Skip to main content", html);
        Assert.Contains(">Home</a>", html);
        Assert.Contains("Search screens...", html);
        Assert.Contains("No matching screens found", html);
        Assert.Contains(">Product Catalog<", html);
        Assert.Contains(">Products</a>", html);
        Assert.Contains(">Categories</a>", html);
        Assert.Contains(">Brands</a>", html);
        Assert.Contains(">Log out<", html);
        Assert.Contains("aria-label=\"Toggle navigation\"", html);
        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task MinimalShellLoginHasNoAppShellAndKeepsLanguageSwitch()
    {
        using var client = CreateClient(authenticated: false);

        var (status, html) = await GetHtmlAsync(client, "/Account/Login");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("lang=\"ar-EG\" dir=\"rtl\"", html);
        Assert.Contains("action=\"/Culture/Switch\"", html);
        Assert.Contains("class=\"login-card card border-0 shadow-sm\"", html);
        Assert.DoesNotContain("id=\"app-sidebar\"", html);
        Assert.DoesNotContain("class=\"app-header\"", html);
        Assert.DoesNotContain("class=\"app-shell\"", html);
        Assert.DoesNotContain("navbar", html);
        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task DesktopCollapseToggleAndRtlLtrTooltipPlacementsAreRendered()
    {
        using var client = CreateClient();

        var (arStatus, arHtml) = await GetHtmlAsync(client, "/");
        Assert.Equal(HttpStatusCode.OK, arStatus);
        Assert.Contains("data-sidebar-collapse-toggle", arHtml);
        Assert.Contains("aria-label=\"طي القائمة الجانبية\"", arHtml);
        Assert.Contains("data-expand-label=\"توسيع القائمة الجانبية\"", arHtml);
        Assert.Contains("data-sidebar-tooltip=\"true\"", arHtml);
        Assert.Contains("data-bs-placement=\"left\"", arHtml);
        Assert.Contains("نور لإدارة الأعمال", arHtml);

        var (enStatus, enHtml) = await GetHtmlAsync(client, "/", english: true);
        Assert.Equal(HttpStatusCode.OK, enStatus);
        Assert.Contains("data-sidebar-collapse-toggle", enHtml);
        Assert.Contains("aria-label=\"Collapse sidebar\"", enHtml);
        Assert.Contains("data-expand-label=\"Expand sidebar\"", enHtml);
        Assert.Contains("data-sidebar-tooltip=\"true\"", enHtml);
        Assert.Contains("data-bs-placement=\"right\"", enHtml);
        Assert.Contains("NourERP", enHtml);

        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task BootstrapStylesheetLoadsBeforeSiteCss()
    {
        using var client = CreateClient(authenticated: false);

        var (status, html) = await GetHtmlAsync(client, "/Account/Login");

        Assert.Equal(HttpStatusCode.OK, status);
        var bootstrapIndex = html.IndexOf("bootstrap.rtl.min.css", StringComparison.Ordinal);
        var siteIndex = html.IndexOf("/css/site.css", StringComparison.Ordinal);
        Assert.True(bootstrapIndex >= 0 && siteIndex > bootstrapIndex);
        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task OfficialLogoAndFaviconAreServedAndRenderedWithoutDuplication()
    {
        using var anonymousClient = CreateClient(authenticated: false);
        using var adminClient = CreateClient();

        using var lockupResponse = await anonymousClient.GetAsync("/images/nour-erp-lockup-dark.png");
        Assert.Equal(HttpStatusCode.OK, lockupResponse.StatusCode);
        Assert.Equal("image/png", lockupResponse.Content.Headers.ContentType?.MediaType);
        var lockupBytes = await lockupResponse.Content.ReadAsByteArrayAsync();
        Assert.Equal(56423, lockupBytes.Length);

        using var markResponse = await anonymousClient.GetAsync("/images/nour-erp-mark.png");
        Assert.Equal(HttpStatusCode.OK, markResponse.StatusCode);
        Assert.Equal("image/png", markResponse.Content.Headers.ContentType?.MediaType);
        var markBytes = await markResponse.Content.ReadAsByteArrayAsync();
        Assert.Equal(90907, markBytes.Length);

        using var lightLogoResponse = await anonymousClient.GetAsync("/images/nour-erp-logo-light.jpg");
        Assert.Equal(HttpStatusCode.OK, lightLogoResponse.StatusCode);
        Assert.Equal("image/jpeg", lightLogoResponse.Content.Headers.ContentType?.MediaType);
        var lightLogoBytes = await lightLogoResponse.Content.ReadAsByteArrayAsync();
        Assert.Equal(55115, lightLogoBytes.Length);

        using var faviconResponse = await anonymousClient.GetAsync("/favicon.ico");
        Assert.Equal(HttpStatusCode.OK, faviconResponse.StatusCode);
        Assert.Contains(
            faviconResponse.Content.Headers.ContentType?.MediaType,
            new[] { "image/x-icon", "image/vnd.microsoft.icon" });
        var faviconBytes = await faviconResponse.Content.ReadAsByteArrayAsync();
        Assert.Equal(6759, faviconBytes.Length);

        var (loginArStatus, loginArHtml) = await GetHtmlAsync(anonymousClient, "/Account/Login");
        Assert.Equal(HttpStatusCode.OK, loginArStatus);
        Assert.Contains("rel=\"icon\" type=\"image/x-icon\" href=\"/favicon.ico", loginArHtml);
        Assert.Contains("src=\"/images/nour-erp-logo-light.jpg", loginArHtml);
        Assert.Contains("alt=\"نور لإدارة الأعمال\"", loginArHtml);
        Assert.Contains("class=\"app-brand-logo-wide login-brand-logo mx-auto\"", loginArHtml);
        Assert.Single(Regex.Matches(loginArHtml, "nour-erp-logo-light\\.jpg"));

        var (loginEnStatus, loginEnHtml) = await GetHtmlAsync(anonymousClient, "/Account/Login", english: true);
        Assert.Equal(HttpStatusCode.OK, loginEnStatus);
        Assert.Contains("lang=\"en-US\" dir=\"ltr\"", loginEnHtml);
        Assert.Contains("src=\"/images/nour-erp-logo-light.jpg", loginEnHtml);
        Assert.Contains("alt=\"NourERP\"", loginEnHtml);
        Assert.Single(Regex.Matches(loginEnHtml, "nour-erp-logo-light\\.jpg"));

        var (anonHomeStatus, anonHomeHtml) = await GetHtmlAsync(anonymousClient, "/Home/Privacy");
        Assert.Equal(HttpStatusCode.OK, anonHomeStatus);
        Assert.Contains("rel=\"icon\" type=\"image/x-icon\" href=\"/favicon.ico", anonHomeHtml);
        Assert.Matches("class=\"app-brand-logo app-brand-mark app-header-logo flex-shrink-0\\s*\"", anonHomeHtml);
        Assert.Single(Regex.Matches(anonHomeHtml, "nour-erp-mark\\.png"));

        var (authHomeStatus, authHomeHtml) = await GetHtmlAsync(adminClient, "/");
        Assert.Equal(HttpStatusCode.OK, authHomeStatus);
        Assert.Contains("rel=\"icon\" type=\"image/x-icon\" href=\"/favicon.ico", authHomeHtml);
        Assert.Contains("class=\"app-brand-logo app-sidebar-logo-full flex-shrink-0\"", authHomeHtml);
        Assert.Contains("class=\"app-brand-logo app-brand-mark app-sidebar-logo-compact flex-shrink-0\"", authHomeHtml);
        Assert.Contains("src=\"/images/nour-erp-lockup-dark.png", authHomeHtml);
        Assert.Contains("class=\"app-brand-logo app-sidebar-mobile-lockup flex-shrink-0\"", authHomeHtml);
        Assert.Contains("class=\"app-brand-logo app-brand-mark app-header-logo flex-shrink-0 d-lg-none\"", authHomeHtml);
        Assert.DoesNotContain("M4 20V5.5A1.5", authHomeHtml);
        Assert.DoesNotContain(">NE<", authHomeHtml);
        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task OnlyActiveModuleIsExpandedByDefaultAndOthersStartCollapsed()
    {
        using var client = CreateClient();

        // On Home (/), all 5 collapsible modules start collapsed
        var (homeStatus, homeHtml) = await GetHtmlAsync(client, "/");
        Assert.Equal(HttpStatusCode.OK, homeStatus);
        foreach (var moduleKey in new[] { "sales", "inventory", "purchasing", "catalog", "accounting" })
        {
            AssertModuleExpanded(homeHtml, moduleKey, expectedExpanded: false);
        }

        // On Catalog/CreateProduct, only catalog starts expanded
        var (catalogStatus, catalogHtml) = await GetHtmlAsync(client, "/Catalog/CreateProduct");
        Assert.Equal(HttpStatusCode.OK, catalogStatus);
        AssertModuleExpanded(catalogHtml, "catalog", expectedExpanded: true);
        foreach (var moduleKey in new[] { "sales", "inventory", "purchasing", "accounting" })
        {
            AssertModuleExpanded(catalogHtml, moduleKey, expectedExpanded: false);
        }

        AssertNoDatabaseAccess();
    }

    [Fact]
    public async Task AdminSearchMetadataContainsBothEnglishAndArabicLabels()
    {
        using var client = CreateClient();

        var (status, html) = await GetHtmlAsync(client, "/", english: true);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-search-en=\"Point of Sale\"", html);
        Assert.Contains("data-search-ar=\"نقطة البيع (POS)\"", html);
        Assert.Contains("data-search-en=\"Trial Balance\"", html);
        Assert.Contains("data-search-ar=\"ميزان المراجعة\"", html);
        Assert.Contains("data-module-en=\"Accounting\"", html);
        Assert.Contains("data-module-ar=\"الحسابات\"", html);
        AssertNoDatabaseAccess();
    }

    private static void AssertModuleExpanded(string html, string moduleKey, bool expectedExpanded)
    {
        var expectedAttr = expectedExpanded ? "true" : "false";
        var togglePattern = $@"data-nav-group-toggle=""{Regex.Escape(moduleKey)}""[^>]*aria-expanded=""{expectedAttr}""";
        Assert.Matches(togglePattern, html);
    }

    private HttpClient CreateClient(bool authenticated = true, bool admin = true)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        if (!authenticated)
        {
            return client;
        }

        client.DefaultRequestHeaders.TryAddWithoutValidation(LayoutTestAuthHandler.UserHeader, "layout-user");
        if (admin)
        {
            client.DefaultRequestHeaders.TryAddWithoutValidation(LayoutTestAuthHandler.RoleHeader, "Admin");
        }

        return client;
    }

    private static async Task<(HttpStatusCode Status, string Html)> GetHtmlAsync(
        HttpClient client,
        string path,
        bool english = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (english)
        {
            request.Headers.TryAddWithoutValidation("Cookie", "ClothingStoreERP.Language=en-US");
        }

        using var response = await client.SendAsync(request);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        return (response.StatusCode, html);
    }

    private static void AssertActiveLink(string html, string href, bool expectedActive)
    {
        var pattern = $@"<a[^>]*href=""{Regex.Escape(href)}""[^>]*aria-current=""page""|<a[^>]*aria-current=""page""[^>]*href=""{Regex.Escape(href)}""";
        var isActive = Regex.IsMatch(html, pattern);
        Assert.Equal(expectedActive, isActive);
    }

    private static void AssertSinglePageMarker(string html)
    {
        var count = Regex.Matches(html, "aria-current=\"page\"").Count;
        Assert.Equal(1, count);
    }

    private void AssertNoDatabaseAccess()
    {
        Assert.Equal(0, _factory.DatabaseGuard.AttemptCount);
    }
}

public sealed class ApplicationLayoutWebApplicationFactory : WebApplicationFactory<Program>
{
    private const string DeadConnectionString =
        "Server=127.0.0.1,1;Database=ApplicationLayout_NoDatabase;Integrated Security=True;TrustServerCertificate=True";

    public RecordingCatalogUseCases Catalog { get; } = new();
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
            services.RemoveAll<ICatalogUseCases>();
            services.AddSingleton<ICatalogUseCases>(Catalog);
            services.RemoveAll<IDashboardUseCases>();
            services.AddSingleton<IDashboardUseCases>(new FakeDashboardUseCases());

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

public sealed class LayoutTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ApplicationLayoutTest";
    public const string UserHeader = "X-Layout-Test-User";
    public const string RoleHeader = "X-Layout-Test-Role";

    public LayoutTestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(UserHeader, out var userName))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "layout-user"),
            new(ClaimTypes.Name, userName.ToString())
        };

        if (Request.Headers.TryGetValue(RoleHeader, out var role))
        {
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        }

        var identity = new ClaimsIdentity(claims, SchemeName, ClaimTypes.Name, ClaimTypes.Role);
        var principal = new ClaimsPrincipal(identity);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}

public sealed class DatabaseAccessGuard
{
    private int _attemptCount;

    public int AttemptCount => Volatile.Read(ref _attemptCount);

    public void Reset() => Interlocked.Exchange(ref _attemptCount, 0);

    public void RecordAndThrow(string operation)
    {
        Interlocked.Increment(ref _attemptCount);
        throw new InvalidOperationException(
            $"Database access is not allowed in APP-001 layout tests. Attempted operation: {operation}.");
    }

    public DbConnectionInterceptor CreateConnectionInterceptor() => new GuardConnectionInterceptor(this);

    public DbCommandInterceptor CreateCommandInterceptor() => new GuardCommandInterceptor(this);
}

public sealed class GuardConnectionInterceptor : DbConnectionInterceptor
{
    private readonly DatabaseAccessGuard _guard;

    public GuardConnectionInterceptor(DatabaseAccessGuard guard)
    {
        _guard = guard;
    }

    public override InterceptionResult ConnectionOpening(
        DbConnection connection,
        ConnectionEventData eventData,
        InterceptionResult result)
    {
        _guard.RecordAndThrow("ConnectionOpening");
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection,
        ConnectionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        _guard.RecordAndThrow("ConnectionOpeningAsync");
        return ValueTask.FromResult(result);
    }
}

public sealed class GuardCommandInterceptor : DbCommandInterceptor
{
    private readonly DatabaseAccessGuard _guard;

    public GuardCommandInterceptor(DatabaseAccessGuard guard)
    {
        _guard = guard;
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        _guard.RecordAndThrow("ReaderExecuting");
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        _guard.RecordAndThrow("ReaderExecutingAsync");
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result)
    {
        _guard.RecordAndThrow("NonQueryExecuting");
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        _guard.RecordAndThrow("NonQueryExecutingAsync");
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result)
    {
        _guard.RecordAndThrow("ScalarExecuting");
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        _guard.RecordAndThrow("ScalarExecutingAsync");
        return ValueTask.FromResult(result);
    }
}
