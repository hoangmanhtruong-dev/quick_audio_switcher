using System;
using System.Windows;
using System.Windows.Input;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Views
{
    /// <summary>Ctrl+Alt+P: type to switch device / profile / run an action. Esc or clicking away closes it.</summary>
    public partial class CommandPaletteWindow : Window
    {
        private readonly CommandPaletteViewModel _vm;
        private bool _closing;

        public CommandPaletteWindow(CommandPaletteViewModel viewModel)
        {
            _vm = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _vm;
            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();
            Loaded += (_, _) =>
            {
                Activate();
                QueryBox.Focus();
                Keyboard.Focus(QueryBox);
            };
            Closing += (_, _) => _closing = true;
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    SafeClose();
                    e.Handled = true;
                    break;
                case Key.Down:
                    _vm.MoveSelection(+1);
                    ScrollToSelection();
                    e.Handled = true;
                    break;
                case Key.Up:
                    _vm.MoveSelection(-1);
                    ScrollToSelection();
                    e.Handled = true;
                    break;
                case Key.Enter:
                    RunSelected();
                    e.Handled = true;
                    break;
            }
        }

        private void OnResultActivated(object sender, MouseButtonEventArgs e) => RunSelected();

        private void RunSelected()
        {
            var item = _vm.SelectedItem ?? (_vm.Results.Count > 0 ? _vm.Results[0] : null);
            if (item == null) return;

            // Close first and give Windows a moment to return focus to the previous app, so actions that look
            // at the foreground window (focus mode) see the app the user was in, not this palette.
            SafeClose();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try { item.Execute(); }
                catch (Exception ex) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogError("[CommandPalette] Command failed", ex); }
            };
            timer.Start();
        }

        private void ScrollToSelection()
        {
            if (_vm.SelectedItem != null) ResultsList.ScrollIntoView(_vm.SelectedItem);
        }

        private void OnDeactivated(object? sender, EventArgs e) => SafeClose();

        private void SafeClose()
        {
            if (_closing) return;
            _closing = true;
            Close();
        }
    }
}
