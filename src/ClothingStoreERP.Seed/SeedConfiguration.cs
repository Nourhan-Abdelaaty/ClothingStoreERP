using Microsoft.Extensions.Configuration;

namespace ClothingStoreERP.Seed;

public sealed record SeedConfiguration(string ConnectionString, string Username, string Password)
{
    public const string ConnectionStringEnvironmentVariable = "AUTH_SEED_CONNECTION_STRING";
    public const string UsernameEnvironmentVariable = "AUTH_SEED_ADMIN_USERNAME";
    public const string PasswordEnvironmentVariable = "AUTH_SEED_ADMIN_PASSWORD";

    public static SeedConfigurationValidation TryLoad(IConfiguration configuration)
    {
        var connectionString = configuration[ConnectionStringEnvironmentVariable];
        var username = configuration[UsernameEnvironmentVariable];
        var password = configuration[PasswordEnvironmentVariable];

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return SeedConfigurationValidation.Invalid("MissingTargetConnection");
        }

        if (string.IsNullOrWhiteSpace(username))
        {
            return SeedConfigurationValidation.Invalid("MissingBootstrapUsername");
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            return SeedConfigurationValidation.Invalid("MissingBootstrapPassword");
        }

        return SeedConfigurationValidation.Valid(new SeedConfiguration(connectionString, username, password));
    }
}

public sealed record SeedConfigurationValidation(bool IsValid, SeedConfiguration? Configuration, string? ErrorCode)
{
    public static SeedConfigurationValidation Valid(SeedConfiguration configuration)
        => new(true, configuration, null);

    public static SeedConfigurationValidation Invalid(string errorCode)
        => new(false, null, errorCode);
}
