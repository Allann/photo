# Image Ingest Pipeline Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the image ingest pipeline that validates, strips privacy EXIF, resizes, and stores a Master and Thumbnail to Azure Blob Storage (Azurite in dev), returning two `BlobId` values.

**Architecture:** A domain interface (`IImageIngestService`) is implemented in Infrastructure by `ImageIngestService`, which delegates to three focused helpers: `ExifProcessor` (MetadataExtractor for format validation + EXIF read; ImageSharp for strip), `ImageResizer` (ImageSharp clone-and-resize), and `IBlobStorageService` (Azure Blob Storage abstraction). The original upload stream is never persisted. Aspire wires Azurite locally; pgAdmin is added to the postgres resource.

**Tech Stack:** SixLabors.ImageSharp 3.x, MetadataExtractor, Azure.Storage.Blobs, Aspire.Azure.Storage.Blobs, Aspire.Hosting.Azure.Storage, xUnit.

---

## File Map

| Action | Path | Responsibility |
|---|---|---|
| Create | `photo.Domain/Features/ImageIngest/ImageValidationException.cs` | Domain exception for format/size violations |
| Create | `photo.Domain/Features/ImageIngest/IngestResult.cs` | Value object returned from pipeline |
| Create | `photo.Domain/Features/ImageIngest/IImageIngestService.cs` | Domain service interface |
| Create | `photo.Infrastructure/Features/ImageIngest/IBlobStorageService.cs` | Storage abstraction (enables test doubles) |
| Create | `photo.Infrastructure/Features/ImageIngest/ExifProcessor.cs` | Format validation + EXIF strip |
| Create | `photo.Infrastructure/Features/ImageIngest/ImageResizer.cs` | Clone + resize + JPEG encode |
| Create | `photo.Infrastructure/Features/ImageIngest/ImageIngestService.cs` | Pipeline orchestrator |
| Create | `photo.Infrastructure/Features/ImageIngest/AzureBlobStorageService.cs` | Azure.Storage.Blobs implementation |
| Create | `photo.Tests/Features/ImageIngest/InMemoryBlobStorageService.cs` | In-memory test double |
| Create | `photo.Tests/Features/ImageIngest/ExifProcessorTests.cs` | Unit tests for EXIF validation + strip |
| Create | `photo.Tests/Features/ImageIngest/ImageResizerTests.cs` | Unit tests for resize output dimensions |
| Create | `photo.Tests/Features/ImageIngest/ImageIngestServiceTests.cs` | Unit tests for pipeline orchestration |
| Modify | `photo.AppHost/photo.AppHost.csproj` | Add Aspire.Hosting.Azure.Storage |
| Modify | `photo.AppHost/AppHost.cs` | Add Azurite + pgAdmin |
| Modify | `photo.Infrastructure/photo.Infrastructure.csproj` | Add ImageSharp + MetadataExtractor + Azure.Storage.Blobs |
| Modify | `photo.Api/photo.Api.csproj` | Add Aspire.Azure.Storage.Blobs |
| Modify | `photo.Api/Program.cs` | Add `builder.AddAzureBlobClient("blobs")` |
| Modify | `photo.Infrastructure/DependencyInjection.cs` | Register IImageIngestService + IBlobStorageService |

---

## Task 1: Add NuGet packages

**Files:**
- Modify: `photo.AppHost/photo.AppHost.csproj`
- Modify: `photo.Infrastructure/photo.Infrastructure.csproj`
- Modify: `photo.Api/photo.Api.csproj`

- [ ] **Step 1: Add packages via CLI**

```powershell
cd m:\photo
dotnet add photo.AppHost/photo.AppHost.csproj package Aspire.Hosting.Azure.Storage
dotnet add photo.Infrastructure/photo.Infrastructure.csproj package SixLabors.ImageSharp
dotnet add photo.Infrastructure/photo.Infrastructure.csproj package MetadataExtractor
dotnet add photo.Infrastructure/photo.Infrastructure.csproj package Azure.Storage.Blobs
dotnet add photo.Api/photo.Api.csproj package Aspire.Azure.Storage.Blobs
```

- [ ] **Step 2: Verify build succeeds**

