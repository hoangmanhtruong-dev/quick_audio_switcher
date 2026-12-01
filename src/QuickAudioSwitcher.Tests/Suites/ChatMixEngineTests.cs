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
    public class ChatMixEngineTests : ITestSuite
    {
        public string Name => "ChatMixEngine";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_ChatMix_DefaultState_Center_Inactive", Test_ChatMix_DefaultState_Center_Inactive);
            registry.Add("Test_ChatMix_BalanceBoundsClamping", Test_ChatMix_BalanceBoundsClamping);
            registry.Add("Test_ChatMix_CubicCurve_Milestones", Test_ChatMix_CubicCurve_Milestones);
            registry.Add("Test_ChatMix_EventFired_OnBalanceChange", Test_ChatMix_EventFired_OnBalanceChange);
            registry.Add("Test_ChatMix_BaseVolumePreserved_WithTransient", Test_ChatMix_BaseVolumePreserved_WithTransient);
            registry.Add("Test_ChatMix_NudgeAndReset_Idempotency", Test_ChatMix_NudgeAndReset_Idempotency);
            registry.Add("Test_ChatMix_CustomAppTagging", Test_ChatMix_CustomAppTagging);
            registry.Add("Test_ChatMix_BuiltInVoiceChatApps_Recognition", Test_ChatMix_BuiltInVoiceChatApps_Recognition);
            registry.Add("Test_ChatMix_ExternalVolumeAdjustment_InfersBaseline", Test_ChatMix_ExternalVolumeAdjustment_InfersBaseline);
            registry.Add("Test_ChatMix_DynamicSessionAddition", Test_ChatMix_DynamicSessionAddition);
            registry.Add("Test_ChatMix_Dispose_RestoresVolumes", Test_ChatMix_Dispose_RestoresVolumes);
            registry.Add("Test_ChatMix_Concurrency_Stress", Test_ChatMix_Concurrency_Stress);
            registry.Add("Test_ChatMix_StaMta_LockInversion_NoDeadlock", Test_ChatMix_StaMta_LockInversion_NoDeadlock);
        }

        private void Test_ChatMix_DefaultState_Center_Inactive()
        {
            var mockSessions = new MockAudioSessionService();
            using var engine = new ChatMixEngine(mockSessions);

            Assert.AreEqual(0.0f, engine.Balance, "Default balance must be 0.0f");
            Assert.IsFalse(engine.IsActive, "Engine must be inactive when balance is 0.0f");
            Assert.AreEqual(1.0f, engine.CurrentState.GameVolumeScale, "Default GameVolumeScale must be 1.0f");
            Assert.AreEqual(1.0f, engine.CurrentState.ChatVolumeScale, "Default ChatVolumeScale must be 1.0f");
        }

        private void Test_ChatMix_BalanceBoundsClamping()
        {
            var mockSessions = new MockAudioSessionService();
            using var engine = new ChatMixEngine(mockSessions);

            // Underflow clamp
            engine.SetBalance(-2.5f);
            Assert.AreEqual(-1.0f, engine.Balance, "Balance must be clamped to -1.0f on underflow");
            Assert.IsTrue(engine.IsActive, "Engine must be active when balance is clamped to -1.0f");
            Assert.AreEqual(1.0f, engine.CurrentState.GameVolumeScale, "Game volume scale must be 1.0f at -1.0f");
            Assert.AreEqual(0.0f, engine.CurrentState.ChatVolumeScale, "Chat volume scale must be 0.0f at -1.0f");

            // Overflow clamp
            engine.SetBalance(3.0f);
            Assert.AreEqual(1.0f, engine.Balance, "Balance must be clamped to +1.0f on overflow");
            Assert.IsTrue(engine.IsActive, "Engine must be active when balance is clamped to +1.0f");
            Assert.AreEqual(0.0f, engine.CurrentState.GameVolumeScale, "Game volume scale must be 0.0f at +1.0f");
            Assert.AreEqual(1.0f, engine.CurrentState.ChatVolumeScale, "Chat volume scale must be 1.0f at +1.0f");

            // NaN / Infinity handling
            engine.SetBalance(float.NaN);
            Assert.AreEqual(0.0f, engine.Balance, "NaN balance must fallback to 0.0f");
            Assert.IsFalse(engine.IsActive, "Engine must be inactive after NaN fallback");

            engine.SetBalance(float.PositiveInfinity);
            Assert.AreEqual(0.0f, engine.Balance, "Infinity balance must fallback to 0.0f");

            // Valid within bounds
            engine.SetBalance(-0.4f);
            Assert.AreApproximatelyEqual(-0.4f, engine.Balance, 1e-3f, "Valid balance must be preserved");
            Assert.IsTrue(engine.IsActive, "Engine must be active when balance is non-zero");
        }

        private void Test_ChatMix_CubicCurve_Milestones()
        {
            // Static calculation tests
            // 1. Center 0.0f -> 1.0 / 1.0
            var (game0, chat0) = ChatMixEngine.CalculateScales(0.0f);
            Assert.AreApproximatelyEqual(1.0f, game0, 1e-4f, "Game scale at 0.0 must be 1.0");
            Assert.AreApproximatelyEqual(1.0f, chat0, 1e-4f, "Chat scale at 0.0 must be 1.0");

            // 2. -0.5f -> Game 1.0, Chat (1 - 0.5)^3 = 0.125
            var (gameNeg05, chatNeg05) = ChatMixEngine.CalculateScales(-0.5f);
            Assert.AreApproximatelyEqual(1.0f, gameNeg05, 1e-4f, "Game scale at -0.5 must be 1.0");
            Assert.AreApproximatelyEqual(0.125f, chatNeg05, 1e-4f, "Chat scale at -0.5 must be 0.125");

            // 3. +0.5f -> Game (1 - 0.5)^3 = 0.125, Chat 1.0
            var (gamePos05, chatPos05) = ChatMixEngine.CalculateScales(0.5f);
            Assert.AreApproximatelyEqual(0.125f, gamePos05, 1e-4f, "Game scale at +0.5 must be 0.125");
            Assert.AreApproximatelyEqual(1.0f, chatPos05, 1e-4f, "Chat scale at +0.5 must be 1.0");

            // 4. -1.0f -> Game 1.0, Chat 0.0
            var (gameNeg1, chatNeg1) = ChatMixEngine.CalculateScales(-1.0f);
            Assert.AreApproximatelyEqual(1.0f, gameNeg1, 1e-4f, "Game scale at -1.0 must be 1.0");
            Assert.AreApproximatelyEqual(0.0f, chatNeg1, 1e-4f, "Chat scale at -1.0 must be 0.0");

            // 5. +1.0f -> Game 0.0, Chat 1.0
            var (gamePos1, chatPos1) = ChatMixEngine.CalculateScales(1.0f);
            Assert.AreApproximatelyEqual(0.0f, gamePos1, 1e-4f, "Game scale at +1.0 must be 0.0");
            Assert.AreApproximatelyEqual(1.0f, chatPos1, 1e-4f, "Chat scale at +1.0 must be 1.0");

            // 6. Intermediate -0.2f -> Chat = (1 - 0.2)^3 = 0.8^3 = 0.512
            var (gameNeg02, chatNeg02) = ChatMixEngine.CalculateScales(-0.2f);
            Assert.AreApproximatelyEqual(1.0f, gameNeg02, 1e-4f);
            Assert.AreApproximatelyEqual(0.512f, chatNeg02, 1e-4f, "Chat scale at -0.2 must be 0.512");

            // 7. Intermediate +0.2f -> Game = (1 - 0.2)^3 = 0.8^3 = 0.512
            var (gamePos02, chatPos02) = ChatMixEngine.CalculateScales(0.2f);
            Assert.AreApproximatelyEqual(0.512f, gamePos02, 1e-4f, "Game scale at +0.2 must be 0.512");
            Assert.AreApproximatelyEqual(1.0f, chatPos02, 1e-4f);

            // Test through engine instance state
            var mockSessions = new MockAudioSessionService();
            using var engine = new ChatMixEngine(mockSessions);
            engine.SetBalance(-0.5f);
            Assert.AreApproximatelyEqual(1.0f, engine.CurrentState.GameVolumeScale, 1e-4f);
            Assert.AreApproximatelyEqual(0.125f, engine.CurrentState.ChatVolumeScale, 1e-4f);
        }

        private void Test_ChatMix_EventFired_OnBalanceChange()
        {
            var mockSessions = new MockAudioSessionService();
            using var engine = new ChatMixEngine(mockSessions);

            int eventCount = 0;
            ChatMixState? lastState = null;
            engine.BalanceChanged += (s, state) =>
            {
                eventCount++;
                lastState = state;
            };

            engine.SetBalance(-0.5f);
            Assert.AreEqual(1, eventCount, "BalanceChanged must fire once when balance changes");
            Assert.NotNull(lastState);
            Assert.AreApproximatelyEqual(-0.5f, lastState!.Balance, 1e-3f);
            Assert.AreApproximatelyEqual(0.125f, lastState.ChatVolumeScale, 1e-3f);
            Assert.IsTrue(lastState.IsActive, "State must indicate active");

            // Setting to the exact same value should not fire event again
            engine.SetBalance(-0.5f);
            Assert.AreEqual(1, eventCount, "BalanceChanged should not fire if balance did not change");
        }

        private void Test_ChatMix_BaseVolumePreserved_WithTransient()
        {
            var mockSessions = new MockAudioSessionService();
            // Add a game session and a discord chat session
            mockSessions.AddSession("game_session", 1001, "cyberpunk2077.exe", volume: 0.80f);
            mockSessions.AddSession("discord_session", 1002, "discord.exe", volume: 0.60f);

            using var engine = new ChatMixEngine(mockSessions);

            // 1. Shift balance to -0.5f (prioritize game, duck chat)
            engine.SetBalance(-0.5f);

            Assert.IsTrue(mockSessions.LastSetVolumeIsTransient == true, "Volume adjustments must be marked as transient");

            var gameSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "game_session");
            var chatSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "discord_session");

            // Game scale is 1.0f -> 0.80 * 1.0 = 0.80f
            Assert.AreApproximatelyEqual(0.80f, gameSession.Volume, 1e-3f, "Game session volume should remain at base (0.80)");
            // Chat scale is 0.125f -> 0.60 * 0.125 = 0.075f
            Assert.AreApproximatelyEqual(0.075f, chatSession.Volume, 1e-3f, "Chat session volume should scale to 0.075");

            // 2. Shift balance to +0.5f (prioritize chat, duck game)
            engine.SetBalance(0.5f);

            gameSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "game_session");
            chatSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "discord_session");

            // Game scale is 0.125f -> 0.80 * 0.125 = 0.10f
            Assert.AreApproximatelyEqual(0.10f, gameSession.Volume, 1e-3f, "Game session volume should scale to 0.10");
            // Chat scale is 1.0f -> 0.60 * 1.0 = 0.60f
            Assert.AreApproximatelyEqual(0.60f, chatSession.Volume, 1e-3f, "Chat session volume should restore to 0.60");

            // 3. Reset back to center
            engine.Reset();

            gameSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "game_session");
            chatSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "discord_session");

            Assert.AreApproximatelyEqual(0.80f, gameSession.Volume, 1e-3f, "Game base volume must be completely preserved after Reset");
            Assert.AreApproximatelyEqual(0.60f, chatSession.Volume, 1e-3f, "Chat base volume must be completely preserved after Reset");
            Assert.IsFalse(engine.IsActive, "Engine must be inactive after Reset");
        }

        private void Test_ChatMix_NudgeAndReset_Idempotency()
        {
            var mockSessions = new MockAudioSessionService();
            using var engine = new ChatMixEngine(mockSessions);

            Assert.AreEqual(0.0f, engine.Balance);

            // Nudge positive
            engine.Nudge(0.05f);
            Assert.AreApproximatelyEqual(0.05f, engine.Balance, 1e-3f, "Nudge by +0.05f should set balance to 0.05");

            engine.Nudge(0.05f);
            Assert.AreApproximatelyEqual(0.10f, engine.Balance, 1e-3f, "Second nudge should accumulate to 0.10");

            // Nudge negative
            engine.Nudge(-0.25f);
            Assert.AreApproximatelyEqual(-0.15f, engine.Balance, 1e-3f, "Negative nudge should subtract balance");

            // Large nudge to hit bounds
            engine.Nudge(-2.0f);
            Assert.AreEqual(-1.0f, engine.Balance, "Nudge past -1.0f must clamp at -1.0f");

            // Repeated resets should be idempotent
            engine.Reset();
            Assert.AreEqual(0.0f, engine.Balance, "First Reset should set 0.0f");
            Assert.IsFalse(engine.IsActive);

            engine.Reset();
            Assert.AreEqual(0.0f, engine.Balance, "Second Reset should safely keep 0.0f");
            Assert.IsFalse(engine.IsActive);
        }

        private void Test_ChatMix_CustomAppTagging()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("guilded_session", 2001, "guilded.exe", volume: 1.0f);

            using var engine = new ChatMixEngine(mockSessions);

            // Unknown app should default to not being a chat app
            Assert.IsFalse(engine.IsChatApp("guilded.exe"), "guilded.exe should not be a chat app by default");
            Assert.IsFalse(engine.IsChatApp("guilded"), "guilded should not be a chat app by default");

            // Set balance to -0.5f (chat ducked). Guilded is treated as game/media, so it remains 1.0f
            engine.SetBalance(-0.5f);
            var session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "guilded_session");
            Assert.AreApproximatelyEqual(1.0f, session.Volume, 1e-3f, "Guilded should receive game scale initially");

            // Register custom chat app
            engine.RegisterCustomChatApp("Guilded.exe");
            Assert.IsTrue(engine.IsChatApp("guilded.exe"), "guilded.exe must now be recognized as chat app");
            Assert.IsTrue(engine.IsChatApp("GUILDED"), "recognition must be case-insensitive");

            // Volume should automatically re-apply with chat scaling (0.125f)
            session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "guilded_session");
            Assert.AreApproximatelyEqual(0.125f, session.Volume, 1e-3f, "Guilded should now receive chat ducking (0.125f)");

            // Override back to custom game app
            engine.RegisterCustomGameApp("guilded");
            Assert.IsFalse(engine.IsChatApp("guilded.exe"), "guilded should now be classified as game app");

            session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "guilded_session");
            Assert.AreApproximatelyEqual(1.0f, session.Volume, 1e-3f, "Guilded should restore to game scale (1.0f)");
        }

        private void Test_ChatMix_BuiltInVoiceChatApps_Recognition()
        {
            var mockSessions = new MockAudioSessionService();
            using var engine = new ChatMixEngine(mockSessions);

            string[] builtInApps =
            [
                "discord.exe", "DiscordCanary.exe", "discordptb",
                "teams.exe", "ms-teams.exe", "msteams.exe",
                "zoom.exe", "slack.exe", "telegram.exe",
                "ts3client_win64.exe", "ts3client_win32.exe", "teamspeak.exe",
                "skype.exe", "element.exe", "whatsapp.exe", "viber.exe", "line.exe"
            ];

            foreach (var app in builtInApps)
            {
                Assert.IsTrue(engine.IsChatApp(app), $"App '{app}' must be recognized as built-in voice chat app");
            }

            Assert.IsFalse(engine.IsChatApp("chrome.exe"), "chrome.exe is not a chat app");
            Assert.IsFalse(engine.IsChatApp("spotify.exe"), "spotify.exe is not a chat app");
            Assert.IsFalse(engine.IsChatApp("cs2.exe"), "cs2.exe is not a chat app");
            Assert.IsFalse(engine.IsChatApp(null), "null process name should return false");
            Assert.IsFalse(engine.IsChatApp(""), "empty process name should return false");
        }

        private void Test_ChatMix_ExternalVolumeAdjustment_InfersBaseline()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 3001, "discord.exe", volume: 0.80f);

            using var engine = new ChatMixEngine(mockSessions);

            // Shift balance to -0.5f -> Chat scale is 0.125f
            engine.SetBalance(-0.5f);
            var session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "discord_session");
            Assert.AreApproximatelyEqual(0.10f, session.Volume, 1e-3f, "0.80 * 0.125 = 0.10");

            // User manually adjusts discord volume to 0.05f via Windows volume mixer
            // Simulate external event from session service
            mockSessions.SetSessionVolume("discord_session", 0.05f, isTransient: false);

            // Engine infers baseline = 0.05 / 0.125 = 0.40
            // When user resets ChatMix, volume should restore to inferred baseline (0.40)
            engine.Reset();

            session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "discord_session");
            Assert.AreApproximatelyEqual(0.40f, session.Volume, 1e-2f, "Baseline should restore to user's intended base volume (0.40)");
        }

        private void Test_ChatMix_DynamicSessionAddition()
        {
            var mockSessions = new MockAudioSessionService();
            using var engine = new ChatMixEngine(mockSessions);

            // Set balance to +0.5f (prioritize chat, duck game to 0.125)
            engine.SetBalance(0.5f);

            // A new game session starts while ChatMix is active
            mockSessions.AddSession("new_game", 4001, "valorant.exe", volume: 1.0f);

            var gameSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "new_game");
            Assert.AreApproximatelyEqual(0.125f, gameSession.Volume, 1e-3f, "Newly launched game should immediately be scaled down to 0.125");

            // Resetting restores it to 1.0f
            engine.Reset();
            gameSession = mockSessions.GetActiveSessions().First(s => s.GroupKey == "new_game");
            Assert.AreApproximatelyEqual(1.0f, gameSession.Volume, 1e-3f, "Game session restored to full baseline");
        }

        private void Test_ChatMix_Dispose_RestoresVolumes()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("discord_session", 5001, "discord.exe", volume: 0.80f);

            var engine = new ChatMixEngine(mockSessions);
            engine.SetBalance(-0.5f);

            var session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "discord_session");
            Assert.AreApproximatelyEqual(0.10f, session.Volume, 1e-3f);

            // Disposing should reset volumes back to baseline
            engine.Dispose();

            session = mockSessions.GetActiveSessions().First(s => s.GroupKey == "discord_session");
            Assert.AreApproximatelyEqual(0.80f, session.Volume, 1e-3f, "Disposing ChatMixEngine must restore base session volume");
        }

        private void Test_ChatMix_Concurrency_Stress()
        {
            var mockSessions = new MockAudioSessionService();
            mockSessions.AddSession("game_session", 6001, "game.exe", volume: 1.0f);
            mockSessions.AddSession("chat_session", 6002, "discord.exe", volume: 1.0f);

            using var engine = new ChatMixEngine(mockSessions);

            Parallel.For(0, 50, i =>
            {
                if (i % 4 == 0)
                {
                    engine.SetBalance((i % 20 - 10) / 10.0f);
                }
                else if (i % 4 == 1)
                {
                    engine.Nudge(0.05f);
                }
                else if (i % 4 == 2)
                {
                    engine.RegisterCustomChatApp($"app_{i}.exe");
                }
                else
                {
                    engine.Reset();
                }
            });

            // Ensure state is valid after concurrency
            Assert.InRange(engine.Balance, -1.0f, 1.0f);
            Assert.InRange(engine.CurrentState.GameVolumeScale, 0.0f, 1.0f);
            Assert.InRange(engine.CurrentState.ChatVolumeScale, 0.0f, 1.0f);
        }

        private void Test_ChatMix_StaMta_LockInversion_NoDeadlock()
        {
            var sessionService = new LockInversionAudioSessionService();
            using var engine = new ChatMixEngine(sessionService);

            const int staIterations = 400;
            const int mtaThreadCount = 3;
            const int mtaIterationsPerThread = 400;

            using var startGate = new ManualResetEventSlim(false);
            using var doneSignal = new CountdownEvent(1 + mtaThreadCount);
            Exception? threadError = null;

            var staThread = new Thread(() =>
            {
                try
                {
                    startGate.Wait();
                    for (int i = 0; i < staIterations; i++)
                    {
                        float balance = ((i % 21) - 10) / 10.0f;
                        engine.SetBalance(balance);
                    }
                }
                catch (Exception ex)
                {
                    Interlocked.CompareExchange(ref threadError, ex, null);
                }
                finally
                {
                    doneSignal.Signal();
                }
            })
            {
                IsBackground = true,
                Name = "ChatMix-STA-Stress"
            };
            staThread.TrySetApartmentState(ApartmentState.STA);

            var mtaThreads = new Thread[mtaThreadCount];
            for (int t = 0; t < mtaThreadCount; t++)
            {
                int threadIndex = t;
                var mtaThread = new Thread(() =>
                {
                    try
                    {
                        startGate.Wait();
                        for (int i = 0; i < mtaIterationsPerThread; i++)
                        {
                            if ((i + threadIndex) % 2 == 0)
                            {
                                float vol = ((i % 10) + 1) / 10.0f;
                                sessionService.FireExternalVolumeChanged(
                                    i % 2 == 0 ? "game_session" : "discord_session",
                                    vol);
                            }
                            else
                            {
                                sessionService.FireSessionsChanged();
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Interlocked.CompareExchange(ref threadError, ex, null);
                    }
                    finally
                    {
                        doneSignal.Signal();
                    }
                })
                {
                    IsBackground = true,
                    Name = $"ChatMix-MTA-Stress-{t}"
                };
                mtaThread.TrySetApartmentState(ApartmentState.MTA);
                mtaThreads[t] = mtaThread;
            }

            staThread.Start();
            foreach (var mta in mtaThreads)
            {
                mta.Start();
            }

            startGate.Set();

            bool completed = doneSignal.Wait(TimeSpan.FromSeconds(10));
            Assert.IsTrue(completed, "Deadlock detected between ChatMixEngine._syncLock and AudioSessionService._refreshLock.");
            Assert.IsTrue(threadError == null, $"Unexpected exception during stress test: {threadError}");
            Assert.InRange(engine.Balance, -1.0f, 1.0f);
        }

        private sealed class LockInversionAudioSessionService : IAudioSessionService
        {
            private readonly object _refreshLock = new();
            private readonly List<AudioSessionGroupInfo> _sessions =
            [
                new("game_session", 1001, "game.exe", "game.exe", null, 0.8f, false, 0.0f),
                new("discord_session", 1002, "discord.exe", "discord.exe", null, 0.6f, false, 0.0f)
            ];

            public event EventHandler? SessionsChanged;
            public event EventHandler<(string GroupKey, float Volume, bool IsMuted)>? SessionVolumeChanged;

            public IReadOnlyList<AudioSessionGroupInfo> GetActiveSessions()
            {
                lock (_refreshLock)
                {
                    return _sessions.ToList();
                }
            }

            public AudioSessionGroupInfo? GetSessionByProcessId(int processId)
            {
                lock (_refreshLock)
                {
                    return _sessions.FirstOrDefault(s => s.PrimaryProcessId == processId);
                }
            }

            public void SetSessionVolume(string groupKey, float volumeLinear, bool isTransient = false)
            {
                float clamped = Math.Clamp(volumeLinear, 0.0f, 1.0f);
                lock (_refreshLock)
                {
                    for (int i = 0; i < _sessions.Count; i++)
                    {
                        if (string.Equals(_sessions[i].GroupKey, groupKey, StringComparison.OrdinalIgnoreCase))
                        {
                            _sessions[i] = _sessions[i] with { Volume = clamped };
                            break;
                        }
                    }
                }
            }

            public void FireExternalVolumeChanged(string groupKey, float volume)
            {
                lock (_refreshLock)
                {
                    SessionVolumeChanged?.Invoke(this, (groupKey, volume, false));
                }
            }

            public void FireSessionsChanged()
            {
                lock (_refreshLock)
                {
                    SessionsChanged?.Invoke(this, EventArgs.Empty);
                }
            }

            public void SetSessionMute(string groupKey, bool isMuted) { }
            public void AdjustSessionVolumeByProcessId(int processId, float deltaPercent) { }
            public void StartPeakMonitoring() { }
            public void StopPeakMonitoring() { }
            public void Dispose() { }
        }
    }
}
