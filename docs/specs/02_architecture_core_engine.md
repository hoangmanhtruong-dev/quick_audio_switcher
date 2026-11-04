# QUICK AUDIO SWITCHER (QAS) — KIẾN TRÚC KỸ THUẬT & CORE ENGINE
**Mã tài liệu:** SPEC-02  
**Phiên bản:** 1.1.0  
**Trạng thái:** Sẵn sàng phát triển (Ready for Implementation)

---

## 1. Lựa chọn Công nghệ & Ngân sách Hiệu năng (Tech Stack & Performance Budget)

### 1.1. Quyết định Tech Stack & Lý giải Đánh đổi Kỹ thuật

| Thành phần | Lựa chọn Công nghệ | Lý giải Kỹ thuật & Đánh đổi (Trade-off Analysis) |
| :--- | :--- | :--- |
| **Ngôn ngữ & Runtime** | **C# (.NET 8.0 / .NET 9.0 Windows Target)** | Cho phép tận dụng các tối ưu JIT mới nhất, Native AOT (khi khả thi), thư viện sinh mã P/Invoke tự động `Microsoft.Windows.CsWin32` giúp giảm thiểu chi phí Marshaling và hỗ trợ cấu trúc bất đồng bộ `async/await` hiệu năng cao. |
| **UI Framework** | **WPF kết hợp `WPF-UI` (Fluent Design) & DWM Win32 Interop** | Khắc phục điểm yếu khởi động chậm và tiêu thụ RAM cao của WinUI 3 (Windows App SDK 1.6). WPF với `DwmSetWindowAttribute` cho phép hiển thị cửa sổ Flyout/OSD trong < 15 ms, can thiệp trực tiếp vòng lặp thông điệp `WndProc` (`WS_EX_TOOLWINDOW`, `WS_EX_NOACTIVATE`, `WS_EX_TRANSPARENT`). |
| **Core Audio Layer** | **Native COM Audio Wrapper (Trực tiếp trên Core Audio Win32 API)** | Không phụ thuộc vào NAudio hoặc CSCore cồng kềnh. Tự quản lý vòng đời COM (`Marshal.ReleaseComObject`) để loại bỏ hoàn toàn nguy cơ rò rỉ bộ nhớ (COM Reference Leaks) và độ trễ là 0 ms. |
| **Lưu trữ Cấu hình** | **System.Text.Json + Atomic File Replacement** | Xử lý tuần tự hóa JSON với `JsonSerializerContext` (Source Generator), ghi file tạm rồi tráo đổi nguyên tử (`File.Replace`) để chống hỏng file cấu hình khi mất điện đột ngột. |

### 1.2. Ngân sách Hiệu năng Nghiêm ngặt (Strict Performance Budget — Đã điều chỉnh theo F-01)

| Chỉ số Kỹ thuật (Metric) | Ngưỡng Mục tiêu | Ngưỡng Tối đa Cho phép | Giải pháp Kỹ thuật Đảm bảo |
| :--- | :---: | :---: | :--- |
| **RAM khi Chạy nền (Idle Working Set)** | **30–40 MB** | **≤ 50 MB** | Ẩn và giải phóng visual tree của Flyout khi đóng; sử dụng `VirtualizingStackPanel`; thu dọn bộ nhớ nhẹ sau khi đóng cửa sổ Settings. |
| **CPU khi Nhàn rỗi (Idle CPU Usage)** | **0.00%** | **< 0.05%** | 100% hướng sự kiện thông qua `IMMNotificationClient`, `IAudioSessionNotification`, và lắng nghe thông điệp Windows; tuyệt đối không dùng vòng lặp vô tận. |
| **CPU khi Mở Flyout (Active Peak Meter)** | **< 0.8%** | **< 2.0%** | Chỉ kích hoạt DispatcherTimer đọc `IAudioMeterInformation` (60 Hz) khi thuộc tính `Flyout.IsVisible == true`. |
| **Độ trễ Phản hồi Phím tắt (Hotkey Latency)**| **< 10 ms** | **< 25 ms** | Giữ sẵn tham chiếu COM `IPolicyConfig` trong Single-Threaded Apartment (STA) thread chuyên biệt. |

---

## 2. Sơ đồ Kiến trúc Đa tầng (Multi-Layer Architecture)

