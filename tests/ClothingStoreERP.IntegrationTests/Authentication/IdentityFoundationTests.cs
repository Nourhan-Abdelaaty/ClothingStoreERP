using System.Security.Claims;
using System.Text.Encodings.Web;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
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
using Xunit;

namespace ClothingStoreERP.IntegrationTests.Authentication;

public sealed class IdentityFoundationTests : IClassFixture<IdentityWebApplicationFactory>
{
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
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    [Fact]
    public void IdentityPasswordOptionsMatchTheApprovedPolicyExactly()
    {
        var options = _factory.Services.GetRequiredService<IOptions<IdentityOptions>>().Value.Password;

        Assert.Equal(12, options.RequiredLength);
        Assert.True(options.RequireUppercase);
        Assert.True(options.RequireLowercase);
        Assert.True(options.RequireDigit);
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
    public async Task MiddlewareAuthenticatesBeforeAuthorizationAndPublicHomeRemainsPublic()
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

        using var nonAdminRequest = new HttpRequestMessage(HttpMethod.Get, "/__auth-tests/admin");
        nonAdminRequest.Headers.Add(HeaderAuthenticationHandler.UserHeader, "test-user");
        var nonAdminResponse = await client.SendAsync(nonAdminRequest);
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, nonAdminResponse.StatusCode);

        using var adminRequest = new HttpRequestMessage(HttpMethod.Get, "/__auth-tests/admin");
        adminRequest.Headers.Add(HeaderAuthenticationHandler.UserHeader, "test-admin");
        adminRequest.Headers.Add(HeaderAuthenticationHandler.RoleHeader, "Admin");
        var adminResponse = await client.SendAsync(adminRequest);
        Assert.Equal(System.Net.HttpStatusCode.OK, adminResponse.StatusCode);

        var publicHomeResponse = await client.GetAsync("/Home/Index");
        Assert.Equal(System.Net.HttpStatusCode.OK, publicHomeResponse.StatusCode);
    }

    [Fact]
    public async Task StateChangingMvcRequestRequiresAntiforgeryToken()
    {
        using var client = _factory.CreateClient();
        var response = await client.PostAsync("/__auth-tests/antiforgery", new StringContent(string.Empty));

        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }
}

public sealed class IdentityWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string ConnectionStringEnvironmentVariable = "ConnectionStrings__DefaultConnection";
    private readonly string? _previousConnectionString = Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable);

    public IdentityWebApplicationFactory()
    {
        // Satisfy host configuration without targeting a real SQL Server; these tests never open a database connection.
        Environment.SetEnvironmentVariable(
            ConnectionStringEnvironmentVariable,
            "Server=127.0.0.1,1;Database=AuthFoundationTests;Integrated Security=True;TrustServerCertificate=True");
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
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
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
