using System;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using QuickAudioSwitcher.Localization;

namespace QuickAudioSwitcher.Views
{
    public partial class StartupSplashWindow : Window
    {
        private readonly DispatcherTimer _closeTimer;
        private bool _closing;

        public StartupSplashWindow()
        {
            InitializeComponent();

            var ver = Assembly.GetExecutingAssembly().GetName().Version;
            TxtVersion.Text = ver != null ? $"v{ver.Major}.{ver.Minor}.{ver.Build}" : "v3.4";
            TxtTagline.Text = Loc.Get("Splash_Tagline");

            _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1250) };
            _closeTimer.Tick += (_, _) => FadeOutAndClose();

            Loaded += OnLoaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            CardRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            CardScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            CardScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });

            double barWidth = Math.Max(200, ActualWidth - 76);
            ProgressFill.BeginAnimation(WidthProperty, new DoubleAnimation(0, barWidth, TimeSpan.FromMilliseconds(1180)) { EasingFunction = ease });

            _closeTimer.Start();
        }

        private void OnDismissClicked(object sender, MouseButtonEventArgs e) => FadeOutAndClose();

        private void FadeOutAndClose()
        {
            if (_closing) return;
            _closing = true;
            _closeTimer.Stop();

            var fadeOut = new DoubleAnimation(CardRoot.Opacity, 0, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (_, _) =>
            {
                try { Close(); } catch { }
            };
            CardRoot.BeginAnimation(OpacityProperty, fadeOut);
        }

        public static void ShowBrief()
        {
            try
            {
                var splash = new StartupSplashWindow();
                splash.Show();
            }
            catch (Exception ex)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(ex);
            }
        }
    }
}
