# QUICK AUDIO SWITCHER (QAS) — THIẾT KẾ GIAO DIỆN & TRẢI NGHIỆM NGƯỜI DÙNG (UI/UX)
**Mã tài liệu:** SPEC-03  
**Phiên bản:** 1.1.0  
**Trạng thái:** Sẵn sàng phát triển (Ready for Implementation)

---

## 1. Hệ thống Thiết kế Chuẩn Fluent Design (Fluent Design System)

### 1.1. Vật liệu Nền & Thẩm mỹ Windows 11 (Backdrop Materials)
Ứng dụng QAS tuân thủ nghiêm ngặt nguyên tắc thẩm mỹ của Windows 11 thông qua các API Desktop Window Manager (DWM) gốc:

* **Cửa sổ Khay Hệ thống (System Tray Flyout):**
  * Sử dụng vật liệu Acrylic mờ cao cấp thông qua `DwmSetWindowAttribute` với cờ `DWMWA_SYSTEMBACKDROP_TYPE = DWMSBT_TRANSIENTWINDOW (3)`.
  * Hiển thị đổ bóng phần cứng và bo góc tròn tiêu chuẩn `DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND (2)` (bán kính góc 12px).
* **Cửa sổ Cài đặt & Quản lý Quy tắc (Settings Studio):**
  * Sử dụng vật liệu Mica tinh tế phản ánh màu hình nền desktop thông qua `DWMSBT_MAINWINDOW (2)`.
* **Màu sắc & Chủ đề (Theming):**
  * Tự động đồng bộ theo thời gian thực với chế độ Sáng / Tối (Light / Dark Theme) của Windows.
  * Tự động lấy màu điểm nhấn của hệ thống (System Accent Color) thông qua `Windows.UI.ViewManagement.UISettings` cho các thanh trượt Volume và nút bấm hành động chính.
* **Bộ Phông chữ & Biểu tượng (Typography & Icons):**
  * Phông chữ: `Segoe UI Variable Display` (cho tiêu đề lớn) và `Segoe UI Variable Text` (cho nhãn, số liệu, văn bản).
  * Biểu tượng: Sử dụng font vector chuẩn `Segoe Fluent Icons` để đảm bảo độ sắc nét tuyệt đối trên mọi độ phân giải màn hình.

### 1.2. Kỹ thuật Quản lý Cửa sổ Không Cướp Tiêu điểm (Non-Activating Windows)
Để đảm bảo người dùng có thể điều chỉnh âm lượng hoặc xem thông báo OSD khi đang chơi game hoặc thuyết trình mà không bị thoát khỏi màn hình hiện tại:

* **Thanh OSD và Viên thuốc Mic Pill:**
  * Được khởi tạo dưới dạng cửa sổ Win32 độc lập với kiểu cửa sổ mở rộng:
    `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`
  * `WS_EX_NOACTIVATE`: Đảm bảo khi cửa sổ hiển thị, Windows không bao giờ chuyển tiêu điểm nhập liệu (Focus) từ cửa sổ game/ứng dụng chính sang OSD.
  * `WS_EX_TOOLWINDOW`: Ẩn cửa sổ hoàn toàn khỏi thanh Taskbar và danh sách `Alt + Tab`.
  * `WS_EX_TRANSPARENT`: Cho phép các cú nhấp chuột xuyên thẳng qua OSD xuống ứng dụng bên dưới mà không bị cản trở.
* **Đa Màn hình & Xử lý DPI Scaling (PerMonitorV2):**
  * Khai báo `PerMonitorV2` trong `app.manifest`.
  * Mọi tọa độ hiển thị của Flyout và OSD được tính toán lại theo thời gian thực dựa trên `GetDpiForMonitor` của màn hình đang chứa con trỏ chuột hoặc cửa sổ đang active.

---

## 2. Bản vẽ Giao diện Chi tiết (ASCII Wireframes)

