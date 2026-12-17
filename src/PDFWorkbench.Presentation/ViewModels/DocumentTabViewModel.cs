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
    [ObservableProperty] private bool _isShowingText;

    public ObservableCollection<PdfPageInfo> Pages { get; } = [];
    public ObservableCollection<PdfSearchHit> SearchHits { get; } = [];

    /// <summary>Raised when the user picks a different page in the page list.</summary>
    public Action<DocumentTabViewModel, int>? PageSelectionRequested { get; set; }

    public bool IsShowingPage => !IsShowingText;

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

    public DocumentTabViewModel(PdfDocumentHandle handle)
    {
        Handle = handle;
        _title = handle.DisplayName;
        _totalPages = handle.PageCount;
        foreach (var p in handle.Pages)
            Pages.Add(p);
        _selectedPage = Pages.FirstOrDefault();
    }

    partial void OnSelectedPageChanged(PdfPageInfo? value)
    {
        OnPropertyChanged(nameof(PageDisplayWidth));
        if (value != null && value.PageNumber != CurrentPage)
            PageSelectionRequested?.Invoke(this, value.PageNumber);
    }

    partial void OnCurrentPageChanged(int value)
    {
        OnPropertyChanged(nameof(PageIndicator));
        OnPropertyChanged(nameof(PageDisplayWidth));
    }

    partial void OnZoomPercentChanged(double value) =>
        OnPropertyChanged(nameof(PageDisplayWidth));

    partial void OnIsShowingTextChanged(bool value) =>
        OnPropertyChanged(nameof(IsShowingPage));
}
