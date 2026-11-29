using ClothingStoreERP.Infrastructure.Identity;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.IntegrationTests.Authentication;

public enum ProvisioningFailureStage
{
    None,
    UserCreation,
    RoleAssignment
}

internal sealed class ProvisioningFailureOnce(ProvisioningFailureStage stage)
{
    private int _failurePending = stage == ProvisioningFailureStage.None ? 0 : 1;

    public bool TryFail(ProvisioningFailureStage requestedStage)
        => stage == requestedStage && Interlocked.Exchange(ref _failurePending, 0) == 1;
}

internal sealed class ProvisioningFailureUserManager : UserManager<ApplicationUser>
{
    private readonly ProvisioningFailureOnce _failure;

    public ProvisioningFailureUserManager(
        IUserStore<ApplicationUser> store,
        IOptions<IdentityOptions> optionsAccessor,
        IPasswordHasher<ApplicationUser> passwordHasher,
        IEnumerable<IUserValidator<ApplicationUser>> userValidators,
        IEnumerable<IPasswordValidator<ApplicationUser>> passwordValidators,
        ILookupNormalizer keyNormalizer,
        IdentityErrorDescriber errors,
        IServiceProvider services,
        ILogger<UserManager<ApplicationUser>> logger,
        ProvisioningFailureOnce failure)
        : base(
            store,
            optionsAccessor,
            passwordHasher,
            userValidators,
            passwordValidators,
            keyNormalizer,
            errors,
            services,
            logger)
    {
        _failure = failure;
    }

    public override async Task<IdentityResult> CreateAsync(ApplicationUser user)
    {
        var result = await base.CreateAsync(user);
        return _failure.TryFail(ProvisioningFailureStage.UserCreation) && result.Succeeded
            ? IdentityResult.Failed(new IdentityError { Code = "InjectedCreateFailure", Description = "Injected user-creation failure." })
            : result;
    }

    public override async Task<IdentityResult> AddToRoleAsync(ApplicationUser user, string role)
    {
        var result = await base.AddToRoleAsync(user, role);
        return _failure.TryFail(ProvisioningFailureStage.RoleAssignment) && result.Succeeded
            ? IdentityResult.Failed(new IdentityError { Code = "InjectedRoleAssignmentFailure", Description = "Injected role-assignment failure." })
            : result;
    }
}
