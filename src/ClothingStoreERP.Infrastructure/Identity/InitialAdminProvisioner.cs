using System.Data.Common;
using System.Text;
using System.Text.RegularExpressions;
using ClothingStoreERP.Application.Authentication;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Identity;

public sealed class InitialAdminProvisioner : IInitialAdminSetupWorkflow
{
    private const string AdminRoleName = "Admin";

    private readonly ApplicationDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IPasswordHasher<ApplicationUser> _passwordHasher;
    private readonly ILogger<InitialAdminProvisioner> _logger;

    public InitialAdminProvisioner(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IPasswordHasher<ApplicationUser> passwordHasher,
        ILogger<InitialAdminProvisioner> logger)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _passwordHasher = passwordHasher;
        _logger = logger;
    }

    public async Task<InitialAdminSetupAvailability> CheckAvailabilityAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _dbContext.Users.AnyAsync(cancellationToken)
                ? InitialAdminSetupAvailability.UsersExist
                : InitialAdminSetupAvailability.Available;
        }
        catch (OperationCanceledException exception)
        {
            LogAvailabilityFailure(exception);
            return InitialAdminSetupAvailability.Failure;
        }
        catch (DbException exception)
        {
            LogAvailabilityFailure(exception);
            return InitialAdminSetupAvailability.Failure;
        }
        catch (DbUpdateException exception)
        {
            LogAvailabilityFailure(exception);
            return InitialAdminSetupAvailability.Failure;
        }
        catch (InvalidOperationException exception)
        {
            LogAvailabilityFailure(exception);
            return InitialAdminSetupAvailability.Failure;
        }
    }

    private void LogAvailabilityFailure(Exception exception)
    {
        _logger.LogError(
            "Initial setup availability check failed. Exception type: {ExceptionType}; message: {ExceptionMessage}; inner exceptions: {InnerExceptionDetails}",
            exception.GetType().FullName,
            RedactSensitiveValues(exception.Message),
            GetInnerExceptionDetails(exception.InnerException));
    }

    private static string GetInnerExceptionDetails(Exception? exception)
    {
        if (exception is null)
        {
            return "none";
        }

        var details = new StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (details.Length > 0)
            {
                details.Append(" --> ");
            }

            details.Append(current.GetType().FullName)
                .Append(": ")
                .Append(RedactSensitiveValues(current.Message));
        }

        return details.ToString();
    }

    private static string RedactSensitiveValues(string message)
    {
        var redacted = Regex.Replace(
            message,
            @"(?i)\b(password|pwd|user\s*id|uid|access\s*token|token)\s*[:=]\s*(?:""[^""]*""|'[^']*'|[^;\s,]+)",
            "$1=<redacted>");

        return Regex.Replace(
            redacted,
            @"(?i)(login failed for user\s+)(?:'[^']*'|""[^""]*""|[^\s.]+)",
            "$1<redacted>");
    }

    public async Task<InitialAdminProvisioningResult> ProvisionAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.InvalidConfiguration);
        }

        await using var transaction = await TryBeginTransactionAsync(cancellationToken);
        if (transaction is null)
        {
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
        }

        try
        {
            if (!await TryAcquireTransactionLockAsync(transaction, cancellationToken))
            {
                await RollbackSafelyAsync(transaction);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
            }

            var existingAdmins = await _userManager.GetUsersInRoleAsync(AdminRoleName);
            if (existingAdmins.Count > 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.NoOp);
            }

            if (await _dbContext.Users.AnyAsync(cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Conflict);
            }

            var usernameOwner = await _userManager.FindByNameAsync(username);
            if (usernameOwner is not null)
            {
                await transaction.CommitAsync(cancellationToken);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Conflict);
            }

            var adminRole = await _roleManager.FindByNameAsync(AdminRoleName);
            if (adminRole is null)
            {
                var roleResult = await _roleManager.CreateAsync(new IdentityRole(AdminRoleName));
                if (!roleResult.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
                }

                adminRole = await _roleManager.FindByNameAsync(AdminRoleName);
                if (adminRole is null)
                {
                    await RollbackSafelyAsync(transaction);
                    return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
                }
            }

            var user = new ApplicationUser
            {
                UserName = username,
                IsActive = true
            };
            user.PasswordHash = _passwordHasher.HashPassword(user, password);

            var createResult = await _userManager.CreateAsync(user);
            if (!createResult.Succeeded)
            {
                await RollbackSafelyAsync(transaction);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
            }

            var roleAssignmentResult = await _userManager.AddToRoleAsync(user, AdminRoleName);
            if (!roleAssignmentResult.Succeeded)
            {
                await RollbackSafelyAsync(transaction);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
            }

            await transaction.CommitAsync(cancellationToken);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Created);
        }
        catch (OperationCanceledException)
        {
            await RollbackSafelyAsync(transaction);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
        }
        catch (DbException)
        {
            await RollbackSafelyAsync(transaction);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
        }
        catch (DbUpdateException)
        {
            await RollbackSafelyAsync(transaction);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
        }
        catch (InvalidOperationException)
        {
            await RollbackSafelyAsync(transaction);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
        }
    }

    private async Task<IDbContextTransaction?> TryBeginTransactionAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (DbException)
        {
            return null;
        }
        catch (DbUpdateException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static async Task RollbackSafelyAsync(IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
        }
        catch (DbException)
        {
        }
        catch (DbUpdateException)
        {
        }
        catch (InvalidOperationException)
        {
        }
    }

    private async Task<bool> TryAcquireTransactionLockAsync(
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection)
        {
            return false;
        }

        await using var command = sqlConnection.CreateCommand();
        command.Transaction = transaction.GetDbTransaction() as SqlTransaction;
        command.CommandText = """
            DECLARE @result int;
            EXEC @result = sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = @lockTimeout;
            SELECT @result;
            """;
        command.Parameters.Add(new SqlParameter("@resource", "ClothingStoreERP:AUTH-002:InitialAdmin"));
        command.Parameters.Add(new SqlParameter("@lockTimeout", 30000));

        var result = await command.ExecuteScalarAsync(cancellationToken);
        return result is int lockResult && lockResult >= 0;
    }
}
