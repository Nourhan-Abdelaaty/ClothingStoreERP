using System.Data.Common;
using System.Text;
using ClothingStoreERP.Application.Accounting;
using ClothingStoreERP.Domain.Accounting;
using ClothingStoreERP.Domain.Inventory;
using ClothingStoreERP.Domain.Purchasing;
using ClothingStoreERP.Domain.Sales;
using ClothingStoreERP.Infrastructure.Persistence;
using ClothingStoreERP.Infrastructure.Persistence.Configurations.Accounting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace ClothingStoreERP.Infrastructure.Accounting;

internal sealed class AccountingIntegrationSetupWorkflow : IAccountingIntegrationSetupWorkflow
{
    internal const string SettingsAppLockResource = "ClothingStoreERP:ACC-001:AccountingSettings";
    internal const int AppLockTimeoutMs = 30000;
    private const int RecentAuditLogLimit = 10;

    internal const string PurchasingModuleKey = "Purchasing";
    internal const string SalesModuleKey = "Sales";
    internal const string InventoryModuleKey = "Inventory";

    internal static readonly string[] FoundationRequiredMappings =
    [
        AccountingMappingKeys.OpeningBalanceEquity
    ];

    internal static readonly string[] PurchasingRequiredMappings =
    [
        AccountingMappingKeys.Inventory,
        AccountingMappingKeys.AccountsPayable,
        AccountingMappingKeys.PurchaseDiscounts,
        AccountingMappingKeys.SupplierCreditReceivable,
        AccountingMappingKeys.CashOnHand,
        AccountingMappingKeys.BankTransfer,
        AccountingMappingKeys.VodafoneCash
    ];

    internal static readonly string[] SalesRequiredMappings =
    [
        AccountingMappingKeys.AccountsReceivable,
        AccountingMappingKeys.SalesRevenue,
        AccountingMappingKeys.SalesReturns,
        AccountingMappingKeys.SalesDiscounts,
        AccountingMappingKeys.Cogs,
        AccountingMappingKeys.Inventory,
        AccountingMappingKeys.CustomerCreditLiability,
        AccountingMappingKeys.CashOnHand,
        AccountingMappingKeys.BankTransfer,
        AccountingMappingKeys.VodafoneCash
    ];

    internal static readonly string[] InventoryRequiredMappings =
    [
        AccountingMappingKeys.Inventory,
        AccountingMappingKeys.InventoryAdjustment,
        AccountingMappingKeys.InventoryShortage,
        AccountingMappingKeys.InventorySurplus
    ];

    private readonly ApplicationDbContext _dbContext;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AccountingIntegrationSetupWorkflow> _logger;

