using System.Windows;
using System.IO;
using Microsoft.Extensions.DependencyInjection;
using ProjectAtlas.App.Services;
using ProjectAtlas.App.ViewModels;
using ProjectAtlas.Core.Abstractions;
using ProjectAtlas.Infrastructure;
using ProjectAtlas.Infrastructure.Data;
using ProjectAtlas.Infrastructure.Export;
using ProjectAtlas.Infrastructure.FileSystem;
using ProjectAtlas.Infrastructure.GitHub;
using ProjectAtlas.Infrastructure.Logging;
using ProjectAtlas.Infrastructure.Scanning;
using ProjectAtlas.Infrastructure.Security;

namespace ProjectAtlas.App;

public partial class App : Application
{
    private readonly SingleInstanceGuard _singleInstance = new();
    private ServiceProvider? _serviceProvider;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (!_singleInstance.TryAcquire())
        {
            MessageBox.Show(
                "Project Atlas is already running.",
                "Project Atlas",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        try
        {
            var dataDirectoryService = new DataDirectoryService(AppPaths.DefaultApplicationDirectory);
            var startupResult = await dataDirectoryService.ApplyPendingOperationsAsync();
            AppPaths.Initialize(startupResult.ActiveDataDirectory);
            AppPaths.EnsureDataDirectory();
            AppLog.Initialize();
            AppLog.Information($"Project Atlas starting. Data directory: {startupResult.ActiveDataDirectory}");
            if (!string.IsNullOrWhiteSpace(startupResult.Notice))
            {
                AppLog.Information($"Data directory startup notice: {startupResult.Notice}");
            }

            var services = new ServiceCollection();
            services.AddSingleton<IDataDirectoryService>(dataDirectoryService);
            services.AddSingleton<IDatabaseBackupService>(provider =>
                new DatabaseBackupService(
                    AppPaths.DatabasePath,
                    AppPaths.BackupsDirectory,
                    provider.GetRequiredService<IDataDirectoryService>()));
            services.AddSingleton<IProjectRepository>(
                _ => new SqliteProjectRepository(AppPaths.DatabasePath));
            services.AddSingleton<IGitInfoReader, GitInfoReader>();
            services.AddSingleton<IProjectScanner, ProjectScanner>();
            services.AddSingleton<IEditorService, EditorDetectionService>();
            services.AddSingleton<ISecretStore>(
                _ => new DpapiSecretStore(Path.Combine(AppPaths.ApplicationDirectory, "Secrets")));
            services.AddSingleton<IGitHubService, GitHubService>();
            services.AddSingleton<IProjectFileService, WindowsProjectFileService>();
            services.AddSingleton<IProjectFileOperationCoordinator, ProjectFileOperationCoordinator>();
            services.AddSingleton<IOperationHistoryDialogService, OperationHistoryDialogService>();
            services.AddSingleton<IIgnoreRulesDialogService, IgnoreRulesDialogService>();
            services.AddSingleton<ISettingsDialogService, SettingsDialogService>();
            services.AddSingleton<IBatchMetadataDialogService, BatchMetadataDialogService>();
            services.AddSingleton<IUserDialogService, WpfUserDialogService>();
            services.AddSingleton<IProjectIconService, ProjectIconService>();
            services.AddSingleton<IProjectExportService, ProjectExportService>();
            services.AddSingleton<IExportDialogService, ExportDialogService>();
            services.AddSingleton<IShellService, WindowsShellService>();
            services.AddTransient<OperationHistoryViewModel>();
            services.AddTransient<IgnoreRulesViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddSingleton<MainViewModel>();

            _serviceProvider = services.BuildServiceProvider();
            var viewModel = _serviceProvider.GetRequiredService<MainViewModel>();
            var mainWindow = new MainWindow
            {
                DataContext = viewModel
            };

            MainWindow = mainWindow;
            mainWindow.Show();
            await viewModel.InitializeAsync();
        }
        catch (Exception exception)
        {
            AppLog.Error(exception, "Application startup failed.");
            MessageBox.Show(
                exception.Message,
                "Project Atlas failed to start",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        AppLog.Information("Project Atlas exiting.");
        _serviceProvider?.Dispose();
        _singleInstance.Dispose();
        AppLog.CloseAndFlush();
        base.OnExit(e);
    }

    private static void OnDispatcherUnhandledException(
        object sender,
        System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        AppLog.Error(e.Exception, "Unhandled UI exception.");
        MessageBox.Show(
            $"An unexpected error occurred.\n\n{e.Exception.Message}\n\nDetails were written to the Project Atlas log.",
            "Project Atlas",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
        Current.Shutdown(-1);
    }

    private static void OnDomainUnhandledException(
        object sender,
        UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception exception)
        {
            AppLog.Error(exception, "Unhandled application exception.");
        }
    }
}
