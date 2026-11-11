using System;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>Which screen the island lives on.</summary>
    public static class IslandScreenMode
    {
        public const string Primary = "Primary";
        public const string Cursor = "Cursor";
        public static string Normalize(string? value) =>
            string.Equals(value, Cursor, StringComparison.OrdinalIgnoreCase) ? Cursor : Primary;
    }

    /// <summary>Where the island window goes: top centre of a screen's work area, a few DIPs below its top edge.</summary>
    public static class IslandPlacement
    {
        public const double DefaultTopOffsetDip = 6;

        /// <summary>
        /// The window's top-left corner in physical pixels. <paramref name="dpiScale"/> is the target screen's scale
        /// (1.0 = 100 %), so the result is right on mixed-DPI setups.
        /// </summary>
        public static (int X, int Y) TopCenter(int workLeftPx, int workTopPx, int workWidthPx, double dpiScale,
            double windowWidthDip, double topOffsetDip)
        {
            if (dpiScale <= 0 || double.IsNaN(dpiScale)) dpiScale = 1.0;
            double offset = Math.Clamp(double.IsNaN(topOffsetDip) ? DefaultTopOffsetDip : topOffsetDip, 0, 200);
            int x = workLeftPx + (int)Math.Round((workWidthPx - windowWidthDip * dpiScale) / 2.0);
            int y = workTopPx + (int)Math.Round(offset * dpiScale);
            return (x, y);
        }
    }
}
