using System.Globalization;
using ImageMagick;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Photo.Library.Services;

public sealed class FaceIndexProgress
{
    public long Current { get; set; }
    public long Total { get; set; }
    public long FacesFound { get; set; }
    public string Phase { get; set; } = "indexing";
}

public sealed class FaceStats
{
    public long Total { get; set; }
    public long Processed { get; set; }
    public long Unprocessed { get; set; }
    public long Faces { get; set; }
}

public sealed class FaceBox
{
    public float X { get; set; }
    public float Y { get; set; }
    public float Width { get; set; }
    public float Height { get; set; }
    public float Confidence { get; set; }
}

public sealed record FaceData(FaceBox Bbox, float[] Embedding);

/// <summary>Face detection (SCRFD det_500m) and embedding (MobileFaceNet w600k_mbf) via ONNX Runtime.</summary>
public sealed class FaceEngine
{
    public const string DetectionModel = "det_500m.onnx";
    public const string EmbeddingModel = "w600k_mbf.onnx";
    const float MinConfidence = 0.65f;
    const float MinBlurScore = 200f;

    InferenceSession? _detection;
    InferenceSession? _embedding;

    public bool IsLoaded => _detection is not null && _embedding is not null;

    public void LoadModels()
    {
        if (_detection is not null) return;
        var dir = AiEngine.ResourceModelDir;
        var detectionPath = Path.Combine(dir, DetectionModel);
        var embeddingPath = Path.Combine(dir, EmbeddingModel);
        if (!File.Exists(detectionPath)) throw new PhotoLibraryException($"Detection model not found at \"{detectionPath}\"");
        if (!File.Exists(embeddingPath)) throw new PhotoLibraryException($"Embedding model not found at \"{embeddingPath}\"");
        _detection = Load(detectionPath, "detection");
        _embedding = Load(embeddingPath, "embedding");
    }

