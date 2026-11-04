using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace QuickAudioSwitcher.Services
{
    /// <summary>
    /// High-performance GDI+ Dynamic Tray Icon Renderer for Windows 10/11.
    /// Renders Fluent-style speaker, live volume percentage, and microphone mute badge.
    /// Implements zero-leak GDI handle cleanup via explicit Win32 DestroyIcon.
    /// </summary>
    public static class DynamicTrayIconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        private static readonly Color SpeakerColor = Color.FromArgb(245, 245, 245);
        private static readonly Color MuteRedColor = Color.FromArgb(239, 68, 68);
        private static readonly Color TextColor = Color.FromArgb(255, 255, 255);
        private static readonly Color TextMutedColor = Color.FromArgb(160, 160, 160);

        /// <summary>
        /// Renders a dynamic taskbar icon with the specified volume and mute states.
        /// </summary>
        public static Icon Render(int volumePercent, bool isMasterMuted, bool isMicMuted, bool showMicBadge = true, int size = 32)
        {
            volumePercent = Math.Clamp(volumePercent, 0, 100);

            using var bitmap = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.Transparent);

                float scale = size / 32f;

                // 1. Draw Speaker Cone
                using var speakerBrush = new SolidBrush(isMasterMuted ? TextMutedColor : SpeakerColor);
                using var speakerPen = new Pen(isMasterMuted ? TextMutedColor : SpeakerColor, 1.2f * scale);

                // Speaker base rectangle
                var baseRect = new RectangleF(2f * scale, 11f * scale, 4f * scale, 10f * scale);
                g.FillRectangle(speakerBrush, baseRect);

                // Speaker cone polygon
                PointF[] conePoints =
                [
                    new PointF(5f * scale, 11f * scale),
                    new PointF(11f * scale, 6f * scale),
                    new PointF(11f * scale, 26f * scale),
                    new PointF(5f * scale, 21f * scale)
                ];
                g.FillPolygon(speakerBrush, conePoints);

                // 2. Draw Speaker Waves or Master Mute '✕'
                if (isMasterMuted)
                {
                    using var mutePen = new Pen(MuteRedColor, 2f * scale)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round
                    };
                    g.DrawLine(mutePen, 14f * scale, 11f * scale, 20f * scale, 21f * scale);
                    g.DrawLine(mutePen, 20f * scale, 11f * scale, 14f * scale, 21f * scale);
                }
                else
                {
                    // Draw sound wave arcs
                    using var wavePen = new Pen(SpeakerColor, 1.5f * scale)
                    {
                        StartCap = LineCap.Round,
                        EndCap = LineCap.Round
                    };

                    if (volumePercent > 0)
                    {
                        g.DrawArc(wavePen, 8f * scale, 11f * scale, 8f * scale, 10f * scale, -45, 90);
                    }
                    if (volumePercent >= 33)
                    {
                        g.DrawArc(wavePen, 7f * scale, 8f * scale, 13f * scale, 16f * scale, -45, 90);
                    }
                    if (volumePercent >= 66)
                    {
                        g.DrawArc(wavePen, 6f * scale, 5f * scale, 18f * scale, 22f * scale, -45, 90);
                    }
                }

                // 3. Draw Volume Number (Bottom / Right overlay)
                string volText = isMasterMuted ? "✕" : volumePercent.ToString();
                float fontSize = (volText.Length >= 3 ? 6.5f : 7.5f) * scale;
                using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Point);
                using var textBrush = new SolidBrush(isMasterMuted ? TextMutedColor : TextColor);

                var stringFormat = new StringFormat
                {
                    Alignment = StringAlignment.Far,
                    LineAlignment = StringAlignment.Far
                };

                // Draw subtle dark drop-shadow for text readability on light taskbars
                using var shadowBrush = new SolidBrush(Color.FromArgb(180, 0, 0, 0));
                g.DrawString(volText, font, shadowBrush, new PointF(size - 0.5f * scale, size), stringFormat);
                g.DrawString(volText, font, textBrush, new PointF(size - 1.5f * scale, size - 1f * scale), stringFormat);

                // 4. Draw Mic Mute Badge (Top-right crimson circle)
                if (isMicMuted && showMicBadge)
                {
                    float badgeSize = 9f * scale;
                    float badgeX = size - badgeSize - 1f * scale;
                    float badgeY = 1f * scale;

                    // Dark halo ring
                    using var haloPen = new Pen(Color.FromArgb(200, 10, 10, 10), 1.5f * scale);
                    g.DrawEllipse(haloPen, badgeX, badgeY, badgeSize, badgeSize);

                    // Solid red badge
                    using var badgeBrush = new SolidBrush(MuteRedColor);
                    g.FillEllipse(badgeBrush, badgeX, badgeY, badgeSize, badgeSize);

                    // White dot or slash inside badge
                    using var badgeDotBrush = new SolidBrush(Color.White);
                    float dotSize = 3f * scale;
                    float dotX = badgeX + (badgeSize - dotSize) / 2f;
                    float dotY = badgeY + (badgeSize - dotSize) / 2f;
                    g.FillEllipse(badgeDotBrush, dotX, dotY, dotSize, dotSize);
                }
            }

            // Clean GDI handle extraction & zero-leak destruction
            IntPtr hIcon = bitmap.GetHicon();
            try
            {
                using var tempIcon = Icon.FromHandle(hIcon);
                return (Icon)tempIcon.Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
    }
}
