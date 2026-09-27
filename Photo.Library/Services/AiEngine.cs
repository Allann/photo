using System.Buffers.Binary;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ImageMagick;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Photo.Library.Services;

public enum ImageSearchTextModel { Default = 0, Multilingual = 1 }

[CamelCase]
public sealed class ImageSearchModelStatus
{
    public long ActiveModel { get; set; }
    public bool MultilingualAvailable { get; set; }
}

/// <summary>
/// CLIP image/text embedding engine (ONNX Runtime). The default text model and the vision model
/// ship in resources/models; the optional multilingual text model is downloaded from Hugging Face
/// (sentence-transformers/clip-ViT-B-32-multilingual-v1) into the app data directory.
/// </summary>
public sealed class AiEngine
{
    public const string TextModelFile = "text_model.onnx";
    public const string VisionModelFile = "vision_model.onnx";
    public const string TokenizerFile = "tokenizer.json";
    /// <summary>Optional sentence-transformers Dense projection (mean pooling + linear layer).</summary>
    public const string DenseFile = "dense.safetensors";

    /// <summary>Bumped whenever image preprocessing changes; older embeddings are regenerated in the background.</summary>
    public const int EmbeddingVersion = 1;

    const int IntraThreads = 2;
    const int MultilingualMaxTokens = 128;

    public static AiEngine Instance { get; } = new();

    readonly object _lock = new();
    InferenceSession? _textModel;
    InferenceSession? _visionModel;
    HfTokenizer? _tokenizer;
    float[,]? _dense; // [out, in]
    ImageSearchTextModel _textModelKind = ImageSearchTextModel.Default;

    public bool IsLoaded
    {
        get { lock (_lock) return _textModel is not null && _visionModel is not null && _tokenizer is not null; }
    }

    public static string ResourceModelDir => Path.Combine(AppContext.BaseDirectory, "resources", "models");
    public static string MultilingualModelDir => Path.Combine(AppConfig.GetAppDataDir(), "models", "multilingual");

    public void LoadModels()
    {
        lock (_lock)
        {
            if (_textModel is not null && _visionModel is not null) return;
            Log.Info("Loading AI Models...");
            _visionModel ??= LoadSession(Path.Combine(ResourceModelDir, VisionModelFile), "vision");
            if (_textModel is null) SetTextModelLocked(ImageSearchTextModel.Default);
            Log.Info("AI Models Loaded Successfully!");
        }
    }