    static InferenceSession Load(string path, string name)
    {
        try
        {
            return new InferenceSession(path, new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                IntraOpNumThreads = 4,
                // The detector's dynamic output shapes log a harmless warning on every run.
                LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR,
            });
        }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to load {name} model: {e.Message}"); }
    }

    /// <summary>Decoded RGB image held as a flat byte array.</summary>
    sealed class RgbImage(int width, int height, byte[] data)
    {
        public int Width { get; } = width;
        public int Height { get; } = height;
        public byte[] Data { get; } = data;

        public static RgbImage From(MagickImage img)
        {
            if (img.HasAlpha) img.Alpha(AlphaOption.Remove);
            using var pixels = img.GetPixels();
            var bytes = pixels.ToByteArray(0, 0, img.Width, img.Height, "RGB") ?? throw new PhotoLibraryException("Failed to read image pixels");
            return new RgbImage((int)img.Width, (int)img.Height, bytes);
        }

        public RgbImage Crop(int x, int y, int w, int h)
        {
            var result = new byte[w * h * 3];
            for (int row = 0; row < h; row++)
                Buffer.BlockCopy(Data, ((y + row) * Width + x) * 3, result, row * w * 3, w * 3);
            return new RgbImage(w, h, result);
        }

        public RgbImage Resize(int w, int h)
        {
            if (w == Width && h == Height) return this;
            var settings = new MagickReadSettings { Width = (uint)Width, Height = (uint)Height, Format = MagickFormat.Rgb, Depth = 8 };
            using var img = new MagickImage(Data, settings);
            img.FilterType = FilterType.Triangle;
            img.Resize(new MagickGeometry((uint)w, (uint)h) { IgnoreAspectRatio = true });
            return From(img);
        }
    }

    public (List<FaceData> Faces, (int Width, int Height) Size) ProcessImage(string path)
    {
        RgbImage img;
        try
        {
            using var magick = new MagickImage(path);
            img = RgbImage.From(magick);
        }
        catch (MagickException e) { throw new PhotoLibraryException($"Failed to open image: {e.Message}"); }
        return Process(img);
    }

    public (List<FaceData> Faces, (int Width, int Height) Size) ProcessImageFromBytes(byte[] bytes)
    {
        RgbImage img;
        try
        {
            using var magick = new MagickImage(bytes);
            img = RgbImage.From(magick);
        }
        catch (MagickException e) { throw new PhotoLibraryException($"Failed to load image from memory: {e.Message}"); }
        return Process(img);
    }

    /// <summary>
    /// Face boxes only, for subject classification: no recognition embedding, and no blur filter
    /// (soft-focus portraits are still portraits even if their faces are too soft to recognise).
    /// </summary>
    public (List<FaceBox> Faces, (int Width, int Height) Size) DetectFromBytes(byte[] bytes)
    {
        RgbImage img;
        try
        {
            using var magick = new MagickImage(bytes);
            img = RgbImage.From(magick);
        }
        catch (MagickException e) { throw new PhotoLibraryException($"Failed to load image from memory: {e.Message}"); }
        return (DetectFaces(img).Where(f => f.Confidence >= MinConfidence).ToList(), (img.Width, img.Height));
    }

    (List<FaceData>, (int, int)) Process(RgbImage img)
    {
        var results = new List<FaceData>();
        foreach (var face in DetectFaces(img))
        {
            if (face.Confidence < MinConfidence) continue;
            if (BlurScore(img, face) < MinBlurScore) continue;
            results.Add(new FaceData(face, GetEmbedding(img, face)));
        }
        return (results, (img.Width, img.Height));
    }

    List<FaceBox> DetectFaces(RgbImage img)
    {
        float originalW = img.Width, originalH = img.Height;
        float maxDim = Math.Max(originalW, originalH);
        int targetSize = maxDim < 640 ? ((int)maxDim + 31) / 32 * 32 : 640;
        float scale = targetSize / maxDim;
        int newW = (int)MathF.Round(originalW * scale), newH = (int)MathF.Round(originalH * scale);
        var resized = img.Resize(newW, newH);

        // Planes in B, G, R order, top-left aligned, zero padded.
        var tensor = new DenseTensor<float>([1, 3, targetSize, targetSize]);
        var buffer = tensor.Buffer.Span;
        int area = targetSize * targetSize;
        for (int y = 0; y < resized.Height; y++)
            for (int x = 0; x < resized.Width; x++)
            {
                int src = (y * resized.Width + x) * 3;
                int idx = y * targetSize + x;
                buffer[idx] = (resized.Data[src + 2] - 127.5f) / 128f;
                buffer[area + idx] = (resized.Data[src + 1] - 127.5f) / 128f;
                buffer[area * 2 + idx] = (resized.Data[src] - 127.5f) / 128f;
            }

        var detections = new List<FaceBox>();
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs;
        try { outputs = _detection!.Run([NamedOnnxValue.CreateFromTensor("input.1", tensor)]); }
        catch (Exception e) { throw new PhotoLibraryException($"Detection inference error: {e.Message}"); }
        using (outputs)
        {
            var list = outputs.ToList();
            int[] strides = [8, 16, 32];
            for (int i = 0; i < strides.Length; i++)
            {
                int stride = strides[i];
                var scores = list[i].AsTensor<float>().ToArray();
                var boxes = list[i + 3].AsTensor<float>().ToArray();
                int fm = targetSize / stride;
                int j = 0;
                for (int ay = 0; ay < fm; ay++)
                    for (int ax = 0; ax < fm; ax++)
                        for (int k = 0; k < 2; k++, j++)
                        {
                            if (j >= scores.Length) break;
                            float score = scores[j];
                            if (score < 0.6f) continue;
                            float cx = ax * stride, cy = ay * stride;
                            float x1 = cx - boxes[j * 4] * stride;
                            float y1 = cy - boxes[j * 4 + 1] * stride;
                            float x2 = cx + boxes[j * 4 + 2] * stride;
                            float y2 = cy + boxes[j * 4 + 3] * stride;
                            float invX = originalW / newW, invY = originalH / newH;
                            detections.Add(new FaceBox
                            {
                                X = x1 * invX,
                                Y = y1 * invY,
                                Width = (x2 - x1) * invX,
                                Height = (y2 - y1) * invY,
                                Confidence = score,
                            });
                        }
            }
        }
        return Nms(detections, 0.4f);
    }

    float[] GetEmbedding(RgbImage img, FaceBox bbox)
    {
        const float padding = 0.2f;
        int x = (int)Math.Max(bbox.X - bbox.Width * padding, 0);
        int y = (int)Math.Max(bbox.Y - bbox.Height * padding, 0);
        int w = (int)(bbox.Width * (1 + 2 * padding));
        int h = (int)(bbox.Height * (1 + 2 * padding));
        x = Math.Min(x, img.Width);
        y = Math.Min(y, img.Height);
        int maxX = Math.Min(x + w, img.Width), maxY = Math.Min(y + h, img.Height);
        if (maxX - x <= 0 || maxY - y <= 0) throw new PhotoLibraryException("Invalid face crop");
        var face = img.Crop(x, y, maxX - x, maxY - y).Resize(112, 112);

        var tensor = new DenseTensor<float>([1, 3, 112, 112]);
        var buffer = tensor.Buffer.Span;
        const int area = 112 * 112;
        for (int i = 0; i < area; i++)
        {
            buffer[i] = (face.Data[i * 3] - 127.5f) / 128f;
            buffer[area + i] = (face.Data[i * 3 + 1] - 127.5f) / 128f;
            buffer[area * 2 + i] = (face.Data[i * 3 + 2] - 127.5f) / 128f;
        }

        float[] embedding;
        try
        {
            using var outputs = _embedding!.Run([NamedOnnxValue.CreateFromTensor("input.1", tensor)]);
            embedding = outputs.First().AsTensor<float>().ToArray();
        }
        catch (Exception e) { throw new PhotoLibraryException($"Embedding inference error: {e.Message}"); }

        float norm = MathF.Sqrt(embedding.Sum(v => v * v));
        if (!float.IsFinite(norm) || norm <= float.Epsilon) throw new PhotoLibraryException("Invalid face embedding norm");
        for (int i = 0; i < embedding.Length; i++) embedding[i] /= norm;
        return embedding;
    }

    /// <summary>Variance of the Laplacian over the face region (grayscale).</summary>
    static float BlurScore(RgbImage img, FaceBox bbox)
    {
        int x = (int)Math.Max(bbox.X, 0), y = (int)Math.Max(bbox.Y, 0);
        int w = (int)Math.Min(bbox.Width, img.Width - bbox.X);
        int h = (int)Math.Min(bbox.Height, img.Height - bbox.Y);
        if (w < 3 || h < 3) return 0;
        w = Math.Min(w, img.Width - x);
        h = Math.Min(h, img.Height - y);
        if (w < 3 || h < 3) return 0;

        var luma = new byte[w * h];
        for (int row = 0; row < h; row++)
            for (int col = 0; col < w; col++)
            {
                int src = ((y + row) * img.Width + x + col) * 3;
                // Rec. 709 luma, as used by the image crate's to_luma8.
                luma[row * w + col] = (byte)Math.Clamp((int)Math.Round(0.2126 * img.Data[src] + 0.7152 * img.Data[src + 1] + 0.0722 * img.Data[src + 2]), 0, 255);
            }

        long count = 0;
        float mean = 0, m2 = 0;
        for (int row = 1; row < h - 1; row++)
            for (int col = 1; col < w - 1; col++)
            {
                int p = luma[row * w + col];
                int sum = luma[(row - 1) * w + col] + luma[(row + 1) * w + col] + luma[row * w + col - 1] + luma[row * w + col + 1] - 4 * p;
                float val = sum;
                count++;
                float delta = val - mean;
                mean += delta / count;
                m2 += delta * (val - mean);
            }
        return count < 2 ? 0 : m2 / count;
    }

    static List<FaceBox> Nms(List<FaceBox> boxes, float iouThreshold)
    {
        boxes.Sort((a, b) => b.Confidence.CompareTo(a.Confidence));
        var keep = new List<FaceBox>();
        var suppressed = new bool[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
        {
            if (suppressed[i]) continue;
            keep.Add(boxes[i]);
            for (int j = i + 1; j < boxes.Count; j++)
                if (!suppressed[j] && Iou(boxes[i], boxes[j]) > iouThreshold) suppressed[j] = true;
        }
        return keep;
    }

    static float Iou(FaceBox a, FaceBox b)
    {
        float x1 = Math.Max(a.X, b.X), y1 = Math.Max(a.Y, b.Y);
        float x2 = Math.Min(a.X + a.Width, b.X + b.Width), y2 = Math.Min(a.Y + a.Height, b.Y + b.Height);
        if (x2 <= x1 || y2 <= y1) return 0;
        float inter = (x2 - x1) * (y2 - y1);
        return inter / (a.Width * a.Height + b.Width * b.Height - inter);
    }
}

