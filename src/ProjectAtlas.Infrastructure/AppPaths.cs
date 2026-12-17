namespace ProjectAtlas.Infrastructure;

public static class AppPaths
{
    public static string ApplicationDirectory =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ProjectAtlas");

    public static string DataDirectory => Path.Combine(ApplicationDirectory, "Data");

    public static string LogDirectory => Path.Combine(ApplicationDirectory, "Logs");

    public static string DatabasePath => Path.Combine(DataDirectory, "projectatlas.db");

    public static string BackupsDirectory => Path.Combine(ApplicationDirectory, "Backups");

    public static string EnsureDataDirectory()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(LogDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        return DataDirectory;
    }

    public static string NormalizePath(string path)
    {
        var trimmed = path.Trim().Trim('"');
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
    }
}
