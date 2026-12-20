using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClothingStoreERP.IntegrationTests.Inventory;

public sealed class Inv001SqlServerFactAttribute : FactAttribute
{
    public const string ApprovedConnectionEnvironmentVariable = "INV001_APPROVED_TEST_CONNECTION";
    public const string DedicatedDatabaseName = "ClothingStoreERP_Inventory_Test";

    public Inv001SqlServerFactAttribute()
    {
        var connectionString = Environment.GetEnvironmentVariable(ApprovedConnectionEnvironmentVariable);
        if (!IsApprovedIsolatedTarget(connectionString))
        {
            Skip = $"Set {ApprovedConnectionEnvironmentVariable} only after explicit approval of the exact isolated INV-001 SQL Server test target ({DedicatedDatabaseName}).";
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

            var isDedicatedInventoryTestDb = string.Equals(
                parsed.InitialCatalog,
                DedicatedDatabaseName,
                StringComparison.OrdinalIgnoreCase);

            return isLocalServer
                && isDedicatedInventoryTestDb
                && parsed.IntegratedSecurity
                && string.IsNullOrEmpty(parsed.UserID)
                && string.IsNullOrEmpty(parsed.Password);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static string RequireApprovedConnectionString()
    {
        var connectionString = Environment.GetEnvironmentVariable(ApprovedConnectionEnvironmentVariable);
        if (!IsApprovedIsolatedTarget(connectionString))
        {
            throw new InvalidOperationException(
                $"The configured SQL Server target is not the approved isolated INV-001 test database ({DedicatedDatabaseName}).");
        }

        return connectionString!;
    }

    public static async Task AssertConnectedToDedicatedTestDatabaseAsync(ApplicationDbContext dbContext)
    {
        await using var connection = new SqlConnection(dbContext.Database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT DB_NAME();";
        var dbName = (string?)await command.ExecuteScalarAsync();
        if (!string.Equals(dbName, DedicatedDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Safety abort: expected database '{DedicatedDatabaseName}', but connected to '{dbName}'.");
        }
    }
}

public sealed class MutableTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public MutableTimeProvider(DateTimeOffset initialUtcNow)
    {
        _utcNow = initialUtcNow.ToUniversalTime();
    }

    public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow.ToUniversalTime();

    public override DateTimeOffset GetUtcNow() => _utcNow;
}

public sealed class Inv001WebApplicationFactory : WebApplicationFactory<Program>
{
    public const string SeedAccessToken = "Inv001-Test-Access-Token-1234567890";

    public MutableTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connectionString = Environment.GetEnvironmentVariable(
            Inv001SqlServerFactAttribute.ApprovedConnectionEnvironmentVariable);
        var effectiveConnection = Inv001SqlServerFactAttribute.IsApprovedIsolatedTarget(connectionString)
            ? connectionString!
            : "Server=127.0.0.1,1;Database=Inv001_NoDatabase;Integrated Security=True;TrustServerCertificate=True";

        builder.UseSetting("ConnectionStrings:DefaultConnection", effectiveConnection);
        builder.UseSetting("InitialSetup:AccessToken", SeedAccessToken);

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection().UseEphemeralDataProtectionProvider();
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();
            services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(effectiveConnection));
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddControllersWithViews().AddApplicationPart(typeof(Inv001SessionProbeController).Assembly);
        });
    }
}

[Route("__inv001-tests")]
public sealed class Inv001SessionProbeController : Controller
{
    [AllowAnonymous]
    [HttpPost("issue-session/{userId}")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> IssueSession(
        string userId,
        [FromServices] UserManager<ApplicationUser> userManager,
        [FromServices] SignInManager<ApplicationUser> signInManager)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return NotFound();
        }

        await signInManager.SignInAsync(user, isPersistent: false);
        return NoContent();
    }
}
