namespace Photo.Desktop.Views;

/// <summary>
/// Gallery items being dragged inside the app (content → album folder / collection).
/// Avalonia drag data is process-local anyway; keeping the ids here avoids serializing them.
/// </summary>
public static class ContentDrag
{
    public static IReadOnlyList<FileId>? Current { get; set; }
}
