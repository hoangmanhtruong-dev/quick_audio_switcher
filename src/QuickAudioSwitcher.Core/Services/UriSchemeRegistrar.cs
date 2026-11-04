using System;
using System.IO;
using Microsoft.Win32;

namespace QuickAudioSwitcher.Core.Services
{
    public class UriSchemeRegistrar : IUriSchemeRegistrar
    {
        public const string DefaultScheme = "qas";
        private const string BaseClassesPath = @"Software\Classes";
        private readonly string _scheme;
        private readonly string _subKeyPath;

        public string ProtocolScheme => _scheme;

        public UriSchemeRegistrar(string scheme = DefaultScheme)
        {
            _scheme = string.IsNullOrWhiteSpace(scheme) ? DefaultScheme : scheme.Trim();
            _subKeyPath = $@"{BaseClassesPath}\{_scheme}";
        }

        public bool IsRegistered(string? executablePath = null)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(_subKeyPath);
                if (key == null) return false;

                var urlProtocol = key.GetValue("URL Protocol");
                if (urlProtocol == null) return false;

                using var cmdKey = Registry.CurrentUser.OpenSubKey($@"{_subKeyPath}\shell\open\command");
                if (cmdKey == null) return false;

                var cmdValue = cmdKey.GetValue("") as string;
                if (string.IsNullOrWhiteSpace(cmdValue)) return false;

                string targetExe = executablePath ?? ResolveExecutablePath();
                return cmdValue.Contains(targetExe, StringComparison.OrdinalIgnoreCase);
            }
            catch (System.Exception swallowedEx1)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx1);
                return false;
            }
        }

        public bool Register(string? executablePath = null)
        {
            try
            {
                string exePath = executablePath ?? ResolveExecutablePath();
                if (string.IsNullOrWhiteSpace(exePath)) return false;

                using var key = Registry.CurrentUser.CreateSubKey(_subKeyPath);
                if (key == null) return false;

                key.SetValue("", "URL:Quick Audio Switcher Protocol");
                key.SetValue("URL Protocol", "");

                using var iconKey = Registry.CurrentUser.CreateSubKey($@"{_subKeyPath}\DefaultIcon");
                iconKey?.SetValue("", $"\"{exePath}\",0");

                using var cmdKey = Registry.CurrentUser.CreateSubKey($@"{_subKeyPath}\shell\open\command");
                cmdKey?.SetValue("", $"\"{exePath}\" \"%1\"");

                return true;
            }
            catch (System.Exception swallowedEx2)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx2);
                return false;
            }
        }

        public bool Unregister()
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(_subKeyPath, throwOnMissingSubKey: false);
                return true;
            }
            catch (System.Exception swallowedEx3)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx3);
                return false;
            }
        }

        public bool EnsureRegistered(string? executablePath = null)
        {
            if (!IsRegistered(executablePath))
            {
                return Register(executablePath);
            }
            return true;
        }

        public string? GetRegisteredExecutablePath()
        {
            try
            {
                using var cmdKey = Registry.CurrentUser.OpenSubKey($@"{_subKeyPath}\shell\open\command");
                var val = cmdKey?.GetValue("") as string;
                if (string.IsNullOrWhiteSpace(val)) return null;

                // Extract path from "\"C:\path\app.exe\" \"%1\""
                int firstQuote = val.IndexOf('"');
                int secondQuote = val.IndexOf('"', firstQuote + 1);
                if (firstQuote >= 0 && secondQuote > firstQuote)
                {
                    return val.Substring(firstQuote + 1, secondQuote - firstQuote - 1);
                }
                return val;
            }
            catch (System.Exception swallowedEx4)
            {
                QuickAudioSwitcher.Core.Services.DiagnosticLogger.Instance.LogSwallowed(swallowedEx4);
                return null;
            }
        }

        public static string ResolveExecutablePath()
        {
            return Environment.ProcessPath
                ?? Path.Combine(AppContext.BaseDirectory, "QuickAudioSwitcher.exe");
        }
    }
}