### 2.1. Màn hình 1: System Tray Flyout (Bảng Điều Khiển Nhanh)
* **Kích thước:** Chiều rộng cố định 360px; Chiều cao co giãn động từ 420px đến 540px theo số lượng ứng dụng đang mở.
* **Vị trí xuất hiện:** Tự động neo sát góc dưới bên phải màn hình (hoặc ngay trên vị trí icon QAS trên Taskbar).

```text
+------------------------------------------------------------------+
|  [Loa Icon]  OUTPUT DEVICE                         [Profile: 🎮] |
|  +------------------------------------------------------------+  |
|  | (•) 🎧 Tai nghe HyperX Cloud II             [82%] =====O=  |  |
|  | ( ) 🔊 Loa ngoài Edifier R1280DB            [40%] ==O====  |  |
|  +------------------------------------------------------------+  |
|                                                                  |
|  [Mic Icon]  INPUT DEVICE                          [PTT: OFF]    |
|  +------------------------------------------------------------+  |
|  | (•) 🎙️ Elgato Wave:3 Mic       [Mute: OFF]  [90%] ======O  |  |
|  +------------------------------------------------------------+  |
|------------------------------------------------------------------|
|  APPLICATIONS (4 Active Sessions)           [Focus: CS2.exe ⚡]  |
|                                                                  |
|  [🎮] Counter-Strike 2                         [🎧 HyperX v]     |
|       ==================O======== [ 65% ]      🔊                |
|       Peak: [████████████████░░░░░░░░░░░░░░░]                    |
|                                                                  |
|  [💬] Discord                                  [🎧 HyperX v]     |
|       ==========================O [100% ]      🔊                |
|       Peak: [████████░░░░░░░░░░░░░░░░░░░░░░░]                    |
|                                                                  |
|  [🎵] Spotify                                  [🔊 Edifier v]    |
|       =======O=================== [ 25% ]      🔊                |
|       Peak: [████████████████████░░░░░░░░░░░]                    |
|                                                                  |
|  [🌐] Google Chrome (3 tabs gộp)               [Default   v]     |
|       --------------------O------ [ 80% ]      🔇 (Muted)        |
|------------------------------------------------------------------|
|  [⚡ Auto-Switch: ON]        [⌨️ Hotkeys]          [⚙️ Settings] |
+------------------------------------------------------------------+
```

---

### 2.2. Màn hình 2: Thanh OSD Nổi & Viên thuốc Trạng thái Mic (Overlay Widgets)

#### Trạng thái A: Khi chỉnh âm lượng ứng dụng đang mở (`Alt + Lăn chuột`)
* Kích thước: 280px × 68px.
* Hiển thị ở góc trên bên trái màn hình trong 1.5 giây sau khi thao tác.

```text
+---------------------------------------------------+
|  +------+   Counter-Strike 2          [ 🎧 65% ]  |
|  |  🎮  |   ===================O==========        |
|  +------+   Routed to: HyperX Cloud II            |
+---------------------------------------------------+
```

#### Trạng thái B: Khi bấm phím tắt chuyển đổi Audio Profile (`Ctrl + Alt + Q`)
```text
+---------------------------------------------------+
|  +------+   Switched Audio Profile                |
|  |  🎧  |   🎮 Gaming Mode (HyperX + Wave:3)      |
|  +------+   Output: 80%  |  Mic: Unmuted 🟢       |
+---------------------------------------------------+
```

#### Trạng thái C: Viên thuốc Trạng thái Micro (Floating Mic Status Pill)
* Kích thước: 110px × 32px.
* Có thể kéo thả neo ở bất kỳ vị trí nào trên màn hình, hỗ trợ chế độ Click-through trong lúc chơi game.

```text
Khi Mic đang Tắt (An toàn):       Khi Mic đang Mở / Đàm thoại:
  +-----------------------+         +-----------------------+
  | 🔴🎙️ MIC MUTED (Alt+M)|         | 🟢🎙️ LIVE (Zoom.exe)  |
  +-----------------------+         +-----------------------+
```

---

### 2.3. Màn hình 3: Trung tâm Cài đặt & Tự động hóa (Automation Studio & Settings)
* **Kích thước:** Chiều rộng 900px, Chiều cao 640px.
* **Cấu trúc:** Thanh điều hướng dọc bên trái (Navigation View) và khung nội dung chi tiết bên phải.

