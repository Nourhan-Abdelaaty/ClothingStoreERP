using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClothingStoreERP.IntegrationTests.Purchasing;

public sealed class Pur001SqlServerFactAttribute : FactAttribute
{
    public const string ApprovedConnectionEnvironmentVariable = "PUR001_APPROVED_TEST_CONNECTION";
    public const string DedicatedDatabaseName = "ClothingStoreERP_IdentityFoundation_Test";

    public Pur001SqlServerFactAttribute()
    {
        var connectionString = Environment.GetEnvironmentVariable(ApprovedConnectionEnvironmentVariable);
        if (!IsApprovedIsolatedTarget(connectionString))
        {
            Skip = $"Set {ApprovedConnectionEnvironmentVariable} to the explicitly authorized local test database ({DedicatedDatabaseName}).";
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

            var isDedicatedTestDb = string.Equals(
                parsed.InitialCatalog,
                DedicatedDatabaseName,
                StringComparison.OrdinalIgnoreCase);

            return isLocalServer
                && isDedicatedTestDb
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
                $"Safety abort: the configured SQL Server target is not the authorized test database ({DedicatedDatabaseName}).");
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

public sealed class PurchasingMutableTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public PurchasingMutableTimeProvider(DateTimeOffset initialUtcNow)
    {
        _utcNow = initialUtcNow.ToUniversalTime();
    }

    public void SetUtcNow(DateTimeOffset utcNow) => _utcNow = utcNow.ToUniversalTime();

    public override DateTimeOffset GetUtcNow() => _utcNow;
}

public sealed class Pur001WebApplicationFactory : WebApplicationFactory<Program>
{
    public const string SeedAccessToken = "Pur001-Test-Access-Token-1234567890";

    public PurchasingMutableTimeProvider Clock { get; } =
        new(new DateTimeOffset(2026, 12, 20, 14, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connectionString = Environment.GetEnvironmentVariable(
            Pur001SqlServerFactAttribute.ApprovedConnectionEnvironmentVariable);
        var effectiveConnection = Pur001SqlServerFactAttribute.IsApprovedIsolatedTarget(connectionString)
            ? connectionString!
            : "Server=127.0.0.1,1;Database=Pur001_NoDatabase;Integrated Security=True;TrustServerCertificate=True";

        builder.UseSetting("ConnectionStrings:DefaultConnection", effectiveConnection);
        builder.UseSetting("InitialSetup:AccessToken", SeedAccessToken);
        builder.UseEnvironment("Development");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}

[CollectionDefinition(Name)]
public sealed class Pur001SqlTestCollection : ICollectionFixture<Pur001WebApplicationFactory>
{
    public const string Name = "PUR-001 SQL Server Integration Tests";
}
