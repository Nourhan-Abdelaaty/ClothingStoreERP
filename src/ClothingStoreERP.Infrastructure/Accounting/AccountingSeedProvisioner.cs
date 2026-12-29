using System.Data.Common;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Accounting;

internal sealed class AccountingSeedProvisioner : IAccountingSeedProvisioner
{
    private const string AppLockResource = "ClothingStoreERP:ACC-001:AccountingSeed";
    private const int AppLockTimeoutMs = 30000;

    private readonly ApplicationDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AccountingSeedProvisioner> _logger;

    private sealed record SeedAccountDef(
        string Code,
        string NameEn,
        string NameAr,
        AccountType Type,
        NormalBalance NormalBalance,
        bool IsPostable,
        bool IsSystemAccount,
        string? ParentCode,
        string? MappingKey,
        bool ActiveInV1 = true);

    private static readonly SeedAccountDef[] DefaultAccounts =
    [
        // Assets (1000)
        new("1000", "Assets", "الأصول", AccountType.Asset, NormalBalance.Debit, false, true, null, null),
        new("1100", "Current Assets", "الأصول المتداولة", AccountType.Asset, NormalBalance.Debit, false, true, "1000", null),
        new("1110", "Cash on Hand", "النقدية بالخزينة", AccountType.Asset, NormalBalance.Debit, true, true, "1100", AccountingMappingKeys.CashOnHand),
        new("1111", "Bank Account", "الحساب البنكي", AccountType.Asset, NormalBalance.Debit, true, true, "1100", AccountingMappingKeys.BankTransfer),
        new("1112", "Vodafone Cash", "فودافون كاش", AccountType.Asset, NormalBalance.Debit, true, true, "1100", AccountingMappingKeys.VodafoneCash),
        new("1120", "Accounts Receivable", "العملاء (ذمم مدينة)", AccountType.Asset, NormalBalance.Debit, true, true, "1100", AccountingMappingKeys.AccountsReceivable),
        new("1130", "Merchandise Inventory", "مخزون البضاعة", AccountType.Asset, NormalBalance.Debit, true, true, "1100", AccountingMappingKeys.Inventory),
        new("1140", "Supplier Credits / Advances", "أرصدة ومقدمات الموردين", AccountType.Asset, NormalBalance.Debit, true, true, "1100", AccountingMappingKeys.SupplierCreditReceivable),
        new("1150", "Input VAT Receivable", "ضريبة قيمة مضافة مدخلات", AccountType.Asset, NormalBalance.Debit, true, false, "1100", null, ActiveInV1: false),

        // Liabilities (2000)
        new("2000", "Liabilities", "الالتزامات", AccountType.Liability, NormalBalance.Credit, false, true, null, null),
        new("2100", "Current Liabilities", "الالتزامات المتداولة", AccountType.Liability, NormalBalance.Credit, false, true, "2000", null),
        new("2110", "Accounts Payable", "الموردون (ذمم دائنة)", AccountType.Liability, NormalBalance.Credit, true, true, "2100", AccountingMappingKeys.AccountsPayable),
        new("2120", "Customer Credit Liability", "رصيد ائتمان العملاء", AccountType.Liability, NormalBalance.Credit, true, true, "2100", AccountingMappingKeys.CustomerCreditLiability),
        new("2150", "Output VAT Payable", "ضريبة قيمة مضافة مخرجات", AccountType.Liability, NormalBalance.Credit, true, false, "2100", null, ActiveInV1: false),

        // Equity (3000)
        new("3000", "Equity", "حقوق الملكية", AccountType.Equity, NormalBalance.Credit, false, true, null, null),
        new("3100", "Owner's Capital", "رأس المال", AccountType.Equity, NormalBalance.Credit, true, true, "3000", AccountingMappingKeys.OwnersCapital),
        new("3200", "Retained Earnings", "الأرباح المحتجزة", AccountType.Equity, NormalBalance.Credit, true, true, "3000", AccountingMappingKeys.RetainedEarnings),
        new("3900", "Opening Balance Equity", "أرصدة افتتاحية لحقوق الملكية", AccountType.Equity, NormalBalance.Credit, true, true, "3000", AccountingMappingKeys.OpeningBalanceEquity),

        // Revenue (4000)
        new("4000", "Revenue", "الإيرادات", AccountType.Revenue, NormalBalance.Credit, false, true, null, null),
        new("4100", "Sales Revenue", "إيرادات المبيعات", AccountType.Revenue, NormalBalance.Credit, true, true, "4000", AccountingMappingKeys.SalesRevenue),
        new("4110", "Sales Returns & Allowances", "مردودات ومسموحات المبيعات", AccountType.Revenue, NormalBalance.Debit, true, true, "4000", AccountingMappingKeys.SalesReturns),
        new("4120", "Sales Discounts", "خصومات المبيعات", AccountType.Revenue, NormalBalance.Debit, true, true, "4000", AccountingMappingKeys.SalesDiscounts),

        // Expenses (5000)
        new("5000", "Expenses", "المصروفات", AccountType.Expense, NormalBalance.Debit, false, true, null, null),
        new("5100", "Cost of Goods Sold (COGS)", "تكلفة البضاعة المباعة", AccountType.Expense, NormalBalance.Debit, true, true, "5000", AccountingMappingKeys.Cogs),
        new("5110", "Purchase Discounts Received", "خصم مكتسب مشتريات", AccountType.Expense, NormalBalance.Credit, true, true, "5000", AccountingMappingKeys.PurchaseDiscounts),
        new("5200", "Inventory Adjustments & Write-Offs", "تسويات وهوالك المخزون", AccountType.Expense, NormalBalance.Debit, true, true, "5000", AccountingMappingKeys.InventoryAdjustment),
        new("5210", "Inventory Shrinkage / Shortage", "عجز المخزون", AccountType.Expense, NormalBalance.Debit, true, true, "5000", AccountingMappingKeys.InventoryShortage),
        new("5220", "Inventory Surplus / Gain", "زيادة المخزون", AccountType.Expense, NormalBalance.Credit, true, true, "5000", AccountingMappingKeys.InventorySurplus),
        new("5300", "Operating Expenses", "المصروفات التشغيلية", AccountType.Expense, NormalBalance.Debit, false, true, "5000", null),
        new("5310", "Rent", "الإيجار", AccountType.Expense, NormalBalance.Debit, true, false, "5300", null),
        new("5320", "Electricity & Utilities", "الكهرباء والمياه", AccountType.Expense, NormalBalance.Debit, true, false, "5300", null),
        new("5330", "Transport & Shipping", "النقل والشحن", AccountType.Expense, NormalBalance.Debit, true, false, "5300", null),
        new("5340", "Maintenance & Repairs", "الصيانة والإصلاحات", AccountType.Expense, NormalBalance.Debit, true, false, "5300", null),
        new("5350", "Salaries & Wages", "الرواتب والأجور", AccountType.Expense, NormalBalance.Debit, true, false, "5300", null),
        new("5360", "Other Operating Expenses", "مصروفات تشغيلية أخرى", AccountType.Expense, NormalBalance.Debit, true, false, "5300", null)
    ];