```powershell
dotnet build photo.sln -nologo -clp:ErrorsOnly
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```powershell
git add photo.AppHost/photo.AppHost.csproj photo.Infrastructure/photo.Infrastructure.csproj photo.Api/photo.Api.csproj
git commit -m "Add ImageSharp, MetadataExtractor, Azure Blob Storage, and Aspire storage packages"
```

---

## Task 2: Aspire AppHost — Azurite + pgAdmin

**Files:**
- Modify: `photo.AppHost/AppHost.cs`

- [ ] **Step 1: Update AppHost.cs**

Replace the entire file content with:

```csharp
using photo.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

var postgres = builder.AddPostgres("postgres")
    .AddDatabase("photo")
    .WithPgAdmin();

var storage = builder.AddAzureStorage("storage")
    .RunAsEmulator();

var blobs = storage.AddBlobs("blobs");

var keycloak = builder.AddKeycloak("keycloak", 8080)
    .WithEnvironment("KEYCLOAK_ADMIN", "admin")
    .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", "admin");

var keycloakHttp = keycloak.GetEndpoint("http");

builder.AddProject<Projects.photo_Api>("api")
    .WithReference(postgres)
    .WithReference(keycloak)
    .WithReference(blobs)
    .WithEnvironment("Keycloak__realm", "photo")
    .WithEnvironment("Keycloak__auth-server-url", keycloakHttp)
    .WithEnvironment("Keycloak__ssl-required", "none")
    .WithEnvironment("Keycloak__resource", "photo-frontend")
    .WithEnvironment("Keycloak__verify-token-audience", "false")
    .WithEnvironment("KeycloakAdmin__BaseUrl", keycloakHttp)
    .WithEnvironment("KeycloakAdmin__Realm", "photo")
    .WithEnvironment("KeycloakAdmin__AdminUsername", "admin")
    .WithEnvironment("KeycloakAdmin__AdminPassword", "admin")
    .WaitFor(postgres)
    .WaitFor(keycloak)
    .WithSwagger()
    .WithReDoc()
    .WithScalar();

builder.Build().Run();
```

- [ ] **Step 2: Verify AppHost builds**

```powershell
dotnet build photo.AppHost/photo.AppHost.csproj -nologo -clp:ErrorsOnly
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```powershell
git add photo.AppHost/AppHost.cs
git commit -m "Add Azurite blob storage emulator and pgAdmin to Aspire AppHost"
```

---

## Task 3: Domain types

**Files:**
- Create: `photo.Domain/Features/ImageIngest/ImageValidationException.cs`
- Create: `photo.Domain/Features/ImageIngest/IngestResult.cs`
- Create: `photo.Domain/Features/ImageIngest/IImageIngestService.cs`

- [ ] **Step 1: Create ImageValidationException.cs**

```csharp
namespace photo.Domain.Features.ImageIngest;

public sealed class ImageValidationException(string message) : Exception(message);
```

- [ ] **Step 2: Create IngestResult.cs**

```csharp
using photo.Domain.Features.Shared;

namespace photo.Domain.Features.ImageIngest;

public sealed record IngestResult(BlobId MasterId, BlobId ThumbnailId);
```

- [ ] **Step 3: Create IImageIngestService.cs**

```csharp
using photo.Domain.Features.Identity;

namespace photo.Domain.Features.ImageIngest;

public interface IImageIngestService
{
    Task<IngestResult> IngestAsync(Stream upload, MemberId owner, CancellationToken ct = default);
}
```

- [ ] **Step 4: Verify build**

```powershell
dotnet build photo.Domain/photo.Domain.csproj -nologo -clp:ErrorsOnly
```

Expected: `Build succeeded.`

- [ ] **Step 5: Commit**

```powershell
git add photo.Domain/Features/ImageIngest/
git commit -m "Add ImageIngest domain types: IImageIngestService, IngestResult, ImageValidationException"
```

---

## Task 4: IBlobStorageService + in-memory test double

**Files:**
- Create: `photo.Infrastructure/Features/ImageIngest/IBlobStorageService.cs`
- Create: `photo.Tests/Features/ImageIngest/InMemoryBlobStorageService.cs`

- [ ] **Step 1: Create IBlobStorageService.cs**

```csharp
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.ImageIngest;

public interface IBlobStorageService
{
    Task<BlobId> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default);
}
```

