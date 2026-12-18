namespace ProjectAtlas.Infrastructure;

public static class AppPaths
{
    private static readonly object SyncRoot = new();
    private static string _dataRoot = DefaultApplicationDirectory;

    public static string DefaultApplicationDirectory =>
        Path.Combine(
            ResolveLocalApplicationData(),
            "ProjectAtlas");

    private static string ResolveLocalApplicationData()
    {
        var environmentPath = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        return string.IsNullOrWhiteSpace(environmentPath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
            : environmentPath;
    }

    public static string ApplicationDirectory
    {
        get
        {
            lock (SyncRoot)
            {
                return _dataRoot;
            }
        }
    }

    public static string DataDirectory => Path.Combine(ApplicationDirectory, "Data");

    public static string LogDirectory => Path.Combine(ApplicationDirectory, "Logs");

    public static string DatabasePath => Path.Combine(DataDirectory, "projectatlas.db");

    public static string BackupsDirectory => Path.Combine(ApplicationDirectory, "Backups");

    public static string SecretsDirectory => Path.Combine(ApplicationDirectory, "Secrets");

    public static void Initialize(string applicationDirectory)
    {
        if (string.IsNullOrWhiteSpace(applicationDirectory))
        {
            throw new ArgumentException("Data directory cannot be empty.", nameof(applicationDirectory));
        }

        var normalized = NormalizePath(applicationDirectory);
        lock (SyncRoot)
        {
            _dataRoot = normalized;
        }
    }

    public static string EnsureDataDirectory()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(SecretsDirectory);
        return DataDirectory;
    }

    public static string NormalizePath(string path)
    {
        var trimmed = path.Trim().Trim('"');
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
    }
}