/// <summary>Background face indexing and clustering.</summary>
public static class FaceService
{
    static readonly FaceEngine Engine = new();
    static readonly object EngineLock = new();
    static readonly object StateLock = new();
    static volatile bool _cancel;
    static bool _running;
    static readonly FaceIndexProgress Progress = new();

    public static bool IsIndexing { get { lock (StateLock) return _running; } }

    public static FaceIndexProgress? CurrentProgress()
    {
        lock (StateLock)
        {
            if (!_running) return null;
            return new FaceIndexProgress { Current = Progress.Current, Total = Progress.Total, FacesFound = Progress.FacesFound, Phase = Progress.Phase };
        }
    }

    public static void Cancel() => _cancel = true;

    static void Finished(long totalFaces, long totalPersons, bool cancelled, string? error = null)
    {
        var payload = new Dictionary<string, object?>
        {
            ["total_faces"] = totalFaces,
            ["total_persons"] = totalPersons,
            ["cancelled"] = cancelled,
        };
        if (error is not null) payload["error"] = error;
        Events.Emit("face_index_finished", payload);
    }

    static void EmitProgress(long current, long total, long faces, string phase) =>
        Events.Emit("face_index_progress", new Dictionary<string, object?>
        {
            ["current"] = current,
            ["total"] = total,
            ["faces_found"] = faces,
            ["phase"] = phase,
        });