- [ ] **Step 2: Create InMemoryBlobStorageService.cs**

```csharp
using photo.Domain.Features.Shared;
using photo.Infrastructure.Features.ImageIngest;

namespace photo.Tests.Features.ImageIngest;

internal sealed class InMemoryBlobStorageService : IBlobStorageService
{
    public List<(BlobId Id, byte[] Content, string ContentType)> Uploads { get; } = [];

    public Task<BlobId> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        content.CopyTo(ms);
        var id = new BlobId(blobName);
        Uploads.Add((id, ms.ToArray(), contentType));
        return Task.FromResult(id);
    }
}
```

- [ ] **Step 3: Verify build**

```powershell
dotnet build photo.sln -nologo -clp:ErrorsOnly
```

Expected: `Build succeeded.`

- [ ] **Step 4: Commit**

```powershell
git add photo.Infrastructure/Features/ImageIngest/IBlobStorageService.cs photo.Tests/Features/ImageIngest/InMemoryBlobStorageService.cs
git commit -m "Add IBlobStorageService interface and in-memory test double"
```

---

## Task 5: ExifProcessor — TDD

**Files:**
- Create: `photo.Tests/Features/ImageIngest/ExifProcessorTests.cs`
- Create: `photo.Infrastructure/Features/ImageIngest/ExifProcessor.cs`

- [ ] **Step 1: Write the failing tests**

Create `photo.Tests/Features/ImageIngest/ExifProcessorTests.cs`:

```csharp
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using photo.Domain.Features.ImageIngest;
using photo.Infrastructure.Features.ImageIngest;
using Xunit;

namespace photo.Tests.Features.ImageIngest;

public class ExifProcessorTests
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    private static Stream CreateJpegStream(Action<ExifProfile>? configureExif = null)
    {
        using var image = new Image<Rgba32>(100, 100);
        if (configureExif is not null)
        {
            var profile = new ExifProfile();
            configureExif(profile);
            image.Metadata.ExifProfile = profile;
        }
        var ms = new MemoryStream();
        image.Save(ms, new JpegEncoder());
        ms.Position = 0;
        return ms;
    }

    private static Stream CreatePngStream()
    {
        using var image = new Image<Rgba32>(10, 10);
        var ms = new MemoryStream();
        image.Save(ms, new PngEncoder());
        ms.Position = 0;
        return ms;
    }

    // ── ValidateJpeg ───────────────────────────────────────────────────────────

    [Fact]
    public void ValidateJpeg_ValidJpeg_DoesNotThrow()
    {
        using var stream = CreateJpegStream();
        ExifProcessor.ValidateJpeg(stream);
    }

    [Fact]
    public void ValidateJpeg_PngStream_ThrowsImageValidationException()
    {
        using var stream = CreatePngStream();
        Assert.Throws<ImageValidationException>(() => ExifProcessor.ValidateJpeg(stream));
    }

    [Fact]
    public void ValidateJpeg_ResetsStreamPosition()
    {
        using var stream = CreateJpegStream();
        ExifProcessor.ValidateJpeg(stream);
        Assert.Equal(0, stream.Position);
    }

    // ── LoadAndStripPrivacyTags ────────────────────────────────────────────────

    [Fact]
    public void LoadAndStripPrivacyTags_RemovesGpsTags()
    {
        using var stream = CreateJpegStream(p =>
        {
            p.SetValue(ExifTag.GPSLatitude, [new Rational(48), new Rational(51), new Rational(0)]);
            p.SetValue(ExifTag.GPSLatitudeRef, "N");
            p.SetValue(ExifTag.GPSLongitude, [new Rational(2), new Rational(21), new Rational(0)]);
            p.SetValue(ExifTag.GPSLongitudeRef, "E");
        });

        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);

        var profile = image.Metadata.ExifProfile;
        Assert.True(profile is null ||
            !profile.Values.Any(v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal)));
    }

    [Fact]
    public void LoadAndStripPrivacyTags_RemovesDeviceSerialTags()
    {
        using var stream = CreateJpegStream(p =>
        {
            p.SetValue(ExifTag.BodySerialNumber, "SN-ABC-123");
            p.SetValue(ExifTag.LensSerialNumber, "LN-XYZ-456");
            p.SetValue(ExifTag.CameraOwnerName, "Owner Name");
        });

        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);

        var profile = image.Metadata.ExifProfile;
        Assert.True(profile is null || (
            !profile.Values.Any(v => v.Tag == ExifTag.BodySerialNumber) &&
            !profile.Values.Any(v => v.Tag == ExifTag.LensSerialNumber) &&
            !profile.Values.Any(v => v.Tag == ExifTag.CameraOwnerName)));
    }

    [Fact]
    public void LoadAndStripPrivacyTags_RetainsNonPrivateTags()
    {
        using var stream = CreateJpegStream(p =>
        {
            p.SetValue(ExifTag.Make, "TestCamera");
            p.SetValue(ExifTag.Model, "TestModel");
            p.SetValue(ExifTag.GPSLatitude, [new Rational(48), new Rational(0), new Rational(0)]);
        });

        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);

        var profile = image.Metadata.ExifProfile;
        Assert.NotNull(profile);
        Assert.Contains(profile.Values, v => v.Tag == ExifTag.Make);
        Assert.Contains(profile.Values, v => v.Tag == ExifTag.Model);
    }

    [Fact]
    public void LoadAndStripPrivacyTags_NoExif_DoesNotThrow()
    {
        using var stream = CreateJpegStream();
        using var image = ExifProcessor.LoadAndStripPrivacyTags(stream);
        Assert.NotNull(image);
    }
}
```

