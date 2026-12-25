using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Seed;
using ClothingStoreERP.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.UnitTests.Authentication;

public sealed class InitialAdminProvisionerTests
{
    [Theory]
    [InlineData(null, "Production")]
    [InlineData("Development", "Development")]
    [InlineData("Production", "Production")]
    public void ResolveEnvironmentNameDefaultsToProductionAndPreservesExplicitSelection(string? value, string expected)
    {
        Assert.Equal(expected, SeedConfiguration.ResolveEnvironmentName(value));
    }

    [Fact]
    public void LoadsDevelopmentConnectionOnlyFromDevelopmentAppsettings()
    {
        using var settings = new TemporarySettingsDirectory();
        settings.Write("appsettings.json", "Server=production-server;Database=production-db");
        settings.Write("appsettings.Development.json", "Server=development-server;Database=development-db");

        var result = SeedConfiguration.TryLoad("Development", settings.Path);

        Assert.True(result.IsValid);
        Assert.Equal("development-server", result.Configuration?.SqlServer);
        Assert.Equal("development-db", result.Configuration?.Database);
    }

    [Fact]
    public void LoadsProductionConnectionOnlyFromBaseAppsettings()
    {
        using var settings = new TemporarySettingsDirectory();
        settings.Write("appsettings.json", "Server=production-server;Database=production-db");
        settings.Write("appsettings.Development.json", "Server=development-server;Database=development-db");

        var result = SeedConfiguration.TryLoad("Production", settings.Path);

        Assert.True(result.IsValid);
        Assert.Equal("production-server", result.Configuration?.SqlServer);
        Assert.Equal("production-db", result.Configuration?.Database);
    }

    [Fact]
    public void ProductionDoesNotFallBackToDevelopmentSettings()
    {
        using var settings = new TemporarySettingsDirectory();
        settings.Write("appsettings.Development.json", "Server=development-server;Database=development-db");

        var result = SeedConfiguration.TryLoad("Production", settings.Path);

        Assert.False(result.IsValid);
        Assert.Equal("MissingConfigurationFile", result.ErrorCode);
        Assert.Null(result.Configuration);
    }

    [Fact]
    public void MissingConnectionStringAndUnsupportedEnvironmentAreRejected()
    {
        using var settings = new TemporarySettingsDirectory();
        settings.Write("appsettings.json", null);

        var missingConnection = SeedConfiguration.TryLoad("Production", settings.Path);
        var unsupportedEnvironment = SeedConfiguration.TryLoad("Staging", settings.Path);

        Assert.Equal("MissingTargetConnection", missingConnection.ErrorCode);
        Assert.Equal("UnsupportedEnvironment", unsupportedEnvironment.ErrorCode);
    }

    [Fact]
    public void ConfigurationLocatorFindsWebSettingsFromExecutableDirectory()
    {
        using var settings = new TemporarySettingsDirectory();
        var seedDirectory = Directory.CreateDirectory(Path.Combine(settings.Path, "ClothingStoreERP.Seed", "bin")).FullName;
        var webDirectory = Directory.CreateDirectory(Path.Combine(settings.Path, "ClothingStoreERP.Web")).FullName;
        File.WriteAllText(Path.Combine(webDirectory, "appsettings.json"), "{}");

        Assert.Equal(webDirectory, SeedConfiguration.FindWebConfigurationDirectory(seedDirectory));
    }

    [Theory]
    [InlineData("", "non-empty-password")]
    [InlineData("non-empty-username", "")]
    [InlineData(" ", "non-empty-password")]
    [InlineData("non-empty-username", " ")]
    public async Task ProvisionerRejectsMissingOrWhitespaceBootstrapValuesBeforeDatabaseAccess(string username, string password)
    {
        var provisioner = new InitialAdminProvisioner(
            null!,
            null!,
            null!,
            null!,
            NullLogger<InitialAdminProvisioner>.Instance);

        var result = await provisioner.ProvisionAsync(username, password);

        Assert.Equal(InitialAdminProvisioningOutcome.InvalidConfiguration, result.Outcome);
    }

