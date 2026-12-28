using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Web.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace ClothingStoreERP.IntegrationTests.Authentication;

public sealed class IdentityFoundationTests : IClassFixture<IdentityWebApplicationFactory>
{
    private const string StampValidationIssuedUtcKey = ".Identity.SecurityStampIssuedUtc";
    private const string CookieTestUserId = "cookie-test-user";
    private readonly IdentityWebApplicationFactory _factory;

    public IdentityFoundationTests(IdentityWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void IdentityServicesAndSqlServerContextAreRegistered()
    {
        using var scope = _factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RoleManager<ClothingStoreERP.Infrastructure.Identity.ApplicationRole>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    [Fact]
    public void IdentityPasswordOptionsMatchTheApprovedPolicyExactly()
    {
        var options = _factory.Services.GetRequiredService<IOptions<IdentityOptions>>().Value.Password;

        Assert.Equal(1, options.RequiredLength);
        Assert.False(options.RequireUppercase);
        Assert.False(options.RequireLowercase);
        Assert.False(options.RequireDigit);
        Assert.False(options.RequireNonAlphanumeric);
        Assert.Equal(0, options.RequiredUniqueChars);
    }

    [Fact]
    public void ApplicationUserHasOnlyTheIsActiveCustomPropertyAndItIsMapped()
    {
        var customProperties = typeof(ApplicationUser)
            .GetProperties(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly)
            .Select(property => property.Name)
            .ToArray();

        Assert.Equal(new[] { nameof(ApplicationUser.IsActive) }, customProperties);

        using var scope = _factory.Services.CreateScope();
        var entityType = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>()
            .Model
            .FindEntityType(typeof(ApplicationUser));

        Assert.NotNull(entityType);
        Assert.NotNull(entityType.FindProperty(nameof(ApplicationUser.IsActive)));
    }

    [Fact]
    public void IdentitySignInAndSecurityStampServicesAreRegisteredWithApprovedOptions()
    {
        using var scope = _factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ISecurityStampValidator>());

        var identityOptions = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value;
        Assert.Equal(5, identityOptions.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), identityOptions.Lockout.DefaultLockoutTimeSpan);

        var stampOptions = scope.ServiceProvider.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;
        Assert.Equal(TimeSpan.FromMinutes(5), stampOptions.ValidationInterval);

        var cookieOptions = scope.ServiceProvider
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        Assert.Equal(TimeSpan.FromHours(1), cookieOptions.ExpireTimeSpan);
        Assert.True(cookieOptions.SlidingExpiration);
        Assert.Equal(typeof(ActiveUserCookieEvents), cookieOptions.EventsType);
    }

