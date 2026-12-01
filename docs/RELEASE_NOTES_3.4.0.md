# Quick Audio Switcher 3.4.0 — Release Notes

Bản cập nhật 3.4.0 mang tên **Streamer & Power User Suite**, mở rộng Quick Audio Switcher thành trung tâm điều khiển âm thanh toàn diện cho Streamer, Creator và Game thủ qua Local API, Elgato Stream Deck và thanh cân bằng Virtual Chat-Mix.

Gói: `artifacts\QuickAudioSwitcher_3.4.0.0_x64.msix`  
Gói plugin Stream Deck: `artifacts\com.mtdstudio.quickaudioswitcher.streamDeckPlugin`

---

## Mục "What's new" dán vào Partner Center (giới hạn 1500 ký tự mỗi ngôn ngữ)

### English (en-US)
```
Quick Audio Switcher 3.4.0 — Streamer & Power User Suite!

NEW (Pro)
- Virtual Chat-Mix: Balance Game and Voice Chat volumes seamlessly with a new dual-colored slider in the flyout. Features a smooth cubic response curve, double-click reset to 50:50, and transient Dynamic Island peek notifications.
- Local Control Server (REST & WebSocket): Connect third-party controllers, Stream Deck, or web apps over localhost (127.0.0.1:49152) secured with cryptographically generated Bearer tokens.
- Elgato Stream Deck Plugin: Official companion plugin supporting key actions (toggle devices, mic mute with live feedback, app volume steps) and rotary dials on Stream Deck + for smooth volume & Chat-Mix adjustments.
- Integrations Studio: New dedicated Settings tab to configure server port, copy/generate API tokens, monitor active connections, and install the Stream Deck plugin with a single click.

IMPROVED
- Enhanced stability and resource efficiency during continuous background WebSocket streaming.
- Total automated QA test coverage expanded to 983 test cases with a 100% pass rate.
```

### Tiếng Việt (vi-VN)
```
Quick Audio Switcher 3.4.0 — Bộ công cụ cho Streamer & Game thủ!

MỚI (Pro)
- Virtual Chat-Mix: Cân bằng âm lượng giữa Game và Voice Chat (Discord, Teams, Zoom...) dễ dàng với thanh trượt 2 màu trên flyout. Áp dụng đặc tuyến cong cubic êm ái, nhấp đúp để reset 50:50 và bung OSD tạm thời trên Dynamic Island.
- Local Control Server (REST & WebSocket): Kết nối thiết bị ngoại vi, Stream Deck hoặc script nội bộ qua localhost (127.0.0.1:49152) với cơ chế bảo mật Bearer Token 32 ký tự chống tấn công CSRF/DNS Rebinding.
- Plugin Elgato Stream Deck: Hỗ trợ phím bấm (chuyển loa/tai nghe, tắt mic có trạng thái đèn LED trực quan) và núm xoay Rotary Dial trên Stream Deck + để vặn âm lượng và Chat-Mix mượt mà.
- Tab Tích hợp (Integrations): Quản lý cổng mạng, sao chép/tạo mới Token bảo mật, theo dõi trạng thái server và nút 1-click cài đặt Stream Deck Plugin tức thì.

CẢI THIỆN
- Tối ưu hóa bộ nhớ và chống rò rỉ kết nối khi stream WebSocket ngầm.
- Hệ thống kiểm thử tự động đạt 983 ca thử nghiệm với tỷ lệ vượt qua 100%.
```

---

## Chi tiết kỹ thuật v3.4.0

1. **Local Control Server**:
   - `QuickAudioSwitcher.Core.Network.LocalApiServer`: Tự host qua `HttpListener` trên `127.0.0.1:{port}/`.
   - Xác thực: `Authorization: Bearer <token>` trên cả REST và WebSocket handshake.
   - REST Endpoints: `/api/v1/status`, `/api/v1/devices`, `/api/v1/devices/switch`, `/api/v1/devices/toggle-mute`, `/api/v1/sessions`, `/api/v1/sessions/volume`, `/api/v1/chatmix`, `/api/v1/profiles/apply`.
   - WebSocket `/ws`: Broadcast các sự kiện âm thanh real-time.

2. **Virtual Chat-Mix Engine**:
   - Tự động nhận diện nhóm Voice Chat (`discord`, `teams`, `zoom`, `slack`, `telegram`, `ts3client`, v.v.) và nhóm Game/Media.
   - Đường cong Cubic Curve: $b \le 0 \implies \text{ChatScale} = (1 - |b|)^3$; $b > 0 \implies \text{GameScale} = (1 - b)^3$.
   - Sử dụng `isTransient: true` để không ghi đè âm lượng gốc của ứng dụng.

3. **Giao diện & Trải nghiệm**:
   - Tab `Integrations` trong `SettingsWindow`.
   - Card Chat-Mix trên `FlyoutWindow`.
   - Hiển thị viên thuốc tạm thời trên `DynamicIslandWindow` và `OsdOverlayWindow`.

4. **Elgato Stream Deck Companion**:
   - Gói file: `artifacts\com.mtdstudio.quickaudioswitcher.streamDeckPlugin`.
   - 5 Action definitions: `device-toggle`, `mic-mute`, `app-volume`, `chatmix`, `profile-switch`.
