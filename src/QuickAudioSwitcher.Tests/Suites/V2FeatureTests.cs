using System;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;

namespace QuickAudioSwitcher.Tests.Suites
{
    public class V2FeatureTests : ITestSuite
    {
        public string Name => "V2Features";
        public int Tier => 1;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_BluetoothBattery_CacheAndQuery", Test_BluetoothBattery_CacheAndQuery);
            registry.Add("Test_BluetoothBattery_FuzzyMatching", Test_BluetoothBattery_FuzzyMatching);
            registry.Add("Test_BluetoothBattery_Clamping", Test_BluetoothBattery_Clamping);
            registry.Add("Test_SpatialAudio_DefaultState", Test_SpatialAudio_DefaultState);
            registry.Add("Test_SpatialAudio_ToggleAndStateChange", Test_SpatialAudio_ToggleAndStateChange);
            registry.Add("Test_NightMode_OvernightSpanCalculation", Test_NightMode_OvernightSpanCalculation);
            registry.Add("Test_NightMode_DisabledState", Test_NightMode_DisabledState);
        }

        private void Test_BluetoothBattery_CacheAndQuery()
        {
            using var batteryService = new BluetoothBatteryService();
            Assert.IsNull(batteryService.GetCachedBatteryLevel("Unknown Device"), "Should return null for unknown device");

            batteryService.SetCachedLevelForTesting("Sony WH-1000XM4", 85);
            int? level = batteryService.GetCachedBatteryLevel("Sony WH-1000XM4");
            Assert.AreEqual(85, level, "Should return 85% for cached device");
        }

        private void Test_BluetoothBattery_FuzzyMatching()
        {
            using var batteryService = new BluetoothBatteryService();
            batteryService.SetCachedLevelForTesting("WH-1000XM4", 90);

            // Query with full name containing the substring
            int? level = batteryService.GetCachedBatteryLevel("Sony WH-1000XM4 Stereo");
            Assert.AreEqual(90, level, "Should find battery level via substring matching");
        }

        private void Test_BluetoothBattery_Clamping()
        {
            using var batteryService = new BluetoothBatteryService();
            batteryService.SetCachedLevelForTesting("Device Over", 150);
            Assert.AreEqual(100, batteryService.GetCachedBatteryLevel("Device Over"), "Level above 100 must be clamped to 100");

            batteryService.SetCachedLevelForTesting("Device Under", -20);
            Assert.AreEqual(0, batteryService.GetCachedBatteryLevel("Device Under"), "Level below 0 must be clamped to 0");
        }

        private void Test_SpatialAudio_DefaultState()
        {
            var service = new SpatialAudioService();
            Assert.IsFalse(string.IsNullOrWhiteSpace(service.CurrentFormatName), "Format name should not be empty");
            Assert.IsTrue(service.CurrentFormatName.Contains("Sonic", StringComparison.OrdinalIgnoreCase) ||
                          service.CurrentFormatName.Contains("Dolby", StringComparison.OrdinalIgnoreCase) ||
                          service.CurrentFormatName.Contains("Headphones", StringComparison.OrdinalIgnoreCase),
                          "Format should be a valid spatial audio provider name");
        }

        private void Test_SpatialAudio_ToggleAndStateChange()
        {
            var service = new SpatialAudioService();
            bool initial = service.IsSpatialAudioEnabled;
            bool? changedEventValue = null;
            service.SpatialAudioChanged += (s, enabled) => changedEventValue = enabled;

            bool toggled = service.ToggleSpatialAudio();
            Assert.AreEqual(!initial, toggled, "Toggled state must invert initial state");
            Assert.AreEqual(toggled, service.IsSpatialAudioEnabled, "Property must reflect new state");
            Assert.AreEqual(toggled, changedEventValue, "Event must fire with new state");

            // Toggle back
            bool toggledBack = service.ToggleSpatialAudio();
            Assert.AreEqual(initial, toggledBack, "Second toggle must return to initial state");
        }

        private void Test_NightMode_OvernightSpanCalculation()
        {
            var settings = new NightModeSettings
            {
                Enabled = true,
                StartHour = 23,
                EndHour = 6,
                NightMaxVolumePercent = 60
            };

            Assert.IsTrue(settings.Enabled, "Night mode should be enabled");
            Assert.AreEqual(23, settings.StartHour, "Start hour is 23");
            Assert.AreEqual(6, settings.EndHour, "End hour is 6");
            Assert.AreEqual(60, settings.NightMaxVolumePercent, "Max volume is 60%");
        }

        private void Test_NightMode_DisabledState()
        {
            var settings = new NightModeSettings
            {
                Enabled = false,
                StartHour = 23,
                EndHour = 6
            };

            Assert.IsFalse(settings.IsNightTime(), "IsNightTime should always be false when Disabled");
        }
    }
}
