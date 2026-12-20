namespace ClothingStoreERP.Application.Inventory;

public enum DefaultWarehouseSetupAvailability
{
    Available,
    Exists,
    Failure
}

public enum DefaultWarehouseProvisioningOutcome
{
    Created,
    NoOp,
    Conflict,
    Failure,
    Cancelled
}

public sealed record DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome Outcome);

public interface IDefaultWarehouseSetupWorkflow
{
    Task<DefaultWarehouseSetupAvailability> CheckAvailabilityAsync(
        CancellationToken cancellationToken = default);

    Task<DefaultWarehouseProvisioningResult> ProvisionAsync(
        CancellationToken cancellationToken = default);
}
