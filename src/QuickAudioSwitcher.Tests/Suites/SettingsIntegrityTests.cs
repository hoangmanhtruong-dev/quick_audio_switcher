using System;
using System.IO;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites
{
    /// <summary>
    /// Regression tests for v2.1: settings must live in ONE shared instance so that independent writers
    /// (trial, review counter, Settings window) never overwrite each other's data on disk.
    /// </summary>
    public class SettingsIntegrityTests : ITestSuite
    {
        public string Name => "SettingsIntegrityTests";
        public int Tier => 2;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_Settings_CurrentSettings_IsStableSharedInstance", Test_CurrentSettings_IsStableSharedInstance);
            registry.Add("Test_Settings_IndependentWriters_DoNotClobberEachOther", Test_IndependentWriters_DoNotClobberEachOther);
            registry.Add("Test_Settings_ResetToDefaults_PreservesLicenseAndIdentity", Test_ResetToDefaults_PreservesLicenseAndIdentity);
        }

        private static string NewTempDir() =>
            Path.Combine(Path.GetTempPath(), "qas_settings_integrity_" + Guid.NewGuid().ToString("N"));

        private static void Test_CurrentSettings_IsStableSharedInstance()
        {
            string dir = NewTempDir();
            try
            {
                var mgr = new SettingsManager(dir);
                var a = mgr.CurrentSettings;
                mgr.SaveSettings(a);
                Assert.IsTrue(ReferenceEquals(a, mgr.CurrentSettings), "Saving the shared instance must not replace it");
            }
            finally { TryDelete(dir); }
        }

        private static void Test_IndependentWriters_DoNotClobberEachOther()
        {
            string dir = NewTempDir();
            try
            {
                var mgr = new SettingsManager(dir);
                var trialStart = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

                // Writer 1 (license service): starts the trial.
                var s1 = mgr.CurrentSettings;
                s1.License.IsTrialStarted = true;
                s1.License.TrialStartDateUtc = trialStart;
                mgr.SaveSettings(s1);

                // Writer 2 (Settings window): changes the theme and saves.
                var s2 = mgr.CurrentSettings;
                s2.General.Theme = "Light";
                mgr.SaveSettings(s2);

                var reloaded = new SettingsManager(dir).CurrentSettings;
                Assert.IsTrue(reloaded.License.IsTrialStarted, "Trial flag lost after another writer saved");
                Assert.AreEqual(trialStart, reloaded.License.TrialStartDateUtc, "Trial date lost after another writer saved");
                Assert.AreEqual("Light", reloaded.General.Theme);
            }
            finally { TryDelete(dir); }
        }

        private static void Test_ResetToDefaults_PreservesLicenseAndIdentity()
        {
            string dir = NewTempDir();
            try
            {
                var mgr = new SettingsManager(dir);
                var shared = mgr.CurrentSettings;
                shared.General.Theme = "Light";
                shared.General.VolumeStepPercent = 17;
                shared.License.IsTrialStarted = true;
                shared.License.TrialStartDateUtc = DateTime.UtcNow.AddDays(-2);
                shared.License.SuccessfulActionsCount = 12;
                mgr.SaveSettings(shared);

                mgr.ResetToDefaults();

                var defaults = new AppSettings();
                Assert.IsTrue(ReferenceEquals(shared, mgr.CurrentSettings), "Reset must keep the shared instance");
                Assert.AreEqual(defaults.General.Theme, shared.General.Theme);
                Assert.AreEqual(defaults.General.VolumeStepPercent, shared.General.VolumeStepPercent);
                Assert.IsTrue(shared.License.IsTrialStarted, "Reset must not restart the trial");
                Assert.AreEqual(12, shared.License.SuccessfulActionsCount);

                var reloaded = new SettingsManager(dir).CurrentSettings;
                Assert.IsTrue(reloaded.License.IsTrialStarted, "Reset must persist license state");
                Assert.AreEqual(defaults.General.Theme, reloaded.General.Theme);
            }
            finally { TryDelete(dir); }
        }

        private static void TryDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { }
        }
    }
}
