using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ClothingStoreERP.Seed;

public sealed record SeedConfiguration(string ConnectionString, string SqlServer, string Database)
{
    public const string ProductionEnvironment = "Production";
    public const string DevelopmentEnvironment = "Development";

    public static string ResolveEnvironmentName(string? environmentName)
        => string.IsNullOrWhiteSpace(environmentName) ? ProductionEnvironment : environmentName.Trim();

    public static string? FindWebConfigurationDirectory(string applicationBaseDirectory)
    {
        var baseDirectory = Path.GetFullPath(applicationBaseDirectory);
        if (File.Exists(Path.Combine(baseDirectory, "appsettings.json")))
        {
            return baseDirectory;
        }

        for (DirectoryInfo? directory = new(baseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidates = new[]
            {
                Path.Combine(directory.FullName, "ClothingStoreERP.Web"),
                Path.Combine(directory.FullName, "src", "ClothingStoreERP.Web")
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(Path.Combine(candidate, "appsettings.json")))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public static SeedConfigurationValidation TryLoad(string? environmentName, string configurationDirectory)
    {
        var environment = ResolveEnvironmentName(environmentName);
        var fileName = environment.Equals(DevelopmentEnvironment, StringComparison.OrdinalIgnoreCase)
            ? "appsettings.Development.json"
            : environment.Equals(ProductionEnvironment, StringComparison.OrdinalIgnoreCase)
                ? "appsettings.json"
                : null;

        if (fileName is null)
        {
            return SeedConfigurationValidation.Invalid("UnsupportedEnvironment");
        }

        var configurationPath = Path.Combine(configurationDirectory, fileName);
        if (!File.Exists(configurationPath))
        {
            return SeedConfigurationValidation.Invalid("MissingConfigurationFile");
        }

        IConfiguration configuration;
        try
        {
            configuration = new ConfigurationBuilder()
                .AddJsonFile(configurationPath, optional: false, reloadOnChange: false)
                .Build();
        }
        catch (JsonException)
        {
            return SeedConfigurationValidation.Invalid("InvalidConfigurationFile");
        }
        catch (IOException)
        {
            return SeedConfigurationValidation.Invalid("InvalidConfigurationFile");
        }
        catch (UnauthorizedAccessException)
        {
            return SeedConfigurationValidation.Invalid("InvalidConfigurationFile");
        }

        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return SeedConfigurationValidation.Invalid("MissingTargetConnection");
        }

        SqlConnectionStringBuilder connection;
        try
        {
            connection = new SqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            return SeedConfigurationValidation.Invalid("InvalidTargetConnection");
        }

        if (string.IsNullOrWhiteSpace(connection.DataSource) || string.IsNullOrWhiteSpace(connection.InitialCatalog))
        {
            return SeedConfigurationValidation.Invalid("InvalidTargetConnection");
        }

        return SeedConfigurationValidation.Valid(new SeedConfiguration(
            connectionString,
            connection.DataSource,
            connection.InitialCatalog));
    }
}

public sealed record SeedConfigurationValidation(bool IsValid, SeedConfiguration? Configuration, string? ErrorCode)
{
    public static SeedConfigurationValidation Valid(SeedConfiguration configuration)
        => new(true, configuration, null);

    public static SeedConfigurationValidation Invalid(string errorCode)
        => new(false, null, errorCode);
}