```text
+-----------------------------------------------------------------------------------+
|                        TẦNG TRÌNH DIỄN (PRESENTATION LAYER)                       |
|  +------------------------+  +------------------------+  +---------------------+  |
|  |   System Tray Flyout   |  |  Overlay OSD & MicPill |  | Settings Window GUI |  |
|  |  (Acrylic/Mica 60 FPS) |  | (WS_EX_NOACTIVATE/TOPM)|  |   (MVVM Pattern)    |  |
|  +-----------+------------+  +-----------+------------+  +----------+----------+  |
+--------------|---------------------------|--------------------------|-------------+
               |                           |                          |
+--------------v---------------------------v--------------------------v-------------+
|                      TẦNG ĐIỀU PHỐI (APPLICATION SERVICES)                        |
|  +------------------------+  +------------------------+  +---------------------+  |
|  |   AudioRouterService   |  |  AutoSwitchRuleEngine  |  |  StoreLicenseMgr    |  |
|  | (Device & App Routing) |  | (Debounce & Cooldown)  |  | (MS Store IAP API)  |  |
|  +-----------+------------+  +-----------+------------+  +----------+----------+  |
+--------------|---------------------------|--------------------------|-------------+
               |                           |                          |
+--------------v---------------------------v--------------------------v-------------+
|               TẦNG LÕI CẤP THẤP (LOW-LEVEL CORE ENGINE & COM INTEROP)             |
|  +------------------------+  +------------------------+  +---------------------+  |
|  | Core Audio & Policy    |  |  Global Input Manager  |  | Process & Mic Watch |  |
|  | - IMMDeviceEnumerator  |  | - RegisterHotKey       |  | - SessionNotification|  |
|  | - IPolicyConfig (Undoc)|  | - WH_MOUSE_LL (Queue)  |  | - Snapshot Polling  |  |
|  | - IAudioPolicyConfig   |  | - Raw Input / Keyboard |  | - ConsentStore Reg  |  |
|  +-----------+------------+  +-----------+------------+  +----------+----------+  |
+--------------|---------------------------|--------------------------|-------------+
               |                           |                          |
+--------------v---------------------------v--------------------------v-------------+
|                         HỆ ĐIỀU HÀNH WINDOWS (KERNEL & OS)                        |
|        [Audiosrv / AudioEndpointBuilder]       [User32.dll / DwmApi.dll]          |
+-----------------------------------------------------------------------------------+
```

---

## 3. Tương tác Tầng thấp với Windows Core Audio APIs (COM Interop)

### 3.1. Chuyển đổi Thiết bị Mặc định Hệ thống (`IPolicyConfig`) — Đã sửa theo F-10

Để đổi Loa hoặc Mic mặc định trên toàn hệ thống (bao gồm các vai trò `eConsole`, `eMultimedia`, `eCommunications`), QAS gọi trực tiếp vào COM Class `CPolicyConfigClient` (`{870AF99C-171D-4F9E-AF0D-E63DF40C2BC9}`).

Mọi tham số kiểu boolean bắt buộc phải có thuộc tính `[MarshalAs(UnmanagedType.Bool)]` để đảm bảo chuyển đổi chính xác kiểu 4-byte `BOOL` của Win32 API sang `bool` của C#:

```csharp
using System;
using System.Runtime.InteropServices;

namespace QuickAudioSwitcher.Core.Interop
{
    public enum ERole
    {
        eConsole = 0,
        eMultimedia = 1,
        eCommunications = 2
    }

    [ComImport]
    [Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    internal class PolicyConfigClient
    {
    }

    [ComImport]
    [Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bFxStore, IntPtr key, IntPtr pv);
        
        // Phương thức đổi Loa / Mic mặc định cho toàn hệ thống
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ERole role);
        
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, [MarshalAs(UnmanagedType.Bool)] bool bVisible);
    }
}
```

### 3.2. Định tuyến Âm thanh Từng Ứng dụng theo Đa Phiên bản Windows (`IAudioPolicyConfigFactory`) — Đã sửa theo F-02

Cấu trúc vtable và IID của `IAudioPolicyConfigFactory` có sự thay đổi giữa các bản cập nhật lớn của Windows:
* **Windows 10 Build 1803 đến 21H1:** Sử dụng IID `{2A59116D-6C4F-45E0-A74F-707E3F325E8E}`.
* **Windows 10 21H2 / Windows 11 (Build 22000 đến 22621):** Sử dụng IID `{ab21acdc-e1cd-4532-af52-4589d3807639}`.
* **Windows 11 Build 22631+ (23H2, 24H2):** Sử dụng cấu trúc mở rộng với HSTRING và `IPersistAudioEndpoint`.

**Chiến lược thiết kế thích ứng (Adaptive Fallback Strategy):**
1. Kiểm tra phiên bản hệ điều hành tại runtime bằng `Environment.OSVersion.Version.Build`.
2. Khởi tạo đối tượng WinRT Activation Factory `"Windows.Media.Internal.AudioPolicyConfig"` thông qua hàm `RoGetActivationFactory`.
3. Ép kiểu (QueryInterface) lần lượt với interface tương ứng của bản build hiện tại. Nếu thất bại, thử tiếp interface của thế hệ kế cận.
4. Trường hợp toàn bộ thất bại (ví dụ trên bản Windows Insider tương lai có breaking change), ứng dụng tự động tắt tính năng Per-App Routing và ghi log chi tiết, không làm văng ứng dụng (Graceful Degradation).

