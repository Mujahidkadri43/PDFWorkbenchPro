using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using PDFWorkbench.Application.Services;
using PDFWorkbench.Domain.Models;

namespace PDFWorkbench.Presentation.ViewModels;

public sealed partial class DocumentTabViewModel : ObservableObject
{
    public PdfDocumentHandle Handle { get; }
    public UndoRedoManager UndoRedo { get; } = new();

    [ObservableProperty] private string _title;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _totalPages;
    [ObservableProperty] private double _zoomPercent = 100.0;
    [ObservableProperty] private PageViewMode _viewMode = PageViewMode.Continuous;
    [ObservableProperty] private string _extractedTextPreview = string.Empty;
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private BitmapSource? _pageImage;
    [ObservableProperty] private PdfPageInfo? _selectedPage;
    [ObservableProperty] private PageThumbnailViewModel? _selectedThumbnail;
    [ObservableProperty] private bool _isShowingText;

    public ObservableCollection<PdfPageInfo> Pages { get; } = [];
    public ObservableCollection<PageThumbnailViewModel> Thumbnails { get; } = [];
    public ObservableCollection<PdfSearchHit> SearchHits { get; } = [];

    /// <summary>Raised when the user picks a different page in the page/thumbnail list.</summary>
    public Action<DocumentTabViewModel, int>? PageSelectionRequested { get; set; }

    public bool IsShowingPage => !IsShowingText;
    public bool IsCloudDocument => !string.IsNullOrEmpty(Handle.CloudProviderName);
    public string CloudLabel => IsCloudDocument ? $"☁ {Handle.CloudProviderName}" : string.Empty;

    public string PageIndicator => $"Page {CurrentPage} of {TotalPages}";

    /// <summary>On-screen width of the rendered page: physical size at 96 DPI, scaled by zoom.</summary>
    public double PageDisplayWidth
    {
        get
        {
            double widthPoints = SelectedPage?.WidthPoints
                ?? Pages.FirstOrDefault()?.WidthPoints
                ?? 595; // A4 width in points
            return Math.Max(200, widthPoints * 96.0 / 72.0 * ZoomPercent / 100.0);
        }
    }

    public double PageDisplayHeight
    {
        get
        {
            double heightPoints = SelectedPage?.HeightPoints
                ?? Pages.FirstOrDefault()?.HeightPoints
                ?? 842; // A4 height in points
            return Math.Max(200, heightPoints * 96.0 / 72.0 * ZoomPercent / 100.0);
        }
    }

    public DocumentTabViewModel(PdfDocumentHandle handle)
    {
        Handle = handle;
        _title = handle.DisplayName;
        _totalPages = handle.PageCount;
        RebuildPages();
    }

    /// <summary>Re-reads page list/thumbnail placeholders from the handle (after edits).</summary>
    public void RebuildPages()
    {
        Pages.Clear();
        foreach (var p in Handle.Pages)
            Pages.Add(p);
        Thumbnails.Clear();
        foreach (var p in Handle.Pages)
            Thumbnails.Add(new PageThumbnailViewModel(p.PageNumber) { IsCurrent = p.PageNumber == CurrentPage });
        TotalPages = Handle.PageCount;
        SelectedPage = Pages.FirstOrDefault(p => p.PageNumber == CurrentPage) ?? Pages.FirstOrDefault();
        SelectedThumbnail = Thumbnails.FirstOrDefault(t => t.PageNumber == CurrentPage);
        OnPropertyChanged(nameof(PageIndicator));
        OnPropertyChanged(nameof(PageDisplayWidth));
        OnPropertyChanged(nameof(CloudLabel));
        OnPropertyChanged(nameof(IsCloudDocument));
    }

    partial void OnSelectedPageChanged(PdfPageInfo? value)
    {
        OnPropertyChanged(nameof(PageDisplayWidth));
        OnPropertyChanged(nameof(PageDisplayHeight));
        if (value != null && value.PageNumber != CurrentPage)
            PageSelectionRequested?.Invoke(this, value.PageNumber);
    }

    partial void OnSelectedThumbnailChanged(PageThumbnailViewModel? value)
    {
        if (value != null && value.PageNumber != CurrentPage)
            PageSelectionRequested?.Invoke(this, value.PageNumber);
    }

    partial void OnCurrentPageChanged(int value)
    {
        foreach (var thumb in Thumbnails)
            thumb.IsCurrent = thumb.PageNumber == value;
        var thumbForPage = Thumbnails.FirstOrDefault(t => t.PageNumber == value);
        if (!ReferenceEquals(SelectedThumbnail, thumbForPage))
            SelectedThumbnail = thumbForPage;
        OnPropertyChanged(nameof(PageIndicator));
        OnPropertyChanged(nameof(PageDisplayWidth));
        OnPropertyChanged(nameof(PageDisplayHeight));
    }

    partial void OnZoomPercentChanged(double value)
    {
        OnPropertyChanged(nameof(PageDisplayWidth));
        OnPropertyChanged(nameof(PageDisplayHeight));
    }

    partial void OnIsShowingTextChanged(bool value) =>
        OnPropertyChanged(nameof(IsShowingPage));
}
