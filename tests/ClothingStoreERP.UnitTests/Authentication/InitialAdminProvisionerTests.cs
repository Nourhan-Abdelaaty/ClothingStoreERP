using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Seed;
using ClothingStoreERP.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.UnitTests.Authentication;

public sealed class InitialAdminProvisionerTests
{
    [Fact]
    public void SeedConfigurationRejectsMissingTarget()
    {
        var configuration = new ConfigurationBuilder().Build();

        var result = SeedConfiguration.TryLoad(configuration);

        Assert.False(result.IsValid);
        Assert.Equal("MissingTargetConnection", result.ErrorCode);
        Assert.Null(result.Configuration);
    }

    [Fact]
    public void SeedConfigurationRejectsMissingBootstrapValues()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [SeedConfiguration.ConnectionStringEnvironmentVariable] = "Server=approved-target;Database=approved-test-db",
                [SeedConfiguration.UsernameEnvironmentVariable] = " ",
                [SeedConfiguration.PasswordEnvironmentVariable] = ""
            })
            .Build();

        var result = SeedConfiguration.TryLoad(configuration);

        Assert.False(result.IsValid);
        Assert.Equal("MissingBootstrapUsername", result.ErrorCode);
    }

    [Fact]
    public void SeedConfigurationRejectsMissingBootstrapPassword()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [SeedConfiguration.ConnectionStringEnvironmentVariable] = "Server=approved-target;Database=approved-test-db",
                [SeedConfiguration.UsernameEnvironmentVariable] = "configured-bootstrap-user",
                [SeedConfiguration.PasswordEnvironmentVariable] = " "
            })
            .Build();

        var result = SeedConfiguration.TryLoad(configuration);

        Assert.False(result.IsValid);
        Assert.Equal("MissingBootstrapPassword", result.ErrorCode);
    }

    [Fact]
    public void SeedConfigurationAcceptsExternallySuppliedValuesWithoutPasswordPolicyValidation()
    {
        var username = "configured-bootstrap-user";
        var password = "short test password";
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [SeedConfiguration.ConnectionStringEnvironmentVariable] = "Server=approved-target;Database=approved-test-db",
                [SeedConfiguration.UsernameEnvironmentVariable] = username,
                [SeedConfiguration.PasswordEnvironmentVariable] = password
            })
            .Build();

        var result = SeedConfiguration.TryLoad(configuration);

        Assert.True(result.IsValid);
        Assert.NotNull(result.Configuration);
        Assert.Equal(username, result.Configuration.Username);
        Assert.Equal(password, result.Configuration.Password);
    }

    [Theory]
    [InlineData("", "non-empty-password")]
    [InlineData("non-empty-username", "")]
    [InlineData(" ", "non-empty-password")]
    [InlineData("non-empty-username", " ")]
    public async Task ProvisionerRejectsMissingOrWhitespaceBootstrapValuesBeforeDatabaseAccess(string username, string password)
    {
        var provisioner = new InitialAdminProvisioner(null!, null!, null!, null!);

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
        var invalidConfiguration = SeedExecutionResult.ForConfigurationError("MissingBootstrapPassword");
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
        Assert.Contains("missing bootstrap password", consoleOutput, StringComparison.OrdinalIgnoreCase);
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

        Assert.Equal(12, options.RequiredLength);
        Assert.True(options.RequireUppercase);
        Assert.True(options.RequireLowercase);
        Assert.True(options.RequireDigit);
        Assert.False(options.RequireNonAlphanumeric);
        Assert.Equal(0, options.RequiredUniqueChars);
    }

    private sealed class SensitiveDatabaseException(string message) : System.Data.Common.DbException(message);
}
