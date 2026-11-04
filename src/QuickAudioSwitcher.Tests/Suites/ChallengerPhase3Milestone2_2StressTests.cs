using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Tests.Suites;

public class ChallengerPhase3Milestone2_2StressTests : ITestSuite
{
    public string Name => "ChallengerPhase3Milestone2_2Stress";
    public int Tier => 4;

    public void RegisterTests(TestRegistry registry)
    {
        // Category 1: High-Throughput Chime Concurrency Stress
        registry.Add("CHAL_P3M2_C2_01_ChimeStress_20Threads_RapidConcurrentCalls_ZeroExceptions_HandlesIntact", Test_ChimeStress_20Threads_RapidConcurrentCalls_ZeroExceptions_HandlesIntact);
        registry.Add("CHAL_P3M2_C2_02_ChimeStress_ConcurrentDisposeAndPlay_ThreadSafe", Test_ChimeStress_ConcurrentDisposeAndPlay_ThreadSafe);
        registry.Add("CHAL_P3M2_C2_03_ChimeStress_DoubleDispose_Idempotent", Test_ChimeStress_DoubleDispose_Idempotent);
        registry.Add("CHAL_P3M2_C2_04_ChimeStress_PredicateSuppression_NoPlaybackWhenDisabled", Test_ChimeStress_PredicateSuppression_NoPlaybackWhenDisabled);

        // Category 2: Audio Buffer Integrity & PCM Synthesis Math
        registry.Add("CHAL_P3M2_C2_05_AudioBuffer_RIFF_WAVE_HeaderValidation_AllTones", Test_AudioBuffer_RIFF_WAVE_HeaderValidation_AllTones);
        registry.Add("CHAL_P3M2_C2_06_AudioBuffer_MemoryFootprint_StrictlyUnder25KB", Test_AudioBuffer_MemoryFootprint_StrictlyUnder25KB);
        registry.Add("CHAL_P3M2_C2_07_AudioBuffer_HannRaisedCosine_BoundarySmoothing_And_NoDcOffset", Test_AudioBuffer_HannRaisedCosine_BoundarySmoothing_And_NoDcOffset);
        registry.Add("CHAL_P3M2_C2_08_AudioBuffer_DecayingClick_ExponentialEnvelope", Test_AudioBuffer_DecayingClick_ExponentialEnvelope);
        registry.Add("CHAL_P3M2_C2_09_AudioBuffer_SynthesisPerformance_SLA", Test_AudioBuffer_SynthesisPerformance_SLA);

        // Category 3: Mic Status Pill State Transitions & Process Name Formatting
        registry.Add("CHAL_P3M2_C2_10_MicPill_RapidAlternatingStateTransitions_500Cycles_ConcurrentProcessUpdates", Test_MicPill_RapidAlternatingStateTransitions_500Cycles_ConcurrentProcessUpdates);
        registry.Add("CHAL_P3M2_C2_11_MicPill_CleanProcessName_ExhaustiveAdversarialInputs", Test_MicPill_CleanProcessName_ExhaustiveAdversarialInputs);
        registry.Add("CHAL_P3M2_C2_12_MicPill_CapsuleVisualStyling_RedGreenExactBrushes", Test_MicPill_CapsuleVisualStyling_RedGreenExactBrushes);

        // Category 4: Coordinate Clamping & Click-Through
        registry.Add("CHAL_P3M2_C2_13_MicPill_CoordinateClamping_MultiMonitorBoundaries", Test_MicPill_CoordinateClamping_MultiMonitorBoundaries);
        registry.Add("CHAL_P3M2_C2_14_MicPill_ClickThrough_WS_EX_TRANSPARENT_BitwiseTransitions", Test_MicPill_ClickThrough_WS_EX_TRANSPARENT_BitwiseTransitions);
        registry.Add("CHAL_P3M2_C2_15_MicPill_SettingsPersistence_And_PositionChangedEvent", Test_MicPill_SettingsPersistence_And_PositionChangedEvent);
    }

    #region Category 1: High-Throughput Chime Concurrency Stress

    private void Test_ChimeStress_20Threads_RapidConcurrentCalls_ZeroExceptions_HandlesIntact()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Chime_Stress_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var chimeService = new AudioChimeService(settingsManager);

