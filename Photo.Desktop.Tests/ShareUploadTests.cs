using System.Net;
using System.Text.Json;
using ImageMagick;
using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

public sealed class ShareUploaderTests
{
    static readonly Guid Key = Guid.NewGuid();
    readonly FakeCommunity _community = new FakeCommunity().IssuesTokens();
    readonly MemoryCredentials _store = new() { Secret = JsonSerializer.Serialize(new { Issuer = FakeCommunity.Endpoints.Issuer, RefreshToken = "rt" }) };

    ShareUploader Uploader() => new(new CommunitySession(_store, _community, () => FakeCommunity.Endpoints, run => run()));

    internal static string WorkJson(Guid work, Guid version) =>
        JsonSerializer.Serialize(new { id = work, currentVersion = new { id = version } });

    [Fact]
    public async Task A_created_Work_is_Live_with_its_Work_and_Version()
    {
        var (work, version) = (Guid.NewGuid(), Guid.NewGuid());
        _community.OnJson("/works", HttpStatusCode.Created, WorkJson(work, version));

        var result = await Uploader().UploadAsync([1, 2, 3], "dawn.jpg", Key, new ShareTarget.NewWork("Morning fog"), CancellationToken.None);

        Assert.Equal(new UploadResult.Live(work, version), result);
        var (request, body) = _community.Requests.Last();
        Assert.Equal(Key.ToString(), request.Headers.GetValues(ShareUploader.IdempotencyKeyHeader).Single());
        Assert.Contains("name=photo; filename=dawn.jpg", body);
        Assert.Contains("Morning fog", body);
    }

    [Fact]
    public async Task Without_a_Shooting_Context_only_the_photo_is_sent()
    {
        _community.OnJson("/works", HttpStatusCode.OK, WorkJson(Guid.NewGuid(), Guid.NewGuid()));

        await Uploader().UploadAsync([1], "a.jpg", Key, new ShareTarget.NewWork(null), CancellationToken.None);

        Assert.DoesNotContain("shootingContext", _community.Requests.Last().Body);
    }

    [Fact]
    public async Task A_refusal_is_final_and_carries_Community_s_reason()
    {
        _community.OnJson("/works", HttpStatusCode.BadRequest, "\"Only JPG images are accepted.\"");

        var result = await Uploader().UploadAsync([1], "a.jpg", Key, new ShareTarget.NewWork(null), CancellationToken.None);

        Assert.Equal(new UploadResult.Failed("Only JPG images are accepted.", Retry: false), result);
    }

