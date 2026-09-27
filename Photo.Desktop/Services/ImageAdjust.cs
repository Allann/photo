namespace Photo.Desktop.Services;

/// <summary>Image editor adjustment values (ImageEditor.vue AdjustmentValues).</summary>
public sealed record AdjustValues(int Brightness, int Contrast, int Saturation, int Hue, int Blur, string Filter)
{
    public static readonly AdjustValues Natural = new(0, 0, 100, 0, 0, "");

    public static readonly (string Key, AdjustValues Values)[] Presets =
    [
        ("natural", Natural),
        ("vivid", new(0, 10, 120, 0, 0, "")),
        ("muted", new(0, -10, 80, 0, 0, "")),
        ("warm", new(5, 0, 100, 5, 0, "")),
        ("cool", new(5, 0, 100, -5, 0, "")),
        ("bw", new(0, 0, 0, 0, 0, "grayscale")),
        ("vintage", new(10, -10, 60, 0, 0, "sepia")),
        ("kodak", new(10, 15, 120, -5, 0, "")),
        ("toyo", new(5, 0, 110, 5, 0, "")),
        ("cinematic", new(0, 20, 80, 0, 0, "")),
        ("dramatic", new(0, 30, 110, 0, 0, "")),
        ("cyberpunk", new(10, 20, 130, -15, 0, "")),
        ("invert", new(0, 0, 100, 0, 0, "invert")),
    ];

    public bool IsNatural => this == Natural;
}

/// <summary>
/// CPU implementation of the editor's adjustments on BGRA pixels, in the same order and with the same
/// formulas as the backend's save path (ImageUtil.GetEditedImage), so the preview matches the result.
/// </summary>
public static class ImageAdjust
{
    static byte C(float v) => (byte)Math.Clamp(v, 0f, 255f);

    /// <summary>Apply adjustments in place. <paramref name="blurScale"/> scales the blur radius for downscaled previews.</summary>
    public static void Apply(byte[] bgra, int width, int height, AdjustValues v, double blurScale = 1)
    {
        if (v.IsNatural) return;
        float brightness = (100 + v.Brightness) / 100f;
        float contrast = (100f + v.Contrast) / 100f;
        float saturation = v.Saturation / 100f;
        double[]? hue = null;
        if (v.Hue != 0)
        {
            double angle = v.Hue * Math.PI / 180.0, cos = Math.Cos(angle), sin = Math.Sin(angle);
            hue =
            [
                0.213 + cos * 0.787 - sin * 0.213, 0.715 - cos * 0.715 - sin * 0.715, 0.072 - cos * 0.072 + sin * 0.928,
                0.213 - cos * 0.213 + sin * 0.143, 0.715 + cos * 0.285 + sin * 0.140, 0.072 - cos * 0.072 - sin * 0.283,
                0.213 - cos * 0.213 - sin * 0.787, 0.715 - cos * 0.715 + sin * 0.715, 0.072 + cos * 0.928 + sin * 0.072,
            ];
        }
        // Brightness and contrast first (blur sits between contrast and hue in the backend order).
        if (v.Brightness != 0 || v.Contrast != 0)
        {
            Parallel.For(0, height, y =>
            {
                int row = y * width * 4;
                for (int i = row; i < row + width * 4; i += 4)
                {
                    float b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
                    if (v.Brightness != 0)
                    {
                        b = C(b * brightness);
                        g = C(g * brightness);
                        r = C(r * brightness);
                    }
                    if (v.Contrast != 0)
                    {
                        b = C((b - 128f) * contrast + 128f);
                        g = C((g - 128f) * contrast + 128f);
                        r = C((r - 128f) * contrast + 128f);
                    }
                    bgra[i] = (byte)b;
                    bgra[i + 1] = (byte)g;
                    bgra[i + 2] = (byte)r;
                }
            });
        }
        if (v.Blur > 0) BoxBlur(bgra, width, height, v.Blur * blurScale);
        if (hue is not null || Math.Abs(saturation - 1f) > float.Epsilon || v.Filter.Length > 0)
        {
            Parallel.For(0, height, y =>
            {
                int row = y * width * 4;
                for (int i = row; i < row + width * 4; i += 4)
                {
                    float b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
                    if (hue is not null)
                    {
                        float nr = C((float)(hue[0] * r + hue[1] * g + hue[2] * b));
                        float ng = C((float)(hue[3] * r + hue[4] * g + hue[5] * b));
                        float nb = C((float)(hue[6] * r + hue[7] * g + hue[8] * b));
                        r = nr;
                        g = ng;
                        b = nb;
                    }
                    if (Math.Abs(saturation - 1f) > float.Epsilon)
                    {
                        float luma = 0.299f * r + 0.587f * g + 0.114f * b;
                        r = C(luma + saturation * (r - luma));
                        g = C(luma + saturation * (g - luma));
                        b = C(luma + saturation * (b - luma));
                    }
                    switch (v.Filter)
                    {
                        case "grayscale":
                            r = g = b = C(0.2126f * r + 0.7152f * g + 0.0722f * b);
                            break;
                        case "invert":
                            r = 255 - r;
                            g = 255 - g;
                            b = 255 - b;
                            break;
                        case "sepia":
                            float sr = Math.Min(r * 0.393f + g * 0.769f + b * 0.189f, 255f);
                            float sg = Math.Min(r * 0.349f + g * 0.686f + b * 0.168f, 255f);
                            float sb = Math.Min(r * 0.272f + g * 0.534f + b * 0.131f, 255f);
                            r = sr;
                            g = sg;
                            b = sb;
                            break;
                    }
                    bgra[i] = (byte)b;
                    bgra[i + 1] = (byte)g;
                    bgra[i + 2] = (byte)r;
                }
            });
        }
    }

