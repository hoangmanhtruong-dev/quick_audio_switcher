using QuickAudioSwitcher.Localization;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.Core.Models;
using QuickAudioSwitcher.Core.Services;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;
using Button = System.Windows.Controls.Button;
using MenuItem = System.Windows.Controls.MenuItem;

namespace QuickAudioSwitcher.Views
{
    /// <summary>
    /// The full panel: click the island and it grows into the list of playback and recording devices. One click on a
    /// device switches to it (so loudspeakers to headphones is two clicks: open, choose). Arrow keys + Enter work too.
    /// It is the only state that takes keyboard focus; it closes on Esc, on a click elsewhere, or after a choice.
    /// </summary>
    public partial class DynamicIslandWindow
    {
        private const double PanelWidth = 380, PanelMaxHeight = 480, PanelRadius = 20, WindowRestHeight = 180, WindowPanelHeight = 520;

        private sealed record PanelRow(string Id, EDataFlow Flow, string Name, bool IsHidden);

        private readonly List<Border> _panelRows = [];
        private int _panelIndex = -1;
        private bool _showAllDevices, _menuOpen;
        private nint _previousForeground;
        private System.Windows.Controls.TextBox? _renameBox;

        [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hWnd);

        /// <summary>The user chose "Settings" in the panel.</summary>
        public event Action? OpenSettingsRequested;
        /// <summary>The panel changed settings (favourites): the owner should save them.</summary>
        public event Action? SettingsEdited;

        private void InitializePanel()
        {
            Deactivated += (_, _) =>
            {
                if (_mode == Mode.Panel && !_menuOpen && _renameBox == null) CloseDevicePanel();
            };
            PreviewKeyDown += OnPanelKeyDown;
            Pill.MouseLeftButtonUp += (_, e) =>
            {
                if (e.Handled || _mode is not (Mode.Rest or Mode.Peek or Mode.Event)) return;
                _machine.Click(DateTime.UtcNow);
                ArmMachineTimer();
            };
        }

        /// <summary>Opens the full panel as a click would. Public for the snapshot tool.</summary>
        public void ExpandPanel()
        {
            _machine.Click(DateTime.UtcNow);
            ArmMachineTimer();
        }

        private void CloseDevicePanel()
        {
            _machine.ClosePanel();
            ArmMachineTimer();
        }

        /// <summary>Called by the state machine when it enters Panel.</summary>
        private void OpenPanelUi()
        {
            _mode = Mode.Panel;
            _previousForeground = GetForegroundWindow();
            BuildPanel();

            nint hwnd = new WindowInteropHelper(this).EnsureHandle();
            int ex = Win32Native.GetWindowLong(hwnd, Win32Native.GWL_EXSTYLE);
            Win32Native.SetWindowLong(hwnd, Win32Native.GWL_EXSTYLE, ex & ~Win32Native.WS_EX_NOACTIVATE);   // keys need the focus
            Height = WindowPanelHeight;
            Morph(PanelWidth, PanelPixelHeight(), PanelRadius, PanelPanel);
            try { Activate(); } catch (InvalidOperationException) { /* not shown yet (design-time / snapshot) */ }
            PanelPanel.Focus();
        }

        /// <summary>Called when the state machine leaves Panel: give the focus back and shrink the window.</summary>
        private void ClosePanelUi()
        {
            _renameBox = null;
            nint hwnd = new WindowInteropHelper(this).EnsureHandle();
            int ex = Win32Native.GetWindowLong(hwnd, Win32Native.GWL_EXSTYLE);
            Win32Native.SetWindowLong(hwnd, Win32Native.GWL_EXSTYLE, ex | Win32Native.WS_EX_NOACTIVATE);
            if (_previousForeground != 0 && GetForegroundWindow() == hwnd) SetForegroundWindow(_previousForeground);
            Height = WindowRestHeight;
        }

        private double PanelPixelHeight()
        {
            // headers + rows + footer, capped; the list scrolls beyond that
            double h = 12 + 10 + 2 * 36 + _panelRows.Count * 40 + 8 + 38;
            return Math.Clamp(h, 140, PanelMaxHeight);
        }

        // ------------------------------------------------------------------ content

        private void BuildPanel()
        {
            if (_devices == null) return;
            string? keepId = _panelIndex >= 0 && _panelIndex < _panelRows.Count ? (_panelRows[_panelIndex].Tag as PanelRow)?.Id : null;

            PanelList.Children.Clear();
            _panelRows.Clear();
            AddGroup(Loc.Get("Island_PanelPlayback"), EDataFlow.eRender);
            AddGroup(Loc.Get("Island_PanelRecording"), EDataFlow.eCapture);

            if (_panelRows.Count == 0)
                PanelList.Children.Add(new TextBlock { Text = Loc.Get("Island_NoDevice"), Foreground = (Brush)FindResource("IslandSubtext"), Margin = new Thickness(10, 12, 10, 12) });

            TxtPanelAll.Text = Loc.Get(_showAllDevices ? "Island_HideHidden" : "Island_ShowAll");
            // keep the highlighted row across refreshes; otherwise start on the device in use
            _panelIndex = keepId == null ? -1 : _panelRows.FindIndex(r => (r.Tag as PanelRow)?.Id == keepId);
            if (_panelIndex < 0) _panelIndex = Math.Max(0, _panelRows.FindIndex(r => r.Tag is PanelRow { Flow: EDataFlow.eRender } && IsInUse((PanelRow)r.Tag)));
            Highlight();
        }

