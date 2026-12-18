using System;

namespace ShiJian.Client.Librarys.Image;

/// <summary>
/// 从应用/网站位图图标中提取高可辨识度的代表色（24 桶 HSL 色相投票）。
/// 纯黑白、灰阶、极暗/极亮或透明主导的图标返回 null，交给上层回退到稳定色板。
/// </summary>
public static class IconColorExtractor
{
    private const int HueBuckets = 24;
    private const byte MinAlpha = 80;
    private const double MinSaturation = 0.18;
    private const double MinLightness = 0.10;
    private const double MaxLightness = 0.92;
    private const int MinOpaqueSamples = 4;
    private const int MinChromaticSamples = 4;
    private const double MinChromaticRatio = 0.05;

    public static string? ExtractDominantHex(
        byte[] buffer,
        int width,
        int height,
        int stride,
        bool isBgra,
        bool premul)
    {
        if (buffer == null || width <= 0 || height <= 0 || stride <= 0)
            return null;
        if (buffer.Length < (height - 1) * stride + width * 4)
            return null;

        var stepX = Math.Max(1, width / 24);
        var stepY = Math.Max(1, height / 24);

        var bucketWeight = new double[HueBuckets];
        var bucketR = new double[HueBuckets];
        var bucketG = new double[HueBuckets];
        var bucketB = new double[HueBuckets];

        var opaqueCount = 0;
        var chromaticCount = 0;

        for (var y = 0; y < height; y += stepY)
        {
            var rowStart = y * stride;
            for (var x = 0; x < width; x += stepX)
            {
                var idx = rowStart + x * 4;
                var a = buffer[idx + 3];
                if (a < MinAlpha) continue;

                double r = isBgra ? buffer[idx + 2] : buffer[idx];
                double g = buffer[idx + 1];
                double b = isBgra ? buffer[idx] : buffer[idx + 2];

                if (premul && a < 255)
                {
                    var inv = 255.0 / a;
                    r = Math.Min(255.0, r * inv);
                    g = Math.Min(255.0, g * inv);
                    b = Math.Min(255.0, b * inv);
                }

                opaqueCount++;

                RgbToHsl(r, g, b, out var hue, out var sat, out var light);
                if (sat < MinSaturation || light < MinLightness || light > MaxLightness)
                    continue;

                chromaticCount++;
                var bucket = ((int)Math.Floor(hue / 15.0)) % HueBuckets;
                if (bucket < 0) bucket += HueBuckets;

                var weight = (0.35 + sat * 0.65) * (1.0 - Math.Abs(light - 0.5) * 0.9);
                if (weight <= 0) continue;

                bucketWeight[bucket] += weight;
                bucketR[bucket] += r * weight;
                bucketG[bucket] += g * weight;
                bucketB[bucket] += b * weight;
            }
        }

        if (opaqueCount < MinOpaqueSamples || chromaticCount < MinChromaticSamples)
            return null;

        if ((double)chromaticCount / opaqueCount < MinChromaticRatio)
            return null;

        var bestBucket = -1;
        var bestScore = -1.0;
        for (var i = 0; i < HueBuckets; i++)
        {
            if (bucketWeight[i] <= 0) continue;
            var prev = (i + HueBuckets - 1) % HueBuckets;
            var next = (i + 1) % HueBuckets;
            var score = bucketWeight[prev] * 0.35 + bucketWeight[i] + bucketWeight[next] * 0.35;
            if (score > bestScore)
            {
                bestScore = score;
                bestBucket = i;
            }
        }

        if (bestBucket < 0 || bucketWeight[bestBucket] <= 0)
            return null;

        var totalW = bucketWeight[bestBucket];
        var sumR = bucketR[bestBucket];
        var sumG = bucketG[bestBucket];
        var sumB = bucketB[bestBucket];

        var left = (bestBucket + HueBuckets - 1) % HueBuckets;
        var right = (bestBucket + 1) % HueBuckets;
        if (bucketWeight[left] > 0)
        {
            var nw = bucketWeight[left] * 0.35;
            var ratio = nw / bucketWeight[left];
            totalW += nw;
            sumR += bucketR[left] * ratio;
            sumG += bucketG[left] * ratio;
            sumB += bucketB[left] * ratio;
        }
        if (bucketWeight[right] > 0)
        {
            var nw = bucketWeight[right] * 0.35;
            var ratio = nw / bucketWeight[right];
            totalW += nw;
            sumR += bucketR[right] * ratio;
            sumG += bucketG[right] * ratio;
            sumB += bucketB[right] * ratio;
        }

        if (totalW <= 0)
            return null;

        var outR = (byte)Math.Clamp((int)Math.Round(sumR / totalW), 0, 255);
        var outG = (byte)Math.Clamp((int)Math.Round(sumG / totalW), 0, 255);
        var outB = (byte)Math.Clamp((int)Math.Round(sumB / totalW), 0, 255);
        return $"#{outR:X2}{outG:X2}{outB:X2}";
    }

    private static void RgbToHsl(double r255, double g255, double b255, out double h, out double s, out double l)
    {
        var r = r255 / 255.0;
        var g = g255 / 255.0;
        var b = b255 / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        l = (max + min) / 2.0;
        if (delta <= 1e-6)
        {
            h = 0;
            s = 0;
            return;
        }

        s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

        if (max == r)
            h = (g - b) / delta + (g < b ? 6.0 : 0.0);
        else if (max == g)
            h = (b - r) / delta + 2.0;
        else
            h = (r - g) / delta + 4.0;

        h *= 60.0;
        if (h < 0) h += 360.0;
    }
}