- [ ] **Step 2: Run — confirm all tests fail**

```powershell
dotnet test photo.Tests/photo.Tests.csproj --filter "FullyQualifiedName~ExifProcessorTests" -v minimal 2>&1 | Select-String -Pattern "error|fail|FAIL|passed|failed"
```

Expected: compilation error — `ExifProcessor` does not exist yet.

- [ ] **Step 3: Create ExifProcessor.cs**

```csharp
using MetadataExtractor;
using MetadataExtractor.Formats.Jpeg;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using photo.Domain.Features.ImageIngest;

namespace photo.Infrastructure.Features.ImageIngest;

internal static class ExifProcessor
{
    private static readonly SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag[] PrivateSerialTags =
    [
        SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.BodySerialNumber,
        SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.LensSerialNumber,
        SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.CameraOwnerName,
    ];

    public static void ValidateJpeg(Stream stream)
    {
        IReadOnlyList<MetadataExtractor.Directory> directories;
        try
        {
            directories = ImageMetadataReader.ReadMetadata(stream);
        }
        catch (Exception ex)
        {
            throw new ImageValidationException($"Could not read image metadata: {ex.Message}");
        }
        finally
        {
            stream.Position = 0;
        }

        if (!directories.OfType<JpegDirectory>().Any())
            throw new ImageValidationException("Only JPEG images are accepted.");
    }

    public static Image<Rgba32> LoadAndStripPrivacyTags(Stream stream)
    {
        var image = Image.Load<Rgba32>(stream);
        var profile = image.Metadata.ExifProfile;
        if (profile is null)
            return image;

        var gpsTags = profile.Values
            .Where(v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal))
            .Select(v => v.Tag)
            .ToList();

        foreach (var tag in gpsTags)
            profile.RemoveValue(tag);

        foreach (var tag in PrivateSerialTags)
            profile.RemoveValue(tag);

        return image;
    }
}
```

- [ ] **Step 4: Run — confirm all tests pass**

```powershell
dotnet test photo.Tests/photo.Tests.csproj --filter "FullyQualifiedName~ExifProcessorTests" -v minimal 2>&1 | Select-String -Pattern "passed|failed|error"
```

Expected: `5 passed`

- [ ] **Step 5: Commit**

```powershell
git add photo.Infrastructure/Features/ImageIngest/ExifProcessor.cs photo.Tests/Features/ImageIngest/ExifProcessorTests.cs
git commit -m "Add ExifProcessor: JPEG validation and privacy EXIF stripping (tests green)"
```

---

## Task 6: ImageResizer — TDD

**Files:**
- Create: `photo.Tests/Features/ImageIngest/ImageResizerTests.cs`
- Create: `photo.Infrastructure/Features/ImageIngest/ImageResizer.cs`

- [ ] **Step 1: Write the failing tests**

Create `photo.Tests/Features/ImageIngest/ImageResizerTests.cs`:

