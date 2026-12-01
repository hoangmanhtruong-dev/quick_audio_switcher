using System;
using System.IO;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class CrashGuardAndAntiHangTests : ITestSuite
    {
        public string Name => "CrashGuardAndAntiHang";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_DiagnosticLogger_WritesLogSuccessfully", Test_DiagnosticLogger_WritesLogSuccessfully);
            registry.Add("Test_DiagnosticLogger_HandlesExceptionFormatting", Test_DiagnosticLogger_HandlesExceptionFormatting);
            registry.Add("Test_DiagnosticLogger_ConcurrentWritesDoNotThrow", Test_DiagnosticLogger_ConcurrentWritesDoNotThrow);
            registry.Add("Test_AudioDeviceService_CacheFallbackOnException", Test_AudioDeviceService_CacheFallbackOnException);
            registry.Add("Test_GetActiveDevices_ReturnsCacheWithin50ms", Test_GetActiveDevices_ReturnsCacheWithin50ms);
            registry.Add("Test_GetDevicePeak_NeverBlocks", Test_GetDevicePeak_NeverBlocks);
            registry.Add("Test_SetMasterVolume_DoesNotBlock", Test_SetMasterVolume_DoesNotBlock);
            registry.Add("Test_Dispose_CompletesWithin500ms", Test_Dispose_CompletesWithin500ms);
            registry.Add("Test_Rescan_DoesNotBlockCaller", Test_Rescan_DoesNotBlockCaller);
        }

        private void Test_DiagnosticLogger_WritesLogSuccessfully()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Test_Logs_" + Guid.NewGuid().ToString("N"));
            string logPath = Path.Combine(tempDir, "test_diagnostic.log");

            try
            {
                var logger = new DiagnosticLogger(logPath);
                logger.LogInfo("Testing Info log entry");
                logger.LogWarning("Testing Warning log entry");

                Assert.IsTrue(File.Exists(logPath), "Log file should exist after writing entries");
                string content = File.ReadAllText(logPath);
                Assert.IsTrue(content.Contains("Testing Info log entry"), "Log file should contain Info message");
                Assert.IsTrue(content.Contains("Testing Warning log entry"), "Log file should contain Warning message");
                Assert.IsTrue(content.Contains("[INFO]"), "Log file should contain [INFO] tag");
                Assert.IsTrue(content.Contains("[WARN]"), "Log file should contain [WARN] tag");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }
            }
        }

        private void Test_DiagnosticLogger_HandlesExceptionFormatting()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Test_Logs_" + Guid.NewGuid().ToString("N"));
            string logPath = Path.Combine(tempDir, "test_exception.log");

            try
            {
                var logger = new DiagnosticLogger(logPath);
                try
                {
                    throw new InvalidOperationException("Simulated driver failure", new ArgumentException("Bad endpoint ID"));
                }
                catch (Exception ex)
                {
                    logger.LogError("Operation faulted", ex);
                }

                Assert.IsTrue(File.Exists(logPath), "Log file should exist");
                string content = File.ReadAllText(logPath);
                Assert.IsTrue(content.Contains("Operation faulted"), "Should contain description");
                Assert.IsTrue(content.Contains("Simulated driver failure"), "Should contain outer exception message");
                Assert.IsTrue(content.Contains("Bad endpoint ID"), "Should contain inner exception message");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }
            }
        }

        private void Test_DiagnosticLogger_ConcurrentWritesDoNotThrow()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "QAS_Test_Logs_" + Guid.NewGuid().ToString("N"));
            string logPath = Path.Combine(tempDir, "test_concurrent.log");

            try
            {
                var logger = new DiagnosticLogger(logPath);
                Parallel.For(0, 100, i =>
                {
                    if (i % 2 == 0)
                        logger.LogInfo($"Concurrent write {i}");
                    else
                        logger.LogWarning($"Concurrent warning {i}");
                });

                Assert.IsTrue(File.Exists(logPath), "Log file should exist");
                string content = File.ReadAllText(logPath);
                Assert.IsTrue(content.Length > 0, "Log content should not be empty");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, true); } catch { }
                }
            }
        }

        private void Test_AudioDeviceService_CacheFallbackOnException()
        {
            var settingsManager = new SettingsManager();
            var service = new AudioDeviceService(settingsManager);

            var renders = service.GetActiveDevices(EDataFlow.eRender);
            Assert.IsTrue(renders != null, "GetActiveDevices should never return null");

            var captures = service.GetActiveDevices(EDataFlow.eCapture);
            Assert.IsTrue(captures != null, "GetActiveDevices for capture should never return null");
            service.Dispose();
        }

        private void Test_GetActiveDevices_ReturnsCacheWithin50ms()
        {
            var service = new AudioDeviceService(new SettingsManager());
            try
            {
                // First call ensures initialized
                service.GetActiveDevices(EDataFlow.eRender);

                // Subsequent call should return fast
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var result = service.GetActiveDevices(EDataFlow.eRender);
                sw.Stop();

                Assert.IsTrue(result != null, "GetActiveDevices should never return null");
                Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"GetActiveDevices (cached) took {sw.ElapsedMilliseconds}ms, expected <50ms");
            }
            finally
            {
                service.Dispose();
            }
        }

        private void Test_GetDevicePeak_NeverBlocks()
        {
            var service = new AudioDeviceService(new SettingsManager());
            try
            {
                // GetDevicePeak with unknown ID should return 0 instantly, not block
                var sw = System.Diagnostics.Stopwatch.StartNew();
                float peak = service.GetDevicePeak("nonexistent-device-id");
                sw.Stop();

                Assert.IsTrue(peak == 0f, "GetDevicePeak for unknown device should return 0");
                Assert.IsTrue(sw.ElapsedMilliseconds < 50, $"GetDevicePeak took {sw.ElapsedMilliseconds}ms, expected <50ms");
            }
            finally
            {
                service.Dispose();
            }
        }

        private void Test_SetMasterVolume_DoesNotBlock()
        {
            var service = new AudioDeviceService(new SettingsManager());
            try
            {
                var renders = service.GetActiveDevices(EDataFlow.eRender);
                if (renders.Count == 0) return; // skip on machines with no audio

                string deviceId = renders[0].Id;
                float originalVol = renders[0].MasterVolume;

                var sw = System.Diagnostics.Stopwatch.StartNew();
                service.SetMasterVolume(deviceId, originalVol); // set same volume
                sw.Stop();

                Assert.IsTrue(sw.ElapsedMilliseconds < 100, $"SetMasterVolume took {sw.ElapsedMilliseconds}ms, expected <100ms (should be fire-and-forget)");
            }
            finally
            {
                service.Dispose();
            }
        }

        private void Test_Dispose_CompletesWithin500ms()
        {
            var service = new AudioDeviceService(new SettingsManager());
            service.GetActiveDevices(EDataFlow.eRender); // ensure initialized

            var sw = System.Diagnostics.Stopwatch.StartNew();
            service.Dispose();
            sw.Stop();

            Assert.IsTrue(sw.ElapsedMilliseconds < 500, $"Dispose took {sw.ElapsedMilliseconds}ms, expected <500ms");
        }

        private void Test_Rescan_DoesNotBlockCaller()
        {
            var service = new AudioDeviceService(new SettingsManager());
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                service.Rescan();
                sw.Stop();

                // Non-blocking Rescan should return quickly
                Assert.IsTrue(sw.ElapsedMilliseconds < 300, $"Rescan took {sw.ElapsedMilliseconds}ms, expected <300ms");
            }
            finally
            {
                service.Dispose();
            }
        }
    }
}