    public static void StartIndexing(float? clusterEpsilon)
    {
        float epsilon = clusterEpsilon ?? 0.42f;
        lock (StateLock)
        {
            if (_running) throw new PhotoLibraryException("Face indexing is already running");
            _running = true;
            Progress.Current = 0;
            Progress.Total = 0;
            Progress.FacesFound = 0;
            Progress.Phase = "indexing";
        }
        _cancel = false;
        _ = Task.Run(() =>
        {
            try { Run(epsilon); }
            catch (Exception e)
            {
                Log.Error($"Face indexing failed: {e.Message}");
                Finished(0, 0, false, e.Message);
            }
            finally
            {
                lock (StateLock) _running = false;
            }
        });
    }

    static void Run(float epsilon)
    {
        lock (EngineLock)
        {
            if (!Engine.IsLoaded)
            {
                try { Engine.LoadModels(); }
                catch (Exception e)
                {
                    Log.Error($"Failed to load face models: {e.Message}");
                    Finished(0, 0, false, e.Message);
                    return;
                }
            }
        }

        var (processedCount, existingFaces) = Face.GetStats();
        List<(FileId Id, string Path, long Width, long Height)> files;
        try { files = Face.GetUnprocessedImageFiles(); }
        catch (Exception e)
        {
            Finished(0, 0, false, e.Message);
            return;
        }

        long totalFiles = processedCount + files.Count;
        long totalFaces = existingFaces;
        long current = processedCount;
        lock (StateLock)
        {
            Progress.Total = totalFiles;
            Progress.Current = current;
            Progress.FacesFound = totalFaces;
            Progress.Phase = "indexing";
        }
        EmitProgress(current, totalFiles, totalFaces, "indexing");

        using var conn = Database.Open();
        bool cancelled = false;
        foreach (var (fileId, filePath, width, height) in files)
        {
            if (_cancel) { cancelled = true; break; }
            current++;

            (List<FaceData> Faces, (int Width, int Height) Size)? result = null;
            bool usedThumb = false;
            string? error = null;
            lock (EngineLock)
            {
                try
                {
                    var thumb = AThumb.Fetch(fileId);
                    if (thumb?.ThumbData is { } thumbBytes)
                    {
                        try
                        {
                            result = Engine.ProcessImageFromBytes(thumbBytes);
                            usedThumb = true;
                        }
                        catch { }
                    }
                    result ??= Engine.ProcessImage(filePath);
                }
                catch (Exception e) { error = e.Message; }
            }

            if (result is { } ok)
            {
                var faces = ok.Faces;
                if (usedThumb)
                {
                    float sx = (float)width / ok.Size.Width, sy = (float)height / ok.Size.Height;
                    foreach (var f in faces)
                    {
                        f.Bbox.X *= sx;
                        f.Bbox.Y *= sy;
                        f.Bbox.Width *= sx;
                        f.Bbox.Height *= sy;
                    }
                }
                try { Face.MarkScannedWithConn(conn, fileId, faces.Count > 0 ? 1 : 2); }
                catch (Exception e) { Log.Error($"Failed to mark file {fileId} as scanned: {e.Message}"); }
                foreach (var f in faces)
                {
                    var bbox = string.Create(CultureInfo.InvariantCulture,
                        $"{{\"confidence\":{Json.Serialize(f.Bbox.Confidence)},\"height\":{Json.Serialize(f.Bbox.Height)},\"width\":{Json.Serialize(f.Bbox.Width)},\"x\":{Json.Serialize(f.Bbox.X)},\"y\":{Json.Serialize(f.Bbox.Y)}}}");
                    try
                    {
                        Face.AddWithConn(conn, fileId, bbox, f.Embedding);
                        totalFaces++;
                    }
                    catch (Exception e) { Log.Error($"Failed to store face: {e.Message}"); }
                }
            }
            else
            {
                Log.Error($"Failed to process image {filePath}: {error}");
                // Do not retry unreadable files on every resume; status 2 = processed without faces.
                try { Face.MarkScannedWithConn(conn, fileId, 2); }
                catch (Exception e) { Log.Error($"Failed to mark unreadable file {fileId} as skipped: {e.Message}"); }
            }

            if (current % 10 == 0 || current == totalFiles)
            {
                lock (StateLock)
                {
                    Progress.Current = current;
                    Progress.FacesFound = totalFaces;
                }
                EmitProgress(current, totalFiles, totalFaces, "indexing");
            }
        }

        if (cancelled)
        {
            Finished(totalFaces, 0, true);
            return;
        }

        lock (StateLock) Progress.Phase = "clustering";
        EmitProgress(totalFiles, totalFiles, totalFaces, "clustering");

        long totalPersons;
        try
        {
            totalPersons = Cluster.ClusterFaces(epsilon,
                p => Events.Emit("cluster_progress", new Dictionary<string, object?>
                {
                    ["phase"] = p.Phase,
                    ["current"] = p.Current,
                    ["total"] = p.Total,
                }),
                () => _cancel);
        }
        catch (Exception e)
        {
            Log.Error($"Clustering failed: {e.Message}");
            totalPersons = 0;
        }
        Finished(totalFaces, totalPersons, _cancel);
    }

