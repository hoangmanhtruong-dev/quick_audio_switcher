using System;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class AudioMathStressTests : ITestSuite
    {
        public string Name => "AudioMathStress";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Stress_PercentToAmplitude_FullIntRange", Stress_PercentToAmplitude_FullIntRange);
            registry.Add("Stress_OneMillion_Continuous_Amplitude_Fidelity", Stress_OneMillion_Continuous_Amplitude_Fidelity);
            registry.Add("Stress_ExtremeFloatValues_AmplitudeToPercent", Stress_ExtremeFloatValues_AmplitudeToPercent);
            registry.Add("Stress_PeakMeter_ExtremeOscillation_OneMillionCycles", Stress_PeakMeter_ExtremeOscillation_OneMillionCycles);
            registry.Add("Stress_PeakMeter_SuddenSpikeAndDropToZero", Stress_PeakMeter_SuddenSpikeAndDropToZero);
            registry.Add("Stress_PeakMeter_SubnormalAndUnderflowDecay", Stress_PeakMeter_SubnormalAndUnderflowDecay);
            registry.Add("Stress_PeakMeter_ExtremeFloatInputs", Stress_PeakMeter_ExtremeFloatInputs);
        }

        public void Stress_PercentToAmplitude_FullIntRange()
        {
            // Boundary checks
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(int.MinValue));
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(-1_000_000));
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(-1));
            Assert.AreEqual(0.0f, AudioMath.PercentToAmplitude(0));
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(100));
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(101));
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(1_000_000));
            Assert.AreEqual(1.0f, AudioMath.PercentToAmplitude(int.MaxValue));

            // Verify monotonicity across all valid percentage points [0..100]
            float prevAmp = -1.0f;
            for (int p = 0; p <= 100; p++)
            {
                float amp = AudioMath.PercentToAmplitude(p);
                Assert.IsTrue(amp >= prevAmp, $"Monotonicity violation at percent {p}: prev={prevAmp}, curr={amp}");
                Assert.InRange(amp, 0.0f, 1.0f, $"Amplitude out of bounds at percent {p}");
                prevAmp = amp;
            }
        }

        public void Stress_OneMillion_Continuous_Amplitude_Fidelity()
        {
            // Stress test 1,000,000 continuous values in [0.0f, 1.0f]
            const int steps = 1_000_000;
            float stepSize = 1.0f / steps;

            for (int i = 0; i <= steps; i++)
            {
                float amp = i * stepSize;
                int percent = AudioMath.AmplitudeToPercent(amp);

                Assert.InRange(percent, 0, 100, $"Percent out of range for amp {amp}");

                // Round-trip check:
                // Converting back to amplitude should yield a level within 0.35 dB of original (max quantization error of 100 steps across 60 dB = 0.6 dB/step => ±0.3 dB)
                if (amp > 0.001035f && amp < 0.999f)
                {
                    float reconvertedAmp = AudioMath.PercentToAmplitude(percent);
                    double dbDiff = Math.Abs(20.0 * Math.Log10(reconvertedAmp / amp));
                    Assert.IsTrue(dbDiff <= 0.35, $"Excessive quantization drift ({dbDiff:F4} dB > 0.35 dB) at amp {amp}, percent {percent}");
                }
            }
        }

        public void Stress_ExtremeFloatValues_AmplitudeToPercent()
        {
            // Subnormals and zeros
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(0.0f), "Zero should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(-0.0f), "-Zero should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(float.Epsilon), "Subnormal epsilon should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(1e-15f), "Tiny float should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(0.000999f), "Below 0.001 should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(0.001f), "0.001 exact should be 0%");

            // Negatives
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(-0.001f), "-0.001 should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(-1.0f), "-1.0 should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(float.MinValue), "float.MinValue should be 0%");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(float.NegativeInfinity), "-Infinity should be 0%");

            // High boundaries
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(0.999f), "0.999 should be 100%");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(1.0f), "1.0 should be 100%");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(1.0001f), ">1.0 should be 100%");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(10.0f), "10.0 should be 100%");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(float.MaxValue), "float.MaxValue should be 100%");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(float.PositiveInfinity), "+Infinity should be 100%");

            // NaN check - what does AudioMath do on NaN?
            int nanResult = AudioMath.AmplitudeToPercent(float.NaN);
            Console.WriteLine($"[DIAGNOSTIC] AudioMath.AmplitudeToPercent(float.NaN) = {nanResult}");
            Assert.InRange(nanResult, 0, 100, $"AmplitudeToPercent(float.NaN) must return clamped percent [0..100], got {nanResult}");
        }

        public void Stress_PeakMeter_ExtremeOscillation_OneMillionCycles()
        {
            float smoothed = 0.5f;
            // 1,000,000 cycles alternating between silence (0.0) and full-scale (1.0)
            for (int i = 0; i < 1_000_000; i++)
            {
                float target = (i % 2 == 0) ? 1.0f : 0.0f;
                smoothed = AudioMath.SmoothPeakValue(target, smoothed);

                // Verify stability and strict bounds
                if (float.IsNaN(smoothed) || float.IsInfinity(smoothed))
                {
                    Assert.Fail($"SmoothPeakValue diverged to {smoothed} at cycle {i}");
                }
            }

            // Expected limit cycle: High settles around ~0.9116, Low settles around ~0.7475
            // Ensure smoothed stays well within [0.0, 1.0]
            Assert.InRange(smoothed, 0.70f, 0.95f, "Final oscillation state outside theoretical limit cycle");
        }

        public void Stress_PeakMeter_SuddenSpikeAndDropToZero()
        {
            float smoothed = 0.0f;

            // Sudden spike: 0.0 -> 1.0
            smoothed = AudioMath.SmoothPeakValue(1.0f, smoothed);
            Assert.AreApproximatelyEqual(0.65f, smoothed, 1e-4f, "First attack frame failed");

            smoothed = AudioMath.SmoothPeakValue(1.0f, smoothed);
            Assert.AreApproximatelyEqual(0.8775f, smoothed, 1e-4f, "Second attack frame failed");

            // Sudden drop to 0.0
            for (int frame = 1; frame <= 100; frame++)
            {
                float prev = smoothed;
                smoothed = AudioMath.SmoothPeakValue(0.0f, smoothed);

                Assert.IsTrue(smoothed < prev, $"Decay failed at frame {frame}: prev={prev}, curr={smoothed}");
                Assert.IsTrue(smoothed >= 0.0f, $"Decay went negative at frame {frame}: {smoothed}");
            }

            // After 100 frames of release (at 0.82 per frame), 0.8775 * 0.82^100 ≈ 3.7e-9
            Assert.IsTrue(smoothed < 1e-6f, $"Decay too slow after 100 frames: {smoothed}");
        }

        public void Stress_PeakMeter_SubnormalAndUnderflowDecay()
        {
            float smoothed = 1.0f;
            // Decay until underflow to exact 0.0f
            int iterations = 0;
            while (smoothed > 0.0f && iterations < 10_000)
            {
                smoothed = AudioMath.SmoothPeakValue(0.0f, smoothed);
                iterations++;
                Assert.IsFalse(float.IsNaN(smoothed), $"Decay produced NaN at iteration {iterations}");
            }

            Console.WriteLine($"[DIAGNOSTIC] Subnormal decay ended at iteration={iterations}, smoothed={smoothed:E10}, asInt={BitConverter.SingleToInt32Bits(smoothed)}");
            Assert.AreEqual(0.0f, smoothed, "Decay must smoothly reach exact 0.0f without getting stuck on subnormals");
            Console.WriteLine($"[DIAGNOSTIC] Decay reached exact 0.0f in {iterations} iterations");
        }

        public void Stress_PeakMeter_ExtremeFloatInputs()
        {
            // What if currentPeak or previousSmoothed is NaN?
            float nanPeak = AudioMath.SmoothPeakValue(float.NaN, 0.5f);
            Console.WriteLine($"[DIAGNOSTIC] SmoothPeakValue(float.NaN, 0.5f) = {nanPeak}");
            Assert.IsFalse(float.IsNaN(nanPeak), "SmoothPeakValue must sanitize float.NaN currentPeak to 0.0f rather than producing NaN");

            float nanPrev = AudioMath.SmoothPeakValue(0.5f, float.NaN);
            Console.WriteLine($"[DIAGNOSTIC] SmoothPeakValue(0.5f, float.NaN) = {nanPrev}");
            Assert.IsFalse(float.IsNaN(nanPrev), "SmoothPeakValue must recover from float.NaN previousSmoothed rather than staying poisoned");

            // Over-range input (e.g. 2.0f or 10.0f peak)
            float overPeak = AudioMath.SmoothPeakValue(2.0f, 0.0f);
            Assert.IsFalse(float.IsNaN(overPeak) && float.IsInfinity(overPeak));

            // Negative input (e.g. -1.0f peak)
            float negPeak = AudioMath.SmoothPeakValue(-1.0f, 0.5f);
            Assert.IsFalse(float.IsNaN(negPeak) && float.IsInfinity(negPeak));
        }
    }
}
