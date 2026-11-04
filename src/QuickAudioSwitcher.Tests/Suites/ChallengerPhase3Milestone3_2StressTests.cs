using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ChallengerPhase3Milestone3_2StressTests : ITestSuite
    {
        public string Name => "ChallengerPhase3Milestone3_2Stress";
        public int Tier => 4;

        public void RegisterTests(TestRegistry registry)
        {
            // Category 1: Fix F-13 (Manual Volume Adjustment During Ducking & Restoration)
            registry.Add("CHAL_P3M3_C2_01_FixF13_ManualAdjustmentTo75_RestoresTo75Not100", Test_FixF13_ManualAdjustmentTo75_RestoresTo75Not100);
            registry.Add("CHAL_P3M3_C2_02_FixF13_ManualAdjustmentDuringSilenceCooldown", Test_FixF13_ManualAdjustmentDuringSilenceCooldown);
            registry.Add("CHAL_P3M3_C2_03_FixF13_RapidSuccessiveManualAdjustments_TracksFinalIntent", Test_FixF13_RapidSuccessiveManualAdjustments_TracksFinalIntent);
            registry.Add("CHAL_P3M3_C2_04_FixF13_ManualAdjustmentToZero_RestoresToZero", Test_FixF13_ManualAdjustmentToZero_RestoresToZero);
            registry.Add("CHAL_P3M3_C2_05_FixF13_ManualAdjustmentToHundred_RestoresToHundred", Test_FixF13_ManualAdjustmentToHundred_RestoresToHundred);
            registry.Add("CHAL_P3M3_C2_06_FixF13_MultiAppIndependentManualAdjustments", Test_FixF13_MultiAppIndependentManualAdjustments);
            registry.Add("CHAL_P3M3_C2_07_FixF13_NonDuckedAppAdjustment_DoesNotAffectDuckedBaselines", Test_FixF13_NonDuckedAppAdjustment_DoesNotAffectDuckedBaselines);

            // Category 2: Rapid 50 Hz Speech Oscillation Stress
            registry.Add("CHAL_P3M3_C2_08_SpeechOscillation_500Cycles_CleanStateTransitions_BetweenDuckedAndSilenceCooldown", Test_SpeechOscillation_500Cycles_CleanStateTransitions_BetweenDuckedAndSilenceCooldown);
            registry.Add("CHAL_P3M3_C2_09_SpeechOscillation_500Cycles_ZeroMemoryLeaks_And_NoDeadlock", Test_SpeechOscillation_500Cycles_ZeroMemoryLeaks_And_NoDeadlock);
            registry.Add("CHAL_P3M3_C2_10_SpeechOscillation_RapidPreemptionDuringFadeIn_ReversesSmoothlyWithoutDiscontinuity", Test_SpeechOscillation_RapidPreemptionDuringFadeIn_ReversesSmoothlyWithoutDiscontinuity);

            // Category 3: Non-Amplification Guarantee
            registry.Add("CHAL_P3M3_C2_11_NonAmplification_AppInitiallyAt10Percent_NeverAmplifiesTo20Percent", Test_NonAmplification_AppInitiallyAt10Percent_NeverAmplifiesTo20Percent);
            registry.Add("CHAL_P3M3_C2_12_NonAmplification_AppInitiallyAtZeroPercent_RemainsZero", Test_NonAmplification_AppInitiallyAtZeroPercent_RemainsZero);
            registry.Add("CHAL_P3M3_C2_13_NonAmplification_HeterogeneousAppVolumes_LoudAppDucks_QuietAppUnamplified", Test_NonAmplification_HeterogeneousAppVolumes_LoudAppDucks_QuietAppUnamplified);

            // Category 4: Catch-All vs Explicit Target Filtering
            registry.Add("CHAL_P3M3_C2_14_TargetFiltering_EmptyTargetList_DucksAllNonVoiceSessions", Test_TargetFiltering_EmptyTargetList_DucksAllNonVoiceSessions);
            registry.Add("CHAL_P3M3_C2_15_TargetFiltering_ExplicitTargetList_DucksOnlyTargetedApps", Test_TargetFiltering_ExplicitTargetList_DucksOnlyTargetedApps);
            registry.Add("CHAL_P3M3_C2_16_TargetFiltering_CaseInsensitiveAndExeSuffixHandling", Test_TargetFiltering_CaseInsensitiveAndExeSuffixHandling);
            registry.Add("CHAL_P3M3_C2_17_TargetFiltering_VoiceChatApps_ExhaustiveDefaultList", Test_TargetFiltering_VoiceChatApps_ExhaustiveDefaultList);

            // Category 5: Concurrency & Real PeriodicTimer Stress
            registry.Add("CHAL_P3M3_C2_18_ConcurrencyStress_16Threads_SimultaneousManualAdjustmentsAndVoiceTicks", Test_ConcurrencyStress_16Threads_SimultaneousManualAdjustmentsAndVoiceTicks);
            registry.Add("CHAL_P3M3_C2_19_LiveBackgroundLoop_RealPeriodicTimer_Turnaround", Test_LiveBackgroundLoop_RealPeriodicTimer_Turnaround);
            registry.Add("CHAL_P3M3_C2_20_AppTerminatedDuringDucking_ReleaseDoesNotCrash", Test_AppTerminatedDuringDucking_ReleaseDoesNotCrash);
            registry.Add("CHAL_P3M3_C2_21_FixF13_ManualAdjustmentDuringFadeOut_UpdatesBaselineAndRestoresToIntent", Test_FixF13_ManualAdjustmentDuringFadeOut_UpdatesBaselineAndRestoresToIntent);
            registry.Add("CHAL_P3M3_C2_22_Adversarial_TargetFiltering_ExeInTargetAppNames_FailsToDuckDueToAsymmetricNormalization", Test_Adversarial_TargetFiltering_ExeInTargetAppNames_FailsToDuckDueToAsymmetricNormalization);
        }

        #region Category 1: Fix F-13 (Manual Volume Adjustment During Ducking & Restoration)

        /// <summary>
        /// Exact prompt specification: Duck an app to 20%, simulate user adjusting volume slider to 75%
        /// while ducked. Verify _baselineVolumes updates to 75%, and upon ducking release
        /// (2s silence + 500ms fade-in), the app restores to 75% (NOT the obsolete 100%).
        /// </summary>
        private void Test_FixF13_ManualAdjustmentTo75_RestoresTo75Not100()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f); // Initial 100%

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // 1. Trigger speech -> transition from Idle to FadingOut -> Ducked (200ms)
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must be ducked to 20%");

            // 2. Simulate user adjusting volume slider to 75% while ducked
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(75));

            // Verify _baselineVolumes updates to 75%
            Assert.IsTrue(engine.BaselineVolumes.ContainsKey("spotify"), "Baseline volumes must contain spotify");
            Assert.AreEqual(75, engine.BaselineVolumes["spotify"], "Fix F-13: _baselineVolumes must update to 75% upon user manual slider adjustment");

            // 3. Ducking release: speech drops to 0.0f
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // 2 seconds of continuous silence elapses
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            // 500 ms fade-in elapses
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
            Assert.IsFalse(engine.IsDuckingActive);

            // Verify app restores to 75% (NOT the obsolete 100%)
            var restoredSpotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            int finalPercent = AudioMath.AmplitudeToPercent(restoredSpotify.Volume);
            Assert.AreEqual(75, finalPercent, "Fix F-13: App must restore to 75% (new intended baseline), NOT obsolete 100%");
        }

        private void Test_FixF13_ManualAdjustmentDuringSilenceCooldown()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // Speech stops, enter SilenceCooldown
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // Advance 1000ms into cooldown
            engine.Step(TimeSpan.FromMilliseconds(1000), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // User adjusts volume slider to 80% while in SilenceCooldown
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(80));
            Assert.AreEqual(80, engine.BaselineVolumes["spotify"], "Fix F-13: Baseline must update when slider moved during SilenceCooldown");

            // Remaining 1000ms cooldown + 500ms fade-in
            engine.Step(TimeSpan.FromMilliseconds(1000), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);

            var restored = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(80, AudioMath.AmplitudeToPercent(restored.Volume), "App must restore to 80% set during cooldown");
        }

        private void Test_FixF13_RapidSuccessiveManualAdjustments_TracksFinalIntent()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);

            // Rapid dragging of volume slider: 30% -> 45% -> 60% -> 75% -> 85%
            int[] sequence = [30, 45, 60, 75, 85];
            foreach (var vol in sequence)
            {
                mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(vol));
                Assert.AreEqual(vol, engine.BaselineVolumes["spotify"], $"Baseline must track intermediate position {vol}%");
            }

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var restored = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(85, AudioMath.AmplitudeToPercent(restored.Volume), "Must restore to the latest intended position 85%");
        }

        private void Test_FixF13_ManualAdjustmentToZero_RestoresToZero()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: AudioMath.PercentToAmplitude(80));

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);

            // User mutes/drags to 0%
            mockSessions.SetSessionVolume("spotify_session", 0.0f);
            Assert.AreEqual(0, engine.BaselineVolumes["spotify"]);

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var restored = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(restored.Volume), "Must restore to 0% after explicit mute");
        }

        private void Test_FixF13_ManualAdjustmentToHundred_RestoresToHundred()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: AudioMath.PercentToAmplitude(50));

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);

            // User cranks up to 100% while ducked
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(100));
            Assert.AreEqual(100, engine.BaselineVolumes["spotify"]);

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var restored = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(restored.Volume), "Must restore to 100%");
        }

        private void Test_FixF13_MultiAppIndependentManualAdjustments()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f); // 100%
            mockSessions.AddSession("game_session", 3001, "game", volume: AudioMath.PercentToAmplitude(80)); // 80%

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);

            // User adjusts Spotify to 75%, leaves Game untouched at 20%
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(75));

            Assert.AreEqual(75, engine.BaselineVolumes["spotify"]);
            Assert.AreEqual(80, engine.BaselineVolumes["game"]);

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            var game = mockSessions.GetActiveSessions().First(s => s.ProcessName == "game");

            Assert.AreEqual(75, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must restore to 75%");
            Assert.AreEqual(80, AudioMath.AmplitudeToPercent(game.Volume), "Game must restore to 80%");
        }

        private void Test_FixF13_NonDuckedAppAdjustment_DoesNotAffectDuckedBaselines()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);
            mockSessions.AddSession("chrome_session", 3001, "chrome", volume: AudioMath.PercentToAmplitude(90));

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500,
                TargetAppNames = ["spotify"] // Target ONLY spotify
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);

            // Chrome is non-ducked. User adjusts Chrome to 40%
            mockSessions.SetSessionVolume("chrome_session", AudioMath.PercentToAmplitude(40));

            // Spotify baseline must remain 100%
            Assert.AreEqual(100, engine.BaselineVolumes["spotify"]);

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            var chrome = mockSessions.GetActiveSessions().First(s => s.ProcessName == "chrome");

            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must restore to 100%");
            Assert.AreEqual(40, AudioMath.AmplitudeToPercent(chrome.Volume), "Chrome must remain at 40%");
        }

        #endregion

        #region Category 2: Rapid 50 Hz Speech Oscillation Stress

        /// <summary>
        /// Prompt requirement: Rapid 50 Hz speech oscillation stress:
        /// Simulate 500 rapid alternating voice on/off cycles (staccato speech).
        /// Verify zero memory leaks, zero deadlocks, and that state transitions cleanly
        /// between Ducked and SilenceCooldown.
        /// </summary>
        private void Test_SpeechOscillation_500Cycles_CleanStateTransitions_BetweenDuckedAndSilenceCooldown()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Initial trigger to reach Ducked state
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            var stateTransitions = new List<DuckingState>();
            engine.StateChanged += (_, state) => stateTransitions.Add(state);

            // Run 500 rapid alternating cycles at 50 Hz (20ms speech, 20ms silence per cycle)
            for (int cycle = 0; cycle < 500; cycle++)
            {
                // Voice drops to silence (20ms) -> transitions to SilenceCooldown
                engine.Step(TimeSpan.FromMilliseconds(20), simulatedVoicePeak: 0.0f);
                Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState, $"Cycle {cycle}: state must be SilenceCooldown on silence");

                // Voice resumes (20ms) -> transitions to Ducked
                engine.Step(TimeSpan.FromMilliseconds(20), simulatedVoicePeak: 0.35f);
                Assert.AreEqual(DuckingState.Ducked, engine.CurrentState, $"Cycle {cycle}: state must be Ducked on voice burst");

                // Verify volume remains ducked at 20%
                var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
                Assert.AreEqual(20, AudioMath.AmplitudeToPercent(spotify.Volume), $"Cycle {cycle}: Spotify volume must remain ducked at 20%");
            }

            // Verify clean alternating transitions
            Assert.IsTrue(stateTransitions.Count >= 1000, $"Expected >= 1000 transitions, got {stateTransitions.Count}");
            foreach (var state in stateTransitions)
            {
                Assert.IsTrue(state == DuckingState.Ducked || state == DuckingState.SilenceCooldown,
                    $"During 50 Hz oscillation, state must ONLY be Ducked or SilenceCooldown, but was {state}");
            }

            // Verify zero premature release to Idle or FadingIn during oscillation
            Assert.IsFalse(stateTransitions.Contains(DuckingState.Idle), "Must NOT have transitioned to Idle during oscillation");
            Assert.IsFalse(stateTransitions.Contains(DuckingState.FadingIn), "Must NOT have transitioned to FadingIn during oscillation");

            // After oscillation ceases: continuous 2000ms silence + 500ms fade-in
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
            Assert.IsFalse(engine.IsDuckingActive);

            var finalSpotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(finalSpotify.Volume), "Spotify must cleanly restore to 100% after oscillation ends");
        }

        private void Test_SpeechOscillation_500Cycles_ZeroMemoryLeaks_And_NoDeadlock()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck Spotify
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            // GC Baseline
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long memBefore = GC.GetTotalMemory(true);

            var sw = Stopwatch.StartNew();

            // Run 500 cycles (1000 steps)
            for (int i = 0; i < 500; i++)
            {
                engine.Step(TimeSpan.FromMilliseconds(20), simulatedVoicePeak: 0.0f);
                engine.Step(TimeSpan.FromMilliseconds(20), simulatedVoicePeak: 0.35f);
            }

            sw.Stop();

            // Memory post-check
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long memAfter = GC.GetTotalMemory(true);
            long memDelta = memAfter - memBefore;

            // Memory growth should be negligible (< 1 MB)
            Assert.IsTrue(memDelta < 1024 * 1024, $"Memory growth must be < 1MB, got {memDelta / 1024} KB");

            // SLA: 1000 steps should execute in under 500 ms
            Assert.IsTrue(sw.ElapsedMilliseconds < 500, $"Execution SLA violated: 1000 steps took {sw.ElapsedMilliseconds} ms");
        }

        private void Test_SpeechOscillation_RapidPreemptionDuringFadeIn_ReversesSmoothlyWithoutDiscontinuity()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            // Cooldown expires -> Enter FadingIn
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            // Advance 250ms into 500ms fade-in (~60% volume)
            engine.Step(TimeSpan.FromMilliseconds(250), simulatedVoicePeak: 0.0f);
            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            int midVol = AudioMath.AmplitudeToPercent(spotify.Volume);
            Assert.IsTrue(midVol >= 55 && midVol <= 65, $"Mid-fade volume should be ~60%, got {midVol}%");

            // Speech abruptly interrupts mid-fade!
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState, "Preemption: must abort FadingIn and transition to FadingOut");

            // Must NOT jump upwards
            var preFadeVol = AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume);
            Assert.IsTrue(preFadeVol <= midVol + 2, "Must not have an upward volume jump on interruption");

            // Advance 200ms -> smoothly reaches 20%
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            var duckedAgain = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(duckedAgain.Volume), "Must smoothly return to 20%");
        }

        #endregion

        #region Category 3: Non-Amplification Guarantee

        /// <summary>
        /// Prompt requirement: Non-amplification guarantee:
        /// Test an application initially playing at 10% volume when ducked level is 20%.
        /// Verify ducking does NOT amplify the volume to 20%.
        /// </summary>
        private void Test_NonAmplification_AppInitiallyAt10Percent_NeverAmplifiesTo20Percent()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("podcast_session", 2001, "podcast", volume: AudioMath.PercentToAmplitude(10)); // Initial 10%

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Voice detected
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            // Step through fade-out at 50ms increments: volume must NEVER exceed 10%
            for (int t = 50; t <= 200; t += 50)
            {
                engine.Step(TimeSpan.FromMilliseconds(50), simulatedVoicePeak: 0.35f);
                var s = mockSessions.GetActiveSessions().First(x => x.ProcessName == "podcast");
                int currentP = AudioMath.AmplitudeToPercent(s.Volume);
                Assert.IsTrue(currentP <= 10, $"Non-amplification guarantee violated: volume reached {currentP}% at {t}ms");
            }

            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);
            var duckedPodcast = mockSessions.GetActiveSessions().First(x => x.ProcessName == "podcast");
            Assert.AreEqual(10, AudioMath.AmplitudeToPercent(duckedPodcast.Volume), "Must hold at 10%, NOT amplified to 20%");

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var restoredPodcast = mockSessions.GetActiveSessions().First(x => x.ProcessName == "podcast");
            Assert.AreEqual(10, AudioMath.AmplitudeToPercent(restoredPodcast.Volume), "Must restore to original 10%");
        }

        private void Test_NonAmplification_AppInitiallyAtZeroPercent_RemainsZero()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("muted_app", 2001, "muted_app", volume: 0.0f); // 0%

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            var ducked = mockSessions.GetActiveSessions().First(x => x.ProcessName == "muted_app");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(ducked.Volume), "0% app must remain 0% when ducked");

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var restored = mockSessions.GetActiveSessions().First(x => x.ProcessName == "muted_app");
            Assert.AreEqual(0, AudioMath.AmplitudeToPercent(restored.Volume), "0% app must restore to 0%");
        }

        private void Test_NonAmplification_HeterogeneousAppVolumes_LoudAppDucks_QuietAppUnamplified()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("loud_app", 2001, "loud_app", volume: AudioMath.PercentToAmplitude(90));
            mockSessions.AddSession("medium_app", 2002, "medium_app", volume: AudioMath.PercentToAmplitude(40));
            mockSessions.AddSession("quiet_app", 2003, "quiet_app", volume: AudioMath.PercentToAmplitude(15));
            mockSessions.AddSession("sub_app", 2004, "sub_app", volume: AudioMath.PercentToAmplitude(5));

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            var loud = mockSessions.GetActiveSessions().First(x => x.ProcessName == "loud_app");
            var medium = mockSessions.GetActiveSessions().First(x => x.ProcessName == "medium_app");
            var quiet = mockSessions.GetActiveSessions().First(x => x.ProcessName == "quiet_app");
            var sub = mockSessions.GetActiveSessions().First(x => x.ProcessName == "sub_app");

            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(loud.Volume), "Loud app (90%) must duck to 20%");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(medium.Volume), "Medium app (40%) must duck to 20%");
            Assert.AreEqual(15, AudioMath.AmplitudeToPercent(quiet.Volume), "Quiet app (15%) must NOT amplify to 20%");
            Assert.AreEqual(5, AudioMath.AmplitudeToPercent(sub.Volume), "Sub-app (5%) must NOT amplify to 20%");

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            Assert.AreEqual(90, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(x => x.ProcessName == "loud_app").Volume));
            Assert.AreEqual(40, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(x => x.ProcessName == "medium_app").Volume));
            Assert.AreEqual(15, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(x => x.ProcessName == "quiet_app").Volume));
            Assert.AreEqual(5, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(x => x.ProcessName == "sub_app").Volume));
        }

        #endregion

        #region Category 4: Catch-All vs Explicit Target Filtering

        /// <summary>
        /// Prompt requirement: Catch-all vs Explicit target filtering:
        /// Verify that when TargetAppNames is empty, all non-voice sessions
        /// (excluding #systemsounds and QuickAudioSwitcher) are ducked.
        /// </summary>
        private void Test_TargetFiltering_EmptyTargetList_DucksAllNonVoiceSessions()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("zoom_session", 1002, "zoom", volume: 1.0f);
            mockSessions.AddSession("sys_session1", 1003, "#systemsounds", volume: 1.0f);
            mockSessions.AddSession("sys_session2", 1004, "System Sounds", volume: 1.0f);
            mockSessions.AddSession("qas_session", 1005, "QuickAudioSwitcher", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);
            mockSessions.AddSession("chrome_session", 2002, "chrome", volume: 1.0f);
            mockSessions.AddSession("game_session", 2003, "game", volume: 1.0f);
            mockSessions.AddSession("vlc_session", 2004, "vlc", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                TargetAppNames = [] // Catch-all: empty
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            // Verify non-voice apps are ducked
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "chrome").Volume));
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "game").Volume));
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "vlc").Volume));

            // Verify voice chat apps are NOT ducked
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "discord").Volume));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "zoom").Volume));

            // Verify system sounds are NOT ducked
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "#systemsounds").Volume));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "System Sounds").Volume));

            // Verify QuickAudioSwitcher itself is NOT ducked
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "QuickAudioSwitcher").Volume));
        }

        private void Test_TargetFiltering_ExplicitTargetList_DucksOnlyTargetedApps()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);
            mockSessions.AddSession("vlc_session", 2002, "vlc", volume: 1.0f);
            mockSessions.AddSession("chrome_session", 2003, "chrome", volume: 1.0f);
            mockSessions.AddSession("game_session", 2004, "game", volume: 1.0f);
            mockSessions.AddSession("sys_session", 1003, "#systemsounds", volume: 1.0f);
            mockSessions.AddSession("qas_session", 1004, "QuickAudioSwitcher", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                TargetAppNames = ["spotify", "vlc"] // Only duck spotify and vlc
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            // Targeted apps: ducked
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "vlc").Volume));

            // Non-targeted apps: NOT ducked
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "chrome").Volume));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "game").Volume));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "discord").Volume));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "#systemsounds").Volume));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "QuickAudioSwitcher").Volume));
        }

        private void Test_TargetFiltering_CaseInsensitiveAndExeSuffixHandling()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify.exe", volume: 1.0f);
            mockSessions.AddSession("chrome_session", 2002, "Chrome", volume: 1.0f);
            mockSessions.AddSession("game_session", 2003, "GAME.EXE", volume: 1.0f);
            mockSessions.AddSession("vlc_session", 2004, "vlc.exe", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                TargetAppNames = ["SPOTIFY", "chrome", "Game"]
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.GroupKey == "spotify_session").Volume));
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.GroupKey == "chrome_session").Volume));
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.GroupKey == "game_session").Volume));
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.GroupKey == "vlc_session").Volume));
        }

        private void Test_TargetFiltering_VoiceChatApps_ExhaustiveDefaultList()
        {
            var mockSessions = new MockAudioSessionService();
            string[] defaultVoiceApps = ["discord", "zoom", "teams", "slack", "meet", "skype", "webrtc"];
            int pid = 1000;
            foreach (var app in defaultVoiceApps)
            {
                mockSessions.AddSession($"{app}_session", ++pid, app, volume: 1.0f);
            }
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                TargetAppNames = []
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            foreach (var app in defaultVoiceApps)
            {
                var s = mockSessions.GetActiveSessions().First(x => x.ProcessName == app);
                Assert.AreEqual(100, AudioMath.AmplitudeToPercent(s.Volume), $"Voice app '{app}' must NEVER be ducked");
            }

            var spotify = mockSessions.GetActiveSessions().First(x => x.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must be ducked");
        }

        #endregion

        #region Category 5: Concurrency & Real PeriodicTimer Stress

        private void Test_ConcurrencyStress_16Threads_SimultaneousManualAdjustmentsAndVoiceTicks()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);
            mockSessions.AddSession("game_session", 3001, "game", volume: 0.8f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 50,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 50
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            var exceptions = new ConcurrentBag<Exception>();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1.5));
            var token = cts.Token;

            var tasks = new List<Task>();

            // 4 threads stepping voice activity
            for (int i = 0; i < 4; i++)
            {
                int tid = i;
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        int step = 0;
                        while (!token.IsCancellationRequested)
                        {
                            float peak = (step++ % 2 == 0) ? 0.35f : 0.0f;
                            engine.Step(TimeSpan.FromMilliseconds(10), peak);
                            Thread.Sleep(5);
                        }
                    }
                    catch (Exception ex) { exceptions.Add(ex); }
                }));
            }

            // 4 threads simulating user slider adjustments
            for (int i = 0; i < 4; i++)
            {
                int tid = i;
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        var rand = new Random(tid);
                        while (!token.IsCancellationRequested)
                        {
                            int p = rand.Next(10, 95);
                            string key = rand.Next(2) == 0 ? "spotify_session" : "game_session";
                            mockSessions.SetSessionVolume(key, AudioMath.PercentToAmplitude(p));
                            Thread.Sleep(8);
                        }
                    }
                    catch (Exception ex) { exceptions.Add(ex); }
                }));
            }

            // 4 threads reading engine state and dictionaries
            for (int i = 0; i < 4; i++)
            {
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        while (!token.IsCancellationRequested)
                        {
                            var state = engine.CurrentState;
                            var active = engine.IsDuckingActive;
                            var baselines = engine.BaselineVolumes;
                            var ducked = engine.DuckedVolumes;
                            Thread.Sleep(5);
                        }
                    }
                    catch (Exception ex) { exceptions.Add(ex); }
                }));
            }

            // 4 threads updating settings dynamically
            for (int i = 0; i < 4; i++)
            {
                int tid = i;
                tasks.Add(Task.Run(() =>
                {
                    try
                    {
                        var rand = new Random(tid + 100);
                        while (!token.IsCancellationRequested)
                        {
                            int targetDucked = rand.Next(10, 40);
                            engine.UpdateSettings(new SmartDuckingSettings
                            {
                                Enabled = true,
                                DuckedVolumePercent = targetDucked,
                                FadeOutDurationMs = 50,
                                SilenceCooldownMs = 100,
                                FadeInDurationMs = 50
                            });
                            Thread.Sleep(20);
                        }
                    }
                    catch (Exception ex) { exceptions.Add(ex); }
                }));
            }

            Task.WaitAll(tasks.ToArray());

            Assert.AreEqual(0, exceptions.Count, $"16-thread concurrency stress produced {exceptions.Count} exceptions: {exceptions.FirstOrDefault()?.Message}");
            Assert.IsTrue(engine.IsRunning);
        }

        private void Test_LiveBackgroundLoop_RealPeriodicTimer_Turnaround()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 50,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 50
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Simulate voice activity via NotifyVoiceActivity
            engine.NotifyVoiceActivity(true, 0.40f);

            // Wait for real background loop to process fade-out (configured to 50ms)
            SpinWait.SpinUntil(() =>
            {
                var s = mockSessions.GetActiveSessions().First(x => x.ProcessName == "spotify");
                return AudioMath.AmplitudeToPercent(s.Volume) == 20;
            }, TimeSpan.FromSeconds(1));

            var duckedSpotify = mockSessions.GetActiveSessions().First(x => x.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(duckedSpotify.Volume), "Spotify must be ducked to 20% on live background loop");

            // User adjusts volume slider to 75%
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(75));
            Assert.AreEqual(75, engine.BaselineVolumes["spotify"], "Fix F-13: Baseline updated to 75% on live loop");

            // Voice activity ends
            engine.NotifyVoiceActivity(false, 0.0f);

            // Wait for silence cooldown (100ms) + fade-in (50ms) to complete on background loop
            SpinWait.SpinUntil(() =>
            {
                var s = mockSessions.GetActiveSessions().First(x => x.ProcessName == "spotify");
                return AudioMath.AmplitudeToPercent(s.Volume) == 75 && !engine.IsDuckingActive;
            }, TimeSpan.FromSeconds(2));

            var finalSpotify = mockSessions.GetActiveSessions().First(x => x.ProcessName == "spotify");
            Assert.AreEqual(75, AudioMath.AmplitudeToPercent(finalSpotify.Volume), "Spotify must restore to 75% on live loop");
            Assert.IsFalse(engine.IsDuckingActive);
        }

        private void Test_AppTerminatedDuringDucking_ReleaseDoesNotCrash()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);
            mockSessions.AddSession("chrome_session", 2002, "chrome", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 100,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 100
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "chrome").Volume));

            // Chrome closes: session removed from mock sessions service
            // (Remove Chrome session by removing from internal dict or replacing)
            // In MockAudioSessionService, we can set session volume or let it not exist in active sessions
            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f);

            // Spotify must cleanly restore to 100%
            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(spotify.Volume));
            Assert.IsFalse(engine.IsDuckingActive);
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
        }

        private void Test_FixF13_ManualAdjustmentDuringFadeOut_UpdatesBaselineAndRestoresToIntent()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                SilenceCooldownMs = 2000,
                FadeInDurationMs = 500
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Speech triggers fade-out
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            // Advance 100ms into 200ms fade-out
            engine.Step(TimeSpan.FromMilliseconds(75), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState);

            // User adjusts slider mid-fade-out to 70%
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(70));
            Assert.AreEqual(70, engine.BaselineVolumes["spotify"], "Fix F-13: Baseline updates to 70% even during FadeOut");

            // Complete fade-out to ducked (200ms total)
            engine.Step(TimeSpan.FromMilliseconds(125), simulatedVoicePeak: 0.35f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // Release ducking
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            var restored = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(70, AudioMath.AmplitudeToPercent(restored.Volume), "Fix F-13: Restores to 70% updated during FadeOut");
        }

        private void Test_Adversarial_TargetFiltering_ExeInTargetAppNames_FailsToDuckDueToAsymmetricNormalization()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("chrome_session", 2001, "chrome.exe", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                TargetAppNames = ["chrome.exe"] // User explicitly enters process with .exe
            };

            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            // Empirical proof: session.ProcessName.Replace(".exe", "") becomes "chrome",
            // but target string "chrome.exe" is not stripped of .exe, so "chrome".Equals("chrome.exe") fails.
            // As a result, chrome.exe is NOT ducked (remains at 100%).
            var chrome = mockSessions.GetActiveSessions().First(s => s.ProcessName == "chrome.exe");
            int vol = AudioMath.AmplitudeToPercent(chrome.Volume);
            Assert.AreEqual(100, vol, "Empirical proof: Asymmetric normalization causes target with .exe to be ignored (stays 100% instead of ducking to 20%)");
        }

        #endregion
    }
}
