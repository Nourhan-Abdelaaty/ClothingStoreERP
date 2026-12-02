using ClothingStoreERP.Application.Authentication;

namespace ClothingStoreERP.Seed;

public sealed record SeedExecutionResult(int ExitCode, string Diagnostic)
{
    public static SeedExecutionResult FromProvisioningOutcome(InitialAdminProvisioningOutcome outcome)
        => outcome switch
        {
            InitialAdminProvisioningOutcome.Created => new(0, "Initial Admin created."),
            InitialAdminProvisioningOutcome.NoOp => new(1, "Initial Admin already provisioned; no changes made."),
            InitialAdminProvisioningOutcome.Conflict => new(3, "Initial Admin provisioning conflict; no changes made."),
            InitialAdminProvisioningOutcome.InvalidConfiguration => new(2, "Seed configuration rejected."),
            InitialAdminProvisioningOutcome.Failure => new(4, "Initial Admin provisioning failed."),
            _ => new(4, "Initial Admin provisioning returned an unknown outcome.")
        };

    public static SeedExecutionResult ForConfigurationError(string errorCode)
        => errorCode switch
        {
            "MissingWebConfigurationDirectory" => new(2, "Seed could not locate the Web configuration directory."),
            "MissingConfigurationFile" => new(2, "Required environment-specific appsettings file is missing."),
            "InvalidConfigurationFile" => new(2, "Environment-specific appsettings file is invalid or unreadable."),
            "MissingTargetConnection" => new(2, "Seed configuration rejected: missing ConnectionStrings:DefaultConnection."),
            "InvalidTargetConnection" => new(2, "Seed configuration rejected: connection string must identify a SQL Server and database."),
            "UnsupportedEnvironment" => new(2, "Seed supports only the Development and Production environments."),
            _ => new(2, "Seed configuration rejected.")
        };

    public static SeedExecutionResult Cancelled()
        => new(5, "Seed cancelled; no changes made.");

    public static SeedExecutionResult FromException(Exception exception)
        => exception switch
        {
            OperationCanceledException => new(4, "Seed provisioning cancelled."),
            System.Data.Common.DbException => new(4, "Seed provisioning failed due to database connectivity or operation failure."),
            InvalidOperationException => new(4, "Seed provisioning failed due to invalid runtime configuration or service state."),
            _ => new(4, "Seed provisioning failed.")
        };

    public int WriteTo(TextWriter writer)
    {
        writer.WriteLine(Diagnostic);
        return ExitCode;
    }
}
