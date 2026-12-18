using Serilog;

namespace ProjectAtlas.Infrastructure.Logging;

public static class AppLog
{
    private static bool _initialized;

    public static void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        AppPaths.EnsureDataDirectory();
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(AppPaths.LogDirectory, "projectatlas-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true)
            .CreateLogger();
        _initialized = true;
    }

    public static void Error(Exception exception, string message) =>
        Log.Error(exception, message);

    public static void Information(string message) =>
        Log.Information(message);

    public static void Warning(string message) =>
        Log.Warning(message);

    public static void CloseAndFlush() =>
        Log.CloseAndFlush();
}
