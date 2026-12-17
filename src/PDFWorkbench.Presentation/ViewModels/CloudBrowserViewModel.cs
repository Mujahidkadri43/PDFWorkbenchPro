using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PDFWorkbench.Domain.Interfaces;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Presentation.ViewModels;

public enum CloudBrowserMode { OpenPdf, ChooseFolder }

/// <summary>Browse folders/PDFs in one cloud provider and pick a document (or a folder).</summary>
public sealed partial class CloudBrowserViewModel : ObservableObject
{
    private readonly ICloudStorageProvider _provider;
    private readonly List<(string? Id, string Name)> _trail = [(null, "Home")];
    private List<CloudItem> _allItems = [];

    public CloudBrowserMode Mode { get; }
    public string ProviderName => _provider.ProviderName;
    public string Title => Mode == CloudBrowserMode.OpenPdf
        ? $"Open from {ProviderName}" : $"Choose a {ProviderName} folder";
    public string PrimaryButtonText => Mode == CloudBrowserMode.OpenPdf ? "Open" : "Upload here";

    public ObservableCollection<CloudItem> Items { get; } = [];

    [ObservableProperty] private CloudItem? _selectedItem;
    [ObservableProperty] private string _filterText = string.Empty;
    [ObservableProperty] private string _statusText = "Loading...";
    [ObservableProperty] private string _accountText = string.Empty;
    [ObservableProperty] private string _breadcrumb = "Home";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _canGoBack;

    /// <summary>Set when the user picks a PDF (OpenPdf mode).</summary>
    public CloudItem? ChosenItem { get; private set; }
    /// <summary>Folder the user is currently in (for ChooseFolder mode / upload target).</summary>
    public string? CurrentFolderId => _trail[^1].Id;
    public string CurrentFolderName => _trail[^1].Name;
    /// <summary>Upload target: the selected folder if one is highlighted, else the current folder.</summary>
    public string? TargetFolderId => SelectedItem is { IsFolder: true } ? SelectedItem.Id : CurrentFolderId;
    public string TargetFolderName => SelectedItem is { IsFolder: true } ? SelectedItem.Name : CurrentFolderName;

    public event Action? RequestClose;

    public CloudBrowserViewModel(ICloudStorageProvider provider, CloudBrowserMode mode)
    {
        _provider = provider;
        Mode = mode;
    }

    public async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            var account = await _provider.TryRestoreSessionAsync()
                          ?? await _provider.ConnectAsync();
            AccountText = string.IsNullOrEmpty(account.Email)
                ? "Connected" : $"Connected as {account.Email}";
            await LoadCurrentFolderAsync();
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
        finally { IsBusy = false; }
    }

    private async Task LoadCurrentFolderAsync()
    {
        IsBusy = true;
        StatusText = $"Loading {CurrentFolderName}...";
        try
        {
            var items = await _provider.ListFolderAsync(CurrentFolderId);
            // Show folders and PDFs; other file types can't be opened here.
            _allItems = items.Where(i => i.IsFolder || i.IsPdf).ToList();
            ApplyFilter();
            Breadcrumb = string.Join("  ›  ", _trail.Select(t => t.Name));
            CanGoBack = _trail.Count > 1;
            var hidden = items.Count - _allItems.Count;
            StatusText = $"{_allItems.Count(i => i.IsFolder)} folder(s), {_allItems.Count(i => i.IsPdf)} PDF(s)" +
                         (hidden > 0 ? $" ({hidden} non-PDF file(s) hidden)" : string.Empty);
        }
        catch (Exception ex)
        {
            StatusText = ex.Message;
        }
        finally { IsBusy = false; }
    }

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        Items.Clear();
        foreach (var item in _allItems.Where(i =>
                     string.IsNullOrWhiteSpace(FilterText) ||
                     i.Name.Contains(FilterText, StringComparison.OrdinalIgnoreCase)))
            Items.Add(item);
    }

    /// <summary>Double-click / Enter on an item.</summary>
    public async Task ActivateAsync(CloudItem? item)
    {
        if (item == null) return;
        if (item.IsFolder)
        {
            _trail.Add((item.Id, item.Name));
            FilterText = string.Empty;
            await LoadCurrentFolderAsync();
        }
        else if (Mode == CloudBrowserMode.OpenPdf)
        {
            ChosenItem = item;
            RequestClose?.Invoke();
        }
    }

    [RelayCommand]
    public async Task OpenSelectedAsync() => await ActivateAsync(SelectedItem);

    [RelayCommand]
    public async Task GoBackAsync()
    {
        if (_trail.Count <= 1) return;
        _trail.RemoveAt(_trail.Count - 1);
        FilterText = string.Empty;
        await LoadCurrentFolderAsync();
    }

    [RelayCommand]
    public async Task GoHomeAsync()
    {
        _trail.Clear();
        _trail.Add((null, "Home"));
        FilterText = string.Empty;
        await LoadCurrentFolderAsync();
    }

    [RelayCommand]
    public async Task RefreshAsync() => await LoadCurrentFolderAsync();

    /// <summary>ChooseFolder mode: accept the folder currently being viewed.</summary>
    [RelayCommand]
    public void ChooseCurrentFolder() => RequestClose?.Invoke();

    [RelayCommand]
    public async Task NewFolderAsync()
    {
        var name = Views.InputDialog.Show(
            System.Windows.Application.Current.Windows.OfType<System.Windows.Window>()
                .FirstOrDefault(w => w.IsActive),
            "New folder", $"Name for the new folder in {CurrentFolderName}:");
        if (string.IsNullOrWhiteSpace(name)) return;
        IsBusy = true;
        try
        {
            await _provider.CreateFolderAsync(CurrentFolderId, name.Trim());
            await LoadCurrentFolderAsync();
        }
        catch (Exception ex) { StatusText = ex.Message; }
        finally { IsBusy = false; }
    }
}
