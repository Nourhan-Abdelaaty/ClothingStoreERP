namespace ClothingStoreERP.Infrastructure.Backups;

public sealed class DatabaseBackupOptions
{
    public const string SectionName = "DatabaseBackup";

    public bool Enabled { get; set; }

    public string DailyRunTime { get; set; } = "02:00";

    public int RetentionDays { get; set; } = 30;

    public int MaxBackupsToKeep { get; set; } = 30;

    public string Directory { get; set; } = string.Empty;

    public string SecondaryDirectory { get; set; } = string.Empty;

    public bool CompressToZip { get; set; } = true;

    public string SettingsFilePath { get; set; } = string.Empty;

    public int CommandTimeoutSeconds { get; set; } = 300;
}
