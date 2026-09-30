using Photo.Library.Core;
using Photo.Library.Data;
using Microsoft.Data.Sqlite;

namespace Photo.Library.Tests;

/// <summary>The images a collection would be Shared as a Series from, in the collection's order (#36).</summary>
public sealed class CollectionImagesTests : IDisposable
{
    readonly SqliteConnection _conn = new("Data Source=:memory:");

    public CollectionImagesTests()
    {
        _conn.Open();
        _conn.ExecBatch("""
            CREATE TABLE afiles (id INTEGER PRIMARY KEY, file_type INTEGER NOT NULL);
            CREATE TABLE acollections_files (collection_id INTEGER NOT NULL, file_id INTEGER NOT NULL, added_at INTEGER NOT NULL,
                PRIMARY KEY (collection_id, file_id));
            -- 1 image, 2 video, 3 RAW
            INSERT INTO afiles (id, file_type) VALUES (10, 1), (11, 2), (12, 3), (13, 1), (14, 1);
            INSERT INTO acollections_files (collection_id, file_id, added_at) VALUES
                (1, 13, 100), (1, 11, 150), (1, 10, 200), (1, 12, 200), (2, 14, 50);
            """);
    }

    public void Dispose() => _conn.Dispose();

    [Fact]
    public void Images_and_RAWs_come_in_the_order_they_were_added_without_videos_or_other_collections()
    {
        var ids = ACollection.ImageFileIds(_conn, new CollectionId(1));

        Assert.Equal([13L, 10L, 12L], ids.Select(i => i.Value));
    }

    [Fact]
    public void An_empty_collection_has_no_images() =>
        Assert.Empty(ACollection.ImageFileIds(_conn, new CollectionId(3)));
}
