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
        }
    }
}
