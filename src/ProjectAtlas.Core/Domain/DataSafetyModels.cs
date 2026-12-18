namespace ProjectAtlas.Core.Domain;

public sealed class BackupPolicy
{
    public const int DefaultIntervalHours = 24;
    public const int DefaultRetentionCount = 7;

    public bool IsAutomaticEnabled { get; set; } = true;
    public int IntervalHours { get; set; } = DefaultIntervalHours;
    public int RetentionCount { get; set; } = DefaultRetentionCount;
}

public sealed class BackupFileInfo
{
    public string Path { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public string SizeDisplay => SizeBytes switch
    {
        >= 1024 * 1024 => $"{SizeBytes / 1024d / 1024d:F1} MB",
        >= 1024 => $"{SizeBytes / 1024d:F1} KB",
        _ => $"{SizeBytes} B"
    };
}

public sealed class BackupValidationResult
{
    public bool IsValid { get; init; }
    public int SchemaVersion { get; init; }
    public string Message { get; init; } = string.Empty;

    public static BackupValidationResult Success(int schemaVersion) =>
        new()
        {
            IsValid = true,
            SchemaVersion = schemaVersion,
            Message = "备份文件有效。"
        };

    public static BackupValidationResult Failure(string message) =>
        new()
        {
            IsValid = false,
            Message = message
        };
}

public sealed class BackupOperationResult
{
    public bool Succeeded { get; init; }
    public string? BackupPath { get; init; }
    public string Message { get; init; } = string.Empty;
    public IReadOnlyList<BackupFileInfo> Backups { get; init; } = [];
}

public sealed class DataDirectoryStartupResult
{
    public string ActiveDataDirectory { get; init; } = string.Empty;
    public string? Notice { get; init; }
}
