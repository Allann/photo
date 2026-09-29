using System.Net;
using System.Net.Http.Json;
using photo.Api.Features.Works;
using photo.Tests.Fixtures;
using SixLabors.ImageSharp;
using Xunit;

namespace photo.Tests.Features.Works;

[Collection(PhotoApiCollection.Name)]
public class ShareWorkTests(PhotoApiFactory factory)
{
    [Fact]
    public async Task Share_Jpeg_CreatesWorkWithVersion1()
    {
        var member = await factory.MemberAsync();

        var work = await member.Client(factory).ShareWorkAsync("Dawn at the lagoon, 20 minutes of fog");

        Assert.Equal(member.Id, work.OwnerId);
        Assert.Equal(1, work.CurrentVersion.Number);
        Assert.Single(work.Versions);
        Assert.Equal("Dawn at the lagoon, 20 minutes of fog", work.ShootingContext);
    }

    [Fact]
    public async Task Share_NewWork_IsNotExhibitedAndNotPosted()
    {
        var member = await factory.MemberAsync();

        var work = await member.Client(factory).ShareWorkAsync();

        Assert.False(work.Exhibited);
        Assert.Equal(0, work.PostCount);
    }

    [Fact]
    public async Task Share_StoresExifOnVersion()
    {
        var member = await factory.MemberAsync();

        var exif = (await member.Client(factory).ShareWorkAsync()).CurrentVersion.Exif;

        Assert.Equal("Canon", exif.Make);
        Assert.Equal("EOS R5", exif.Model);
        Assert.Equal("1/250", exif.ShutterSpeed);
        Assert.Equal("5.6", exif.Aperture);
        Assert.Equal(400, exif.Iso);
        Assert.Equal("400", exif.FocalLength);
        Assert.Equal(new DateTime(2026, 5, 1, 6, 30, 0, DateTimeKind.Utc), exif.DateShot);
    }

    [Fact]
    public async Task Share_StoredImagesHaveNoGpsOrSerial()
    {
        var member = await factory.MemberAsync();

        var work = await member.Client(factory).ShareWorkAsync();

        foreach (var blobId in new[] { work.CurrentVersion.MasterId, work.CurrentVersion.ThumbnailId })
        {
            var bytes = factory.Blobs.Uploads.Single(u => u.Id.Value == blobId).Content;
            var profile = Image.Identify(bytes).Metadata.ExifProfile;
            Assert.NotNull(profile);
            Assert.DoesNotContain(profile.Values, v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal));
            Assert.DoesNotContain(profile.Values, v => v.Tag.ToString() == "SerialNumber");
        }
    }

    [Fact]
    public async Task Share_NonJpeg_Returns400()
    {
        var member = await factory.MemberAsync();

        var response = await member.Client(factory).PostAsync("/works", TestImages.Form(TestImages.Png(), "shot.png"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Share_Over25MB_Returns400()
    {
        var member = await factory.MemberAsync();

        var response = await member.Client(factory).PostAsync("/works", TestImages.Form(new byte[26 * 1024 * 1024]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Share_PaidTierMember_StillRejectsOversizedFile()
    {
        var admin = await factory.SiteAdminAsync();
        var member = await factory.MemberAsync();
        await admin.Client(factory).PutAsync($"/admin/members/{member.Id}/paid-tier", null);

        var response = await member.Client(factory).PostAsync("/works", TestImages.Form(new byte[26 * 1024 * 1024]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Share_Guest_Returns401()
    {
        var response = await factory.CreateClient().PostAsync("/works", TestImages.Form(TestImages.JpegWithExif()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Owner_CanEditShootingContext()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var work = await client.ShareWorkAsync("first draft");

        var response = await client.PatchAsJsonAsync($"/works/{work.Id}", new UpdateWorkRequest("Handheld, 1/250 to freeze the wingbeat"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reloaded = await client.GetFromJsonAsync<WorkResponse>($"/works/{work.Id}");
        Assert.Equal("Handheld, 1/250 to freeze the wingbeat", reloaded!.ShootingContext);
    }

    [Fact]
    public async Task OtherMember_CannotEditShootingContext()
    {
        var owner = await factory.MemberAsync();
        var other = await factory.MemberAsync();
        var work = await owner.Client(factory).ShareWorkAsync();

        var response = await other.Client(factory).PatchAsJsonAsync($"/works/{work.Id}", new UpdateWorkRequest("mine now"));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> ShareWithKeyAsync(HttpClient client, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/works") { Content = TestImages.Form(TestImages.JpegWithExif()) };
        request.Headers.Add(WorkEndpoints.IdempotencyKeyHeader, key);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Share_RetriedWithSameIdempotencyKey_ReturnsTheSameWork()
    {
        var member = await factory.MemberAsync();
        var client = member.Client(factory);
        var key = Guid.NewGuid().ToString();

        var first = await ShareWithKeyAsync(client, key);
        var retry = await ShareWithKeyAsync(client, key);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<WorkResponse>();
        var returned = await retry.Content.ReadFromJsonAsync<WorkResponse>();
        Assert.Equal(created!.Id, returned!.Id);
        var mine = await client.GetFromJsonAsync<List<WorkResponse>>("/works/mine");
        Assert.Single(mine!);
    }

    [Fact]
    public async Task Share_SameIdempotencyKeyFromAnotherMember_CreatesTheirOwnWork()
    {
        var key = Guid.NewGuid().ToString();
        var a = await ShareWithKeyAsync((await factory.MemberAsync()).Client(factory), key);
        var b = await ShareWithKeyAsync((await factory.MemberAsync()).Client(factory), key);

        Assert.Equal(HttpStatusCode.Created, a.StatusCode);
        Assert.Equal(HttpStatusCode.Created, b.StatusCode);
    }

    [Fact]
    public async Task Share_InvalidIdempotencyKey_IsRejected()
    {
        var member = await factory.MemberAsync();

        var response = await ShareWithKeyAsync(member.Client(factory), "not-a-guid");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