```csharp
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using photo.Infrastructure.Features.ImageIngest;
using Xunit;

namespace photo.Tests.Features.ImageIngest;

public class ImageResizerTests
{
    private static Image<Rgba32> CreateImage(int width, int height) =>
        new(width, height);

    private static Image<Rgba32> DecodeOutput(MemoryStream ms)
    {
        ms.Position = 0;
        return Image.Load<Rgba32>(ms);
    }

    [Fact]
    public void Resize_ImageLargerThanMax_LongestEdgeEqualsMax()
    {
        using var source = CreateImage(3000, 2000);
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        using var result = DecodeOutput(output);
        Assert.True(Math.Max(result.Width, result.Height) <= 2400);
    }

    [Fact]
    public void Resize_ImageSmallerThanMax_DimensionsUnchanged()
    {
        using var source = CreateImage(800, 600);
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        using var result = DecodeOutput(output);
        Assert.Equal(800, result.Width);
        Assert.Equal(600, result.Height);
    }

    [Fact]
    public void Resize_PortraitImage_LongestEdgeRespected()
    {
        using var source = CreateImage(1200, 3600); // portrait: height is longest
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 800, quality: 70, output);

        using var result = DecodeOutput(output);
        Assert.True(result.Height <= 800);
        Assert.True(result.Width <= 800);
    }

    [Fact]
    public void Resize_OutputIsJpeg()
    {
        using var source = CreateImage(100, 100);
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        output.Position = 0;
        // JPEG files start with FF D8
        var header = new byte[2];
        output.Read(header, 0, 2);
        Assert.Equal(0xFF, header[0]);
        Assert.Equal(0xD8, header[1]);
    }

    [Fact]
    public void Resize_DoesNotMutateSource()
    {
        using var source = CreateImage(3000, 2000);
        var originalWidth = source.Width;
        var originalHeight = source.Height;
        using var output = new MemoryStream();

        ImageResizer.Resize(source, maxLongestEdge: 2400, quality: 85, output);

        Assert.Equal(originalWidth, source.Width);
        Assert.Equal(originalHeight, source.Height);
    }
}
```

- [ ] **Step 2: Run — confirm tests fail**

```powershell
dotnet test photo.Tests/photo.Tests.csproj --filter "FullyQualifiedName~ImageResizerTests" -v minimal 2>&1 | Select-String -Pattern "passed|failed|error"
```

Expected: compilation error — `ImageResizer` does not exist yet.

- [ ] **Step 3: Create ImageResizer.cs**

```csharp
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace photo.Infrastructure.Features.ImageIngest;

internal static class ImageResizer
{
    public static void Resize(Image<Rgba32> source, int maxLongestEdge, int quality, Stream output)
    {
        var targetSize = CalculateSize(source.Width, source.Height, maxLongestEdge);

        using var resized = source.Clone(ctx =>
            ctx.Resize(targetSize.Width, targetSize.Height));

        resized.Save(output, new JpegEncoder { Quality = quality });
    }

    private static Size CalculateSize(int width, int height, int maxLongestEdge)
    {
        var longest = Math.Max(width, height);
        if (longest <= maxLongestEdge)
            return new Size(width, height);

        var scale = (double)maxLongestEdge / longest;
        return new Size((int)(width * scale), (int)(height * scale));
    }
}
```

- [ ] **Step 4: Run — confirm all tests pass**

```powershell
dotnet test photo.Tests/photo.Tests.csproj --filter "FullyQualifiedName~ImageResizerTests" -v minimal 2>&1 | Select-String -Pattern "passed|failed|error"
```

Expected: `5 passed`

- [ ] **Step 5: Commit**

```powershell
git add photo.Infrastructure/Features/ImageIngest/ImageResizer.cs photo.Tests/Features/ImageIngest/ImageResizerTests.cs
git commit -m "Add ImageResizer: aspect-ratio-preserving JPEG resize (tests green)"
```

---

## Task 7: ImageIngestService — TDD

**Files:**
- Create: `photo.Tests/Features/ImageIngest/ImageIngestServiceTests.cs`
- Create: `photo.Infrastructure/Features/ImageIngest/ImageIngestService.cs`

- [ ] **Step 1: Write the failing tests**

