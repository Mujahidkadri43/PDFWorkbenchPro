using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using PDFWorkbench.Application.Services;
using PDFWorkbench.Cloud;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;
using PDFWorkbench.Presentation.Views;
using PDFWorkbench.Security;
using ThemeMode = PDFWorkbench.Domain.Models.ThemeMode;

namespace PDFWorkbench.Presentation.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly DocumentSessionService _sessions;
    private readonly IPdfEngine _engine;
    private readonly IDocumentLibraryRepository _library;
    private readonly ISettingsService _settingsService;
    private readonly OneDriveOptions _oneDriveOptions;
    private readonly GoogleDriveOptions _googleOptions;
    private readonly DropboxOptions _dropboxOptions;
    private WorkspaceLayoutState _layoutState = new();

    [ObservableProperty] private DocumentTabViewModel? _activeTab;
    [ObservableProperty] private string _statusMessage = "Ready";
    [ObservableProperty] private bool _isLeftPanelVisible = true;
    [ObservableProperty] private bool _isRightPanelVisible = true;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private ThemeMode _currentTheme = ThemeMode.Light;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private string _pageNumberText = "1";

    public ObservableCollection<DocumentTabViewModel> OpenTabs { get; } = [];
    public ObservableCollection<RecentDocumentRecord> RecentDocuments { get; } = [];
    public ObservableCollection<CloudProviderViewModel> CloudProviders { get; } = [];
    public ObservableCollection<PdfSearchHit> SearchResults { get; } = [];
    public PdfEngineCapabilities EngineCapabilities => _engine.GetCapabilities();

    public bool HasOpenDocument => ActiveTab != null;
    public bool HasNoOpenDocument => ActiveTab == null;
    public string ActivePageIndicator => ActiveTab?.PageIndicator ?? "No document open";
    public string ActiveZoomText => ActiveTab == null ? string.Empty : $"{ActiveTab.ZoomPercent:0}%";

    public MainWindowViewModel(
        DocumentSessionService sessions,
        IPdfEngine engine,
        IEnumerable<ICloudStorageProvider> cloudProviders,
        IDocumentLibraryRepository library,
        ISettingsService settingsService,
        OneDriveOptions oneDriveOptions,
        GoogleDriveOptions googleOptions,
        DropboxOptions dropboxOptions)
    {
        _sessions = sessions;
        _engine = engine;
        _library = library;
        _settingsService = settingsService;
        _oneDriveOptions = oneDriveOptions;
        _googleOptions = googleOptions;
        _dropboxOptions = dropboxOptions;
        foreach (var provider in cloudProviders)
            CloudProviders.Add(new CloudProviderViewModel(provider));
        _ = InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        try
        {
            _layoutState = await _settingsService.LoadAsync();
            IsLeftPanelVisible = _layoutState.IsLeftPanelVisible;
            IsRightPanelVisible = _layoutState.IsRightPanelVisible;
            CurrentTheme = _layoutState.Theme;
            ApplyCloudOptionsFromSettings();
            ApplyTheme(_layoutState.Theme);
            await RefreshRecentsAsync();

            foreach (var providerVm in CloudProviders)
            {
                try
                {
                    var restored = await providerVm.Provider.TryRestoreSessionAsync();
                    if (restored != null) providerVm.SetConnected(restored);
                }
                catch { /* stay disconnected; user can connect manually */ }
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Startup warning: {ex.Message}";
        }
    }

    private void ApplyCloudOptionsFromSettings()
    {
        _oneDriveOptions.ClientId = _layoutState.OneDriveClientId;
        _oneDriveOptions.TenantId = string.IsNullOrWhiteSpace(_layoutState.OneDriveTenantId)
            ? "common" : _layoutState.OneDriveTenantId;
        _googleOptions.ClientId = _layoutState.GoogleClientId;
        _googleOptions.ClientSecret = string.Empty;
        if (!string.IsNullOrEmpty(_layoutState.GoogleClientSecretProtected))
        {
            try { _googleOptions.ClientSecret = DpapiSecretProtector.Unprotect(_layoutState.GoogleClientSecretProtected); }
            catch { _googleOptions.ClientSecret = string.Empty; }
        }
        _dropboxOptions.AppKey = _layoutState.DropboxAppKey;
    }

    private async Task RefreshRecentsAsync()
    {
        var recents = await _library.GetRecentDocumentsAsync();
        RecentDocuments.Clear();
        foreach (var r in recents) RecentDocuments.Add(r);
    }

    partial void OnActiveTabChanged(DocumentTabViewModel? value)
    {
        OnPropertyChanged(nameof(HasOpenDocument));
        OnPropertyChanged(nameof(HasNoOpenDocument));
        OnPropertyChanged(nameof(ActivePageIndicator));
        OnPropertyChanged(nameof(ActiveZoomText));
        if (value != null) PageNumberText = value.CurrentPage.ToString();
    }

    private static Window? OwnerWindow =>
        System.Windows.Application.Current.MainWindow;

    private void ShowError(string title, Exception ex)
    {
        StatusMessage = ex.Message;
        MessageBox.Show(ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ---------- Open / close / save ----------

    [RelayCommand]
    public async Task OpenPdfAsync()
    {
        var dlg = new OpenFileDialog { Filter = "PDF Documents (*.pdf)|*.pdf", Multiselect = true };
        if (dlg.ShowDialog() != true) return;
        foreach (var path in dlg.FileNames)
            await OpenFilePathAsync(path);
    }

    [RelayCommand]
    public async Task OpenRecentAsync(RecentDocumentRecord? record)
    {
        if (record == null) return;
        if (!File.Exists(record.FilePath))
        {
            MessageBox.Show($"This file no longer exists:\n{record.FilePath}", "Recent document",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        await OpenFilePathAsync(record.FilePath);
    }

    public async Task OpenFilePathAsync(string filePath, string? cloudProviderName = null, CloudItem? cloudItem = null)
    {
        try
        {
            IsBusy = true;
            StatusMessage = $"Opening {Path.GetFileName(filePath)}...";
            var handle = await _sessions.OpenValidatedAsync(filePath);
            if (cloudItem != null)
            {
                handle.CloudProviderName = cloudProviderName;
                handle.CloudItemId = cloudItem.Id;
                handle.CloudETag = cloudItem.ETag;
            }
            var tab = new DocumentTabViewModel(handle);
            tab.PageSelectionRequested = (t, page) => _ = ShowPageAsync(t, page);
            OpenTabs.Add(tab);
            ActiveTab = tab;
            await ShowPageAsync(tab, 1);
            _ = LoadThumbnailsAsync(tab);
            await RefreshRecentsAsync();
            StatusMessage = cloudItem != null
                ? $"Opened {handle.DisplayName} from {cloudProviderName} ({handle.PageCount} pages)"
                : $"Opened {handle.DisplayName} ({handle.PageCount} pages)";
        }
        catch (Exception ex)
        {
            ShowError("Open PDF Error", ex);
        }
        finally { IsBusy = false; }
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
    public async Task SaveAsync()
    {
        // Local edits are saved in place as tools run; cloud documents save back to the cloud.
        if (ActiveTab?.IsCloudDocument == true)
            await SaveToCloudAsync();
        else
            StatusMessage = ActiveTab == null ? "No document open." : $"{ActiveTab.Title} is saved.";
    }

    [RelayCommand]
    public async Task SaveAsAsync()
    {
        if (ActiveTab == null) return;
        var dlg = new SaveFileDialog
        {
            Filter = "PDF Document (*.pdf)|*.pdf",
            FileName = ActiveTab.Title,
            Title = "Save a copy as"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _engine.SaveAsync(ActiveTab.Handle.FilePath, dlg.FileName);
            StatusMessage = $"Saved a copy to {dlg.FileName}";
        }
        catch (Exception ex) { ShowError("Save As", ex); }
    }

    [RelayCommand]
    public void CloseActiveTab()
    {
        if (ActiveTab == null) return;
        OpenTabs.Remove(ActiveTab);
        ActiveTab = OpenTabs.LastOrDefault();
        StatusMessage = ActiveTab == null ? "Ready" : ActiveTab.PageIndicator;
    }

    [RelayCommand]
    public void Exit() => System.Windows.Application.Current.Shutdown();

    // ---------- Page viewing ----------

    /// <summary>Renders a page as it actually appears and shows it in the tab.
    /// Falls back to the extracted-text view if rendering fails.</summary>
    public async Task ShowPageAsync(DocumentTabViewModel tab, int pageNumber)
    {
        pageNumber = Math.Clamp(pageNumber, 1, Math.Max(1, tab.TotalPages));
        try
        {
            IsBusy = true;
            var rendered = await _engine.RenderPageAsync(tab.Handle.FilePath, pageNumber);
            tab.PageImage = ToBitmapSource(rendered);
            tab.CurrentPage = pageNumber;
            tab.SelectedPage = tab.Pages.FirstOrDefault(p => p.PageNumber == pageNumber);
            tab.IsShowingText = false;
            StatusMessage = $"{tab.Title} — Page {pageNumber} of {tab.TotalPages}";
        }
        catch (Exception ex)
        {
            tab.CurrentPage = pageNumber;
            tab.SelectedPage = tab.Pages.FirstOrDefault(p => p.PageNumber == pageNumber);
            tab.IsShowingText = true;
            StatusMessage = $"Could not render page {pageNumber} ({ex.Message}). Showing extracted text instead.";
        }
        finally { IsBusy = false; }

        if (ReferenceEquals(ActiveTab, tab))
        {
            PageNumberText = tab.CurrentPage.ToString();
            OnPropertyChanged(nameof(ActivePageIndicator));
            OnPropertyChanged(nameof(ActiveZoomText));
        }

        try
        {
            tab.ExtractedTextPreview = await _engine.ExtractPageTextAsync(tab.Handle.FilePath, pageNumber);
        }
        catch
        {
            tab.ExtractedTextPreview = string.Empty;
        }
    }

    private async Task LoadThumbnailsAsync(DocumentTabViewModel tab)
    {
        const int maxThumbnails = 300;
        var filePath = tab.Handle.FilePath;
        foreach (var thumb in tab.Thumbnails.Take(maxThumbnails).ToList())
        {
            if (!OpenTabs.Contains(tab) || tab.Handle.FilePath != filePath) return;
            try
            {
                var pageInfo = tab.Pages.FirstOrDefault(p => p.PageNumber == thumb.PageNumber);
                var widthPoints = pageInfo?.WidthPoints ?? 595;
                // Target roughly 150 px wide thumbnails, whatever the sheet size (A4 or A1).
                var dpi = Math.Clamp(150.0 * 72.0 / Math.Max(72, widthPoints), 18, 72);
                var rendered = await _engine.RenderPageAsync(filePath, thumb.PageNumber, dpi);
                thumb.Thumbnail = ToBitmapSource(rendered);
            }
            catch
            {
                // Leave the placeholder; the main viewer reports real errors.
            }
        }
    }

    [RelayCommand]
    public async Task PreviousPageAsync()
    {
        if (ActiveTab != null && ActiveTab.CurrentPage > 1)
            await ShowPageAsync(ActiveTab, ActiveTab.CurrentPage - 1);
    }

    [RelayCommand]
    public async Task NextPageAsync()
    {
        if (ActiveTab != null && ActiveTab.CurrentPage < ActiveTab.TotalPages)
            await ShowPageAsync(ActiveTab, ActiveTab.CurrentPage + 1);
    }

    [RelayCommand]
    public async Task GoToPageAsync()
    {
        if (ActiveTab == null) return;
        if (int.TryParse(PageNumberText, out var page))
            await ShowPageAsync(ActiveTab, page);
        else
            PageNumberText = ActiveTab.CurrentPage.ToString();
    }

    [RelayCommand]
    public void ZoomIn() => SetZoom((ActiveTab?.ZoomPercent ?? 100) + 25);

    [RelayCommand]
    public void ZoomOut() => SetZoom((ActiveTab?.ZoomPercent ?? 100) - 25);

    private void SetZoom(double percent)
    {
        if (ActiveTab == null) return;
        ActiveTab.ZoomPercent = Math.Clamp(percent, 10, 400);
        OnPropertyChanged(nameof(ActiveZoomText));
        StatusMessage = $"Zoom {ActiveTab.ZoomPercent:0}%";
    }

    // Approximate centre-pane size; the exact viewport depends on window/panel widths.
    private double CentrePaneWidth =>
        Math.Max(480, (OwnerWindow?.ActualWidth ?? 1380)
            - (IsLeftPanelVisible ? 264 : 0) - (IsRightPanelVisible ? 304 : 0) - 72);

    private double CentrePaneHeight =>
        Math.Max(420, (OwnerWindow?.ActualHeight ?? 860) - 210);

    [RelayCommand]
    public void FitWidth()
    {
        if (ActiveTab?.SelectedPage == null) return;
        var pageWidthAt100 = ActiveTab.SelectedPage.WidthPoints * 96.0 / 72.0;
        SetZoom(CentrePaneWidth / pageWidthAt100 * 100);
        StatusMessage = $"Fit width — zoom {ActiveTab.ZoomPercent:0}%";
    }

    [RelayCommand]
    public void FitPage()
    {
        if (ActiveTab?.SelectedPage == null) return;
        var widthAt100 = ActiveTab.SelectedPage.WidthPoints * 96.0 / 72.0;
        var heightAt100 = ActiveTab.SelectedPage.HeightPoints * 96.0 / 72.0;
        SetZoom(Math.Min(CentrePaneWidth / widthAt100, CentrePaneHeight / heightAt100) * 100);
        StatusMessage = $"Fit page — zoom {ActiveTab.ZoomPercent:0}%";
    }

    [RelayCommand]
    public void ActualSize() => SetZoom(100);

    private static BitmapSource ToBitmapSource(PdfRenderedPage rendered)
    {
        int stride = rendered.PixelWidth * 4;
        if (rendered.BgraPixels.Length < stride * rendered.PixelHeight)
            throw new InvalidOperationException("Rendered page image was incomplete.");

        var bitmap = new WriteableBitmap(
            rendered.PixelWidth, rendered.PixelHeight,
            rendered.Dpi, rendered.Dpi, PixelFormats.Bgra32, null);
        bitmap.WritePixels(
            new Int32Rect(0, 0, rendered.PixelWidth, rendered.PixelHeight),
            rendered.BgraPixels, stride, 0);
        bitmap.Freeze();
        return bitmap;
    }

    // ---------- Tools (wired to the existing engine) ----------

    /// <summary>Runs an in-place edit: engine writes a temp file, we atomically replace the
    /// document, then refresh pages/thumbnails/view.</summary>
    private async Task<bool> ApplyEditAsync(string toolName, Func<string, string, Task> operation)
    {
        if (ActiveTab == null)
        {
            StatusMessage = "Open a document first.";
            return false;
        }
        var tab = ActiveTab;
        var temp = Path.Combine(Path.GetTempPath(), $"pwb_{Guid.NewGuid():N}.pdf");
        try
        {
            IsBusy = true;
            StatusMessage = $"{toolName}...";
            await operation(tab.Handle.FilePath, temp);
            var cloudProvider = tab.Handle.CloudProviderName;
            var cloudId = tab.Handle.CloudItemId;
            var cloudETag = tab.Handle.CloudETag;
            await _sessions.SaveSafelyAsync(tab.Handle, temp, tab.Handle.FilePath);
            await RefreshTabAfterEditAsync(tab);
            tab.Handle.CloudProviderName = cloudProvider;
            tab.Handle.CloudItemId = cloudId;
            tab.Handle.CloudETag = cloudETag;
            StatusMessage = tab.IsCloudDocument
                ? $"{toolName} done. Use Save to upload the change to {cloudProvider}."
                : $"{toolName} done.";
            return true;
        }
        catch (Exception ex)
        {
            ShowError(toolName, ex);
            return false;
        }
        finally
        {
            IsBusy = false;
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* temp cleanup */ }
        }
    }

    private async Task RefreshTabAfterEditAsync(DocumentTabViewModel tab)
    {
        PdfDocumentHandle fresh;
        try
        {
            fresh = await _engine.OpenAsync(tab.Handle.FilePath);
        }
        catch
        {
            // e.g. the document was just password-protected; keep the current view.
            return;
        }
        tab.Handle.PageCount = fresh.PageCount;
        tab.Handle.Pages = fresh.Pages;
        tab.Handle.Metadata = fresh.Metadata;
        tab.CurrentPage = Math.Clamp(tab.CurrentPage, 1, Math.Max(1, fresh.PageCount));
        tab.RebuildPages();
        await ShowPageAsync(tab, tab.CurrentPage);
        _ = LoadThumbnailsAsync(tab);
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
        catch (Exception ex) { ShowError("Merge PDFs", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task SplitPdfAsync()
    {
        if (ActiveTab == null) return;
        var input = InputDialog.Show(OwnerWindow, "Split PDF",
            "Page ranges to split into separate files, for example  1-3, 4-6, 7  :", $"1-{ActiveTab.TotalPages}");
        if (string.IsNullOrWhiteSpace(input)) return;
        var ranges = PageRangeParser.ParseRanges(input, ActiveTab.TotalPages);
        if (ranges.Count == 0)
        {
            MessageBox.Show("Please enter ranges like 1-3, 4-6.", "Split PDF",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var folderDlg = new OpenFolderDialog { Title = "Choose a folder for the split files" };
        if (folderDlg.ShowDialog() != true) return;
        try
        {
            IsBusy = true;
            var outputs = await _engine.SplitByPageRangesAsync(ActiveTab.Handle.FilePath, ranges, folderDlg.FolderName);
            StatusMessage = $"Split into {outputs.Count} file(s) in {folderDlg.FolderName}";
            MessageBox.Show($"Created {outputs.Count} file(s):\n\n" + string.Join("\n", outputs.Select(Path.GetFileName)),
                "Split PDF", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { ShowError("Split PDF", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task ExtractPagesAsync()
    {
        if (ActiveTab == null) return;
        var input = InputDialog.Show(OwnerWindow, "Extract Pages",
            "Pages to extract into a new PDF, for example  1, 3-5  :", ActiveTab.CurrentPage.ToString());
        if (string.IsNullOrWhiteSpace(input)) return;
        var pages = PageRangeParser.ParsePageList(input, ActiveTab.TotalPages);
        if (pages.Count == 0) return;
        var saveDlg = new SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "Extracted.pdf" };
        if (saveDlg.ShowDialog() != true) return;
        try
        {
            IsBusy = true;
            await _engine.ExtractPagesAsync(ActiveTab.Handle.FilePath, pages, saveDlg.FileName);
            await OpenFilePathAsync(saveDlg.FileName);
            StatusMessage = $"Extracted {pages.Count} page(s) to {Path.GetFileName(saveDlg.FileName)}.";
        }
        catch (Exception ex) { ShowError("Extract Pages", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task DeleteCurrentPageAsync()
    {
        if (ActiveTab == null) return;
        if (MessageBox.Show($"Delete page {ActiveTab.CurrentPage} from {ActiveTab.Title}?",
                "Delete Page", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var page = ActiveTab.CurrentPage;
        await ApplyEditAsync("Delete page",
            (src, dst) => _engine.DeletePagesAsync(src, [page], dst));
    }

    [RelayCommand]
    public async Task DuplicateCurrentPageAsync()
    {
        if (ActiveTab == null) return;
        var page = ActiveTab.CurrentPage;
        await ApplyEditAsync("Duplicate page",
            (src, dst) => _engine.DuplicatePageAsync(src, page, dst));
    }

    [RelayCommand]
    public async Task InsertBlankPageAsync()
    {
        if (ActiveTab == null) return;
        var after = ActiveTab.CurrentPage; // insertAtIndex is 0-based: current page number = after it
        await ApplyEditAsync("Insert blank page",
            (src, dst) => _engine.InsertBlankPageAsync(src, after, dst));
    }

    [RelayCommand]
    public async Task RotateCurrentPageAsync()
    {
        if (ActiveTab == null) return;
        var page = ActiveTab.CurrentPage;
        await ApplyEditAsync($"Rotate page {page}",
            (src, dst) => _engine.RotatePagesAsync(src, [page], 90, dst));
    }

    [RelayCommand]
    public async Task AddWatermarkAsync()
    {
        if (ActiveTab == null) return;
        var text = InputDialog.Show(OwnerWindow, "Add Watermark", "Watermark text:", "CONFIDENTIAL");
        if (string.IsNullOrWhiteSpace(text)) return;
        await ApplyEditAsync("Add watermark",
            (src, dst) => _engine.AddWatermarkAsync(src, new WatermarkOptions { Text = text.Trim() }, dst));
    }

    [RelayCommand]
    public async Task AddPageNumbersAsync()
    {
        if (ActiveTab == null) return;
        var format = InputDialog.Show(OwnerWindow, "Add Page Numbers",
            "Format — use {page} and {total}:", "Page {page} of {total}");
        if (string.IsNullOrWhiteSpace(format)) return;
        await ApplyEditAsync("Add page numbers",
            (src, dst) => _engine.AddPageNumbersAsync(src, format, dst));
    }

    [RelayCommand]
    public async Task AddHeaderFooterAsync()
    {
        if (ActiveTab == null) return;
        var header = InputDialog.Show(OwnerWindow, "Header & Footer",
            "Header text (centred at the top of every page):", ActiveTab.Title);
        if (header == null) return;
        var footer = InputDialog.Show(OwnerWindow, "Header & Footer",
            "Footer text (centred at the bottom; leave empty for none):", string.Empty);
        if (footer == null) return;
        await ApplyEditAsync("Add header & footer",
            (src, dst) => _engine.AddHeaderFooterAsync(src, new HeaderFooterOptions
            {
                CenterHeader = string.IsNullOrWhiteSpace(header) ? null : header.Trim(),
                CenterFooter = string.IsNullOrWhiteSpace(footer) ? null : footer.Trim()
            }, dst));
    }

    [RelayCommand]
    public async Task ProtectWithPasswordAsync()
    {
        if (ActiveTab == null) return;
        var password = InputDialog.Show(OwnerWindow, "Protect with Password",
            "Password required to open this document (keep it safe — it cannot be recovered):",
            isPassword: true);
        if (string.IsNullOrEmpty(password)) return;
        var done = await ApplyEditAsync("Protect with password",
            (src, dst) => _engine.ApplyPasswordSecurityAsync(src, new SecurityPermissions
            {
                UserPassword = password,
                OwnerPassword = password,
                AllowPrint = true,
                AllowModify = false,
                AllowCopyContent = false,
                AllowAnnotations = true
            }, dst));
        if (done)
        {
            MessageBox.Show(
                "The document is now password-protected and will be closed. " +
                "Keep the password safe — it cannot be recovered.",
                "Protect with Password", MessageBoxButton.OK, MessageBoxImage.Information);
            CloseActiveTab();
        }
    }

    [RelayCommand]
    public async Task RemovePasswordAsync()
    {
        if (ActiveTab == null) return;
        var password = InputDialog.Show(OwnerWindow, "Remove Password",
            "Current document password:", isPassword: true);
        if (string.IsNullOrEmpty(password)) return;
        await ApplyEditAsync("Remove password",
            (src, dst) => _engine.RemovePasswordSecurityAsync(src, password, dst));
    }

    [RelayCommand]
    public async Task ImagesToPdfAsync()
    {
        var openDlg = new OpenFileDialog
        {
            Filter = "Images (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp",
            Multiselect = true,
            Title = "Select images to combine into a PDF"
        };
        if (openDlg.ShowDialog() != true || openDlg.FileNames.Length == 0) return;
        var saveDlg = new SaveFileDialog { Filter = "PDF Document (*.pdf)|*.pdf", FileName = "Images.pdf" };
        if (saveDlg.ShowDialog() != true) return;
        try
        {
            IsBusy = true;
            await _engine.ImagesToPdfAsync(openDlg.FileNames, saveDlg.FileName);
            await OpenFilePathAsync(saveDlg.FileName);
            StatusMessage = $"Created {Path.GetFileName(saveDlg.FileName)} from {openDlg.FileNames.Length} image(s).";
        }
        catch (Exception ex) { ShowError("Images to PDF", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task PdfToTextAsync()
    {
        if (ActiveTab == null) return;
        var saveDlg = new SaveFileDialog
        {
            Filter = "Text File (*.txt)|*.txt",
            FileName = Path.GetFileNameWithoutExtension(ActiveTab.Title) + ".txt"
        };
        if (saveDlg.ShowDialog() != true) return;
        try
        {
            IsBusy = true;
            var text = await _engine.ExtractAllTextAsync(ActiveTab.Handle.FilePath);
            await File.WriteAllTextAsync(saveDlg.FileName, text);
            StatusMessage = $"Saved extracted text to {saveDlg.FileName}";
        }
        catch (Exception ex) { ShowError("PDF to Text", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public void CommercialToolInfo(string? feature)
    {
        MessageBox.Show(
            $"'{feature}' needs a licensed commercial PDF SDK (for example Apryse or Nutrient/GdPicture.NET) " +
            "and is not included in the open-source engine. The feature is isolated behind IPdfEngine, " +
            "so it can be switched on later without changing the interface.\n\nSee ARCHITECTURE.md / LICENSING.md in the repository.",
            "Requires commercial SDK", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---------- Search & print ----------

    [RelayCommand]
    public async Task SearchAsync()
    {
        if (ActiveTab == null) return;
        var query = SearchQuery;
        if (string.IsNullOrWhiteSpace(query))
        {
            query = InputDialog.Show(OwnerWindow, "Find in Document", "Text to find:") ?? string.Empty;
            SearchQuery = query;
        }
        if (string.IsNullOrWhiteSpace(query)) return;
        try
        {
            IsBusy = true;
            var hits = await _engine.SearchTextAsync(ActiveTab.Handle.FilePath, query.Trim());
            SearchResults.Clear();
            foreach (var hit in hits) SearchResults.Add(hit);
            StatusMessage = hits.Count == 0
                ? $"No matches for \"{query}\""
                : $"{hits.Count} match(es) for \"{query}\" — click a result to jump to its page.";
            if (hits.Count > 0)
                await ShowPageAsync(ActiveTab, hits[0].PageNumber);
        }
        catch (Exception ex) { ShowError("Find in Document", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task GoToSearchHitAsync(PdfSearchHit? hit)
    {
        if (ActiveTab == null || hit == null) return;
        await ShowPageAsync(ActiveTab, hit.PageNumber);
    }

    [RelayCommand]
    public async Task PrintAsync()
    {
        if (ActiveTab == null) return;
        var tab = ActiveTab;
        if (tab.TotalPages > 100 &&
            MessageBox.Show($"This document has {tab.TotalPages} pages. Print all of them?",
                "Print", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var printDialog = new PrintDialog();
        if (printDialog.ShowDialog() != true) return;

        try
        {
            IsBusy = true;
            StatusMessage = "Preparing pages for printing...";
            var document = new FixedDocument();
            for (int page = 1; page <= tab.TotalPages; page++)
            {
                var rendered = await _engine.RenderPageAsync(tab.Handle.FilePath, page, dpi: 150);
                var image = new Image { Source = ToBitmapSource(rendered), Stretch = Stretch.Uniform };
                var info = tab.Pages.FirstOrDefault(p => p.PageNumber == page);
                var pageWidth = (info?.WidthPoints ?? 595) * 96.0 / 72.0;
                var pageHeight = (info?.HeightPoints ?? 842) * 96.0 / 72.0;
                // Scale the sheet to fit the printable area (e.g. A1 drawing on A4 paper).
                var scale = Math.Min(printDialog.PrintableAreaWidth / pageWidth,
                                     printDialog.PrintableAreaHeight / pageHeight);
                image.Width = pageWidth * scale;
                image.Height = pageHeight * scale;
                var fixedPage = new FixedPage
                {
                    Width = printDialog.PrintableAreaWidth,
                    Height = printDialog.PrintableAreaHeight
                };
                FixedPage.SetLeft(image, (fixedPage.Width - image.Width) / 2);
                FixedPage.SetTop(image, (fixedPage.Height - image.Height) / 2);
                fixedPage.Children.Add(image);
                fixedPage.Measure(new Size(fixedPage.Width, fixedPage.Height));
                fixedPage.Arrange(new Rect(0, 0, fixedPage.Width, fixedPage.Height));
                document.Pages.Add(new PageContent { Child = fixedPage });
            }
            printDialog.PrintDocument(document.DocumentPaginator, tab.Title);
            StatusMessage = $"Sent {tab.Title} to the printer.";
        }
        catch (Exception ex) { ShowError("Print", ex); }
        finally { IsBusy = false; }
    }

    // ---------- Cloud ----------

    private CloudProviderViewModel? FindProvider(string? name) =>
        CloudProviders.FirstOrDefault(p =>
            string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) ||
            p.Name.Contains(name ?? string.Empty, StringComparison.OrdinalIgnoreCase));

    [RelayCommand]
    public async Task ConnectCloudAsync(string? providerName)
    {
        var providerVm = FindProvider(providerName);
        if (providerVm == null) return;
        try
        {
            IsBusy = true;
            providerVm.StatusText = "Connecting... (finish sign-in in your browser)";
            var account = await providerVm.Provider.ConnectAsync();
            providerVm.SetConnected(account);
            StatusMessage = $"Connected to {providerVm.Name} as {account.Email}.";
        }
        catch (Exception ex)
        {
            providerVm.SetDisconnected("Not connected");
            ShowError($"Connect to {providerVm.Name}", ex);
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task DisconnectCloudAsync(string? providerName)
    {
        var providerVm = FindProvider(providerName);
        if (providerVm == null) return;
        await providerVm.Provider.DisconnectAsync();
        providerVm.SetDisconnected();
        StatusMessage = $"Disconnected from {providerVm.Name}.";
    }

    [RelayCommand]
    public async Task OpenFromCloudAsync(string? providerName)
    {
        var providerVm = FindProvider(providerName);
        if (providerVm == null) return;

        var browserVm = new CloudBrowserViewModel(providerVm.Provider, CloudBrowserMode.OpenPdf);
        var window = new CloudBrowserWindow(browserVm) { Owner = OwnerWindow };
        if (window.ShowDialog() != true || browserVm.ChosenItem == null)
        {
            // Browser may have connected along the way; reflect that on the Home cards.
            var restored = await providerVm.Provider.TryRestoreSessionAsync();
            if (restored != null) providerVm.SetConnected(restored);
            return;
        }

        var item = browserVm.ChosenItem;
        try
        {
            IsBusy = true;
            var cacheDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PDFWorkbenchPro", "CloudCache", SanitizeFolderName(providerVm.Name));
            Directory.CreateDirectory(cacheDir);
            var localPath = Path.Combine(cacheDir, SanitizeFileName(item.Name));
            var progress = new Progress<CloudTransferProgress>(p => StatusMessage = p.StatusMessage);
            await providerVm.Provider.DownloadFileAsync(item.Id, localPath, progress);
            var account = await providerVm.Provider.TryRestoreSessionAsync();
            if (account != null) providerVm.SetConnected(account);
            await OpenFilePathAsync(localPath, providerVm.Name, item);
        }
        catch (Exception ex) { ShowError($"Open from {providerVm.Name}", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task SaveToCloudAsync()
    {
        if (ActiveTab == null) return;
        if (!ActiveTab.IsCloudDocument || ActiveTab.Handle.CloudItemId == null)
        {
            StatusMessage = "This document was not opened from the cloud. Use Tools → Upload to Cloud instead.";
            return;
        }
        var providerVm = FindProvider(ActiveTab.Handle.CloudProviderName);
        if (providerVm == null) return;
        try
        {
            IsBusy = true;
            StatusMessage = $"Saving to {providerVm.Name}...";
            var progress = new Progress<CloudTransferProgress>(p => StatusMessage = p.StatusMessage);
            var saved = await providerVm.Provider.SaveModifiedFileAsync(
                ActiveTab.Handle.FilePath, ActiveTab.Handle.CloudItemId,
                ActiveTab.Handle.CloudETag ?? string.Empty, progress);
            ActiveTab.Handle.CloudETag = saved.ETag;
            if (!string.IsNullOrEmpty(saved.Id)) ActiveTab.Handle.CloudItemId = saved.Id;
            StatusMessage = $"Saved {ActiveTab.Title} to {providerVm.Name}.";
        }
        catch (Exception ex) { ShowError($"Save to {providerVm.Name}", ex); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    public async Task UploadToCloudAsync(string? providerName)
    {
        if (ActiveTab == null)
        {
            StatusMessage = "Open a document first, then upload it.";
            return;
        }
        var providerVm = FindProvider(providerName);
        if (providerVm == null) return;

        var browserVm = new CloudBrowserViewModel(providerVm.Provider, CloudBrowserMode.ChooseFolder);
        var window = new CloudBrowserWindow(browserVm) { Owner = OwnerWindow };
        if (window.ShowDialog() != true) return;

        try
        {
            IsBusy = true;
            StatusMessage = $"Uploading {ActiveTab.Title} to {providerVm.Name}...";
            var progress = new Progress<CloudTransferProgress>(p => StatusMessage = p.StatusMessage);
            var uploaded = await providerVm.Provider.UploadFileAsync(
                ActiveTab.Handle.FilePath, browserVm.TargetFolderId, ActiveTab.Title, progress);
            ActiveTab.Handle.CloudProviderName = providerVm.Name;
            ActiveTab.Handle.CloudItemId = uploaded.Id;
            ActiveTab.Handle.CloudETag = uploaded.ETag;
            ActiveTab.RebuildPages();
            StatusMessage = $"Uploaded {ActiveTab.Title} to {providerVm.Name} ({browserVm.TargetFolderName}). " +
                            "Future saves will update this cloud copy.";
        }
        catch (Exception ex) { ShowError($"Upload to {providerVm.Name}", ex); }
        finally { IsBusy = false; }
    }

    private static string SanitizeFolderName(string name) =>
        string.Concat(name.Select(c => char.IsLetterOrDigit(c) ? c : '_'));

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c));
        return clean.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? clean : clean + ".pdf";
    }

    // ---------- Settings / view / help ----------

    [RelayCommand]
    public async Task OpenSettingsAsync()
    {
        var window = new SettingsWindow(
            _layoutState.OneDriveClientId, _layoutState.OneDriveTenantId,
            _layoutState.GoogleClientId, _googleOptions.ClientSecret,
            _layoutState.DropboxAppKey) { Owner = OwnerWindow };
        if (window.ShowDialog() != true) return;

        _layoutState.OneDriveClientId = window.OneDriveClientId;
        _layoutState.OneDriveTenantId = window.OneDriveTenantId;
        _layoutState.GoogleClientId = window.GoogleClientId;
        _layoutState.GoogleClientSecretProtected = string.IsNullOrEmpty(window.GoogleClientSecret)
            ? string.Empty
            : DpapiSecretProtector.Protect(window.GoogleClientSecret);
        _layoutState.DropboxAppKey = window.DropboxAppKey;
        await _settingsService.SaveAsync(_layoutState);
        ApplyCloudOptionsFromSettings();
        StatusMessage = "Cloud settings saved. Use Connect on a cloud card (or File → Open from Cloud) to sign in.";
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
    public void About()
    {
        MessageBox.Show(
            "PDF Workbench Pro\n\n" +
            $"Engine: {EngineCapabilities.EngineName}\n\n" +
            "View, organize, protect and convert PDFs, and open documents directly " +
            "from Microsoft OneDrive, Google Drive and Dropbox.\n\n" +
            "Cloud setup: see CLOUD_SETUP.md in the repository (Help → Cloud Setup Guide).",
            "About PDF Workbench Pro", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    [RelayCommand]
    public void OpenCloudSetupGuide()
    {
        Process.Start(new ProcessStartInfo(
            "https://github.com/Mujahidkadri43/PDFWorkbenchPro/blob/main/CLOUD_SETUP.md")
            { UseShellExecute = true });
    }

    private static void ApplyTheme(ThemeMode mode)
    {
        var uri = new Uri(mode == ThemeMode.Dark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml", UriKind.Relative);
        var dicts = System.Windows.Application.Current.Resources.MergedDictionaries;
        dicts.Clear();
        dicts.Add(new ResourceDictionary { Source = uri });
    }
}
