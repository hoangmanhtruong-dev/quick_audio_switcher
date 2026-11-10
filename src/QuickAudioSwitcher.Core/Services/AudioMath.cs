using System;

namespace QuickAudioSwitcher.Core.Services
{
    public static class AudioMath
    {
        private const double DynamicRangeDb = 60.0;

        /// <summary>
        /// Ease-out cubic, 1 - (1 - t)^3: a fast start that settles gently. Fades (fade-in, ducking) follow it because the
        /// ear takes a straight line for a stiff, mechanical change. t is clamped to 0..1.
        /// </summary>
        public static double EaseOutCubic(double t)
        {
            if (double.IsNaN(t)) return 0.0;
            t = Math.Clamp(t, 0.0, 1.0);
            double u = 1.0 - t;
            return 1.0 - u * u * u;
        }
        private const double AttackAlpha = 0.65;
        private const double ReleaseAlpha = 0.18;

        /// <summary>
        /// Chuyển đổi từ giá trị phần trăm âm lượng UI [0, 100] (kiểu float) sang hệ số biên độ WASAPI [0.0, 1.0] theo dải động 60 dB.
        /// Bảo vệ chống NaN, âm vô cùng, dương vô cùng và giá trị ngoài biên.
        /// </summary>
        public static float PercentToAmplitude(float percent)
        {
            if (float.IsNaN(percent) || float.IsNegativeInfinity(percent) || percent <= 0.0f)
                return 0.0f;
            if (float.IsPositiveInfinity(percent) || percent >= 100.0f)
                return 1.0f;

            double exponent = ((double)percent - 100.0) * DynamicRangeDb / 2000.0;
            return (float)Math.Pow(10.0, exponent);
        }

        /// <summary>
        /// Chuyển đổi từ giá trị phần trăm âm lượng UI [0, 100] (kiểu int) sang hệ số biên độ WASAPI [0.0, 1.0] theo dải động 60 dB.
        /// </summary>
        public static float PercentToAmplitude(int percent)
        {
            if (percent <= 0) return 0.0f;
            if (percent >= 100) return 1.0f;

            double exponent = (percent - 100.0) * DynamicRangeDb / 2000.0;
            return (float)Math.Pow(10.0, exponent);
        }

        /// <summary>
        /// Chuyển đổi từ hệ số biên độ WASAPI [0.0, 1.0] sang giá trị phần trăm âm lượng UI [0, 100].
        /// Bảo vệ tuyệt đối chống NaN (tránh trả về int.MinValue = -2147483648 làm hỏng settings.json),
        /// âm vô cùng, dương vô cùng, số dưới chuẩn (subnormal) và các giá trị biên ngoài dải.
        /// </summary>
        public static int AmplitudeToPercent(float amplitude)
        {
            if (float.IsNaN(amplitude) || float.IsNegativeInfinity(amplitude) || amplitude <= 0.001f)
                return 0;
            if (float.IsPositiveInfinity(amplitude) || amplitude >= 0.999f)
                return 100;

            double percent = 100.0 + (2000.0 * Math.Log10(amplitude) / DynamicRangeDb);
            if (double.IsNaN(percent) || percent <= 0.0)
                return 0;
            if (percent >= 100.0)
                return 100;

            return (int)Math.Clamp(Math.Round(percent), 0, 100);
        }

        /// <summary>
        /// Bộ lọc Exponential Moving Average (EMA) làm mượt thanh đo Peak Meter 60 FPS.
        /// Khử hoàn toàn bẫy số dưới chuẩn (subnormal float infinite loop tại 2.8e-45) bằng ngưỡng ngắt 1e-12f (-240 dB),
        /// bảo vệ khử độc NaN vĩnh viễn và đảm bảo suy giảm đơn điệu 100 khung hình liên tiếp.
        /// </summary>
        public static float SmoothPeakValue(float currentPeak, float previousSmoothed)
        {
            // Khử độc currentPeak
            if (float.IsNaN(currentPeak) || currentPeak <= 0.0f)
            {
                currentPeak = 0.0f;
            }
            else if (float.IsPositiveInfinity(currentPeak) || currentPeak > 1.0f)
            {
                currentPeak = 1.0f;
            }

            // Khử độc previousSmoothed
            if (float.IsNaN(previousSmoothed) || previousSmoothed <= 0.0f)
            {
                previousSmoothed = 0.0f;
            }
            else if (float.IsPositiveInfinity(previousSmoothed) || previousSmoothed > 1.0f)
            {
                previousSmoothed = 1.0f;
            }

            float alpha = (currentPeak > previousSmoothed) ? (float)AttackAlpha : (float)ReleaseAlpha;
            float result = (alpha * currentPeak) + ((1.0f - alpha) * previousSmoothed);

            // Ngưỡng ngắt số dưới chuẩn (subnormal/denormal) tại 1e-12f (-240 dB).
            if (result < 1e-12f)
            {
                return 0.0f;
            }

            if (result > 1.0f)
            {
                return 1.0f;
            }

            return result;
        }
    }
}