Create `photo.Tests/Features/ImageIngest/ImageIngestServiceTests.cs`:

```csharp
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;
using photo.Infrastructure.Features.ImageIngest;
using Xunit;

namespace photo.Tests.Features.ImageIngest;

public class ImageIngestServiceTests
{
    private static readonly MemberId OwnerId = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));

    private static Stream CreateJpegStream(int width = 100, int height = 100)
    {
        using var image = new Image<Rgba32>(width, height);
        var ms = new MemoryStream();
        image.Save(ms, new JpegEncoder());
        ms.Position = 0;
        return ms;
    }

    private static Stream CreatePngStream()
    {
        using var image = new Image<Rgba32>(10, 10);
        var ms = new MemoryStream();
        image.Save(ms, new PngEncoder());
        ms.Position = 0;
        return ms;
    }

    private static Stream CreateOversizedStream()
    {
        // 26 MB of zero bytes — not valid JPEG but size check runs first
        return new MemoryStream(new byte[26 * 1024 * 1024]);
    }

    private static ImageIngestService CreateService(out InMemoryBlobStorageService blobStorage)
    {
        blobStorage = new InMemoryBlobStorageService();
        return new ImageIngestService(blobStorage);
    }

    // ── Rejection cases ────────────────────────────────────────────────────────

    [Fact]
    public async Task IngestAsync_NonJpeg_ThrowsImageValidationException()
    {
        var service = CreateService(out _);
        using var stream = CreatePngStream();

        await Assert.ThrowsAsync<ImageValidationException>(
            () => service.IngestAsync(stream, OwnerId));
    }

    [Fact]
    public async Task IngestAsync_OversizedFile_ThrowsImageValidationException()
    {
        var service = CreateService(out _);
        using var stream = CreateOversizedStream();

        await Assert.ThrowsAsync<ImageValidationException>(
            () => service.IngestAsync(stream, OwnerId));
    }

    // ── Happy path ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task IngestAsync_ValidJpeg_WritesTwoBlobsToStorage()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream(3000, 2000);

        await service.IngestAsync(stream, OwnerId);

        Assert.Equal(2, blobStorage.Uploads.Count);
    }

    [Fact]
    public async Task IngestAsync_ValidJpeg_MasterBlobNameMatchesPattern()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream();

        var result = await service.IngestAsync(stream, OwnerId);

        Assert.Matches(
            $@"^{OwnerId.Id}/[0-9a-f\-]{{36}}-master\.jpg$",
            result.MasterId.Value);
    }

    [Fact]
    public async Task IngestAsync_ValidJpeg_ThumbnailBlobNameMatchesPattern()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream();

        var result = await service.IngestAsync(stream, OwnerId);

        Assert.Matches(
            $@"^{OwnerId.Id}/[0-9a-f\-]{{36}}-thumb\.jpg$",
            result.ThumbnailId.Value);
    }

    [Fact]
    public async Task IngestAsync_ValidJpeg_MasterAndThumbnailShareSameImageId()
    {
        var service = CreateService(out _);
        using var stream = CreateJpegStream();

        var result = await service.IngestAsync(stream, OwnerId);

        // Both paths are {ownerId}/{imageId}-variant.jpg — extract the imageId segment
        var masterId = result.MasterId.Value.Split('/')[1].Replace("-master.jpg", "");
        var thumbId = result.ThumbnailId.Value.Split('/')[1].Replace("-thumb.jpg", "");
        Assert.Equal(masterId, thumbId);
    }

    [Fact]
    public async Task IngestAsync_LargeJpeg_MasterLongestEdgeAtMost2400px()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream(4000, 3000);

        await service.IngestAsync(stream, OwnerId);

        var masterBytes = blobStorage.Uploads.First(u => u.Id.Value.EndsWith("-master.jpg")).Content;
        using var masterImage = Image.Load<Rgba32>(new MemoryStream(masterBytes));
        Assert.True(Math.Max(masterImage.Width, masterImage.Height) <= 2400);
    }

    [Fact]
    public async Task IngestAsync_LargeJpeg_ThumbnailLongestEdgeAtMost800px()
    {
        var service = CreateService(out var blobStorage);
        using var stream = CreateJpegStream(4000, 3000);

        await service.IngestAsync(stream, OwnerId);

        var thumbBytes = blobStorage.Uploads.First(u => u.Id.Value.EndsWith("-thumb.jpg")).Content;
        using var thumbImage = Image.Load<Rgba32>(new MemoryStream(thumbBytes));
        Assert.True(Math.Max(thumbImage.Width, thumbImage.Height) <= 800);
    }
}
```

