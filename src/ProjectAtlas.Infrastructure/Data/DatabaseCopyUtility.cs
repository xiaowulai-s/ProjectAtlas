using Microsoft.Data.Sqlite;

namespace ProjectAtlas.Infrastructure.Data;

internal static class DatabaseCopyUtility
{
    public const int CurrentSchemaVersion = 7;

    public static async Task BackupDatabaseAsync(
        string sourcePath,
        string destinationPath,
        bool overwrite,
        CancellationToken cancellationToken = default)
    {
        var sourceFullPath = Path.GetFullPath(sourcePath);
        var destinationFullPath = Path.GetFullPath(destinationPath);
        if (!File.Exists(sourceFullPath))
        {
            throw new FileNotFoundException("Source database was not found.", sourceFullPath);
        }

        var directory = Path.GetDirectoryName(destinationFullPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        if (File.Exists(destinationFullPath))
        {
            if (!overwrite)
            {
                throw new IOException($"Destination database already exists: {destinationFullPath}");
            }
        }

        SqliteConnection.ClearAllPools();
        await using var source = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = sourceFullPath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString());
        await source.OpenAsync(cancellationToken);
        await using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = destinationFullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString());
        await destination.OpenAsync(cancellationToken);
        source.BackupDatabase(destination);
    }

    public static async Task<(bool IsValid, int SchemaVersion, string Message)> ValidateDatabaseAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(databasePath))
        {
            return (false, 0, "数据库文件不存在。");
        }

        try
        {
            await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Path.GetFullPath(databasePath),
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString());
            await connection.OpenAsync(cancellationToken);

            await using (var integrity = connection.CreateCommand())
            {
                integrity.CommandText = "PRAGMA integrity_check;";
                var result = Convert.ToString(await integrity.ExecuteScalarAsync(cancellationToken));
                if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                {
                    return (false, 0, $"数据库完整性检查失败：{result}");
                }
            }

            await using var version = connection.CreateCommand();
            version.CommandText = "SELECT value FROM app_meta WHERE key = 'schema_version';";
            var value = Convert.ToString(await version.ExecuteScalarAsync(cancellationToken));
            if (!int.TryParse(value, out var schemaVersion) || schemaVersion <= 0)
            {
                return (false, 0, "数据库缺少有效的 schema_version。");
            }

            if (schemaVersion > CurrentSchemaVersion)
            {
                return (
                    false,
                    schemaVersion,
                    $"数据库版本 {schemaVersion} 高于当前程序支持的版本 {CurrentSchemaVersion}。");
            }

            return (true, schemaVersion, "数据库文件有效。");
        }
        catch (Exception exception)
        {
            return (false, 0, $"数据库文件无法读取：{exception.Message}");
        }
    }
}
