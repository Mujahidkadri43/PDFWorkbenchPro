using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PDFWorkbench.Application.Services;
using PDFWorkbench.Cloud;
using PDFWorkbench.Data;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Infrastructure;
using PDFWorkbench.PdfEngine;
using PDFWorkbench.Presentation.ViewModels;
using PDFWorkbench.Presentation.Views;
using PDFWorkbench.Security;

namespace PDFWorkbench.Presentation;

public partial class App : System.Windows.Application
{
    public IServiceProvider Services { get; private set; } = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show($"An unexpected error occurred:{Environment.NewLine}{args.Exception.Message}", "PDF Workbench Pro", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };
        var sc = new ServiceCollection();
        ConfigureServices(sc);
        Services = sc.BuildServiceProvider();

        var repo = Services.GetRequiredService<IDocumentLibraryRepository>();
        await repo.InitializeAsync();

        var mainWindow = Services.GetRequiredService<MainWindow>();
        mainWindow.Show();

        if (e.Args.Length > 0 && File.Exists(e.Args[0]))
        {
            var vm = (MainWindowViewModel)mainWindow.DataContext;
            await vm.OpenFilePathAsync(e.Args[0]);
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddLogging(b => b.AddConsole().SetMinimumLevel(LogLevel.Information));

        var dbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PDFWorkbenchPro",
            "workbench.db");

        var sqliteRepo = new SqliteDocumentLibraryRepository(dbPath);
        services.AddSingleton<IDocumentLibraryRepository>(sqliteRepo);
        services.AddSingleton<IRecoveryRepository>(sqliteRepo);
        services.AddSingleton<ISettingsService, JsonSettingsService>();
        services.AddSingleton<ISecureFileService, SafeFileSaveService>();
        services.AddSingleton<IPdfEngine, OpenSourcePdfEngine>();
        services.AddSingleton<OneDriveOptions>();
        services.AddSingleton<GoogleDriveOptions>();
        services.AddSingleton<DropboxOptions>();
        services.AddSingleton<OneDriveStorageProvider>();
        services.AddSingleton<GoogleDriveStorageProvider>();
        services.AddSingleton<DropboxStorageProvider>();
        services.AddSingleton<ICloudStorageProvider>(sp => sp.GetRequiredService<OneDriveStorageProvider>());
        services.AddSingleton<ICloudStorageProvider>(sp => sp.GetRequiredService<GoogleDriveStorageProvider>());
        services.AddSingleton<ICloudStorageProvider>(sp => sp.GetRequiredService<DropboxStorageProvider>());
        services.AddSingleton<IAiDocumentAssistant, OptionalAiAssistantService>();
        services.AddSingleton<DocumentSessionService>();

        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();
    }
}
