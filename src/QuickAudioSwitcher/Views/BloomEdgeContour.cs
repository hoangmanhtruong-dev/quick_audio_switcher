using System;
using System.Windows;
using System.Windows.Media;

namespace QuickAudioSwitcher.Views
{
    /// <summary>
    /// Geometry and brush helpers for the Bloom Edge Notch contour.
    /// </summary>
    public static class BloomEdgeContour
    {
        /// <summary>
        /// Width in DIPs of each horizontal flare wing when <c>flares == true</c>.
        /// </summary>
        public const double FlareWidth = 13.0;

        /// <summary>
        /// Builds a frozen <see cref="StreamGeometry"/> for the Dynamic Island contour.
        /// <para>
        /// Coordinate origin:
        /// - When <paramref name="flares"/> is <c>true</c>, total width is <c>pillWidth + 26</c> (13 DIP flare on each side),
        ///   the pill body spans <c>X = 13</c> to <c>13 + pillWidth</c>, and the contour origin is <c>(0, 0)</c> at the top-left flare tip.
        /// - When <paramref name="flares"/> is <c>false</c>, total width is <c>pillWidth</c> and the rounded rectangle origin is <c>(0, 0)</c>.
        /// </para>
        /// </summary>
        public static StreamGeometry BuildGeometry(double pillWidth, double pillHeight, double cornerRadius, bool flares)
        {
            double w = Math.Max(1.0, pillWidth);
            double h = Math.Max(1.0, pillHeight);
            double r = Math.Clamp(cornerRadius, 0.0, Math.Min(w / 2.0, h / 2.0));

            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                if (flares)
                {
                    double left = FlareWidth;
                    double totalWidth = w + (FlareWidth * 2.0);
                    double right = totalWidth - FlareWidth;
                    double flareDrop = Math.Min(FlareWidth, h - r);

                    ctx.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
                    ctx.BezierTo(new Point(10, 0), new Point(left, 3), new Point(left, flareDrop), isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(left, h - r), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(left + r, h), new Size(r, r), 0, isLargeArc: false, SweepDirection.Counterclockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(right - r, h), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(right, h - r), new Size(r, r), 0, isLargeArc: false, SweepDirection.Counterclockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(right, flareDrop), isStroked: true, isSmoothJoin: false);
                    ctx.BezierTo(new Point(right, 3), new Point(totalWidth - 10, 0), new Point(totalWidth, 0), isStroked: true, isSmoothJoin: false);
                }
                else
                {
                    ctx.BeginFigure(new Point(r, 0), isFilled: true, isClosed: true);
                    ctx.LineTo(new Point(w - r, 0), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(w, r), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(w, h - r), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(w - r, h), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(r, h), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(0, h - r), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(0, r), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(r, 0), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        /// <summary>
        /// Builds a frozen <see cref="StreamGeometry"/> for a vertical edge-docked Bloom Edge Notch contour.
        /// <para>
        /// Coordinate origin:
        /// - When <paramref name="flares"/> is <c>true</c>, total height is <c>pillHeight + 26</c> (13 DIP flare at top and bottom),
        ///   the pill body spans <c>Y = 13</c> to <c>13 + pillHeight</c>, and the flat edge hugs <c>X = 0</c> (<paramref name="leftEdge"/> = <c>true</c>)
        ///   or <c>X = pillWidth</c> (<paramref name="leftEdge"/> = <c>false</c>).
        /// - When <paramref name="flares"/> is <c>false</c>, total size is <c>(pillWidth, pillHeight)</c> as a rounded rectangle at <c>(0, 0)</c>.
        /// </para>
        /// </summary>
        public static StreamGeometry BuildVerticalEdgeGeometry(double pillWidth, double pillHeight, double cornerRadius, bool leftEdge, bool flares)
        {
            double w = Math.Max(1.0, pillWidth);
            double h = Math.Max(1.0, pillHeight);
            double r = Math.Clamp(cornerRadius, 0.0, Math.Min(w / 2.0, h / 2.0));

            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                if (flares)
                {
                    double top = FlareWidth;
                    double totalHeight = h + (FlareWidth * 2.0);
                    double bottom = totalHeight - FlareWidth;
                    double flareReach = Math.Min(FlareWidth, w - r);

                    if (leftEdge)
                    {
                        ctx.BeginFigure(new Point(0, 0), isFilled: true, isClosed: true);
                        ctx.BezierTo(new Point(0, 10), new Point(3, top), new Point(flareReach, top), isStroked: true, isSmoothJoin: false);
                        ctx.LineTo(new Point(w - r, top), isStroked: true, isSmoothJoin: false);
                        ctx.ArcTo(new Point(w, top + r), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                        ctx.LineTo(new Point(w, bottom - r), isStroked: true, isSmoothJoin: false);
                        ctx.ArcTo(new Point(w - r, bottom), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                        ctx.LineTo(new Point(flareReach, bottom), isStroked: true, isSmoothJoin: false);
                        ctx.BezierTo(new Point(3, bottom), new Point(0, bottom + 3), new Point(0, totalHeight), isStroked: true, isSmoothJoin: false);
                    }
                    else
                    {
                        ctx.BeginFigure(new Point(w, 0), isFilled: true, isClosed: true);
                        ctx.BezierTo(new Point(w, 10), new Point(w - 3, top), new Point(w - flareReach, top), isStroked: true, isSmoothJoin: false);
                        ctx.LineTo(new Point(r, top), isStroked: true, isSmoothJoin: false);
                        ctx.ArcTo(new Point(0, top + r), new Size(r, r), 0, isLargeArc: false, SweepDirection.Counterclockwise, isStroked: true, isSmoothJoin: false);
                        ctx.LineTo(new Point(0, bottom - r), isStroked: true, isSmoothJoin: false);
                        ctx.ArcTo(new Point(r, bottom), new Size(r, r), 0, isLargeArc: false, SweepDirection.Counterclockwise, isStroked: true, isSmoothJoin: false);
                        ctx.LineTo(new Point(w - flareReach, bottom), isStroked: true, isSmoothJoin: false);
                        ctx.BezierTo(new Point(w - 3, bottom), new Point(w, bottom + 3), new Point(w, totalHeight), isStroked: true, isSmoothJoin: false);
                    }
                }
                else
                {
                    ctx.BeginFigure(new Point(r, 0), isFilled: true, isClosed: true);
                    ctx.LineTo(new Point(w - r, 0), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(w, r), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(w, h - r), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(w - r, h), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(r, h), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(0, h - r), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                    ctx.LineTo(new Point(0, r), isStroked: true, isSmoothJoin: false);
                    ctx.ArcTo(new Point(r, 0), new Size(r, r), 0, isLargeArc: false, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        /// <summary>
        /// Creates a frozen vertical <see cref="LinearGradientBrush"/> for the top-weighted macOS Liquid Glass specular rim
        /// (<c>#58FFFFFF</c> top -&gt; <c>#16FFFFFF</c> mid -&gt; <c>#3AFFFFFF</c> bottom).
        /// </summary>
        public static LinearGradientBrush CreateRimBrush()
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x58, 0xFF, 0xFF, 0xFF), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF), 0.5));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF), 1.0));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Creates a frozen vertical <see cref="LinearGradientBrush"/> for the smoked frosted glass shell
        /// (~90% opacity with a subtle 8% accent tint at the top transitioning to deep smoked glass at the bottom).
        /// </summary>
        public static LinearGradientBrush CreateSmokedGlassFillBrush(Color accent)
        {
            Color topTint = Color.FromArgb(0xE6,
                (byte)Math.Clamp(0x13 + accent.R * 0.08, 0, 255),
                (byte)Math.Clamp(0x15 + accent.G * 0.08, 0, 255),
                (byte)Math.Clamp(0x1E + accent.B * 0.10, 0, 255));
            Color midGlass = Color.FromArgb(0xEB, 0x0B, 0x0C, 0x12);
            Color bottomGlass = Color.FromArgb(0xF0, 0x07, 0x08, 0x0C);

            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            brush.GradientStops.Add(new GradientStop(topTint, 0.0));
            brush.GradientStops.Add(new GradientStop(midGlass, 0.45));
            brush.GradientStops.Add(new GradientStop(bottomGlass, 1.0));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Creates a frozen vertical <see cref="LinearGradientBrush"/> for an active Liquid Glass pill/lens
        /// (bright translucent top blending ~22% accent to a subtle glass bottom).
        /// </summary>
        public static LinearGradientBrush CreateLiquidLensBrush(Color accent)
        {
            Color topGlass = Color.FromArgb(0x44,
                (byte)Math.Clamp(Math.Round(255.0 * 0.78 + accent.R * 0.22), 0, 255),
                (byte)Math.Clamp(Math.Round(255.0 * 0.78 + accent.G * 0.22), 0, 255),
                (byte)Math.Clamp(Math.Round(255.0 * 0.78 + accent.B * 0.22), 0, 255));
            Color bottomGlass = Color.FromArgb(0x1E,
                (byte)Math.Clamp(Math.Round(255.0 * 0.88 + accent.R * 0.12), 0, 255),
                (byte)Math.Clamp(Math.Round(255.0 * 0.88 + accent.G * 0.12), 0, 255),
                (byte)Math.Clamp(Math.Round(255.0 * 0.88 + accent.B * 0.12), 0, 255));

            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            brush.GradientStops.Add(new GradientStop(topGlass, 0.0));
            brush.GradientStops.Add(new GradientStop(bottomGlass, 1.0));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Creates a frozen vertical <see cref="LinearGradientBrush"/> for a 1px Liquid Glass lens specular border
        /// (<c>#78FFFFFF</c> top -&gt; <c>#2A</c> accent-tinted bottom).
        /// </summary>
        public static LinearGradientBrush CreateLiquidLensBorderBrush(Color accent)
        {
            Color topSpecular = Color.FromArgb(0x78, 0xFF, 0xFF, 0xFF);
            Color bottomAccent = Color.FromArgb(0x2A,
                (byte)Math.Clamp(Math.Round(255.0 * 0.65 + accent.R * 0.35), 0, 255),
                (byte)Math.Clamp(Math.Round(255.0 * 0.65 + accent.G * 0.35), 0, 255),
                (byte)Math.Clamp(Math.Round(255.0 * 0.65 + accent.B * 0.35), 0, 255));

            var brush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            brush.GradientStops.Add(new GradientStop(topSpecular, 0.0));
            brush.GradientStops.Add(new GradientStop(bottomAccent, 1.0));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// Creates a frozen horizontal <see cref="LinearGradientBrush"/> for a side-edge Bloom reflective rim
        /// (<c>#2EFFFFFF</c> screen edge -&gt; <c>#18FFFFFF</c> mid -&gt; <c>#38FFFFFF</c> outer edge).
        /// </summary>
        public static LinearGradientBrush CreateHorizontalRimBrush(bool leftEdge)
        {
            var brush = new LinearGradientBrush
            {
                StartPoint = leftEdge ? new Point(0, 0) : new Point(1, 0),
                EndPoint = leftEdge ? new Point(1, 0) : new Point(0, 0)
            };
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF), 0.0));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF), 0.5));
            brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 1.0));
            brush.Freeze();
            return brush;
        }
    }
}
