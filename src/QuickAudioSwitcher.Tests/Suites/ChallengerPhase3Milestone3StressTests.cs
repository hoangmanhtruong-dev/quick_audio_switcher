using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ChallengerPhase3Milestone3StressTests : ITestSuite
    {
        public string Name => "ChallengerPhase3Milestone3Stress";
        public int Tier => 4;

        public void RegisterTests(TestRegistry registry)
        {
            // Category 1: 200 ms Fade-Out Curve Timing & Smoothness Invariants
            registry.Add("CHAL_P3_M3_01_FadeOutCurve_200ms_SmoothGranularSteps", Test_FadeOutCurve_200ms_SmoothGranularSteps);
            registry.Add("CHAL_P3_M3_02_FadeOutCurve_JitteredTimeDeltas_SmoothConvergence", Test_FadeOutCurve_JitteredTimeDeltas_SmoothConvergence);
            registry.Add("CHAL_P3_M3_03_FadeOut_HeterogeneousBaselines_NoOvershootOrAmplification", Test_FadeOut_HeterogeneousBaselines_NoOvershootOrAmplification);

            // Category 2: 2000 ms Silence Cooldown Boundary & Intermittent Reset
            registry.Add("CHAL_P3_M3_04_SilenceCooldown_StrictBoundary_HoldsUntilExact2000ms", Test_SilenceCooldown_StrictBoundary_HoldsUntilExact2000ms);
            registry.Add("CHAL_P3_M3_05_SilenceCooldown_IntermittentVoiceAt1950ms_ResetsStopwatchToZero", Test_SilenceCooldown_IntermittentVoiceAt1950ms_ResetsStopwatchToZero);
            registry.Add("CHAL_P3_M3_06_SilenceCooldown_IntermittentBlipStorm_SustainsDucking", Test_SilenceCooldown_IntermittentBlipStorm_SustainsDucking);

            // Category 3: 500 ms Fade-In Restoration Curve Timing & Invariants
            registry.Add("CHAL_P3_M3_07_FadeInCurve_500ms_GranularStepVerification", Test_FadeInCurve_500ms_GranularStepVerification);
            registry.Add("CHAL_P3_M3_08_FadeInCurve_HeterogeneousBaselines_IndependentScaling", Test_FadeInCurve_HeterogeneousBaselines_IndependentScaling);

            // Category 4: Mid-Fade Interruption Stress & Audible Pop Prevention
            registry.Add("CHAL_P3_M3_09_MidFadeInterruption_SpeechAt250ms_SmoothFadeOutFrom60Percent", Test_MidFadeInterruption_SpeechAt250ms_SmoothFadeOutFrom60Percent);
            registry.Add("CHAL_P3_M3_10_MidFadeInterruption_PingPongTorture_ChainedResumptions", Test_MidFadeInterruption_PingPongTorture_ChainedResumptions);
            registry.Add("CHAL_P3_M3_11_MidFadeInterruption_ExtremeEdges_T1msAndT499ms", Test_MidFadeInterruption_ExtremeEdges_T1msAndT499ms);

            // Category 5: Fix F-13 (Manual User Slider Adjustments During Any Ducking State)
            registry.Add("CHAL_P3_M3_12_ManualOverride_UserAdjustsVolume_DuringFadingOut_FixF13", Test_ManualOverride_UserAdjustsVolume_DuringFadingOut_FixF13);
            registry.Add("CHAL_P3_M3_13_ManualOverride_UserAdjustsVolume_WhileHeldInDucked_FixF13", Test_ManualOverride_UserAdjustsVolume_WhileHeldInDucked_FixF13);
            registry.Add("CHAL_P3_M3_14_ManualOverride_UserSetsVolumeToZeroOrMutes_FixF13", Test_ManualOverride_UserSetsVolumeToZeroOrMutes_FixF13);

            // Category 6: Dynamic Reconfiguration, Rapid Oscillation & Thread Safety Stress
            registry.Add("CHAL_P3_M3_15_ZeroDurations_BoundaryStability", Test_ZeroDurations_BoundaryStability);
            registry.Add("CHAL_P3_M3_16_DynamicSettingsUpdate_WhileInDuckedState", Test_DynamicSettingsUpdate_WhileInDuckedState);
            registry.Add("CHAL_P3_M3_17_MultithreadedStress_ConcurrentStepAndSettings", Test_MultithreadedStress_ConcurrentStepAndSettings);
            registry.Add("CHAL_P3_M3_18_RealTime_PeriodicTimer40Hz_LoopIntegrity", Test_RealTime_PeriodicTimer40Hz_LoopIntegrity);
        }

        #region Category 1: 200 ms Fade-Out Curve Timing & Smoothness Invariants

        private void Test_FadeOutCurve_200ms_SmoothGranularSteps()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                DuckedVolumePercent = 20,
                VoiceThreshold = 0.03f
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Initial state: 100%
            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(spotify.Volume));

            // Speech triggers ducking onset (transitions Idle -> FadingOut at t = 0 ms of fade)
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.25f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            int previousPercent = 100;
            var recordedSteps = new List<(int ElapsedMs, int Percent)>();

            // Step in granular 10 ms increments for 200 ms (20 steps)
            for (int step = 1; step <= 20; step++)
            {
                engine.Step(TimeSpan.FromMilliseconds(10), simulatedVoicePeak: 0.25f);
                int currentPercent = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
                int elapsedMs = step * 10;
                recordedSteps.Add((elapsedMs, currentPercent));

                // Monotonic non-increasing invariant
                Assert.IsTrue(currentPercent <= previousPercent,
                    $"Volume must monotonically decrease at t={elapsedMs}ms: was {previousPercent}%, now {currentPercent}%");

                // Max step delta bound: linear rate is 4% per 10ms. Allow at most 5% for integer rounding
                int drop = previousPercent - currentPercent;
                Assert.IsTrue(drop <= 5,
                    $"Abrupt volume drop detected at t={elapsedMs}ms: drop was {drop}% (> 5%)");

                previousPercent = currentPercent;
            }

            // Verify specific milestones
            var step50 = recordedSteps.First(s => s.ElapsedMs == 50).Percent;
            var step100 = recordedSteps.First(s => s.ElapsedMs == 100).Percent;
            var step150 = recordedSteps.First(s => s.ElapsedMs == 150).Percent;
            var step200 = recordedSteps.First(s => s.ElapsedMs == 200).Percent;

            Assert.InRange(step50, 78, 82, "At t=50ms, volume should be ~80%");
            Assert.InRange(step100, 58, 62, "At t=100ms, volume should be ~60%");
            Assert.InRange(step150, 38, 42, "At t=150ms, volume should be ~40%");
            Assert.AreEqual(20, step200, "At t=200ms, volume must reach exactly 20%");
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState, "Must transition to Ducked upon 200ms fade-out completion");
        }

        private void Test_FadeOutCurve_JitteredTimeDeltas_SmoothConvergence()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                DuckedVolumePercent = 20,
                VoiceThreshold = 0.03f
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Transition from Idle to FadingOut
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            // Arbitrary jittery deltas summing to 200 ms: [7, 13, 22, 18, 30, 10, 45, 15, 40]
            int[] jitterDeltas = [7, 13, 22, 18, 30, 10, 45, 15, 40];
            int accumulatedMs = 0;
            int previousVol = 100;

            foreach (int delta in jitterDeltas)
            {
                engine.Step(TimeSpan.FromMilliseconds(delta), simulatedVoicePeak: 0.30f);
                accumulatedMs += delta;

                int currentVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
                double expectedProgress = Math.Clamp((double)accumulatedMs / 200.0, 0.0, 1.0);
                int expectedVol = (int)Math.Round(100.0 + (20.0 - 100.0) * expectedProgress);

                Assert.IsTrue(currentVol <= previousVol, $"Volume must not increase during jittered fade-out at t={accumulatedMs}ms");
                Assert.InRange(currentVol, expectedVol - 2, expectedVol + 2,
                    $"Volume at t={accumulatedMs}ms expected ~{expectedVol}%, got {currentVol}%");

                previousVol = currentVol;
            }

            Assert.AreEqual(20, previousVol, "Jittered fade-out must converge exactly to 20% at 200ms");
        }

        private void Test_FadeOut_HeterogeneousBaselines_NoOvershootOrAmplification()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("app_high_session", 2001, "app_high", volume: AudioMath.PercentToAmplitude(85));
            mockSessions.AddSession("app_mid_session", 2002, "app_mid", volume: AudioMath.PercentToAmplitude(50));
            mockSessions.AddSession("app_ducked_session", 2003, "app_ducked", volume: AudioMath.PercentToAmplitude(20));
            mockSessions.AddSession("app_quiet_session", 2004, "app_quiet", volume: AudioMath.PercentToAmplitude(8));

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                DuckedVolumePercent = 20,
                VoiceThreshold = 0.03f
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Transition from Idle to FadingOut
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.25f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            // Step through entire 200 ms
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.25f);

            var high = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "app_high").Volume);
            var mid = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "app_mid").Volume);
            var ducked = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "app_ducked").Volume);
            var quiet = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "app_quiet").Volume);

            Assert.AreEqual(20, high, "85% app should attenuate down to 20%");
            Assert.AreEqual(20, mid, "50% app should attenuate down to 20%");
            Assert.AreEqual(20, ducked, "20% app should remain at 20%");
            Assert.AreEqual(8, quiet, "8% app must NEVER be amplified above its initial volume (Invariant Violation!)");
        }

        #endregion

        #region Category 2: 2000 ms Silence Cooldown Boundary & Intermittent Reset

        private void Test_SilenceCooldown_StrictBoundary_HoldsUntilExact2000ms()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // Speech ceases -> transitions from Ducked to SilenceCooldown
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // Step in 25 ms intervals up to 1950 ms (78 steps of 25 ms silence)
            for (int i = 1; i <= 78; i++)
            {
                engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
                Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState,
                    $"At t={i * 25}ms silence, engine must strictly remain in SilenceCooldown");
                int currentVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
                Assert.AreEqual(20, currentVol, "Volume must hold ducked at 20% throughout cooldown");
            }

            // Advance 49 ms (total elapsed silence: 78*25 + 49 = 1999 ms)
            engine.Step(TimeSpan.FromMilliseconds(49), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState,
                "At 1999 ms (1ms before 2000ms), engine must still be in SilenceCooldown");

            // Advance 1 ms (reaches exactly 2000 ms)
            engine.Step(TimeSpan.FromMilliseconds(1), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState,
                "At exactly 2000 ms silence cooldown, engine must transition to FadingIn");
        }

        private void Test_SilenceCooldown_IntermittentVoiceAt1950ms_ResetsStopwatchToZero()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // Speech stops -> transitions Ducked to SilenceCooldown
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // Advance 1950 ms of continuous silence
            engine.Step(TimeSpan.FromMilliseconds(1950), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // CRITICAL TEST: Intermittent voice activity occurs at 1950 ms (50 ms before cooldown expiration)!
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.15f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState,
                "Speech blip at 1950ms must immediately reset state to Ducked");

            // Speech stops again -> transitions back to SilenceCooldown with timer reset to 0
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // Advance 1950 ms of silence (well past 2000ms from original silence, but only 1950ms from reset)
            engine.Step(TimeSpan.FromMilliseconds(1950), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState,
                "Engine must NOT have faded in! Cooldown timer was reset by the blip at 1950ms.");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // Advance remaining 50 ms (total 2000 ms since reset)
            engine.Step(TimeSpan.FromMilliseconds(50), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState,
                "Engine should only enter FadingIn after full 2000 ms continuous silence since last voice activity");
        }

        private void Test_SilenceCooldown_IntermittentBlipStorm_SustainsDucking()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck Spotify
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);

            // Simulate 10 conversation pauses of 1800 ms (< 2000 ms) interspersed with speech
            for (int burst = 1; burst <= 10; burst++)
            {
                // Speech ceases
                engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
                Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

                // Pause for 1800 ms of silence
                engine.Step(TimeSpan.FromMilliseconds(1800), simulatedVoicePeak: 0.0f);
                Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState,
                    $"During pause {burst}, engine must remain in SilenceCooldown");

                // Voice blip: 300 ms of speech
                engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.25f);
                Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);
                engine.Step(TimeSpan.FromMilliseconds(275), simulatedVoicePeak: 0.25f);

                int spotifyVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
                Assert.AreEqual(20, spotifyVol, $"Spotify volume must hold strictly at 20% throughout burst {burst}");
            }
        }

        #endregion

        #region Category 3: 500 ms Fade-In Restoration Curve Timing & Invariants

        private void Test_FadeInCurve_500ms_GranularStepVerification()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck and exhaust cooldown
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            int previousVol = 20;
            var recordedSteps = new List<(int ElapsedMs, int Percent)>();

            // Step in 25 ms increments for 500 ms (20 steps)
            for (int step = 1; step <= 20; step++)
            {
                engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
                int currentVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
                int elapsedMs = step * 25;
                recordedSteps.Add((elapsedMs, currentVol));

                // Monotonic non-decreasing invariant
                Assert.IsTrue(currentVol >= previousVol,
                    $"Volume must monotonically increase during fade-in at t={elapsedMs}ms: was {previousVol}%, now {currentVol}%");

                // Max step delta bound: linear rate is 4% per 25ms. Allow at most 5% for rounding
                int gain = currentVol - previousVol;
                Assert.IsTrue(gain <= 5,
                    $"Abrupt volume jump detected at t={elapsedMs}ms: gain was {gain}% (> 5%)");

                previousVol = currentVol;
            }

            // Check milestone checks
            var step125 = recordedSteps.First(s => s.ElapsedMs == 125).Percent;
            var step250 = recordedSteps.First(s => s.ElapsedMs == 250).Percent;
            var step375 = recordedSteps.First(s => s.ElapsedMs == 375).Percent;
            var step500 = recordedSteps.First(s => s.ElapsedMs == 500).Percent;

            Assert.InRange(step125, 38, 42, "At t=125ms, volume should be ~40%");
            Assert.InRange(step250, 58, 62, "At t=250ms, volume should be ~60%");
            Assert.InRange(step375, 78, 82, "At t=375ms, volume should be ~80%");
            Assert.AreEqual(100, step500, "At t=500ms, volume must restore to exactly 100%");
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState, "Must transition to Idle upon 500ms fade-in completion");
            Assert.IsFalse(engine.IsDuckingActive, "IsDuckingActive must be false");
        }

        private void Test_FadeInCurve_HeterogeneousBaselines_IndependentScaling()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: AudioMath.PercentToAmplitude(100));
            mockSessions.AddSession("youtube_session", 2002, "youtube", volume: AudioMath.PercentToAmplitude(70));
            mockSessions.AddSession("game_session", 2003, "game", volume: AudioMath.PercentToAmplitude(40));

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck all apps to 20%
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);

            // Silence cooldown elapses
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            // Advance to 250 ms (halfway through fade-in)
            engine.Step(TimeSpan.FromMilliseconds(250), simulatedVoicePeak: 0.0f);

            var spotMid = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            var ytMid = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "youtube").Volume);
            var gameMid = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "game").Volume);

            // Theoretical at 50% progress:
            // Spotify: 20 + (100 - 20) * 0.5 = 60%
            // YouTube: 20 + (70 - 20) * 0.5 = 45%
            // Game: 20 + (40 - 20) * 0.5 = 30%
            Assert.InRange(spotMid, 58, 62, "Spotify halfway should be ~60%");
            Assert.InRange(ytMid, 43, 47, "YouTube halfway should be ~45%");
            Assert.InRange(gameMid, 28, 32, "Game halfway should be ~30%");

            // Complete remaining 250 ms
            engine.Step(TimeSpan.FromMilliseconds(250), simulatedVoicePeak: 0.0f);

            var spotFinal = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            var ytFinal = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "youtube").Volume);
            var gameFinal = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "game").Volume);

            Assert.AreEqual(100, spotFinal, "Spotify must restore to exact original baseline 100%");
            Assert.AreEqual(70, ytFinal, "YouTube must restore to exact original baseline 70%");
            Assert.AreEqual(40, gameFinal, "Game must restore to exact original baseline 40%");
        }

        #endregion

        #region Category 4: Mid-Fade Interruption Stress & Audible Pop Prevention

        private void Test_MidFadeInterruption_SpeechAt250ms_SmoothFadeOutFrom60Percent()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 1000,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // 1. Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // 2. Cooldown
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(1000), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            // 3. Advance fade-in by 250 ms (interpolated to ~60%)
            engine.Step(TimeSpan.FromMilliseconds(250), simulatedVoicePeak: 0.0f);
            int volumeBeforeInterruption = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            Assert.InRange(volumeBeforeInterruption, 58, 62, "Volume should be ~60% at 250ms of fade-in");

            // 4. CRITICAL INTERRUPTION: Speech abruptly resumes mid-fade!
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.20f);

            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState,
                "Speech resumption mid-fade must immediately abort FadingIn and transition to FadingOut");

            // Verify continuity: Volume must NOT jump to 100% or drop to 0% or 20% instantly!
            int volumeAtInterruptionTick = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            Assert.IsTrue(Math.Abs(volumeAtInterruptionTick - volumeBeforeInterruption) <= 1,
                $"Audible pop detected! Volume jumped from {volumeBeforeInterruption}% to {volumeAtInterruptionTick}% on interruption");

            // 5. Verify smooth downward interpolation from 60% down to 20% over 200 ms
            int prevVol = volumeAtInterruptionTick;
            for (int i = 1; i <= 10; i++)
            {
                engine.Step(TimeSpan.FromMilliseconds(20), simulatedVoicePeak: 0.20f);
                int curVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);

                Assert.IsTrue(curVol <= prevVol, $"Volume must monotonically decrease during interrupted fade-out: was {prevVol}%, now {curVol}%");
                int drop = prevVol - curVol;
                Assert.IsTrue(drop <= 6, $"Abrupt drop during interrupted fade-out: drop was {drop}% (> 6%)");

                prevVol = curVol;
            }

            Assert.AreEqual(20, prevVol, "Must smoothly reach exact 20% ducked volume at 200ms");
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);
        }

        private void Test_MidFadeInterruption_PingPongTorture_ChainedResumptions()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 500,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck Spotify
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);

            // Test 4 chained mid-fade interruptions at progressive time marks:
            int[] interruptionPointsMs = [100, 250, 380, 475];

            foreach (int interruptMs in interruptionPointsMs)
            {
                // Cooldown
                engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
                engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);
                Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

                // Advance fade-in to interruption point
                engine.Step(TimeSpan.FromMilliseconds(interruptMs), simulatedVoicePeak: 0.0f);
                int midVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);

                // Speech interrupts!
                engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.25f);
                Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

                int interruptedStartVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
                Assert.IsTrue(Math.Abs(interruptedStartVol - midVol) <= 1, "Must maintain smooth volume upon interruption");

                // Fade back down to 20%
                engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.25f);
                Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
            }

            // Finally allow uninterrupted completion
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            // Verify original 100% baseline was preserved intact through all 4 chained interruptions
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume),
                "Baseline volume must survive repeated ping-pong interruptions without degradation");
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
        }

        private void Test_MidFadeInterruption_ExtremeEdges_T1msAndT499ms()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 500,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Edge Case A: Interruption at t = 1 ms (just started fade-in)
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            engine.Step(TimeSpan.FromMilliseconds(1), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f); // Interrupt!
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // Edge Case B: Interruption at t = 499 ms (1ms before completing fade-in)
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            engine.Step(TimeSpan.FromMilliseconds(499), simulatedVoicePeak: 0.0f);
            int nearFullVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            Assert.InRange(nearFullVol, 98, 100);

            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f); // Interrupt!
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
        }

        #endregion

        #region Category 5: Fix F-13 (Manual User Slider Adjustments During Any Ducking State)

        private void Test_ManualOverride_UserAdjustsVolume_DuringFadingOut_FixF13()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 200,
                FadeInDurationMs = 200,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Fade out to 100 ms (~60%)
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            // User manually drags Spotify volume slider to 80% while fading out
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(80));

            // Engine intercepts and updates stored baseline to 80% (Fix F-13)
            Assert.AreEqual(80, engine.BaselineVolumes["spotify"]);

            // Finish ducking, cooldown, and fade-in
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.0f);

            // Spotify must restore to user's new intention of 80%, NOT outdated 100%!
            var restored = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            Assert.AreEqual(80, restored, "Fix F-13: Must restore to user's intended 80%");
        }

        private void Test_ManualOverride_UserAdjustsVolume_WhileHeldInDucked_FixF13()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 100,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // User increases Spotify volume to 55% while ducked
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(55));
            Assert.AreEqual(55, engine.BaselineVolumes["spotify"]);

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);

            var restored = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            Assert.AreEqual(55, restored, "Fix F-13: Must restore to user's intended 55%");
        }

        private void Test_ManualOverride_UserSetsVolumeToZeroOrMutes_FixF13()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 100,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);

            // User mutes / turns volume to 0% during ducking
            mockSessions.SetSessionVolume("spotify_session", 0.0f);
            Assert.AreEqual(0, engine.BaselineVolumes["spotify"]);

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);

            var restored = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            Assert.AreEqual(0, restored, "App should restore to 0% as intended by user, preventing acoustic shock");
        }

        #endregion

        #region Category 6: Dynamic Reconfiguration, Rapid Oscillation & Thread Safety Stress

        private void Test_ZeroDurations_BoundaryStability()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 0,
                SilenceCooldownMs = 0,
                FadeInDurationMs = 0,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Trigger speech:
            // Tick 1: Idle -> FadingOut (0ms progress reaches target immediately)
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            // Tick 2: FadingOut -> Ducked (since 0ms elapsed >= 0ms target duration)
            engine.Step(TimeSpan.FromMilliseconds(1), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // Cease speech:
            // Tick 1: Ducked -> SilenceCooldown
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.0f);
            // Tick 2: SilenceCooldown -> FadingIn (since 0ms >= 0ms cooldown)
            engine.Step(TimeSpan.FromMilliseconds(1), simulatedVoicePeak: 0.0f);
            // Tick 3: FadingIn -> Idle (since 0ms >= 0ms fade-in)
            engine.Step(TimeSpan.FromMilliseconds(1), simulatedVoicePeak: 0.0f);

            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
        }

        private void Test_DynamicSettingsUpdate_WhileInDuckedState()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Reach Ducked state
            engine.Step(TimeSpan.FromMilliseconds(0), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // Update settings to duck deeper (to 10%)
            engine.UpdateSettings(new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                DuckedVolumePercent = 10
            });

            Assert.AreEqual(10, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume),
                "Dynamic ducked volume change while in Ducked state must immediately re-apply new ducked volume");
        }

        private void Test_MultithreadedStress_ConcurrentStepAndSettings()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 50,
                SilenceCooldownMs = 50,
                FadeInDurationMs = 50,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            var ct = cts.Token;

            // Thread 1: Rapid Step calls
            var t1 = Task.Run(() =>
            {
                int tick = 0;
                while (!ct.IsCancellationRequested)
                {
                    float peak = (tick % 2 == 0) ? 0.30f : 0.0f;
                    engine.Step(TimeSpan.FromMilliseconds(5), peak);
                    tick++;
                }
            });

            // Thread 2: Concurrent Settings Updates
            var t2 = Task.Run(() =>
            {
                int p = 15;
                while (!ct.IsCancellationRequested)
                {
                    engine.UpdateSettings(new SmartDuckingSettings
                    {
                        Enabled = true,
                        DuckedVolumePercent = p
                    });
                    p = (p == 15) ? 25 : 15;
                    Thread.Sleep(2);
                }
            });

            // Thread 3: External Volume Changes
            var t3 = Task.Run(() =>
            {
                while (!ct.IsCancellationRequested)
                {
                    mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(80));
                    Thread.Sleep(5);
                }
            });

            Task.WaitAll([t1, t2, t3], TimeSpan.FromSeconds(2));
            Assert.IsTrue(engine.IsRunning, "Engine must survive concurrent access without deadlock or crash");
        }

        private void Test_RealTime_PeriodicTimer40Hz_LoopIntegrity()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 50,
                SilenceCooldownMs = 50,
                FadeInDurationMs = 50,
                DuckedVolumePercent = 20
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Simulate voice activity via NotifyVoiceActivity to ensure loop picks it up immediately
            engine.NotifyVoiceActivity(true, 0.40f);

            // Wait for real background 40Hz loop to process ticks
            bool ducked = SpinWait.SpinUntil(() =>
            {
                var s = mockSessions.GetActiveSessions().First(x => x.ProcessName == "spotify");
                return AudioMath.AmplitudeToPercent(s.Volume) == 20;
            }, TimeSpan.FromSeconds(1));

            Assert.IsTrue(ducked, "Background 40Hz PeriodicTimer loop must process ticks and duck Spotify to 20%");
            Assert.IsTrue(engine.IsDuckingActive, "Ducking should be active after real-time speech polling");
        }

        #endregion
    }
}
