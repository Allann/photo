namespace Photo.Desktop.Community;

/// <summary>Turns a catalog file into the JPG a Share uploads. Only reads the file.</summary>
public static class ShareFiles
{
    public static async Task<RenderedShare> RenderAsync(FileId fileId, Func<FileId, AFile?> lookup)
    {
        var file = lookup(fileId);
        if (PathOf(file) is not { } path) return RenderedShare.Failed("Could not render a JPG: the file is no longer on disk.");
        try
        {
            var jpg = await ShareRender.RenderAsync(path, ShareCapture.From(file!));
            return new RenderedShare(jpg, Path.ChangeExtension(Path.GetFileName(path), ".jpg"), null);
        }
        catch (Exception e)
        {
            return RenderedShare.Failed($"Could not render a JPG: {e.Message}");
        }
    }

    /// <summary>The file's path when it is still in the library and on disk.</summary>
    internal static string? PathOf(AFile? file) =>
        file?.FilePath is { } path && File.Exists(path) ? path : null;
}
