namespace ClothingStoreERP.Application.Backups;

public enum BackupTriggerType
{
    Manual = 0,
    Scheduled = 1
}

public sealed record BackupSettings
{
    public bool Enabled { get; init; }

    public string DailyRunTime { get; init; } = "02:00";

    public int RetentionDays { get; init; } = 30;

    public int MaxBackupsToKeep { get; init; } = 30;

    public string BackupDirectory { get; init; } = string.Empty;

    public string SecondaryDirectory { get; init; } = string.Empty;

    public bool CompressToZip { get; init; } = true;

    public string? LastScheduledRunDate { get; init; }

    public DateTimeOffset? LastBackupAtUtc { get; init; }

    public string? LastBackupFileName { get; init; }

    public bool? LastBackupSucceeded { get; init; }

    public string? LastBackupErrorCode { get; init; }
}

public sealed record UpdateBackupSettingsInput(
    bool Enabled,
    string DailyRunTime,
    int RetentionDays,
    int MaxBackupsToKeep,
    string? BackupDirectory,
    string? SecondaryDirectory,
    bool CompressToZip);

public sealed record BackupFileItem(
    string FileName,
    long SizeBytes,
    DateTimeOffset CreatedAtUtc,
    BackupTriggerType TriggerType,
    string? CreatedBy,
    string DatabaseName,
    bool IsCompressed,
    bool CopiedToSecondary);

public sealed record BackupStorageInfo(
    string DatabaseName,
    string ActiveBackupDirectory,
    string? InstanceDefaultBackupPath,
    string? SqlServerEdition,
    bool SupportsNativeCompression,
    bool DirectoryAccessible,
    string? DirectoryErrorCode,
    int TotalBackupCount,
    long TotalSizeBytes);

public sealed record BackupError(
    string Code,
    string? Detail = null,
    string? Field = null);

public sealed record BackupResult<T>(
    bool Succeeded,
    T? Value = default,
    IReadOnlyList<BackupError>? Errors = null)
{
    public static BackupResult<T> Success(T value) => new(true, value);

    public static BackupResult<T> Failure(string code, string? detail = null, string? field = null) =>
        new(false, default, [new BackupError(code, detail, field)]);

    public static BackupResult<T> Failure(IReadOnlyList<BackupError> errors) =>
        new(false, default, errors);
}

public sealed record BackupExecutionResult(
    BackupFileItem File,
    int DeletedOldBackupsCount,
    bool SecondaryCopyAttempted,
    bool SecondaryCopySucceeded,
    string? SecondaryCopyWarning);

public interface IBackupSettingsStore
{
    Task<BackupSettings> GetAsync(CancellationToken cancellationToken = default);

    Task<BackupResult<BackupSettings>> SaveAsync(
        BackupSettings settings,
        CancellationToken cancellationToken = default);
}

public interface IDatabaseBackupService
{
    Task<BackupStorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BackupFileItem>> ListBackupsAsync(CancellationToken cancellationToken = default);

    Task<BackupResult<BackupExecutionResult>> CreateBackupAsync(
        BackupTriggerType triggerType,
        string? createdBy,
        CancellationToken cancellationToken = default);

    Task<BackupResult<(string FullPath, string FileName, string ContentType)>> GetBackupFileForDownloadAsync(
        string fileName,
        CancellationToken cancellationToken = default);

    Task<BackupResult<bool>> DeleteBackupAsync(
        string fileName,
        CancellationToken cancellationToken = default);

    Task<BackupResult<BackupSettings>> UpdateSettingsAsync(
        UpdateBackupSettingsInput input,
        CancellationToken cancellationToken = default);
}
