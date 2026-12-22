namespace ClothingStoreERP.Application.Accounting;

public enum AccountingSeedAvailability
{
    Available,
    AlreadySeeded,
    Failure
}

public enum AccountingSeedOutcome
{
    Seeded,
    NoOp,
    Conflict,
    Failure,
    Cancelled
}

public sealed record AccountingSeedResult(
    AccountingSeedOutcome Outcome,
    int AccountsCreated = 0,
    int MappingsCreated = 0,
    int PeriodsCreated = 0,
    bool SettingsCreated = false);

/// <summary>
/// Explicit opt-in seed contract for Accounting Foundation defaults
/// (Chart of Accounts, Account Mappings, Accounting Settings with integration flags false,
/// and initial calendar fiscal year periods). Invoked exclusively from /seed POST.
/// </summary>
public interface IAccountingSeedProvisioner
{
    Task<AccountingSeedAvailability> CheckAvailabilityAsync(
        CancellationToken cancellationToken = default);

    Task<AccountingSeedResult> ProvisionAsync(
        string? performedByUserId = null,
        CancellationToken cancellationToken = default);
}
