using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class DuckingEngineTests : ITestSuite
    {
        public string Name => "DuckingEngine";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            // Suite 1: Schema, Defaults & Compatibility
            registry.Add("Test_SmartDuckingSettings_Defaults_Verified", Test_SmartDuckingSettings_Defaults_Verified);
            registry.Add("Test_SmartDuckingSettings_ClampingAndDefensiveValidation", Test_SmartDuckingSettings_ClampingAndDefensiveValidation);
            registry.Add("Test_AppSettings_BackwardCompatibility_DeserializationWithoutSmartDuckingField", Test_AppSettings_BackwardCompatibility_DeserializationWithoutSmartDuckingField);
            registry.Add("Test_SettingsManager_RoundTripPersistence_AndCachedSettingsAccess", Test_SettingsManager_RoundTripPersistence_AndCachedSettingsAccess);

            // Suite 2: Voice Activity Detection & Fading Curves
            registry.Add("Test_DuckingEngine_IdleState_SubThresholdVoice_DoesNotTriggerDucking", Test_DuckingEngine_IdleState_SubThresholdVoice_DoesNotTriggerDucking);
            registry.Add("Test_DuckingEngine_SpeechDetection_AboveThreshold_TriggersFadeOut", Test_DuckingEngine_SpeechDetection_AboveThreshold_TriggersFadeOut);
            registry.Add("Test_DuckingEngine_FadeOutCurve_200ms_LinearAttenuationTo20Percent", Test_DuckingEngine_FadeOutCurve_200ms_LinearAttenuationTo20Percent);
            registry.Add("Test_DuckingEngine_DuckedState_HoldingAtConfiguredLevel_WhileSpeechContinues", Test_DuckingEngine_DuckedState_HoldingAtConfiguredLevel_WhileSpeechContinues);

            // Suite 3: Silence Cooldown & Restoration
            registry.Add("Test_DuckingEngine_SilenceCooldown_Initiates2000msTimer_OnVoiceDrop", Test_DuckingEngine_SilenceCooldown_Initiates2000msTimer_OnVoiceDrop);
            registry.Add("Test_DuckingEngine_IntermittentSpeech_ResetsCooldownTimer", Test_DuckingEngine_IntermittentSpeech_ResetsCooldownTimer);
            registry.Add("Test_DuckingEngine_FadeInCurve_500ms_SmoothRampBackToBaseline", Test_DuckingEngine_FadeInCurve_500ms_SmoothRampBackToBaseline);

            // Suite 4: Interruption Handling & Manual Override (Fix F-13)
            registry.Add("Test_DuckingEngine_MidFadeInterruption_AbortsFadeIn_AndFadesOutFromCurrentLevel", Test_DuckingEngine_MidFadeInterruption_AbortsFadeIn_AndFadesOutFromCurrentLevel);
            registry.Add("Test_DuckingEngine_UserManualVolumeAdjustment_UpdatesStoredBaseline_FixF13", Test_DuckingEngine_UserManualVolumeAdjustment_UpdatesStoredBaseline_FixF13);
            registry.Add("Test_DuckingEngine_TargetAppFiltering_ExplicitTargetAppList", Test_DuckingEngine_TargetAppFiltering_ExplicitTargetAppList);
            registry.Add("Test_DuckingEngine_TargetAppFiltering_EmptyTargetList_DucksAllNonVoiceApps", Test_DuckingEngine_TargetAppFiltering_EmptyTargetList_DucksAllNonVoiceApps);
            registry.Add("Test_DuckingEngine_ExcludesVoiceChatAppsAndSystemSoundsFromDucking", Test_DuckingEngine_ExcludesVoiceChatAppsAndSystemSoundsFromDucking);

            // Suite 5: Stress, Concurrency & Edge Cases
            registry.Add("Test_DuckingEngine_TargetAppInitiallyBelowDuckedLevel_DoesNotAmplify", Test_DuckingEngine_TargetAppInitiallyBelowDuckedLevel_DoesNotAmplify);
            registry.Add("Test_DuckingEngine_RapidVoiceActivityOscillation_Stress", Test_DuckingEngine_RapidVoiceActivityOscillation_Stress);
            registry.Add("Test_DuckingEngine_VoiceAppTerminatedMidDucking_ReleasesGracefully", Test_DuckingEngine_VoiceAppTerminatedMidDucking_ReleasesGracefully);
            registry.Add("Test_DuckingEngine_DynamicSettingsUpdate_WhileEngineRunning", Test_DuckingEngine_DynamicSettingsUpdate_WhileEngineRunning);
        }

        #region Suite 1: Schema, Defaults & Compatibility

        private void Test_SmartDuckingSettings_Defaults_Verified()
        {
            var settings = new SmartDuckingSettings();
            Assert.IsFalse(settings.Enabled, "Smart Ducking should be disabled by default");
            Assert.AreEqual(20, settings.DuckedVolumePercent, "Ducked volume percent should default to 20%");
            Assert.AreEqual(0.03f, settings.VoiceThreshold, "Voice threshold should default to 0.03f");
            Assert.AreEqual(200, settings.FadeOutDurationMs, "Fade-out duration should default to 200 ms");
            Assert.AreEqual(1500, settings.SilenceCooldownMs, "Silence cooldown should default to 1500 ms");
            Assert.AreEqual(500, settings.FadeInDurationMs, "Fade-in duration should default to 500 ms");

            Assert.NotNull(settings.VoiceChatAppNames);
            Assert.IsTrue(settings.VoiceChatAppNames.Contains("discord"));
            Assert.IsTrue(settings.VoiceChatAppNames.Contains("zoom"));
            Assert.IsTrue(settings.VoiceChatAppNames.Contains("teams"));
            Assert.IsTrue(settings.VoiceChatAppNames.Contains("slack"));
            Assert.IsTrue(settings.VoiceChatAppNames.Contains("meet"));
            Assert.IsTrue(settings.VoiceChatAppNames.Contains("skype"));
            Assert.IsTrue(settings.VoiceChatAppNames.Contains("webrtc"));

            Assert.NotNull(settings.TargetAppNames);
            Assert.AreEqual(0, settings.TargetAppNames.Count, "Default TargetAppNames should be empty (all non-voice sessions)");
        }

        private void Test_SmartDuckingSettings_ClampingAndDefensiveValidation()
        {
            var settings = new SmartDuckingSettings
            {
                VoiceChatAppNames = null!,
                TargetAppNames = null!,
                DuckedVolumePercent = -50,
                VoiceThreshold = -1.0f,
                FadeOutDurationMs = -100,
                SilenceCooldownMs = -200,
                FadeInDurationMs = -500
            };

            Assert.NotNull(settings.VoiceChatAppNames);
            Assert.NotNull(settings.TargetAppNames);
            Assert.AreEqual(0, settings.DuckedVolumePercent);
            Assert.AreEqual(0.001f, settings.VoiceThreshold);
            Assert.AreEqual(0, settings.FadeOutDurationMs);
            Assert.AreEqual(0, settings.SilenceCooldownMs);
            Assert.AreEqual(0, settings.FadeInDurationMs);

            settings.DuckedVolumePercent = 150;
            Assert.AreEqual(100, settings.DuckedVolumePercent);

            settings.VoiceThreshold = 5.0f;
            Assert.AreEqual(1.0f, settings.VoiceThreshold);

            settings.VoiceThreshold = float.NaN;
            Assert.AreEqual(0.03f, settings.VoiceThreshold);
        }

        private void Test_AppSettings_BackwardCompatibility_DeserializationWithoutSmartDuckingField()
        {
            string legacyJson = @"{
                ""SchemaVersion"": ""1.0.0"",
                ""General"": { ""PreventAutoHijack"": true },
                ""Profiles"": []
            }";

            var appSettings = JsonSerializer.Deserialize<AppSettings>(legacyJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            Assert.NotNull(appSettings);
            Assert.NotNull(appSettings!.SmartDucking);
            Assert.IsFalse(appSettings.SmartDucking.Enabled);
            Assert.AreEqual(20, appSettings.SmartDucking.DuckedVolumePercent);
            Assert.AreEqual(1500, appSettings.SmartDucking.SilenceCooldownMs);
            Assert.AreEqual(0.03f, appSettings.SmartDucking.VoiceThreshold);
        }

        private void Test_SettingsManager_RoundTripPersistence_AndCachedSettingsAccess()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"QAS_Test_{Guid.NewGuid():N}");
            try
            {
                var manager = new SettingsManager(tempDir);
                var settings = manager.CurrentSettings;
                settings.SmartDucking.Enabled = true;
                settings.SmartDucking.DuckedVolumePercent = 15;
                settings.SmartDucking.SilenceCooldownMs = 3000;
                settings.SmartDucking.TargetAppNames = ["spotify", "youtube"];

                manager.SaveSettings(settings);

                // Verify in-memory immediate cache update
                Assert.IsTrue(manager.CurrentSettings.SmartDucking.Enabled);
                Assert.AreEqual(15, manager.CurrentSettings.SmartDucking.DuckedVolumePercent);
                Assert.AreEqual(3000, manager.CurrentSettings.SmartDucking.SilenceCooldownMs);

                // Verify disk round-trip reload
                var reloaded = new SettingsManager(tempDir).LoadSettings();
                Assert.IsTrue(reloaded.SmartDucking.Enabled);
                Assert.AreEqual(15, reloaded.SmartDucking.DuckedVolumePercent);
                Assert.AreEqual(3000, reloaded.SmartDucking.SilenceCooldownMs);
                Assert.IsTrue(reloaded.SmartDucking.TargetAppNames.Contains("spotify"));
            }
            finally
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
        }

        #endregion

        #region Suite 2: Voice Activity Detection & Fading Curves

        private void Test_DuckingEngine_IdleState_SubThresholdVoice_DoesNotTriggerDucking()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings { Enabled = true, VoiceThreshold = 0.03f };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Simulate noise floor below threshold (0.02f <= 0.03f)
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.02f);

            Assert.IsFalse(engine.IsDuckingActive, "Engine should remain idle when voice peak is below threshold");
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);

            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify volume must remain untouched at 100%");
        }

        private void Test_DuckingEngine_SpeechDetection_AboveThreshold_TriggersFadeOut()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings { Enabled = true, VoiceThreshold = 0.03f };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Simulate speech activity above threshold (0.15f > 0.03f)
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.15f);

            Assert.IsTrue(engine.IsDuckingActive, "Engine should activate ducking when speech is detected");
            Assert.IsTrue(engine.CurrentState == DuckingState.FadingOut || engine.CurrentState == DuckingState.Ducked);
            Assert.AreEqual(100, engine.BaselineVolumes["spotify"], "Original 100% volume must be captured as baseline");
        }

        private void Test_DuckingEngine_FadeOutCurve_200ms_LinearAttenuationTo20Percent()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 200,
                DuckedVolumePercent = 20
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            mockSessions.ClearVolumeHistory();
            engine.TriggerFadeOutSync("spotify", startPercent: 100, targetPercent: 20, durationMs: 200);

            // Check that volume was progressively attenuated down to 20%
            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must reach exactly 20% at the end of fade-out");

            // Verify downward monotonic progression in history
            var history = mockSessions.VolumeHistory.Where(h => h.GroupKey == "spotify_session").ToList();
            Assert.IsTrue(history.Count >= 5, "Fade-out must execute multiple smooth interpolation steps");
            for (int i = 1; i < history.Count; i++)
            {
                Assert.IsTrue(history[i].Volume <= history[i - 1].Volume, "Volume must monotonically decrease during fade-out");
            }
        }

        private void Test_DuckingEngine_DuckedState_HoldingAtConfiguredLevel_WhileSpeechContinues()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings { Enabled = true, DuckedVolumePercent = 20, FadeOutDurationMs = 200 };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Trigger speech and step through entire 200ms fade-out
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.25f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.25f);

            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // Continuous speech over several simulated cycles
            for (int i = 0; i < 50; i++)
            {
                engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.10f + (i % 5) * 0.05f);
                Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);
                var session = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
                Assert.AreEqual(20, AudioMath.AmplitudeToPercent(session.Volume), "Volume must remain locked at 20% during continuous speech");
            }
        }

        #endregion

        #region Suite 3: Silence Cooldown & Restoration

        private void Test_DuckingEngine_SilenceCooldown_Initiates2000msTimer_OnVoiceDrop()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings { Enabled = true, DuckedVolumePercent = 20, SilenceCooldownMs = 2000, FadeOutDurationMs = 200 };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck to 20%
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // Voice drops to zero
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState, "Engine should enter SilenceCooldown on speech cessation");

            // Spotify volume remains ducked at 20% while cooldown is active
            var session = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(session.Volume));
        }

        private void Test_DuckingEngine_IntermittentSpeech_ResetsCooldownTimer()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings { Enabled = true, SilenceCooldownMs = 2000, FadeOutDurationMs = 200 };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck Spotify
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState);

            // Speech stops -> Cooldown begins
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // Advance 1500 ms (less than 2000 ms cooldown)
            engine.Step(TimeSpan.FromMilliseconds(1500), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);

            // Intermittent speech blip occurs!
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.12f);
            Assert.AreEqual(DuckingState.Ducked, engine.CurrentState, "Speech blip must reset cooldown back to Ducked state");

            // Advance another 1500 ms after speech stops again
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(1500), simulatedVoicePeak: 0.0f);

            // Since only 1500 ms elapsed since the blip, engine must NOT have faded in yet!
            Assert.AreEqual(DuckingState.SilenceCooldown, engine.CurrentState);
            var session = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(session.Volume), "Volume must still be ducked at 20%");
        }

        private void Test_DuckingEngine_FadeInCurve_500ms_SmoothRampBackToBaseline()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                SilenceCooldownMs = 2000,
                FadeOutDurationMs = 200,
                FadeInDurationMs = 500
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck -> Cooldown -> Full 2000 ms silence
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);

            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState, "Full cooldown expiration must transition to FadingIn");

            mockSessions.ClearVolumeHistory();
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            // Assert exact baseline restoration
            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify volume must fully restore to original 100% baseline");
            Assert.IsFalse(engine.IsDuckingActive, "IsDuckingActive must return false upon fade-in completion");
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
        }

        #endregion

        #region Suite 4: Interruption Handling & Manual Override (Fix F-13)

        private void Test_DuckingEngine_MidFadeInterruption_AbortsFadeIn_AndFadesOutFromCurrentLevel()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                SilenceCooldownMs = 2000,
                FadeOutDurationMs = 200,
                FadeInDurationMs = 500
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Reach FadingIn state
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            Assert.AreEqual(DuckingState.FadingIn, engine.CurrentState);

            // Advance fade-in by 250 ms (interpolated to ~60%)
            engine.Step(TimeSpan.FromMilliseconds(250), simulatedVoicePeak: 0.0f);
            var midSession = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            int midVolume = AudioMath.AmplitudeToPercent(midSession.Volume);
            Assert.IsTrue(midVolume >= 55 && midVolume <= 65, $"Mid-fade volume should be ~60%, got {midVolume}%");

            // Speech abruptly resumes mid-fade!
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.20f);

            Assert.AreEqual(DuckingState.FadingOut, engine.CurrentState, "Mid-fade speech must abort fade-in and transition to FadingOut");

            // Verify that new fade-out begins from current ~60% level down to 20% (must not jump upwards!)
            var preFadeSession = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.IsTrue(AudioMath.AmplitudeToPercent(preFadeSession.Volume) <= midVolume + 2, "Must not jump upwards upon interruption");

            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.20f);
            var finalSession = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(finalSession.Volume), "Must smoothly reach 20% ducked level");
        }

        private void Test_DuckingEngine_UserManualVolumeAdjustment_UpdatesStoredBaseline_FixF13()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f); // Initial 100%

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                SilenceCooldownMs = 2000,
                FadeOutDurationMs = 200,
                FadeInDurationMs = 500
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Duck Spotify to 20%
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.25f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.25f);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // User manually adjusts Spotify volume slider to 65% via Flyout or Volume Mixer while ducked
            mockSessions.SetSessionVolume("spotify_session", AudioMath.PercentToAmplitude(65));

            // Engine's OnSessionVolumeChanged should intercept this and update stored baseline to 65% (Fix F-13)
            Assert.AreEqual(65, engine.BaselineVolumes["spotify"], "Stored baseline must update to 65% reflecting user manual intention");

            // Speech stops, cooldown elapses, fade-in restores
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(2000), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(500), simulatedVoicePeak: 0.0f);

            // Verify Spotify restores to 65% (user intention), NOT obsolete 100%!
            var restoredSession = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(65, AudioMath.AmplitudeToPercent(restoredSession.Volume), "Spotify must restore to user's new intention of 65% (Fix F-13)");
        }

        private void Test_DuckingEngine_TargetAppFiltering_ExplicitTargetAppList()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);
            mockSessions.AddSession("chrome_session", 3001, "chrome", volume: 1.0f);

            // Target ONLY Spotify
            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 200,
                TargetAppNames = ["spotify"]
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.35f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.35f);

            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            var chrome = mockSessions.GetActiveSessions().First(s => s.ProcessName == "chrome");

            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify is in target list, so it must be ducked to 20%");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(chrome.Volume), "Chrome is NOT in target list, so it must remain at 100%");
        }

        private void Test_DuckingEngine_TargetAppFiltering_EmptyTargetList_DucksAllNonVoiceApps()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);
            mockSessions.AddSession("game_session", 3001, "game", volume: 0.8f);

            // Empty target list = duck all non-voice sessions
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

            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            var game = mockSessions.GetActiveSessions().First(s => s.ProcessName == "game");
            var discord = mockSessions.GetActiveSessions().First(s => s.ProcessName == "discord");

            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must be ducked");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(game.Volume), "Game must be ducked");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(discord.Volume), "Discord is voice chat app, so it must NOT be ducked");
        }

        private void Test_DuckingEngine_ExcludesVoiceChatAppsAndSystemSoundsFromDucking()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("teams_session", 1001, "teams", volume: 1.0f);
            mockSessions.AddSession("sys_session", 1002, "#systemsounds", volume: 1.0f);
            mockSessions.AddSession("qas_session", 1003, "QuickAudioSwitcher", volume: 1.0f);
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

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.40f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.40f);

            var teams = mockSessions.GetActiveSessions().First(s => s.ProcessName == "teams");
            var sys = mockSessions.GetActiveSessions().First(s => s.ProcessName == "#systemsounds");
            var qas = mockSessions.GetActiveSessions().First(s => s.ProcessName == "QuickAudioSwitcher");
            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");

            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(teams.Volume), "Teams must be excluded from ducking");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(sys.Volume), "System sounds must be excluded from ducking");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(qas.Volume), "QAS itself must be excluded from ducking");
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must be ducked");
        }

        #endregion

        #region Suite 5: Stress, Concurrency & Edge Cases

        private void Test_DuckingEngine_TargetAppInitiallyBelowDuckedLevel_DoesNotAmplify()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("quiet_app_session", 2001, "quiet_app", volume: AudioMath.PercentToAmplitude(10)); // Initial 10%

            var settings = new SmartDuckingSettings { Enabled = true, DuckedVolumePercent = 20, FadeOutDurationMs = 200 };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(200), simulatedVoicePeak: 0.30f);

            var quietApp = mockSessions.GetActiveSessions().First(s => s.ProcessName == "quiet_app");
            Assert.AreEqual(10, AudioMath.AmplitudeToPercent(quietApp.Volume), "Ducking must NEVER amplify an app initially below ducked level");
        }

        private void Test_DuckingEngine_RapidVoiceActivityOscillation_Stress()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 20,
                SilenceCooldownMs = 50,
                FadeInDurationMs = 20
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            // Toggle voice speech/silence rapidly 200 times at high frequency
            for (int i = 0; i < 200; i++)
            {
                bool speech = (i % 2 == 0);
                engine.Step(TimeSpan.FromMilliseconds(5), speech ? 0.40f : 0.0f);
            }

            // Engine must remain responsive without deadlocks
            Assert.IsTrue(engine.IsRunning);
            var session = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            int finalVol = AudioMath.AmplitudeToPercent(session.Volume);
            Assert.IsTrue(finalVol >= 20 && finalVol <= 100, $"Volume must stay within bounds, got {finalVol}%");
        }

        private void Test_DuckingEngine_VoiceAppTerminatedMidDucking_ReleasesGracefully()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                FadeOutDurationMs = 100,
                SilenceCooldownMs = 100,
                FadeInDurationMs = 100
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);
            Assert.IsTrue(engine.IsDuckingActive);

            // Voice chat app closes (session peak drops to 0)
            mockSessions.SetSessionPeakValue("discord_session", 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.0f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f); // Cooldown elapses
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.0f); // FadeIn completes

            // Engine should gracefully release ducking and restore Spotify to 100%
            var spotify = mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify");
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(spotify.Volume), "Spotify must restore to 100% when voice app closes");
            Assert.IsFalse(engine.IsDuckingActive);
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
        }

        private void Test_DuckingEngine_DynamicSettingsUpdate_WhileEngineRunning()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 1001, "discord", volume: 1.0f);
            mockSessions.AddSession("spotify_session", 2001, "spotify", volume: 1.0f);

            var settings = new SmartDuckingSettings
            {
                Enabled = true,
                DuckedVolumePercent = 20,
                FadeOutDurationMs = 100
            };
            using var engine = new SmartDuckingEngine(mockSessions, settings: settings);
            engine.Start();

            engine.Step(TimeSpan.FromMilliseconds(25), simulatedVoicePeak: 0.30f);
            engine.Step(TimeSpan.FromMilliseconds(100), simulatedVoicePeak: 0.30f);
            Assert.AreEqual(20, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // Dynamically update DuckedVolumePercent to 10%
            engine.UpdateSettings(new SmartDuckingSettings { Enabled = true, DuckedVolumePercent = 10 });
            Assert.AreEqual(10, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));

            // Dynamically disable ducking completely
            engine.UpdateSettings(new SmartDuckingSettings { Enabled = false });

            // Disabling must restore baseline and halt
            Assert.AreEqual(100, AudioMath.AmplitudeToPercent(mockSessions.GetActiveSessions().First(s => s.ProcessName == "spotify").Volume));
            Assert.IsFalse(engine.IsDuckingActive);
            Assert.AreEqual(DuckingState.Idle, engine.CurrentState);
        }

        #endregion
    }
}
