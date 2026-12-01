using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickAudioSwitcher.Core.Services;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// Resolves Dynamic Island &amp; Pro Surface accent colors across built-in themes
    /// and adaptive album-art color extraction.
    /// </summary>
    public static class IslandThemeEngine
    {
        public static readonly string[] ThemeKeys =
        [
            "ObsidianBlue",
            "AdaptiveAlbum",
            "CyberpunkNeon",
            "EmeraldMatrix",
            "SunsetGold"
        ];

        private static readonly Color DefaultObsidianBlue = Color.FromRgb(0x4C, 0xC2, 0xFF);
        private static readonly Color CyberpunkNeon = Color.FromRgb(0xFF, 0x2E, 0x97);
        private static readonly Color EmeraldMatrix = Color.FromRgb(0x10, 0xB9, 0x81);
        private static readonly Color SunsetGold = Color.FromRgb(0xF5, 0x9E, 0x0B);

        private const int HueBucketCount = 24;
        private const int MaxSampleDimension = 64;

        /// <summary>
        /// Resolves the active accent <see cref="Color"/> for the given theme key and optional album artwork.
        /// </summary>
        public static Color ResolveAccentColor(string? themeName, BitmapSource? albumArt)
        {
            if (string.Equals(themeName, "CyberpunkNeon", StringComparison.OrdinalIgnoreCase))
            {
                return CyberpunkNeon;
            }

            if (string.Equals(themeName, "EmeraldMatrix", StringComparison.OrdinalIgnoreCase))
            {
                return EmeraldMatrix;
            }

            if (string.Equals(themeName, "SunsetGold", StringComparison.OrdinalIgnoreCase))
            {
                return SunsetGold;
            }

            if (string.Equals(themeName, "AdaptiveAlbum", StringComparison.OrdinalIgnoreCase))
            {
                return albumArt != null ? ExtractVibrantColor(albumArt) : DefaultObsidianBlue;
            }

            return DefaultObsidianBlue;
        }

        /// <summary>Creates a thread-safe frozen <see cref="SolidColorBrush"/> for the given color.</summary>
        public static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Creates a frozen 3-stop vertical <see cref="LinearGradientBrush"/> for Alcove-style adaptive equalizer bars
        /// (brighter hue-shifted top (+18 deg, higher L) -&gt; accent mid -&gt; deeper bottom (-20 deg, lower L)).
        /// </summary>
        public static LinearGradientBrush CreateVisualizerGradientBrush(Color accent)
        {
            RgbToHsl(accent.R / 255.0, accent.G / 255.0, accent.B / 255.0, out double h, out double s, out double l);
            Color topColor = HslToColor((h + 18.0) % 360.0, Math.Clamp(s * 1.05, 0.65, 1.0), Math.Clamp(l + 0.14, 0.68, 0.86));
            Color bottomColor = HslToColor((h + 340.0) % 360.0, Math.Clamp(s, 0.55, 0.95), Math.Clamp(l - 0.10, 0.42, 0.62));

            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            brush.GradientStops.Add(new GradientStop(topColor, 0.0));
            brush.GradientStops.Add(new GradientStop(accent, 0.52));
            brush.GradientStops.Add(new GradientStop(bottomColor, 1.0));
            brush.Freeze();
            return brush;
        }

        private static Color ExtractVibrantColor(BitmapSource albumArt)
        {
            try
            {
                int srcW = albumArt.PixelWidth;
                int srcH = albumArt.PixelHeight;
                if (srcW <= 0 || srcH <= 0)
                {
                    return DefaultObsidianBlue;
                }

                BitmapSource source = albumArt;
                if (srcW > MaxSampleDimension || srcH > MaxSampleDimension)
                {
                    double scale = Math.Min((double)MaxSampleDimension / srcW, (double)MaxSampleDimension / srcH);
                    source = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                }

                var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
                int width = bgra.PixelWidth;
                int height = bgra.PixelHeight;
                if (width <= 0 || height <= 0)
                {
                    return DefaultObsidianBlue;
                }

                int stride = width * 4;
                byte[] pixels = new byte[stride * height];
                bgra.CopyPixels(pixels, stride, 0);

                double[] bucketWeight = new double[HueBucketCount];
                double[] bucketR = new double[HueBucketCount];
                double[] bucketG = new double[HueBucketCount];
                double[] bucketB = new double[HueBucketCount];

                int totalPixels = width * height;
                int pixelStep = totalPixels >= 16 ? 4 : 1;

                for (int i = 0; i < totalPixels; i += pixelStep)
                {
                    int offset = i * 4;
                    byte b = pixels[offset];
                    byte g = pixels[offset + 1];
                    byte r = pixels[offset + 2];
                    byte a = pixels[offset + 3];

                    if (a < 64) continue;

                    RgbToHsl(r / 255.0, g / 255.0, b / 255.0, out double h, out double s, out double l);

                    // Ignore near-achromatic, near-black, or near-white pixels when hunting vibrant accents
                    if (s < 0.12 || l < 0.06 || l > 0.94) continue;

                    double lightnessWeight = Math.Max(0.15, 1.0 - Math.Abs(l - 0.55) * 1.1);
                    double weight = (s * s) * lightnessWeight * (a / 255.0);

                    int bucket = (int)(h / (360.0 / HueBucketCount)) % HueBucketCount;
                    if (bucket < 0) bucket += HueBucketCount;

                    bucketWeight[bucket] += weight;
                    bucketR[bucket] += r * weight;
                    bucketG[bucket] += g * weight;
                    bucketB[bucket] += b * weight;
                }

                int bestBucket = -1;
                double bestWeight = 0.0;
                for (int i = 0; i < HueBucketCount; i++)
                {
                    if (bucketWeight[i] > bestWeight)
                    {
                        bestWeight = bucketWeight[i];
                        bestBucket = i;
                    }
                }

                if (bestBucket < 0 || bestWeight <= 0.0)
                {
                    return DefaultObsidianBlue;
                }

                double avgR = (bucketR[bestBucket] / bestWeight) / 255.0;
                double avgG = (bucketG[bestBucket] / bestWeight) / 255.0;
                double avgB = (bucketB[bestBucket] / bestWeight) / 255.0;

                RgbToHsl(avgR, avgG, avgB, out double outH, out double outS, out double outL);

                // Clamp saturation and lightness so the accent stays vibrant and crisp on #FF070709
                outS = Math.Clamp(outS, 0.55, 0.95);
                outL = Math.Clamp(outL, 0.55, 0.72);

                return HslToColor(outH, outS, outL);
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Instance.LogSwallowed(ex);
                return DefaultObsidianBlue;
            }
        }

        internal static void RgbToHsl(double r, double g, double b, out double h, out double s, out double l)
        {
            double max = Math.Max(r, Math.Max(g, b));
            double min = Math.Min(r, Math.Min(g, b));
            double delta = max - min;

            l = (max + min) * 0.5;

            if (delta <= 1e-6)
            {
                h = 0.0;
                s = 0.0;
                return;
            }

            s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

            if (max == r)
            {
                h = ((g - b) / delta) + (g < b ? 6.0 : 0.0);
            }
            else if (max == g)
            {
                h = ((b - r) / delta) + 2.0;
            }
            else
            {
                h = ((r - g) / delta) + 4.0;
            }

            h *= 60.0;
            if (h < 0.0) h += 360.0;
            if (h >= 360.0) h -= 360.0;
        }

        internal static Color HslToColor(double h, double s, double l)
        {
            h = ((h % 360.0) + 360.0) % 360.0;
            s = Math.Clamp(s, 0.0, 1.0);
            l = Math.Clamp(l, 0.0, 1.0);

            double c = (1.0 - Math.Abs(2.0 * l - 1.0)) * s;
            double x = c * (1.0 - Math.Abs(((h / 60.0) % 2.0) - 1.0));
            double m = l - c * 0.5;

            double r1, g1, b1;
            if (h < 60.0) { r1 = c; g1 = x; b1 = 0; }
            else if (h < 120.0) { r1 = x; g1 = c; b1 = 0; }
            else if (h < 180.0) { r1 = 0; g1 = c; b1 = x; }
            else if (h < 240.0) { r1 = 0; g1 = x; b1 = c; }
            else if (h < 300.0) { r1 = x; g1 = 0; b1 = c; }
            else { r1 = c; g1 = 0; b1 = x; }

            byte r = (byte)Math.Clamp(Math.Round((r1 + m) * 255.0), 0, 255);
            byte g = (byte)Math.Clamp(Math.Round((g1 + m) * 255.0), 0, 255);
            byte b = (byte)Math.Clamp(Math.Round((b1 + m) * 255.0), 0, 255);
            return Color.FromRgb(r, g, b);
        }
    }
}
