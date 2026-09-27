using System.Runtime.InteropServices;
using Photo.Library.Core;
using Photo.Library.Services;

namespace Photo.Library.Data;

public sealed partial class AFile
{
    /// <summary>Query embedding from search text or a similar-image file id.</summary>
    public static float[]? GetQueryEmbedding(ImageSearchParams p)
    {
        if (p.SearchText.Length > 0) return AiEngine.Instance.EncodeText(p.SearchText);
        if (p.FileId is { } fileId)
        {
            try { return GetEmbeddingById(fileId); }
            catch
            {
                GenerateEmbedding(fileId);
                return GetEmbeddingById(fileId);
            }
        }
        return null;
    }

    /// <summary>Generate and store the CLIP image embedding for a file (<paramref name="force"/> replaces an existing one).</summary>
    public static string GenerateEmbedding(FileId fileId, bool force = false)
    {
        var file = GetFileInfo(fileId) ?? throw new PhotoLibraryException("File not found");
        if (file.FileType != 1 && file.FileType != 3) throw new PhotoLibraryException("File is not an image");
        var filePath = file.FilePath ?? throw new PhotoLibraryException("File path not resolved");

        if (!force)
        {
            try
            {
                if (GetEmbeddingById(fileId).Length > 0) return "Embedding already exists";
            }
            catch { /* not embedded yet */ }
        }

        // Prefer the cached thumbnail (much faster than decoding the original).
        float[] embedding;
        var thumb = AThumb.Fetch(fileId);
        if (thumb?.ThumbData is { } bytes)
        {
            try { embedding = AiEngine.Instance.EncodeImageFromBytes(bytes); }
            catch
            {
                try { embedding = AiEngine.Instance.EncodeImage(filePath); }
                catch (Exception e) when (e is not PhotoLibraryException)
                {
                    throw new PhotoLibraryException($"Embedding panic while encoding original image: {filePath}");
                }
            }
        }
        else
        {
            try { embedding = AiEngine.Instance.EncodeImage(filePath); }
            catch (Exception e) when (e is not PhotoLibraryException)
            {
                throw new PhotoLibraryException($"Embedding panic while encoding original image: {filePath}");
            }
        }

        try { UpdateEmbedding(fileId, embedding); }
        catch (Exception e) { throw new PhotoLibraryException($"DB Error: {e.Message}"); }
        return "Embedding generated and saved";
    }

    public static int UpdateEmbedding(FileId fileId, float[] embedding)
    {
        var bytes = MemoryMarshal.AsBytes(embedding.AsSpan()).ToArray();
        if (!BitConverter.IsLittleEndian) Array.Reverse(bytes); // stored little-endian, never hit in practice
        using var conn = Database.Open();
        // A new embedding (new or changed content) invalidates the file's subject classification and face count.
        return conn.Exec("UPDATE afiles SET embeds = ?1, embeds_ver = ?3, subjects_ver = 0, subject_faces = NULL, subject_face_scale = NULL WHERE id = ?2",
            bytes, fileId, AiEngine.EmbeddingVersion);
    }

    public static float[] GetEmbeddingById(FileId fileId)
    {
        using var conn = Database.Open();
        var blob = conn.QueryRowOpt("SELECT embeds FROM afiles WHERE id = ?1 AND embeds IS NOT NULL", r => r.Blob(0), fileId)
            ?? throw new PhotoLibraryException("Image embedding not found");
        return BlobToFloats(blob);
    }

    public static float[] BlobToFloats(byte[] blob) =>
        MemoryMarshal.Cast<byte, float>(blob.AsSpan(0, blob.Length - blob.Length % 4)).ToArray();

    public static List<AFile> SearchSimilarImages(ImageSearchParams p)
    {
        var embedding = GetQueryEmbedding(p) ?? throw new PhotoLibraryException("No file_id or search_text provided");

        var query = """
            SELECT a.id, a.embeds
            FROM afiles a
            LEFT JOIN afolders b ON a.folder_id = b.id
            WHERE a.embeds IS NOT NULL
            """;
        query += " AND " + SearchExclusionCondition("b");
        var inaccessible = Utils.InaccessibleAlbumIds();
        if (inaccessible.Count > 0) query += $" AND b.album_id NOT IN ({string.Join(",", inaccessible)})";
        query += AlbumFilterSql("a");
        if (BuildFileTypeCondition(p.FileType) is { } ft) query += " AND " + ft;

        float threshold = Math.Clamp(p.Threshold, 0f, 1f);
        float queryNorm = MathF.Sqrt(embedding.Sum(v => v * v));
        var scores = new List<(FileId Id, float Score)>();
        using (var conn = Database.Open())
        {
            foreach (var (id, blob) in conn.Stream(query, r => (r.Id<FileId>(0), r.Blob(1)!)))
            {
                float score = CosineSimilarityBlob(embedding, queryNorm, blob);
                if (score > threshold) scores.Add((id, score));
            }
        }
        scores.Sort((a, b) => b.Score.CompareTo(a.Score));

        var resultIds = scores.Select(s => s.Id).ToList();
        var filesById = GetFilesByIds(resultIds).Where(f => f.Id is not null).ToDictionary(f => f.Id!.Value);
        var results = resultIds.Where(filesById.ContainsKey).Select(id => filesById[id]).ToList();
        Log.Info($"Returning {results.Count} files");
        return results;
    }

    static float CosineSimilarityBlob(float[] query, float queryNorm, byte[] blob)
    {
        if (queryNorm == 0f || blob.Length % 4 != 0) return 0f;
        var values = MemoryMarshal.Cast<byte, float>(blob.AsSpan());
        if (values.Length != query.Length) return 0f;
        float dot = 0f, norm = 0f;
        for (int i = 0; i < values.Length; i++)
        {
            dot += query[i] * values[i];
            norm += values[i] * values[i];
        }
        float fileNorm = MathF.Sqrt(norm);
        return fileNorm == 0f ? 0f : dot / (queryNorm * fileNorm);
    }
}