    /// <summary>Three box-blur passes approximate a gaussian of <paramref name="sigma"/>.</summary>
    static void BoxBlur(byte[] data, int width, int height, double sigma)
    {
        if (sigma < 0.3) return;
        int radius = Math.Max(1, (int)Math.Round(Math.Sqrt(12 * sigma * sigma / 3 + 1) / 2));
        var temp = new byte[data.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BlurLines(data, temp, width, height, radius, horizontal: true);
            BlurLines(temp, data, width, height, radius, horizontal: false);
        }
    }

    static void BlurLines(byte[] src, byte[] dst, int width, int height, int radius, bool horizontal)
    {
        int lines = horizontal ? height : width, length = horizontal ? width : height;
        Parallel.For(0, lines, line =>
        {
            int Index(int k) => horizontal ? (line * width + k) * 4 : (k * width + line) * 4;
            int window = radius * 2 + 1;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int k = -radius; k <= radius; k++) sum += src[Index(Math.Clamp(k, 0, length - 1)) + c];
                for (int k = 0; k < length; k++)
                {
                    dst[Index(k) + c] = (byte)(sum / window);
                    sum += src[Index(Math.Min(length - 1, k + radius + 1)) + c] - src[Index(Math.Max(0, k - radius)) + c];
                }
            }
        });
    }

    /// <summary>Auto preset from the luma histogram (ImageHistogram.vue computeAutoPresetValues).</summary>
    public static AdjustValues Auto(byte[] bgra)
    {
        var counts = new double[256];
        double total = 0, lumaSum = 0, satSum = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            double alpha = bgra[i + 3] / 255.0;
            if (alpha <= 0) continue;
            int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            int luma = (int)Math.Round(0.2126 * r + 0.7152 * g + 0.0722 * b);
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double chroma = max > 0 ? (max - min) / (double)max : 0;
            counts[Math.Clamp(luma, 0, 255)] += alpha;
            total += alpha;
            lumaSum += luma * alpha;
            satSum += chroma * alpha;
        }
        if (total <= 0) return AdjustValues.Natural;
        int Percentile(double p)
        {
            double target = total * p, cumulative = 0;
            for (int i = 0; i < 256; i++)
            {
                cumulative += counts[i];
                if (cumulative >= target) return i;
            }
            return 255;
        }
        int low = Percentile(0.01), high = Percentile(0.99);
        double range = Math.Max(1, high - low), mean = Math.Max(1, lumaSum / total), avgSat = satSum / total;
        bool under = mean < 92 && high < 210, over = mean > 168 && low > 35, flat = range < 150;
        bool healthy = !under && !over && mean >= 108 && mean <= 148;
        double contrast = flat ? Math.Clamp(170 / range, 1, 1.28) : 1;
        double targetMean = under ? 126 : over ? 136 : flat && !healthy ? 132 : mean;
        double brightness = targetMean == mean ? 1 : Math.Clamp(((targetMean - 128) / contrast + 128) / mean, 0.82, 1.22);
        int boost = avgSat is >= 0.04 and < 0.16 ? 10 : avgSat is >= 0.16 and < 0.24 ? 5 : avgSat > 0.62 ? -4 : 0;
        return new AdjustValues((int)Math.Round((brightness - 1) * 100), (int)Math.Round((contrast - 1) * 100), Math.Clamp(100 + boost, 85, 120), 0, 0, "");
    }
}