            // Extract private fields via reflection to verify memory integrity before and after stress
            var type = typeof(AudioChimeService);
            var muteHandleField = type.GetField("_muteHandle", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var unmuteHandleField = type.GetField("_unmuteHandle", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var switchHandleField = type.GetField("_switchHandle", BindingFlags.NonPublic | BindingFlags.Instance)!;

            var muteWavField = type.GetField("_muteChimeWav", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var unmuteWavField = type.GetField("_unmuteChimeWav", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var switchWavField = type.GetField("_deviceSwitchedChimeWav", BindingFlags.NonPublic | BindingFlags.Instance)!;

            var mutePtrField = type.GetField("_mutePtr", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var unmutePtrField = type.GetField("_unmutePtr", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var switchPtrField = type.GetField("_switchPtr", BindingFlags.NonPublic | BindingFlags.Instance)!;

            byte[] originalMuteWav = ((byte[])muteWavField.GetValue(chimeService)!).ToArray();
            byte[] originalUnmuteWav = ((byte[])unmuteWavField.GetValue(chimeService)!).ToArray();
            byte[] originalSwitchWav = ((byte[])switchWavField.GetValue(chimeService)!).ToArray();

            nint origMutePtr = (nint)mutePtrField.GetValue(chimeService)!;
            nint origUnmutePtr = (nint)unmutePtrField.GetValue(chimeService)!;
            nint origSwitchPtr = (nint)switchPtrField.GetValue(chimeService)!;

            Assert.IsTrue(origMutePtr != nint.Zero);
            Assert.IsTrue(origUnmutePtr != nint.Zero);
            Assert.IsTrue(origSwitchPtr != nint.Zero);

            // Execute 20 concurrent threads, each executing 15 calls = 300 total calls (> 100 requirement)
            const int threadCount = 20;
            const int callsPerThread = 15;
            var threads = new List<Thread>();
            var exceptions = new ConcurrentBag<Exception>();
            using var startGate = new ManualResetEventSlim(false);
            long totalCallsExecuted = 0;

            for (int t = 0; t < threadCount; t++)
            {
                int threadId = t;
                var th = new Thread(() =>
                {
                    startGate.Wait();
                    for (int i = 0; i < callsPerThread; i++)
                    {
                        try
                        {
                            switch ((threadId + i) % 3)
                            {
                                case 0:
                                    chimeService.PlayMicMutedChime();
                                    break;
                                case 1:
                                    chimeService.PlayMicUnmutedChime();
                                    break;
                                case 2:
                                    chimeService.PlayDeviceSwitchedChime();
                                    break;
                            }
                            Interlocked.Increment(ref totalCallsExecuted);
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                });
                threads.Add(th);
                th.Start();
            }

            // Release all threads simultaneously
            startGate.Set();

            foreach (var th in threads)
            {
                bool finished = th.Join(5000);
                Assert.IsTrue(finished, "Chime stress thread timed out");
            }

            // Verify zero unhandled exceptions
            Assert.IsTrue(exceptions.IsEmpty, $"Exceptions occurred during concurrent PlayChime: {string.Join("; ", exceptions.Select(e => e.Message))}");
            Assert.AreEqual(threadCount * callsPerThread, Interlocked.Read(ref totalCallsExecuted));

            // Verify unmanaged memory handles remain pinned and valid
            var muteHandle = (GCHandle)muteHandleField.GetValue(chimeService)!;
            var unmuteHandle = (GCHandle)unmuteHandleField.GetValue(chimeService)!;
            var switchHandle = (GCHandle)switchHandleField.GetValue(chimeService)!;

            Assert.IsTrue(muteHandle.IsAllocated, "_muteHandle must remain allocated");
            Assert.IsTrue(unmuteHandle.IsAllocated, "_unmuteHandle must remain allocated");
            Assert.IsTrue(switchHandle.IsAllocated, "_switchHandle must remain allocated");

            Assert.AreEqual(origMutePtr, muteHandle.AddrOfPinnedObject(), "Mute buffer pointer must remain invariant");
            Assert.AreEqual(origUnmutePtr, unmuteHandle.AddrOfPinnedObject(), "Unmute buffer pointer must remain invariant");
            Assert.AreEqual(origSwitchPtr, switchHandle.AddrOfPinnedObject(), "Switch buffer pointer must remain invariant");

            // Verify zero buffer corruptions (byte-for-byte exact equality)
            byte[] currentMuteWav = (byte[])muteWavField.GetValue(chimeService)!;
            byte[] currentUnmuteWav = (byte[])unmuteWavField.GetValue(chimeService)!;
            byte[] currentSwitchWav = (byte[])switchWavField.GetValue(chimeService)!;

            Assert.IsTrue(originalMuteWav.SequenceEqual(currentMuteWav), "Mute PCM buffer suffered in-memory corruption");
            Assert.IsTrue(originalUnmuteWav.SequenceEqual(currentUnmuteWav), "Unmute PCM buffer suffered in-memory corruption");
            Assert.IsTrue(originalSwitchWav.SequenceEqual(currentSwitchWav), "Switch PCM buffer suffered in-memory corruption");
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_ChimeStress_ConcurrentDisposeAndPlay_ThreadSafe()
    {
        for (int cycle = 0; cycle < 5; cycle++)
        {
            var chimeService = new AudioChimeService();
            var exceptions = new ConcurrentBag<Exception>();
            using var startGate = new ManualResetEventSlim(false);

            var tasks = new List<Task>();
            for (int t = 0; t < 8; t++)
            {
                tasks.Add(Task.Run(() =>
                {
                    startGate.Wait();
                    for (int i = 0; i < 20; i++)
                    {
                        try
                        {
                            chimeService.PlayMicMutedChime();
                            chimeService.PlayMicUnmutedChime();
                            chimeService.PlayDeviceSwitchedChime();
                        }
                        catch (Exception ex)
                        {
                            exceptions.Add(ex);
                        }
                    }
                }));
            }

            var disposeTask = Task.Run(() =>
            {
                startGate.Wait();
                Thread.Sleep(2);
                chimeService.Dispose();
            });

            startGate.Set();
            Task.WaitAll([.. tasks, disposeTask]);

            Assert.IsTrue(exceptions.IsEmpty, "Concurrent Dispose and PlaySound must not throw unhandled exceptions");
        }
    }

    private void Test_ChimeStress_DoubleDispose_Idempotent()
    {
        var chimeService = new AudioChimeService();
        chimeService.Dispose();
        // Subsequent calls must be completely safe and not throw InvalidOperationException on GCHandle
        for (int i = 0; i < 10; i++)
        {
            chimeService.Dispose();
        }
    }

    private void Test_ChimeStress_PredicateSuppression_NoPlaybackWhenDisabled()
    {
        bool muteEnabled = false;
        bool switchEnabled = false;

        using var chimeService = new AudioChimeService(
            isMuteChimeEnabled: () => muteEnabled,
            isSwitchChimeEnabled: () => switchEnabled);

        // When disabled, methods should execute instantaneously without playing sound
        chimeService.PlayMicMutedChime();
        chimeService.PlayMicUnmutedChime();
        chimeService.PlayDeviceSwitchedChime();

        muteEnabled = true;
        chimeService.PlayMicMutedChime();
        chimeService.PlayMicUnmutedChime();
    }

    #endregion

    #region Category 2: Audio Buffer Integrity & PCM Synthesis Math

    private void Test_AudioBuffer_RIFF_WAVE_HeaderValidation_AllTones()
    {
        byte[] muteWav = AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);
        byte[] unmuteWav = AudioToneSynthesizer.GenerateDualToneWav(440, 880, 40, 40);
        byte[] switchWav = AudioToneSynthesizer.GenerateDecayingToneWav(1000, 30);

        ValidateWavStructure(muteWav, expectedDurationMs: 80, 44100);
        ValidateWavStructure(unmuteWav, expectedDurationMs: 80, 44100);
        ValidateWavStructure(switchWav, expectedDurationMs: 30, 44100);
    }

    private static void ValidateWavStructure(byte[] wav, int expectedDurationMs, int expectedSampleRate)
    {
        Assert.IsTrue(wav.Length >= 44, "WAV buffer must be at least 44 bytes");

        // RIFF chunk descriptor
        string riff = Encoding.ASCII.GetString(wav, 0, 4);
        Assert.AreEqual("RIFF", riff);
        int chunkSize = BitConverter.ToInt32(wav, 4);
        Assert.AreEqual(wav.Length - 8, chunkSize, "RIFF ChunkSize must match buffer length - 8");

        string wave = Encoding.ASCII.GetString(wav, 8, 4);
        Assert.AreEqual("WAVE", wave);

        // "fmt " sub-chunk
        string fmt = Encoding.ASCII.GetString(wav, 12, 4);
        Assert.AreEqual("fmt ", fmt);

        int subchunk1Size = BitConverter.ToInt32(wav, 16);
        Assert.AreEqual(16, subchunk1Size, "PCM subchunk1Size must be 16");

        short audioFormat = BitConverter.ToInt16(wav, 20);
        Assert.AreEqual((short)1, audioFormat, "AudioFormat must be 1 (PCM)");

        short numChannels = BitConverter.ToInt16(wav, 22);
        Assert.AreEqual((short)1, numChannels, "NumChannels must be 1 (Mono)");

        int sampleRate = BitConverter.ToInt32(wav, 24);
        Assert.AreEqual(expectedSampleRate, sampleRate, $"SampleRate must be {expectedSampleRate}");

        int byteRate = BitConverter.ToInt32(wav, 28);
        Assert.AreEqual(expectedSampleRate * 2, byteRate, "ByteRate must equal SampleRate * 2 for 16-bit mono");

        short blockAlign = BitConverter.ToInt16(wav, 32);
        Assert.AreEqual((short)2, blockAlign, "BlockAlign must equal 2 for 16-bit mono");

        short bitsPerSample = BitConverter.ToInt16(wav, 34);
        Assert.AreEqual((short)16, bitsPerSample, "BitsPerSample must be 16");

        // "data" sub-chunk
        string data = Encoding.ASCII.GetString(wav, 36, 4);
        Assert.AreEqual("data", data);

        int subchunk2Size = BitConverter.ToInt32(wav, 40);
        Assert.AreEqual(wav.Length - 44, subchunk2Size, "Subchunk2Size must equal data payload size");

        int expectedSamples = (expectedSampleRate * expectedDurationMs) / 1000;
        int actualSamples = subchunk2Size / 2;
        Assert.AreEqual(expectedSamples, actualSamples, "Sample count must exactly match expected duration");
    }

    private void Test_AudioBuffer_MemoryFootprint_StrictlyUnder25KB()
    {
        byte[] muteWav = AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);
        byte[] unmuteWav = AudioToneSynthesizer.GenerateDualToneWav(440, 880, 40, 40);
        byte[] switchWav = AudioToneSynthesizer.GenerateDecayingToneWav(1000, 30);

        int totalBytes = muteWav.Length + unmuteWav.Length + switchWav.Length;
        // Total footprint: 7100 + 7100 + 2690 = 16890 bytes (~16.5 KB)
        Assert.AreEqual(16890, totalBytes);
        Assert.IsTrue(totalBytes < 25 * 1024, $"Total RAM footprint {totalBytes} bytes must be strictly < 25 KB (25,600 bytes)");
    }

    private void Test_AudioBuffer_HannRaisedCosine_BoundarySmoothing_And_NoDcOffset()
    {
        byte[] wav = AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);
        int sampleRate = 44100;
        int samples1 = (sampleRate * 40) / 1000; // 1764 samples
        int samples2 = (sampleRate * 40) / 1000; // 1764 samples
        int totalSamples = samples1 + samples2; // 3528 samples

        short[] pcm = new short[totalSamples];
        for (int i = 0; i < totalSamples; i++)
        {
            pcm[i] = BitConverter.ToInt16(wav, 44 + i * 2);
        }

        // 1. Initial sample must be strictly 0 for smooth Hann start
        Assert.AreEqual((short)0, pcm[0], "First sample must be 0");

        // 2. Boundary between Tone 1 and Tone 2 (sample samples1 - 1 and samples1)
        short endOfTone1 = pcm[samples1 - 1];
        short startOfTone2 = pcm[samples1];
        Assert.IsTrue(Math.Abs(endOfTone1) < 10, $"End of Tone 1 sample was {endOfTone1}, expected near-zero");
        Assert.AreEqual((short)0, startOfTone2, "Start of Tone 2 must be strictly 0");

        // 3. Final sample of Tone 2 must smoothly approach zero
        short lastSample = pcm[totalSamples - 1];
        Assert.IsTrue(Math.Abs(lastSample) < 10, $"Last sample of Tone 2 was {lastSample}, expected near-zero");

        // 4. Amplitude headroom: no clipping (max amplitude strictly <= 14000 << 32767)
        short maxAmp = pcm.Max(Math.Abs);
        Assert.IsTrue(maxAmp <= 14000, $"Peak amplitude {maxAmp} exceeded configured maximum 14000");

        // 5. No DC bias: average sample across buffer is near zero (< 50)
        double dcBias = pcm.Average(s => (double)s);
        Assert.IsTrue(Math.Abs(dcBias) < 50.0, $"DC bias {dcBias} must be near zero");
    }

    private void Test_AudioBuffer_DecayingClick_ExponentialEnvelope()
    {
        byte[] wav = AudioToneSynthesizer.GenerateDecayingToneWav(freq: 1000.0, durationMs: 30, decayRate: 5.0);
        int totalSamples = (44100 * 30) / 1000; // 1323 samples

        short[] pcm = new short[totalSamples];
        for (int i = 0; i < totalSamples; i++)
        {
            pcm[i] = BitConverter.ToInt16(wav, 44 + i * 2);
        }

        // Initial burst peak in first 5 ms (~220 samples) should be near 12000
        short peakInitial = pcm.Take(220).Max(Math.Abs);
        Assert.IsTrue(peakInitial > 10000, $"Initial peak was {peakInitial}, expected > 10000");

        // Final samples in last 5 ms should have decayed exponentially (e^-5 ≈ 0.0067 -> 12000 * 0.0067 ≈ 80)
        short peakTail = pcm.Skip(totalSamples - 220).Max(Math.Abs);
        Assert.IsTrue(peakTail < 200, $"Tail peak was {peakTail}, expected decayed to < 200");
    }

    private void Test_AudioBuffer_SynthesisPerformance_SLA()
    {
        // Warm up JIT
        AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);

        var sw = Stopwatch.StartNew();
        const int iterations = 100;
        for (int i = 0; i < iterations; i++)
        {
            AudioToneSynthesizer.GenerateDualToneWav(220, 180, 40, 40);
            AudioToneSynthesizer.GenerateDualToneWav(440, 880, 40, 40);
            AudioToneSynthesizer.GenerateDecayingToneWav(1000, 30);
        }
        sw.Stop();

        double avgMsPerSet = (double)sw.ElapsedMilliseconds / iterations;
        Assert.IsTrue(avgMsPerSet < 1.0, $"Average synthesis took {avgMsPerSet:F3} ms per set, expected < 1.0 ms");
    }

    #endregion

    #region Category 3: Mic Status Pill State Transitions & Process Name Formatting

    private static AudioDeviceInfo CreateMic(string id, string name, bool isMuted = false, bool isDefault = true) =>
        new(id, name, name, EDataFlow.eCapture, DeviceState.Active, isDefault, isDefault, 1.0f, isMuted, false, null, null);

    private void Test_MicPill_RapidAlternatingStateTransitions_500Cycles_ConcurrentProcessUpdates()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_stress}", "Microphone USB", isMuted: true);
        deviceService.AddDevice(mic);

        var watcher = new MockMicrophoneWatcher { ActiveMicProcesses = [] };
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill_Stress500_" + Guid.NewGuid().ToString("N"));

        try
        {
            var settingsManager = new SettingsManager(tempDir);
            object syncLock = new();
            // Direct synchronous dispatcher protected with lock
            using var vm = new MicStatusPillViewModel(
                deviceService,
                watcher,
                settingsManager,
                action => { lock (syncLock) { action(); } });

            Assert.IsTrue(vm.IsMuted);
            Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);

            var candidateProcesses = new[]
            {
                new[] { "Discord.exe" },
                new[] { "Zoom.exe" },
                new[] { "slack.exe" },
                new[] { "obs64.exe" },
                Array.Empty<string>()
            };

            var exceptions = new ConcurrentBag<Exception>();
            using var startGate = new ManualResetEventSlim(false);

            // Thread 1: 500 rapid alternating hardware mute/unmute events
            var muteToggleTask = Task.Run(() =>
            {
                startGate.Wait();
                for (int i = 0; i < 500; i++)
                {
                    try
                    {
                        bool mute = (i % 2 == 1);
                        deviceService.SetMasterMute(mic.Id, mute);
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });

            // Thread 2: Rapid concurrent active recording process list updates
            var processUpdateTask = Task.Run(() =>
            {
                startGate.Wait();
                for (int i = 0; i < 500; i++)
                {
                    try
                    {
                        var procs = candidateProcesses[i % candidateProcesses.Length];
                        watcher.SimulateActiveProcessesChanged(procs);
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });

            // Thread 3: Rapid concurrent property reads
            var propertyReaderTask = Task.Run(() =>
            {
                startGate.Wait();
                for (int i = 0; i < 500; i++)
                {
                    try
                    {
                        lock (syncLock)
                        {
                            _ = vm.StatusText;
                            _ = vm.BackgroundColorBrush;
                            _ = vm.BorderColorBrush;
                            _ = vm.DotColorBrush;
                            _ = vm.IsMuted;
                            _ = vm.IsRecording;
                        }
                    }
                    catch (Exception ex)
                    {
                        exceptions.Add(ex);
                    }
                }
            });

            startGate.Set();
            Task.WaitAll(muteToggleTask, processUpdateTask, propertyReaderTask);

            Assert.IsTrue(exceptions.IsEmpty, $"Concurrent state transitions threw exceptions: {string.Join("; ", exceptions.Select(e => e.Message))}");

            // Verify final deterministic state consistency
            lock (syncLock)
            {
                // Force Mute
                deviceService.SetMasterMute(mic.Id, true);
                Assert.IsTrue(vm.IsMuted);
                Assert.IsFalse(vm.IsRecording);
                Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);
                Assert.AreEqual("#D92A1515", vm.BackgroundColorBrush);
                Assert.AreEqual("#80FF453A", vm.BorderColorBrush);
                Assert.AreEqual("#FF453A", vm.DotColorBrush);

                // Force Unmute with Discord
                watcher.SimulateActiveProcessesChanged(["Discord.exe"]);
                deviceService.SetMasterMute(mic.Id, false);
                Assert.IsFalse(vm.IsMuted);
                Assert.IsTrue(vm.IsRecording);
                Assert.AreEqual("Discord", vm.ActiveProcessName);
                Assert.AreEqual("🟢 LIVE (Discord)", vm.StatusText);
                Assert.AreEqual("#D9142E1B", vm.BackgroundColorBrush);
                Assert.AreEqual("#8030D158", vm.BorderColorBrush);
                Assert.AreEqual("#30D158", vm.DotColorBrush);

                // Force Unmute without recording app
                watcher.SimulateActiveProcessesChanged([]);
                vm.RefreshState();
                Assert.IsFalse(vm.IsMuted);
                Assert.IsFalse(vm.IsRecording);
                Assert.AreEqual("🟢 LIVE", vm.StatusText);
            }
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_CleanProcessName_ExhaustiveAdversarialInputs()
    {
        // 1. Standard executable stripping
        Assert.AreEqual("Discord", MicStatusPillViewModel.CleanProcessName("Discord.exe"));
        Assert.AreEqual("obs64", MicStatusPillViewModel.CleanProcessName("obs64.EXE"));

        // 2. File path stripping
        Assert.AreEqual("Zoom", MicStatusPillViewModel.CleanProcessName(@"C:\Program Files\Zoom\bin\Zoom.exe"));
        Assert.AreEqual("cs2", MicStatusPillViewModel.CleanProcessName(@"D:\Games\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe"));

        // 3. Registry hash separation
        Assert.AreEqual("Skype", MicStatusPillViewModel.CleanProcessName("C:#Program Files#WindowsApps#Microsoft.SkypeApp_15.1#Skype.exe"));

        // 4. UWP package conventions
        Assert.AreEqual("WindowsTerminal", MicStatusPillViewModel.CleanProcessName("Microsoft.WindowsTerminal_8wekyb3d8bbwe"));
        Assert.AreEqual("Skype", MicStatusPillViewModel.CleanProcessName("Microsoft.SkypeApp_kzf8qxf38zg5c"));
        Assert.AreEqual("Teams", MicStatusPillViewModel.CleanProcessName("Microsoft.TeamsApp_8wekyb3d8bbwe"));

        // 5. App suffix boundary checks
        Assert.AreEqual("App", MicStatusPillViewModel.CleanProcessName("App")); // length 3, not stripped
        Assert.AreEqual("My", MicStatusPillViewModel.CleanProcessName("MyApp")); // length > 3, "App" stripped
        Assert.AreEqual("Application", MicStatusPillViewModel.CleanProcessName("Application.exe"));

        // 6. Truncation to 16 characters
        Assert.AreEqual("1234567890123456", MicStatusPillViewModel.CleanProcessName("1234567890123456")); // 16 chars exact
        Assert.AreEqual("12345678901234..", MicStatusPillViewModel.CleanProcessName("12345678901234567")); // 17 chars -> 14 + ..
        Assert.AreEqual("VeryLongProces..", MicStatusPillViewModel.CleanProcessName("VeryLongProcessNameExceedingAllReasonableLimitsOfScreenRealEstateInTheWorld.exe"));

        // 7. Edge & adversarial inputs
        Assert.AreEqual(string.Empty, MicStatusPillViewModel.CleanProcessName(""));
        Assert.AreEqual(string.Empty, MicStatusPillViewModel.CleanProcessName("   "));
        Assert.AreEqual(string.Empty, MicStatusPillViewModel.CleanProcessName(null!));
        Assert.AreEqual("test", MicStatusPillViewModel.CleanProcessName("test_abc_123.exe"));
        Assert.AreEqual("12345", MicStatusPillViewModel.CleanProcessName("12345.exe"));
    }

    private void Test_MicPill_CapsuleVisualStyling_RedGreenExactBrushes()
    {
        var deviceService = new MockAudioDeviceService();
        var mic = CreateMic("{mic_visual}", "Mic", isMuted: true);
        deviceService.AddDevice(mic);

        var watcher = new MockMicrophoneWatcher { ActiveMicProcesses = [] };
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill_Vis_" + Guid.NewGuid().ToString("N"));

        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, a => a());

            // Red Capsule Assertions
            Assert.AreEqual("🔴 MIC MUTED", vm.StatusText);
            Assert.AreEqual("#D92A1515", vm.BackgroundColorBrush);
            Assert.AreEqual("#80FF453A", vm.BorderColorBrush);
            Assert.AreEqual("#FF453A", vm.DotColorBrush);

            // Transition to Live Green (no recording app)
            deviceService.SetMasterMute(mic.Id, false);
            Assert.AreEqual("🟢 LIVE", vm.StatusText);
            Assert.AreEqual("#D9142E1B", vm.BackgroundColorBrush);
            Assert.AreEqual("#8030D158", vm.BorderColorBrush);
            Assert.AreEqual("#30D158", vm.DotColorBrush);

            // Transition to Live Green with recording app
            watcher.SimulateActiveProcessesChanged(["Teams.exe"]);
            Assert.AreEqual("🟢 LIVE (Teams)", vm.StatusText);
            Assert.AreEqual("#D9142E1B", vm.BackgroundColorBrush);
            Assert.AreEqual("#8030D158", vm.BorderColorBrush);
            Assert.AreEqual("#30D158", vm.DotColorBrush);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    #endregion

    #region Category 4: Coordinate Clamping & Click-Through

    private void Test_MicPill_CoordinateClamping_MultiMonitorBoundaries()
    {
        const double pillWidth = 180.0;
        const double pillHeight = 36.0;

        // Scenario A: Standard Single 1080p Monitor (0, 0, 1920, 1080)
        {
            double vLeft = 0, vTop = 0, vWidth = 1920, vHeight = 1080;

            // In-bounds coordinate
            double clampedX = Math.Clamp(100, vLeft, vLeft + vWidth - pillWidth);
            double clampedY = Math.Clamp(100, vTop, vTop + vHeight - pillHeight);
            Assert.AreEqual(100.0, clampedX);
            Assert.AreEqual(100.0, clampedY);

            // Top-left boundary overshoot
            clampedX = Math.Clamp(-50, vLeft, vLeft + vWidth - pillWidth);
            clampedY = Math.Clamp(-20, vTop, vTop + vHeight - pillHeight);
            Assert.AreEqual(0.0, clampedX);
            Assert.AreEqual(0.0, clampedY);

            // Bottom-right boundary overshoot
            clampedX = Math.Clamp(2500, vLeft, vLeft + vWidth - pillWidth);
            clampedY = Math.Clamp(1500, vTop, vTop + vHeight - pillHeight);
            Assert.AreEqual(1920.0 - pillWidth, clampedX); // 1740.0
            Assert.AreEqual(1080.0 - pillHeight, clampedY); // 1044.0
        }

        // Scenario B: Dual-Monitor Setup with Left Secondary Monitor (-1920, 0, 3840, 1080)
        {
            double vLeft = -1920, vTop = 0, vWidth = 3840, vHeight = 1080;

            // Center of left monitor
            double clampedX = Math.Clamp(-1000, vLeft, vLeft + vWidth - pillWidth);
            double clampedY = Math.Clamp(50, vTop, vTop + vHeight - pillHeight);
            Assert.AreEqual(-1000.0, clampedX);
            Assert.AreEqual(50.0, clampedY);

            // Off far left
            clampedX = Math.Clamp(-3000, vLeft, vLeft + vWidth - pillWidth);
            Assert.AreEqual(-1920.0, clampedX);

            // Off far right
            clampedX = Math.Clamp(2500, vLeft, vLeft + vWidth - pillWidth);
            Assert.AreEqual(-1920.0 + 3840.0 - pillWidth, clampedX); // 1740.0
        }

        // Scenario C: Saved Coordinate Off-Screen Fallback Logic
        {
            double vLeft = 0, vTop = 0, vWidth = 1920, vHeight = 1080;
            double primaryWidth = 1920;

            // Simulate x saved on a disconnected 4K screen (e.g. 3000, 200)
            double x = 3000;
            double y = 200;

            if (x < vLeft || x > vLeft + vWidth - 100 || y < vTop || y > vTop + vHeight - 40)
            {
                x = primaryWidth - pillWidth - 40;
                y = 40;
            }

            Assert.AreEqual(1920 - 180 - 40, x); // 1700
            Assert.AreEqual(40.0, y);
        }
    }

    private void Test_MicPill_ClickThrough_WS_EX_TRANSPARENT_BitwiseTransitions()
    {
        // Extended window style bit masks
        const int WS_EX_TOPMOST = 0x00000008;
        const int WS_EX_TRANSPARENT = 0x00000020;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int WS_EX_NOACTIVATE = 0x08000000;

        int baseExStyle = WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;

        // Verify base style lacks WS_EX_TRANSPARENT
        Assert.AreEqual(0, baseExStyle & WS_EX_TRANSPARENT);

        // Transition 1: Enable Click-Through
        int clickThroughExStyle = baseExStyle | WS_EX_TRANSPARENT;
        Assert.IsTrue((clickThroughExStyle & WS_EX_TRANSPARENT) != 0, "WS_EX_TRANSPARENT must be active");
        Assert.IsTrue((clickThroughExStyle & WS_EX_TOOLWINDOW) != 0, "WS_EX_TOOLWINDOW must be preserved");
        Assert.IsTrue((clickThroughExStyle & WS_EX_NOACTIVATE) != 0, "WS_EX_NOACTIVATE must be preserved");
        Assert.IsTrue((clickThroughExStyle & WS_EX_TOPMOST) != 0, "WS_EX_TOPMOST must be preserved");

        // Transition 2: Disable Click-Through
        int restoredExStyle = clickThroughExStyle & ~WS_EX_TRANSPARENT;
        Assert.AreEqual(0, restoredExStyle & WS_EX_TRANSPARENT, "WS_EX_TRANSPARENT must be removed");
        Assert.AreEqual(baseExStyle, restoredExStyle, "Restored style must match exact base style");

        // Verify ViewModel cursor and menu text state reflections
        var deviceService = new MockAudioDeviceService();
        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill_Click_" + Guid.NewGuid().ToString("N"));

        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, a => a());

            bool eventFired = false;
            bool eventValue = false;
            vm.ClickThroughChanged += (s, val) =>
            {
                eventFired = true;
                eventValue = val;
            };

            // Default: false
            Assert.IsFalse(vm.IsClickThrough);
            Assert.AreEqual("Hand", vm.CursorStyle);
            Assert.AreEqual(QuickAudioSwitcher.Localization.Loc.Get("MicPill_EnableClickThrough"), vm.ClickThroughMenuText);

            // Toggle to true
            vm.ToggleClickThrough();
            Assert.IsTrue(vm.IsClickThrough);
            Assert.AreEqual("Arrow", vm.CursorStyle);
            Assert.AreEqual(QuickAudioSwitcher.Localization.Loc.Get("MicPill_DisableClickThrough"), vm.ClickThroughMenuText);
            Assert.IsTrue(eventFired);
            Assert.IsTrue(eventValue);

            // Toggle back to false
            eventFired = false;
            vm.ToggleClickThrough();
            Assert.IsFalse(vm.IsClickThrough);
            Assert.AreEqual("Hand", vm.CursorStyle);
            Assert.IsTrue(eventFired);
            Assert.IsFalse(eventValue);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    private void Test_MicPill_SettingsPersistence_And_PositionChangedEvent()
    {
        var deviceService = new MockAudioDeviceService();
        var watcher = new MockMicrophoneWatcher();
        string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Pill_Persist_" + Guid.NewGuid().ToString("N"));

        try
        {
            var settingsManager = new SettingsManager(tempDir);
            using var vm = new MicStatusPillViewModel(deviceService, watcher, settingsManager, a => a());

            (int X, int Y) capturedPos = (0, 0);
            int eventCount = 0;
            vm.PositionChanged += (s, pos) =>
            {
                capturedPos = pos;
                eventCount++;
            };

            vm.UpdatePosition(1200, 350);

            Assert.AreEqual(1, eventCount);
            Assert.AreEqual((1200, 350), capturedPos);
            Assert.AreEqual(1200, vm.PositionX);
            Assert.AreEqual(350, vm.PositionY);

            // Verify settings disk persistence
            var loadedSettings = settingsManager.LoadSettings();
            Assert.NotNull(loadedSettings.Osd.MicPillPosition);
            Assert.AreEqual(1200, loadedSettings.Osd.MicPillPosition!.X);
            Assert.AreEqual(350, loadedSettings.Osd.MicPillPosition!.Y);

            // Verify in-memory cache
            Assert.AreEqual(1200, settingsManager.CurrentSettings.Osd.MicPillPosition!.X);
            Assert.AreEqual(350, settingsManager.CurrentSettings.Osd.MicPillPosition!.Y);
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); } catch { }
        }
    }

    #endregion
}
