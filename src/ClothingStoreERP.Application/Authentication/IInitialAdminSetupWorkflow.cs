namespace ClothingStoreERP.Application.Authentication;

public enum InitialAdminProvisioningOutcome
{
    Created,
    NoOp,
    Conflict,
    InvalidConfiguration,
    Failure
}

public sealed record InitialAdminProvisioningResult(InitialAdminProvisioningOutcome Outcome);

public enum InitialAdminSetupAvailability
{
    Available,
    UsersExist,
    Failure
}

public interface IInitialAdminSetupWorkflow
{
    Task<InitialAdminSetupAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken = default);

    Task<InitialAdminProvisioningResult> ProvisionAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default);
}