- [ ] **Step 2: Run — confirm tests fail**

```powershell
dotnet test photo.Tests/photo.Tests.csproj --filter "FullyQualifiedName~ImageIngestServiceTests" -v minimal 2>&1 | Select-String -Pattern "passed|failed|error"
```

Expected: compilation error — `ImageIngestService` does not exist yet.

- [ ] **Step 3: Create ImageIngestService.cs**

```csharp
using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;

namespace photo.Infrastructure.Features.ImageIngest;

internal sealed class ImageIngestService(IBlobStorageService blobStorage) : IImageIngestService
{
    private const int MaxFileSizeBytes = 25 * 1024 * 1024;
    private const int MasterLongestEdge = 2400;
    private const int MasterQuality = 85;
    private const int ThumbnailLongestEdge = 800;
    private const int ThumbnailQuality = 70;

    public async Task<IngestResult> IngestAsync(Stream upload, MemberId owner, CancellationToken ct = default)
    {
        // Buffer to MemoryStream — upload stream may not be seekable
        using var buffer = new MemoryStream();
        await upload.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        if (buffer.Length > MaxFileSizeBytes)
            throw new ImageValidationException("File size must not exceed 25 MB.");

        ExifProcessor.ValidateJpeg(buffer);
        buffer.Position = 0;

        using var image = ExifProcessor.LoadAndStripPrivacyTags(buffer);

        var imageId = Guid.NewGuid();
        var masterName = $"{owner.Id}/{imageId}-master.jpg";
        var thumbName = $"{owner.Id}/{imageId}-thumb.jpg";

        using var masterStream = new MemoryStream();
        ImageResizer.Resize(image, MasterLongestEdge, MasterQuality, masterStream);
        masterStream.Position = 0;
        var masterId = await blobStorage.UploadAsync(masterStream, masterName, "image/jpeg", ct);

        using var thumbStream = new MemoryStream();
        ImageResizer.Resize(image, ThumbnailLongestEdge, ThumbnailQuality, thumbStream);
        thumbStream.Position = 0;
        var thumbId = await blobStorage.UploadAsync(thumbStream, thumbName, "image/jpeg", ct);

        return new IngestResult(masterId, thumbId);
    }
}
```

- [ ] **Step 4: Run — confirm all tests pass**

```powershell
dotnet test photo.Tests/photo.Tests.csproj --filter "FullyQualifiedName~ImageIngestServiceTests" -v minimal 2>&1 | Select-String -Pattern "passed|failed|error"
```

Expected: `7 passed`

- [ ] **Step 5: Run entire test suite to check for regressions**

```powershell
dotnet test photo.Tests/photo.Tests.csproj -v minimal 2>&1 | Select-String -Pattern "passed|failed|error" | Select-Object -Last 5
```

Expected: all previously-passing tests still pass.

- [ ] **Step 6: Commit**

```powershell
git add photo.Infrastructure/Features/ImageIngest/ImageIngestService.cs photo.Tests/Features/ImageIngest/ImageIngestServiceTests.cs
git commit -m "Add ImageIngestService pipeline orchestrator (tests green)"
```

---

## Task 8: AzureBlobStorageService

**Files:**
- Create: `photo.Infrastructure/Features/ImageIngest/AzureBlobStorageService.cs`

No unit tests for this class — it wraps the Azure SDK directly. Connectivity is verified by running the AppHost locally with Azurite.

- [ ] **Step 1: Create AzureBlobStorageService.cs**

```csharp
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using photo.Domain.Features.Shared;

namespace photo.Infrastructure.Features.ImageIngest;

internal sealed class AzureBlobStorageService(BlobServiceClient blobServiceClient) : IBlobStorageService
{
    private const string ContainerName = "photos";

    public async Task<BlobId> UploadAsync(Stream content, string blobName, string contentType, CancellationToken ct = default)
    {
        var container = blobServiceClient.GetBlobContainerClient(ContainerName);
        await container.CreateIfNotExistsAsync(cancellationToken: ct);

        var blob = container.GetBlobClient(blobName);
        await blob.UploadAsync(content, new BlobHttpHeaders { ContentType = contentType }, cancellationToken: ct);

        return new BlobId(blobName);
    }
}
```

