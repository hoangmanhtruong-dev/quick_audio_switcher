using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using QuickAudioSwitcher.Core.Interop;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Views
{
    public partial class MicStatusPillWindow : Window
    {
        private MicStatusPillViewModel? _viewModel;
        private nint _hwnd;
        private System.Windows.Threading.DispatcherTimer? _ctrlCheckTimer;
        private bool _tempCtrlUnlocked;

        public event EventHandler? OpenSettingsRequested;

        public MicStatusPillWindow()
        {
            QuickAudioSwitcher.Themes.ThemeResources.EnsureLoaded(this);
            InitializeComponent();
            SizeChanged += OnPillSizeChanged;
            Loaded += OnLoaded;
            DataContextChanged += OnDataContextChanged;
        }

        public MicStatusPillWindow(MicStatusPillViewModel viewModel) : this()
        {
            _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
            DataContext = _viewModel;
            AttachViewModel(_viewModel);
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is MicStatusPillViewModel vm && vm != _viewModel)
            {
                DetachViewModel();
                _viewModel = vm;
                AttachViewModel(_viewModel);
            }
        }

        private void AttachViewModel(MicStatusPillViewModel vm)
        {
            vm.PositionChanged += OnViewModelPositionChanged;
            vm.ClickThroughChanged += OnViewModelClickThroughChanged;
            vm.PropertyChanged += OnViewModelPropertyChanged;
            Visibility = vm.IsVisible ? Visibility.Visible : Visibility.Collapsed;
        }

        private void DetachViewModel()
        {
            if (_viewModel != null)
            {
                _viewModel.PositionChanged -= OnViewModelPositionChanged;
                _viewModel.ClickThroughChanged -= OnViewModelClickThroughChanged;
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MicStatusPillViewModel.IsVisible) && _viewModel != null)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    Visibility = _viewModel.IsVisible ? Visibility.Visible : Visibility.Collapsed;
                });
            }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hwnd = new WindowInteropHelper(this).Handle;

            // 1. Configure standard OSD extended styles: WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST
            int exStyle = Win32Native.GetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE);
            int newExStyle = exStyle | 
                             Win32Native.WS_EX_TOOLWINDOW | 
                             Win32Native.WS_EX_NOACTIVATE | 
                             Win32Native.WS_EX_TOPMOST;

            if (_viewModel?.IsClickThrough == true)
            {
                newExStyle |= Win32Native.WS_EX_TRANSPARENT;
                if (_ctrlCheckTimer == null)
                {
                    _ctrlCheckTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                    _ctrlCheckTimer.Tick += OnCtrlCheckTick;
                }
                _ctrlCheckTimer.Start();
            }

            Win32Native.SetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE, newExStyle);

            // 2. Configure Windows 11 DWM rounded corners and immersive dark mode
            int darkMode = 1;
            Win32Native.DwmSetWindowAttribute(_hwnd, Win32Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkMode, sizeof(int));
            
            int cornerPref = Win32Native.DWMWCP_ROUND;
            Win32Native.DwmSetWindowAttribute(_hwnd, Win32Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));

            // 3. Attempt DWM Acrylic backdrop if running on Windows 11
            int backdropType = Win32Native.DWMSBT_TRANSIENTWINDOW;
            Win32Native.DwmSetWindowAttribute(_hwnd, Win32Native.DWMWA_SYSTEMBACKDROP_TYPE, ref backdropType, sizeof(int));
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            ApplySavedCoordinates();
        }

        /// <summary>
        /// The pill sizes to its text ("Mic on" vs "Mic đang bật · Discord"). When it is docked near the right edge it
        /// grows to the left, and it is always kept fully on screen.
        /// </summary>
        private void OnPillSizeChanged(object sender, SizeChangedEventArgs e)
        {
            double vRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
            double oldRight = Left + e.PreviousSize.Width;
            if (e.WidthChanged && e.PreviousSize.Width > 0 && oldRight >= vRight - 80)
            {
                Left -= e.NewSize.Width - e.PreviousSize.Width; // keep the right edge where it was
            }
            KeepOnScreen();
        }

        private void KeepOnScreen()
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double width = ActualWidth > 0 ? ActualWidth : 180;
            double height = ActualHeight > 0 ? ActualHeight : 48;
            Left = Math.Clamp(Left, vLeft, Math.Max(vLeft, vLeft + SystemParameters.VirtualScreenWidth - width));
            Top = Math.Clamp(Top, vTop, Math.Max(vTop, vTop + SystemParameters.VirtualScreenHeight - height));
        }

        private void ApplySavedCoordinates()
        {
            double x = _viewModel?.PositionX ?? 1820;
            double y = _viewModel?.PositionY ?? 40;

            // Multi-monitor safety clamping
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vWidth = SystemParameters.VirtualScreenWidth;
            double vHeight = SystemParameters.VirtualScreenHeight;

            // If coordinates are invalid or off-screen, fallback to primary screen top-right
            if (x < vLeft || x > vLeft + vWidth - 100 || y < vTop || y > vTop + vHeight - 40)
            {
                x = SystemParameters.PrimaryScreenWidth - (ActualWidth > 0 ? ActualWidth : 180) - 40;
                y = 40;
            }

            Left = x;
            Top = y;
            KeepOnScreen();
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && (_viewModel == null || !_viewModel.IsClickThrough))
            {
                try
                {
                    DragMove();
                }
                catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
                ClampAndPersistCoordinates();
            }
        }

        private void ClampAndPersistCoordinates()
        {
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vWidth = SystemParameters.VirtualScreenWidth;
            double vHeight = SystemParameters.VirtualScreenHeight;

            double width = ActualWidth > 0 ? ActualWidth : 180;
            double height = ActualHeight > 0 ? ActualHeight : 36;

            double clampedX = Math.Clamp(Left, vLeft, vLeft + vWidth - width);
            double clampedY = Math.Clamp(Top, vTop, vTop + vHeight - height);

            Left = clampedX;
            Top = clampedY;

            _viewModel?.UpdatePosition((int)clampedX, (int)clampedY);
        }

        private void OnViewModelPositionChanged(object? sender, (int X, int Y) pos)
        {
            Dispatcher.BeginInvoke(() =>
            {
                Left = pos.X;
                Top = pos.Y;
            });
        }

        private void OnViewModelClickThroughChanged(object? sender, bool isClickThrough)
        {
            Dispatcher.BeginInvoke(() =>
            {
                ApplyClickThroughState(isClickThrough);
                if (isClickThrough)
                {
                    if (_ctrlCheckTimer == null)
                    {
                        _ctrlCheckTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
                        _ctrlCheckTimer.Tick += OnCtrlCheckTick;
                    }
                    _ctrlCheckTimer.Start();
                }
                else
                {
                    _ctrlCheckTimer?.Stop();
                    _tempCtrlUnlocked = false;
                }
            });
        }

        private void OnCtrlCheckTick(object? sender, EventArgs e)
        {
            if (_hwnd == nint.Zero || _viewModel == null || !_viewModel.IsClickThrough) return;

            // Fix UI-06: Holding Ctrl temporarily disables WS_EX_TRANSPARENT to allow user interaction
            bool isCtrlDown = (Win32Native.GetAsyncKeyState(Win32Native.VK_CONTROL) & 0x8000) != 0;
            if (isCtrlDown && !_tempCtrlUnlocked)
            {
                _tempCtrlUnlocked = true;
                ApplyClickThroughState(false);
            }
            else if (!isCtrlDown && _tempCtrlUnlocked)
            {
                _tempCtrlUnlocked = false;
                ApplyClickThroughState(true);
            }
        }

        private void ApplyClickThroughState(bool enable)
        {
            if (_hwnd == nint.Zero) return;
            int exStyle = Win32Native.GetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE);
            if (enable)
            {
                exStyle |= Win32Native.WS_EX_TRANSPARENT;
            }
            else
            {
                exStyle &= ~Win32Native.WS_EX_TRANSPARENT;
            }
            Win32Native.SetWindowLong(_hwnd, Win32Native.GWL_EXSTYLE, exStyle);
        }

        private void OnToggleClickThroughClick(object sender, RoutedEventArgs e)
        {
            _viewModel?.ToggleClickThrough();
        }

        private void OnResetPositionClick(object sender, RoutedEventArgs e)
        {
            double defaultX = SystemParameters.PrimaryScreenWidth - (ActualWidth > 0 ? ActualWidth : 180) - 40;
            double defaultY = 40;
            Left = defaultX;
            Top = defaultY;
            _viewModel?.UpdatePosition((int)defaultX, (int)defaultY);
        }

        private void OnHidePillClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel != null)
            {
                _viewModel.IsVisible = false;
            }
            else
            {
                Visibility = Visibility.Collapsed;
            }
        }

        private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
        {
            OpenSettingsRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
