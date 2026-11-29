using ClothingStoreERP.Infrastructure.Identity;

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
            "MissingTargetConnection" => new(2, "Seed configuration rejected: missing target connection."),
            "MissingBootstrapUsername" => new(2, "Seed configuration rejected: missing bootstrap username."),
            "MissingBootstrapPassword" => new(2, "Seed configuration rejected: missing bootstrap password."),
            _ => new(2, "Seed configuration rejected.")
        };

    public static SeedExecutionResult FromException(Exception exception)
        => exception switch
        {
            OperationCanceledException => new(4, "Seed provisioning cancelled."),
            System.Data.Common.DbException => new(4, "Seed provisioning failed due to database connectivity or operation failure."),
            InvalidOperationException => new(4, "Seed provisioning failed due to invalid runtime configuration or host state."),
            _ => new(4, "Seed provisioning failed.")
        };

    public int WriteTo(TextWriter writer)
    {
        writer.WriteLine(Diagnostic);
        return ExitCode;
    }
}
