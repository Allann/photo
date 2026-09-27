using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Photo.Desktop.Models;

public enum ThumbState { None, Loading, Loaded, Failed }

/// <summary>A loaded file in the content list plus its client-side state (selection, thumbnail, pending rotation).</summary>
public sealed partial class FileItem : ObservableObject
{
    public FileItem(AFile file)
    {
        File = file;
        Rotate = file.Rotate ?? 0;
    }

    /// <summary>The catalog record. Replace via <see cref="Update"/> so observers refresh.</summary>
    public AFile File { get; private set; }

    public FileId Id => File.Id ?? throw new InvalidOperationException("A gallery item always wraps an indexed file.");
    public string Name => File.Name;
    public string? FilePath => File.FilePath;
    public long Size => File.Size;
    public long FileType => File.FileType ?? 0;
    public bool IsImage => FileType is 1 or 3;
    public bool IsVideo => FileType == 2;
    public bool IsRaw => FileType == 3;

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial Bitmap? Thumbnail { get; set; }
    [ObservableProperty] public partial ThumbState ThumbState { get; set; }

    /// <summary>Display rotation in degrees (may exceed 360 while animating, like the original).</summary>
    [ObservableProperty] public partial int Rotate { get; set; }

    /// <summary>Bumped whenever <see cref="File"/> is replaced or mutated in place.</summary>
    [ObservableProperty] public partial int Version { get; set; }

    public double AspectRatio
    {
        get
        {
            double w = File.Width is > 0 ? File.Width.Value : 100;
            double h = File.Height is > 0 ? File.Height.Value : 100;
            double ratio = w / h;
            return (Rotate % 180 + 180) % 180 != 0 ? 1 / ratio : ratio;
        }
    }

    public void Update(AFile file)
    {
        File = file;
        Rotate = file.Rotate ?? Rotate;
        Version++;
        OnPropertyChanged(nameof(File));
    }

    /// <summary>Signal that fields of <see cref="File"/> were changed in place.</summary>
    public void Touch()
    {
        Version++;
        OnPropertyChanged(nameof(File));
    }
}

/// <summary>A row of the grouped grid: a group header, or a reference to an item in the flat file list.</summary>
public sealed class GridRow
{
    public bool IsGroup { get; init; }
    public string GroupId { get; init; } = "";
    public string Label { get; set; } = "";
    public string? CountLabel { get; init; }
    public long Count { get; init; }
    public long Size { get; init; }
    public string? Icon { get; init; }
    /// <summary>Index into the flat file list for item rows.</summary>
    public int FileIndex { get; init; } = -1;
}