    [Fact]
    public async Task IdentityCookieIsNonPersistentRenewedOnActivityAndExpiresAfterInactivity()
    {
        var startedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _factory.Clock.SetUtcNow(startedAt);

        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        using var signInResponse = await client.GetAsync("/__auth-tests/cookie-sign-in");
        Assert.Equal(System.Net.HttpStatusCode.OK, signInResponse.StatusCode);

        var cookieOptions = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var cookieName = cookieOptions.Cookie.Name!;
        var initialSetCookie = AssertSetCookie(signInResponse, cookieName);
        AssertSessionCookie(initialSetCookie);

        var initialCookie = GetCookiePair(initialSetCookie);
        var initialTicket = UnprotectTicket(initialCookie, cookieOptions);
        Assert.False(initialTicket.Properties.IsPersistent);
        Assert.Equal(startedAt, initialTicket.Properties.IssuedUtc);
        Assert.Equal(startedAt, GetStampValidationReference(initialTicket));

        _factory.Clock.Advance(TimeSpan.FromMinutes(29));
        using var firstActivity = await SendCookieRequestAsync(client, "/__auth-tests/cookie-public", initialCookie);
        Assert.Equal(System.Net.HttpStatusCode.OK, firstActivity.StatusCode);
        Assert.Equal("authenticated", await firstActivity.Content.ReadAsStringAsync());

        var firstRenewal = AssertSetCookie(firstActivity, cookieName);
        AssertSessionCookie(firstRenewal);
        var firstRenewedCookie = GetCookiePair(firstRenewal);
        var firstRenewedTicket = UnprotectTicket(firstRenewedCookie, cookieOptions);
        Assert.Equal(startedAt.AddMinutes(29), firstRenewedTicket.Properties.IssuedUtc);
        Assert.Equal(startedAt.AddMinutes(29), GetStampValidationReference(firstRenewedTicket));

        _factory.Clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1));
        using var expiredRequest = await SendCookieRequestAsync(client, "/__auth-tests/cookie-public", firstRenewedCookie);
        Assert.Equal(System.Net.HttpStatusCode.OK, expiredRequest.StatusCode);
        Assert.Equal("anonymous", await expiredRequest.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SecurityStampValidationRefreshesPrincipalAndRejectsStaleStampBeforeStatusLookup()
    {
        var startedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _factory.Clock.SetUtcNow(startedAt);
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        using var signInResponse = await client.GetAsync("/__auth-tests/cookie-sign-in");
        var options = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var cookieName = options.Cookie.Name!;
        var initialCookie = GetCookiePair(AssertSetCookie(signInResponse, cookieName));

        _factory.Clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1));
        using var refreshedResponse = await SendCookieRequestAsync(client, "/__auth-tests/cookie-public", initialCookie);
        Assert.Equal("authenticated", await refreshedResponse.Content.ReadAsStringAsync());

        var refreshedCookie = GetCookiePair(AssertSetCookie(refreshedResponse, cookieName));
        var refreshedTicket = UnprotectTicket(refreshedCookie, options);
        Assert.Contains(refreshedTicket.Principal.Claims, claim => claim.Type == "Test:PrincipalRefreshed");
        Assert.Equal(_factory.Clock.GetUtcNow(), refreshedTicket.Properties.IssuedUtc);
        Assert.Equal(_factory.Clock.GetUtcNow(), GetStampValidationReference(refreshedTicket));

        _factory.Clock.SetUtcNow(startedAt);
        using var staleSignInResponse = await client.GetAsync("/__auth-tests/cookie-sign-in?staleStamp=true");
        var staleCookie = GetCookiePair(AssertSetCookie(staleSignInResponse, cookieName));
        _factory.Clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1));
        _factory.LoggerProvider.Clear();

        using var staleProtectedResponse = await SendCookieRequestAsync(client, "/__auth-tests/cookie-protected", staleCookie);

        Assert.True(
            staleProtectedResponse.StatusCode == System.Net.HttpStatusCode.Redirect,
            $"{await staleProtectedResponse.Content.ReadAsStringAsync()}{Environment.NewLine}{string.Join(Environment.NewLine, _factory.LoggerProvider.Messages)}");
        Assert.Contains(
            staleProtectedResponse.Headers.GetValues("Set-Cookie"),
            header => header.StartsWith(cookieName + "=", StringComparison.Ordinal)
                && (header.Contains("expires=", StringComparison.OrdinalIgnoreCase)
                    || header.Contains("max-age=0", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(
            _factory.LoggerProvider.Messages,
            message => message.Contains("Current account status could not be verified", StringComparison.Ordinal));
    }

    [SqlServerFact]
    public async Task ActiveAccountCanAccessProtectedEndpointAndDeactivationAfterPublicRenewalInvalidatesCookie()
    {
        await SetDatabaseUserActiveAsync(true);
        try
        {
            _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });

            using var signInResponse = await client.GetAsync("/__auth-tests/cookie-sign-in");
            var cookieOptions = _factory.Services
                .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(IdentityConstants.ApplicationScheme);
            var cookieName = cookieOptions.Cookie.Name!;
            var signInCookie = GetCookiePair(AssertSetCookie(signInResponse, cookieName));

            using var activeProtectedResponse = await SendCookieRequestAsync(client, "/__auth-tests/cookie-protected", signInCookie);
            Assert.Equal(System.Net.HttpStatusCode.OK, activeProtectedResponse.StatusCode);
            var activeCookie = GetCookiePair(AssertSetCookie(activeProtectedResponse, cookieName));

            using var publicResponse = await SendCookieRequestAsync(client, "/__auth-tests/cookie-public", activeCookie);
            Assert.Equal("authenticated", await publicResponse.Content.ReadAsStringAsync());
            var renewedCookie = GetCookiePair(AssertSetCookie(publicResponse, cookieName));

            await SetDatabaseUserActiveAsync(false);
            using var deactivatedProtectedResponse = await SendCookieRequestAsync(client, "/__auth-tests/cookie-protected", renewedCookie);

            Assert.Equal(System.Net.HttpStatusCode.Redirect, deactivatedProtectedResponse.StatusCode);
            AssertCookieDeleted(deactivatedProtectedResponse, cookieName);
        }
        finally
        {
            await SetDatabaseUserActiveAsync(null);
        }
    }

    [SqlServerFact]
    public async Task MissingUserIsRejectedAndCookieIsDeleted()
    {
        await SetDatabaseUserActiveAsync(null);
        _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        using var signInResponse = await client.GetAsync("/__auth-tests/cookie-sign-in");
        var cookieOptions = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);
        var cookieName = cookieOptions.Cookie.Name!;
        var signInCookie = GetCookiePair(AssertSetCookie(signInResponse, cookieName));

        using var protectedResponse = await SendCookieRequestAsync(client, "/__auth-tests/cookie-protected", signInCookie);

        Assert.Equal(System.Net.HttpStatusCode.Redirect, protectedResponse.StatusCode);
        AssertCookieDeleted(protectedResponse, cookieName);
    }

    [SqlServerFact]
    public async Task DeactivationIsObservedByAnotherInstanceSharingDatabaseAndDataProtectionKeys()
    {
        await SetDatabaseUserActiveAsync(true);
        var secondFactory = new IdentityWebApplicationFactory(_factory.ConnectionString, _factory.DataProtectionKeysDirectory);
        try
        {
            _factory.Clock.SetUtcNow(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            using var firstClient = _factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });
            using var signInResponse = await firstClient.GetAsync("/__auth-tests/cookie-sign-in");
            var cookieOptions = _factory.Services
                .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(IdentityConstants.ApplicationScheme);
            var cookieName = cookieOptions.Cookie.Name!;
            var signInCookie = GetCookiePair(AssertSetCookie(signInResponse, cookieName));

            await SetDatabaseUserActiveAsync(false);
            using var secondClient = secondFactory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });
            using var protectedResponse = await SendCookieRequestAsync(secondClient, "/__auth-tests/cookie-protected", signInCookie);

            Assert.Equal(System.Net.HttpStatusCode.Redirect, protectedResponse.StatusCode);
            AssertCookieDeleted(protectedResponse, cookieName);
        }
        finally
        {
            await ((IAsyncLifetime)secondFactory).DisposeAsync();
            await SetDatabaseUserActiveAsync(null);
        }
    }

    [Fact]
    public async Task IdentityCookieFailsClosedAndIsDeletedWhenActiveStateLookupFails()
    {
        var failingFactory = new IdentityWebApplicationFactory(
            "Server=127.0.0.1,1;Database=IdentityFoundationFailClosed;Integrated Security=True;TrustServerCertificate=True");
        try
        {
            failingFactory.Clock.SetUtcNow(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            using var client = failingFactory.CreateClient(new WebApplicationFactoryClientOptions
            {
                AllowAutoRedirect = false,
                BaseAddress = new Uri("https://localhost")
            });

            using var signInResponse = await client.GetAsync("/__auth-tests/cookie-sign-in");
            var cookieOptions = failingFactory.Services
                .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(IdentityConstants.ApplicationScheme);
            var cookieName = cookieOptions.Cookie.Name!;
            var signInCookie = GetCookiePair(AssertSetCookie(signInResponse, cookieName));
            failingFactory.LoggerProvider.Clear();

            using var protectedResponse = await SendCookieRequestAsync(client, "/__auth-tests/cookie-protected", signInCookie);

            Assert.Equal(System.Net.HttpStatusCode.Redirect, protectedResponse.StatusCode);
            AssertCookieDeleted(protectedResponse, cookieName);
            var diagnostic = Assert.Single(
                failingFactory.LoggerProvider.Messages,
                message => message.Contains("Current account status could not be verified", StringComparison.Ordinal));
            Assert.DoesNotContain(CookieTestUserId, diagnostic, StringComparison.Ordinal);
            Assert.DoesNotContain("password", diagnostic, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("token", diagnostic, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await ((IAsyncLifetime)failingFactory).DisposeAsync();
        }
    }

    [Fact]
    public async Task AdminOnlyPolicyRequiresAuthenticationAndAdminRole()
    {
        var provider = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var policy = await provider.GetPolicyAsync("AdminOnly");

        Assert.NotNull(policy);
        Assert.Contains(policy.Requirements, requirement => requirement is DenyAnonymousAuthorizationRequirement);
        var roleRequirement = Assert.Single(policy.Requirements.OfType<RolesAuthorizationRequirement>());
        Assert.Contains("Admin", roleRequirement.AllowedRoles);
    }

    [Fact]
    public void ApplicationCookieUsesApprovedSecurityBaseline()
    {
        var options = _factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(IdentityConstants.ApplicationScheme);

        Assert.True(options.Cookie.HttpOnly);
        Assert.Equal(CookieSecurePolicy.Always, options.Cookie.SecurePolicy);
    }

    [Fact]
    public void MvcUsesAutomaticAntiforgeryValidation()
    {
        var options = _factory.Services.GetRequiredService<IOptions<MvcOptions>>().Value;

        Assert.Contains(options.Filters, filter => filter is AutoValidateAntiforgeryTokenAttribute);
    }

    [Fact]
    public async Task MiddlewareAuthenticatesBeforeAuthorizationAndHomeRequiresAuthentication()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var identityRequest = new HttpRequestMessage(HttpMethod.Get, "/__auth-tests/principal");
        identityRequest.Headers.Add(HeaderAuthenticationHandler.UserHeader, "test-user");
        var identityResponse = await client.SendAsync(identityRequest);

        Assert.Equal(System.Net.HttpStatusCode.OK, identityResponse.StatusCode);
        Assert.Equal("authenticated", await identityResponse.Content.ReadAsStringAsync());

        var anonymousAdminResponse = await client.GetAsync("/__auth-tests/admin");
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, anonymousAdminResponse.StatusCode);
        var anonymousHomeResponse = await client.GetAsync("/");
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, anonymousHomeResponse.StatusCode);

        using var nonAdminRequest = new HttpRequestMessage(HttpMethod.Get, "/__auth-tests/admin");
        nonAdminRequest.Headers.Add(HeaderAuthenticationHandler.UserHeader, "test-user");
        var nonAdminResponse = await client.SendAsync(nonAdminRequest);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, nonAdminResponse.StatusCode);
        Assert.Contains("تم رفض الوصول", System.Net.WebUtility.HtmlDecode(await nonAdminResponse.Content.ReadAsStringAsync()));
        Assert.Null(nonAdminResponse.Headers.Location);

        using var adminRequest = new HttpRequestMessage(HttpMethod.Get, "/__auth-tests/admin");
        adminRequest.Headers.Add(HeaderAuthenticationHandler.UserHeader, "test-admin");
        adminRequest.Headers.Add(HeaderAuthenticationHandler.RoleHeader, "Admin");
        var adminResponse = await client.SendAsync(adminRequest);
        Assert.Equal(System.Net.HttpStatusCode.OK, adminResponse.StatusCode);

        using var authenticatedHomeRequest = new HttpRequestMessage(HttpMethod.Get, "/");
        authenticatedHomeRequest.Headers.Add(HeaderAuthenticationHandler.UserHeader, "test-user");
        var authenticatedHomeResponse = await client.SendAsync(authenticatedHomeRequest);
        Assert.Equal(System.Net.HttpStatusCode.OK, authenticatedHomeResponse.StatusCode);
    }

    [Fact]
    public async Task StateChangingMvcRequestRequiresAntiforgeryToken()
    {
        using var client = _factory.CreateClient();
        var response = await client.PostAsync("/__auth-tests/antiforgery", new StringContent(string.Empty));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task SetDatabaseUserActiveAsync(bool? isActive)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var user = await dbContext.Users.SingleOrDefaultAsync(existing => existing.Id == CookieTestUserId);

        if (isActive is null)
        {
            if (user is not null)
            {
                dbContext.Users.Remove(user);
                await dbContext.SaveChangesAsync();
            }

            return;
        }

        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = CookieTestUserId,
                UserName = CookieTestUserId,
                NormalizedUserName = "COOKIE-TEST-USER",
                SecurityStamp = _factory.Services.GetRequiredService<TestUserStore>().SecurityStamp,
                IsActive = isActive.Value
            };
            dbContext.Users.Add(user);
        }
        else
        {
            user.IsActive = isActive.Value;
        }

        await dbContext.SaveChangesAsync();
    }

    private static string AssertSetCookie(HttpResponseMessage response, string cookieName)
    {
        return Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            header => header.StartsWith(cookieName + "=", StringComparison.Ordinal));
    }

    private static void AssertCookieDeleted(HttpResponseMessage response, string cookieName)
    {
        Assert.Contains(
            response.Headers.GetValues("Set-Cookie"),
            header => header.StartsWith(cookieName + "=", StringComparison.Ordinal)
                && (header.Contains("expires=", StringComparison.OrdinalIgnoreCase)
                    || header.Contains("max-age=0", StringComparison.OrdinalIgnoreCase)));
    }

    private static void AssertSessionCookie(string setCookie)
    {
        Assert.DoesNotContain("expires=", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("max-age=", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetCookiePair(string setCookie)
    {
        return setCookie.Split(';', 2)[0];
    }

    private static AuthenticationTicket UnprotectTicket(string cookiePair, CookieAuthenticationOptions options)
    {
        var cookieValue = cookiePair[(cookiePair.IndexOf('=') + 1)..];
        return Assert.IsType<AuthenticationTicket>(options.TicketDataFormat.Unprotect(cookieValue));
    }

    private static DateTimeOffset GetStampValidationReference(AuthenticationTicket ticket)
    {
        if (!ticket.Properties.Items.TryGetValue(StampValidationIssuedUtcKey, out var value) || value is null)
        {
            throw new InvalidOperationException("The ticket is missing its Security Stamp validation reference.");
        }

        return DateTimeOffset.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<HttpResponseMessage> SendCookieRequestAsync(HttpClient client, string path, string cookiePair)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.TryAddWithoutValidation("Cookie", cookiePair);
        return await client.SendAsync(request);
    }
}

public sealed class IdentityWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestConnectionStringEnvironmentVariable = "AUTH_FOUNDATION_TEST_CONNECTION";
    private const string ConnectionStringEnvironmentVariable = "ConnectionStrings__DefaultConnection";
    private readonly string? _previousConnectionString = Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable);
    private readonly bool _ownsDataProtectionKeysDirectory;

    public TestTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
    public CapturingLoggerProvider LoggerProvider { get; } = new();
    public string ConnectionString { get; }
    public string DataProtectionKeysDirectory { get; }

    public IdentityWebApplicationFactory()
        : this(ResolveTestConnectionString())
    {
    }

    internal IdentityWebApplicationFactory(string? connectionString, string? sharedDataProtectionKeysDirectory = null)
    {
        ConnectionString = string.IsNullOrWhiteSpace(connectionString)
            ? "Server=127.0.0.1,1;Database=AuthFoundationTests;Integrated Security=True;TrustServerCertificate=True"
            : connectionString;
        DataProtectionKeysDirectory = sharedDataProtectionKeysDirectory
            ?? Path.Combine(Path.GetTempPath(), $"ClothingStoreERP-IdentityFoundation-{Guid.NewGuid():N}");
        _ownsDataProtectionKeysDirectory = sharedDataProtectionKeysDirectory is null;
        Environment.SetEnvironmentVariable(ConnectionStringEnvironmentVariable, ConnectionString);
    }

    public static string? ResolveTestConnectionString()
    {
        var explicitTestConnection = Environment.GetEnvironmentVariable(TestConnectionStringEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(explicitTestConnection))
        {
            return explicitTestConnection;
        }

        var configurationEnvironmentConnection = Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(configurationEnvironmentConnection))
        {
            return configurationEnvironmentConnection;
        }

        var webAssemblyDirectory = Path.GetDirectoryName(typeof(Program).Assembly.Location);
        if (string.IsNullOrWhiteSpace(webAssemblyDirectory))
        {
            return null;
        }

        var settingsPath = Path.Combine(webAssemblyDirectory, "appsettings.json");
        if (!File.Exists(settingsPath))
        {
            return null;
        }

        using var settings = System.Text.Json.JsonDocument.Parse(File.ReadAllText(settingsPath));
        return settings.RootElement
            .GetProperty("ConnectionStrings")
            .GetProperty("DefaultConnection")
            .GetString();
    }

    public static bool IsApprovedIsolatedTestConnection([NotNullWhen(true)] string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        try
        {
            var parsed = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
            return string.Equals(parsed.DataSource, "localhost", StringComparison.OrdinalIgnoreCase)
                && string.Equals(parsed.InitialCatalog, "ClothingStoreERP_IdentityFoundation_Test", StringComparison.Ordinal)
                && parsed.IntegratedSecurity
                && string.IsNullOrEmpty(parsed.UserID)
                && string.IsNullOrEmpty(parsed.Password);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public Task InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable(ConnectionStringEnvironmentVariable, _previousConnectionString);
            if (_ownsDataProtectionKeysDirectory && Directory.Exists(DataProtectionKeysDirectory))
            {
                Directory.Delete(DataProtectionKeysDirectory, recursive: true);
            }
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureLogging(logging => logging.AddProvider(LoggerProvider));
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(DataProtectionKeysDirectory))
                .SetApplicationName("ClothingStoreERP.IdentityFoundationTests");
            services.AddSingleton(Clock);
            services.AddSingleton<TimeProvider>(provider => provider.GetRequiredService<TestTimeProvider>());
            services.AddSingleton<TestUserStore>();
            services.AddSingleton<IUserStore<ApplicationUser>>(provider => provider.GetRequiredService<TestUserStore>());
            services.AddSingleton<IUserClaimsPrincipalFactory<ApplicationUser>, TestUserClaimsPrincipalFactory>();
            services.PostConfigure<SecurityStampValidatorOptions>(options => options.TimeProvider = Clock);
            services.PostConfigure<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme, options => options.TimeProvider = Clock);

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = HeaderAuthenticationHandler.SchemeName;
                options.DefaultChallengeScheme = HeaderAuthenticationHandler.SchemeName;
                options.DefaultForbidScheme = HeaderAuthenticationHandler.SchemeName;
            }).AddScheme<AuthenticationSchemeOptions, HeaderAuthenticationHandler>(HeaderAuthenticationHandler.SchemeName, _ => { });

            services.AddControllersWithViews().AddApplicationPart(typeof(IdentityPipelineProbeController).Assembly);
        });
    }
}

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        var connectionString = IdentityWebApplicationFactory.ResolveTestConnectionString();
        if (!IdentityWebApplicationFactory.IsApprovedIsolatedTestConnection(connectionString))
        {
            Skip = "SQL Server tests require ConnectionStrings:DefaultConnection to target localhost/ClothingStoreERP_IdentityFoundation_Test using Windows Integrated Security.";
        }
    }
}