    internal static InferenceSession LoadSession(string path, string modelName)
    {
        try
        {
            var options = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                IntraOpNumThreads = IntraThreads,
            };
            return new InferenceSession(path, options);
        }
        catch (Exception e)
        {
            throw new PhotoLibraryException($"Failed to load {modelName} model from \"{path}\": {e.Message}");
        }
    }

    static string ModelDir(ImageSearchTextModel model) =>
        model == ImageSearchTextModel.Multilingual ? MultilingualModelDir : ResourceModelDir;

    public static bool IsMultilingualModelAvailable()
    {
        try
        {
            var dir = MultilingualModelDir;
            RestoreInterruptedMultilingualModel(dir);
            return File.Exists(Path.Combine(dir, TextModelFile)) && File.Exists(Path.Combine(dir, TokenizerFile));
        }
        catch { return false; }
    }

    public ImageSearchModelStatus ModelStatus()
    {
        lock (_lock)
            return new ImageSearchModelStatus { ActiveModel = (long)_textModelKind, MultilingualAvailable = IsMultilingualModelAvailable() };
    }

    public void SetTextModel(ImageSearchTextModel model)
    {
        lock (_lock) SetTextModelLocked(model);
    }

    void SetTextModelLocked(ImageSearchTextModel model)
    {
        if (_textModel is not null && _textModelKind == model) return;
        var dir = ModelDir(model);
        if (model == ImageSearchTextModel.Multilingual) RestoreInterruptedMultilingualModel(dir);
        var modelPath = Path.Combine(dir, TextModelFile);
        var tokenizerPath = Path.Combine(dir, TokenizerFile);
        if (!File.Exists(modelPath) || !File.Exists(tokenizerPath))
            throw new PhotoLibraryException($"Image search model files are missing for {model}");

        HfTokenizer tokenizer;
        try { tokenizer = HfTokenizer.FromFile(tokenizerPath); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to load tokenizer from \"{tokenizerPath}\": {e.Message}"); }
        var densePath = Path.Combine(dir, DenseFile);
        var dense = File.Exists(densePath) ? LoadDense(densePath) : null;
        var textModel = LoadSession(modelPath, "text");

        var (prevModel, prevTokenizer, prevDense, prevKind) = (_textModel, _tokenizer, _dense, _textModelKind);
        (_textModel, _tokenizer, _dense, _textModelKind) = (textModel, tokenizer, dense, model);
        try
        {
            EnsureEmbeddingDimensionsMatch();
        }
        catch
        {
            textModel.Dispose();
            (_textModel, _tokenizer, _dense, _textModelKind) = (prevModel, prevTokenizer, prevDense, prevKind);
            throw;
        }
        prevModel?.Dispose();
    }

    void EnsureEmbeddingDimensionsMatch()
    {
        if (_visionModel is null) return;
        int textDim = EncodeTextLocked("__lap_embedding_probe__").Length;
        int visionDim = RunVisionModel(new DenseTensor<float>([1, 3, 224, 224])).Length;
        if (textDim != visionDim)
            throw new PhotoLibraryException($"Image search model is incompatible with the bundled vision model (text dimension {textDim}, vision dimension {visionDim}). Please select or download a compatible model.");
    }

    /// <summary>Reads a single F32 2-D tensor ("linear.weight", shape [out, in]) from a safetensors file.</summary>
    static float[,] LoadDense(string path)
    {
        var bytes = File.ReadAllBytes(path);
        long headerLen = BinaryPrimitives.ReadInt64LittleEndian(bytes);
        var header = JsonNode.Parse(bytes.AsSpan(8, (int)headerLen)) as JsonObject ?? throw new PhotoLibraryException("Invalid dense projection file");
        foreach (var (name, info) in header)
        {
            if (name == "__metadata__" || info is not JsonObject tensor) continue;
            if ((string?)tensor["dtype"] != "F32") throw new PhotoLibraryException("Dense projection must be F32");
            var shape = tensor["shape"]!.AsArray().Select(d => (int)d!).ToArray();
            var offsets = tensor["data_offsets"]!.AsArray().Select(d => (long)d!).ToArray();
            if (shape.Length != 2) continue;
            var data = MemoryMarshal.Cast<byte, float>(bytes.AsSpan((int)(8 + headerLen + offsets[0]), (int)(offsets[1] - offsets[0])));
            var weights = new float[shape[0], shape[1]];
            for (int o = 0; o < shape[0]; o++)
                for (int i = 0; i < shape[1]; i++)
                    weights[o, i] = data[o * shape[1] + i];
            return weights;
        }
        throw new PhotoLibraryException("Dense projection file contains no weights");
    }

    /// <summary>
    /// Encodes several texts with a specific text model (subject prompts are written for the default
    /// English CLIP model), then restores whichever model image search had active.
    /// </summary>
    public List<float[]> EncodeTexts(ImageSearchTextModel model, IEnumerable<string> texts)
    {
        lock (_lock)
        {
            if (_textModel is null || _visionModel is null || _tokenizer is null) throw new PhotoLibraryException("AI models not loaded");
            var previous = _textModelKind;
            SetTextModelLocked(model);
            try { return texts.Select(EncodeTextLocked).ToList(); }
            finally
            {
                try { SetTextModelLocked(previous); }
                catch (Exception e) { Log.Error($"Failed to restore the {previous} text model: {e.Message}"); }
            }
        }
    }

    public float[] EncodeText(string text)
    {
        lock (_lock)
        {
            if (_textModel is null || _visionModel is null || _tokenizer is null) throw new PhotoLibraryException("AI models not loaded");
            return EncodeTextLocked(text);
        }
    }

    float[] EncodeTextLocked(string text)
    {
        HfTokenizer.Encoding encoding;
        try { encoding = _tokenizer!.Encode(text); }
        catch (Exception e) { throw new PhotoLibraryException($"Tokenization error: {e.Message}"); }
        var ids = encoding.Ids;
        var mask = encoding.AttentionMask;
        if (_dense is not null && ids.Length > MultilingualMaxTokens)
        {
            ids = [.. ids[..(MultilingualMaxTokens - 1)], ids[^1]];
            mask = mask[..MultilingualMaxTokens];
        }

        var inputs = new List<NamedOnnxValue>();
        var inputNames = _textModel!.InputMetadata.Keys;
        int[] dims = [1, ids.Length];
        inputs.Add(NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids, dims)));
        if (inputNames.Contains("attention_mask"))
            inputs.Add(NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(mask, dims)));
        if (inputNames.Contains("token_type_ids"))
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(new long[ids.Length], dims)));

        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs;
        try { outputs = _textModel.Run(inputs); }
        catch (Exception e) { throw new PhotoLibraryException($"Inference error: {e.Message}"); }
        using (outputs)
        {
            var byName = outputs.ToDictionary(o => o.Name);
            if (_dense is not null)
            {
                var hidden = (byName.GetValueOrDefault("last_hidden_state") ?? outputs.First()).AsTensor<float>();
                return MeanPoolAndProject(hidden, mask, _dense);
            }
            var (embedding, firstTokenOnly) = byName.TryGetValue("pooler_output", out var po) ? (po, false)
                : byName.TryGetValue("text_embeds", out var te) ? (te, false)
                : byName.TryGetValue("last_hidden_state", out var lh) ? (lh, true)
                : (outputs.First(), true);
            var tensor = embedding.AsTensor<float>();
            var data = tensor.ToArray();
            if (firstTokenOnly && tensor.Dimensions.Length >= 3)
            {
                int hiddenSize = tensor.Dimensions[^1];
                if (hiddenSize <= 0) throw new PhotoLibraryException($"Invalid text embedding shape: [{string.Join(", ", tensor.Dimensions.ToArray())}]");
                return data[..hiddenSize];
            }
            return data;
        }
    }

    static float[] MeanPoolAndProject(Tensor<float> hidden, long[] mask, float[,] dense)
    {
        int seq = hidden.Dimensions[1], dim = hidden.Dimensions[2];
        var pooled = new float[dim];
        float count = 0;
        for (int t = 0; t < seq; t++)
        {
            if (t < mask.Length && mask[t] == 0) continue;
            count++;
            for (int d = 0; d < dim; d++) pooled[d] += hidden[0, t, d];
        }
        count = Math.Max(count, 1e-9f);
        for (int d = 0; d < dim; d++) pooled[d] /= count;

        int outDim = dense.GetLength(0), inDim = dense.GetLength(1);
        if (inDim != dim) throw new PhotoLibraryException($"Dense projection expects {inDim} inputs, model produced {dim}");
        var result = new float[outDim];
        for (int o = 0; o < outDim; o++)
        {
            float sum = 0;
            for (int i = 0; i < inDim; i++) sum += dense[o, i] * pooled[i];
            result[o] = sum;
        }
        return result;
    }

    public float[] EncodeImage(string imagePath)
    {
        DenseTensor<float> input;
        try
        {
            using var img = new MagickImage(imagePath);
            input = Preprocess(img);
        }
        catch (MagickException e) { throw new PhotoLibraryException($"Failed to open image: {e.Message}"); }
        lock (_lock)
        {
            if (!IsLoadedLocked) throw new PhotoLibraryException("AI models not loaded");
            return RunVisionModel(input);
        }
    }

    public float[] EncodeImageFromBytes(byte[] imageBytes)
    {
        DenseTensor<float> input;
        try
        {
            using var img = new MagickImage(imageBytes);
            input = Preprocess(img);
        }
        catch (MagickException e) { throw new PhotoLibraryException($"Failed to load image from memory: {e.Message}"); }
        lock (_lock)
        {
            if (!IsLoadedLocked) throw new PhotoLibraryException("AI models not loaded");
            return RunVisionModel(input);
        }
    }

    bool IsLoadedLocked => _textModel is not null && _visionModel is not null && _tokenizer is not null;

    float[] RunVisionModel(DenseTensor<float> input)
    {
        IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs;
        try { outputs = _visionModel!.Run([NamedOnnxValue.CreateFromTensor("pixel_values", input)]); }
        catch (Exception e) { throw new PhotoLibraryException($"Inference error: {e.Message}"); }
        using (outputs)
        {
            var embedding = outputs.FirstOrDefault(o => o.Name == "pooler_output")
                ?? outputs.FirstOrDefault(o => o.Name == "image_embeds")
                ?? outputs.First();
            return embedding.AsTensor<float>().ToArray();
        }
    }

    static readonly float[] Mean = [0.48145466f, 0.4578275f, 0.40821073f];
    static readonly float[] Std = [0.26862954f, 0.26130258f, 0.27577711f];

    /// <summary>
    /// CLIP's own preprocessing: bicubic resize of the short side to 224, then a centre crop. Squashing
    /// the whole frame to a square (embedding version 0) distorts every non-square photo.
    /// </summary>
    static DenseTensor<float> Preprocess(MagickImage img)
    {
        img.FilterType = FilterType.Catrom;
        double scale = 224.0 / Math.Max(1u, Math.Min(img.Width, img.Height));
        uint width = Math.Max(224u, (uint)Math.Round(img.Width * scale));
        uint height = Math.Max(224u, (uint)Math.Round(img.Height * scale));
        img.Resize(new MagickGeometry(width, height) { IgnoreAspectRatio = true });
        img.Crop(new MagickGeometry((int)(width - 224) / 2, (int)(height - 224) / 2, 224, 224));
        img.ResetPage();
        if (img.HasAlpha) img.Alpha(AlphaOption.Remove);
        var tensor = new DenseTensor<float>([1, 3, 224, 224]);
        using var pixels = img.GetPixels();
        var rgb = pixels.ToByteArray(0, 0, 224, 224, "RGB") ?? throw new PhotoLibraryException("Failed to read image pixels");
        for (int y = 0; y < 224; y++)
            for (int x = 0; x < 224; x++)
            {
                int i = (y * 224 + x) * 3;
                for (int c = 0; c < 3; c++) tensor[0, c, y, x] = (rgb[i + c] / 255f - Mean[c]) / Std[c];
            }
        return tensor;
    }

    // ------------------------------------------------------------------------------------
    // Multilingual text model download (Hugging Face)
    // ------------------------------------------------------------------------------------

    const string HfRepo = "https://huggingface.co/sentence-transformers/clip-ViT-B-32-multilingual-v1/resolve/58edf8cada9e398793dca955574a48cbb7f18be2/";

    sealed record DownloadFile(string Url, string FileName, string Label, long Size, string Sha256);

    static DownloadFile[] MultilingualFiles()
    {
        var model = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? new DownloadFile(HfRepo + "onnx/model_qint8_arm64.onnx", TextModelFile, "text_model", 135336307, "3bed77e83926519660b5c0833cb3321cfde952331edec4f7d501c7d384b8a8a7")
            : new DownloadFile(HfRepo + "onnx/model_quint8_avx2.onnx", TextModelFile, "text_model", 135377779, "fbc8fbeaa5237d96bd1bf430057c70d34de8334a463e933a5faa305f6caeed9c");
        return
        [
            model,
            new DownloadFile(HfRepo + "tokenizer.json", TokenizerFile, "tokenizer", 1961847, "5b4e1a8171c81dfd666ae40265b9530c6e0b3d53923fe8ac493dcc84229adf81"),
            new DownloadFile(HfRepo + "2_Dense/model.safetensors", DenseFile, "dense", 1572984, "d12568dc7300970a4d3dbb49068ad16cd89b99840b74b026f8e48071e9414f74"),
        ];
    }

    static long _downloadId;
    static int _installing;

    static bool IsCurrentDownload(long id) => Interlocked.Read(ref _downloadId) == id;

    static void EnsureCurrentDownload(long id, string tempDir)
    {
        if (IsCurrentDownload(id)) return;
        try { Directory.Delete(tempDir, true); } catch { }
        throw new PhotoLibraryException("Download canceled");
    }

    static void RestoreInterruptedMultilingualModel(string modelDir)
    {
        if (Volatile.Read(ref _installing) != 0 || Directory.Exists(modelDir)) return;
        var parent = Path.GetDirectoryName(modelDir);
        if (parent is null || !Directory.Exists(parent)) return;
        var prefix = Path.GetFileName(modelDir) + ".backup.";
        var backup = Directory.EnumerateDirectories(parent).FirstOrDefault(d => Path.GetFileName(d).StartsWith(prefix, StringComparison.Ordinal));
        if (backup is null) return;
        try { Directory.Move(backup, modelDir); } catch { }
    }

    static void CleanDownloadTempDirs(string modelDir)
    {
        var parent = Path.GetDirectoryName(modelDir);
        if (parent is null || !Directory.Exists(parent)) return;
        var tempPrefix = Path.GetFileName(modelDir) + ".download";
        foreach (var dir in Directory.EnumerateDirectories(parent))
        {
            var name = Path.GetFileName(dir);
            if (name == tempPrefix || name.StartsWith(tempPrefix + ".", StringComparison.Ordinal))
                try { Directory.Delete(dir, true); } catch { }
        }
    }

    static string FileSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    static void EmitProgress(long progress, long downloaded, long total, long id, string file) =>
        Events.Emit("image_search_model_download_progress", new Dictionary<string, object?>
        {
            ["progress"] = progress,
            ["downloadedBytes"] = downloaded,
            ["totalBytes"] = total,
            ["downloadId"] = id,
            ["file"] = file,
        });

    public static async Task DownloadMultilingualTextModel()
    {
        long id = Interlocked.Increment(ref _downloadId);
        var modelDir = MultilingualModelDir;
        Directory.CreateDirectory(Path.GetDirectoryName(modelDir)!);
        CleanDownloadTempDirs(modelDir);
        var tempDir = $"{modelDir}.download.{id}";
        try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to clean temporary download files: {e.Message}"); }
        Directory.CreateDirectory(tempDir);

        var files = MultilingualFiles();
        long expectedTotal = files.Sum(f => f.Size);
        long downloadedTotal = 0;
        using var client = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(30) }) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Photo.Library.NET", "1.0"));

        EnsureCurrentDownload(id, tempDir);
        EmitProgress(0, 0, expectedTotal, id, "start");

        var buffer = new byte[128 * 1024];
        foreach (var file in files)
        {
            EnsureCurrentDownload(id, tempDir);
            HttpResponseMessage response;
            try
            {
                response = await client.GetAsync(file.Url, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
            }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to download {file.FileName}: {e.Message}"); }

            var path = Path.Combine(tempDir, file.FileName);
            using (response)
            {
                await using var output = File.Create(path);
                await using var input = await response.Content.ReadAsStreamAsync();
                long lastEmit = 0;
                while (true)
                {
                    int read;
                    try { read = await input.ReadAsync(buffer); }
                    catch (Exception e) { throw new PhotoLibraryException($"Failed to read {file.FileName}: {e.Message}"); }
                    if (read == 0) break;
                    EnsureCurrentDownload(id, tempDir);
                    await output.WriteAsync(buffer.AsMemory(0, read));
                    downloadedTotal += read;
                    if (downloadedTotal - lastEmit >= 512 * 1024)
                    {
                        lastEmit = downloadedTotal;
                        EmitProgress((long)Math.Round(Math.Min(1.0, (double)downloadedTotal / expectedTotal) * 100), downloadedTotal, expectedTotal, id, file.Label);
                    }
                }
            }

            var actualSize = new FileInfo(path).Length;
            string? error = actualSize != file.Size
                ? $"Downloaded {path} has unexpected size (expected {file.Size}, got {actualSize})"
                : await Task.Run(() => FileSha256(path)) != file.Sha256 ? $"Downloaded {path} failed integrity verification" : null;
            if (error is not null)
            {
                try { Directory.Delete(tempDir, true); } catch { }
                throw new PhotoLibraryException(error);
            }
            EmitProgress((long)Math.Round(Math.Min(1.0, (double)downloadedTotal / expectedTotal) * 100), downloadedTotal, expectedTotal, id, file.Label);
        }

        EnsureCurrentDownload(id, tempDir);
        try { HfTokenizer.FromFile(Path.Combine(tempDir, TokenizerFile)); }
        catch (Exception e)
        {
            try { Directory.Delete(tempDir, true); } catch { }
            throw new PhotoLibraryException($"Downloaded tokenizer is invalid: {e.Message}");
        }
        try { LoadSession(Path.Combine(tempDir, TextModelFile), "text").Dispose(); }
        catch (Exception e)
        {
            try { Directory.Delete(tempDir, true); } catch { }
            throw new PhotoLibraryException($"Downloaded text model is invalid: {e.Message}");
        }

        EnsureCurrentDownload(id, tempDir);
        Interlocked.Exchange(ref _installing, 1);
        try
        {
            var backupDir = $"{modelDir}.backup.{id}";
            try { if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true); } catch { }
            bool hadExisting = Directory.Exists(modelDir);
            if (hadExisting)
            {
                // The loaded session keeps no file handles open, so the directory can be moved.
                try { Directory.Move(modelDir, backupDir); }
                catch (Exception e) { throw new PhotoLibraryException($"Failed to prepare existing model for replacement: {e.Message}"); }
            }
            if (!IsCurrentDownload(id))
            {
                if (hadExisting) try { Directory.Move(backupDir, modelDir); } catch { }
                try { Directory.Delete(tempDir, true); } catch { }
                throw new PhotoLibraryException("Download canceled");
            }
            try { Directory.Move(tempDir, modelDir); }
            catch (Exception e)
            {
                if (hadExisting) try { Directory.Move(backupDir, modelDir); } catch { }
                throw new PhotoLibraryException($"Failed to install downloaded multilingual model: {e.Message}");
            }
            try { if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true); } catch { }
        }
        finally
        {
            Interlocked.Exchange(ref _installing, 0);
        }

        EmitProgress(100, downloadedTotal, expectedTotal, id, "complete");
    }

    public static void CancelMultilingualTextModelDownload()
    {
        Interlocked.Increment(ref _downloadId);
        CleanDownloadTempDirs(MultilingualModelDir);
    }
}
