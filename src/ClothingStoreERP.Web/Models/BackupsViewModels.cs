using System.ComponentModel.DataAnnotations;
using ClothingStoreERP.Application.Backups;

namespace ClothingStoreERP.Web.Models;

public sealed class BackupsIndexViewModel
{
    public BackupStorageInfo StorageInfo { get; init; } = new(
        DatabaseName: string.Empty,
        ActiveBackupDirectory: string.Empty,
        InstanceDefaultBackupPath: null,
        SqlServerEdition: null,
        SupportsNativeCompression: false,
        DirectoryAccessible: true,
        DirectoryErrorCode: null,
        TotalBackupCount: 0,
        TotalSizeBytes: 0);

    public BackupSettings CurrentSettings { get; init; } = new();

    public IReadOnlyList<BackupFileItem> Backups { get; init; } = [];

    public BackupSettingsFormViewModel SettingsForm { get; init; } = new();
}

public sealed class BackupSettingsFormViewModel
{
    public bool Enabled { get; set; }

    [Required]
    [RegularExpression(@"^([01]?\d|2[0-3]):[0-5]\d$", ErrorMessage = "Backups_Error_InvalidDailyRunTime")]
    public string DailyRunTime { get; set; } = "02:00";

    [Range(1, 3650, ErrorMessage = "Backups_Error_InvalidRetentionDays")]
    public int RetentionDays { get; set; } = 30;

    [Range(1, 500, ErrorMessage = "Backups_Error_InvalidMaxBackups")]
    public int MaxBackupsToKeep { get; set; } = 30;

    [MaxLength(500)]
    public string? BackupDirectory { get; set; }

    [MaxLength(500)]
    public string? SecondaryDirectory { get; set; }

    public bool CompressToZip { get; set; } = true;
}
