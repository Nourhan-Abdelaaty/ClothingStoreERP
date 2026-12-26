using System.Data.Common;
using ClothingStoreERP.Application.Inventory;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Inventory;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Inventory;

internal sealed class DefaultWarehouseProvisioner : IDefaultWarehouseSetupWorkflow
{
    public const string DefaultWarehouseCode = "MAIN";
    public const string DefaultWarehouseName = "المخزن الرئيسي";
    internal const string AppLockResource = "ClothingStoreERP:INV-001:DefaultWarehouse";
    private const int AppLockTimeoutMs = 30000;

    private readonly ApplicationDbContext _dbContext;
    private readonly ILogger<DefaultWarehouseProvisioner> _logger;

    public DefaultWarehouseProvisioner(
        ApplicationDbContext dbContext,
        ILogger<DefaultWarehouseProvisioner> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<DefaultWarehouseSetupAvailability> CheckAvailabilityAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var exists = await _dbContext.Warehouses
                .AsNoTracking()
                .AnyAsync(warehouse => warehouse.IsDefault && warehouse.IsActive, cancellationToken);

            return exists
                ? DefaultWarehouseSetupAvailability.Exists
                : DefaultWarehouseSetupAvailability.Available;
        }
        catch (Exception exception) when (exception is OperationCanceledException or DbException or InvalidOperationException)
        {
            _logger.LogError(
                "Default warehouse availability check failed with {ExceptionType}.",
                exception.GetType().FullName);
            return DefaultWarehouseSetupAvailability.Failure;
        }
    }

    public async Task<DefaultWarehouseProvisioningResult> ProvisionAsync(
        CancellationToken cancellationToken = default)
    {
        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _logger.LogError(
                "Default warehouse provisioning could not begin a transaction: {ExceptionType}.",
                exception.GetType().FullName);
            return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Failure);
        }

        await using (transaction)
        {
            try
            {
                var lockResult = await AcquireDefaultWarehouseLockAsync(transaction, cancellationToken);
                if (lockResult.Outcome != InventoryOutcome.Succeeded)
                {
                    await RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return MapLockOutcome(lockResult.Outcome);
                }

                var hasDefault = await _dbContext.Warehouses
                    .AsNoTracking()
                    .AnyAsync(warehouse => warehouse.IsDefault, cancellationToken);

                if (hasDefault)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.NoOp);
                }

                var normalizedCode = DefaultWarehouseCode.ToUpperInvariant();
                var codeExists = await _dbContext.Warehouses
                    .AsNoTracking()
                    .AnyAsync(
                        warehouse => EF.Property<string>(warehouse, InventoryModelConstants.NormalizedCodeColumn) == normalizedCode,
                        cancellationToken);

                if (codeExists)
                {
                    await RollbackSafelyAsync(transaction);
                    return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Conflict);
                }

                var adminUserId = await ResolveInitialAdminUserIdAsync(cancellationToken);

                var warehouse = Warehouse.Create(
                    DefaultWarehouseCode,
                    DefaultWarehouseName,
                    isDefault: true,
                    isActive: true,
                    responsibleUserId: adminUserId);

                _dbContext.Warehouses.Add(warehouse);
                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Created);
            }
            catch (OperationCanceledException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Cancelled);
            }
            catch (DbUpdateException exception)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                if (FindSqlException(exception) is { Number: 2601 or 2627 })
                {
                    return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Conflict);
                }

                _logger.LogError(
                    "Default warehouse provisioning failed with {ExceptionType}.",
                    exception.GetType().FullName);
                return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Failure);
            }
            catch (Exception exception) when (exception is DbException or InvalidOperationException)
            {
                await RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                _logger.LogError(
                    "Default warehouse provisioning failed with {ExceptionType}.",
                    exception.GetType().FullName);
                return new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Failure);
            }
        }
    }

    internal static DefaultWarehouseProvisioningResult MapLockOutcome(InventoryOutcome outcome)
        => outcome switch
        {
            InventoryOutcome.Cancelled => new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Cancelled),
            InventoryOutcome.Conflict => new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Conflict),
            _ => new DefaultWarehouseProvisioningResult(DefaultWarehouseProvisioningOutcome.Failure)
        };

    private async Task<string?> ResolveInitialAdminUserIdAsync(CancellationToken cancellationToken)
    {
        var adminRoleId = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName == "ADMIN")
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (adminRoleId is null)
        {
            return null;
        }

        return await _dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.RoleId == adminRoleId)
            .Join(
                _dbContext.Users.AsNoTracking().Where(u => u.IsActive),
                ur => ur.UserId,
                u => u.Id,
                (ur, u) => u.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<InventoryResult> AcquireDefaultWarehouseLockAsync(
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return InventoryResult.Failure("LockFailed", "SQL Server transaction is required for default warehouse locking.");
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
        command.Parameters.Add(new SqlParameter("@resource", AppLockResource));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        return InventoryStore.MapAppLockResult(rawResult);
    }

    private static SqlException? FindSqlException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is SqlException sqlException)
            {
                return sqlException;
            }
        }

        return null;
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
        catch (InvalidOperationException)
        {
        }
    }
}