public sealed class SqlServerTheoryAttribute : TheoryAttribute
{
    public SqlServerTheoryAttribute()
    {
        var connectionString = IdentityWebApplicationFactory.ResolveTestConnectionString();
        if (!IdentityWebApplicationFactory.IsApprovedIsolatedTestConnection(connectionString))
        {
            Skip = "SQL Server tests require ConnectionStrings:DefaultConnection to target localhost/ClothingStoreERP_IdentityFoundation_Test using Windows Integrated Security.";
        }
    }
}

public sealed class TestTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
{
    private long _utcTicks = initialUtcNow.UtcDateTime.Ticks;

    public override DateTimeOffset GetUtcNow() => new(Interlocked.Read(ref _utcTicks), TimeSpan.Zero);

    public void SetUtcNow(DateTimeOffset value) => Interlocked.Exchange(ref _utcTicks, value.UtcDateTime.Ticks);

    public void Advance(TimeSpan value) => Interlocked.Add(ref _utcTicks, value.Ticks);
}

public sealed class TestUserStore : IUserStore<ApplicationUser>, IUserSecurityStampStore<ApplicationUser>
{
    private readonly ApplicationUser _user = new()
    {
        Id = "cookie-test-user",
        UserName = "cookie-test-user",
        NormalizedUserName = "COOKIE-TEST-USER",
        SecurityStamp = "cookie-test-stamp"
    };