        private bool IsInUse(PanelRow row) => row.Id == DefaultIdFor(row.Flow);

        private string? DefaultIdFor(EDataFlow flow) => flow == EDataFlow.eRender
            ? _devices?.GetDefaultDevice(EDataFlow.eRender, ERole.eMultimedia)?.Id
            : (_devices?.GetDefaultDevice(EDataFlow.eCapture, ERole.eCommunications) ?? _devices?.GetDefaultDevice(EDataFlow.eCapture, ERole.eMultimedia))?.Id;

        private void AddGroup(string title, EDataFlow flow)
        {
            var d = _settings.Devices;
            var favourites = flow == EDataFlow.eRender ? d.FavoriteRenderDeviceIds : d.FavoriteCaptureDeviceIds;
            var list = _devices!.GetActiveDevices(flow)
                .Where(x => _showAllDevices || !(x.IsHidden || d.HiddenDeviceIds.Contains(x.Id)))
                .OrderByDescending(x => favourites.Contains(x.Id))
                .ThenBy(x => DeviceChangeDetector.NameOf(x), StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            if (list.Count == 0) return;

            PanelList.Children.Add(new TextBlock
            {
                Text = title.ToUpperInvariant(), FontSize = 10, FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("IslandSubtext"), Margin = new Thickness(10, 8, 0, 4)
            });
            string? inUse = DefaultIdFor(flow);
            var names = DeviceNames.Disambiguate(list);
            foreach (var dev in list) PanelList.Children.Add(MakeRow(dev, flow, favourites.Contains(dev.Id), dev.Id == inUse, d.HiddenDeviceIds.Contains(dev.Id) || dev.IsHidden, names[dev.Id]));
        }

        private Border MakeRow(AudioDeviceInfo dev, EDataFlow flow, bool favourite, bool inUse, bool hidden, string name)
        {
            var info = new PanelRow(dev.Id, flow, name, hidden);
            var text = (Brush)FindResource("IslandText");
            var sub = (Brush)FindResource("IslandSubtext");

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = new SymbolIcon
            {
                Symbol = flow == EDataFlow.eCapture ? SymbolRegular.Mic24 : DeviceKinds.IsPersonalAudio(dev) ? SymbolRegular.Headphones24 : SymbolRegular.Speaker224,
                FontSize = 18, Foreground = text, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center
            };
            grid.Children.Add(icon);

            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(new TextBlock { Text = name, FontSize = 13, Foreground = text, TextTrimming = TextTrimming.CharacterEllipsis, Opacity = hidden ? 0.55 : 1 });
            if (dev.IsMuted) names.Children.Add(new TextBlock { Text = Loc.Get("Island_Muted"), FontSize = 10, Foreground = sub });
            Grid.SetColumn(names, 1);
            grid.Children.Add(names);

            var star = new Button { Style = (Style)FindResource("IslandButton"), Width = 30, Height = 28, Margin = new Thickness(2, 0, 2, 0), ToolTip = Loc.Get("Island_Favorite"),
                Content = new TextBlock { Text = favourite ? "" : "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 15,
                    Foreground = favourite ? Orange : text, Opacity = favourite ? 1 : 0.6 } };
            star.Click += (_, e) => { ToggleFavourite(dev.Id, flow); };
            Grid.SetColumn(star, 2);
            grid.Children.Add(star);

            var tick = new SymbolIcon { Symbol = SymbolRegular.Checkmark24, FontSize = 18, Foreground = Blue, Width = 22,
                VerticalAlignment = VerticalAlignment.Center, Visibility = inUse ? Visibility.Visible : Visibility.Hidden };
            Grid.SetColumn(tick, 3);
            grid.Children.Add(tick);

            var row = new Border
            {
                Child = grid, Tag = info, CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 6, 6, 6), Margin = new Thickness(0, 1, 0, 1),
                Background = inUse ? Frozen("#26FFFFFF") : Brushes.Transparent, Cursor = Cursors.Hand
            };
            row.MouseEnter += (_, _) => { _panelIndex = _panelRows.IndexOf(row); Highlight(); };
            row.MouseLeftButtonUp += (_, e) => { if (!e.Handled && _renameBox == null) ChooseRow(info); };
            row.ContextMenu = MakeMenu(info);
            _panelRows.Add(row);
            return row;
        }

