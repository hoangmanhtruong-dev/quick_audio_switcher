using System;
using System.Collections.Generic;
using System.Linq;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public static class DeviceNames
    {
        /// <summary>Display names for a list of devices; two devices with the same name get " (2)", " (3)"... so they can be told apart.</summary>
        public static Dictionary<string, string> Disambiguate(IEnumerable<AudioDeviceInfo> devices)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var seen = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
            foreach (var d in devices)
            {
                string name = DeviceChangeDetector.NameOf(d);
                seen[name] = seen.TryGetValue(name, out int n) ? n + 1 : 1;
                result[d.Id] = seen[name] == 1 ? name : $"{name} ({seen[name]})";
            }
            return result;
        }
    }
}
