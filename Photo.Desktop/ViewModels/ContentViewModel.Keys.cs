using Avalonia.Input;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Services;

namespace Photo.Desktop.ViewModels;

/// <summary>Keyboard shortcuts of the content area (Content.vue handleLocalKeyDown + global keydown).</summary>
public sealed partial class ContentViewModel
{
    /// <summary>Hooks the view provides for geometry-dependent keys.</summary>
    public Func<int, bool, bool, int>? NextIndexByRow { get; set; }
    /// <summary>The active preview (quick view / filmstrip) zoom commands.</summary>
    public Action<bool>? PreviewZoom { get; set; }
    public Action? PreviewTogglePlay { get; set; }

    bool NothingSelectedInSelectMode => SelectMode && SelectedCount == 0;

    /// <summary>Handle a key in the content pane. Returns true when it was consumed.</summary>
    public bool HandleKey(KeyEventArgs e)
    {
        var key = e.Key;
        bool shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;

        if (Shortcuts.Matches("file.paste", e))
        {
            _ = PasteClipboard();
            return true;
        }
        if (IsMapView && key == Key.Space) return true;
        if (key is Key.LeftShift or Key.RightShift)
        {
            if (SelectedIndex >= 0) _keyboardAnchor = SelectedIndex;
            return false;
        }
        if (SelectMode && Shortcuts.Matches("file.selectNone", e))
        {
            SelectNone();
            return true;
        }
        if (SelectMode && Shortcuts.Matches("file.invertSelection", e))
        {
            _ = InvertSelection();
            return true;
        }
        if (Shortcuts.Matches("meta.info", e))
        {
            ToggleInfoPanel();
            return true;
        }
        if (Shortcuts.Matches("view.close", e))
        {
            if (SelectMode && QuickViewVisible) { CloseQuickView(); return true; }
            if (SelectMode)
            {
                if (SelectedCount > 0) SelectNone();
                else SetSelectMode(false);
                return true;
            }
            if (QuickViewVisible) { CloseQuickView(); return true; }
            if (TempViewMode != "none") { _ = ExitTempView(); return true; }
            if (Settings.RightPanel.Show) { Settings.RightPanel.Show = false; return true; }
        }
        if (Shortcuts.Matches("file.selectAll", e))
        {
            _ = SelectAll();
            return true;
        }
        if (SelectedIndex < 0 || FileCount == 0) return false;

        if (IsSlideShow && !Shortcuts.Matches("view.close", e) && !Shortcuts.Matches("view.cycleBackground", e)
            && Shortcuts.MatchedViewBackground(e) is null && !Shortcuts.Matches("slideshow.toggle", e))
            return false;

        if (Shortcuts.MatchedRating(e) is { } rating)
        {
            if (!NothingSelectedInSelectMode) _ = SetRating(rating);
            return true;
        }
        if (Shortcuts.MatchedCulling(e) is { } culling)
        {
            if (!NothingSelectedInSelectMode) _ = SetCulling(culling);
            return true;
        }
        if (Shortcuts.Matches("file.searchSimilar", e))
        {
            if (!NothingSelectedInSelectMode && SelectedFile is { } f) _ = EnterSimilarSearch(f);
            return true;
        }
        if (Shortcuts.Matches("file.openExternalApp", e))
        {
            if (!NothingSelectedInSelectMode) _ = OpenInExternalApp(null);
            return true;
        }
        if (Shortcuts.Matches("file.reveal", e))
        {
            if (!NothingSelectedInSelectMode && SelectedFile?.FilePath is { } path) Utils.RevealPath(path);
            return true;
        }
        bool previewActive = ActivePreviewMode != "none";
        if (previewActive && Shortcuts.Matches("view.cycleBackground", e))
        {
            CycleViewBackground();
            return true;
        }
        if (previewActive && Shortcuts.MatchedViewBackground(e) is { } background)
        {
            Settings.Settings.ViewBackground = background;
            return true;
        }
        if ((QuickViewVisible || IsFilmstripView) && Shortcuts.Matches("slideshow.toggle", e))
        {
            ToggleSlideShow();
            return true;
        }
        if (Shortcuts.Matches("view.zoomIn", e))
        {
            if (previewActive) PreviewZoom?.Invoke(true);
            else SetGridSize(GridSize + 10);
            return true;
        }
        if (Shortcuts.Matches("view.zoomOut", e))
        {
            if (previewActive) PreviewZoom?.Invoke(false);
            else SetGridSize(GridSize - 10);
            return true;
        }
        if (Shortcuts.Matches("meta.favorite", e))
        {
            _ = ToggleFavorite();
            return true;
        }
        if (Shortcuts.Matches("meta.tag", e))
        {
            if (!NothingSelectedInSelectMode) _ = EditTags();
            return true;
        }
        if (Shortcuts.Matches("meta.collection", e))
        {
            if (!NothingSelectedInSelectMode) _ = AddToCollection();
            return true;
        }
        if (Shortcuts.Matches("meta.comment", e))
        {
            if (!NothingSelectedInSelectMode) _ = EditComment();
            return true;
        }
        if (Shortcuts.Matches("meta.rotate", e) || Shortcuts.Matches("meta.rotateCounterclockwise", e))
        {
            if (!NothingSelectedInSelectMode) _ = Rotate(shift || Shortcuts.Matches("meta.rotateCounterclockwise", e) ? -90 : 90);
            return true;
        }
        if (Shortcuts.Matches("file.moveTo", e))
        {
            if (!NothingSelectedInSelectMode) _ = MoveWithinLibrary();
            return true;
        }
        if (Shortcuts.Matches("file.moveToFolder", e))
        {
            if (!NothingSelectedInSelectMode) _ = MoveToFolder();
            return true;
        }
        if (Shortcuts.Matches("file.rename", e))
        {
            _ = Rename();
            return true;
        }
        if (Shortcuts.Matches("file.openNewWindow", e))
        {
            if (!NothingSelectedInSelectMode) OpenViewerRequested?.Invoke(SelectedIndex);
            return true;
        }
        if (Shortcuts.Matches("file.copy", e))
        {
            if (!NothingSelectedInSelectMode) _ = CopyToClipboard();
            return true;
        }
        if (Shortcuts.Matches("file.editImage", e))
        {
            if (!NothingSelectedInSelectMode && SelectedFile is { IsImage: true }) EditRequested?.Invoke(SelectedIndex);
            return true;
        }
        if (Shortcuts.Matches("file.trash", e))
        {
            if (!NothingSelectedInSelectMode) _ = Trash();
            return true;
        }
        if (Shortcuts.Matches("view.first", e))
        {
            SelectIndex(0);
            return true;
        }
        if (Shortcuts.Matches("view.last", e))
        {
            SelectIndex(FileCount - 1);
            return true;
        }
        if (Shortcuts.Matches("view.pageUp", e) || Shortcuts.Matches("view.pageDown", e))
        {
            if (previewActive || IsSlideShow) return true;
            bool down = Shortcuts.Matches("view.pageDown", e);
            if (NextIndexByRow?.Invoke(SelectedIndex, down, true) is { } next and >= 0) SelectIndex(next);
            return true;
        }
        if (HandleQuickPreviewShortcut(e)) return true;

        bool filmstrip = IsFilmstripView;
        bool? direction = key == Key.Right || (filmstrip && key == Key.Down) ? true
            : key == Key.Left || (filmstrip && key == Key.Up) ? false : null;
        if (direction is { } dir)
        {
            if (shift && !previewActive)
            {
                _ = ToggleKeyboardSelection(dir);
                return true;
            }
            Navigate(dir);
            return true;
        }
        if (key is Key.Up or Key.Down)
        {
            if (previewActive) return true;
            if (NextIndexByRow?.Invoke(SelectedIndex, key == Key.Down, false) is { } next and >= 0) SelectIndex(next);
            return true;
        }
        return false;
    }

    bool HandleQuickPreviewShortcut(KeyEventArgs e)
    {
        if (!Shortcuts.Matches("view.quickPreview", e)) return false;
        if (e.Key == Key.Enter)
        {
            if (!QuickViewVisible && !IsFilmstripView)
            {
                QuickViewVisible = true;
                QuickViewZoomFit = true;
            }
            return true;
        }
        if (e.Key != Key.Space) return false;
        if (ActivePreviewMode == "quick-view")
        {
            if (SelectedFile is { IsVideo: true }) PreviewTogglePlay?.Invoke();
            else QuickViewZoomFit = !QuickViewZoomFit;
        }
        else if (ActivePreviewMode == "filmstrip")
        {
            FilmstripZoomFit = !FilmstripZoomFit;
        }
        else
        {
            QuickViewVisible = true;
            QuickViewZoomFit = true;
        }
        return true;
    }

    public void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key is Key.LeftShift or Key.RightShift) _keyboardAnchor = -1;
    }
}