        private void Highlight()
        {
            for (int i = 0; i < _panelRows.Count; i++)
            {
                var info = (PanelRow)_panelRows[i].Tag;
                bool selected = i == _panelIndex;
                _panelRows[i].Background = selected ? Frozen("#40FFFFFF") : IsInUse(info) ? Frozen("#26FFFFFF") : Brushes.Transparent;
                if (selected) _panelRows[i].BringIntoView();
            }
        }

        // ------------------------------------------------------------------ actions

        private void ChooseRow(PanelRow row)
        {
            if (!IsInUse(row)) UseDeviceRequested?.Invoke(row.Id, row.Flow);
            CloseDevicePanel();
        }

        private void ToggleFavourite(string id, EDataFlow flow)
        {
            var d = _settings.Devices;
            var list = flow == EDataFlow.eRender ? d.FavoriteRenderDeviceIds : d.FavoriteCaptureDeviceIds;
            if (!list.Remove(id)) list.Add(id);
            SettingsEdited?.Invoke();
            BuildPanel();
        }

        private ContextMenu MakeMenu(PanelRow row)
        {
            var menu = new ContextMenu();
            menu.Opened += (_, _) => _menuOpen = true;
            menu.Closed += (_, _) => { _menuOpen = false; };

            var comms = new MenuItem { Header = Loc.Get("Island_MenuComms") };
            comms.Click += (_, _) => { try { _devices?.SetDefaultDevice(row.Id, ERole.eCommunications); } catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); } };
            menu.Items.Add(comms);

            var rename = new MenuItem { Header = Loc.Get("Island_MenuRename") };
            rename.Click += (_, _) => BeginRename(row);
            menu.Items.Add(rename);

            var hide = new MenuItem { Header = Loc.Get(row.IsHidden ? "Island_MenuShow" : "Island_MenuHide") };
            hide.Click += (_, _) => { _devices?.SetDeviceHidden(row.Id, !row.IsHidden); BuildPanel(); Morph(PanelWidth, PanelPixelHeight(), PanelRadius, PanelPanel); };
            menu.Items.Add(hide);
            return menu;
        }

        /// <summary>Swaps the name for a text box; Enter keeps it, Esc cancels, an empty name restores the original.</summary>
        private void BeginRename(PanelRow row)
        {
            var border = _panelRows.FirstOrDefault(b => (b.Tag as PanelRow)?.Id == row.Id);
            if (border?.Child is not Grid grid || grid.Children.OfType<StackPanel>().FirstOrDefault() is not StackPanel names) return;

            var box = new System.Windows.Controls.TextBox { Text = row.Name, FontSize = 13, MinWidth = 120, Padding = new Thickness(4, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center };
            _renameBox = box;
            Grid.SetColumn(box, 1);
            names.Visibility = Visibility.Collapsed;
            grid.Children.Add(box);

            void Finish(bool commit)
            {
                if (_renameBox != box) return;
                _renameBox = null;
                if (commit) _devices?.SetDeviceAlias(row.Id, string.IsNullOrWhiteSpace(box.Text) || box.Text.Trim() == row.Name ? null : box.Text.Trim());
                BuildPanel();
                PanelPanel.Focus();
            }
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { Finish(true); e.Handled = true; }
                else if (e.Key == Key.Escape) { Finish(false); e.Handled = true; }
            };
            box.LostKeyboardFocus += (_, _) => Finish(true);
            Activate();
            box.Focus();
            box.SelectAll();
        }

        private void OnPanelKeyDown(object sender, KeyEventArgs e)
        {
            if (_mode != Mode.Panel || _renameBox != null) return;
            switch (e.Key)
            {
                case Key.Escape: CloseDevicePanel(); e.Handled = true; break;
                case Key.Down when _panelRows.Count > 0: _panelIndex = (_panelIndex + 1) % _panelRows.Count; Highlight(); e.Handled = true; break;
                case Key.Up when _panelRows.Count > 0: _panelIndex = (_panelIndex - 1 + _panelRows.Count) % _panelRows.Count; Highlight(); e.Handled = true; break;
                case Key.Enter when _panelIndex >= 0 && _panelIndex < _panelRows.Count: ChooseRow((PanelRow)_panelRows[_panelIndex].Tag); e.Handled = true; break;
            }
        }

        private void OnPanelAllClicked(object sender, RoutedEventArgs e)
        {
            _showAllDevices = !_showAllDevices;
            BuildPanel();
            Morph(PanelWidth, PanelPixelHeight(), PanelRadius, PanelPanel);
        }

        private void OnPanelSettingsClicked(object sender, RoutedEventArgs e)
        {
            CloseDevicePanel();
            OpenSettingsRequested?.Invoke();
        }

        private void OnPanelSoundClicked(object sender, RoutedEventArgs e)
        {
            CloseDevicePanel();
            try { Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); }
            catch (Exception ex) { DiagnosticLogger.Instance.LogSwallowed(ex); }
        }
    }
}
