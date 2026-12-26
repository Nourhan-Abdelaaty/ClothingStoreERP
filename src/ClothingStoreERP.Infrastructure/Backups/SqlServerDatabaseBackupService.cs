using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using ClothingStoreERP.Application.Backups;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClothingStoreERP.Infrastructure.Backups;

public sealed class SqlServerDatabaseBackupService : IDatabaseBackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly SemaphoreSlim BackupExecutionLock = new(1, 1);

    private readonly string _connectionString;
    private readonly string _databaseName;
    private readonly string _defaultBackupDirectory;
    private readonly string _manifestFilePath;
    private readonly IBackupSettingsStore _settingsStore;
    private readonly DatabaseBackupOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<SqlServerDatabaseBackupService> _logger;

    public SqlServerDatabaseBackupService(
        string connectionString,
        string defaultBackupDirectory,
        string manifestFilePath,
        IBackupSettingsStore settingsStore,
        IOptions<DatabaseBackupOptions> options,
        TimeProvider timeProvider,
        ILogger<SqlServerDatabaseBackupService> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultBackupDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(manifestFilePath);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _connectionString = connectionString;
        _databaseName = ExtractDatabaseName(connectionString);
        _defaultBackupDirectory = Path.GetFullPath(defaultBackupDirectory);
        _manifestFilePath = manifestFilePath;
        _settingsStore = settingsStore;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<BackupStorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settingsStore.GetAsync(cancellationToken);
        var activeDir = ResolveActiveDirectory(settings);
        var serverInfo = await TryQuerySqlServerInfoAsync(cancellationToken);
        var directoryAccessible = true;
        string? directoryErrorCode = null;
        var count = 0;
        long totalSize = 0;

        try
        {
            if (Directory.Exists(activeDir))
            {
                var files = EnumerateBackupFiles(activeDir);
                count = files.Count;
                totalSize = files.Sum(f => f.Length);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            directoryAccessible = false;
            directoryErrorCode = "DirectoryAccessDenied";
            _logger.LogWarning(ex, "Cannot access backup directory {Directory}", activeDir);
        }

        return new BackupStorageInfo(
            DatabaseName: _databaseName,
            ActiveBackupDirectory: activeDir,
            InstanceDefaultBackupPath: serverInfo.DefaultBackupPath,
            SqlServerEdition: serverInfo.EditionName,
            SupportsNativeCompression: serverInfo.SupportsNativeCompression,
            DirectoryAccessible: directoryAccessible,
            DirectoryErrorCode: directoryErrorCode,
            TotalBackupCount: count,
            TotalSizeBytes: totalSize);
    }

    public async Task<IReadOnlyList<BackupFileItem>> ListBackupsAsync(CancellationToken cancellationToken = default)
    {
        var settings = await _settingsStore.GetAsync(cancellationToken);
        var activeDir = ResolveActiveDirectory(settings);
        var manifest = await LoadManifestAsync(cancellationToken);
        var manifestMap = manifest.ToDictionary(m => m.FileName, StringComparer.OrdinalIgnoreCase);

        if (!Directory.Exists(activeDir))
        {
            return [];
        }

        List<FileInfo> files;
        try
        {
            files = EnumerateBackupFiles(activeDir);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _logger.LogWarning(ex, "Failed to enumerate backup directory {Directory}", activeDir);
            return [];
        }

        var items = new List<BackupFileItem>(files.Count);
        foreach (var file in files)
        {
            if (manifestMap.TryGetValue(file.Name, out var meta))
            {
                items.Add(new BackupFileItem(
                    FileName: file.Name,
                    SizeBytes: file.Length,
                    CreatedAtUtc: meta.CreatedAtUtc,
                    TriggerType: meta.TriggerType,
                    CreatedBy: meta.CreatedBy,
                    DatabaseName: meta.DatabaseName,
                    IsCompressed: meta.IsCompressed || file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase),
                    CopiedToSecondary: meta.CopiedToSecondary));
            }
            else
            {
                items.Add(new BackupFileItem(
                    FileName: file.Name,
                    SizeBytes: file.Length,
                    CreatedAtUtc: new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
                    TriggerType: BackupTriggerType.Manual,
                    CreatedBy: null,
                    DatabaseName: _databaseName,
                    IsCompressed: file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase),
                    CopiedToSecondary: false));
            }
        }

        return items
            .OrderByDescending(i => i.CreatedAtUtc)
            .ThenByDescending(i => i.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<BackupResult<BackupExecutionResult>> CreateBackupAsync(
        BackupTriggerType triggerType,
        string? createdBy,
        CancellationToken cancellationToken = default)
    {
        if (!await BackupExecutionLock.WaitAsync(0, cancellationToken))
        {
            return BackupResult<BackupExecutionResult>.Failure("BackupAlreadyRunning");
        }

        try
        {
            var settings = await _settingsStore.GetAsync(cancellationToken);
            var activeDir = ResolveActiveDirectory(settings);

            try
            {
                Directory.CreateDirectory(activeDir);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or ArgumentException)
            {
                _logger.LogError(ex, "Failed to create backup directory {Directory}", activeDir);
                await RecordLastBackupOutcomeAsync(settings, triggerType, null, false, "DirectoryAccessDenied", cancellationToken);
                return BackupResult<BackupExecutionResult>.Failure("DirectoryAccessDenied", activeDir);
            }

            var nowUtc = _timeProvider.GetUtcNow();
            var bakFileName = DatabaseBackupPathGuard.BuildBackupFileName(_databaseName, nowUtc);
            if (!DatabaseBackupPathGuard.TryResolveSafeFilePath(activeDir, bakFileName, out var bakFullPath))
            {
                await RecordLastBackupOutcomeAsync(settings, triggerType, null, false, "InvalidBackupDirectory", cancellationToken);
                return BackupResult<BackupExecutionResult>.Failure("InvalidBackupDirectory");
            }

            var serverInfo = await TryQuerySqlServerInfoAsync(cancellationToken);
            var useNativeCompression = serverInfo.SupportsNativeCompression;

            try
            {
                await ExecuteSqlBackupAsync(bakFullPath, useNativeCompression, cancellationToken);
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "SQL Server backup failed for database {Database} at {Path} (Error {Number})",
                    _databaseName, bakFullPath, ex.Number);
                var errorCode = ex.Number == 3201 ? "SqlServerWriteDenied" : "SqlBackupFailed";
                await RecordLastBackupOutcomeAsync(settings, triggerType, null, false, errorCode, cancellationToken);
                return BackupResult<BackupExecutionResult>.Failure(errorCode, ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Unexpected error while backing up database {Database}", _databaseName);
                await RecordLastBackupOutcomeAsync(settings, triggerType, null, false, "SqlBackupFailed", cancellationToken);
                return BackupResult<BackupExecutionResult>.Failure("SqlBackupFailed", ex.Message);
            }

            var finalFileName = bakFileName;
            var finalFullPath = bakFullPath;
            var isCompressed = useNativeCompression;

            // On editions without native COMPRESSION (e.g., SQL Server Express), optionally zip the .bak file locally.
            if (!useNativeCompression && settings.CompressToZip && File.Exists(bakFullPath))
            {
                var zipFileName = Path.ChangeExtension(bakFileName, ".zip");
                if (DatabaseBackupPathGuard.TryResolveSafeFilePath(activeDir, zipFileName, out var zipFullPath))
                {
                    try
                    {
                        CompressBackupToZip(bakFullPath, zipFullPath, bakFileName);
                        TryDeleteFile(bakFullPath);
                        finalFileName = zipFileName;
                        finalFullPath = zipFullPath;
                        isCompressed = true;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                    {
                        _logger.LogWarning(ex, "Could not zip backup file {Path}; keeping uncompressed .bak file", bakFullPath);
                        TryDeleteFile(zipFullPath);
                    }
                }
            }

            long sizeBytes = 0;
            try
            {
                if (File.Exists(finalFullPath))
                {
                    sizeBytes = new FileInfo(finalFullPath).Length;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Could not read size for backup file {Path}", finalFullPath);
            }

            var secondaryAttempted = false;
            var secondarySucceeded = false;
            string? secondaryWarning = null;

            if (!string.IsNullOrWhiteSpace(settings.SecondaryDirectory))
            {
                secondaryAttempted = true;
                (secondarySucceeded, secondaryWarning) = TryCopyToSecondaryAndApplyRetention(
                    finalFullPath,
                    finalFileName,
                    settings.SecondaryDirectory,
                    settings.RetentionDays,
                    settings.MaxBackupsToKeep,
                    nowUtc);
            }

            var manifest = await LoadManifestAsync(cancellationToken);
            manifest.RemoveAll(m => m.FileName.Equals(finalFileName, StringComparison.OrdinalIgnoreCase));
            var entry = new BackupManifestEntry(
                FileName: finalFileName,
                CreatedAtUtc: nowUtc,
                TriggerType: triggerType,
                CreatedBy: createdBy,
                DatabaseName: _databaseName,
                IsCompressed: isCompressed,
                CopiedToSecondary: secondarySucceeded);
            manifest.Add(entry);
            await SaveManifestAsync(manifest, cancellationToken);

            var deletedCount = await ApplyPrimaryRetentionAsync(
                activeDir,
                settings.RetentionDays,
                settings.MaxBackupsToKeep,
                nowUtc,
                manifest,
                cancellationToken);

            await RecordLastBackupOutcomeAsync(settings, triggerType, finalFileName, true, null, cancellationToken);

            var fileItem = new BackupFileItem(
                FileName: finalFileName,
                SizeBytes: sizeBytes,
                CreatedAtUtc: nowUtc,
                TriggerType: triggerType,
                CreatedBy: createdBy,
                DatabaseName: _databaseName,
                IsCompressed: isCompressed,
                CopiedToSecondary: secondarySucceeded);

            return BackupResult<BackupExecutionResult>.Success(new BackupExecutionResult(
                File: fileItem,
                DeletedOldBackupsCount: deletedCount,
                SecondaryCopyAttempted: secondaryAttempted,
                SecondaryCopySucceeded: secondarySucceeded,
                SecondaryCopyWarning: secondaryWarning));
        }
        finally
        {
            BackupExecutionLock.Release();
        }
    }

    public async Task<BackupResult<(string FullPath, string FileName, string ContentType)>> GetBackupFileForDownloadAsync(
        string fileName,
        CancellationToken cancellationToken = default)
    {
        if (!DatabaseBackupPathGuard.IsBackupFileName(fileName))
        {
            return BackupResult<(string, string, string)>.Failure("InvalidFileName");
        }

        var settings = await _settingsStore.GetAsync(cancellationToken);
        var activeDir = ResolveActiveDirectory(settings);

        if (!DatabaseBackupPathGuard.TryResolveSafeFilePath(activeDir, fileName, out var fullPath))
        {
            return BackupResult<(string, string, string)>.Failure("InvalidFileName");
        }

        if (!File.Exists(fullPath))
        {
            return BackupResult<(string, string, string)>.Failure("BackupNotFound");
        }

        var contentType = fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            ? "application/zip"
            : "application/octet-stream";

        return BackupResult<(string, string, string)>.Success((fullPath, fileName, contentType));
    }

    public async Task<BackupResult<bool>> DeleteBackupAsync(
        string fileName,
        CancellationToken cancellationToken = default)
    {
        if (!DatabaseBackupPathGuard.IsBackupFileName(fileName))
        {
            return BackupResult<bool>.Failure("InvalidFileName");
        }

        if (!await BackupExecutionLock.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken))
        {
            return BackupResult<bool>.Failure("BackupAlreadyRunning");
        }

        try
        {
            var settings = await _settingsStore.GetAsync(cancellationToken);
            var activeDir = ResolveActiveDirectory(settings);

            if (!DatabaseBackupPathGuard.TryResolveSafeFilePath(activeDir, fileName, out var fullPath))
            {
                return BackupResult<bool>.Failure("InvalidFileName");
            }

            if (!File.Exists(fullPath))
            {
                return BackupResult<bool>.Failure("BackupNotFound");
            }

            try
            {
                File.Delete(fullPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex, "Failed to delete backup file {Path}", fullPath);
                return BackupResult<bool>.Failure("DeleteFailed", ex.Message);
            }

            var manifest = await LoadManifestAsync(cancellationToken);
            manifest.RemoveAll(m => m.FileName.Equals(fileName, StringComparison.OrdinalIgnoreCase));
            await SaveManifestAsync(manifest, cancellationToken);

            return BackupResult<bool>.Success(true);
        }
        finally
        {
            BackupExecutionLock.Release();
        }
    }

    public async Task<BackupResult<BackupSettings>> UpdateSettingsAsync(
        UpdateBackupSettingsInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<BackupError>();

        if (!DatabaseBackupPathGuard.TryParseDailyRunTime(input.DailyRunTime, out var parsedTime))
        {
            errors.Add(new BackupError("InvalidDailyRunTime", Field: nameof(input.DailyRunTime)));
        }

        if (input.RetentionDays < 1 || input.RetentionDays > 3650)
        {
            errors.Add(new BackupError("InvalidRetentionDays", Field: nameof(input.RetentionDays)));
        }

        if (input.MaxBackupsToKeep < 1 || input.MaxBackupsToKeep > 500)
        {
            errors.Add(new BackupError("InvalidMaxBackups", Field: nameof(input.MaxBackupsToKeep)));
        }

        var normalizedPrimary = string.Empty;
        if (!string.IsNullOrWhiteSpace(input.BackupDirectory))
        {
            if (!DatabaseBackupPathGuard.TryNormalizeAbsoluteDirectory(input.BackupDirectory, out normalizedPrimary))
            {
                errors.Add(new BackupError("InvalidBackupDirectory", Field: nameof(input.BackupDirectory)));
            }
        }

        var normalizedSecondary = string.Empty;
        if (!string.IsNullOrWhiteSpace(input.SecondaryDirectory))
        {
            if (!DatabaseBackupPathGuard.TryNormalizeAbsoluteDirectory(input.SecondaryDirectory, out normalizedSecondary))
            {
                errors.Add(new BackupError("InvalidSecondaryDirectory", Field: nameof(input.SecondaryDirectory)));
            }
        }

        if (errors.Count > 0)
        {
            return BackupResult<BackupSettings>.Failure(errors);
        }

        var existing = await _settingsStore.GetAsync(cancellationToken);
        var updated = existing with
        {
            Enabled = input.Enabled,
            DailyRunTime = parsedTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            RetentionDays = input.RetentionDays,
            MaxBackupsToKeep = input.MaxBackupsToKeep,
            BackupDirectory = normalizedPrimary,
            SecondaryDirectory = normalizedSecondary,
            CompressToZip = input.CompressToZip
        };

        return await _settingsStore.SaveAsync(updated, cancellationToken);
    }

    private string ResolveActiveDirectory(BackupSettings settings)
    {
        if (DatabaseBackupPathGuard.TryNormalizeAbsoluteDirectory(settings.BackupDirectory, out var customDir))
        {
            return customDir;
        }

        return _defaultBackupDirectory;
    }

    private async Task ExecuteSqlBackupAsync(
        string bakFullPath,
        bool useNativeCompression,
        CancellationToken cancellationToken)
    {
        var escapedDb = DatabaseBackupPathGuard.EscapeSqlIdentifier(_databaseName);
        var compressionClause = useNativeCompression ? ", COMPRESSION" : string.Empty;
        var sql = $"BACKUP DATABASE {escapedDb} TO DISK = @BackupPath WITH COPY_ONLY, INIT, CHECKSUM{compressionClause};";

        await using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = new SqlCommand(sql, connection)
        {
            CommandTimeout = Math.Max(30, _options.CommandTimeoutSeconds)
        };
        command.Parameters.Add(new SqlParameter("@BackupPath", System.Data.SqlDbType.NVarChar, 4000)
        {
            Value = bakFullPath
        });

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<SqlServerBackupInfo> TryQuerySqlServerInfoAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                CAST(SERVERPROPERTY('Edition') AS NVARCHAR(256)),
                CAST(SERVERPROPERTY('EngineEdition') AS INT),
                CAST(SERVERPROPERTY('InstanceDefaultBackupPath') AS NVARCHAR(1024));
            """;

        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(sql, connection) { CommandTimeout = 10 };
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var edition = reader.IsDBNull(0) ? null : reader.GetString(0);
                var engineEdition = reader.IsDBNull(1) ? (int?)null : reader.GetInt32(1);
                var defaultPath = reader.IsDBNull(2) ? null : reader.GetString(2);

                // EngineEdition 4 = SQL Server Express (does not support native BACKUP WITH COMPRESSION)
                var supportsCompression = engineEdition.HasValue && engineEdition.Value != 4 && engineEdition.Value != 5 && engineEdition.Value != 12;
                return new SqlServerBackupInfo(edition, defaultPath, supportsCompression);
            }
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not query SQL Server edition/backup metadata");
        }

        return new SqlServerBackupInfo(null, null, false);
    }

    private async Task RecordLastBackupOutcomeAsync(
        BackupSettings currentSettings,
        BackupTriggerType triggerType,
        string? fileName,
        bool succeeded,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var updated = currentSettings with
        {
            LastBackupAtUtc = nowUtc,
            LastBackupFileName = fileName ?? currentSettings.LastBackupFileName,
            LastBackupSucceeded = succeeded,
            LastBackupErrorCode = errorCode,
            LastScheduledRunDate = triggerType == BackupTriggerType.Scheduled
                ? nowUtc.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : currentSettings.LastScheduledRunDate
        };

        await _settingsStore.SaveAsync(updated, cancellationToken);
    }

    private async Task<int> ApplyPrimaryRetentionAsync(
        string activeDir,
        int retentionDays,
        int maxBackupsToKeep,
        DateTimeOffset nowUtc,
        List<BackupManifestEntry> manifest,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(activeDir))
        {
            return 0;
        }

        List<FileInfo> files;
        try
        {
            files = EnumerateBackupFiles(activeDir);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return 0;
        }

        var manifestMap = manifest.ToDictionary(m => m.FileName, StringComparer.OrdinalIgnoreCase);
        var items = files
            .Select(f => manifestMap.TryGetValue(f.Name, out var m)
                ? new BackupFileItem(f.Name, f.Length, m.CreatedAtUtc, m.TriggerType, m.CreatedBy, m.DatabaseName, m.IsCompressed, m.CopiedToSecondary)
                : new BackupFileItem(f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero), BackupTriggerType.Manual, null, _databaseName, f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase), false))
            .ToList();

        var expired = DatabaseBackupPathGuard.SelectFilesForRetentionDeletion(items, retentionDays, maxBackupsToKeep, nowUtc);
        var deleted = 0;

        foreach (var candidate in expired)
        {
            if (DatabaseBackupPathGuard.TryResolveSafeFilePath(activeDir, candidate.FileName, out var path) &&
                TryDeleteFile(path))
            {
                manifest.RemoveAll(m => m.FileName.Equals(candidate.FileName, StringComparison.OrdinalIgnoreCase));
                deleted++;
            }
        }

        if (deleted > 0)
        {
            await SaveManifestAsync(manifest, cancellationToken);
        }

        return deleted;
    }

    private (bool Succeeded, string? Warning) TryCopyToSecondaryAndApplyRetention(
        string sourceFullPath,
        string fileName,
        string secondaryDir,
        int retentionDays,
        int maxBackupsToKeep,
        DateTimeOffset nowUtc)
    {
        try
        {
            if (!File.Exists(sourceFullPath))
            {
                return (false, "SourceFileNotAccessible");
            }

            if (!DatabaseBackupPathGuard.TryNormalizeAbsoluteDirectory(secondaryDir, out var normalizedSecondary))
            {
                return (false, "InvalidSecondaryDirectory");
            }

            Directory.CreateDirectory(normalizedSecondary);
            if (!DatabaseBackupPathGuard.TryResolveSafeFilePath(normalizedSecondary, fileName, out var destPath))
            {
                return (false, "InvalidSecondaryDirectory");
            }

            File.Copy(sourceFullPath, destPath, overwrite: true);

            var secondaryFiles = EnumerateBackupFiles(normalizedSecondary)
                .Select(f => new BackupFileItem(
                    f.Name,
                    f.Length,
                    new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero),
                    BackupTriggerType.Manual,
                    null,
                    _databaseName,
                    f.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase),
                    true))
                .ToList();

            var expired = DatabaseBackupPathGuard.SelectFilesForRetentionDeletion(
                secondaryFiles,
                retentionDays,
                maxBackupsToKeep,
                nowUtc);

            foreach (var item in expired)
            {
                if (DatabaseBackupPathGuard.TryResolveSafeFilePath(normalizedSecondary, item.FileName, out var expiredPath))
                {
                    TryDeleteFile(expiredPath);
                }
            }

            return (true, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _logger.LogWarning(ex, "Failed to copy backup {FileName} to secondary directory {Directory}", fileName, secondaryDir);
            return (false, ex.Message);
        }
    }

    private async Task<List<BackupManifestEntry>> LoadManifestAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_manifestFilePath))
            {
                return [];
            }

            var json = await File.ReadAllTextAsync(_manifestFilePath, cancellationToken);
            return JsonSerializer.Deserialize<List<BackupManifestEntry>>(json, JsonOptions) ?? [];
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private async Task SaveManifestAsync(List<BackupManifestEntry> entries, CancellationToken cancellationToken)
    {
        try
        {
            var dir = Path.GetDirectoryName(_manifestFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var tempPath = $"{_manifestFilePath}.{Guid.NewGuid():N}.tmp";
            var json = JsonSerializer.Serialize(entries, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken);
            File.Move(tempPath, _manifestFilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Could not save backup manifest at {Path}", _manifestFilePath);
        }
    }

    private static List<FileInfo> EnumerateBackupFiles(string directory)
    {
        return new DirectoryInfo(directory)
            .EnumerateFiles()
            .Where(f => DatabaseBackupPathGuard.IsBackupFileName(f.Name))
            .ToList();
    }

    private static void CompressBackupToZip(string bakFullPath, string zipFullPath, string entryName)
    {
        using var zipStream = new FileStream(zipFullPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: false);
        archive.CreateEntryFromFile(bakFullPath, entryName, CompressionLevel.Optimal);
    }

    private static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore cleanup failure for individual file
        }

        return false;
    }

    private static string ExtractDatabaseName(string connectionString)
    {
        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);
            return string.IsNullOrWhiteSpace(builder.InitialCatalog) ? "database" : builder.InitialCatalog;
        }
        catch (ArgumentException)
        {
            return "database";
        }
    }

    private sealed record SqlServerBackupInfo(
        string? EditionName,
        string? DefaultBackupPath,
        bool SupportsNativeCompression);

    private sealed record BackupManifestEntry(
        string FileName,
        DateTimeOffset CreatedAtUtc,
        BackupTriggerType TriggerType,
        string? CreatedBy,
        string DatabaseName,
        bool IsCompressed,
        bool CopiedToSecondary);
}