```csharp
public interface IAudioPolicyConfigWrapper
{
    bool SetPersistedDefaultAudioEndpoint(uint processId, string deviceId, ERole role);
    void ClearPersistedDefaultAudioEndpoint(uint processId, ERole role);
}
```

### 3.3. Thuật toán Ánh xạ Cửa sổ Đang Mở sang Phiên Âm thanh (Foreground-to-AudioSession Resolver) — Đã sửa theo F-20

Để xác định chính xác phiên âm thanh của cửa sổ đang active (ngay cả với các ứng dụng đa tiến trình như Google Chrome, Microsoft Edge, Discord, Spotify), QAS áp dụng thuật toán giải quyết 3 tầng:

1. **Tầng 1 (Direct PID Matching):**
   * Lấy handle cửa sổ đang active: `HWND hwnd = GetForegroundWindow()`.
   * Lấy ID tiến trình: `GetWindowThreadProcessId(hwnd, out uint foregroundPid)`.
   * Quét toàn bộ `IAudioSessionControl2` đang có trong hệ thống. Nếu `session.GetProcessId() == foregroundPid` $\rightarrow$ Ánh xạ thành công ngay lập tức ($O(N)$, thời gian < 0.1 ms).
2. **Tầng 2 (Process Tree Matching):**
   * Nếu Tầng 1 không tìm thấy phiên âm thanh nào, sử dụng `CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0)` để lấy danh sách tiến trình đang chạy.
   * Tìm tất cả các tiến trình con có `ParentProcessId == foregroundPid` hoặc có cùng `ParentProcessId` với `foregroundPid` (tiến trình anh em - sibling worker).
   * Khớp với Audio Session đang hoạt động.
3. **Tầng 3 (Executable Image Path Matching):**
   * Lấy đường dẫn tệp thực thi đầy đủ của `foregroundPid` bằng `QueryFullProcessImageName`.
   * Tìm bất kỳ Audio Session nào có tiến trình cùng chia sẻ tệp thực thi hoặc cùng nằm trong một thư mục đóng gói (Package Family Name đối với ứng dụng UWP/MSIX).

---

## 4. Hệ thống Bắt Sự kiện Phím & Chuột Không Độ Trễ (Zero-Lag Input Engine)

### 4.1. Đăng ký Phím tắt Tiêu chuẩn (`RegisterHotKey`)
* Mọi phím tắt dạng tổ hợp tĩnh (như `Win + Alt + V`, `Ctrl + Alt + Q`, `Ctrl + Alt + M`) đều được đăng ký qua `RegisterHotKey(hWnd, id, fsModifiers, vk)`.
* Cơ chế này chạy trực tiếp ở cấp kernel của Windows Subsystem, tốn 0% CPU khi nhàn rỗi và không làm chậm hệ thống.

### 4.2. Xử lý Tổ hợp `Alt + Lăn chuột` & Triệt tiêu Menu Bar (`WH_MOUSE_LL`) — Đã sửa theo F-06
* Cài đặt Hook chuột tầng thấp (`SetWindowsHookEx(WH_MOUSE_LL)`) **chỉ khi người dùng kích hoạt tính năng này trong cài đặt**.
* Để tránh làm đơ chuột do `LowLevelHooksTimeout` (300 ms), hàm callback thực thi quy trình tinh gọn:
  1. Kiểm tra `nCode >= 0` và `wParam == WM_MOUSEWHEEL`. Nếu không phải, gọi ngay `CallNextHookEx` và return trong < 0.001 ms.
  2. Kiểm tra cờ `GetAsyncKeyState(VK_MENU) < 0` (phím Alt đang được giữ).
  3. Nếu khớp, đẩy một đối tượng lệnh nhỏ vào `Channel<InputCommand>` (Ring Buffer bất đồng bộ không dùng khóa - Lock-free), sau đó trả về `(LRESULT)1` để chặn sự kiện cuộn trang rò rỉ xuống cửa sổ đang mở.
* **Cơ chế Triệt tiêu Menu Bar:** Khi người dùng nhả phím `Alt` sau khi lăn chuột, Windows thường có xu hướng kích hoạt thanh menu (Menu bar focus). QAS chủ động phát một phím ảo vô hại (ví dụ: `VK_CONTROL` ảo) trước khi kết thúc thao tác để triệt tiêu trạng thái kích hoạt menu của Windows.