    [Theory]
    [InlineData(InitialAdminProvisioningOutcome.Created, 0, "created")]
    [InlineData(InitialAdminProvisioningOutcome.NoOp, 1, "no changes made")]
    [InlineData(InitialAdminProvisioningOutcome.Conflict, 3, "conflict")]
    [InlineData(InitialAdminProvisioningOutcome.InvalidConfiguration, 2, "configuration rejected")]
    [InlineData(InitialAdminProvisioningOutcome.Failure, 4, "failed")]
    public void SeedOutcomeMapsProvisioningResultToSafeExitCodeAndDiagnostic(
        InitialAdminProvisioningOutcome outcome,
        int expectedExitCode,
        string expectedDiagnostic)
    {
        const string bootstrapPassword = "Sensitive-Bootstrap-Password";
        const string connectionSecret = "Sensitive-Connection-Secret";

        var result = SeedExecutionResult.FromProvisioningOutcome(outcome);
        using var output = new StringWriter();
        var exitCode = result.WriteTo(output);
        var consoleOutput = output.ToString();

        Assert.Equal(expectedExitCode, exitCode);
        Assert.Contains(expectedDiagnostic, consoleOutput, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(bootstrapPassword, consoleOutput);
        Assert.DoesNotContain(connectionSecret, consoleOutput);
    }

    [Fact]
    public void SeedConfigurationAndFailureDiagnosticsNeverIncludeSensitiveValues()
    {
        const string bootstrapPassword = "Sensitive-Bootstrap-Password";
        const string connectionSecret = "Sensitive-Connection-Secret";
        var exceptionMessages = new Exception[]
        {
            new InvalidOperationException($"{bootstrapPassword} {connectionSecret}"),
            new SensitiveDatabaseException($"{bootstrapPassword} {connectionSecret}"),
            new OperationCanceledException($"{bootstrapPassword} {connectionSecret}")
        };
        var invalidConfiguration = SeedExecutionResult.ForConfigurationError("MissingTargetConnection");
        var injectedConfiguration = SeedExecutionResult.ForConfigurationError($"{bootstrapPassword} {connectionSecret}");
        var failures = exceptionMessages.Select(SeedExecutionResult.FromException).ToArray();
        using var capturedConsole = new StringWriter();
        Assert.Equal(2, invalidConfiguration.WriteTo(capturedConsole));
        Assert.Equal(2, injectedConfiguration.WriteTo(capturedConsole));
        foreach (var failure in failures)
        {
            Assert.Equal(4, failure.WriteTo(capturedConsole));
        }

        var consoleOutput = capturedConsole.ToString();
        Assert.Contains("missing ConnectionStrings:DefaultConnection", consoleOutput, StringComparison.OrdinalIgnoreCase);
        Assert.All(failures, failure => Assert.Equal(4, failure.ExitCode));
        Assert.All(exceptionMessages, exception =>
        {
            Assert.Contains(bootstrapPassword, exception.Message);
            Assert.Contains(connectionSecret, exception.Message);
        });
        Assert.DoesNotContain(bootstrapPassword, consoleOutput);
        Assert.DoesNotContain(connectionSecret, consoleOutput);
    }

    [Fact]
    public void GlobalIdentityPasswordPolicyRemainsUnchanged()
    {
        var services = new ServiceCollection();
        services.AddInfrastructure("Server=approved-target;Database=approved-test-db;Integrated Security=True;TrustServerCertificate=True");
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<IdentityOptions>>().Value.Password;

        Assert.Equal(1, options.RequiredLength);
        Assert.False(options.RequireUppercase);
        Assert.False(options.RequireLowercase);
        Assert.False(options.RequireDigit);
        Assert.False(options.RequireNonAlphanumeric);
        Assert.Equal(0, options.RequiredUniqueChars);
    }

    private sealed class TemporarySettingsDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("seed-settings-").FullName;

        public void Write(string fileName, string? connectionString)
        {
            var json = connectionString is null
                ? "{}"
                : System.Text.Json.JsonSerializer.Serialize(new
                {
                    ConnectionStrings = new { DefaultConnection = connectionString }
                });
            File.WriteAllText(System.IO.Path.Combine(Path, fileName), json);
        }

        public void Dispose()
            => Directory.Delete(Path, recursive: true);
    }

    private sealed class SensitiveDatabaseException(string message) : System.Data.Common.DbException(message);
}