    public AccountingIntegrationSetupWorkflow(
        ApplicationDbContext dbContext,
        TimeProvider timeProvider,
        ILogger<AccountingIntegrationSetupWorkflow> logger)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _dbContext = dbContext;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<AccountingIntegrationSetupResult<AccountingIntegrationReadinessDto>> GetReadinessAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var readiness = await BuildReadinessAsync(
                _timeProvider.GetUtcNow(),
                includeAuditLogs: true,
                cancellationToken);
            return AccountingIntegrationSetupResult<AccountingIntegrationReadinessDto>.Success(readiness);
        }
        catch (OperationCanceledException)
        {
            return AccountingIntegrationSetupResult<AccountingIntegrationReadinessDto>.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(
                "Accounting integration readiness check failed with {ExceptionType}.",
                ex.GetType().FullName);
            return AccountingIntegrationSetupResult<AccountingIntegrationReadinessDto>.Failure(
                "AccountingIntegrationPersistenceFailure");
        }
    }

    public async Task<AccountingIntegrationSetupResult> UpdateFlagsAsync(
        UpdateAccountingIntegrationFlagsInput input,
        string performedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (string.IsNullOrWhiteSpace(performedByUserId))
        {
            return AccountingIntegrationSetupResult.Forbidden(
                "AdminAuthenticationRequired",
                "An authenticated active Admin user is required.");
        }

        var actorUserId = performedByUserId.Trim();

        if (!input.Confirmed)
        {
            return AccountingIntegrationSetupResult.Validation(
                new AccountingIntegrationSetupError(
                    "ConfirmationRequired",
                    nameof(input.Confirmed),
                    "Explicit confirmation is required before applying accounting integration changes."));
        }

        var normalizedReason = string.IsNullOrWhiteSpace(input.Reason) ? null : input.Reason.Trim();
        if (normalizedReason is not null && normalizedReason.Length > AccountingIntegrationAuditLog.ReasonMaxLength)
        {
            return AccountingIntegrationSetupResult.Validation(
                new AccountingIntegrationSetupError(
                    "ReasonTooLong",
                    nameof(input.Reason),
                    $"Reason cannot exceed {AccountingIntegrationAuditLog.ReasonMaxLength} characters."));
        }

        var configError = ValidateTargetConfiguration(
            input.PurchasingActive,
            input.SalesActive,
            input.InventoryActive,
            currentPurchasingActive: null,
            currentSalesActive: null,
            currentInventoryActive: null);
        if (configError is not null)
        {
            return AccountingIntegrationSetupResult.Validation(configError);
        }

        if (!TryDecodeRowVersion(input.RowVersionBase64, out var expectedRowVersion))
        {
            return AccountingIntegrationSetupResult.Conflict(
                "ConcurrencyConflict",
                nameof(input.RowVersionBase64),
                "Configuration version token is missing or invalid. Reload the page and retry.");
        }

        IDbContextTransaction transaction;
        try
        {
            transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return AccountingIntegrationSetupResult.Cancelled();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException)
        {
            _logger.LogError(
                "Accounting integration setup could not start transaction: {ExceptionType}.",
                ex.GetType().FullName);
            return AccountingIntegrationSetupResult.Failure("AccountingIntegrationPersistenceFailure");
        }

        await using (transaction)
        {
            try
            {
                if (!await AcquireSettingsLockAsync(_dbContext, transaction, cancellationToken))
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingIntegrationSetupResult.Conflict(
                        "SetupLockUnavailable",
                        null,
                        "Could not acquire the exclusive accounting settings lock. Please retry.");
                }

                // Verify actor exists, is active, and belongs to the Admin role inside the transaction.
                var isActiveAdmin = await IsActiveAdminAsync(actorUserId, cancellationToken);
                if (!isActiveAdmin)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingIntegrationSetupResult.Forbidden(
                        "AdminAuthenticationRequired",
                        "An authenticated active Admin user is required.");
                }

                var settings = await _dbContext.AccountingSettings
                    .FirstOrDefaultAsync(s => s.Id == AccountingSettings.SingletonId, cancellationToken);

                if (settings is null)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingIntegrationSetupResult.NotFound(
                        "AccountingSettingsNotFound",
                        "Accounting foundation has not been seeded yet.");
                }

                var currentRowVersion = _dbContext.Entry(settings)
                    .Property<byte[]>(AccountingModelConstants.RowVersionColumn)
                    .CurrentValue;

                if (currentRowVersion is null || !currentRowVersion.AsSpan().SequenceEqual(expectedRowVersion))
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingIntegrationSetupResult.Conflict(
                        "ConcurrencyConflict",
                        nameof(input.RowVersionBase64),
                        "Accounting integration settings were modified concurrently. Reload the page and retry.");
                }

                var targetCheckError = ValidateTargetConfiguration(
                    input.PurchasingActive,
                    input.SalesActive,
                    input.InventoryActive,
                    settings.IsPurchasingIntegrationActive,
                    settings.IsSalesIntegrationActive,
                    settings.IsInventoryIntegrationActive);
                if (targetCheckError is not null)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingIntegrationSetupResult.Validation(targetCheckError);
                }

                if (settings.IsPurchasingIntegrationActive == input.PurchasingActive
                    && settings.IsSalesIntegrationActive == input.SalesActive
                    && settings.IsInventoryIntegrationActive == input.InventoryActive)
                {
                    await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                    _dbContext.ChangeTracker.Clear();
                    return AccountingIntegrationSetupResult.Conflict(
                        "NoChangesRequested",
                        null,
                        "The selected integration state is already active.");
                }

                var timestampUtc = _timeProvider.GetUtcNow();
                var readiness = await BuildReadinessAsync(
                    timestampUtc,
                    includeAuditLogs: false,
                    cancellationToken);

                var isActivating = input.PurchasingActive;
                if (isActivating)
                {
                    if (!readiness.CanActivateAll)
                    {
                        await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return BuildConflictFromCodes(readiness.GlobalActivationBlockingCodes, isActivating: true);
                    }
                }
                else
                {
                    if (!readiness.CanDeactivateAll)
                    {
                        await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                        _dbContext.ChangeTracker.Clear();
                        return BuildConflictFromCodes(readiness.GlobalDeactivationBlockingCodes, isActivating: false);
                    }
                }

                var prevP = settings.IsPurchasingIntegrationActive;
                var prevS = settings.IsSalesIntegrationActive;
                var prevI = settings.IsInventoryIntegrationActive;

                settings.SetIntegrationFlags(
                    input.PurchasingActive,
                    input.SalesActive,
                    input.InventoryActive,
                    timestampUtc,
                    actorUserId);

                var summary = BuildReadinessSummary(readiness, isActivating);
                var auditLog = AccountingIntegrationAuditLog.Create(
                    prevP,
                    prevS,
                    prevI,
                    input.PurchasingActive,
                    input.SalesActive,
                    input.InventoryActive,
                    settings.CutoverDate,
                    summary,
                    timestampUtc,
                    actorUserId,
                    normalizedReason);

                _dbContext.AccountingIntegrationAuditLogs.Add(auditLog);

                await _dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return AccountingIntegrationSetupResult.Success();
            }
            catch (OperationCanceledException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return AccountingIntegrationSetupResult.Cancelled();
            }
            catch (DbUpdateConcurrencyException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                return AccountingIntegrationSetupResult.Conflict(
                    "ConcurrencyConflict",
                    nameof(input.RowVersionBase64),
                    "Accounting integration settings were modified concurrently. Reload the page and retry.");
            }
            catch (Exception ex) when (ex is DbException or InvalidOperationException or ArgumentException)
            {
                await AccountingPostingEngine.RollbackSafelyAsync(transaction);
                _dbContext.ChangeTracker.Clear();
                _logger.LogError(
                    "Accounting integration setup update failed with {ExceptionType}.",
                    ex.GetType().FullName);
                return AccountingIntegrationSetupResult.Failure("AccountingIntegrationPersistenceFailure");
            }
        }
    }

    internal static async Task<bool> AcquireSettingsLockAsync(
        ApplicationDbContext dbContext,
        IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (dbContext.Database.GetDbConnection() is not SqlConnection sqlConnection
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
        command.Parameters.Add(new SqlParameter("@resource", SettingsAppLockResource));
        command.Parameters.Add(new SqlParameter("@lockTimeout", AppLockTimeoutMs));

        var rawResult = await command.ExecuteScalarAsync(cancellationToken);
        return rawResult is int returnCode && returnCode >= 0;
    }

    internal static AccountingIntegrationSetupError? ValidateTargetConfiguration(
        bool purchasingActive,
        bool salesActive,
        bool inventoryActive,
        bool? currentPurchasingActive,
        bool? currentSalesActive,
        bool? currentInventoryActive)
    {
        if (!inventoryActive && (purchasingActive || salesActive))
        {
            return new AccountingIntegrationSetupError(
                "CannotDisableInventoryWhileOthersActive",
                null,
                "Inventory integration cannot be disabled while Purchasing or Sales integration is active.");
        }

        if (currentInventoryActive == true
            && !inventoryActive
            && (currentPurchasingActive == true || currentSalesActive == true)
            && (purchasingActive || salesActive))
        {
            return new AccountingIntegrationSetupError(
                "CannotDisableInventoryWhileOthersActive",
                null,
                "Inventory integration cannot be disabled while Purchasing or Sales integration is active.");
        }

        if (purchasingActive != salesActive || salesActive != inventoryActive)
        {
            return new AccountingIntegrationSetupError(
                "MixedIntegrationStateNotAllowed",
                null,
                "Mixed integration states are not allowed. All three modules must be either active or inactive.");
        }

        return null;
    }

    internal static IReadOnlyList<string> EvaluateActivationBlockers(
        bool hasSettingsRow,
        bool hasCutoverDate,
        bool cutoverAnnualPeriodOpen,
        bool cutoverMonthlyPeriodOpen,
        bool currentAnnualPeriodOpen,
        bool currentMonthlyPeriodOpen,
        IReadOnlyList<AccountingIntegrationMappingIssueDto> foundationMappingIssues,
        IReadOnlyList<AccountingIntegrationModuleStatusDto> modules)
    {
        var codes = new List<string>();
        if (!hasSettingsRow)
        {
            codes.Add("AccountingSettingsNotFound");
            return codes;
        }

        if (!hasCutoverDate)
        {
            codes.Add("CutoverDateRequired");
        }
        else if (!cutoverAnnualPeriodOpen || !cutoverMonthlyPeriodOpen)
        {
            codes.Add("CutoverPeriodNotOpen");
        }

        if (!currentAnnualPeriodOpen || !currentMonthlyPeriodOpen)
        {
            codes.Add("CurrentPeriodNotOpen");
        }

        if (foundationMappingIssues.Count > 0)
        {
            codes.Add("FoundationMappingsInvalid");
        }

        foreach (var module in modules)
        {
            foreach (var code in module.BlockingCodes)
            {
                if (!codes.Contains(code, StringComparer.Ordinal))
                {
                    codes.Add(code);
                }
            }
        }

        return codes;
    }

    internal static IReadOnlyList<string> EvaluateDeactivationBlockers(
        bool hasSettingsRow,
        IReadOnlyList<AccountingIntegrationModuleStatusDto> modules)
    {
        var codes = new List<string>();
        if (!hasSettingsRow)
        {
            codes.Add("AccountingSettingsNotFound");
            return codes;
        }

        if (modules.Any(m => m.PostedJournalEntryCount > 0))
        {
            codes.Add("IntegrationJournalEntriesExist");
        }

        if (modules.Any(m => m.PostCutoverDocumentCount > 0))
        {
            codes.Add("PostCutoverActivityExists");
        }

        return codes;
    }

    internal static string BuildReadinessSummary(
        AccountingIntegrationReadinessDto readiness,
        bool isActivating)
    {
        var sb = new StringBuilder();
        sb.Append(isActivating ? "Activation" : "Deactivation");
        sb.Append($" | CutoverDate={(readiness.CutoverDate?.ToString("yyyy-MM-dd") ?? "none")}");
        sb.Append($" | CutoverPeriodOpen={readiness.CutoverAnnualPeriodOpen && readiness.CutoverMonthlyPeriodOpen}");
        sb.Append($" | CurrentPeriodOpen={readiness.CurrentAnnualPeriodOpen && readiness.CurrentMonthlyPeriodOpen}");
        sb.Append($" | FoundationMappingIssues={readiness.FoundationMappingIssues.Count}");

        foreach (var m in readiness.Modules)
        {
            sb.Append($" | {m.ModuleKey}:JE={m.PostedJournalEntryCount},Docs={m.OperationalDocumentCount},PostCutover={m.PostCutoverDocumentCount},MapIssues={m.MappingIssues.Count}");
        }

        return sb.ToString();
    }

    private async Task<bool> IsActiveAdminAsync(string userId, CancellationToken cancellationToken)
    {
        var adminRoleId = await _dbContext.Roles
            .AsNoTracking()
            .Where(r => r.NormalizedName == "ADMIN")
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (adminRoleId is null)
        {
            return false;
        }

        return await _dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive)
            .Join(
                _dbContext.UserRoles.AsNoTracking().Where(ur => ur.RoleId == adminRoleId),
                u => u.Id,
                ur => ur.UserId,
                (u, _) => u.Id)
            .AnyAsync(cancellationToken);
    }

    private async Task<AccountingIntegrationReadinessDto> BuildReadinessAsync(
        DateTimeOffset nowUtc,
        bool includeAuditLogs,
        CancellationToken cancellationToken)
    {
        var currentUtcDate = DateOnly.FromDateTime(nowUtc.UtcDateTime);

        var settingsRow = await _dbContext.AccountingSettings
            .AsNoTracking()
            .Where(s => s.Id == AccountingSettings.SingletonId)
            .Select(s => new
            {
                Settings = s,
                RowVersion = EF.Property<byte[]>(s, AccountingModelConstants.RowVersionColumn)
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (settingsRow is null)
        {
            return new AccountingIntegrationReadinessDto(
                HasSettingsRow: false,
                CutoverDate: null,
                HasCutoverDate: false,
                CutoverAnnualPeriodOpen: false,
                CutoverMonthlyPeriodOpen: false,
                CurrentUtcDate: currentUtcDate,
                CurrentAnnualPeriodOpen: false,
                CurrentMonthlyPeriodOpen: false,
                IsPurchasingActive: false,
                IsSalesActive: false,
                IsInventoryActive: false,
                RowVersionBase64: string.Empty,
                FoundationMappingIssues: [],
                Modules: [],
                GlobalActivationBlockingCodes: ["AccountingSettingsNotFound"],
                GlobalDeactivationBlockingCodes: ["AccountingSettingsNotFound"],
                CanActivateAll: false,
                CanDeactivateAll: false,
                RecentAuditLogs: []);
        }

        var settings = settingsRow.Settings;
        var rowVersionBase64 = settingsRow.RowVersion is { Length: > 0 }
            ? Convert.ToBase64String(settingsRow.RowVersion)
            : string.Empty;

        // Periods
        var cutoverDate = settings.CutoverDate;
        var (cutoverAnnualOpen, cutoverMonthlyOpen) = cutoverDate.HasValue
            ? await CheckPeriodOpenAsync(cutoverDate.Value, cancellationToken)
            : (false, false);

        var (currentAnnualOpen, currentMonthlyOpen) = await CheckPeriodOpenAsync(currentUtcDate, cancellationToken);

        // Account mappings & accounts
        var mappings = await _dbContext.AccountMappings
            .AsNoTracking()
            .Select(m => new
            {
                NormalizedKey = EF.Property<string>(m, AccountingModelConstants.NormalizedMappingKeyColumn),
                m.AccountId
            })
            .ToListAsync(cancellationToken);

        var mappingDict = mappings.ToDictionary(m => m.NormalizedKey, m => m.AccountId, StringComparer.Ordinal);
        var mappedAccountIds = mappingDict.Values.Distinct().ToList();
        var accountDict = await _dbContext.Accounts
            .AsNoTracking()
            .Where(a => mappedAccountIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, cancellationToken);

        IReadOnlyList<AccountingIntegrationMappingIssueDto> CheckMappings(IEnumerable<string> keys)
        {
            var issues = new List<AccountingIntegrationMappingIssueDto>();
            foreach (var rawKey in keys)
            {
                var key = rawKey.Trim().ToUpperInvariant();
                if (!mappingDict.TryGetValue(key, out var accountId))
                {
                    issues.Add(new AccountingIntegrationMappingIssueDto(key, "MappingMissing"));
                    continue;
                }

                if (!accountDict.TryGetValue(accountId, out var account))
                {
                    issues.Add(new AccountingIntegrationMappingIssueDto(key, "AccountMissing"));
                    continue;
                }

                if (!account.IsActive)
                {
                    issues.Add(new AccountingIntegrationMappingIssueDto(key, "AccountInactive"));
                    continue;
                }

                if (!account.IsPostable)
                {
                    issues.Add(new AccountingIntegrationMappingIssueDto(key, "AccountNonPostable"));
                }
            }

            return issues;
        }

        var foundationMappingIssues = CheckMappings(FoundationRequiredMappings);

        // Posted JE counts by SourceModule
        var jeCounts = await _dbContext.JournalEntries
            .AsNoTracking()
            .Where(e => e.Status == JournalEntryStatus.Posted
                        && e.SourceModule != null
                        && (e.SourceModule == PurchasingModuleKey
                            || e.SourceModule == SalesModuleKey
                            || e.SourceModule == InventoryModuleKey))
            .GroupBy(e => e.SourceModule!)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, StringComparer.Ordinal, cancellationToken);

        // Module operational docs
        var purchasingDocs = await GetPurchasingDocumentSummariesAsync(cutoverDate, cancellationToken);
        var salesDocs = await GetSalesDocumentSummariesAsync(cutoverDate, cancellationToken);
        var inventoryDocs = await GetInventoryDocumentSummariesAsync(cutoverDate, cancellationToken);

        var purchasingStatus = BuildModuleStatus(
            PurchasingModuleKey,
            settings.IsPurchasingIntegrationActive,
            jeCounts.GetValueOrDefault(PurchasingModuleKey),
            purchasingDocs,
            CheckMappings(PurchasingRequiredMappings));

        var salesStatus = BuildModuleStatus(
            SalesModuleKey,
            settings.IsSalesIntegrationActive,
            jeCounts.GetValueOrDefault(SalesModuleKey),
            salesDocs,
            CheckMappings(SalesRequiredMappings));

        var inventoryStatus = BuildModuleStatus(
            InventoryModuleKey,
            settings.IsInventoryIntegrationActive,
            jeCounts.GetValueOrDefault(InventoryModuleKey),
            inventoryDocs,
            CheckMappings(InventoryRequiredMappings));

        var modules = new[] { purchasingStatus, salesStatus, inventoryStatus };

        var activationBlockers = EvaluateActivationBlockers(
            hasSettingsRow: true,
            hasCutoverDate: cutoverDate.HasValue,
            cutoverAnnualPeriodOpen: cutoverAnnualOpen,
            cutoverMonthlyPeriodOpen: cutoverMonthlyOpen,
            currentAnnualPeriodOpen: currentAnnualOpen,
            currentMonthlyPeriodOpen: currentMonthlyOpen,
            foundationMappingIssues: foundationMappingIssues,
            modules: modules);

        var deactivationBlockers = EvaluateDeactivationBlockers(
            hasSettingsRow: true,
            modules: modules);

        IReadOnlyList<AccountingIntegrationAuditLogDto> auditLogs = [];
        if (includeAuditLogs)
        {
            auditLogs = await _dbContext.AccountingIntegrationAuditLogs
                .AsNoTracking()
                .OrderByDescending(l => l.PerformedAtUtc)
                .Take(RecentAuditLogLimit)
                .Select(l => new AccountingIntegrationAuditLogDto(
                    l.Id,
                    (int)l.Action,
                    l.PreviousPurchasingActive,
                    l.PreviousSalesActive,
                    l.PreviousInventoryActive,
                    l.NewPurchasingActive,
                    l.NewSalesActive,
                    l.NewInventoryActive,
                    l.CutoverDateSnapshot,
                    l.ReadinessSummary,
                    l.Reason,
                    l.PerformedAtUtc,
                    l.PerformedByUserId))
                .ToListAsync(cancellationToken);
        }

        return new AccountingIntegrationReadinessDto(
            HasSettingsRow: true,
            CutoverDate: cutoverDate,
            HasCutoverDate: cutoverDate.HasValue,
            CutoverAnnualPeriodOpen: cutoverAnnualOpen,
            CutoverMonthlyPeriodOpen: cutoverMonthlyOpen,
            CurrentUtcDate: currentUtcDate,
            CurrentAnnualPeriodOpen: currentAnnualOpen,
            CurrentMonthlyPeriodOpen: currentMonthlyOpen,
            IsPurchasingActive: settings.IsPurchasingIntegrationActive,
            IsSalesActive: settings.IsSalesIntegrationActive,
            IsInventoryActive: settings.IsInventoryIntegrationActive,
            RowVersionBase64: rowVersionBase64,
            FoundationMappingIssues: foundationMappingIssues,
            Modules: modules,
            GlobalActivationBlockingCodes: activationBlockers,
            GlobalDeactivationBlockingCodes: deactivationBlockers,
            CanActivateAll: activationBlockers.Count == 0,
            CanDeactivateAll: deactivationBlockers.Count == 0,
            RecentAuditLogs: auditLogs);
    }

    private async Task<(bool AnnualOpen, bool MonthlyOpen)> CheckPeriodOpenAsync(
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var monthly = await _dbContext.AccountingPeriods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.FiscalYear == date.Year && p.Month == date.Month,
                cancellationToken);

        if (monthly is null)
        {
            return (false, false);
        }

        var annual = monthly.ParentAnnualPeriodId.HasValue
            ? await _dbContext.AccountingPeriods
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == monthly.ParentAnnualPeriodId.Value, cancellationToken)
            : await _dbContext.AccountingPeriods
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.FiscalYear == date.Year && p.Month == null, cancellationToken);

        return (annual?.IsOpen == true, monthly.IsOpen);
    }

    private static AccountingIntegrationModuleStatusDto BuildModuleStatus(
        string moduleKey,
        bool isActive,
        int postedJeCount,
        IReadOnlyList<AccountingIntegrationDocumentSummaryDto> breakdown,
        IReadOnlyList<AccountingIntegrationMappingIssueDto> mappingIssues)
    {
        var totalDocs = breakdown.Sum(b => b.Count);
        var postCutoverDocs = breakdown.Sum(b => b.PostCutoverCount);
        var nonEmpty = breakdown.Where(b => b.Count > 0).ToList();
        DateOnly? earliest = nonEmpty.Where(b => b.EarliestDate.HasValue).Select(b => b.EarliestDate!.Value).DefaultIfEmpty().Min();
        if (nonEmpty.All(b => !b.EarliestDate.HasValue))
        {
            earliest = null;
        }

        DateOnly? latest = nonEmpty.Where(b => b.LatestDate.HasValue).Select(b => b.LatestDate!.Value).DefaultIfEmpty().Max();
        if (nonEmpty.All(b => !b.LatestDate.HasValue))
        {
            latest = null;
        }

        var blockingCodes = new List<string>();
        if (mappingIssues.Count > 0)
        {
            blockingCodes.Add($"{moduleKey}MappingsInvalid");
        }

        if (totalDocs > 0)
        {
            blockingCodes.Add($"{moduleKey}DocumentsExist");
        }

        return new AccountingIntegrationModuleStatusDto(
            moduleKey,
            isActive,
            postedJeCount,
            totalDocs,
            earliest,
            latest,
            postCutoverDocs,
            breakdown,
            mappingIssues,
            blockingCodes.Count == 0,
            blockingCodes);
    }

    private async Task<IReadOnlyList<AccountingIntegrationDocumentSummaryDto>> GetPurchasingDocumentSummariesAsync(
        DateOnly? cutoverDate,
        CancellationToken cancellationToken)
    {
        var invoices = await _dbContext.PurchaseInvoices.AsNoTracking()
            .Where(i => i.Status == PurchaseInvoiceStatus.Approved)
            .Select(i => i.InvoiceDate)
            .ToListAsync(cancellationToken);

        var payments = await _dbContext.SupplierPayments.AsNoTracking()
            .Select(p => p.PaymentDate)
            .ToListAsync(cancellationToken);

        var returns = await _dbContext.PurchaseReturns.AsNoTracking()
            .Where(r => r.Status == PurchaseReturnStatus.Approved)
            .Select(r => r.ReturnDate)
            .ToListAsync(cancellationToken);

        var creditDates = (await _dbContext.SupplierCreditEntries.AsNoTracking()
            .Select(c => c.OccurredAtUtc)
            .ToListAsync(cancellationToken))
            .Select(d => DateOnly.FromDateTime(d.UtcDateTime))
            .ToList();

        var refunds = await _dbContext.SupplierRefunds.AsNoTracking()
            .Select(r => r.RefundDate)
            .ToListAsync(cancellationToken);

        return
        [
            Summarize("PurchaseInvoices", invoices, cutoverDate),
            Summarize("SupplierPayments", payments, cutoverDate),
            Summarize("PurchaseReturns", returns, cutoverDate),
            Summarize("SupplierCreditEntries", creditDates, cutoverDate),
            Summarize("SupplierRefunds", refunds, cutoverDate)
        ];
    }

    private async Task<IReadOnlyList<AccountingIntegrationDocumentSummaryDto>> GetSalesDocumentSummariesAsync(
        DateOnly? cutoverDate,
        CancellationToken cancellationToken)
    {
        var invoices = await _dbContext.SalesInvoices.AsNoTracking()
            .Where(i => i.Status == SalesInvoiceStatus.Approved)
            .Select(i => i.InvoiceDate)
            .ToListAsync(cancellationToken);

        var payments = await _dbContext.SalesPayments.AsNoTracking()
            .Select(p => p.PaymentDate)
            .ToListAsync(cancellationToken);

        var returns = await _dbContext.SalesReturns.AsNoTracking()
            .Where(r => r.Status == SalesReturnStatus.Approved)
            .Select(r => r.ReturnDate)
            .ToListAsync(cancellationToken);

        var creditDates = (await _dbContext.CustomerCreditEntries.AsNoTracking()
            .Select(c => c.OccurredAtUtc)
            .ToListAsync(cancellationToken))
            .Select(d => DateOnly.FromDateTime(d.UtcDateTime))
            .ToList();

        return
        [
            Summarize("SalesInvoices", invoices, cutoverDate),
            Summarize("SalesPayments", payments, cutoverDate),
            Summarize("SalesReturns", returns, cutoverDate),
            Summarize("CustomerCreditEntries", creditDates, cutoverDate)
        ];
    }

    private async Task<IReadOnlyList<AccountingIntegrationDocumentSummaryDto>> GetInventoryDocumentSummariesAsync(
        DateOnly? cutoverDate,
        CancellationToken cancellationToken)
    {
        var adjustmentDates = (await _dbContext.StockMovements.AsNoTracking()
            .Where(m => m.SourceType == StockMovementSource.ManualAdjustment)
            .Select(m => m.OccurredAtUtc)
            .ToListAsync(cancellationToken))
            .Select(d => DateOnly.FromDateTime(d.UtcDateTime))
            .ToList();

        var stocktakeDates = (await _dbContext.StocktakeSessions.AsNoTracking()
            .Where(s => s.Status == StocktakeStatus.Posted)
            .Select(s => s.PostedAtUtc ?? s.StartedAtUtc)
            .ToListAsync(cancellationToken))
            .Select(d => DateOnly.FromDateTime(d.UtcDateTime))
            .ToList();

        var openingBalanceDates = (await _dbContext.OpeningBalanceBatches.AsNoTracking()
            .Select(b => b.PostedAtUtc)
            .ToListAsync(cancellationToken))
            .Select(d => DateOnly.FromDateTime(d.UtcDateTime))
            .ToList();

        return
        [
            Summarize("ManualAdjustments", adjustmentDates, cutoverDate),
            Summarize("PostedStocktakes", stocktakeDates, cutoverDate),
            Summarize("OpeningBalanceBatches", openingBalanceDates, cutoverDate)
        ];
    }

    private static AccountingIntegrationDocumentSummaryDto Summarize(
        string documentType,
        IReadOnlyList<DateOnly> dates,
        DateOnly? cutoverDate)
    {
        if (dates.Count == 0)
        {
            return new AccountingIntegrationDocumentSummaryDto(documentType, 0, null, null, 0);
        }

        var earliest = dates.Min();
        var latest = dates.Max();
        var postCutover = cutoverDate.HasValue
            ? dates.Count(d => d >= cutoverDate.Value)
            : 0;

        return new AccountingIntegrationDocumentSummaryDto(documentType, dates.Count, earliest, latest, postCutover);
    }

    private static AccountingIntegrationSetupResult BuildConflictFromCodes(
        IReadOnlyList<string> codes,
        bool isActivating)
    {
        var errors = codes
            .Select(code => new AccountingIntegrationSetupError(
                code,
                null,
                isActivating
                    ? $"Activation blocked: {code}."
                    : $"Deactivation blocked: {code}."))
            .ToArray();

        return new AccountingIntegrationSetupResult(AccountingIntegrationSetupOutcome.Conflict, errors);
    }

    private static bool TryDecodeRowVersion(string? rowVersionBase64, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(rowVersionBase64))
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(rowVersionBase64.Trim());
            return bytes.Length > 0;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
