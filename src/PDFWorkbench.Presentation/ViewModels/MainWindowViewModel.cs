using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PDFWorkbench.Application.Services;
using PDFWorkbench.Cloud;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;
using ThemeMode = PDFWorkbench.Domain.Models.ThemeMode;
namespace PDFWorkbench.Presentation.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly DocumentSessionService _sessions;
    private readonly IPdfEngine _engine;
    private readonly ICloudStorageProvider _oneDrive;
    private readonly IDocumentLibraryRepository _library;
    private readonly ISettingsService _settingsService;
    private readonly OneDriveOptions _oneDriveOptions;
    private WorkspaceLayoutState _layoutState = new();

    [ObservableProperty] private DocumentTabViewModel? _activeTab;
    [ObservableProperty] private string _statusMessage = "Ready";
    [ObservableProperty] private string _oneDriveStatusText = "OneDrive: Disconnected";
    [ObservableProperty] private bool _isLeftPanelVisible = true;
    [ObservableProperty] private bool _isRightPanelVisible = true;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private ThemeMode _currentTheme = ThemeMode.Light;

    public ObservableCollection<DocumentTabViewModel> OpenTabs { get; } = [];
    public ObservableCollection<RecentDocumentRecord> RecentDocuments { get; } = [];
    public PdfEngineCapabilities EngineCapabilities => _engine.GetCapabilities();

    public MainWindowViewModel(
        DocumentSessionService sessions,
        IPdfEngine engine,
        ICloudStorageProvider oneDrive,
        IDocumentLibraryRepository library,
        ISettingsService settingsService,
        OneDriveOptions oneDriveOptions)
    {
        _sessions = sessions;
        _engine = engine;
        _oneDrive = oneDrive;
        _library = library;
        _settingsService = settingsService;
        _oneDriveOptions = oneDriveOptions;
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        _layoutState = await _settingsService.LoadAsync();
        IsLeftPanelVisible = _layoutState.IsLeftPanelVisible;
        IsRightPanelVisible = _layoutState.IsRightPanelVisible;
        CurrentTheme = _layoutState.Theme;
        _oneDriveOptions.ClientId = _layoutState.OneDriveClientId;
        _oneDriveOptions.TenantId = _layoutState.OneDriveTenantId;
        ApplyTheme(_layoutState.Theme);

        var recents = await _library.GetRecentDocumentsAsync();
        RecentDocuments.Clear();
        foreach (var r in recents) RecentDocuments.Add(r);

        var restored = await _oneDrive.TryRestoreSessionAsync();
        if (restored != null)
            OneDriveStatusText = $"OneDrive: {restored.Email}";
    }

    [RelayCommand]
    public async Task OpenPdfAsync()
    {
        var dlg = new OpenFileDialog { Filter = "PDF Documents (*.pdf)|*.pdf", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        foreach (var path in dlg.FileNames)
            await OpenFilePathAsync(path);
    }

    public async Task OpenFilePathAsync(string filePath)
    {
        try
        {
            IsBusy = true;
            StatusMessage = $"Opening {Path.GetFileName(filePath)}...";
            var handle = await _sessions.OpenValidatedAsync(filePath);
            var tab = new DocumentTabViewModel(handle)
            {
                ExtractedTextPreview = await _engine.ExtractPageTextAsync(handle.FilePath, 1)
            };
            OpenTabs.Add(tab);
            ActiveTab = tab;
            StatusMessage = $"Opened {handle.DisplayName} ({handle.PageCount} pages)";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed to open PDF: {ex.Message}";
            MessageBox.Show(ex.Message, "Open PDF Error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task CreateNewPdfAsync()
    {
        var dlg = new SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "NewDocument.pdf" };
        if (dlg.ShowDialog() != true) return;
        await _engine.CreateNewAsync(dlg.FileName);
        await OpenFilePathAsync(dlg.FileName);
    }

    [RelayCommand]
    public async Task RotateCurrentPageAsync()
    {
        if (ActiveTab == null) return;
        var temp = Path.Combine(Path.GetTempPath(), $"pwb_{Guid.NewGuid():N}.pdf");
        await _engine.RotatePagesAsync(ActiveTab.Handle.FilePath, [ActiveTab.CurrentPage], 90, temp);
        await _sessions.SaveSafelyAsync(ActiveTab.Handle, temp, ActiveTab.Handle.FilePath);
        StatusMessage = $"Rotated page {ActiveTab.CurrentPage} by 90 degrees.";
    }

    [RelayCommand]
    public async Task MergePdfsAsync()
    {
        var openDlg = new OpenFileDialog { Filter = "PDF Documents (*.pdf)|*.pdf", Multiselect = true, Title = "Select 2 or more PDFs to merge" };
        if (openDlg.ShowDialog() != true || openDlg.FileNames.Length < 2) return;
        var saveDlg = new SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "Merged.pdf" };
        if (saveDlg.ShowDialog() != true) return;

        IsBusy = true;
        try
        {
            await _engine.MergeAsync(openDlg.FileNames, saveDlg.FileName);
            await OpenFilePathAsync(saveDlg.FileName);
            StatusMessage = $"Merged {openDlg.FileNames.Length} documents into {Path.GetFileName(saveDlg.FileName)}.";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task ConnectOneDriveAsync()
    {
        try
        {
            IsBusy = true;
            OneDriveStatusText = "OneDrive: Connecting...";
            var account = await _oneDrive.ConnectAsync();
            OneDriveStatusText = $"OneDrive: {account.Email}";
            StatusMessage = $"Connected to OneDrive ({account.AccountType}).";
        }
        catch (Exception ex)
        {
            OneDriveStatusText = "OneDrive: Error";
            MessageBox.Show(ex.Message, "OneDrive Connection", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task DisconnectOneDriveAsync()
    {
        await _oneDrive.DisconnectAsync();
        OneDriveStatusText = "OneDrive: Disconnected";
        StatusMessage = "Disconnected from OneDrive.";
    }

    [RelayCommand]
    public async Task ToggleThemeAsync()
    {
        CurrentTheme = CurrentTheme == ThemeMode.Light ? ThemeMode.Dark : ThemeMode.Light;
        ApplyTheme(CurrentTheme);
        _layoutState.Theme = CurrentTheme;
        await _settingsService.SaveAsync(_layoutState);
    }

    [RelayCommand]
    public void ToggleLeftPanel() => IsLeftPanelVisible = !IsLeftPanelVisible;

    [RelayCommand]
    public void ToggleRightPanel() => IsRightPanelVisible = !IsRightPanelVisible;

    [RelayCommand]
    public void ZoomIn() { if (ActiveTab != null) ActiveTab.ZoomPercent = Math.Min(400, ActiveTab.ZoomPercent + 25); }

    [RelayCommand]
    public void ZoomOut() { if (ActiveTab != null) ActiveTab.ZoomPercent = Math.Max(25, ActiveTab.ZoomPercent - 25); }

    [RelayCommand]
    public void CloseActiveTab()
    {
        if (ActiveTab == null) return;
        OpenTabs.Remove(ActiveTab);
        ActiveTab = OpenTabs.LastOrDefault();
    }

    private static void ApplyTheme(ThemeMode mode)
    {
        var uri = new Uri(mode == ThemeMode.Dark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml", UriKind.Relative);
        var dicts = System.Windows.Application.Current.Resources.MergedDictionaries;
        dicts.Clear();
        dicts.Add(new ResourceDictionary { Source = uri });
    }
}
