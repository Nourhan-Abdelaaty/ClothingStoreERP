using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClothingStoreERP.IntegrationTests.Accounting;

/// <summary>
/// Fail-closed SQL Server test attribute strictly restricted to the dedicated isolated database
/// <c>ClothingStoreERP_INT001_Test</c>. Rejects <c>ClothingStoreERP_ACC001_Test</c> and all other databases.
/// </summary>
public sealed class Int001SqlServerFactAttribute : FactAttribute
{
    public const string ApprovedConnectionEnvironmentVariable = "INT001_APPROVED_TEST_CONNECTION";
    public const string DedicatedDatabaseName = "ClothingStoreERP_INT001_Test";

    public Int001SqlServerFactAttribute()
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
            var ds = parsed.DataSource?.Trim() ?? string.Empty;
            var isLocalServer = string.Equals(ds, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ds, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ds, ".", StringComparison.OrdinalIgnoreCase)
                || ds.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ds, Environment.MachineName, StringComparison.OrdinalIgnoreCase)
                || ds.StartsWith(Environment.MachineName + "\\", StringComparison.OrdinalIgnoreCase);

            var isDedicatedTestDb = string.Equals(
                parsed.InitialCatalog,
                DedicatedDatabaseName,
                StringComparison.OrdinalIgnoreCase);

            return isLocalServer
                && isDedicatedTestDb
                && parsed.IntegratedSecurity
                && string.IsNullOrEmpty(parsed.UserID)
                && string.IsNullOrEmpty(parsed.Password)
                && string.IsNullOrEmpty(parsed.AttachDBFilename);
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

public sealed class Int001WebApplicationFactory : WebApplicationFactory<Program>
{
    public const string SeedAccessToken = "Int001-Test-Access-Token-1234567890";

    public AccountingMutableTimeProvider Clock { get; } =
        new(new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connectionString = Environment.GetEnvironmentVariable(
            Int001SqlServerFactAttribute.ApprovedConnectionEnvironmentVariable);
        var effectiveConnection = Int001SqlServerFactAttribute.IsApprovedIsolatedTarget(connectionString)
            ? connectionString!
            : "Server=127.0.0.1,1;Database=Int001_NoDatabase;Integrated Security=True;TrustServerCertificate=True";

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
public sealed class Int001SqlTestCollection : ICollectionFixture<Int001WebApplicationFactory>
{
    public const string Name = "INT-001 SQL Server Integration Tests";
}
