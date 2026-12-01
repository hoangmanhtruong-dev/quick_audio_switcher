using System;
using System.IO;
using System.Threading.Tasks;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Services;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class LicenseServiceTests : ITestSuite
    {
        public string Name => "LicenseService";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_MockLicenseService_InitialStateFree", Test_MockLicenseService_InitialStateFree);
            registry.Add("Test_MockLicenseService_SetProLifetime", Test_MockLicenseService_SetProLifetime);
            registry.Add("Test_MockLicenseService_PurchasePro", Test_MockLicenseService_PurchasePro);
            registry.Add("Test_MockLicenseService_RestorePurchases", Test_MockLicenseService_RestorePurchases);
            registry.Add("Test_MockLicenseService_EventDebounce", Test_MockLicenseService_EventDebounce);
            registry.Add("Test_MockLicenseService_ConcurrencyStress", Test_MockLicenseService_ConcurrencyStress);
            registry.Add("Test_MockLicenseService_TrialState_Initial", Test_MockLicenseService_TrialState_Initial);
            registry.Add("Test_MockLicenseService_StartTrial", Test_MockLicenseService_StartTrial);
            registry.Add("Test_MockLicenseService_TrialExpiry", Test_MockLicenseService_TrialExpiry);
            registry.Add("Test_StoreLicenseService_TrialLengthIs3Days", Test_StoreLicenseService_TrialLengthIs3Days);
            registry.Add("Test_StoreLicenseService_AutoTrialOnFirstLaunch", Test_StoreLicenseService_AutoTrialOnFirstLaunch);
        }

        private void Test_MockLicenseService_InitialStateFree()
        {
            var licenseService = new MockLicenseService();
            Assert.AreEqual(LicenseStatus.Free, licenseService.CurrentStatus, "Default status must be Free");
            Assert.IsFalse(licenseService.IsPro, "Default IsPro must be false");
        }

        private void Test_MockLicenseService_SetProLifetime()
        {
            var licenseService = new MockLicenseService();
            LicenseStatus? reportedStatus = null;
            licenseService.LicenseChanged += (s, status) => reportedStatus = status;

            licenseService.SetLicenseStatus(LicenseStatus.ProLifetime);

            Assert.AreEqual(LicenseStatus.ProLifetime, licenseService.CurrentStatus, "Status must be ProLifetime");
            Assert.IsTrue(licenseService.IsPro, "IsPro must be true for ProLifetime");
            Assert.AreEqual(LicenseStatus.ProLifetime, reportedStatus, "LicenseChanged event must be fired with ProLifetime");
        }

        private void Test_MockLicenseService_PurchasePro()
        {
            var licenseService = new MockLicenseService();
            var task = licenseService.PurchaseProAsync();
            var result = task.GetAwaiter().GetResult();

            Assert.IsTrue(result.IsSuccess, "Purchase result must be success");
            Assert.AreEqual(PurchaseStatus.Succeeded, result.Status, "Status must be Succeeded");
            Assert.IsTrue(licenseService.IsPro, "IsPro must be true after purchase");
        }

        private void Test_MockLicenseService_RestorePurchases()
        {
            var licenseService = new MockLicenseService();
            var task = licenseService.RestorePurchasesAsync();
            var restored = task.GetAwaiter().GetResult();

            Assert.IsTrue(restored, "RestorePurchases must return true");
            Assert.IsTrue(licenseService.IsPro, "IsPro must be true after restore");
            Assert.AreEqual(LicenseStatus.ProLifetime, licenseService.CurrentStatus, "Status must be ProLifetime");
        }

        private void Test_MockLicenseService_EventDebounce()
        {
            var licenseService = new MockLicenseService(LicenseStatus.Free);
            int eventCount = 0;
            licenseService.LicenseChanged += (s, e) => eventCount++;

            licenseService.SetLicenseStatus(LicenseStatus.Free); // Same status
            Assert.AreEqual(0, eventCount, "Setting identical status must not trigger event");

            licenseService.SetLicenseStatus(LicenseStatus.ProLifetime);
            Assert.AreEqual(1, eventCount, "Setting different status must trigger event once");

            licenseService.SetLicenseStatus(LicenseStatus.ProLifetime);
            Assert.AreEqual(1, eventCount, "Setting same Pro status again must not re-trigger event");
        }

        private void Test_MockLicenseService_ConcurrencyStress()
        {
            var licenseService = new MockLicenseService();
            int threads = 10;
            int iterations = 1000;
            var tasks = new Task[threads];

            for (int i = 0; i < threads; i++)
            {
                int threadId = i;
                tasks[i] = Task.Run(() =>
                {
                    for (int j = 0; j < iterations; j++)
                    {
                        var status = (j % 2 == 0) ? LicenseStatus.Free : LicenseStatus.ProLifetime;
                        licenseService.SetLicenseStatus(status);
                        var isPro = licenseService.IsPro;
                        var current = licenseService.CurrentStatus;
                    }
                });
            }

            Task.WaitAll(tasks);
            // Must complete without exceptions
            Assert.IsTrue(true, "Concurrency stress test completed cleanly");
        }

        private void Test_MockLicenseService_TrialState_Initial()
        {
            var licenseService = new MockLicenseService(LicenseStatus.Free);
            Assert.IsFalse(licenseService.IsTrialStarted, "Trial should not be started initially");
            Assert.IsFalse(licenseService.IsTrialActive, "Trial should not be active initially");
            Assert.IsFalse(licenseService.IsTrialExpired, "Trial should not be expired initially");
            Assert.AreEqual(0, licenseService.DaysRemainingInTrial, "Days remaining should be 0");
            Assert.IsFalse(licenseService.IsPro, "Should not be pro initially");
        }

        private void Test_MockLicenseService_StartTrial()
        {
            var licenseService = new MockLicenseService(LicenseStatus.Free);
            LicenseStatus? changedStatus = null;
            licenseService.LicenseChanged += (s, st) => changedStatus = st;

            bool started = licenseService.StartTrial();
            Assert.IsTrue(started, "StartTrial should return true first time");
            Assert.IsTrue(licenseService.IsTrialStarted, "Trial should be marked as started");
            Assert.IsTrue(licenseService.IsTrialActive, "Trial should be active");
            Assert.IsFalse(licenseService.IsTrialExpired, "Trial should not be expired");
            Assert.AreEqual(7, licenseService.DaysRemainingInTrial, "Should have 7 days remaining");
            Assert.IsTrue(licenseService.IsPro, "IsPro should be true during active trial");
            Assert.AreEqual(LicenseStatus.TrialActive, licenseService.CurrentStatus, "Status should be TrialActive");
            Assert.AreEqual(LicenseStatus.TrialActive, changedStatus, "LicenseChanged should fire with TrialActive");

            // Second start should fail
            bool secondStart = licenseService.StartTrial();
            Assert.IsFalse(secondStart, "Cannot start trial twice");
        }

        private void Test_MockLicenseService_TrialExpiry()
        {
            var licenseService = new MockLicenseService(LicenseStatus.Free);
            // Simulate trial started 8 days ago (expired)
            licenseService.SetTrialState(started: true, startDate: DateTime.UtcNow.AddDays(-8), durationDays: 7);

            Assert.IsTrue(licenseService.IsTrialStarted, "Trial was started");
            Assert.IsFalse(licenseService.IsTrialActive, "Trial should not be active");
            Assert.IsTrue(licenseService.IsTrialExpired, "Trial must be expired after 8 days");
            Assert.AreEqual(0, licenseService.DaysRemainingInTrial, "0 days remaining");
            Assert.IsFalse(licenseService.IsPro, "IsPro must be false when trial is expired");

            // Simulate active trial started 3 days ago (4 days remaining)
            licenseService.SetTrialState(started: true, startDate: DateTime.UtcNow.AddDays(-3), durationDays: 7);
            Assert.IsTrue(licenseService.IsTrialActive, "Trial should be active 3 days in");
            Assert.IsFalse(licenseService.IsTrialExpired, "Trial should not be expired 3 days in");
            Assert.AreEqual(4, licenseService.DaysRemainingInTrial, "4 days remaining");
            Assert.IsTrue(licenseService.IsPro, "IsPro must be true 3 days in");
        }

        private void Test_StoreLicenseService_TrialLengthIs3Days()
        {
            Assert.AreEqual(3, StoreLicenseService.TrialLengthDays, "StoreLicenseService.TrialLengthDays must be 3");
            Assert.AreEqual(3, new LicenseSettings().TrialDurationDays, "Default LicenseSettings.TrialDurationDays must be 3");
            Assert.AreEqual(3, FreeProProgram.WelcomeTrialDays, "FreeProProgram.WelcomeTrialDays must be 3");
        }

        private void Test_StoreLicenseService_AutoTrialOnFirstLaunch()
        {
            string freshDir = Path.Combine(Path.GetTempPath(), "qas_lic_auto_" + Guid.NewGuid().ToString("N"));
            var freshMgr = new SettingsManager(freshDir);
            var svc = new StoreLicenseService(settingsManager: freshMgr);

            Assert.IsTrue(svc.IsTrialStarted, "Auto-trial must be started automatically on first launch");
            Assert.IsTrue(svc.IsTrialActive, "Auto-trial must be active on first launch");
            Assert.IsFalse(svc.IsTrialExpired, "Auto-trial must not be expired on first launch");
            Assert.IsTrue(svc.IsPro, "IsPro must be true during auto-activated 3-day trial");
            Assert.AreEqual(LicenseStatus.TrialActive, svc.CurrentStatus, "Status must be TrialActive after auto-trial");
            Assert.AreEqual(3, svc.DaysRemainingInTrial, "Auto-trial must have 3 days remaining");
            Assert.IsFalse(svc.StartTrial(), "Cannot start trial again after auto-activation");
            Assert.IsTrue(freshMgr.CurrentSettings.License.IsTrialStarted, "Auto-trial state must persist in settings");
            Assert.AreEqual(3, freshMgr.CurrentSettings.License.TrialDurationDays, "Auto-trial duration must be 3 days");

            // Expired 3-day trial (started 4 days ago) must end cleanly and not re-activate
            string expiredDir = Path.Combine(Path.GetTempPath(), "qas_lic_exp_" + Guid.NewGuid().ToString("N"));
            var expiredMgr = new SettingsManager(expiredDir);
            expiredMgr.CurrentSettings.License.IsTrialStarted = true;
            expiredMgr.CurrentSettings.License.TrialStartDateUtc = DateTime.UtcNow.AddDays(-4);
            expiredMgr.CurrentSettings.License.TrialDurationDays = 3;
            expiredMgr.CurrentSettings.License.FreeProEndsUtc = DateTime.UtcNow.AddDays(3);

            var expiredSvc = new StoreLicenseService(settingsManager: expiredMgr);
            Assert.IsTrue(expiredSvc.IsTrialStarted, "Expired trial must stay marked as started");
            Assert.IsFalse(expiredSvc.IsTrialActive, "Trial started 4 days ago must no longer be active");
            Assert.IsTrue(expiredSvc.IsTrialExpired, "Trial started 4 days ago must be expired after 3 days");
            Assert.IsFalse(expiredSvc.IsPro, "Expired 3-day trial must not grant Pro");
            Assert.AreEqual(0, expiredSvc.DaysRemainingInTrial, "Expired trial must have 0 days remaining");
        }
    }
}
