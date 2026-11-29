using System.Data.Common;
using ClothingStoreERP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClothingStoreERP.Infrastructure.Identity;

public enum InitialAdminProvisioningOutcome
{
    Created,
    NoOp,
    Conflict,
    InvalidConfiguration,
    Failure
}

public sealed record InitialAdminProvisioningResult(InitialAdminProvisioningOutcome Outcome);

public sealed class InitialAdminProvisioner
{
    private const string AdminRoleName = "Admin";

    private readonly ApplicationDbContext _dbContext;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IPasswordHasher<ApplicationUser> _passwordHasher;

    public InitialAdminProvisioner(
        ApplicationDbContext dbContext,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IPasswordHasher<ApplicationUser> passwordHasher)
    {
        _dbContext = dbContext;
        _userManager = userManager;
        _roleManager = roleManager;
        _passwordHasher = passwordHasher;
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

        await using IDbContextTransaction transaction =
            await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            if (!await TryAcquireTransactionLockAsync(transaction, cancellationToken))
            {
                await transaction.RollbackAsync(cancellationToken);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
            }

            var existingAdmins = await _userManager.GetUsersInRoleAsync(AdminRoleName);
            if (existingAdmins.Count > 0)
            {
                await transaction.CommitAsync(cancellationToken);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.NoOp);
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
                    await transaction.RollbackAsync(cancellationToken);
                    return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
                }

                adminRole = await _roleManager.FindByNameAsync(AdminRoleName);
                if (adminRole is null)
                {
                    await transaction.RollbackAsync(cancellationToken);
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
                await transaction.RollbackAsync(cancellationToken);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
            }

            var roleAssignmentResult = await _userManager.AddToRoleAsync(user, AdminRoleName);
            if (!roleAssignmentResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
            }

            await transaction.CommitAsync(cancellationToken);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Created);
        }
        catch (OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
        }
        catch (DbException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return new InitialAdminProvisioningResult(InitialAdminProvisioningOutcome.Failure);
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
