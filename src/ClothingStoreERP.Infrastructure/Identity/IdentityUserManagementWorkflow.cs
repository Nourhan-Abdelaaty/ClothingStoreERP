using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Identity;

internal sealed class IdentityUserManagementWorkflow : IUserManagementWorkflow
{
    private const string AdminRole = "Admin";
    private const string ActiveAdminsLockResource = "ClothingStoreERP:Identity:ActiveAdmins";
    private const int AppLockTimeoutMs = 30000;

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ApplicationDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<IdentityUserManagementWorkflow> _logger;

    public IdentityUserManagementWorkflow(
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext dbContext,
        TimeProvider timeProvider,
        ILogger<IdentityUserManagementWorkflow> logger)
    {
        ArgumentNullException.ThrowIfNull(userManager);
        ArgumentNullException.ThrowIfNull(roleManager);
        ArgumentNullException.ThrowIfNull(signInManager);
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _userManager = userManager;
        _roleManager = roleManager;
        _signInManager = signInManager;
        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<UserManagementResult> ChangeOwnPasswordAsync(
        string userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(userId))
        {
            return UserManagementResult.NotFound();
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.IsActive)
        {
            return UserManagementResult.NotFound();
        }

        var result = await _userManager.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            return MapIdentityFailure(result.Errors);
        }

