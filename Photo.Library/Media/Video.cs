using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Photo.Library.Media;

public sealed class VideoMetadata
{
    public long Width { get; set; }
    public long Height { get; set; }
    public TimeSpan Duration { get; set; }
    public string? EMake { get; set; }
    public string? EModel { get; set; }
    public string? EDateTime { get; set; }
    public string? ESoftware { get; set; }
    public GeoPoint? GpsLocation { get; set; }
    public double? GpsAltitude { get; set; }
    public string? ContentIdentifier { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter<VideoAction>))]
public enum VideoAction
{
    [JsonStringEnumMemberName("direct")] Direct,
    [JsonStringEnumMemberName("remux")] Remux,
    [JsonStringEnumMemberName("transcode")] Transcode,
}

public sealed class VideoPrepareResult
{
    public string Url { get; set; } = "";
    public VideoAction Action { get; set; }
}

/// <summary>
/// Video probing, thumbnail extraction and playback preparation through ffprobe/ffmpeg.
/// ffmpeg is located in the bundled resources/ffmpeg folder or on PATH.
/// </summary>
public static class Video
{
    const int ProcessTimeoutSecs = 30;
    const int ProbeTimeoutSecs = 5;
    const int IndexProbeTimeoutSecs = 20;
    const string ProbeSizeBytes = "5000000";
    const string AnalyzeDurationMicroseconds = "5000000";
    public const string ExternalPlayerRequiredError = "video_requires_external_player";

    static readonly Lazy<string> FfmpegPath = new(() => ResolveTool("ffmpeg"));
    static readonly Lazy<string> FfprobePath = new(() => ResolveTool("ffprobe"));

    static int ThumbnailFfmpegThreads() => Environment.ProcessorCount <= 8 ? 2 : 4;

    static string ResolveTool(string name)
    {
        var exe = OperatingSystem.IsWindows() ? name + ".exe" : name;
        var dir = Path.Combine(AppContext.BaseDirectory, "resources", "ffmpeg");
        // Accept both plain names and the target-triple sidecar names used by the original build.
        foreach (var candidate in new[] { Path.Combine(dir, exe), Path.Combine(dir, SidecarName(name)) })
            if (File.Exists(candidate)) return candidate;
        return exe;
    }

    static string SidecarName(string tool)
    {
        var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture ==
                   System.Runtime.InteropServices.Architecture.Arm64 ? "aarch64" : "x86_64";
        if (OperatingSystem.IsWindows()) return $"{tool}-{arch}-pc-windows-msvc.exe";
        if (OperatingSystem.IsMacOS()) return $"{tool}-{arch}-apple-darwin";
        return $"{tool}-{arch}-unknown-linux-gnu";
    }

    /// <summary>True when an ffmpeg executable can be started.</summary>
    public static bool IsFfmpegAvailable()
    {
        try
        {
            var r = RunAsync(FfmpegPath.Value, ["-version"], 5, captureStdout: true, CancellationToken.None).GetAwaiter().GetResult();
            return r.ExitCode == 0;
        }
        catch { return false; }
    }

    static ProcessStartInfo CreateStartInfo(string tool, IEnumerable<string> args, bool captureStdout)
    {
        ProcessStartInfo psi;
        if (!OperatingSystem.IsWindows() && File.Exists("/usr/bin/nice"))
        {
            psi = new ProcessStartInfo("/usr/bin/nice");
            psi.ArgumentList.Add("-n");
            psi.ArgumentList.Add("19");
            psi.ArgumentList.Add(tool);
        }
        else psi = new ProcessStartInfo(tool);
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = true;
        psi.RedirectStandardOutput = captureStdout;
        psi.RedirectStandardError = true;
        return psi;
    }

    sealed record RunResult(int ExitCode, byte[] Stdout, string Stderr);