    public string SecurityStamp => _user.SecurityStamp!;

    public Task<IdentityResult> CreateAsync(ApplicationUser user, CancellationToken cancellationToken)
        => Task.FromResult(IdentityResult.Success);

    public Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken)
        => Task.FromResult(IdentityResult.Success);

    public Task<IdentityResult> DeleteAsync(ApplicationUser user, CancellationToken cancellationToken)
        => Task.FromResult(IdentityResult.Success);

    public Task<ApplicationUser?> FindByIdAsync(string userId, CancellationToken cancellationToken)
        => Task.FromResult(userId == _user.Id ? _user : null);

    public Task<ApplicationUser?> FindByNameAsync(string normalizedUserName, CancellationToken cancellationToken)
        => Task.FromResult(normalizedUserName == _user.NormalizedUserName ? _user : null);

    public Task<string> GetUserIdAsync(ApplicationUser user, CancellationToken cancellationToken)
        => Task.FromResult(user.Id);

    public Task<string?> GetUserNameAsync(ApplicationUser user, CancellationToken cancellationToken)
        => Task.FromResult(user.UserName);

    public Task SetUserNameAsync(ApplicationUser user, string? userName, CancellationToken cancellationToken)
    {
        user.UserName = userName;
        return Task.CompletedTask;
    }

    public Task<string?> GetNormalizedUserNameAsync(ApplicationUser user, CancellationToken cancellationToken)
        => Task.FromResult(user.NormalizedUserName);

    public Task SetNormalizedUserNameAsync(ApplicationUser user, string? normalizedName, CancellationToken cancellationToken)
    {
        user.NormalizedUserName = normalizedName;
        return Task.CompletedTask;
    }

    public Task<string?> GetSecurityStampAsync(ApplicationUser user, CancellationToken cancellationToken)
        => Task.FromResult(user.SecurityStamp);

    public Task SetSecurityStampAsync(ApplicationUser user, string? stamp, CancellationToken cancellationToken)
    {
        user.SecurityStamp = stamp;
        return Task.CompletedTask;
    }

    public void Dispose()
    {
    }
}

