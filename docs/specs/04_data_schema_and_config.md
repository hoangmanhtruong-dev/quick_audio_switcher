# QUICK AUDIO SWITCHER (QAS) — CẤU TRÚC DỮ LIỆU & LƯU TRỮ CẤU HÌNH
**Mã tài liệu:** SPEC-04  
**Phiên bản:** 1.1.0  
**Trạng thái:** Sẵn sàng phát triển (Ready for Implementation)

---

## 1. Kiến trúc Lưu trữ & Quản lý Trạng thái Cấu hình

### 1.1. Đường dẫn Lưu trữ Chuẩn (Storage Paths)
* **Vị trí tệp cấu hình chính:**
  `%LocalAppData%\QuickAudioSwitcher\Config\settings.json`
* **Môi trường Đóng gói MSIX (Microsoft Store):**
  * Khi chạy dưới dạng gói MSIX, Windows tự động điều hướng (Virtualize) thư mục `LocalAppData` vào thư mục an toàn riêng của ứng dụng:
    `%LocalAppData%\Packages\YourStudio.QuickAudioSwitcher_xxxx\LocalCache\Local\QuickAudioSwitcher\Config\settings.json`
  * Cơ chế này đảm bảo dữ liệu cấu hình, phím tắt và quy tắc của người dùng **không bao giờ bị mất đi khi người dùng cập nhật phiên bản ứng dụng mới từ Microsoft Store**.

### 1.2. Cơ chế Ghi Tệp Nguyên tử Chống Hỏng Dữ liệu (Atomic File Write Pattern)
Nếu máy tính bị sập nguồn, mất điện đột ngột hoặc người dùng tắt máy trong lúc ứng dụng đang ghi file `settings.json`, tệp có nguy cơ bị rỗng (0 bytes) hoặc hỏng định dạng JSON.

QAS triển khai quy trình ghi an toàn 3 bước:
1. Ghi tuần tự hóa dữ liệu ra tệp tạm thời: `settings.json.tmp`.
2. Đảm bảo toàn bộ bộ đệm đã được đẩy xuống ổ cứng vật lý (`FileStream.Flush(true)`).
3. Sử dụng API Win32 nguyên tử `File.Replace`:
   ```csharp
   File.Replace("settings.json.tmp", "settings.json", "settings.json.bak");
   ```
   Nếu có lỗi xảy ra ở bước 1 hoặc 2, tệp gốc `settings.json` vẫn được bảo toàn nguyên vẹn.

---

## 2. Đặc tả JSON Schema Toàn diện v1.0 (`settings.json`)

Tệp cấu hình quản lý toàn bộ các tùy chọn hệ thống, danh sách thiết bị yêu thích, phím tắt, profile, quy tắc tự động hóa và dữ liệu ghi nhớ âm lượng ứng dụng (FT-01):