    static async Task<RunResult> RunAsync(string tool, IEnumerable<string> args, int timeoutSecs, bool captureStdout, CancellationToken ct)
    {
        using var process = new Process { StartInfo = CreateStartInfo(tool, args, captureStdout) };
        try { process.Start(); }
        catch (Exception e) { throw new PhotoLibraryException($"{Path.GetFileNameWithoutExtension(tool)} failed to spawn: {e.Message}"); }
        process.StandardInput.Close();
        var stdoutTask = captureStdout ? ReadAllAsync(process.StandardOutput.BaseStream) : Task.FromResult(Array.Empty<byte>());
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSecs));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            if (ct.IsCancellationRequested) throw new PhotoLibraryException("Cancelled");
            throw new TimeoutException($"timed out after {timeoutSecs}s");
        }
        return new RunResult(process.ExitCode, await stdoutTask, await stderrTask);
    }

    static async Task<byte[]> ReadAllAsync(Stream s)
    {
        using var ms = new MemoryStream();
        await s.CopyToAsync(ms);
        return ms.ToArray();
    }

    static bool IsMpegProgramStream(string filePath) => Utils.AsciiLower(Utils.GetFileExtension(filePath) ?? "") is "mpg" or "mpeg" or "vob";

    static bool ShouldSkipDurationProbe(string filePath) =>
        IsMpegProgramStream(filePath) || Utils.AsciiLower(Utils.GetFileExtension(filePath) ?? "") is "ts" or "mts" or "m2ts";

    /// <summary>Run ffprobe with bounded resource limits and a timeout.</summary>
    static async Task<JsonNode> ProbeJsonWithTimeout(string filePath, int timeoutSecs, CancellationToken ct = default)
    {
        var args = new List<string> { "-v", "quiet" };
        if (ShouldSkipDurationProbe(filePath)) args.AddRange(["-skip_estimate_duration_from_pts", "1"]);
        args.AddRange(["-probesize", ProbeSizeBytes, "-analyzeduration", AnalyzeDurationMicroseconds,
            "-show_format", "-show_streams", "-of", "json", "-threads", "1", filePath]);
        RunResult result;
        try { result = await RunAsync(FfprobePath.Value, args, timeoutSecs, true, ct); }
        catch (TimeoutException) { throw new PhotoLibraryException($"ffprobe timed out after {timeoutSecs}s"); }
        if (result.ExitCode != 0) throw new PhotoLibraryException($"ffprobe exited with code {result.ExitCode}: {result.Stderr}");
        return JsonNode.Parse(result.Stdout) ?? throw new PhotoLibraryException("ffprobe returned no output");
    }

    static double ParseDuration(JsonNode? probe) =>
        probe?["format"]?["duration"] is JsonValue v && v.TryGetValue<string>(out var s)
        && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0.0;

    static string Str(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";

    // ------------------------------------------------------------------------------------
    // Thumbnails
    // ------------------------------------------------------------------------------------

    enum ThumbKind { FastSeek, SlowSeek, FirstFrame }
    readonly record struct ThumbnailStrategy(ThumbKind Kind, long Seek);

    sealed record ThumbnailProbeInfo(string Fmt, string VCodec)
    {
        public static ThumbnailProbeInfo FromProbe(JsonNode probe)
        {
            var fmt = Str(probe["format"]?["format_name"]).ToLowerInvariant();
            var vcodec = "";
            if (probe["streams"] is JsonArray streams)
                foreach (var s in streams)
                    if (Str(s?["codec_type"]) == "video") { vcodec = Str(s?["codec_name"]).ToLowerInvariant(); break; }
            return new ThumbnailProbeInfo(fmt, vcodec);
        }
    }

    static ThumbnailStrategy ChooseStrategy(ThumbnailProbeInfo? info, long seek)
    {
        if (seek == 0) return new(ThumbKind.FirstFrame, 0);
        if (OperatingSystem.IsWindows() && info is not null && info.Fmt.Contains("mov") && info.VCodec == "hevc")
            return new(ThumbKind.SlowSeek, seek);
        return new(ThumbKind.FastSeek, seek);
    }

    static bool ShouldRetryWithSlowSeek(ThumbnailProbeInfo? info, ThumbnailStrategy primary, long seek, string err)
    {
        if (seek == 0 || primary.Kind == ThumbKind.SlowSeek) return false;
        err = err.ToLowerInvariant();
        if (err.Contains("moov atom not found")) return false;
        string[] patterns = ["could not seek", "error while seeking", "partial file", "invalid data found when processing input", "non monotonically increasing dts"];
        if (!patterns.Any(err.Contains) || info is null) return false;
        return info.Fmt.Contains("mov") || info.VCodec == "hevc";
    }

    static async Task<byte[]> RunThumbnailCommand(string filePath, string threads, string filter, ThumbnailStrategy strategy, int timeoutSecs)
    {
        var args = new List<string>();
        if (strategy.Kind == ThumbKind.FastSeek) args.AddRange(["-ss", strategy.Seek.ToString(CultureInfo.InvariantCulture)]);
        args.AddRange(["-i", filePath]);
        if (strategy.Kind == ThumbKind.SlowSeek) args.AddRange(["-ss", strategy.Seek.ToString(CultureInfo.InvariantCulture)]);
        args.AddRange(["-map", "0:v:0", "-vframes", "1", "-an", "-sn", "-vf", filter, "-c:v", "mjpeg", "-f", "image2",
            "-threads", threads, "pipe:1"]);
        RunResult r;
        try { r = await RunAsync(FfmpegPath.Value, args, timeoutSecs, true, CancellationToken.None); }
        catch (TimeoutException) { throw new PhotoLibraryException($"thumbnail extraction timed out after {timeoutSecs}s"); }
        if (r.ExitCode == 0 && r.Stdout.Length > 0) return r.Stdout;
        if (r.ExitCode == 0) throw new PhotoLibraryException("thumbnail extraction produced empty output");
        throw new PhotoLibraryException(r.Stderr);
    }

    /// <summary>Extract a video (or ffmpeg-decodable image) thumbnail as JPEG bytes.</summary>
    public static async Task<byte[]?> GetVideoThumbnail(string filePath, int thumbnailSize, TimeSpan? knownDuration, int? seekPercent)
    {
        JsonNode? probe = null;
        try { probe = await ProbeJsonWithTimeout(filePath, ProbeTimeoutSecs); } catch { }
        var info = probe is null ? null : ThumbnailProbeInfo.FromProbe(probe);
        long duration = (long)(knownDuration?.TotalSeconds ?? ParseDuration(probe));
        long seek = duration > 10 ? Math.Max(duration * Math.Clamp(seekPercent ?? 10, 1, 99) / 100, 1) : 0;
        var threads = ThumbnailFfmpegThreads().ToString(CultureInfo.InvariantCulture);
        var filter = $"scale=w={thumbnailSize}:h={thumbnailSize}:force_original_aspect_ratio=decrease";
        var primary = probe is not null ? ChooseStrategy(info, seek)
            : seek > 0 ? new ThumbnailStrategy(ThumbKind.FastSeek, seek) : new ThumbnailStrategy(ThumbKind.FirstFrame, 0);

        try { return await RunThumbnailCommand(filePath, threads, filter, primary, 20); }
        catch (Exception e)
        {
            if (ShouldRetryWithSlowSeek(info, primary, seek, e.Message))
            {
                try { return await RunThumbnailCommand(filePath, threads, filter, new(ThumbKind.SlowSeek, seek), 20); }
                catch { }
            }
        }
        try { return await RunThumbnailCommand(filePath, threads, filter, new(ThumbKind.FirstFrame, 0), 15); }
        catch (Exception e)
        {
            Log.Error($"FFmpeg total thumbnail failure for {filePath}. Err: {e.Message}");
            return null;
        }
    }

    public static byte[]? GetVideoThumbnailSync(string filePath, int size, TimeSpan? knownDuration, int? seekPercent) =>
        Task.Run(() => GetVideoThumbnail(filePath, size, knownDuration, seekPercent)).GetAwaiter().GetResult();

    // ------------------------------------------------------------------------------------
    // Metadata
    // ------------------------------------------------------------------------------------

    public static async Task<VideoMetadata> GetVideoMetadataAsync(string filePath)
    {
        var json = await ProbeJsonWithTimeout(filePath, IndexProbeTimeoutSecs);
        if (json["streams"] is not JsonArray streams) throw new PhotoLibraryException("No streams found in video");
        var video = streams.FirstOrDefault(s => Str(s?["codec_type"]) == "video") ?? throw new PhotoLibraryException("No video stream found");

        long w = video["width"] is JsonValue wv && wv.TryGetValue<long>(out var wl) && wl >= 0 ? wl : 0;
        long h = video["height"] is JsonValue hv && hv.TryGetValue<long>(out var hl) && hl >= 0 ? hl : 0;

        int rotation = 0;
        if (video["tags"] is JsonObject vtags && vtags["rotate"] is JsonValue rv && rv.TryGetValue<string>(out var rs)
            && int.TryParse(rs, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var rot))
            rotation = rot;
        if (rotation == 0 && video["side_data_list"] is JsonArray sideData)
        {
            foreach (var entry in sideData)
            {
                if (Str(entry?["side_data_type"]) != "Display Matrix") continue;
                if (entry?["rotation"] is JsonValue rotv && rotv.TryGetValue<long>(out var r))
                {
                    rotation = (int)(((-r % 360) + 360) % 360);
                    break;
                }
            }
        }
        if (rotation is 90 or 270) (w, h) = (h, w);

        var duration = TimeSpan.FromSeconds((long)ParseDuration(json));
        var meta = LowerTags(json["format"]?["tags"]) ?? [];
        var streamMeta = LowerTags(video["tags"]);

        var (lat, lon, alt) = ParseIso6709Location(meta);
        if (lat is null && streamMeta is not null) (lat, lon, alt) = ParseIso6709Location(streamMeta);

        string[] idKeys = ["com.apple.quicktime.content.identifier", "content.identifier", "live-photo-info"];
        var contentIdentifier = FirstExist(meta, idKeys) ?? (streamMeta is null ? null : FirstExist(streamMeta, idKeys));

        var dateTime = FirstParseableDate(meta, ["com.apple.quicktime.creationdate"])
                       ?? (streamMeta is null ? null : FirstParseableDate(streamMeta, ["com.apple.quicktime.creationdate"]))
                       ?? FirstExist(meta, ["creation_time"]);

        return new VideoMetadata
        {
            Width = w,
            Height = h,
            Duration = duration,
            EMake = FirstCameraTag(meta, streamMeta, "com.apple.quicktime.make", ["make", "camera_make"]),
            EModel = FirstCameraTag(meta, streamMeta, "com.apple.quicktime.model", ["model", "camera_model"]),
            ESoftware = FirstCameraTag(meta, streamMeta, "com.apple.quicktime.software", ["software", "encoder"]),
            EDateTime = dateTime,
            GpsLocation = GeoPoint.TryCreate(lat, lon),
            GpsAltitude = alt,
            ContentIdentifier = contentIdentifier,
        };
    }

    public static VideoMetadata GetVideoMetadata(string filePath) =>
        Task.Run(() => GetVideoMetadataAsync(filePath)).GetAwaiter().GetResult();

    static Dictionary<string, string>? LowerTags(JsonNode? node)
    {
        if (node is not JsonObject obj) return null;
        var map = new Dictionary<string, string>();
        foreach (var (k, v) in obj) map[k.ToLowerInvariant()] = v is JsonValue jv && jv.TryGetValue<string>(out var s) ? s : "";
        return map;
    }

    static (double?, double?, double?) ParseIso6709Location(Dictionary<string, string> meta)
    {
        string? raw = null;
        if (meta.TryGetValue("location", out var l)) raw = l;
        else if (meta.TryGetValue("com.apple.quicktime.location.iso6709", out var l2)) raw = l2;
        raw = raw?.Trim();
        if (string.IsNullOrEmpty(raw)) return (null, null, null);

        var cleaned = raw.TrimEnd('/');
        if (cleaned.Length < 2) return (null, null, null);

        static int NumberEnd(string s, int start)
        {
            int i = start;
            while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] == '.')) i++;
            return i;
        }
        static double? Parse(string s) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

        int pos = 0;
        int latEnd = NumberEnd(cleaned, pos + 1);
        if (latEnd <= pos + 1) return (null, null, null);
        if (Parse(cleaned[pos..latEnd]) is not { } lat) return (null, null, null);
        pos = latEnd;
        if (pos >= cleaned.Length) return (lat, null, null);
        int lonEnd = NumberEnd(cleaned, pos + 1);
        if (lonEnd <= pos + 1) return (lat, null, null);
        if (Parse(cleaned[pos..lonEnd]) is not { } lon) return (lat, null, null);
        pos = lonEnd;
        double? alt = null;
        if (pos < cleaned.Length)
        {
            int altEnd = NumberEnd(cleaned, pos + 1);
            if (altEnd > pos + 1) alt = Parse(cleaned[pos..altEnd]);
        }
        return (lat, lon, alt);
    }

    static string? FirstExist(Dictionary<string, string> meta, string[] keys)
    {
        foreach (var k in keys)
            if (meta.TryGetValue(k, out var v) && v.Trim().Length > 0) return v;
        return null;
    }

    /// <summary>Prefer Apple QuickTime camera metadata, then generic tags.</summary>
    static string? FirstCameraTag(Dictionary<string, string> meta, Dictionary<string, string>? streamMeta, string appleKey, string[] generic) =>
        FirstExist(meta, [appleKey])
        ?? (streamMeta is null ? null : FirstExist(streamMeta, [appleKey]))
        ?? FirstExist(meta, generic)
        ?? (streamMeta is null ? null : FirstExist(streamMeta, generic));

    static string? FirstParseableDate(Dictionary<string, string> meta, string[] keys) =>
        FirstExist(meta, keys) is { } v && Utils.MetaDateToTimestamp(v) is not null ? v : null;

    // ------------------------------------------------------------------------------------
    // Playback preparation
    // ------------------------------------------------------------------------------------

    static readonly ConcurrentDictionary<string, long> ActiveRequests = new();
    static readonly ConcurrentDictionary<string, (long RequestId, Process Process)> ActiveProcesses = new();
    static long _taskCounter;

    static string VideoCacheDir() => Path.Combine(AppConfig.GetAppCacheDir(), "video_cache");

    public static void InitVideoCache()
    {
        try { Directory.CreateDirectory(VideoCacheDir()); } catch { }
    }

    static bool IsRequestActive(string playerId, long requestId) =>
        ActiveRequests.TryGetValue(playerId, out var r) && r == requestId;

    static void FinishRequest(string playerId, long requestId) =>
        ActiveRequests.TryRemove(new KeyValuePair<string, long>(playerId, requestId));

    static void KillProcess(Process p)
    {
        try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
    }

    public static async Task ClearVideoCache()
    {
        foreach (var key in ActiveProcesses.Keys.ToList())
            if (ActiveProcesses.TryRemove(key, out var entry)) KillProcess(entry.Process);
        // Give the OS a moment to release file handles after killing processes.
        await Task.Delay(200);
        var dir = VideoCacheDir();
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
            }
        }
        catch { }
    }

    public static void CancelVideoPrepare(string playerId, long? requestId)
    {
        bool shouldCancel;
        if (ActiveRequests.TryGetValue(playerId, out var active))
        {
            if (requestId is { } expected)
                shouldCancel = active == expected && ActiveRequests.TryRemove(new KeyValuePair<string, long>(playerId, active));
            else
                shouldCancel = ActiveRequests.TryRemove(playerId, out _);
        }
        else shouldCancel = false;
        if (!shouldCancel) return;

        if (ActiveProcesses.TryGetValue(playerId, out var proc) && (requestId is null || requestId == proc.RequestId)
            && ActiveProcesses.TryRemove(new KeyValuePair<string, (long, Process)>(playerId, proc)))
            KillProcess(proc.Process);
    }

    static async Task<bool> IsMoovAtStart(string filePath)
    {
        await using var f = File.OpenRead(filePath);
        var buf = new byte[1024 * 1024];
        int n = await f.ReadAtLeastAsync(buf, buf.Length, throwOnEndOfStream: false);
        long pos = 0;
        while (pos + 8 <= n)
        {
            uint size32 = (uint)(buf[pos] << 24 | buf[pos + 1] << 16 | buf[pos + 2] << 8 | buf[pos + 3]);
            var type = Encoding.ASCII.GetString(buf, (int)pos + 4, 4);
            long size;
            if (size32 == 1)
            {
                if (pos + 16 > n) break;
                size = (long)System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(buf.AsSpan((int)pos + 8, 8));
            }
            else if (size32 < 8) break;
            else size = size32;
            if (type == "moov") return true;
            if (type == "mdat") return false;
            if (size <= 0 || pos + size < pos) break;
            pos += size;
        }
        return false;
    }

    static async Task<VideoAction> AnalyzeStrategy(JsonNode json, string filePath)
    {
        var fmt = Str(json["format"]?["format_name"]).ToLowerInvariant();
        if (json["streams"] is not JsonArray streams) return VideoAction.Transcode;
        string vCodec = "", aCodec = "", aProfile = "";
        long aChannels = 0;
        foreach (var s in streams)
        {
            var type = Str(s?["codec_type"]);
            if (type == "video") vCodec = Str(s?["codec_name"]);
            else if (type == "audio")
            {
                aCodec = Str(s?["codec_name"]);
                aChannels = s?["channels"] is JsonValue cv && cv.TryGetValue<long>(out var ch) ? ch : 0;
                aProfile = Str(s?["profile"]);
            }
        }

        bool hasAudio = aCodec.Length > 0;
        bool aOk = !hasAudio || aCodec switch
        {
            "aac" => aProfile is "LC" or "Main" or "" && aChannels <= 2,
            "mp3" => aChannels <= 2,
            "ac3" or "eac3" => OperatingSystem.IsMacOS(),
            _ => false,
        };
        bool isMp4 = fmt.Contains("mp4") || fmt.Contains("m4v");
        bool isMov = fmt.Contains("mov");
        bool safeMp4Audio = aOk && (isMp4 || isMov);

        if (OperatingSystem.IsMacOS())
        {
            bool directOk = vCodec switch
            {
                "h264" or "hevc" => safeMp4Audio,
                "vp9" => safeMp4Audio && isMp4,
                _ => false,
            };
            if (directOk)
            {
                bool moov = false;
                try { moov = await IsMoovAtStart(filePath); } catch { }
                return (isMp4 || isMov) && moov ? VideoAction.Direct : VideoAction.Remux;
            }
            return VideoAction.Transcode;
        }

        if (vCodec == "h264" && safeMp4Audio)
        {
            bool moov = false;
            try { moov = isMp4 && await IsMoovAtStart(filePath); } catch { }
            if (isMp4 && moov) return VideoAction.Direct;
            return isMp4 || isMov ? VideoAction.Remux : VideoAction.Transcode;
        }
        // WebView2 can accept the container while failing HEVC decode (audio-only playback).
        if (OperatingSystem.IsWindows() && vCodec == "hevc" && (isMp4 || isMov) && aOk) return VideoAction.Transcode;
        // WebKitGTK support varies; keep the cheaper remux and let the UI fall back to an external player.
        if (OperatingSystem.IsLinux() && vCodec == "hevc" && (isMp4 || isMov) && aOk) return VideoAction.Remux;
        return VideoAction.Transcode;
    }

    /// <summary>Prepare a video for playback (direct, remuxed, or transcoded into the cache).</summary>
    public static async Task<VideoPrepareResult> PrepareVideo(string filePath, string playerId, string? force, long? requestIdArg)
    {
        if (IsMpegProgramStream(filePath)) throw new PhotoLibraryException(ExternalPlayerRequiredError);

        long requestId = requestIdArg ?? Interlocked.Increment(ref _taskCounter) - 1;
        ActiveRequests[playerId] = requestId;
        if (ActiveProcesses.TryRemove(playerId, out var previous)) KillProcess(previous.Process);

        // Global deadline shared by every stage.
        var deadline = DateTime.UtcNow.AddSeconds(ProcessTimeoutSecs);
        bool forceProcess = force == "process";
        bool forceCompatible = force == "compatible";

        VideoAction action;
        try
        {
            using var cts = new CancellationTokenSource();
            var probeTask = ProbeJsonWithTimeout(filePath, ProbeTimeoutSecs, cts.Token);
            while (!probeTask.IsCompleted)
            {
                await Task.WhenAny(probeTask, Task.Delay(100));
                if (!probeTask.IsCompleted && !IsRequestActive(playerId, requestId))
                {
                    cts.Cancel();
                    throw new PhotoLibraryException("Cancelled");
                }
            }
            action = await AnalyzeStrategy(await probeTask, filePath);
        }
        catch (Exception e)
        {
            if (e.Message == "Cancelled")
            {
                FinishRequest(playerId, requestId);
                throw new PhotoLibraryException("Cancelled");
            }
            if (forceProcess || forceCompatible) action = VideoAction.Transcode;
            else
            {
                FinishRequest(playerId, requestId);
                throw new PhotoLibraryException($"Probe failed: {e.Message}");
            }
        }

        if (!IsRequestActive(playerId, requestId)) throw new PhotoLibraryException("Cancelled");

        if (action == VideoAction.Direct && !forceProcess && !forceCompatible)
        {
            FinishRequest(playerId, requestId);
            return new VideoPrepareResult { Url = filePath, Action = VideoAction.Direct };
        }

        var current = forceProcess ? VideoAction.Transcode
            : forceCompatible && action == VideoAction.Direct ? VideoAction.Remux
            : action;
        bool trySoftwareEnc = false;

        var tempDir = VideoCacheDir();
        Directory.CreateDirectory(tempDir);
        var cacheName = CacheFilename(filePath, "mp4");
        var outputPath = Path.Combine(tempDir, cacheName);
        var tmpPath = Path.Combine(tempDir, $"{cacheName}.{HashId(playerId):x}.tmp");

        // Cache validation: reuse when larger than 32 KiB (avoid truncated files).
        if (File.Exists(outputPath))
        {
            if (new FileInfo(outputPath).Length > 32 * 1024 && (force is null || forceCompatible))
            {
                FinishRequest(playerId, requestId);
                return new VideoPrepareResult { Url = outputPath, Action = current };
            }
            try { File.Delete(outputPath); } catch { }
        }

        while (true)
        {
            var args = new List<string> { "-i", filePath, "-map", "0:v:0", "-map", "0:a:0?" };
            if (current == VideoAction.Remux)
                args.AddRange(["-c:v", "copy", "-c:a", "copy", "-movflags", "+faststart", "-f", "mp4", "-y"]);
            else
            {
                if (OperatingSystem.IsMacOS() && !trySoftwareEnc) args.AddRange(["-c:v", "h264_videotoolbox", "-b:v", "4000k"]);
                else args.AddRange(["-c:v", "libx264", "-preset", "superfast", "-crf", "23"]);
                args.AddRange(["-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart", "-f", "mp4", "-y"]);
            }
            args.Add(tmpPath);

            var process = new Process { StartInfo = CreateStartInfo(FfmpegPath.Value, args, captureStdout: false) };
            try { process.Start(); }
            catch (Exception e)
            {
                FinishRequest(playerId, requestId);
                throw new PhotoLibraryException(e.Message);
            }
            process.StandardInput.Close();
            _ = process.StandardError.ReadToEndAsync();

            if (!IsRequestActive(playerId, requestId))
            {
                KillProcess(process);
                try { File.Delete(tmpPath); } catch { }
                throw new PhotoLibraryException("Cancelled");
            }
            ActiveProcesses[playerId] = (requestId, process);

            int exitCode;
            while (true)
            {
                if (DateTime.UtcNow > deadline)
                {
                    if (ActiveProcesses.TryRemove(playerId, out var p)) KillProcess(p.Process);
                    else KillProcess(process);
                    try { File.Delete(tmpPath); } catch { }
                    FinishRequest(playerId, requestId);
                    throw new PhotoLibraryException(ExternalPlayerRequiredError);
                }
                if (ActiveProcesses.TryGetValue(playerId, out var entry))
                {
                    if (entry.RequestId != requestId) throw new PhotoLibraryException("Task preempted");
                    if (entry.Process.HasExited)
                    {
                        ActiveProcesses.TryRemove(playerId, out _);
                        exitCode = entry.Process.ExitCode;
                        break;
                    }
                }
                else
                {
                    KillProcess(process);
                    try { File.Delete(tmpPath); } catch { }
                    FinishRequest(playerId, requestId);
                    throw new PhotoLibraryException("Cancelled");
                }
                await Task.Delay(100);
            }
            process.Dispose();

            if (exitCode == 0)
            {
                if (File.Exists(outputPath))
                {
                    try { File.Delete(tmpPath); } catch { }
                    FinishRequest(playerId, requestId);
                    return new VideoPrepareResult { Url = outputPath, Action = current };
                }
                try
                {
                    File.Move(tmpPath, outputPath, overwrite: true);
                    _ = Task.Run(() => AutoCleanupVideoCache(tempDir));
                    FinishRequest(playerId, requestId);
                    return new VideoPrepareResult { Url = outputPath, Action = current };
                }
                catch
                {
                    FinishRequest(playerId, requestId);
                    throw new PhotoLibraryException("Rename failed");
                }
            }

            try { File.Delete(tmpPath); } catch { }
            if (current == VideoAction.Remux)
            {
                // Remux failed; fall back to a full transcode.
                current = VideoAction.Transcode;
                continue;
            }
            if (OperatingSystem.IsMacOS() && current == VideoAction.Transcode && !trySoftwareEnc)
            {
                // Hardware encoding failed; switch to libx264.
                trySoftwareEnc = true;
                continue;
            }
            FinishRequest(playerId, requestId);
            throw new PhotoLibraryException($"FFmpeg failed: exit status: {exitCode}");
        }
    }

    static void AutoCleanupVideoCache(string dir)
    {
        const long max = 10L * 1024 * 1024 * 1024;
        const long target = 7L * 1024 * 1024 * 1024;
        try
        {
            var files = new DirectoryInfo(dir).EnumerateFiles().Where(f => !f.Name.EndsWith(".tmp")).ToList();
            long total = files.Sum(f => f.Length);
            if (total <= max) return;
            foreach (var f in files.OrderBy(f => f.LastWriteTimeUtc))
            {
                if (total <= target) break;
                try
                {
                    long len = f.Length;
                    f.Delete();
                    total -= len;
                }
                catch { }
            }
        }
        catch { }
    }

    static string CacheFilename(string path, string ext)
    {
        long size = 0, mtime = 0;
        try
        {
            var fi = new FileInfo(path);
            size = fi.Length;
            mtime = new DateTimeOffset(fi.LastWriteTimeUtc).ToUnixTimeSeconds();
        }
        catch { }
        return $"{HashId(path):x}_{size}_{mtime}.{ext}";
    }

    /// <summary>FNV-1a: deterministic across runtimes.</summary>
    static ulong HashId(string value)
    {
        ulong h = 0xcbf29ce484222325;
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            h ^= b;
            h *= 0x100000001b3;
        }
        return h;
    }
}
