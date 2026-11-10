using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Tests.Harness;
using QuickAudioSwitcher.Tests.Mocks;
using QuickAudioSwitcher.ViewModels;
using QuickAudioSwitcher.Views;

namespace QuickAudioSwitcher.Tests.Suites
{
    /// <summary>
    /// Drives the real flyout master-volume Slider (real XAML, bindings and handlers; mock audio devices) the way a
    /// user drags it, including down to 0 and back up. Regression for "dragging near 0% jumps to 100%".
    /// </summary>
    public class FlyoutSliderTests : ITestSuite
    {
        public string Name => "FlyoutSliderTests";
        public int Tier => 3;

        public void RegisterTests(TestRegistry registry)
        {
            registry.Add("Test_FlyoutSlider_DragToZeroAndBack_NeverJumps", Test_DragToZeroAndBack);
            registry.Add("Test_FlyoutSlider_FollowsVolumeChangedElsewhere_WithoutWritingItBack", Test_FollowsExternalChange);
        }

        private static void RunInSta(Action action)
        {
            Exception? error = null;
            var t = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        }

        private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T match) yield return match;
                foreach (var deeper in FindAll<T>(child)) yield return deeper;
            }
        }

        private static void Pump()
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.Background, new Action(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        /// <summary>
        /// Regression: changing the volume with the Windows keys / tray mixer left the flyout slider where it was
        /// (the view model never listened to device volume changes). The follow-up must not echo the value back.
        /// </summary>
        private static void Test_FollowsExternalChange()
        {
            RunInSta(() =>
            {
                var devices = new MockAudioDeviceService();
                devices.AddDevice(new AudioDeviceInfo("{spk}", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active,
                    true, true, 1.0f, false, false, null, null));
                var sessions = new MockAudioSessionService();
                var vm = new FlyoutViewModel(devices, sessions, new AudioRoutingService(sessionService: sessions, deviceService: devices), dispatcher: a => a());
                vm.Refresh();
                var window = new FlyoutWindow(vm) { Left = -32000, Top = -32000, ShowActivated = false };
                window.Show();
                Pump();
                window.UpdateLayout();

                var slider = FindAll<Slider>(window).First(s => s.DataContext is DeviceViewModel);
                var dev = (DeviceViewModel)slider.DataContext;
                Assert.IsTrue(Math.Abs(slider.Value - 100) < 1.01, "Starts at 100%");

                int events = 0;
                devices.DeviceVolumeChanged += (_, _) => events++;

                devices.SetMasterVolume("{spk}", 0.48f); // a volume key is pressed in Windows
                Pump();
                Assert.IsTrue(Math.Abs(slider.Value - 48) < 1.01, $"Slider should follow the system volume, got {slider.Value}");
                Assert.AreEqual(1, events, "Updating the slider from the system must not write the value back to the device");

                devices.SetMasterVolume("{spk}", 0.50f);
                Pump();
                Assert.IsTrue(Math.Abs(slider.Value - 50) < 1.01, $"Next change is followed too, got {slider.Value}");
                Assert.AreEqual(2, events, "Still no echo writes");

                devices.SetMasterMute("{spk}", true);    // the mute key
                Pump();
                Assert.IsTrue(dev.IsMuted, "Mute changed elsewhere is shown");

                window.Close();
            });
        }

        private static void Test_DragToZeroAndBack()
        {
            RunInSta(() =>
            {
                var devices = new MockAudioDeviceService();
                devices.AddDevice(new AudioDeviceInfo("{spk}", "Speakers", "Speakers", EDataFlow.eRender, DeviceState.Active,
                    true, true, 0.9f, false, false, null, null));
                var sessions = new MockAudioSessionService();
                var vm = new FlyoutViewModel(devices, sessions, new AudioRoutingService(sessionService: sessions, deviceService: devices), dispatcher: a => a());
                vm.Refresh();
                var window = new FlyoutWindow(vm) { Left = -32000, Top = -32000, ShowActivated = false };
                window.Show();
                Pump();
                window.UpdateLayout();

                var slider = FindAll<Slider>(window).First(s => s.DataContext is DeviceViewModel);
                var dev = (DeviceViewModel)slider.DataContext;
                var trace = new List<string>();

                foreach (int target in new[] { 76, 52, 25, 10, 5, 3, 2, 1, 0, 1, 3, 7, 20, 2, 0, 0, 4, 13 })
                {
                    slider.Value = target;
                    Pump();
                    float real = devices.GetActiveDevices(EDataFlow.eRender).Single().MasterVolume;
                    trace.Add($"set {target} -> slider {slider.Value:0}, vm {dev.MasterVolumePercent:0}, device {real * 100:0}");
                    Assert.IsTrue(Math.Abs(slider.Value - target) < 1.01,
                        $"Slider jumped: wanted {target}, got {slider.Value}. Trace:\n" + string.Join("\n", trace));
                    Assert.IsTrue(Math.Abs(real * 100 - target) < 1.01,
                        $"Device volume diverged: wanted {target}, device {real * 100}. Trace:\n" + string.Join("\n", trace));
                }
                window.Close();
            });
        }
    }
}