```text
+----------------------------------------------------------------------------------+
| 🎧 Quick Audio Switcher Pro                                      [_]  [□]  [X]   |
+----------------------+-----------------------------------------------------------+
| 🏠 Tổng quan         |  ⚡ QUY TẮC TỰ ĐỘNG CHUYỂN ĐỔI (AUTO-SWITCH RULES)        |
| ⌨️ Phím tắt (Hotkeys)|  Tự động đổi Loa/Mic khi bạn mở Game hoặc vào cuộc họp.   |
| 🎛️ Audio Profiles    |                                                           |
| ⚡ Auto-Switch Rules |  [+ Tạo Quy Tắc Mới]                 [Tạm dừng tất cả: O] |
| 🎙️ Quản lý Mic       |  -------------------------------------------------------  |
| 🎨 Giao diện & OSD   |  #1 [Ưu tiên Cao] Chế độ Họp Online            [Bật: (•)] |
| 💎 Nâng cấp Pro      |     • KHI: Zoom.exe, Teams.exe HOẶC Mic đang thu âm       |
| ℹ️ Giới thiệu        |     • ĐỔI SANG: Profile "Họp Online" (AirPods + Mic Rời)  |
|                      |     • KHI ĐÓNG: Chờ 5s -> Trả về thiết bị trước đó        |
|                      |                                           [Sửa]  [Xóa]    |
|                      |  -------------------------------------------------------  |
|                      |  #2 [Ưu tiên Vừa] Chế độ Chơi Game FPS         [Bật: (•)] |
|                      |     • KHI: cs2.exe, valorant-win64-shipping.exe           |
|                      |     • ĐỔI SANG: 🎧 HyperX Cloud II (Volume: 85%)          |
|                      |     • ĐỒNG THỜI: Giảm Spotify.exe xuống còn 15% (Ducking) |
|                      |                                           [Sửa]  [Xóa]    |
|                      |  -------------------------------------------------------  |
|                      |  🛡️ BẢO VỆ THIẾT BỊ (DEVICE GUARD)                        |
|                      |  [x] Chặn tự động chuyển sang tay cầm PS5/Xbox khi cắm cáp|
|                      |  [x] Khóa giữ chế độ Bluetooth Stereo A2DP chất lượng cao |
+----------------------+-----------------------------------------------------------+
```

---

## 3. Đặc tả Tương tác Người dùng & Vi hiệu ứng (Micro-Interactions)

### 3.1. Phản hồi Âm thanh Cực ngắn (Spatial Audio Cues)
* Khi chuyển đổi thiết bị hoặc thay đổi trạng thái Mute bằng phím tắt, người dùng có thể đang không nhìn màn hình. QAS tích hợp sẵn bộ âm báo ngắn (< 150 ms) không gây chói tai:
  * **Mic Mute:** Âm sắc trầm kép tần số thấp ($220\text{ Hz} \rightarrow 180\text{ Hz}$), tạo cảm giác "đóng ngắt an toàn".
  * **Mic Unmute:** Âm sắc trong trẻo tần số cao ($440\text{ Hz} \rightarrow 880\text{ Hz}$), báo hiệu "sẵn sàng thu âm".
  * **Device Switched:** Tiếng click nhẹ thanh thoát thông báo chuyển đổi thành công.

### 3.2. Hiệu ứng Di chuột & Kéo thả (Hover & Drag States)
* Các thanh trượt âm lượng (Volume Sliders) sử dụng hiệu ứng chuyển động mượt 60 FPS:
  * Khi di chuột vào dòng ứng dụng: Icon ứng dụng phóng to nhẹ 105%, thanh Peak Meter sáng rõ nét.
  * Khi người dùng kéo thả thanh trượt: Giá trị phần trăm âm lượng bám sát vị trí núm trượt (Thumb tooltip).
  * Nút Mute trên từng dòng ứng dụng: Đổi màu tức thời sang đỏ nhạt khi tắt tiếng và hiển thị gạch chéo đỏ thanh lịch.