- [ ] **Step 2: Verify build**

```powershell
dotnet build photo.Infrastructure/photo.Infrastructure.csproj -nologo -clp:ErrorsOnly
```

Expected: `Build succeeded.`

- [ ] **Step 3: Commit**

```powershell
git add photo.Infrastructure/Features/ImageIngest/AzureBlobStorageService.cs
git commit -m "Add AzureBlobStorageService wrapping Azure.Storage.Blobs"
```

---

## Task 9: DI wiring and Program.cs

**Files:**
- Modify: `photo.Infrastructure/DependencyInjection.cs`
- Modify: `photo.Api/Program.cs`

- [ ] **Step 1: Register services in DependencyInjection.cs**

Add the following using statements and registrations. The full updated file:

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using photo.Domain.Features.ImageIngest;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;
using photo.Infrastructure.Features.ImageIngest;

namespace photo.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("photo")
            ?? throw new InvalidOperationException("Connection string 'photo' is not configured.");

        services.AddDbContext<PhotoDbContext>(options =>
            options.UseNpgsql(
                connectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(PhotoDbContext).Assembly.FullName)));

        services.Configure<KeycloakAdminOptions>(configuration.GetSection("KeycloakAdmin"));

        services.AddHttpClient<IKeycloakAdminService, KeycloakAdminService>();
        services.AddHttpClient<IKeycloakTokenService, KeycloakTokenService>();

        services.AddScoped<IBlobStorageService, AzureBlobStorageService>();
        services.AddScoped<IImageIngestService, ImageIngestService>();

        return services;
    }
}
```

- [ ] **Step 2: Wire Aspire blob client in Program.cs**

Add `builder.AddAzureBlobClient("blobs");` after `builder.AddServiceDefaults();`. The updated block at the top of Program.cs:

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAzureBlobClient("blobs");

builder.Services.AddInfrastructure(builder.Configuration);
```

- [ ] **Step 3: Verify the full solution builds**

```powershell
dotnet build photo.sln -nologo -clp:ErrorsOnly
```

Expected: `Build succeeded.`

- [ ] **Step 4: Run all tests**

```powershell
dotnet test photo.Tests/photo.Tests.csproj -v minimal 2>&1 | Select-String -Pattern "passed|failed|error" | Select-Object -Last 5
```

Expected: all tests pass.

- [ ] **Step 5: Commit**

```powershell
git add photo.Infrastructure/DependencyInjection.cs photo.Api/Program.cs
git commit -m "Wire IImageIngestService and IBlobStorageService into DI; connect Aspire blob client"
```

---

## Task 10: Push and close issue

- [ ] **Step 1: Push all commits**

```powershell
cd m:\photo
git push
```

- [ ] **Step 2: Close issue #6**

```powershell
gh issue close 6 --comment "Image ingest pipeline implemented. IImageIngestService, ExifProcessor (MetadataExtractor + ImageSharp), ImageResizer, AzureBlobStorageService. Azurite wired in AppHost for local dev. All acceptance criteria verified by unit tests."
```

---

## Acceptance Criteria Checklist

Verify each item from issue #6 before closing:

- [ ] Non-JPG files rejected with descriptive error before processing (`ImageValidationException` from `ValidateJpeg`)
- [ ] Files over 25 MB rejected (`ImageValidationException` from size check)
- [ ] GPS coordinates absent from stored Master and Thumbnail EXIF (verified by `ExifProcessorTests`)
- [ ] Device serial number absent from stored EXIF (verified by `ExifProcessorTests`)
- [ ] Master dimensions: longest edge ≤ 2400 px (verified by `ImageIngestServiceTests`)
- [ ] Thumbnail dimensions: longest edge ≤ 800 px (verified by `ImageIngestServiceTests`)
- [ ] Original upload stream not persisted anywhere (buffered to MemoryStream, passed only to `ExifProcessor` and `ImageResizer`)
- [ ] Unit tests cover format rejection, EXIF stripping, and correct output dimensions