### 4.3. Bắt Phím Push-to-Talk Toàn hệ thống (Raw Input / Keyboard Hook) — Đã sửa theo F-03
* `RegisterHotKey` chỉ bắn thông điệp `WM_HOTKEY` khi phím được nhấn xuống (Key-Down), hoàn toàn không thể phát hiện khi người dùng nhả phím (Key-Up) để ngắt âm mic.
* **Giải pháp triển khai cho Push-to-Talk:**
  * Sử dụng **Raw Input API** (`RegisterRawInputDevices` với thiết bị bàn phím `HID_USAGE_KEYBOARD`).
  * Raw Input cung cấp thông điệp `WM_INPUT` ghi nhận chính xác trạng thái `RI_KEY_MAKE` (nhấn xuống $\rightarrow$ Unmute Mic) và `RI_KEY_BREAK` (nhả phím $\rightarrow$ Mute Mic) với độ trễ cực thấp (< 2 ms) và hoàn toàn không bị coi là DLL injection hay can thiệp trái phép.

---

## 5. Cơ chế Dò Tiến trình & Trạng thái Sử dụng Micro (Process & Mic Watcher)

### 5.1. Giám sát Khởi chạy Tiến trình Chạy nền — Đã sửa theo F-04
* `SetWinEventHook` chỉ bắt được các tiến trình tạo cửa sổ đồ họa giao diện, không phát hiện được các tiến trình chạy ngầm.
* **Giải pháp phối hợp:**
  1. Đăng ký `IAudioSessionNotification` trên thiết bị phát mặc định: Ngay khi bất kỳ ứng dụng nào bắt đầu khởi tạo luồng âm thanh, Windows sẽ phát tín hiệu `OnSessionCreated` $\rightarrow$ Đánh giá ngay lập tức theo các quy tắc Auto-Switch Rules.
  2. Bổ sung cơ chế thăm dò nhẹ (Lightweight Polling) mỗi 1.5–2.0 giây quét danh sách tiến trình bằng Snapshot để phát hiện các tiến trình game đang load màn hình chờ nhưng chưa tạo luồng âm thanh.

### 5.2. Nhận diện Trạng thái Micro Đang Thu Âm — Đã sửa theo F-05
* Để đảm bảo không bỏ sót các cuộc họp trên trình duyệt hoặc ứng dụng UWP:
  1. **Luồng 1 (WASAPI State):** Giám sát trạng thái của thiết bị thu âm mặc định qua `IAudioSessionEvents::OnStateChanged` (`AudioSessionStateActive`).
  2. **Luồng 2 (Windows Consent Store Registry):** Đọc khóa Registry hệ thống:
     `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone`
     Trường `LastUsedTimeStop == 0` hoặc `LastUsedTimeStart > LastUsedTimeStop` phản ánh chính xác 100% ứng dụng nào đang chiếm quyền thu âm của Microphone ở cấp hệ thống.

---

## 6. Toán học Âm thanh & Đường cong Âm lượng (Audio Math & Volume Curves — Đã chuẩn hóa theo F-09)

Tai người cảm nhận độ lớn âm thanh theo thang logarit (Decibel). Nếu điều chỉnh âm lượng tuyến tính theo hệ số biên độ $A \in [0.0, 1.0]$, người dùng sẽ thấy khoảng từ 50% đến 100% thay đổi rất ít, còn khoảng từ 1% đến 10% âm thanh lại thay đổi quá đột ngột.

### 6.1. Công thức Chuyển đổi Âm lượng Chuẩn hóa
QAS áp dụng mô hình chuyển đổi logarit dải động thống nhất ($D = 60\text{ dB}$):

* **Từ Giá trị Phần trăm hiển thị UI ($P \in [0, 100]$) sang Biên độ WASAPI ($A \in [0.0, 1.0]$):**
  * Khi $P = 0$: $A = 0.0$
  * Khi $0 < P \le 100$:
    $$A(P) = 10^{\frac{(P - 100) \times 60}{2000}}$$

* **Từ Biên độ WASAPI ($A$) sang Phần trăm hiển thị UI ($P$):**
  * Khi $A \le 0.001$: $P = 0$
  * Khi $A > 0.001$:
    $$P(A) = \text{round}\left(100 + \frac{2000 \times \log_{10}(A)}{60}\right)$$

### 6.2. Bộ lọc Làm mượt Thanh Đo Biên độ Âm thanh (Peak Meter EMA Filter)
Giá trị đo tức thời `v_peak` từ `IAudioMeterInformation::GetPeakValue()` được xử lý qua bộ lọc Exponential Moving Average (EMA) ở tần số 60 Hz:

$$M_t = \alpha \times v_{\text{peak}, t} + (1 - \alpha) \times M_{t-1}$$

* **Hệ số Tấn công (Attack) khi âm thanh tăng lên:** $\alpha_{\text{attack}} = 0.65$ (cho phản hồi cực nhạy, tức thì theo nhịp nhạc/tiếng động).
* **Hệ số Suy giảm (Release) khi âm thanh nhỏ đi:** $\alpha_{\text{release}} = 0.18$ (cho thanh trượt hạ xuống từ từ, êm mắt, không giật cục).
