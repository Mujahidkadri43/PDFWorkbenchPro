using System.Collections.ObjectModel;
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

    public ObservableCollection<PdfPageInfo> Pages { get; } = [];
    public ObservableCollection<PdfSearchHit> SearchHits { get; } = [];

    public DocumentTabViewModel(PdfDocumentHandle handle)
    {
        Handle = handle;
        _title = handle.DisplayName;
        _totalPages = handle.PageCount;
        foreach (var p in handle.Pages)
            Pages.Add(p);
    }
}