        // Refresh the current user's sign-in cookie with the rotated security stamp so they remain signed in
        // while stale sessions on other browsers expire at the next SecurityStampValidator check (5 min).
        await _signInManager.RefreshSignInAsync(user);
        _logger.LogInformation("Authenticated user changed their own password.");
        return UserManagementResult.Success();
    }

    public async Task<UserManagementResult<IReadOnlyList<UserSummaryResult>>> GetUsersAsync(
        CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var users = await _dbContext.Users
            .AsNoTracking()
            .OrderBy(u => u.UserName)
            .ToListAsync(cancellationToken);

        var adminRoleId = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName == AdminRole.ToUpperInvariant())
            .Select(r => r.Id)
            .SingleOrDefaultAsync(cancellationToken);

        var adminUserIds = adminRoleId is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : (await _dbContext.UserRoles
                .AsNoTracking()
                .Where(ur => ur.RoleId == adminRoleId)
                .Select(ur => ur.UserId)
                .ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.Ordinal);

        var summaries = users
            .Select(u => ToSummary(u, adminUserIds.Contains(u.Id), now))
            .ToList();

        return UserManagementResult<IReadOnlyList<UserSummaryResult>>.Success(summaries);
    }

    public async Task<UserManagementResult<UserSummaryResult>> GetUserAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return UserManagementResult<UserSummaryResult>.NotFound();
        }

        var user = await _dbContext.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

        if (user is null)
        {
            return UserManagementResult<UserSummaryResult>.NotFound();
        }

        var isAdmin = await _userManager.IsInRoleAsync(user, AdminRole);
        return UserManagementResult<UserSummaryResult>.Success(
            ToSummary(user, isAdmin, _timeProvider.GetUtcNow()));
    }

    public async Task<UserManagementResult<string>> CreateAdminUserAsync(
        CreateAdminUserInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        var userName = input.UserName?.Trim() ?? string.Empty;
        var email = input.Email?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrWhiteSpace(email))
        {
            return UserManagementResult<string>.Validation(
                new UserManagementError("ValidationRequired"));
        }

        if (!await _roleManager.RoleExistsAsync(AdminRole))
        {
            _logger.LogError("Cannot create Admin user because the '{Role}' role does not exist.", AdminRole);
            return UserManagementResult<string>.Failure("RoleMissing");
        }

        var existingByName = await _userManager.FindByNameAsync(userName);
        if (existingByName is not null)
        {
            return UserManagementResult<string>.Conflict("DuplicateUserName", nameof(input.UserName));
        }

        var existingByEmail = await _userManager.FindByEmailAsync(email);
        if (existingByEmail is not null)
        {
            return UserManagementResult<string>.Conflict("DuplicateEmail", nameof(input.Email));
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = email,
            EmailConfirmed = false,
            IsActive = true
        };

        var createResult = await _userManager.CreateAsync(user, input.Password);
        if (!createResult.Succeeded)
        {
            var mapped = MapIdentityFailure(createResult.Errors);
            return new UserManagementResult<string>(mapped.Outcome, null, mapped.Errors);
        }

        var roleResult = await _userManager.AddToRoleAsync(user, AdminRole);
        if (!roleResult.Succeeded)
        {
            // Compensating delete prevents leaving behind a role-less orphaned account.
            await _userManager.DeleteAsync(user);
            _logger.LogError("Role assignment failed during user creation; newly created user was removed.");
            return UserManagementResult<string>.Failure("RoleMissing");
        }

        _logger.LogInformation("Admin user account created.");
        return UserManagementResult<string>.Success(user.Id);
    }

    public async Task<UserManagementResult> SetUserActiveAsync(
        string targetUserId,
        bool isActive,
        string currentUserId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetUserId))
        {
            return UserManagementResult.NotFound();
        }

        if (!isActive && string.Equals(targetUserId, currentUserId, StringComparison.Ordinal))
        {
            return UserManagementResult.ForbiddenRule("SelfDeactivation");
        }

        if (!isActive)
        {
            var strategy = _dbContext.Database.CreateExecutionStrategy();
            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

                // Serialize all active-Admin deactivations via SQL Server transaction-owned app lock
                // so two concurrent requests can never both read activeAdminCount >= 2 and leave 0 active Admins.
                var lockResult = await AcquireActiveAdminsLockAsync(transaction, cancellationToken);
                if (!lockResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return lockResult;
                }

                var target = await _dbContext.Users.SingleOrDefaultAsync(u => u.Id == targetUserId, cancellationToken);
                if (target is null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return UserManagementResult.NotFound();
                }

                if (!target.IsActive)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return UserManagementResult.Success();
                }

                var isTargetAdmin = await IsUserInAdminRoleAsync(target.Id, cancellationToken);
                if (isTargetAdmin)
                {
                    var activeAdminCount = await CountActiveAdminsAsync(cancellationToken);
                    if (activeAdminCount <= 1)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        return UserManagementResult.ForbiddenRule("LastActiveAdmin");
                    }
                }

                target.IsActive = false;
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                _logger.LogInformation("User account deactivated.");
                return UserManagementResult.Success();
            });
        }

        var activateTarget = await _userManager.FindByIdAsync(targetUserId);
        if (activateTarget is null)
        {
            return UserManagementResult.NotFound();
        }

        if (!activateTarget.IsActive)
        {
            activateTarget.IsActive = true;
            var updateResult = await _userManager.UpdateAsync(activateTarget);
            if (!updateResult.Succeeded)
            {
                return MapIdentityFailure(updateResult.Errors);
            }
            _logger.LogInformation("User account activated.");
        }

        return UserManagementResult.Success();
    }

    public async Task<UserManagementResult> ResetPasswordAsync(
        ResetUserPasswordInput input,
        string currentUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(input.UserId))
        {
            return UserManagementResult.NotFound();
        }

        if (string.Equals(input.UserId, currentUserId, StringComparison.Ordinal))
        {
            return UserManagementResult.ForbiddenRule("UseChangePasswordForSelf");
        }

        var user = await _userManager.FindByIdAsync(input.UserId);
        if (user is null)
        {
            return UserManagementResult.NotFound();
        }

        // Standard ASP.NET Core Identity password-reset token flow (in-process only; never exposed to browser or logs).
        // Note: UserManager.ResetPasswordAsync rotates the security stamp internally, so existing sessions
        // invalidate at the next SecurityStampValidator check (configured to 5 minutes).
        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var resetResult = await _userManager.ResetPasswordAsync(user, resetToken, input.NewPassword);
        if (!resetResult.Succeeded)
        {
            return MapIdentityFailure(resetResult.Errors);
        }

        if (input.UnlockAccount && user.LockoutEnd.HasValue && user.LockoutEnd.Value > _timeProvider.GetUtcNow())
        {
            var unlockResult = await _userManager.SetLockoutEndDateAsync(user, null);
            if (!unlockResult.Succeeded)
            {
                _logger.LogError("Password reset succeeded, but clearing lockout end date failed.");
                return UserManagementResult.Failure("UnlockFailed");
            }

            var resetCountResult = await _userManager.ResetAccessFailedCountAsync(user);
            if (!resetCountResult.Succeeded)
            {
                _logger.LogError("Password reset succeeded, but resetting access failed count failed.");
                return UserManagementResult.Failure("UnlockFailed");
            }
        }

        _logger.LogInformation("Admin completed in-process password reset for a user account.");
        return UserManagementResult.Success();
    }

    private async Task<UserManagementResult> AcquireActiveAdminsLockAsync(
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return UserManagementResult.Failure("LockFailed", "SQL Server transaction is required for locking.");
        }

        await using var command = sqlConnection.CreateCommand();
        command.Transaction = sqlTransaction;
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = @lockTimeout;
            SELECT @result;
            """;
        command.Parameters.Add(new SqlParameter("@resource", ActiveAdminsLockResource));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        var code = rawResult is int intCode ? intCode : Convert.ToInt32(rawResult);
        return code >= 0
            ? UserManagementResult.Success()
            : UserManagementResult.Conflict("LockTimeout", null, "Could not acquire lock due to concurrent activity. Please retry.");
    }

    private async Task<bool> IsUserInAdminRoleAsync(string userId, CancellationToken cancellationToken)
    {
        return await (
            from ur in _dbContext.UserRoles.AsNoTracking()
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            where ur.UserId == userId && r.NormalizedName == AdminRole.ToUpperInvariant()
            select ur.UserId)
            .AnyAsync(cancellationToken);
    }

    private async Task<int> CountActiveAdminsAsync(CancellationToken cancellationToken)
    {
        return await (
            from ur in _dbContext.UserRoles.AsNoTracking()
            join r in _dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
            join u in _dbContext.Users.AsNoTracking() on ur.UserId equals u.Id
            where r.NormalizedName == AdminRole.ToUpperInvariant() && u.IsActive
            select u.Id)
            .Distinct()
            .CountAsync(cancellationToken);
    }

    private static UserSummaryResult ToSummary(ApplicationUser user, bool isAdmin, DateTimeOffset nowUtc)
    {
        var isLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd.Value > nowUtc;
        return new UserSummaryResult(
            user.Id,
            user.UserName ?? string.Empty,
            user.Email,
            user.IsActive,
            isLockedOut,
            isLockedOut ? user.LockoutEnd : null,
            isAdmin);
    }

    private static UserManagementResult MapIdentityFailure(IEnumerable<IdentityError> errors)
    {
        var mapped = new List<UserManagementError>();
        foreach (var error in errors)
        {
            var (code, field) = error.Code switch
            {
                "PasswordMismatch" => ("PasswordMismatch", "CurrentPassword"),
                "DuplicateUserName" => ("DuplicateUserName", "UserName"),
                "DuplicateEmail" => ("DuplicateEmail", "Email"),
                "PasswordTooShort" or "PasswordRequiresUpper" or "PasswordRequiresLower"
                    or "PasswordRequiresDigit" or "PasswordRequiresNonAlphanumeric"
                    or "PasswordRequiresUniqueChars" => ("PasswordPolicy", "NewPassword"),
                _ => ("Generic", (string?)null)
            };

            if (!mapped.Any(e => e.Code == code && e.Field == field))
            {
                mapped.Add(new UserManagementError(code, field));
            }
        }

        if (mapped.Count == 0)
        {
            return UserManagementResult.Failure();
        }

        var hasConflict = mapped.Any(e => e.Code is "DuplicateUserName" or "DuplicateEmail");
        return new UserManagementResult(
            hasConflict ? UserManagementOutcome.Conflict : UserManagementOutcome.ValidationFailed,
            mapped);
    }
}
