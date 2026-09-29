using Photo.Desktop.Models;
using Photo.Desktop.ViewModels;

namespace Photo.Desktop.Tests;

/// <summary>The rules behind which file-menu entries show and are enabled.</summary>
public sealed class FileMenuRulesTests
{
    static FileItem Item(long fileType, string? subtype = null, string? companion = null) =>
        new(new AFile { Id = new FileId(1), FileType = fileType, MediaSubtype = subtype, LivePhotoVideoPath = companion });

    [Theory]
    [InlineData(true, false, true, true, true)]
    [InlineData(false, false, true, true, false)]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, false, false, true, false)]
    [InlineData(true, false, true, false, false)]
    public void An_album_cover_is_an_image_in_an_album_while_browsing_albums(bool browsing, bool inCollection, bool image, bool album, bool allowed) =>
        Assert.Equal(allowed, FileMenu.CoverAllowed(browsing, inCollection, image, album));

    [Fact]
    public void Wallpaper_needs_a_JPEG_or_a_RAW_with_its_paired_JPEG()
    {
        Assert.True(FileMenu.CanSetWallpaper(Item(1)));
        Assert.True(FileMenu.CanSetWallpaper(Item(3, "raw_jpeg_pair", "C:/a.jpg")));
        Assert.False(FileMenu.CanSetWallpaper(Item(3, "raw_jpeg_pair", "")));
        Assert.False(FileMenu.CanSetWallpaper(Item(3)));
        Assert.False(FileMenu.CanSetWallpaper(Item(2)));
    }

    [Fact]
    public void A_selection_is_images_or_videos_only_when_it_is_all_one_kind()
    {
        Assert.Equal("image", FileMenu.SelectionKind([Item(1), Item(3)]));
        Assert.Equal("video", FileMenu.SelectionKind([Item(2)]));
        Assert.Null(FileMenu.SelectionKind([Item(1), Item(2)]));
        Assert.Null(FileMenu.SelectionKind([]));
    }
}
