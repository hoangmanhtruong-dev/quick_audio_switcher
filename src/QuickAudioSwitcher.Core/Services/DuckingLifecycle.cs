using System;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Runs the smart-ducking engine only while it can do something: the setting is on and the user is Pro (or in the
    /// trial). A running engine polls 40 times a second and keeps the live peak meters going 60 times a second, so a
    /// disabled engine must not be running at all (it used to be started unconditionally, costing CPU for nothing).
    /// </summary>
    public sealed class DuckingLifecycle : IDisposable
    {
        private readonly ISmartDuckingEngine _engine;
        private readonly SettingsManager _settingsManager;
        private readonly ILicenseService? _license;
        private bool _started;

        public DuckingLifecycle(ISmartDuckingEngine engine, SettingsManager settingsManager, ILicenseService? license = null)
        {
            _engine = engine ?? throw new ArgumentNullException(nameof(engine));
            _settingsManager = settingsManager ?? throw new ArgumentNullException(nameof(settingsManager));
            _license = license;
        }

        /// <summary>True when the engine should be running right now.</summary>
        public bool ShouldRun =>
            _settingsManager.CurrentSettings.SmartDucking.Enabled && (_license == null || _license.IsPro);

        /// <summary>Starts following the settings and the licence, and applies the current state.</summary>
        public void Start()
        {
            if (_started) return;
            _started = true;
            _settingsManager.SettingsChanged += OnChanged;
            if (_license != null) _license.LicenseChanged += OnLicenseChanged;
            Reconcile();
        }

        private void OnChanged(object? sender, Models.AppSettings e) => Reconcile();
        private void OnLicenseChanged(object? sender, Models.LicenseStatus e) => Reconcile();

        /// <summary>Starts or stops the engine to match <see cref="ShouldRun"/>. Safe to call at any time.</summary>
        public void Reconcile()
        {
            if (ShouldRun) _engine.Start();   // no-op when it is already running
            else _engine.Stop();              // no-op when it is not; restores any volume it had lowered
        }

        public void Dispose()
        {
            if (!_started) return;
            _started = false;
            _settingsManager.SettingsChanged -= OnChanged;
            if (_license != null) _license.LicenseChanged -= OnLicenseChanged;
        }
    }
}
