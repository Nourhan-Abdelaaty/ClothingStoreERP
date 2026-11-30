using ClothingStoreERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.IntegrationTests.Authentication;

public sealed class Auth003SqlServerFactAttribute : FactAttribute
{
    public const string ApprovedConnectionEnvironmentVariable = "AUTH003_APPROVED_TEST_CONNECTION";

    public Auth003SqlServerFactAttribute()
    {
        var connectionString = Environment.GetEnvironmentVariable(ApprovedConnectionEnvironmentVariable);
        if (!IsApprovedIsolatedTarget(connectionString))
        {
            Skip = $"Set {ApprovedConnectionEnvironmentVariable} only after Product Owner approval of the exact isolated AUTH-003 SQL Server test target.";
        }
    }

    public static bool IsApprovedIsolatedTarget(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        try
        {
            var parsed = new SqlConnectionStringBuilder(connectionString);
            var isLocalServer = string.Equals(parsed.DataSource, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsed.DataSource, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsed.DataSource, ".", StringComparison.OrdinalIgnoreCase)
                || parsed.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase);
            return isLocalServer
                && parsed.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase)
                && parsed.IntegratedSecurity
                && string.IsNullOrEmpty(parsed.UserID)
                && string.IsNullOrEmpty(parsed.Password);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class Auth003SqlTestCollection : ICollectionFixture<Auth003WebApplicationFactory>
{
    public const string Name = "AUTH-003 isolated SQL tests";
}

public sealed class Auth003WebApplicationFactory : WebApplicationFactory<Program>
{
    public string? ApprovedTestConnectionString { get; private set; }
    public bool CreatedAdminRole { get; set; }
    public CapturingLoggerProvider LoggerProvider { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ApprovedTestConnectionString = Environment.GetEnvironmentVariable(
            Auth003SqlServerFactAttribute.ApprovedConnectionEnvironmentVariable);
        var connectionString = Auth003SqlServerFactAttribute.IsApprovedIsolatedTarget(ApprovedTestConnectionString)
            ? ApprovedTestConnectionString!
            : "Server=127.0.0.1,1;Database=Auth003_NoDatabase;Integrated Security=True;TrustServerCertificate=True";

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = connectionString
            });
        });
        builder.ConfigureLogging(logging => logging.AddProvider(LoggerProvider));
        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.AddControllersWithViews().AddApplicationPart(typeof(AuthenticationWorkflowProbeController).Assembly);
        });
    }
}

[Route("__auth003-tests")]
public sealed class AuthenticationWorkflowProbeController : Controller
{
    [AllowAnonymous]
    [HttpPost("issue-non-admin-session/{userId}")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> IssueNonAdminSession(
        string userId,
        [FromServices] UserManager<ApplicationUser> userManager,
        [FromServices] SignInManager<ApplicationUser> signInManager)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null || await userManager.IsInRoleAsync(user, "Admin"))
        {
            return NotFound();
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return NoContent();
    }

    [Authorize(Policy = "AdminOnly")]
    [HttpGet("admin")]
    public IActionResult AdminResource()
    {
        return Content("Admin resource");
    }
}