    public static void Reset()
    {
        if (IsIndexing) throw new PhotoLibraryException("Cannot reset faces while face indexing is running");
        Face.ResetAll();
    }
}

public sealed record ClusterProgress(string Phase, long Current, long Total);

/// <summary>Chinese Whispers clustering over a top-K cosine-similarity graph.</summary>
public static class Cluster
{
    const int KNeighbors = 80;
    const int MinSamples = 1;

    static float CosineDistance(float[] a, float[] b)
    {
        float dot = 0;
        for (int i = 0; i < a.Length && i < b.Length; i++) dot += a[i] * b[i];
        return 1f - Math.Clamp(dot, -1f, 1f);
    }

    static float[]? ParseEmbedding(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0 || bytes.Length % 4 != 0) return null;
        var v = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, v, 0, bytes.Length);
        float norm = MathF.Sqrt(v.Sum(x => x * x));
        if (!(norm > 0)) return null;
        for (int i = 0; i < v.Length; i++) v[i] /= norm;
        return v;
    }

    static void InsertTopK(List<(int To, float W)> candidates, (int, float) edge, int max)
    {
        if (candidates.Count < max)
        {
            candidates.Add(edge);
            candidates.Sort((a, b) => b.W.CompareTo(a.W));
        }
        else if (candidates.Count > 0 && edge.Item2 > candidates[^1].W)
        {
            candidates.RemoveAt(candidates.Count - 1);
            candidates.Add(edge);
            candidates.Sort((a, b) => b.W.CompareTo(a.W));
        }
    }

    /// <summary>Clusters all faces into persons. Returns the number of faces assigned.</summary>
    public static long ClusterFaces(float threshold, Action<ClusterProgress> progress, Func<bool> isCancelled)
    {
        Face.ResetAllAssignments();
        var faces = Face.GetAllForClustering();
        int n = faces.Count;
        if (n == 0) return 0;

        var embeddings = faces.Select(f => ParseEmbedding(f.Embedding)).ToArray();
        var candidates = Enumerable.Range(0, n).Select(_ => new List<(int To, float W)>()).ToArray();
        long totalPairs = (long)n * (n - 1) / 2, pairsDone = 0, lastPct = 0;

        for (int i = 0; i < n; i++)
        {
            if (isCancelled()) return 0;
            if (embeddings[i] is { } ei)
            {
                for (int j = i + 1; j < n; j++)
                {
                    if (embeddings[j] is { } ej)
                    {
                        if (faces[i].FileId == faces[j].FileId)
                        {
                            pairsDone++;
                            continue;
                        }
                        float dist = CosineDistance(ei, ej);
                        if (dist < threshold)
                        {
                            float w = (1 - dist) * (1 - dist);
                            InsertTopK(candidates[i], (j, w), KNeighbors);
                            InsertTopK(candidates[j], (i, w), KNeighbors);
                        }
                    }
                    pairsDone++;
                }
            }
            else pairsDone += n - (i + 1);

            long pct = totalPairs > 0 ? pairsDone * 100 / totalPairs : 100;
            if (pct >= lastPct + 5 || pairsDone == totalPairs)
            {
                progress(new ClusterProgress("graph", pct, 100));
                lastPct = pct;
            }
        }

        var labels = Enumerable.Range(0, n).ToArray();
        var order = Enumerable.Range(0, n).ToArray();
        const int maxIterations = 20;
        for (int iter = 0; iter < maxIterations; iter++)
        {
            if (isCancelled()) return 0;
            bool changed = false;
            progress(new ClusterProgress("iterate", iter + 1, maxIterations));
            Random.Shared.Shuffle(order);
            foreach (var node in order)
            {
                if (candidates[node].Count == 0) continue;
                var weights = new Dictionary<int, float>();
                foreach (var (to, w) in candidates[node])
                    weights[labels[to]] = weights.GetValueOrDefault(labels[to]) + w;
                int best = weights.MaxBy(kv => kv.Value).Key;
                if (labels[node] != best)
                {
                    labels[node] = best;
                    changed = true;
                }
            }
            if (!changed)
            {
                progress(new ClusterProgress("converged", iter + 1, maxIterations));
                break;
            }
        }
        if (isCancelled()) return 0;

        var clusters = Enumerable.Range(0, n).GroupBy(i => labels[i]).Where(g => g.Count() >= MinSamples).ToList();
        long assigned = 0;
        for (int c = 0; c < clusters.Count; c++)
        {
            if (isCancelled()) return assigned;
            progress(new ClusterProgress("assign", c + 1, clusters.Count));
            PersonId personId = Person.Create($"Person {c + 1}");
            foreach (var idx in clusters[c])
            {
                Face.AssignToPerson(faces[idx].Id, personId);
                assigned++;
            }
        }

        progress(new ClusterProgress("thumbnail", 0, clusters.Count));
        Person.UpdateAllThumbnails();
        progress(new ClusterProgress("thumbnail", clusters.Count, clusters.Count));
        return assigned;
    }
}
