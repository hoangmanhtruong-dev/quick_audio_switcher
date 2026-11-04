using System;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class AudioMathTests : ITestSuite
    {
        public string Name => "AudioMath";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_PercentToAmplitude_KeyLandmarks", Test_PercentToAmplitude_KeyLandmarks);
            registry.Add("Test_PercentToAmplitude_Clamping", Test_PercentToAmplitude_Clamping);
            registry.Add("Test_AmplitudeToPercent_KeyLandmarks", Test_AmplitudeToPercent_KeyLandmarks);
            registry.Add("Test_AmplitudeToPercent_Clamping", Test_AmplitudeToPercent_Clamping);
            registry.Add("Test_Full101Point_RoundTrip_Fidelity", Test_Full101Point_RoundTrip_Fidelity);
            registry.Add("Test_PeakMeter_AttackSmoothing_StepResponse", Test_PeakMeter_AttackSmoothing_StepResponse);
            registry.Add("Test_PeakMeter_ReleaseSmoothing_Decay", Test_PeakMeter_ReleaseSmoothing_Decay);
            registry.Add("Test_PeakMeter_SteadyStateAndZero", Test_PeakMeter_SteadyStateAndZero);
            registry.Add("Test_PeakMeter_HighFrequencyJitterStability", Test_PeakMeter_HighFrequencyJitterStability);
        }

        private void Test_PercentToAmplitude_KeyLandmarks()
        {
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(0), "0% should yield 0.0 amplitude");
            Assert.AreApproximatelyEqual(0.005623f, AudioMath.PercentToAmplitude(25), 1e-4f, "25% should yield ~0.005623 amplitude (-45 dB)");
            Assert.AreApproximatelyEqual(0.031623f, AudioMath.PercentToAmplitude(50), 1e-4f, "50% should yield ~0.031623 amplitude (-30 dB)");
            Assert.AreApproximatelyEqual(0.177828f, AudioMath.PercentToAmplitude(75), 1e-4f, "75% should yield ~0.177828 amplitude (-15 dB)");
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(100), "100% should yield 1.0 amplitude (0 dB)");
        }

        private void Test_PercentToAmplitude_Clamping()
        {
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(-1));
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(-50));
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(int.MinValue));
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(101));
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(200));
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(int.MaxValue));
        }

        private void Test_AmplitudeToPercent_KeyLandmarks()
        {
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(0.0f));
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(0.001f));
            Assert.AreEqual(25, AudioMath.AmplitudeToPercent(0.005623f));
            Assert.AreEqual(50, AudioMath.AmplitudeToPercent(0.031623f));
            Assert.AreEqual(75, AudioMath.AmplitudeToPercent(0.177828f));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(0.999f));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(1.0f));
        }

        private void Test_AmplitudeToPercent_Clamping()
        {
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(-0.1f));
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(-10.0f));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(1.05f));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(5.0f));
        }

        private void Test_Full101Point_RoundTrip_Fidelity()
        {
            for (int p = 0; p <= 100; p++)
            {
                float amp = AudioMath.PercentToAmplitude(p);
                int reconverted = AudioMath.AmplitudeToPercent(amp);
                Assert.AreEqual(p, reconverted, $"Discrete rounding drift detected at {p}% (amplitude: {amp})");
            }
        }

        private void Test_PeakMeter_AttackSmoothing_StepResponse()
        {
            // Initial step 0 -> 1: M1 = 0.65 * 1.0 + 0.35 * 0.0 = 0.65
            float m1 = AudioMath.SmoothPeakValue(1.0f, 0.0f);
            Assert.AreApproximatelyEqual(0.65f, m1, 1e-4f, "Attack step 1 failed");

            // Step 2 with prev 0.65 -> 1: M2 = 0.65 * 1.0 + 0.35 * 0.65 = 0.8775
            float m2 = AudioMath.SmoothPeakValue(1.0f, m1);
            Assert.AreApproximatelyEqual(0.8775f, m2, 1e-4f, "Attack step 2 failed");
        }

        private void Test_PeakMeter_ReleaseSmoothing_Decay()
        {
            // Decay 1 -> 0: M1 = 0.18 * 0.0 + 0.82 * 1.0 = 0.82
            float m1 = AudioMath.SmoothPeakValue(0.0f, 1.0f);
            Assert.AreApproximatelyEqual(0.82f, m1, 1e-4f, "Release step 1 failed");

            // Step 2 with prev 0.82 -> 0: M2 = 0.82 * 0.82 = 0.6724
            float m2 = AudioMath.SmoothPeakValue(0.0f, m1);
            Assert.AreApproximatelyEqual(0.6724f, m2, 1e-4f, "Release step 2 failed");
        }

        private void Test_PeakMeter_SteadyStateAndZero()
        {
            Assert.AreApproximatelyEqual(0.5f, AudioMath.SmoothPeakValue(0.5f, 0.5f), 1e-5f);
            Assert.AreEqual(0.0f, AudioMath.SmoothPeakValue(0.0f, 0.0f));
            Assert.AreEqual(1.0f, AudioMath.SmoothPeakValue(1.0f, 1.0f));
        }

        private void Test_PeakMeter_HighFrequencyJitterStability()
        {
            float smoothed = 0.5f;
            for (int i = 0; i < 60; i++)
            {
                float target = (i % 2 == 0) ? 0.8f : 0.2f;
                smoothed = AudioMath.SmoothPeakValue(target, smoothed);
                Assert.IsTrue(!float.IsNaN(smoothed) && !float.IsInfinity(smoothed), $"Peak diverged at iteration {i}");
                Assert.InRange(smoothed, 0.19f, 0.81f, $"Peak out of bounds at iteration {i}");
            }
        }
    }
}