    internal static readonly (string Code, string NameEn, string NameAr)[] DefaultOperatingExpenseAccounts =
    [
        ("5310", "Rent", "الإيجار"),
        ("5320", "Electricity & Utilities", "الكهرباء والمياه"),
        ("5330", "Transport & Shipping", "النقل والشحن"),
        ("5340", "Maintenance & Repairs", "الصيانة والإصلاحات"),
        ("5350", "Salaries & Wages", "الرواتب والأجور"),
        ("5360", "Other Operating Expenses", "مصروفات تشغيلية أخرى")
    ];

    internal static AccountType? GetExpectedAccountTypeForMappingKey(string normalizedMappingKey)
    {
        if (string.IsNullOrWhiteSpace(normalizedMappingKey))
        {
            return null;
        }

        var def = DefaultAccounts.FirstOrDefault(
            d => d.MappingKey is not null
                 && string.Equals(d.MappingKey, normalizedMappingKey.Trim(), StringComparison.OrdinalIgnoreCase));
        return def?.Type;
    }

    internal static NormalBalance? GetExpectedNormalBalanceForMappingKey(string normalizedMappingKey)
    {
        if (string.IsNullOrWhiteSpace(normalizedMappingKey))
        {
            return null;
        }

        var def = DefaultAccounts.FirstOrDefault(
            d => d.MappingKey is not null
                 && string.Equals(d.MappingKey, normalizedMappingKey.Trim(), StringComparison.OrdinalIgnoreCase));
        return def?.NormalBalance;
    }

