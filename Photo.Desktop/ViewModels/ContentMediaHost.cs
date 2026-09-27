using Photo.Desktop.Controls;
using Photo.Desktop.Models;

namespace Photo.Desktop.ViewModels;

/// <summary>Connects a <see cref="MediaViewer"/> to the content pane's selection (quick view / filmstrip preview).</summary>
public sealed class ContentMediaHost : IMediaViewerHost, IDisposable
{
    readonly ContentViewModel _vm;
    readonly bool _filmstrip;

    public ContentMediaHost(ContentViewModel vm, bool filmstrip)
    {
        _vm = vm;
        _filmstrip = filmstrip;
        _vm.PropertyChanged += OnChanged;
        _vm.FileMetaChanged += OnMeta;
    }

    public void Dispose()
    {
        _vm.PropertyChanged -= OnChanged;
        _vm.FileMetaChanged -= OnMeta;
    }

    void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ContentViewModel.SelectedIndex) or nameof(ContentViewModel.SelectedFile) or nameof(ContentViewModel.IsSlideShow)
            or nameof(ContentViewModel.QuickViewZoomFit) or nameof(ContentViewModel.FilmstripZoomFit) or nameof(ContentViewModel.FileCount))
            Changed?.Invoke();
    }

    void OnMeta(FileItem item)
    {
        if (ReferenceEquals(item, _vm.SelectedFile)) Changed?.Invoke();
    }

    public event Action? Changed;
    public FileItem? File => _vm.SelectedFile;
    public int Index => _vm.SelectedIndex;
    public int Count => _vm.FileCount;
    public bool IsSlideShow => _vm.IsSlideShow;
    public FileItem? NextFile => _vm.FileAt(_vm.SelectedIndex + 1);

    /// <summary>The viewer window keeps its own persisted zoom-fit state (mediaViewer.isZoomFit).</summary>
    public bool UseViewerZoomFit { get; init; }
    public Action? CloseAction { get; init; }

    public bool ZoomFit
    {
        get => UseViewerZoomFit ? Services.UiSettings.Instance.MediaViewer.IsZoomFit : _filmstrip ? _vm.FilmstripZoomFit : _vm.QuickViewZoomFit;
        set
        {
            if (UseViewerZoomFit)
            {
                Services.UiSettings.Instance.MediaViewer.IsZoomFit = value;
                Changed?.Invoke();
            }
            else if (_filmstrip) _vm.FilmstripZoomFit = value;
            else _vm.QuickViewZoomFit = value;
        }
    }

    public void Navigate(bool next) => _vm.Navigate(next);
    public void ToggleSlideShow() => _vm.ToggleSlideShow();
    public void SlideShowVideoEnded() => _vm.SlideShowVideoEnded();
    public void RunAction(string action) => _ = _vm.RunAction(action, _vm.SelectedIndex);
    public void Close()
    {
        if (CloseAction is not null) CloseAction();
        else _vm.CloseQuickView();
    }

    public IReadOnlyList<MenuSpec> FileMenu() =>
        _vm.SelectedFile is { } file ? ViewModels.FileMenu.Single(_vm, file, _vm.SelectedIndex) : [];
}
