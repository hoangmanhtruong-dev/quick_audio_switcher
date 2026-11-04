using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public class SettingsManager
    {
        private static readonly object _fileLock = new();
        private static SettingsManager? _instance;
        public static SettingsManager Instance => _instance ??= new SettingsManager();

        private readonly string _configDirectory;
        private readonly string _settingsFilePath;
        private readonly string _backupFilePath;

        private volatile AppSettings _cachedSettings = new();

        /// <summary>
        /// The single shared settings instance for the running app. Production code must read and mutate
        /// THIS object and then call <see cref="SaveSettings"/> / <see cref="SaveSettingsAsync"/>.
        /// Do not call <see cref="LoadSettings"/> to get a working copy: it re-reads the file into a NEW
        /// object, and saving that copy later silently overwrites changes made on the shared instance
        /// (this is how trial dates and review counters used to get lost).
        /// </summary>
        public AppSettings CurrentSettings => _cachedSettings;

        /// <summary>
        /// Resets every section to its default value in place (the shared instance keeps its identity, so
        /// all holders of <see cref="CurrentSettings"/> see the reset). License/trial state is preserved.
        /// </summary>
        public void ResetToDefaults()
        {
            var target = _cachedSettings;
            var defaults = new AppSettings();
            lock (target)
            {
                foreach (var prop in typeof(AppSettings).GetProperties())
                {
                    if (!prop.CanRead || !prop.CanWrite) continue;
                    if (prop.Name is nameof(AppSettings.License) or nameof(AppSettings.SchemaVersion)) continue;
                    prop.SetValue(target, prop.GetValue(defaults));
                }
            }
            SaveSettings(target);
        }

        public event EventHandler<AppSettings>? SettingsChanged;

        public Task SaveSettingsAsync(AppSettings settings)
        {
            _cachedSettings = settings;
            return Task.Run(() => SaveSettings(settings));
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public string ConfigDirectory => _configDirectory;
        public string SettingsFilePath => _settingsFilePath;

        public SettingsManager(string? configDirectory = null)
        {
            if (string.IsNullOrWhiteSpace(configDirectory))
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _configDirectory = Path.Combine(localAppData, "QuickAudioSwitcher", "Config");
            }
            else
            {
                _configDirectory = configDirectory;
            }

            _settingsFilePath = Path.Combine(_configDirectory, "settings.json");
            _backupFilePath = Path.Combine(_configDirectory, "settings.json.bak");

            _cachedSettings = LoadSettings();
        }

        /// <summary>
        /// Writes a portable backup of the user's configuration (profiles, rules, hotkeys, devices, appearance).
        /// License/trial state is never exported.
        /// </summary>
        public void ExportTo(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is required", nameof(path));
            string json;
            lock (_cachedSettings)
            {
                json = JsonSerializer.Serialize(_cachedSettings, JsonOptions);
            }
            var copy = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            copy.License = new LicenseSettings();
            File.WriteAllText(path, JsonSerializer.Serialize(copy, JsonOptions));
        }

        /// <summary>
        /// Replaces the configuration with a backup made by <see cref="ExportTo"/> (or an older settings.json),
        /// in place, keeping the current license/trial state. Throws <see cref="InvalidDataException"/> when the
        /// file is not a Quick Audio Switcher settings file; nothing is changed in that case.
        /// </summary>
        public void ImportFrom(string path)
        {
            AppSettings? imported;
            try
            {
                imported = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("Not a valid Quick Audio Switcher settings file.", ex);
            }
            if (imported == null || imported.General == null || imported.Hotkeys == null)
            {
                throw new InvalidDataException("Not a valid Quick Audio Switcher settings file.");
            }
            SettingsMigrator.Migrate(imported);

            var target = _cachedSettings;
            lock (target)
            {
                foreach (var prop in typeof(AppSettings).GetProperties())
                {
                    if (!prop.CanRead || !prop.CanWrite) continue;
                    if (prop.Name is nameof(AppSettings.License)) continue;
                    var value = prop.GetValue(imported);
                    if (value != null) prop.SetValue(target, value);
                }
            }
            SaveSettings(target);
        }

        public AppSettings LoadSettings()
        {
            lock (_fileLock)
            {
                try
                {
                    if (File.Exists(_settingsFilePath))
                    {
                        string json = File.ReadAllText(_settingsFilePath);
                        var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                        if (settings != null)
                        {
                            _cachedSettings = settings;
                            return settings;
                        }
                    }
                    else if (File.Exists(_backupFilePath))
                    {
                        string backupJson = File.ReadAllText(_backupFilePath);
                        var settings = JsonSerializer.Deserialize<AppSettings>(backupJson, JsonOptions);
                        if (settings != null)
                        {
                            _cachedSettings = settings;
                            return settings;
                        }
                    }
                }
                catch (Exception)
                {
                    // Fallback nếu JSON bị lỗi cú pháp
                    if (File.Exists(_backupFilePath))
                    {
                        try
                        {
                            string backupJson = File.ReadAllText(_backupFilePath);
                            var settings = JsonSerializer.Deserialize<AppSettings>(backupJson, JsonOptions);
                            if (settings != null)
                            {
                                _cachedSettings = settings;
                                return settings;
                            }
                        }
                        catch (System.Exception swallowedEx1) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1); }
                    }
                }

                var defaultSettings = new AppSettings();
                _cachedSettings = defaultSettings;
                return defaultSettings;
            }
        }

        /// <summary>
        /// Ghi cấu hình nguyên tử (Atomic Write) qua tệp tạm duy nhất, khóa đồng bộ hóa và File.Replace để chống hỏng file khi sập nguồn.
        /// </summary>
        public void SaveSettings(AppSettings settings)
        {
            lock (_fileLock)
            {
                _cachedSettings = settings;

                if (!Directory.Exists(_configDirectory))
                {
                    Directory.CreateDirectory(_configDirectory);
                }

                // Fix UI-07: Lock settings instance during serialization to prevent concurrent modification exceptions
                string json;
                lock (settings)
                {
                    json = JsonSerializer.Serialize(settings, JsonOptions);
                }

                if (!File.Exists(_settingsFilePath))
                {
                    File.WriteAllText(_settingsFilePath, json);
                }
                else
                {
                    string tempFile = Path.Combine(_configDirectory, $"settings.{Guid.NewGuid():N}.tmp");

                    try
                    {
                        File.WriteAllText(tempFile, json);

                        const int maxAttempts = 5;
                        for (int attempt = 1; attempt <= maxAttempts; attempt++)
                        {
                            try
                            {
                                if (File.Exists(_settingsFilePath))
                                {
                                    File.Replace(tempFile, _settingsFilePath, _backupFilePath, ignoreMetadataErrors: true);
                                }
                                else
                                {
                                    File.Move(tempFile, _settingsFilePath);
                                }
                                break;
                            }
                            catch (IOException) when (attempt < maxAttempts)
                            {
                                Thread.Sleep(10);
                            }
                        }
                    }
                    finally
                    {
                        if (File.Exists(tempFile))
                        {
                            try { File.Delete(tempFile); } catch (System.Exception swallowedEx2) { QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2); }
                        }
                    }
                }
            }

            SettingsChanged?.Invoke(this, settings);
        }
    }
}
