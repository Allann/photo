using Photo.Desktop.Controls;
using Photo.Desktop.Theming;

namespace Photo.Desktop.Tests;

/// <summary>Which badges a thumbnail shows, and in what order (drawing aside).</summary>
public sealed class ThumbnailBadgeTests
{
    static readonly ThemePalette Palette = ThemeCatalog.Get("dark");

    static string[] Top(AFile file, int rotate = 0) =>
        ThumbnailCell.TopBadges(file, rotate, Palette).Select(b => string.Join("+", b.Select(p => $"{p.Icon}:{p.Text}"))).ToArray();

    static string[] Bottom(AFile file, string? dedup = null) =>
        ThumbnailCell.BottomBadges(file, dedup).Select(b => b.Single().Text ?? b.Single().Icon!).ToArray();

    [Fact]
    public void A_plain_file_has_no_badges()
    {
        Assert.Empty(Top(new AFile()));
        Assert.Empty(Bottom(new AFile()));
    }

    [Fact]
    public void A_favourite_shows_a_heart_with_its_rating_then_the_culling_flag()
    {
        Assert.Equal(["heart-fill:4+flag-fill:"], Top(new AFile { IsFavorite = true, Rating = 4, CullingFlag = 1 }));
        Assert.Equal(["heart-fill:"], Top(new AFile { IsFavorite = true }));
    }

    [Fact]
    public void A_rated_file_shows_a_star_and_a_rejected_one_its_flag()
    {
        Assert.Equal(["star-filled:3+flag-off:"], Top(new AFile { Rating = 3, CullingFlag = 2 }));
        Assert.Equal(["flag-fill:"], Top(new AFile { CullingFlag = 1 }));
        Assert.Empty(Top(new AFile { IsFavorite = false, Rating = 0, CullingFlag = 0 }));
    }

    [Fact]
    public void Tags_collections_comments_and_rotation_share_one_badge()
    {
        var badges = ThumbnailCell.TopBadges(new AFile { HasTags = true, HasCollections = true, Comments = "note" }, -90, Palette);

        var meta = Assert.Single(badges);
        Assert.Equal(["tag", "bookmark", "comment", "rotate-right"], meta.Select(p => p.Icon));
        Assert.Equal(270, meta[^1].IconRotation);
        Assert.Empty(Top(new AFile { HasTags = false, Comments = "" }, rotate: 360));
    }

    [Fact]
    public void Rating_comes_before_metadata()
    {
        Assert.Equal(["star-filled:5", "tag:"], Top(new AFile { Rating = 5, HasTags = true }));
    }

    [Fact]
    public void Bottom_badges_show_RAW_pairs_video_length_and_duplicate_review_in_order()
    {
        var file = new AFile { MediaSubtype = "raw_jpeg_pair", LivePhotoVideoPath = @"C:\p\a.HEIC", FileType = 2, Duration = TimeSpan.FromSeconds(75) };

        Assert.Equal(["RAW+HEIC", "1:15", "KEEP"], Bottom(file, "keep"));
        Assert.Equal(["DUP"], Bottom(new AFile(), "dup"));
        Assert.Empty(Bottom(new AFile { FileType = 1, Duration = TimeSpan.FromSeconds(5) }, ""));
    }

    [Theory]
    [InlineData("heic", "RAW+HEIC")]
    [InlineData("hif", "RAW+HEIC")]
    [InlineData("jpg", "RAW+JPEG")]
    public void Raw_pairs_are_named_by_their_companion(string extension, string label) =>
        Assert.Equal(label, ThumbnailCell.PairLabel(extension));

    [Theory]
    [InlineData("live_photo", "C:/a.mov", "image_viewer.live")]
    [InlineData("live_photo", null, null)]
    [InlineData("motion_photo", null, "image_viewer.motion")]
    [InlineData(null, null, null)]
    public void Live_and_motion_photos_are_labelled(string? subtype, string? video, string? key) =>
        Assert.Equal(key, ThumbnailCell.LiveKey(new AFile { MediaSubtype = subtype, LivePhotoVideoPath = video }));
}