    public AccountingSeedProvisioner(
        ApplicationDbContext dbContext,
        TimeProvider timeProvider,
        ILogger<AccountingSeedProvisioner> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<AccountingSeedAvailability> CheckAvailabilityAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var hasSettings = await _dbContext.AccountingSettings
                .AsNoTracking()
                .AnyAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);
            var hasAccounts = await _dbContext.Accounts
                .AsNoTracking()
                .AnyAsync(cancellationToken);

            return hasSettings && hasAccounts
                ? AccountingSeedAvailability.AlreadySeeded
                : AccountingSeedAvailability.Available;
        }
        catch (Exception exception) when (exception is OperationCanceledException or DbException or InvalidOperationException)
        {
            _logger.LogError("Accounting seed availability check failed with {ExceptionType}.", exception.GetType().FullName);
            return AccountingSeedAvailability.Failure;
        }
    }

    public async Task<AccountingSeedResult> ProvisionAsync(
        string? performedByUserId = null,
        CancellationToken cancellationToken = default)
    {
        var timestampUtc = _timeProvider.GetUtcNow();
        var fiscalYear = timestampUtc.Year;

        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new AccountingSeedResult(AccountingSeedOutcome.Cancelled);
        }
        catch (Exception exception) when (exception is DbException or InvalidOperationException)
        {
            _logger.LogError("Accounting seed could not begin transaction: {ExceptionType}.", exception.GetType().FullName);
            return new AccountingSeedResult(AccountingSeedOutcome.Failure);
        }

        await using (transaction)
        {
            try
            {
                if (!await AcquireSeedLockAsync(transaction, cancellationToken))
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return new AccountingSeedResult(AccountingSeedOutcome.Conflict);
                }

                // Resolve a valid AspNetUsers.Id actor (caller-supplied or first active Admin user).
                string? actorId = string.IsNullOrWhiteSpace(performedByUserId)
                    ? null
                    : performedByUserId.Trim();

                if (actorId is not null)
                {
                    var exists = await _dbContext.Users
                        .AsNoTracking()
                        .AnyAsync(u => u.Id == actorId, cancellationToken);
                    if (!exists)
                    {
                        actorId = null;
                    }
                }
                else
                {
                    var adminRoleId = await _dbContext.Roles
                        .AsNoTracking()
                        .Where(r => r.NormalizedName == "ADMIN")
                        .Select(r => r.Id)
                        .FirstOrDefaultAsync(cancellationToken);

                    if (adminRoleId is not null)
                    {
                        actorId = await _dbContext.UserRoles
                            .AsNoTracking()
                            .Where(ur => ur.RoleId == adminRoleId)
                            .Join(
                                _dbContext.Users.AsNoTracking().Where(u => u.IsActive),
                                ur => ur.UserId,
                                u => u.Id,
                                (ur, u) => u.Id)
                            .FirstOrDefaultAsync(cancellationToken);
                    }
                }

                if (actorId is null)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return new AccountingSeedResult(AccountingSeedOutcome.Conflict);
                }

                // 1. Chart of Accounts (idempotent by normalized code)
                var existingAccounts = await _dbContext.Accounts
                    .ToDictionaryAsync(a => a.Code.ToUpperInvariant(), cancellationToken);

                var accountsCreated = 0;
                foreach (var def in DefaultAccounts)
                {
                    var key = def.Code.ToUpperInvariant();
                    if (existingAccounts.ContainsKey(key))
                    {
                        continue;
                    }

                    Account? parent = null;
                    if (def.ParentCode is not null && !existingAccounts.TryGetValue(def.ParentCode.ToUpperInvariant(), out parent))
                    {
                        await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return new AccountingSeedResult(AccountingSeedOutcome.Failure);
                    }

                    var account = Account.Create(
                        Guid.NewGuid(),
                        def.Code,
                        def.NameEn,
                        def.NameAr,
                        def.Type,
                        def.NormalBalance,
                        def.IsPostable,
                        def.IsSystemAccount,
                        timestampUtc,
                        actorId,
                        parent?.Id,
                        parent?.AccountType,
                        parent?.IsPostable);

                    if (!def.ActiveInV1 && !def.IsSystemAccount)
                    {
                        account.Deactivate(timestampUtc, actorId);
                    }

                    _dbContext.Accounts.Add(account);
                    existingAccounts[key] = account;
                    accountsCreated++;
                }

                // 2. Account Mappings (idempotent by normalized mapping key)
                var existingMappingKeys = (await _dbContext.AccountMappings
                    .AsNoTracking()
                    .Select(m => EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn))
                    .ToListAsync(cancellationToken))
                    .ToHashSet(StringComparer.Ordinal);

                var mappingsCreated = 0;
                foreach (var def in DefaultAccounts.Where(d => d.MappingKey is not null))
                {
                    var normKey = def.MappingKey!.ToUpperInvariant();
                    if (existingMappingKeys.Contains(normKey))
                    {
                        continue;
                    }

                    var account = existingAccounts[def.Code.ToUpperInvariant()];
                    _dbContext.AccountMappings.Add(AccountMapping.Create(
                        Guid.NewGuid(),
                        def.MappingKey!,
                        account.Id,
                        $"Default mapping for {def.NameEn}",
                        isRequired: true,
                        timestampUtc,
                        actorId));
                    existingMappingKeys.Add(normKey);
                    mappingsCreated++;
                }

                // 3. Accounting Settings (singleton; all module integration flags explicitly false!)
                var settingsCreated = false;
                var settingsExists = await _dbContext.AccountingSettings
                    .AsNoTracking()
                    .AnyAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);

                if (!settingsExists)
                {
                    _dbContext.AccountingSettings.Add(AccountingSettings.CreateDefault(timestampUtc, actorId));
                    settingsCreated = true;
                }

                // 4. Initial Calendar Fiscal Year Periods (ACC-OQ-05: Jan 1 - Dec 31)
                var periodsCreated = 0;
                var hasYearPeriods = await _dbContext.AccountingPeriods
                    .AsNoTracking()
                    .AnyAsync(p => p.FiscalYear == fiscalYear, cancellationToken);

                if (!hasYearPeriods)
                {
                    var (annual, annualLog) = AccountingPeriod.CreateAnnual(Guid.NewGuid(), fiscalYear, timestampUtc, actorId);
                    _dbContext.AccountingPeriods.Add(annual);
                    _dbContext.AccountingPeriodAuditLogs.Add(annualLog);
                    periodsCreated++;

                    for (var month = 1; month <= 12; month++)
                    {
                        var (monthly, monthlyLog) = AccountingPeriod.CreateMonthly(Guid.NewGuid(), fiscalYear, month, annual.Id, timestampUtc, actorId);
                        _dbContext.AccountingPeriods.Add(monthly);
                        _dbContext.AccountingPeriodAuditLogs.Add(monthlyLog);
                        periodsCreated++;
                    }
                }

                if (accountsCreated == 0 && mappingsCreated == 0 && !settingsCreated && periodsCreated == 0)
                {
                    await transaction.CommitAsync(cancellationToken);
                    return new AccountingSeedResult(AccountingSeedOutcome.NoOp);
                }

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return new AccountingSeedResult(
                    AccountingSeedOutcome.Seeded,
                    accountsCreated,
                    mappingsCreated,
                    periodsCreated,
                    settingsCreated);
            }
            catch (OperationCanceledException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return new AccountingSeedResult(AccountingSeedOutcome.Cancelled);
            }
            catch (DbUpdateException ex)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                if (AccountingPostingEngine.FindSqlException(ex) is { Number: 2601 or 2627 })
                {
                    return new AccountingSeedResult(AccountingSeedOutcome.Conflict);
                }

                _logger.LogError("Accounting seed failed with {ExceptionType}.", ex.GetType().FullName);
                return new AccountingSeedResult(AccountingSeedOutcome.Failure);
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                _logger.LogError("Accounting seed failed with {ExceptionType}.", ex.GetType().FullName);
                return new AccountingSeedResult(AccountingSeedOutcome.Failure);
            }
        }
    }

    private async Task<bool> AcquireSeedLockAsync(IDbContextTransaction transaction, CancellationToken cancellationToken)
    {
        if (_dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
            || transaction.GetDbTransaction() is not SqlTransaction sqlTransaction)
        {
            return false;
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
        return rawResult is int returnCode && returnCode >= 0;
    }
}
