using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using QuickAudioSwitcher.Localization;

namespace QuickAudioSwitcher.Views;

public partial class ObsAudioSetupWindow : Window
{
    private sealed record GameWindow(string Label, string Executable, string Key);
    private readonly IAudioDeviceService _devices;
    private readonly IReadOnlyList<AutoSwitchRule> _rules;
    private readonly IProfileManager _profiles;
    private readonly CancellationTokenSource _closing = new();
    private bool _refreshing;

    public ObsAudioSetupWindow(IAudioDeviceService devices, IProfileManager profiles, IReadOnlyList<AutoSwitchRule> rules)
    {
        _devices = devices;
        _profiles = profiles;
        _rules = rules;
        InitializeComponent();
        QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
        Loaded += async (_, _) => await RefreshAsync();
        Closed += (_, _) => _closing.Cancel();
    }

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            var configuredGames = _rules.Where(rule => rule.IsGameMode).SelectMany(rule => rule.TargetProcesses)
                .Select(Path.GetFileNameWithoutExtension).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var found = await Task.Run(() => FindWindows(configuredGames));
            if (_closing.IsCancellationRequested) return;
            var microphones = _devices.GetActiveDevices(EDataFlow.eCapture);
            Mic.ItemsSource = microphones;
            Mic.SelectedValue = _devices.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications)?.Id;
            Game.ItemsSource = found;
            if (found.Count > 0) Game.SelectedIndex = 0;
            Status.Text = found.Count == 0 ? Loc.Get("Obs_NoGame") : "";
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Instance.LogSwallowed(ex);
            Status.Text = Loc.Format("Obs_Error", ex.Message);
        }
        finally { _refreshing = false; }
    }

    private void GameChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Game.SelectedItem is not GameWindow game) return;
        var rule = _rules.FirstOrDefault(candidate => candidate.IsGameMode && candidate.TargetProcesses.Any(name =>
            string.Equals(Path.GetFileNameWithoutExtension(name), Path.GetFileNameWithoutExtension(game.Executable),
                StringComparison.OrdinalIgnoreCase)));
        var profile = rule == null ? null : _profiles.GetProfile(rule.TargetProfileId);
        if (profile == null) return;
        string mic = DefaultDeviceOverride.Resolve(_devices, EDataFlow.eCapture,
            profile.CaptureDeviceId, profile.FallbackCaptureDeviceId);
        if (_devices.GetActiveDevices(EDataFlow.eCapture).Any(device => device.Id == mic)) Mic.SelectedValue = mic;
    }

    private async void CreateClick(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Port.Text, out int port) || port is < 1 or > 65535 ||
            Game.SelectedItem is not GameWindow game || Mic.SelectedValue is not string mic)
        {
            Status.Text = Loc.Get("Obs_Required");
            return;
        }

        Create.IsEnabled = false;
        Status.Text = Loc.Get("Obs_Working");
        try
        {
            string scene = await ObsAudioSetup.CreateSceneAsync(port, Password.Password, game.Key, game.Executable, mic, _closing.Token);
            Status.Text = Loc.Format("Obs_Created", scene);
        }
        catch (OperationCanceledException)
        {
            if (!_closing.IsCancellationRequested) Status.Text = Loc.Get("Obs_Timeout");
        }
        catch (WebSocketException)
        {
            Status.Text = Loc.Get("Obs_ConnectionError");
        }
        catch (Exception ex)
        {
            Status.Text = Loc.Format("Obs_Error", ex.Message);
        }
        finally
        {
            Password.Clear();
            Create.IsEnabled = true;
        }
    }

    private static List<GameWindow> FindWindows(IReadOnlySet<string?> configuredGames)
    {
        var windows = new List<GameWindow>();
        int session;
        using (var current = Process.GetCurrentProcess()) session = current.SessionId;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.SessionId != session || process.Id == Environment.ProcessId) continue;
                    nint window = process.MainWindowHandle;
                    if (window == 0) continue;
                    string title = process.MainWindowTitle;
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    var className = new StringBuilder(256);
                    if (GetClassName(window, className, className.Capacity) == 0) continue;
                    string executable = process.ProcessName + ".exe";
                    windows.Add(new GameWindow($"{title} ({executable})", executable,
                        ObsAudioSetup.EncodeWindow(title, className.ToString(), executable)));
                }
                catch (InvalidOperationException) { /* The window closed during enumeration. */ }
                catch (System.ComponentModel.Win32Exception) { /* The process is unavailable. */ }
            }
        }

        return windows.OrderByDescending(window => configuredGames.Contains(Path.GetFileNameWithoutExtension(window.Executable)))
            .ThenBy(window => window.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder className, int capacity);
}
