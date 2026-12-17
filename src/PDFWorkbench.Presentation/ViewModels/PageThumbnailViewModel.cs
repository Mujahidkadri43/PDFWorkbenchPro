using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PDFWorkbench.Presentation.ViewModels;

public sealed partial class PageThumbnailViewModel : ObservableObject
{
    public int PageNumber { get; }
    [ObservableProperty] private BitmapSource? _thumbnail;
    [ObservableProperty] private bool _isCurrent;

    public PageThumbnailViewModel(int pageNumber) => PageNumber = pageNumber;
}