    [Fact]
    public async Task Server_trouble_is_retried_and_named_by_status_when_there_is_no_body()
    {
        _community.On("/works", (_, _) => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var result = await Uploader().UploadAsync([1], "a.jpg", Key, new ShareTarget.NewWork(null), CancellationToken.None);

        Assert.Equal(new UploadResult.Failed("Community answered 503.", Retry: true), result);
    }

    [Fact]
    public async Task Offline_or_signed_out_the_upload_waits_for_a_retry()
    {
        _community.On("/works", (_, _) => throw new HttpRequestException("offline"));
        var offline = await Uploader().UploadAsync([1], "a.jpg", Key, new ShareTarget.NewWork(null), CancellationToken.None);
        Assert.IsType<UploadResult.Failed>(offline);
        Assert.True(((UploadResult.Failed)offline).Retry);

        _store.Secret = null;
        var signedOut = await Uploader().UploadAsync([1], "a.jpg", Key, new ShareTarget.NewWork(null), CancellationToken.None);
        Assert.Equal(new UploadResult.Failed("Sign in to Community first.", Retry: true), signedOut);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    public void Transient_statuses(HttpStatusCode status, bool transient) =>
        Assert.Equal(transient, ShareUploader.IsTransient(status));
}

public sealed class ShareWorkerTests
{
    sealed class Records : IShareRecords
    {
        public readonly Queue<CommunityShare> Waiting = new();
        public readonly List<string> Log = [];
        public bool Broken;
        public CommunityShare? TakeNext() => Broken ? throw new InvalidOperationException("no library") : Waiting.TryDequeue(out var s) ? s : null;
        public void MarkLive(FileId fileId, Guid workId, Guid versionId, string? problem) =>
            Log.Add(problem is null ? $"live {fileId.Value} {workId}" : $"live {fileId.Value} {workId}: {problem}");
        public void Remove(FileId fileId) => Log.Add($"removed {fileId.Value}");
        public void MarkFailed(FileId fileId, string error, bool retry)
        {
            if (Broken) throw new InvalidOperationException("no library");
            Log.Add($"{(retry ? "retry" : "failed")} {fileId.Value}: {error}");
        }
    }

    static CommunityShare Share(long id, int attempts = 1) =>
        new(new FileId(id), Guid.NewGuid(), ShareStatus.Uploading, new ShareTarget.NewWork("ctx"), false, [], null, null, null, attempts,
            DateTimeOffset.UtcNow, null, HostedState.Unknown);

    readonly Records _records = new();
    readonly FakeCommunity _community = new FakeCommunity().IssuesTokens();
    readonly Guid _work = Guid.NewGuid();
    bool _signedIn = true;
    int _changes;

    ShareWorker Worker(Func<FileId, Task<RenderedShare>>? render = null)
    {
        var store = new MemoryCredentials { Secret = JsonSerializer.Serialize(new { Issuer = FakeCommunity.Endpoints.Issuer, RefreshToken = "rt" }) };
        var session = new CommunitySession(store, _community, () => FakeCommunity.Endpoints, run => run());
        return new ShareWorker(_records, render ?? (_ => Task.FromResult(new RenderedShare([1, 2], "a.jpg", null))),
            new ShareUploader(session), new CommunityClient(session), () => _signedIn, () => _changes++);
    }

    void CommunityAccepts() =>
        _community.OnJson("/works", HttpStatusCode.Created, ShareUploaderTests.WorkJson(_work, Guid.NewGuid()));

    [Fact]
    public async Task Drains_the_queue_marking_each_Share_Live()
    {
        CommunityAccepts();
        _records.Waiting.Enqueue(Share(1));
        _records.Waiting.Enqueue(Share(2));

        var backoff = await Worker().DrainAsync(CancellationToken.None);

        Assert.Equal(TimeSpan.Zero, backoff);
        Assert.Equal([$"live 1 {_work}", $"live 2 {_work}"], _records.Log);
        Assert.Equal(4, _changes);
    }

    [Fact]
    public async Task Signed_out_nothing_is_taken_from_the_queue()
    {
        _signedIn = false;
        _records.Waiting.Enqueue(Share(1));

        await Worker().DrainAsync(CancellationToken.None);

        Assert.Single(_records.Waiting);
    }

    [Fact]
    public async Task A_transient_failure_stops_the_drain_and_backs_off()
    {
        _community.On("/works", (_, _) => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        _records.Waiting.Enqueue(Share(1, attempts: 2));
        _records.Waiting.Enqueue(Share(2));

        var backoff = await Worker().DrainAsync(CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(20), backoff);
        Assert.Equal(["retry 1: Community answered 503."], _records.Log);
        Assert.Single(_records.Waiting);
    }

    [Fact]
    public async Task After_the_last_attempt_a_transient_failure_is_final()
    {
        _community.On("/works", (_, _) => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var outcome = await Worker().ProcessAsync(Share(1, attempts: ShareWorker.MaxAttempts), CancellationToken.None);

        Assert.Equal(ShareWorker.Outcome.Failed, outcome);
        Assert.StartsWith("failed 1", _records.Log.Single());
    }

    [Fact]
    public async Task A_file_that_cannot_be_rendered_fails_without_contacting_Community()
    {
        var outcome = await Worker(_ => Task.FromResult(RenderedShare.Failed("gone"))).ProcessAsync(Share(1), CancellationToken.None);

        Assert.Equal(ShareWorker.Outcome.Failed, outcome);
        Assert.Equal(["failed 1: gone"], _records.Log);
        Assert.Equal(0, _community.Calls("/works"));
    }

    [Fact]
    public async Task A_catalog_that_cannot_be_read_or_written_does_not_break_the_worker()
    {
        _records.Broken = true;
        Assert.Equal(TimeSpan.Zero, await Worker().DrainAsync(CancellationToken.None));

        var outcome = await Worker(_ => Task.FromResult(RenderedShare.Failed("gone"))).ProcessAsync(Share(1), CancellationToken.None);
        Assert.Equal(ShareWorker.Outcome.Failed, outcome);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 10)]
    [InlineData(3, 40)]
    [InlineData(9, 300)]
    public void Backoff_doubles_and_is_capped(int attempts, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), ShareWorker.Backoff(attempts));
}

public sealed class ShareFilesTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("talovyn-share-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    string Jpeg(string name, int width = 3000, int height = 2000)
    {
        var path = Path.Combine(_dir, name);
        using var img = new MagickImage(MagickColors.CornflowerBlue, (uint)width, (uint)height) { Format = MagickFormat.Jpeg };
        img.Write(path);
        return path;
    }

    [Fact]
    public async Task Renders_the_file_as_a_JPG_named_after_it()
    {
        var path = Jpeg("dawn.jpeg");
        var file = new AFile { Id = new FileId(1), FilePath = path, EMake = "Canon" };

        var rendered = await ShareFiles.RenderAsync(new FileId(1), _ => file);

        Assert.Null(rendered.Error);
        Assert.Equal("dawn.jpg", rendered.FileName);
        using var jpg = new MagickImage(rendered.Jpg!);
        Assert.Equal(ShareRender.MaxLongEdge, jpg.Width);
    }

    [Fact]
    public async Task A_file_no_longer_in_the_library_or_on_disk_fails()
    {
        Assert.NotNull((await ShareFiles.RenderAsync(new FileId(1), _ => null)).Error);
        var missing = new AFile { FilePath = Path.Combine(_dir, "gone.jpg") };
        Assert.NotNull((await ShareFiles.RenderAsync(new FileId(1), _ => missing)).Error);
    }

    [Fact]
    public async Task A_file_that_is_not_an_image_fails_with_the_reason()
    {
        var path = Path.Combine(_dir, "notes.jpg");
        await File.WriteAllTextAsync(path, "not an image");

        var rendered = await ShareFiles.RenderAsync(new FileId(1), _ => new AFile { FilePath = path });

        Assert.StartsWith("Could not render a JPG:", rendered.Error);
        Assert.Null(rendered.Jpg);
    }
}
