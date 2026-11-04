using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class ProfileManagerTests : ITestSuite
    {
        public string Name => "ProfileManagerTests";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_ProfileManager_InitialLoad_WithInitialProfiles_SetsActiveProfile", Test_InitialLoad_WithInitialProfiles_SetsActiveProfile);
            registry.Add("Test_ProfileManager_InitialLoad_FromSettingsManager_LoadsAndSetsActiveProfile", Test_InitialLoad_FromSettingsManager_LoadsAndSetsActiveProfile);
            registry.Add("Test_ProfileManager_AddProfile_AssignsActiveIfNone_And_Persists", Test_AddProfile_AssignsActiveIfNone_And_Persists);
            registry.Add("Test_ProfileManager_AddProfile_ThrowsArgumentNullException_OnNull", Test_AddProfile_ThrowsArgumentNullException_OnNull);
            registry.Add("Test_ProfileManager_AddProfile_ThrowsArgumentException_OnEmptyOrWhitespaceId", Test_AddProfile_ThrowsArgumentException_OnEmptyOrWhitespaceId);
            registry.Add("Test_ProfileManager_AddProfile_ThrowsInvalidOperationException_OnDuplicateId", Test_AddProfile_ThrowsInvalidOperationException_OnDuplicateId);
            registry.Add("Test_ProfileManager_UpdateProfile_UpdatesFields_And_RefreshesActive", Test_UpdateProfile_UpdatesFields_And_RefreshesActive);
            registry.Add("Test_ProfileManager_UpdateProfile_ThrowsKeyNotFoundException_WhenMissing", Test_UpdateProfile_ThrowsKeyNotFoundException_WhenMissing);
            registry.Add("Test_ProfileManager_UpdateProfile_ThrowsArgumentNullException_OnNull", Test_UpdateProfile_ThrowsArgumentNullException_OnNull);
            registry.Add("Test_ProfileManager_UpdateProfile_ThrowsArgumentException_OnEmptyId", Test_UpdateProfile_ThrowsArgumentException_OnEmptyId);
            registry.Add("Test_ProfileManager_DeleteProfile_RemovesAndFallbackToFirstActive", Test_DeleteProfile_RemovesAndFallbackToFirstActive);
            registry.Add("Test_ProfileManager_DeleteProfile_NonExistent_SafeNoOp", Test_DeleteProfile_NonExistent_SafeNoOp);
            registry.Add("Test_ProfileManager_GetProfile_ReturnsProfileOrNull", Test_GetProfile_ReturnsProfileOrNull);
            registry.Add("Test_ProfileManager_ActivateProfile_ValidEndpoints_AppliesEndpointsAndVolumesAndUnmute", Test_ActivateProfile_ValidEndpoints_AppliesEndpointsAndVolumesAndUnmute);
            registry.Add("Test_ProfileManager_ActivateProfile_MissingOrEmptyEndpoints_HandledGracefully", Test_ActivateProfile_MissingOrEmptyEndpoints_HandledGracefully);
            registry.Add("Test_ProfileManager_ActivateProfile_NonExistentId_ReturnsFalse", Test_ActivateProfile_NonExistentId_ReturnsFalse);
            registry.Add("Test_ProfileManager_ActivateProfile_Under200ms", Test_ActivateProfile_Under200ms);
            registry.Add("Test_ProfileManager_ActivateNextProfile_ModuloWrapAround", Test_ActivateNextProfile_ModuloWrapAround);
            registry.Add("Test_ProfileManager_ActivateNextProfile_EmptyList_ReturnsFalse", Test_ActivateNextProfile_EmptyList_ReturnsFalse);
            registry.Add("Test_ProfileManager_ActivateNextProfile_SingleProfile_StaysOnProfile", Test_ActivateNextProfile_SingleProfile_StaysOnProfile);
            registry.Add("Test_ProfileManager_EventSubscriberException_DoesNotCrashManager", Test_EventSubscriberException_DoesNotCrashManager);
            registry.Add("Test_ProfileManager_PerAppVolume_And_RoutingOverrides_Applied", Test_PerAppVolume_And_RoutingOverrides_Applied);
            registry.Add("Test_ProfileManager_Persistence_FullReloadAcrossInstances", Test_Persistence_FullReloadAcrossInstances);
            registry.Add("Test_ProfileManager_RapidCycling500Times_Latency_And_Consistency", Test_RapidCycling500Times_Latency_And_Consistency);
            registry.Add("Test_ProfileManager_ConcurrencyStress_ParallelAddUpdateActivate", Test_ConcurrencyStress_ParallelAddUpdateActivate);
            registry.Add("Test_ProfileManager_PerAppMuteOverrides_Applied", Test_PerAppMuteOverrides_Applied);
            registry.Add("Test_ProfileManager_PerAppVolume_Mute_And_RoutingOverrides_Coexist", Test_PerAppVolume_Mute_And_RoutingOverrides_Coexist);
            registry.Add("Test_ProfileManager_PerAppMuteOverrides_ExceptionInSessionService_HandledGracefully", Test_PerAppMuteOverrides_ExceptionInSessionService_HandledGracefully);
            registry.Add("Test_ProfileManager_PerAppMuteOverrides_Boundary_NullAndEmpty", Test_PerAppMuteOverrides_Boundary_NullAndEmpty);
            registry.Add("Test_ProfileManager_PerAppMuteOverrides_Persistence_FullReload", Test_PerAppMuteOverrides_Persistence_FullReload);
            registry.Add("Test_ProfileManager_ConcurrentDeletion_DuringActivation_DoesNotResurrect", Test_ConcurrentDeletion_DuringActivation_DoesNotResurrect);
            registry.Add("Test_ProfileManager_ConcurrentActivations_OutdatedDoesNotClobberNewer", Test_ConcurrentActivations_OutdatedDoesNotClobberNewer);
        }

        private static AudioDeviceInfo CreateRenderDevice(string id, string name) =>
            new(id, name, name, EDataFlow.eRender, DeviceState.Active, false, false, 0.7f, false, false, null, "Speaker");

        private static AudioDeviceInfo CreateCaptureDevice(string id, string name) =>
            new(id, name, name, EDataFlow.eCapture, DeviceState.Active, false, false, 0.9f, false, false, null, "Microphone");

        private void Test_InitialLoad_WithInitialProfiles_SetsActiveProfile()
        {
            var p1 = new AudioProfile { Id = "prof1", Name = "Gaming" };
            var p2 = new AudioProfile { Id = "prof2", Name = "Work" };

            var mgr = new ProfileManager(initialProfiles: [p1, p2]);

            Assert.AreEqual(2, mgr.Profiles.Count);
            Assert.NotNull(mgr.ActiveProfile);
            Assert.AreEqual("prof1", mgr.ActiveProfile!.Id);
        }

        private void Test_InitialLoad_FromSettingsManager_LoadsAndSetsActiveProfile()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_ProfInit_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                var settings = settingsMgr.LoadSettings();
                settings.Profiles =
                [
                    new AudioProfile { Id = "prof_init_1", Name = "Profile Init 1" },
                    new AudioProfile { Id = "prof_init_2", Name = "Profile Init 2" }
                ];
                settingsMgr.SaveSettings(settings);

                var mgr = new ProfileManager(settingsManager: settingsMgr);

                Assert.AreEqual(2, mgr.Profiles.Count);
                Assert.NotNull(mgr.ActiveProfile);
                Assert.AreEqual("prof_init_1", mgr.ActiveProfile!.Id);
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_AddProfile_AssignsActiveIfNone_And_Persists()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_ProfAdd_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                var mgr = new ProfileManager(settingsManager: settingsMgr);

                Assert.IsNull(mgr.ActiveProfile);

                var p = new AudioProfile
                {
                    Id = "p_first",
                    Name = "First Profile",
                    DefaultOutputVolume = 85,
                    DefaultMicVolume = 95
                };

                AudioProfile? eventProfile = null;
                mgr.ActiveProfileChanged += (s, active) => eventProfile = active;

                mgr.AddProfile(p);

                Assert.AreEqual(1, mgr.Profiles.Count);
                Assert.NotNull(mgr.ActiveProfile);
                Assert.AreEqual("p_first", mgr.ActiveProfile!.Id);
                Assert.NotNull(eventProfile);
                Assert.AreEqual("p_first", eventProfile!.Id);

                // Verify persisted
                var reloaded = settingsMgr.LoadSettings();
                Assert.AreEqual(1, reloaded.Profiles.Count);
                Assert.AreEqual("p_first", reloaded.Profiles[0].Id);
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_AddProfile_ThrowsArgumentNullException_OnNull()
        {
            var mgr = new ProfileManager();
            Assert.Throws<ArgumentNullException>(() => mgr.AddProfile(null!));
        }

        private void Test_AddProfile_ThrowsArgumentException_OnEmptyOrWhitespaceId()
        {
            var mgr = new ProfileManager();
            Assert.Throws<ArgumentException>(() => mgr.AddProfile(new AudioProfile { Id = "" }));
            Assert.Throws<ArgumentException>(() => mgr.AddProfile(new AudioProfile { Id = "   " }));
        }

        private void Test_AddProfile_ThrowsInvalidOperationException_OnDuplicateId()
        {
            var mgr = new ProfileManager();
            mgr.AddProfile(new AudioProfile { Id = "p_dup", Name = "One" });

            Assert.Throws<InvalidOperationException>(() => mgr.AddProfile(new AudioProfile { Id = "p_dup", Name = "Two" }));
            Assert.Throws<InvalidOperationException>(() => mgr.AddProfile(new AudioProfile { Id = "P_DUP", Name = "Three" }));
        }

        private void Test_UpdateProfile_UpdatesFields_And_RefreshesActive()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "Old Name", DefaultOutputVolume = 50 };
            var mgr = new ProfileManager(initialProfiles: [p1]);

            AudioProfile? notifiedProfile = null;
            mgr.ActiveProfileChanged += (s, active) => notifiedProfile = active;

            var updated = new AudioProfile { Id = "p1", Name = "New Name", DefaultOutputVolume = 75 };
            mgr.UpdateProfile(updated);

            var retrieved = mgr.GetProfile("p1");
            Assert.NotNull(retrieved);
            Assert.AreEqual("New Name", retrieved!.Name);
            Assert.AreEqual(75, retrieved.DefaultOutputVolume);
            Assert.NotNull(mgr.ActiveProfile);
            Assert.AreEqual("New Name", mgr.ActiveProfile!.Name);
            Assert.NotNull(notifiedProfile);
            Assert.AreEqual("New Name", notifiedProfile!.Name);
        }

        private void Test_UpdateProfile_ThrowsKeyNotFoundException_WhenMissing()
        {
            var mgr = new ProfileManager();
            Assert.Throws<KeyNotFoundException>(() => mgr.UpdateProfile(new AudioProfile { Id = "nonexistent" }));
        }

        private void Test_UpdateProfile_ThrowsArgumentNullException_OnNull()
        {
            var mgr = new ProfileManager();
            Assert.Throws<ArgumentNullException>(() => mgr.UpdateProfile(null!));
        }

        private void Test_UpdateProfile_ThrowsArgumentException_OnEmptyId()
        {
            var mgr = new ProfileManager();
            Assert.Throws<ArgumentException>(() => mgr.UpdateProfile(new AudioProfile { Id = "" }));
        }

        private void Test_DeleteProfile_RemovesAndFallbackToFirstActive()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var p2 = new AudioProfile { Id = "p2", Name = "P2" };
            var p3 = new AudioProfile { Id = "p3", Name = "P3" };

            var mgr = new ProfileManager(initialProfiles: [p1, p2, p3]);

            AudioProfile? notified = null;
            mgr.ActiveProfileChanged += (s, active) => notified = active;

            // Delete active profile p1 -> fallback to p2
            mgr.DeleteProfile("p1");

            Assert.AreEqual(2, mgr.Profiles.Count);
            Assert.NotNull(mgr.ActiveProfile);
            Assert.AreEqual("p2", mgr.ActiveProfile!.Id);
            Assert.NotNull(notified);
            Assert.AreEqual("p2", notified!.Id);

            // Delete non-active profile p3
            mgr.DeleteProfile("p3");
            Assert.AreEqual(1, mgr.Profiles.Count);
            Assert.AreEqual("p2", mgr.ActiveProfile!.Id);

            // Delete last remaining profile -> ActiveProfile becomes null
            mgr.DeleteProfile("p2");
            Assert.AreEqual(0, mgr.Profiles.Count);
            Assert.IsNull(mgr.ActiveProfile);
        }

        private void Test_DeleteProfile_NonExistent_SafeNoOp()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "P1" };
            var mgr = new ProfileManager(initialProfiles: [p1]);

            mgr.DeleteProfile("ghost_id");
            Assert.AreEqual(1, mgr.Profiles.Count);
            Assert.AreEqual("p1", mgr.ActiveProfile?.Id);
        }

        private void Test_GetProfile_ReturnsProfileOrNull()
        {
            var p1 = new AudioProfile { Id = "p_find_me", Name = "Found" };
            var mgr = new ProfileManager(initialProfiles: [p1]);

            Assert.NotNull(mgr.GetProfile("p_find_me"));
            Assert.NotNull(mgr.GetProfile("P_FIND_ME"));
            Assert.IsNull(mgr.GetProfile("p_missing"));
            Assert.IsNull(mgr.GetProfile(""));
        }

        private void Test_ActivateProfile_ValidEndpoints_AppliesEndpointsAndVolumesAndUnmute()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_render_1", "Realtek Speakers"));
            mockDev.AddDevice(CreateCaptureDevice("dev_capture_1", "Elgato Wave 3"));

            var p1 = new AudioProfile
            {
                Id = "p_gaming",
                Name = "Gaming Mode",
                RenderDeviceId = "dev_render_1",
                CaptureDeviceId = "dev_capture_1",
                DefaultOutputVolume = 80,
                DefaultMicVolume = 95,
                ForceMicUnmute = true
            };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p1]);

            bool success = mgr.ActivateProfile("p_gaming");
            Assert.IsTrue(success, "ActivateProfile should succeed");

            Assert.AreEqual("dev_render_1", mgr.AppliedRenderDevice);
            Assert.AreEqual("dev_capture_1", mgr.AppliedCaptureDevice);
            Assert.AreEqual(80, mgr.AppliedOutputVolume);
            Assert.AreEqual(95, mgr.AppliedMicVolume);
            Assert.IsTrue(mgr.AppliedMicUnmute);

            // Check mock device default assignment
            var defaultRender = mockDev.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia);
            Assert.NotNull(defaultRender);
            Assert.AreEqual("dev_render_1", defaultRender!.Id);

            var defaultCapture = mockDev.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications);
            Assert.NotNull(defaultCapture);
            Assert.AreEqual("dev_capture_1", defaultCapture!.Id);
        }

        private void Test_ActivateProfile_MissingOrEmptyEndpoints_HandledGracefully()
        {
            var mockDev = new MockAudioDeviceService();
            var p = new AudioProfile
            {
                Id = "p_empty",
                Name = "No Devices",
                RenderDeviceId = "",
                CaptureDeviceId = ""
            };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p]);

            bool success = mgr.ActivateProfile("p_empty");
            Assert.IsTrue(success, "Empty endpoints profile activation must succeed without crashing");
            Assert.AreEqual("p_empty", mgr.ActiveProfile?.Id);
        }

        private void Test_ActivateProfile_NonExistentId_ReturnsFalse()
        {
            var mgr = new ProfileManager();
            bool result = mgr.ActivateProfile("random_id");
            Assert.IsFalse(result);
        }

        private void Test_ActivateProfile_Under200ms()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("render_bench", "Bench Speakers"));
            mockDev.AddDevice(CreateCaptureDevice("capture_bench", "Bench Mic"));

            var p = new AudioProfile
            {
                Id = "p_bench",
                Name = "Benchmark Profile",
                RenderDeviceId = "render_bench",
                CaptureDeviceId = "capture_bench",
                DefaultOutputVolume = 70,
                DefaultMicVolume = 80
            };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p]);

            mgr.ActivateProfile("p_bench");
            Assert.IsTrue(mgr.LastActivationDuration.TotalMilliseconds < 200.0,
                $"Activation must be < 200ms, actual: {mgr.LastActivationDuration.TotalMilliseconds}ms");
        }

        private void Test_ActivateNextProfile_ModuloWrapAround()
        {
            var p1 = new AudioProfile { Id = "p1", Name = "One" };
            var p2 = new AudioProfile { Id = "p2", Name = "Two" };
            var p3 = new AudioProfile { Id = "p3", Name = "Three" };

            var mgr = new ProfileManager(initialProfiles: [p1, p2, p3]);

            Assert.AreEqual("p1", mgr.ActiveProfile?.Id);

            Assert.IsTrue(mgr.ActivateNextProfile());
            Assert.AreEqual("p2", mgr.ActiveProfile?.Id);

            Assert.IsTrue(mgr.ActivateNextProfile());
            Assert.AreEqual("p3", mgr.ActiveProfile?.Id);

            Assert.IsTrue(mgr.ActivateNextProfile());
            Assert.AreEqual("p1", mgr.ActiveProfile?.Id);
        }

        private void Test_ActivateNextProfile_EmptyList_ReturnsFalse()
        {
            var mgr = new ProfileManager();
            Assert.IsFalse(mgr.ActivateNextProfile());
        }

        private void Test_ActivateNextProfile_SingleProfile_StaysOnProfile()
        {
            var p = new AudioProfile { Id = "solo", Name = "Solo" };
            var mgr = new ProfileManager(initialProfiles: [p]);

            Assert.IsTrue(mgr.ActivateNextProfile());
            Assert.AreEqual("solo", mgr.ActiveProfile?.Id);
        }

        private void Test_EventSubscriberException_DoesNotCrashManager()
        {
            var p = new AudioProfile { Id = "faulty_sub", Name = "Fault Sub" };
            var mgr = new ProfileManager(initialProfiles: [p]);

            // Add throwing subscriber
            mgr.ActiveProfileChanged += (s, e) => throw new InvalidOperationException("Subscriber threw deliberately!");

            // Calling ActivateProfile must not throw
            bool success = mgr.ActivateProfile("faulty_sub");
            Assert.IsTrue(success, "Manager must isolate subscriber exceptions");
        }

        private void Test_PerAppVolume_And_RoutingOverrides_Applied()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_speaker", "Speakers"));
            mockDev.AddDevice(CreateRenderDevice("dev_headphones", "Headphones"));

            var mockSession = new MockAudioSessionService();
            var mockPolicy = new MockAudioPolicyConfigWrapper();
            var mockTree = new MockProcessTreeProvider();
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_ProfRoute_" + Guid.NewGuid().ToString("N"));

            try
            {
                var settingsMgr = new SettingsManager(testDir);
                using var routingService = new AudioRoutingService(mockPolicy, mockSession, mockDev, mockTree, settingsMgr);

                mockSession.AddSession("spotify.exe", 1001, "spotify.exe", 1.0f);
                mockSession.AddSession("discord.exe", 1002, "discord.exe", 1.0f);

                var profile = new AudioProfile
                {
                    Id = "p_overrides",
                    Name = "Overrides Mode",
                    RenderDeviceId = "dev_speaker",
                    AppVolumeOverrides = new Dictionary<string, int>
                    {
                        ["spotify.exe"] = 40,
                        ["discord.exe"] = 90
                    },
                    AppRoutingOverrides = new Dictionary<string, string>
                    {
                        ["spotify.exe"] = "dev_speaker",
                        ["discord.exe"] = "dev_headphones"
                    }
                };

                var mgr = new ProfileManager(
                    deviceService: mockDev,
                    sessionService: mockSession,
                    routingService: routingService,
                    initialProfiles: [profile]);

                bool activated = mgr.ActivateProfile("p_overrides");
                Assert.IsTrue(activated);

                // Verify session volume applied
                var sessions = mockSession.GetActiveSessions();
                var spot = sessions.FirstOrDefault(s => string.Equals(s.GroupKey, "spotify.exe", StringComparison.OrdinalIgnoreCase));
                var disc = sessions.FirstOrDefault(s => string.Equals(s.GroupKey, "discord.exe", StringComparison.OrdinalIgnoreCase));
                Assert.NotNull(spot);
                Assert.NotNull(disc);
                Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(40), spot!.Volume, 1e-3f);
                Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(90), disc!.Volume, 1e-3f);

                // Verify per-app routes applied
                Assert.AreEqual("dev_speaker", routingService.GetProcessRoute("spotify.exe"));
                Assert.AreEqual("dev_headphones", routingService.GetProcessRoute("discord.exe"));
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_Persistence_FullReloadAcrossInstances()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_ProfPersist_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                var mgr1 = new ProfileManager(settingsManager: settingsMgr);

                mgr1.AddProfile(new AudioProfile
                {
                    Id = "persist_1",
                    Name = "Persisted Profile 1",
                    RenderDeviceId = "r1",
                    CaptureDeviceId = "c1",
                    DefaultOutputVolume = 60,
                    DefaultMicVolume = 85,
                    IsPlaybackMuted = true
                });

                mgr1.AddProfile(new AudioProfile
                {
                    Id = "persist_2",
                    Name = "Persisted Profile 2",
                    RenderDeviceId = "r2",
                    CaptureDeviceId = "c2",
                    DefaultOutputVolume = 90,
                    DefaultMicVolume = 100,
                    IsPlaybackMuted = false
                });

                // Instance 2 loads same settings
                var mgr2 = new ProfileManager(settingsManager: settingsMgr);
                Assert.AreEqual(2, mgr2.Profiles.Count);

                var p1 = mgr2.GetProfile("persist_1");
                Assert.NotNull(p1);
                Assert.AreEqual("Persisted Profile 1", p1!.Name);
                Assert.AreEqual("r1", p1.RenderDeviceId);
                Assert.AreEqual(60, p1.DefaultOutputVolume);
                Assert.IsTrue(p1.IsPlaybackMuted);

                var p2 = mgr2.GetProfile("persist_2");
                Assert.NotNull(p2);
                Assert.AreEqual("Persisted Profile 2", p2!.Name);
                Assert.AreEqual(90, p2.DefaultOutputVolume);
                Assert.IsFalse(p2.IsPlaybackMuted);
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_RapidCycling500Times_Latency_And_Consistency()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("r1", "Speaker 1"));
            mockDev.AddDevice(CreateRenderDevice("r2", "Speaker 2"));
            mockDev.AddDevice(CreateRenderDevice("r3", "Speaker 3"));

            var profiles = Enumerable.Range(1, 10).Select(i => new AudioProfile
            {
                Id = $"rapid_{i}",
                Name = $"Rapid Profile {i}",
                RenderDeviceId = $"r{(i % 3) + 1}",
                DefaultOutputVolume = 50 + i * 4
            }).ToList();

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: profiles);

            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 500; i++)
            {
                bool cycled = mgr.ActivateNextProfile();
                Assert.IsTrue(cycled);
                Assert.IsTrue(mgr.LastActivationDuration.TotalMilliseconds < 200.0);
            }
            sw.Stop();

            // 500 switches must be fast (average < 1 ms in memory/mock)
            Assert.IsTrue(sw.ElapsedMilliseconds < 5000, $"500 cycles took {sw.ElapsedMilliseconds}ms");
            Assert.NotNull(mgr.ActiveProfile);
        }

        private void Test_ConcurrencyStress_ParallelAddUpdateActivate()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_stress", "Stress Render"));

            var initialProfiles = Enumerable.Range(1, 5).Select(i => new AudioProfile
            {
                Id = $"init_{i}",
                Name = $"Initial {i}",
                RenderDeviceId = "dev_stress"
            }).ToList();

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: initialProfiles);

            const int workerCount = 10;
            const int opsPerWorker = 50;
            var tasks = new Task[workerCount];

            for (int w = 0; w < workerCount; w++)
            {
                int workerId = w;
                tasks[w] = Task.Run(() =>
                {
                    for (int op = 0; op < opsPerWorker; op++)
                    {
                        int choice = (workerId + op) % 4;
                        switch (choice)
                        {
                            case 0:
                                mgr.ActivateNextProfile();
                                break;
                            case 1:
                                string id = $"init_{(op % 5) + 1}";
                                mgr.ActivateProfile(id);
                                break;
                            case 2:
                                var profileList = mgr.Profiles;
                                if (profileList.Count > 0)
                                {
                                    var current = mgr.ActiveProfile;
                                    Assert.IsTrue(current == null || profileList.Any(p => p.Id == current.Id));
                                }
                                break;
                            case 3:
                                string tempId = $"worker_{workerId}_{op}";
                                try
                                {
                                    mgr.AddProfile(new AudioProfile { Id = tempId, Name = tempId });
                                    mgr.UpdateProfile(new AudioProfile { Id = tempId, Name = tempId + "_upd" });
                                    mgr.DeleteProfile(tempId);
                                }
                                catch (InvalidOperationException)
                                {
                                    // Duplicate expected if collisions
                                }
                                break;
                        }
                    }
                });
            }

            Task.WaitAll(tasks);
            Assert.IsTrue(mgr.Profiles.Count >= 5);
        }

        private void Test_PerAppMuteOverrides_Applied()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_speaker", "Speakers"));

            var mockSession = new MockAudioSessionService();
            mockSession.AddSession("spotify.exe", 1001, "spotify.exe", 0.8f, isMuted: false);
            mockSession.AddSession("discord.exe", 1002, "discord.exe", 0.8f, isMuted: true);
            mockSession.AddSession("chrome.exe", 1003, "chrome.exe", 0.8f, isMuted: false);

            var profile = new AudioProfile
            {
                Id = "p_mute_overrides",
                Name = "Focus Mode",
                RenderDeviceId = "dev_speaker",
                AppMuteOverrides = new Dictionary<string, bool>
                {
                    ["spotify.exe"] = true,   // Mute Spotify
                    ["discord.exe"] = false   // Unmute Discord
                    // chrome.exe omitted, must remain untouched
                }
            };

            var mgr = new ProfileManager(
                deviceService: mockDev,
                sessionService: mockSession,
                initialProfiles: [profile]);

            bool activated = mgr.ActivateProfile("p_mute_overrides");
            Assert.IsTrue(activated, "Profile activation with AppMuteOverrides must return true");

            var sessions = mockSession.GetActiveSessions();
            var spotify = sessions.FirstOrDefault(s => string.Equals(s.GroupKey, "spotify.exe", StringComparison.OrdinalIgnoreCase));
            var discord = sessions.FirstOrDefault(s => string.Equals(s.GroupKey, "discord.exe", StringComparison.OrdinalIgnoreCase));
            var chrome = sessions.FirstOrDefault(s => string.Equals(s.GroupKey, "chrome.exe", StringComparison.OrdinalIgnoreCase));

            Assert.NotNull(spotify);
            Assert.NotNull(discord);
            Assert.NotNull(chrome);

            Assert.IsTrue(spotify!.IsMuted, "Spotify session must be muted by AppMuteOverrides");
            Assert.IsFalse(discord!.IsMuted, "Discord session must be unmuted by AppMuteOverrides");
            Assert.IsFalse(chrome!.IsMuted, "Chrome session must retain its original unmute state");
        }

        private void Test_PerAppVolume_Mute_And_RoutingOverrides_Coexist()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_speaker", "Speakers"));
            mockDev.AddDevice(CreateRenderDevice("dev_headphones", "Headphones"));

            var mockSession = new MockAudioSessionService();
            var mockPolicy = new MockAudioPolicyConfigWrapper();
            var mockTree = new MockProcessTreeProvider();
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_ProfAllOverrides_" + Guid.NewGuid().ToString("N"));

            try
            {
                var settingsMgr = new SettingsManager(testDir);
                using var routingService = new AudioRoutingService(mockPolicy, mockSession, mockDev, mockTree, settingsMgr);

                mockSession.AddSession("spotify.exe", 1001, "spotify.exe", 1.0f, isMuted: false);
                mockSession.AddSession("discord.exe", 1002, "discord.exe", 1.0f, isMuted: false);

                var profile = new AudioProfile
                {
                    Id = "p_all_overrides",
                    Name = "Gaming with Music Muted",
                    RenderDeviceId = "dev_headphones",
                    AppVolumeOverrides = new Dictionary<string, int>
                    {
                        ["spotify.exe"] = 25,
                        ["discord.exe"] = 85
                    },
                    AppMuteOverrides = new Dictionary<string, bool>
                    {
                        ["spotify.exe"] = true,
                        ["discord.exe"] = false
                    },
                    AppRoutingOverrides = new Dictionary<string, string>
                    {
                        ["spotify.exe"] = "dev_speaker",
                        ["discord.exe"] = "dev_headphones"
                    }
                };

                var mgr = new ProfileManager(
                    deviceService: mockDev,
                    sessionService: mockSession,
                    routingService: routingService,
                    initialProfiles: [profile]);

                bool activated = mgr.ActivateProfile("p_all_overrides");
                Assert.IsTrue(activated);

                var sessions = mockSession.GetActiveSessions();
                var spot = sessions.FirstOrDefault(s => string.Equals(s.GroupKey, "spotify.exe", StringComparison.OrdinalIgnoreCase));
                var disc = sessions.FirstOrDefault(s => string.Equals(s.GroupKey, "discord.exe", StringComparison.OrdinalIgnoreCase));

                Assert.NotNull(spot);
                Assert.NotNull(disc);

                // Verify Volume Overrides
                Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(25), spot!.Volume, 1e-3f);
                Assert.AreApproximatelyEqual(AudioMath.PercentToAmplitude(85), disc!.Volume, 1e-3f);

                // Verify Mute Overrides
                Assert.IsTrue(spot.IsMuted, "Spotify must be muted");
                Assert.IsFalse(disc.IsMuted, "Discord must be unmuted");

                // Verify Routing Overrides
                Assert.AreEqual("dev_speaker", routingService.GetProcessRoute("spotify.exe"));
                Assert.AreEqual("dev_headphones", routingService.GetProcessRoute("discord.exe"));
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_PerAppMuteOverrides_ExceptionInSessionService_HandledGracefully()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_speaker", "Speakers"));

            var baseSession = new MockAudioSessionService();
            baseSession.AddSession("failing.exe", 2001, "failing.exe", 1.0f, isMuted: false);
            baseSession.AddSession("working.exe", 2002, "working.exe", 1.0f, isMuted: false);

            var throwingSession = new FaultySessionServiceDecorator(baseSession, failingKey: "failing.exe");

            var profile = new AudioProfile
            {
                Id = "p_resilience",
                Name = "Fault Resilience",
                RenderDeviceId = "dev_speaker",
                AppMuteOverrides = new Dictionary<string, bool>
                {
                    ["failing.exe"] = true,
                    ["working.exe"] = true
                }
            };

            var mgr = new ProfileManager(
                deviceService: mockDev,
                sessionService: throwingSession,
                initialProfiles: [profile]);

            // Activation must return true despite the exception in failing.exe
            bool activated = mgr.ActivateProfile("p_resilience");
            Assert.IsTrue(activated, "Activation must succeed gracefully when SetSessionMute throws");

            var sessions = baseSession.GetActiveSessions();
            var working = sessions.FirstOrDefault(s => s.GroupKey == "working.exe");
            Assert.NotNull(working);
            Assert.IsTrue(working!.IsMuted, "Subsequent app mute overrides must succeed after prior exception");
        }

        private void Test_PerAppMuteOverrides_Boundary_NullAndEmpty()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_speaker", "Speakers"));
            var mockSession = new MockAudioSessionService();
            mockSession.AddSession("app.exe", 3001, "app.exe", 1.0f, isMuted: false);

            var boundaryProfile = new AudioProfile
            {
                Id = "p_boundary",
                Name = "Boundary Profile",
                AppMuteOverrides = new Dictionary<string, bool>
                {
                    [""] = true,
                    ["   "] = true
                }
            };

            var mgr = new ProfileManager(
                deviceService: mockDev,
                sessionService: mockSession,
                initialProfiles: [boundaryProfile]);

            bool activated = mgr.ActivateProfile("p_boundary");
            Assert.IsTrue(activated, "Profile with empty/whitespace override keys must succeed gracefully");

            var session = mockSession.GetActiveSessions().First(s => s.GroupKey == "app.exe");
            Assert.IsFalse(session.IsMuted, "Unrelated session must remain unaffected");
        }

        private void Test_PerAppMuteOverrides_Persistence_FullReload()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "QAS_ProfMutePersist_" + Guid.NewGuid().ToString("N"));
            try
            {
                var settingsMgr = new SettingsManager(testDir);
                var mgr1 = new ProfileManager(settingsManager: settingsMgr);

                mgr1.AddProfile(new AudioProfile
                {
                    Id = "persist_mute_profile",
                    Name = "Persisted Mutes",
                    AppMuteOverrides = new Dictionary<string, bool>
                    {
                        ["spotify.exe"] = true,
                        ["teams.exe"] = false
                    }
                });

                // Reload from new ProfileManager instance
                var mgr2 = new ProfileManager(settingsManager: settingsMgr);
                var loaded = mgr2.GetProfile("persist_mute_profile");

                Assert.NotNull(loaded);
                Assert.AreEqual(2, loaded!.AppMuteOverrides.Count);
                Assert.IsTrue(loaded.AppMuteOverrides["spotify.exe"]);
                Assert.IsFalse(loaded.AppMuteOverrides["teams.exe"]);
            }
            finally
            {
                if (Directory.Exists(testDir))
                {
                    try { Directory.Delete(testDir, true); } catch { }
                }
            }
        }

        private void Test_ConcurrentDeletion_DuringActivation_DoesNotResurrect()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_race_unit", "Race Unit Render"));

            var p1 = new AudioProfile { Id = "del_p1", Name = "Delete P1", RenderDeviceId = "dev_race_unit" };
            var p2 = new AudioProfile { Id = "del_p2", Name = "Delete P2", RenderDeviceId = "dev_race_unit" };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [p1, p2]);

            // When device volume is being set during ActivateProfile("del_p1"), delete "del_p1"
            mockDev.DeviceVolumeChanged += (s, e) =>
            {
                if (e.DeviceId == "dev_race_unit")
                {
                    mgr.DeleteProfile("del_p1");
                }
            };

            bool activated = mgr.ActivateProfile("del_p1");

            // Activation should return false because del_p1 was deleted concurrently
            Assert.IsFalse(activated, "ActivateProfile must return false when target profile is deleted concurrently");

            var currentProfiles = mgr.Profiles;
            Assert.AreEqual(1, currentProfiles.Count);
            Assert.AreEqual("del_p2", currentProfiles[0].Id);

            // ActiveProfile must remain del_p2 and NOT be resurrected as del_p1
            Assert.NotNull(mgr.ActiveProfile);
            Assert.AreEqual("del_p2", mgr.ActiveProfile!.Id);
            Assert.IsTrue(currentProfiles.Any(p => p.Id == mgr.ActiveProfile.Id));
        }

        private void Test_ConcurrentActivations_OutdatedDoesNotClobberNewer()
        {
            var mockDev = new MockAudioDeviceService();
            mockDev.AddDevice(CreateRenderDevice("dev_slow_u", "Slow Render Unit"));
            mockDev.AddDevice(CreateRenderDevice("dev_fast_u", "Fast Render Unit"));

            var slowP = new AudioProfile { Id = "slow_u", Name = "Slow Profile Unit", RenderDeviceId = "dev_slow_u" };
            var fastP = new AudioProfile { Id = "fast_u", Name = "Fast Profile Unit", RenderDeviceId = "dev_fast_u" };

            var mgr = new ProfileManager(deviceService: mockDev, initialProfiles: [slowP, fastP]);

            mockDev.DeviceVolumeChanged += (s, e) =>
            {
                if (e.DeviceId == "dev_slow_u")
                {
                    System.Threading.Thread.Sleep(50);
                }
            };

            var taskSlow = Task.Run(() => mgr.ActivateProfile("slow_u"));
            System.Threading.Thread.Sleep(10);
            var taskFast = Task.Run(() => mgr.ActivateProfile("fast_u"));

            Task.WaitAll(taskSlow, taskFast);

            Assert.AreEqual("fast_u", mgr.ActiveProfile?.Id);
            Assert.IsTrue(taskSlow.Result, "Prior activation completes successfully");
            Assert.IsTrue(taskFast.Result, "Newer activation succeeds and commits");
        }

        private sealed class FaultySessionServiceDecorator(IAudioSessionService inner, string failingKey) : IAudioSessionService
        {
            public event EventHandler? SessionsChanged { add => inner.SessionsChanged += value; remove => inner.SessionsChanged -= value; }
            public event EventHandler<(string GroupKey, float Volume, bool IsMuted)>? SessionVolumeChanged { add => inner.SessionVolumeChanged += value; remove => inner.SessionVolumeChanged -= value; }

            public IReadOnlyList<AudioSessionGroupInfo> GetActiveSessions() => inner.GetActiveSessions();
            public AudioSessionGroupInfo? GetSessionByProcessId(int processId) => inner.GetSessionByProcessId(processId);
            public void SetSessionVolume(string groupKey, float volumeLinear, bool isTransient = false) => inner.SetSessionVolume(groupKey, volumeLinear, isTransient);
            public void SetSessionMute(string groupKey, bool isMuted)
            {
                if (string.Equals(groupKey, failingKey, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException($"Simulated audio session COM failure for '{groupKey}'");
                }
                inner.SetSessionMute(groupKey, isMuted);
            }
            public void AdjustSessionVolumeByProcessId(int processId, float deltaPercent) => inner.AdjustSessionVolumeByProcessId(processId, deltaPercent);
            public void StartPeakMonitoring() => inner.StartPeakMonitoring();
            public void StopPeakMonitoring() => inner.StopPeakMonitoring();
            public void Dispose() => inner.Dispose();
        }
    }
}