public sealed class TestUserClaimsPrincipalFactory : IUserClaimsPrincipalFactory<ApplicationUser>
{
    public Task<ClaimsPrincipal> CreateAsync(ApplicationUser user)
    {
        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName!),
                new Claim("AspNet.Identity.SecurityStamp", user.SecurityStamp!),
                new Claim("Test:PrincipalRefreshed", "true")
            },
            IdentityConstants.ApplicationScheme);
        return Task.FromResult(new ClaimsPrincipal(identity));
    }
}

public sealed class CapturingLoggerProvider : ILoggerProvider
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _messages = new();

    public string[] Messages => _messages.ToArray();

    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _messages);

    public void Clear()
    {
        while (_messages.TryDequeue(out _))
        {
        }
    }

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(string categoryName, System.Collections.Concurrent.ConcurrentQueue<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            messages.Enqueue($"{categoryName}: {formatter(state, exception)}");
        }
    }
}

public sealed class HeaderAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "IdentityFoundationTest";
    public const string UserHeader = "X-Auth-Test-User";
    public const string RoleHeader = "X-Auth-Test-Role";

    public HeaderAuthenticationHandler(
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
            new(ClaimTypes.Name, userName.ToString())
        };

        if (Request.Headers.TryGetValue(RoleHeader, out var role))
        {
            claims.Add(new Claim(ClaimTypes.Role, role.ToString()));
        }

        var identity = new ClaimsIdentity(claims, SchemeName, ClaimTypes.Name, ClaimTypes.Role);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