```json
{
  "$schema": "https://quickaudioswitcher.app/schemas/v1/settings.schema.json",
  "schemaVersion": "1.0.0",
  "general": {
    "startWithWindows": true,
    "runElevatedCompanion": false,
    "language": "vi-VN",
    "theme": "System",
    "volumeStepPercent": 2,
    "logarithmicCurveExponent": 2.0
  },
  "osd": {
    "enabled": true,
    "position": "TopLeft",
    "monitorIndex": 0,
    "durationMs": 1500,
    "suppressInFullscreenExclusive": true,
    "playAudioCueOnSwitch": true,
    "showMicStatusPill": true,
    "micPillPosition": {
      "x": 1820,
      "y": 40
    },
    "safeHearingLimitPercent": 80,
    "nightModeAutoLimit": {
      "enabled": false,
      "startHour": 23,
      "endHour": 6,
      "maxVolumePercent": 50
    }
  },
  "devices": {
    "favoriteRenderDeviceIds": [
      "{0.0.0.00000000}.{a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d}",
      "{0.0.0.00000000}.{f6e5d4c3-b2a1-4f5e-9d8c-7b6a5f4e3d2c}"
    ],
    "favoriteCaptureDeviceIds": [
      "{0.0.1.00000000}.{99887766-5544-3322-1100-aabbccddeeff}"
    ],
    "hiddenDeviceIds": [
      "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}"
    ],
    "deviceMetadata": {
      "{0.0.0.00000000}.{a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d}": {
        "customAlias": "Tai nghe HyperX Gaming",
        "customIcon": "Headset",
        "preventAutoHijack": false
      },
      "{0.0.0.00000000}.{99999999-8888-7777-6666-555544443333}": {
        "customAlias": "Tay cầm PS5 DualSense",
        "customIcon": "GameController",
        "preventAutoHijack": true
      }
    }
  },
  "hotkeys": {
    "openFlyout": { "modifiers": ["Win", "Alt"], "key": "V", "enabled": true },
    "cycleOutputDevices": { "modifiers": ["Ctrl", "Alt"], "key": "Q", "enabled": true },
    "cycleInputDevices": { "modifiers": ["Ctrl", "Alt"], "key": "W", "enabled": true },
    "toggleGlobalMicMute": { "modifiers": ["Alt"], "key": "M", "enabled": true },
    "pushToTalk": {
      "enabled": false,
      "triggerKey": "Capital",
      "mode": "RawInput"
    },
    "focusedAppVolumeScroll": {
      "enabled": true,
      "modifiers": ["Alt"],
      "useMouseWheel": true,
      "suppressAltMenuBar": true
    },
    "focusedAppMute": { "modifiers": ["Ctrl", "Alt"], "key": "M", "enabled": true },
    "focusedAppRouteNextDevice": { "modifiers": ["Ctrl", "Alt"], "key": "S", "enabled": true },
    "pinnedAppShortcuts": [
      {
        "processName": "Spotify.exe",
        "volumeUp": { "modifiers": ["Ctrl", "Alt"], "key": "Up" },
        "volumeDown": { "modifiers": ["Ctrl", "Alt"], "key": "Down" },
        "toggleMute": { "modifiers": ["Ctrl", "Alt"], "key": "Right" }
      }
    ]
  },
  "profiles": [
    {
      "id": "prof_gaming_01",
      "name": "Gaming Mode",
      "icon": "GameController",
      "renderDeviceId": "{0.0.0.00000000}.{a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d}",
      "captureDeviceId": "{0.0.1.00000000}.{99887766-5544-3322-1100-aabbccddeeff}",
      "defaultOutputVolume": 80,
      "defaultMicVolume": 95,
      "forceMicUnmute": true
    },
    {
      "id": "prof_meeting_02",
      "name": "Họp Online",
      "icon": "Headphones",
      "renderDeviceId": "{0.0.0.00000000}.{f6e5d4c3-b2a1-4f5e-9d8c-7b6a5f4e3d2c}",
      "captureDeviceId": "{0.0.1.00000000}.{99887766-5544-3322-1100-aabbccddeeff}",
      "defaultOutputVolume": 65,
      "defaultMicVolume": 90,
      "forceMicUnmute": true
    }
  ],
  "autoSwitchRules": [
    {
      "id": "rule_fps_01",
      "name": "Tự bật tai nghe khi vào game FPS",
      "enabled": true,
      "priority": 1,
      "triggers": {
        "processNames": ["cs2.exe", "valorant-win64-shipping.exe", "r5apex.exe"],
        "triggerOnMicActive": false
      },
      "actions": {
        "applyProfileId": "prof_gaming_01",
        "duckOtherApps": [
          { "processName": "Spotify.exe", "targetVolumePercent": 15 }
        ]
      },
      "revertOnExit": {
        "enabled": true,
        "cooldownSeconds": 5,
        "fallbackProfileId": "previous"
      }
    }
  ],
  "perAppMemory": {
    "chrome.exe": {
      "lastVolumePercent": 80,
      "preferredRenderDeviceId": "{0.0.0.00000000}.{f6e5d4c3-b2a1-4f5e-9d8c-7b6a5f4e3d2c}"
    },
    "cs2.exe": {
      "lastVolumePercent": 65,
      "preferredRenderDeviceId": "{0.0.0.00000000}.{a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d}"
    }
  }
}
```

---

## 3. C# Data Contracts & Trình sinh Mã Tuần tự hóa (Source Generation)

Để giảm thiểu thời gian khởi động (Startup Time) và tiết kiệm RAM, QAS sử dụng tính năng **C# Source Generators** cho JSON thay vì reflection:

```csharp
using System.Text.Json.Serialization;

namespace QuickAudioSwitcher.Core.Models
{
    [JsonSerializable(typeof(AppSettings))]
    [JsonSourceGenerationOptions(
        WriteIndented = true,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    public partial class AppSettingsContext : JsonSerializerContext
    {
    }

    public record AppSettings
    {
        public string SchemaVersion { get; init; } = "1.0.0";
        public GeneralSettings General { get; init; } = new();
        public OsdSettings Osd { get; init; } = new();
        public DevicesSettings Devices { get; init; } = new();
        public HotkeysSettings Hotkeys { get; init; } = new();
        public List<AudioProfile> Profiles { get; init; } = [];
        public List<AutoSwitchRule> AutoSwitchRules { get; init; } = [];
        public Dictionary<string, AppMemoryEntry> PerAppMemory { get; init; } = [];
    }

    public record AppMemoryEntry(int LastVolumePercent, string PreferredRenderDeviceId);
}
```
