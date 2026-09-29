using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;

namespace photo.Api.Features.DevSeed;

/// <summary>What the camera "recorded" for a seed photo. GPS is included so ingest has something to strip.</summary>
internal sealed record SeedCamera(string Make, string Model, (uint Num, uint Den) Shutter, double Aperture, ushort Iso, int FocalMm);

/// <summary>
/// A painted landscape: sky gradient, sun glow, three ridge layers with atmospheric haze, and optional
/// water that reflects the sky. Generated rather than committed, so the seed carries no image licensing.
/// </summary>
internal sealed record SeedScene(
    Rgb SkyTop, Rgb SkyHorizon, Rgb Sun, float SunX, float SunY,
    Rgb Far, Rgb Near, bool Water, float Horizon, int Seed,
    bool CityLights = false, bool Aurora = false);

internal readonly record struct Rgb(float R, float G, float B)
{
    public static Rgb Hex(uint hex) => new((hex >> 16 & 0xFF) / 255f, (hex >> 8 & 0xFF) / 255f, (hex & 0xFF) / 255f);
    public static Rgb Lerp(Rgb a, Rgb b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    public static Rgb operator *(Rgb a, float k) => new(a.R * k, a.G * k, a.B * k);
    public static Rgb operator +(Rgb a, Rgb b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
}

internal static class DevSeedImages
{
    public const int Width = 2000;
    public const int Height = 1333;

    public static byte[] Render(SeedScene scene, SeedCamera camera, DateTime takenAt)
    {
        using var image = new Image<Rgb24>(Width, Height);
        var ridges = Enumerable.Range(0, 3).Select(i => Ridge(scene, i)).ToArray();

        image.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < Height; y++)
            {
                var row = rows.GetRowSpan(y);
                var v = y / (float)Height;
                for (var x = 0; x < Width; x++)
                {
                    var u = x / (float)Width;
                    var c = Pixel(scene, ridges, u, v);

                    // Vignette and a little grain, so it reads as a photograph rather than a vector fill.
                    var dx = u - 0.5f; var dy = v - 0.5f;
                    c *= 1f - 0.35f * (dx * dx + dy * dy);
                    var grain = (Hash(x, y, scene.Seed) - 0.5f) * 0.03f;
                    row[x] = new Rgb24(Byte(c.R + grain), Byte(c.G + grain), Byte(c.B + grain));
                }
            }
        });

        image.Metadata.ExifProfile = Exif(camera, takenAt);
        using var ms = new MemoryStream();
        image.SaveAsJpeg(ms, new JpegEncoder { Quality = 90 });
        return ms.ToArray();
    }

    private static Rgb Pixel(SeedScene s, Func<float, float>[] ridges, float u, float v)
    {
        // Nearest ridge first: whichever the pixel is below wins.
        for (var i = ridges.Length - 1; i >= 0; i--)
        {
            var top = ridges[i](u);
            if (v < top || (s.Water && v > s.Horizon)) continue;

            var depth = i / (float)(ridges.Length - 1);
            var land = Rgb.Lerp(s.Far, s.Near, depth);
            var haze = Rgb.Lerp(land, s.SkyHorizon, 0.45f * (1 - depth));
            var shade = 1f - 0.25f * Math.Clamp((v - top) * 4, 0, 1);
            var c = haze * shade;
            if (s.CityLights && i == ridges.Length - 1 && Hash((int)(u * 700), (int)(v * 460), s.Seed) > 0.975f - 0.05f * Math.Clamp((v - top) * 3, 0, 1))
                c = Rgb.Lerp(c, Rgb.Hex(0xFFD58A), 0.9f);
            return c;
        }

        if (s.Water && v > s.Horizon)
        {
            // Reflect the sky and ridges above the horizon, darkened, with a horizontal ripple.
            var mirrored = 2 * s.Horizon - v;
            var ripple = MathF.Sin(v * 900 + u * 12) * 0.004f * (v - s.Horizon) * 8;
            var reflected = Pixel(s with { Water = false }, ridges, Math.Clamp(u + ripple, 0, 1), Math.Max(mirrored, 0));
            return reflected * (0.72f - 0.25f * (v - s.Horizon));
        }

        return Sky(s, u, v);
    }

    private static Rgb Sky(SeedScene s, float u, float v)
    {
        var t = MathF.Pow(Math.Clamp(v / s.Horizon, 0, 1), 1.4f);
        var c = Rgb.Lerp(s.SkyTop, s.SkyHorizon, t);

        var dx = (u - s.SunX) * 1.5f; var dy = v - s.SunY;
        var d = MathF.Sqrt(dx * dx + dy * dy);
        c += s.Sun * (0.55f * MathF.Exp(-d * 5f));
        if (d < 0.035f) c = Rgb.Lerp(c, s.Sun * 1.25f, 0.9f);

        if (s.Aurora)
        {
            var band = MathF.Sin(u * 7 + s.Seed) * 0.08f + 0.22f;
            var glow = MathF.Exp(-MathF.Abs(v - band) * 18) * (0.6f + 0.4f * MathF.Sin(u * 40));
            c += Rgb.Hex(0x3DFF9A) * (0.5f * Math.Max(glow, 0));
        }

        return c;
    }

    /// <summary>A ridge line: layer 0 is the farthest and highest, layer 2 the nearest and lowest.</summary>
    private static Func<float, float> Ridge(SeedScene s, int layer)
    {
        var rng = new Random(s.Seed * 31 + layer);
        var phases = Enumerable.Range(0, 4).Select(_ => (float)(rng.NextDouble() * MathF.Tau)).ToArray();
        var baseLine = s.Water ? s.Horizon - 0.02f * (2 - layer) : s.Horizon + 0.07f * layer;
        var amp = s.Water ? 0.05f + 0.03f * layer : 0.10f + 0.03f * (2 - layer);
        return u =>
        {
            var n = 0.5f * MathF.Sin(u * 5 + phases[0]) + 0.3f * MathF.Sin(u * 13 + phases[1])
                  + 0.15f * MathF.Sin(u * 31 + phases[2]) + 0.05f * MathF.Sin(u * 77 + phases[3]);
            return baseLine - amp * (0.5f + 0.5f * n);
        };
    }

    private static ExifProfile Exif(SeedCamera c, DateTime takenAt)
    {
        var profile = new ExifProfile();
        profile.SetValue(ExifTag.Make, c.Make);
        profile.SetValue(ExifTag.Model, c.Model);
        profile.SetValue(ExifTag.ExposureTime, new Rational(c.Shutter.Num, c.Shutter.Den));
        profile.SetValue(ExifTag.FNumber, new Rational((uint)Math.Round(c.Aperture * 10), 10));
        profile.SetValue(ExifTag.ISOSpeedRatings, [c.Iso]);
        profile.SetValue(ExifTag.FocalLength, new Rational((uint)c.FocalMm, 1));
        profile.SetValue(ExifTag.DateTimeOriginal, takenAt.ToString("yyyy:MM:dd HH:mm:ss"));
        profile.SetValue(ExifTag.GPSLatitude, [new Rational(33, 1), new Rational(51, 1), new Rational(0, 1)]);
        profile.SetValue(ExifTag.GPSLatitudeRef, "S");
        return profile;
    }

    private static byte Byte(float f) => (byte)Math.Clamp((int)(f * 255), 0, 255);

    private static float Hash(int x, int y, int seed)
    {
        var h = (uint)(x * 374761393 + y * 668265263 + seed * 144665);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0xFFFFFF;
    }
}