[Route("__auth-tests")]
public sealed class IdentityPipelineProbeController : Controller
{
    [AllowAnonymous]
    [HttpGet("principal")]
    public IActionResult PrincipalStatus()
    {
        return Content(User.Identity?.IsAuthenticated == true ? "authenticated" : "anonymous");
    }

    [AllowAnonymous]
    [HttpGet("cookie-sign-in")]
    public async Task<IActionResult> CookieSignIn(bool staleStamp = false)
    {
        var store = HttpContext.RequestServices.GetRequiredService<TestUserStore>();
        var identity = new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "cookie-test-user"),
                new Claim(ClaimTypes.Name, "cookie-test-user"),
                new Claim("AspNet.Identity.SecurityStamp", staleStamp ? "stale-cookie-test-stamp" : store.SecurityStamp)
            },
            IdentityConstants.ApplicationScheme,
            ClaimTypes.Name,
            ClaimTypes.Role);
        await HttpContext.SignInAsync(
            IdentityConstants.ApplicationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = false });
        return Ok();
    }

    [AllowAnonymous]
    [HttpGet("cookie-public")]
    public async Task<IActionResult> CookiePublic()
    {
        var result = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        return Content(result.Succeeded ? "authenticated" : "anonymous");
    }

    [Authorize(AuthenticationSchemes = "Identity.Application")]
    [HttpGet("cookie-protected")]
    public IActionResult CookieProtected()
    {
        return Ok();
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet("admin")]
    public IActionResult Admin()
    {
        return Ok();
    }

    [AllowAnonymous]
    [HttpPost("antiforgery")]
    public IActionResult Antiforgery()
    {
        return Ok();
    }
}
