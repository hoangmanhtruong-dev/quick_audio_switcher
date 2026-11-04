# TÀI LIỆU ĐẶC TẢ KIẾN TRÚC & KẾ HOẠCH PHÁT TRIỂN SẢN PHẨM (PAD)
## DỰ ÁN: QUICK AUDIO SWITCHER (QAS) — WINDOWS 10/11
**Phiên bản tài liệu:** 1.0.0 (Enterprise Master Blueprint)  
**Nền tảng mục tiêu:** Windows 10 (Build $19041+$) & Windows 11 ($21\text{H}2, 22\text{H}2, 23\text{H}2, 24\text{H}2+$)  
**Kênh phân phối chính:** Microsoft Store (MSIX) & Winget / GitHub Releases  
**Mô hình kinh doanh:** Freemium (Miễn phí cốt lõi + Mua đứt trọn đời bản Pro qua MS Store IAP)

---

## MỤC LỤC TỔNG QUAN
1. **PHẦN 1:** TỔNG QUAN DỰ ÁN & ĐỊNH VỊ SẢN PHẨM (EXECUTIVE SUMMARY & PRODUCT VISION)
2. **PHẦN 2:** ĐẶC TẢ TÍNH NĂNG CHI TIẾT (FUNCTIONAL REQUIREMENTS SPECIFICATION)
3. **PHẦN 3:** KIẾN TRÚC KỸ THUẬT & HỆ THỐNG CỐT LÕI (LOW-LEVEL SYSTEM ARCHITECTURE)
4. **PHẦN 4:** THIẾT KẾ GIAO DIỆN, WIREFRAMES & TRẢI NGHIỆM NGƯỜI DÙNG (UI/UX DESIGN)
5. **PHẦN 5:** CẤU TRÚC DỮ LIỆU, LƯU TRỮ & CẤU HÌNH (DATA MODELS & STORAGE SCHEMA)
6. **PHẦN 6:** XỬ LÝ NGOẠI LỆ, HIỆU NĂNG & CHỐNG XUNG ĐỘT ANTI-CHEAT (EDGE CASES & QA)
7. **PHẦN 7:** ĐÓNG GÓI MSIX, CHỨNG NHẬN & PHÁT HÀNH MICROSOFT STORE (DEPLOYMENT)
8. **PHẦN 8:** CHIẾN LƯỢC THƯƠNG MẠI HÓA, ASO & TĂNG TRƯỞNG (MONETIZATION & GTM)
9. **PHẦN 9:** LỘ TRÌNH PHÁT TRIỂN 12 TUẦN & MA TRẬN KIỂM THỬ (ROADMAP & TEST MATRIX)

---

# PHẦN 1: TỔNG QUAN DỰ ÁN & ĐỊNH VỊ SẢN PHẨM

## 1.1. Tầm nhìn & Tuyên bố sứ mệnh (Vision Statement)
**Quick Audio Switcher (QAS)** không đơn thuần là một bảng trộn âm lượng (Volume Mixer) thay thế cho khay hệ thống Windows. QAS được định vị là **"Trình điều khiển và định tuyến âm thanh ưu tiên bàn phím & ngữ cảnh tự động (Keyboard-First & Context-Aware Audio Controller)"** chuẩn giao diện Fluent Design dành cho Windows 11.

Sứ mệnh của QAS là rút ngắn thời gian thao tác âm thanh của người dùng PC từ $5\text{--}10\text{ giây}$ (phải rời khỏi cửa sổ đang làm việc, dùng chuột mở menu hệ thống, tìm ứng dụng, kéo thanh trượt) xuống còn **$< 0.2\text{ giây}$** thông qua phím tắt ngữ cảnh hoặc **$0\text{ giây}$** thông qua cơ chế tự động hóa theo tiến trình (Auto-Switch Rules).

## 1.2. Phân tích nỗi đau của thị trường (Problem Statement)
Mặc dù Windows 11 đã cải tiến bảng Quick Settings (`Win + Ctrl + V`), người dùng chuyên nghiệp vẫn gặp phải $5$ rào cản lớn hàng ngày:
1. **Gián đoạn luồng công việc & Trò chơi (Workflow/Gaming Interruption):** Khi đang chơi game toàn màn hình (Fullscreen Exclusive/Borderless) hoặc thuyết trình, nếu âm thanh của game/video quá to át tiếng bạn bè trên Discord, người dùng buộc phải `Alt + Tab` hoặc mở Xbox Game Bar (`Win + G`) nặng nề để giảm âm lượng.
2. **Độ trễ giao diện gốc của Windows (Native UI Latency):** Tổ hợp `Win + Ctrl + V` của Windows 11 thường mất từ $400\text{ ms}$ đến $1200\text{ ms}$ để khởi tạo danh sách thiết bị và ứng dụng, đôi khi bị treo hoặc không phản hồi ngay lập tức.
3. **Không có khả năng định tuyến nhanh cho cửa sổ đang mở (Lack of Foreground Routing):** Không có phím tắt gốc nào cho phép đẩy riêng âm thanh của ứng dụng đang mở trước mặt sang một thiết bị khác (ví dụ: đẩy trình duyệt sang Loa ngoài trong khi giữ Game ở Tai nghe).
4. **Thao tác lặp đi lặp lại mỗi ngày (Repetitive Manual Switching):** Mỗi khi mở Zoom/Teams/Discord hoặc khởi động game, người dùng phải tự tay đổi từ Loa ngoài sang Tai nghe + Mic rời, và khi tắt đi lại phải đổi ngược về Loa ngoài.
5. **Nỗi ám ảnh quên tắt/bật Mic (Microphone Anxiety):** Người dùng làm việc từ xa (Remote Workers) và Streamers không có một chỉ báo trực quan, đồng nhất ở cấp hệ điều hành để biết chắc chắn $100\%$ rằng Microphone của mình đang bị tắt tiếng (Muted) hay đang thu âm, cũng như thiếu phím tắt Push-to-Talk / Global Mute hoạt động xuyên suốt mọi ứng dụng.

## 1.3. Chân dung người dùng mục tiêu (User Personas)

| Nhóm người dùng | Đặc điểm hành vi | Nỗi đau lớn nhất (Pain Points) | Tính năng QAS giải quyết (Key Hook) | Khả năng chi trả (WTP) |
| :--- | :--- | :--- | :--- | :--- |
| **1. Game thủ & Streamer** (*Hardcore / Competitive*) | Cắm đồng thời Loa, Tai nghe Gaming (USB/DAC), Mic rời XLR/USB; mở Game + Discord + Spotify + OBS. | Tiếng game lúc đầu trận quá to át tiếng đồng đội; `Alt + Tab` ra chỉnh nhạc dễ gây crash game hoặc tụt FPS. | Phím tắt `Alt + Lăn chuột` giảm trực tiếp tiếng cửa sổ đang mở; Tự động chuyển sang Tai nghe khi mở game. | **Rất cao** ($3.99\text{--}4.99\text{ USD}$) nếu app nhẹ và không bị Anti-Cheat chặn. |
| **2. Nhân sự Hybrid / Remote & Dev** (*Knowledge Workers*) | Họp Google Meet, Zoom, MS Teams liên tục; dùng tai nghe Bluetooth (AirPods/Sony) và loa màn hình. | Quên đổi thiết bị khi vào cuộc gọi; không biết Mic đang bật hay tắt khi rời bàn; tai nghe Bluetooth tự chuyển sang chế độ Hands-Free làm hỏng chất lượng nhạc. | Tự động kích hoạt Profile "Họp Online" khi phát hiện Zoom/Teams thu âm; Đèn báo Mic Mute nổi trên màn hình; Khóa chế độ Hands-Free. | **Cao** ($2.99\text{--}4.99\text{ USD}$) vì phục vụ trực tiếp công việc. |
| **3. Power Users / Đa màn hình** (*Multi-Monitor Setup*) | Sử dụng $2\text{--}3$ màn hình; vừa làm việc ở màn hình chính vừa bật YouTube/Netflix ở màn hình phụ. | Muốn xuất âm thanh video ở màn hình phụ ra loa TV/màn hình, còn tiếng thông báo công việc giữ ở tai nghe. | Phím tắt đẩy nhanh ứng dụng đang trỏ chuột sang thiết bị âm thanh thứ 2 (Per-App Routing Hotkey). | **Cao** ($3.99\text{ USD}$). |

## 1.4. Ma trận phân tích đối thủ cạnh tranh & Lợi thế độc tôn (USP Matrix)

| Tiêu chí so sánh | Windows 11 (`Win+Ctrl+V`) | EarTrumpet (MS Store) | SoundSwitch (GitHub) | SteelSeries Sonar / Voicemeeter | **Quick Audio Switcher (QAS)** |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Có mặt trên MS Store** | Có sẵn | Có | Không (Phải trả phí/Tải ngoài) | Không | **Có (Tối ưu ASO)** |
| **Giao diện Win 11 Fluent (Mica)** | Có | Không (Chuẩn Win 10 cũ) | Không (WinForms cổ điển) | Giao diện riêng rất nặng | **Có (Chuẩn WinUI 3 / Fluent)** |
| **Đổi Loa/Mic bằng Hotkey** | Không | Rất hạn chế | Có (Mạnh) | Phức tạp | **Có (Hỗ trợ chu kỳ & cặp Combo)** |
| **Chỉnh Volume App đang mở bằng Hotkey (`Alt + Scroll`)** | Không | Không | Không | Không | **CÓ (Killer Feature #1)** |
| **Đổi thiết bị cho riêng App đang mở bằng 1 phím tắt** | Không | Phải dùng chuột kéo thả | Có nhưng cấu hình rối | Phải cấu hình Virtual Cable | **CÓ (Killer Feature #2)** |
| **Tự động đổi thiết bị khi mở/đóng Game hoặc App họp** | Không | Không | Không có Rule chi tiết | Không | **CÓ (Killer Feature #3)** |
| **Tạo Virtual Audio Device** | Không | Không | Không | Có (Gây trễ và lỗi driver) | **Không (Can thiệp trực tiếp WASAPI, $0\text{ ms}$ độ trễ)** |
| **Mức tiêu thụ RAM khi chạy nền** | Hệ thống | $\approx 35\text{--}50\text{ MB}$ | $\approx 20\text{--}30\text{ MB}$ | $150\text{--}400\text{ MB}$ | **$< 20\text{ MB}$ (Tối ưu Native)** |

---

# PHẦN 2: ĐẶC TẢ TÍNH NĂNG CHI TIẾT (FUNCTIONAL REQUIREMENTS)

## 2.1. Module 1: System Tray Flyout (Bảng điều khiển trung tâm)
* **FR-1.1 (Khởi chạy tức thì):** Khi người dùng nhấp chuột trái vào icon QAS trên System Tray (hoặc bấm phím tắt mở Flyout, mặc định `Win + Alt + V`), cửa sổ Flyout phải hiển thị trong vòng $< 50\text{ ms}$ (nhờ cơ chế Pre-warmed Hidden Window).
* **FR-1.2 (Chuyển đổi thiết bị 1 chạm):**
  * Hiển thị danh sách **Output Devices** (Loa, Tai nghe, HDMI/DisplayPort Audio) và **Input Devices** (Microphone) đang hoạt động.
  * Cho phép ẩn các thiết bị không bao giờ dùng (ví dụ: cổng âm thanh ảo của màn hình không có loa) chỉ bằng một cú nhấp chuột phải $\rightarrow$ *Hide Device*.
  * Cho phép đặt tên gợi nhớ (Custom Alias) và chọn Icon riêng (Loa bàn, Tai nghe chụp, AirPods, Mic thu âm) cho từng thiết bị.
* **FR-1.3 (Per-App Volume Mixer thông minh):**
  * Liệt kê tất cả các ứng dụng đang có phiên âm thanh (Active Audio Sessions).
  * Tự động gộp các tiến trình con của cùng một ứng dụng (ví dụ: nhiều tiến trình `chrome.exe` hoặc `msedgewebview2.exe`) thành một thanh trượt duy nhất.
  * Hiển thị thanh đo cường độ âm thanh thời gian thực (Real-time Peak Meter $60\text{ FPS}$) bên dưới thanh trượt của từng ứng dụng để người dùng biết ngay ứng dụng nào đang phát ra tiếng ồn.
  * Nút chọn nhanh thiết bị xuất (Output Routing Dropdown) ngay trên dòng của từng ứng dụng.
* **FR-1.4 (Thao tác chuột nâng cao trên System Tray Icon):**
  * **Lăn chuột trên Icon System Tray:** Tăng/giảm âm lượng tổng (Master Volume) theo bước nhảy cấu hình được (mặc định $\pm 2\%$).
  * **Nhấp chuột giữa (Middle Click) vào Icon:** Tắt/Bật tiếng nhanh (Toggle Mute) cho Loa hoặc Mic (tùy cấu hình người dùng chọn).
  * **Nhấp đúp chuột trái (Double Click) vào Icon:** Chuyển đổi luân phiên ngay lập tức giữa $2$ thiết bị âm thanh yêu thích (Favorite Toggle).

## 2.2. Module 2: Engine Phím tắt & Điều khiển Cửa sổ đang mở (Focused App Control)
Đây là tính năng cốt lõi tạo nên sự khác biệt tuyệt đối so với EarTrumpet và Windows 11.
* **FR-2.1 (Chỉnh âm lượng ứng dụng đang mở - Foreground Volume Control):**
  * Khi người dùng giữ phím bổ trợ (ví dụ: `Alt` hoặc `Ctrl + Shift`) và **lăn con lăn chuột**, hoặc bấm `Ctrl + Alt + Up/Down`, hệ thống sẽ xác định cửa sổ đang có tiêu điểm (`GetForegroundWindow()`).
  * Hệ thống ánh xạ `HWND` $\rightarrow$ `ProcessId` $\rightarrow$ Phiên âm thanh WASAPI tương ứng và tăng/giảm âm lượng của riêng ứng dụng đó mà không làm thay đổi âm lượng hệ thống hay các ứng dụng chạy nền khác.
  * **Cơ chế Fallback thông minh:** Nếu cửa sổ đang mở là یک ứng dụng đa tiến trình (như trình duyệt Chrome/Edge hoặc Electron App như Discord/Spotify nơi tiến trình giao diện khác với tiến trình phát âm thanh), thuật toán phải duyệt cây tiến trình cha-con (Parent-Child Process Tree) hoặc đối chiếu đường dẫn thực thi (`ExecutablePath`) để tìm đúng Audio Session.
* **FR-2.2 (Mute nhanh ứng dụng đang mở):**
  * Phím tắt (mặc định `Ctrl + Alt + M`) giúp tắt tiếng ngay lập tức ứng dụng đang active trên màn hình (rất hữu ích khi game đang ở màn hình chờ quá ồn).
* **FR-2.3 (Chuyển đổi cổng xuất âm thanh cho riêng ứng dụng đang mở):**
  * Phím tắt (mặc định `Ctrl + Alt + S`) đẩy luồng âm thanh của ứng dụng đang active sang thiết bị tiếp theo trong danh sách Yêu thích (Per-App Endpoint Cycling).
* **FR-2.4 (Gán phím tắt cố định cho ứng dụng cụ thể - Pinned App Hotkeys):**
  * Cho phép người dùng gán phím tắt cố định cho một ứng dụng bất kể ứng dụng đó đang ẩn hay hiện. Ví dụ: `Ctrl + NumPad +` / `Ctrl + NumPad -` luôn luôn tăng/giảm âm lượng của **Spotify** hoặc **Discord** dù người dùng đang chơi game toàn màn hình.

## 2.3. Module 3: Quản lý Combo Thiết bị (Audio Profiles) & Auto-Switch Rules
* **FR-3.1 (Audio Profiles - Cặp Loa + Mic đồng bộ):**
  * Cho phép đóng gói cấu hình gồm: `Default Playback Device` + `Default Communication Playback Device` + `Default Recording Device` + `Mức âm lượng khởi tạo mặc định` thành một **Profile**.
  * Ví dụ:
    * **Profile "Work / Meeting":** Tai nghe Sony WH-1000XM5 (Output, Volume $65\%$) + Mic rời Elgato Wave (Input, Gain $80\%$).
    * **Profile "Chill / Speakers":** Loa Edifier (Output, Volume $40\%$) + Tắt Mic (Input Muted).
* **FR-3.2 (Quy tắc tự động chuyển đổi theo ngữ cảnh - Context-Aware Auto-Switch):**
  * Người dùng thiết lập các luật điều kiện theo cấu trúc `IF [Trigger] THEN [Action] ELSE [Revert]`:
    * **Trigger 1 (Process Started / Active):** Khi phát hiện tiến trình `cs2.exe`, `valorant.exe`, `Zoom.exe` khởi chạy.
    * **Trigger 2 (Microphone In-Use Detection):** Khi bất kỳ ứng dụng nào bắt đầu mở luồng thu âm (Recording Session chuyển sang trạng thái `AudioSessionStateActive`).
    * **Trigger 3 (Hardware Plug/Unplug):** Khi cắm hoặc rút một thiết bị cụ thể (ngăn chặn việc Windows tự ý chuyển âm thanh sang tay cầm PS5 DualSense hoặc màn hình mới cắm).
  * **Cơ chế chống nhảy loạn (Debounce & Priority Queue):** Các Rule có thứ tự ưu tiên từ $1$ đến $N$. Khi đóng ứng dụng, hệ thống chờ một khoảng thời gian trễ cấu hình được (Cooldown $3\text{--}5\text{ giây}$) trước khi trả về Profile mặc định để tránh trường hợp game khởi động lại làm nhảy thiết bị liên tục.

## 2.4. Module 4: Kiểm soát Microphone Toàn cục (Global Mic Guard)
* **FR-4.1 (Global Mic Mute Hotkey & Sync):**
  * Phím tắt toàn cục (ví dụ `Alt + M` hoặc nút `Pause/Break`) khóa trực tiếp ở tầng phần cứng/driver (`IAudioEndpointVolume::SetMute`) của thiết bị thu âm mặc định.
* **FR-4.2 (Chế độ Push-to-Talk toàn hệ thống):**
  * Biến bất kỳ ứng dụng nào không hỗ trợ Push-to-Talk thành có Push-to-Talk: Mặc định luôn khóa Mic ở cấp Windows, chỉ mở khóa Mic khi người dùng nhấn giữ phím tắt đã cài đặt.
* **FR-4.3 (Mic Status Pill & Âm báo Beep):**
  * Hiển thị một viên thuốc trạng thái nhỏ gọn (Mic Pill) có thể kéo thả, ghim ở một góc màn hình và cho phép bấm xuyên qua (Click-through `WS_EX_TRANSPARENT`) khi Mic đang bật hoặc tắt trong cuộc họp.
  * Phát âm thanh phản hồi ngắn (Custom Spatial Audio Cue $< 150\text{ ms}$, tần số cao khi Unmute, tần số trầm khi Mute) để người dùng nhận biết ngay cả khi không nhìn màn hình.

## 2.5. Module 5: Hệ thống OSD (On-Screen Display) Chuẩn Fluent & Thân thiện với Game
* **FR-5.1 (Hiển thị thông tin ngữ cảnh):**
  * Mỗi khi người dùng dùng phím tắt đổi thiết bị hoặc chỉnh âm lượng của một ứng dụng, một thanh OSD hiện đại (bo góc $12\text{px}$, nền Acrylic mờ) sẽ xuất hiện mượt mà trong $1.5\text{ giây}$, hiển thị rõ: **Icon ứng dụng/thiết bị + Tên ứng dụng/thiết bị + Thanh phần trăm âm lượng**.
* **FR-5.2 (Chế độ Không làm phiền khi chơi Game Fullscreen):**
  * Tự động phát hiện khi người dùng đang chạy ứng dụng Direct3D/Vulkan ở chế độ Fullscreen Exclusive để không cướp quyền Focus (No-Activate Window `WS_EX_NOACTIVATE`) hoặc tùy chọn chỉ phát âm báo mà ẩn hoàn toàn OSD.

---

# PHẦN 3: KIẾN TRÚC KỸ THUẬT & HỆ THỐNG CỐT LÕI (SYSTEM ARCHITECTURE)

## 3.1. Lựa chọn Tech Stack & Lý giải Kỹ thuật
Để đạt được đồng thời $3$ mục tiêu: **Giao diện chuẩn Windows 11 đẹp mắt**, **Truy cập sâu vào COM/Win32 API**, và **Dung lượng RAM siêu nhẹ ($< 25\text{ MB}$)**, kiến trúc kỹ thuật được lựa chọn như sau:

* **Ngôn ngữ & Runtime:** **C# (.NET 8.0 / .NET 9.0 Windows Target)** kết hợp với thư viện sinh mã nguồn P/Invoke tự động **`CsWin32` (Microsoft.Windows.CsWin32)** để loại bỏ hoàn toàn chi phí Marshaling dư thừa.
* **UI Framework:** **WPF (.NET 8/9) tích hợp `WPF-UI` (Fluent Design System) + Win32 Interop (`DwmSetWindowAttribute`)** HOẶC **WinUI 3 (Windows App SDK 1.6)**.
  * *Lý giải kiến trúc thực chiến:* Đối với tiện ích System Tray kết hợp Flyout và OSD Overlay cần ẩn/hiện tức thì hàng trăm lần mỗi ngày, **WPF trên .NET 8/9 kết hợp DWM Mica/Acrylic API gốc của Windows 11** có lợi thế vượt trội về tốc độ hiển thị cửa sổ (`Show()` $< 15\text{ ms}$), kiểm soát `WndProc` trực tiếp cho các thuộc tính `WS_EX_TOOLWINDOW`, `WS_EX_NOACTIVATE`, `WS_EX_TRANSPARENT`, và tiêu thụ RAM thấp hơn WinUI 3 khoảng $40\%$.
* **Audio Engine:** Tự xây dựng tầng **Native COM Audio Wrapper** trực tiếp trên Windows Core Audio APIs (`mmdeviceapi.dll`, `AudioSes.dll`), không phụ thuộc hoàn toàn vào các thư viện cồng kềnh để kiểm soát tuyệt đối vòng đời bộ nhớ COM (`Marshal.ReleaseComObject`).

## 3.2. Sơ đồ Kiến trúc Đa tầng (Multi-Layered Architecture Diagram)

~~~text
+-----------------------------------------------------------------------------------+
|                        PRESENTATION LAYER (FLUENT UI / DWM)                       |
|  +------------------------+  +------------------------+  +---------------------+  |
|  |   System Tray Flyout   |  |  Overlay OSD & MicPill |  | Settings & Rule GUI |  |
|  | (Mica/Acrylic, 60 FPS) |  | (WS_EX_NOACTIVATE/TOPM)|  |  (MVVM Pattern)     |  |
|  +-----------+------------+  +-----------+------------+  +----------+----------+  |
+--------------|---------------------------|--------------------------|-------------+
               |                           |                          |
+--------------v---------------------------v--------------------------v-------------+
|                      APPLICATION & ORCHESTRATION SERVICES                         |
|  +------------------------+  +------------------------+  +---------------------+  |
|  |  AudioRouterService    |  |  AutoSwitchRuleEngine  |  |  StoreLicenseMgr    |  |
|  | (Device & App Routing) |  | (Priority & Debounce)  |  | (MS Store IAP API)  |  |
|  +-----------+------------+  +-----------+------------+  +----------+----------+  |
+--------------|---------------------------|--------------------------|-------------+
               |                           |                          |
+--------------v---------------------------v--------------------------v-------------+
|                    LOW-LEVEL CORE ENGINE & WIN32 / COM INTEROP                    |
|  +------------------------+  +------------------------+  +---------------------+  |
|  | WASAPI & PolicyConfig  |  |  Global Input Manager  |  | Process Watcher     |  |
|  | - IMMDeviceEnumerator  |  | - RegisterHotKey       |  | - SetWinEventHook   |  |
|  | - IAudioSessionManager2|  | - WH_MOUSE_LL (Scroll) |  | - Process Tree Map  |  |
|  | - IPolicyConfig (Undoc)|  | - RawInput Fallback    |  | - Audio State Event |  |
|  | - IAudioPolicyConfig   |  |                        |  |                     |  |
|  +-----------+------------+  +-----------+------------+  +----------+----------+  |
+--------------|---------------------------|--------------------------|-------------+
               |                           |                          |
+--------------v---------------------------v--------------------------v-------------+
|                         WINDOWS OS KERNEL & SUBSYSTEMS                            |
|        [Audiosrv / AudioEndpointBuilder]       [User32.dll / DwmApi.dll]          |
+-----------------------------------------------------------------------------------+
~~~

## 3.3. Đặc tả Tương tác Tầng thấp với Windows Core Audio APIs (COM Interop)

Windows không cung cấp API công khai (Documented Public API) trong .NET để đổi thiết bị âm thanh mặc định của hệ thống hoặc đổi thiết bị xuất cho từng ứng dụng riêng lẻ. QAS giải quyết triệt để bài toán này bằng cách gọi trực tiếp vào các **Undocumented COM Interfaces** được chính `sndvol.exe` và Windows Settings sử dụng.

### 3.3.1. Chuyển đổi Thiết bị Mặc định Hệ thống (`IPolicyConfig`)
Để đổi nhanh Loa hoặc Mic mặc định cho toàn hệ thống (bao gồm cả `eConsole`, `eMultimedia`, và `eCommunications`), QAS khởi tạo COM Class `CPolicyConfigClient` (`{870AF99C-171D-4F9E-AF0D-E63DF40C2BC9}`) và gọi phương thức `SetDefaultEndpoint`:

~~~csharp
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
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bDefault, IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pEndpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr pMode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bFxStore, IntPtr key, IntPtr pv);
        
        // Phương thức cốt lõi để chuyển đổi nhanh Loa/Mic mặc định
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, ERole role);
        
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string pszDeviceName, bool bVisible);
    }
}
~~~

### 3.3.2. Định tuyến Âm thanh cho Từng Ứng dụng (`IAudioPolicyConfigFactory`)
Từ Windows 10 Build $1709+$ và xuyên suốt Windows 11, Microsoft quản lý việc định tuyến âm thanh từng ứng dụng (Per-App Audio Routing) thông qua một WinRT Activation Factory có tên `Windows.Media.Internal.AudioPolicyConfig`.

Quy trình kỹ thuật để chuyển thiết bị xuất của một tiến trình `processId` sang thiết bị `targetDeviceId`:
1. Gọi `RoGetActivationFactory` với chuỗi HSTRING `"Windows.Media.Internal.AudioPolicyConfig"` và GUID của `IAudioPolicyConfigFactory`.
2. Tạo chuỗi giao diện phần cứng (Device Interface Path) tương ứng với `DataFlow` (Render/Capture) thông qua `DEVINTERFACE_AUDIO_RENDER` (`{E6327CAD-DCEC-4949-AE8A-991E976A79D2}`).
3. Gọi phương thức `SetPersistedDefaultAudioEndpoint(uint processId, EDataFlow flow, ERole role, HSTRING deviceId)` để chuyển luồng âm thanh của ứng dụng ngay lập tức mà không cần khởi động lại ứng dụng đó.

### 3.3.3. Thuật toán Ánh xạ Cửa sổ Đang mở sang Phiên Âm thanh (Foreground-to-AudioSession Resolver)
Khi người dùng bấm phím tắt chỉnh âm lượng cho cửa sổ đang mở trước mặt, nhiều ứng dụng hiện đại (như Chrome, Edge, Discord, Steam, hay các game chạy qua Launcher) tách biệt tiến trình hiển thị cửa sổ (`UI Process`) và tiến trình phát âm thanh (`Audio Worker Process`).

QAS sử dụng thuật toán tìm kiếm 3 tầng đảm bảo độ chính xác $99.9\%$:
* **Tầng 1 (Direct PID Match):** Lấy `HWND = GetForegroundWindow()`, gọi `GetWindowThreadProcessId(HWND, out uint foregroundPid)`. Duyệt danh sách `IAudioSessionControl2`, nếu `session.GetProcessId() == foregroundPid` $\rightarrow$ Khớp ngay lập tức (Độ phức tạp $O(N)$ với $N \le 30$, thời gian thực thi $< 0.1\text{ ms}$).
* **Tầng 2 (Process Tree Hierarchy Match):** Nếu Tầng 1 không khớp, sử dụng `CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0)` để dựng nhanh đồ thị cha-con:
  * Kiểm tra xem có phiên âm thanh nào có `ParentProcessId == foregroundPid` (tiến trình con phát âm thanh) hoặc có cùng `ParentProcessId` (tiến trình anh em) hay không.
* **Tầng 3 (Executable Path / Package Family Name Match):** Lấy tên tệp thực thi đầy đủ (`QueryFullProcessImageName`) của `foregroundPid`. Nếu trùng tên tệp thực thi hoặc cùng thư mục gốc với bất kỳ tiến trình nào đang có phiên âm thanh active $\rightarrow$ Áp dụng thay đổi âm lượng cho nhóm phiên đó.

## 3.4. Toán học Âm thanh & Chuẩn hóa Đường cong Âm lượng (Audio Math)
Tai người cảm nhận độ to của âm thanh theo thang logarit chứ không phải tuyến tính.
* Đối với thanh trượt ứng dụng (`ISimpleAudioVolume`), Windows API nhận giá trị tuyến tính theo biên độ ($s \in [0.0, 1.0]$). Nếu tăng giảm đơn thuần theo biên độ, người dùng sẽ thấy khoảng từ $50\%$ đến $100\%$ gần như không thay đổi nhiều, trong khi từ $1\%$ đến $10\%$ lại nhảy quá gắt.
* Đối với thiết bị phần cứng (`IAudioEndpointVolume`), Windows sử dụng đường cong Tapered Audio Curve hoặc thang đo Decibel ($\text{dB}$).

Để đảm bảo cảm giác chỉnh âm lượng mượt mà và đồng nhất, QAS áp dụng công thức chuyển đổi giữa tỷ lệ hiển thị cho người dùng $P \in [0, 100]$ và hệ số biên độ âm thanh thực tế $A \in [0.0, 1.0]$ theo hàm mũ bậc $k$ (với $k \approx 2.0$ cho ứng dụng thông thường) hoặc theo dải động $D = 60\text{ dB}$:

$$A(P) = \begin{cases} 0, & \text{khi } P = 0 \\ 10^{\frac{(P - 100) \cdot D}{2000}}, & \text{khi } 0 < P \le 100 \end{cases}$$

Ngược lại, khi đọc giá trị từ hệ thống để hiển thị lên thanh trượt UI và OSD:

$$P(A) = \text{round}\left(100 + \frac{2000 \cdot \log_{10}(A)}{D}\right)$$

Khi tính toán thanh đo cường độ âm thanh thời gian thực (Peak Meter `IAudioMeterInformation::GetPeakValue`), giá trị trả về $v_{\text{peak}} \in [0.0, 1.0]$ được làm mượt bằng bộ lọc thông thấp (Exponential Moving Average - EMA) ở tốc độ khung hình $f = 60\text{ Hz}$ để thanh nhảy mượt mắt mà không bị giật cục:

$$M_t = \alpha \cdot v_{\text{peak}, t} + (1 - \alpha) \cdot M_{t-1}$$

Trong đó hệ số tấn công (Attack) khi âm thanh tăng lên là $\alpha_{\text{attack}} = 0.65$ (phản hồi cực nhạy) và hệ số suy giảm (Release) khi âm thanh nhỏ đi là $\alpha_{\text{release}} = 0.18$ (rơi xuống từ từ, dễ quan sát).

## 3.5. Hệ thống Bắt Phím tắt & Chuột Không Độ Trễ (Zero-Lag Input Engine)
Một lỗi chí mạng của nhiều phần mềm tiện ích viết bằng C# là đặt hàm xử lý logic nặng bên trong callback của `WH_MOUSE_LL` hoặc `WH_KEYBOARD_LL`. Nếu hàm callback xử lý quá thời gian quy định của Windows (`LowLevelHooksTimeout`, thường là $300\text{ ms}$), con trỏ chuột của người dùng sẽ bị khựng/đơ trên màn hình và Windows sẽ âm thầm gỡ bỏ Hook.

**Giải pháp kiến trúc của QAS:**
1. **Phím tắt tổ hợp tiêu chuẩn (ví dụ `Ctrl + Alt + S`):** Luôn ưu tiên đăng ký bằng Win32 API `RegisterHotKey`. Cơ chế này được xử lý trực tiếp bởi hệ điều hành ở mức Kernel/User32, tốn $0\%$ CPU và không bao giờ gây trễ bàn phím.
2. **Tổ hợp Phím + Con lăn chuột (ví dụ `Alt + Mouse Wheel`):**
   * Chỉ cài đặt `SetWindowsHookEx(WH_MOUSE_LL)` khi tính năng này được người dùng bật.
   * Bên trong hàm callback `LowLevelMouseProc`, chỉ kiểm tra nhanh:
     1. `wParam == WM_MOUSEWHEEL` (Nếu là `WM_MOUSEMOVE` thì gọi `CallNextHookEx` thoát ngay lập tức trong $< 0.001\text{ ms}$).
     2. Kiểm tra trạng thái phím bổ trợ bằng `GetAsyncKeyState(VK_MENU)` (phím `Alt`).
     3. Nếu khớp tổ hợp, đẩy một thông điệp bất đồng bộ vào `System.Threading.Channels.Channel<InputCommand>` (Lock-free Ring Buffer) cho luồng Audio Worker xử lý, sau đó trả về `(LRESULT)1` để chặn sự kiện cuộn trang truyền xuống cửa sổ bên dưới.

---

# PHẦN 4: THIẾT KẾ GIAO DIỆN, WIREFRAMES & TRẢI NGHIỆM NGƯỜI DÙNG (UI/UX)

## 4.1. Tiêu chuẩn Thiết kế (Design System)
* **Chất liệu nền (Backdrop Material):** Sử dụng API `DwmSetWindowAttribute` với cờ `DWMWA_SYSTEMBACKDROP_TYPE = DWMSBT_TRANSIENTWINDOW` (Acrylic cho Flyout) và `DWMSBT_MAINWINDOW` (Mica cho cửa sổ Settings), kết hợp `DWMWA_WINDOW_CORNER_PREFERENCE = DWMWCP_ROUND` (bo góc phần cứng chuẩn Windows 11 kèm đổ bóng tự nhiên).
* **Hệ màu sắc (Color Palette):** Tự động đồng bộ với Theme Sáng/Tối của Windows và màu Accent (`UISettings.GetColorValue(UIColorType.Accent)`).
* **Typography:** Font chữ mặc định `Segoe UI Variable Display` & `Segoe UI Variable Text`, cùng bộ icon vector `Segoe Fluent Icons`.

## 4.2. ASCII Wireframes Chi Tiết

### 4.2.1. Màn hình 1: System Tray Flyout (Chiều rộng: $360\text{px}$, Chiều cao tự co giãn: $420\text{--}540\text{px}$)
~~~text
+------------------------------------------------------------------+
|  [Loa Icon]  OUTPUT DEVICE                         [Profile: 🎮] |
|  +------------------------------------------------------------+  |
|  | (•) 🎧 Tai nghe HyperX Cloud II             [82%] =====O=  |  |
|  | ( ) 🔊 Loa ngoài Edifier R1280DB            [40%]         |  |
|  +------------------------------------------------------------+  |
|                                                                  |
|  [Mic Icon]  INPUT DEVICE                          [PTT: OFF]    |
|  +------------------------------------------------------------+  |
|  | (•) 🎙️ Elgato Wave:3 Mic       [Mute: OFF]  [90%] ======O  |  |
|  +------------------------------------------------------------+  |
|------------------------------------------------------------------|
|  APPLICATIONS (4 Active)                    [Focus: CS2.exe ⚡]  |
|                                                                  |
|  [🎮] Counter-Strike 2                         [🎧 HyperX v]     |
|       ==================O======== [ 65% ]      🔊                |
|       Peak: |||||||||||||||...................                   |
|                                                                  |
|  [💬] Discord                                  [🎧 HyperX v]     |
|       ==========================O [100% ]      🔊                |
|       Peak: ||||||||..........................                   |
|                                                                  |
|  [🎵] Spotify                                  [🔊 Edifier v]    |
|       =======O=================== [ 25% ]      🔊                |
|       Peak: |||||||||||||||||||||.............                   |
|                                                                  |
|  [🌐] Google Chrome (3 tabs)                   [Default   v]     |
|       --------------------O------ [ 80% ]      🔇 (Muted)        |
|------------------------------------------------------------------|
|  [⚡ Auto-Switch: ON]        [⌨️ Hotkeys]          [⚙️ Settings] |
+------------------------------------------------------------------+
~~~

### 4.2.2. Màn hình 2: Thanh OSD Nổi trên Màn hình (Kích thước: $280\text{px} \times 68\text{px}$)
*Hiển thị ở góc trên bên trái hoặc chính giữa phía dưới màn hình khi bấm phím tắt.*

**Trạng thái A: Khi chỉnh âm lượng ứng dụng đang mở (`Alt + Lăn chuột`)**
~~~text
+---------------------------------------------------+
|  +------+   Counter-Strike 2          [ 🎧 65% ]  |
|  |  🎮  |   ===================O==========        |
|  +------+   Routed to: HyperX Cloud II            |
+---------------------------------------------------+
~~~

**Trạng thái B: Khi bấm phím tắt Đổi nhanh Thiết bị (`Ctrl + Alt + Q`)**
~~~text
+---------------------------------------------------+
|  +------+   Switched Audio Profile                |
|  |  🎧  |   🎮 Gaming Mode (HyperX + Wave:3)      |
|  +------+   Output: 80%  |  Mic: Unmuted 🟢       |
+---------------------------------------------------+
~~~

**Trạng thái C: Viên thuốc trạng thái Mic (Mic Status Pill - $110\text{px} \times 32\text{px}$)**
~~~text
Khi Mic đang Tắt (An toàn):       Khi Mic đang Thu âm:
  +-----------------------+         +-----------------------+
  | 🔴🎙️ MIC MUTED (Alt+M)|         | 🟢🎙️ LIVE (Zoom.exe)  |
  +-----------------------+         +-----------------------+
~~~

### 4.2.3. Màn hình 3: Cửa sổ Thiết lập & Rule Builder (Settings & Automation Studio)
~~~text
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
|                      |     • KHI: cs2.exe, valorant.exe đang chạy                |
|                      |     • ĐỔI SANG: 🎧 HyperX Cloud II (Volume: 85%)          |
|                      |     • ĐỒNG THỜI: Giảm Spotify.exe xuống còn 15%           |
|                      |                                           [Sửa]  [Xóa]    |
|                      |  -------------------------------------------------------  |
|                      |  🛡️ CHỐNG NHẢY THIẾT BỊ (DEVICE GUARD)                    |
|                      |  [x] Chặn tự động chuyển sang tay cầm PS5/Xbox khi cắm dây|
|                      |  [x] Khóa chế độ Bluetooth Hands-Free AG (Giữ chất lượng) |
+----------------------+-----------------------------------------------------------+
~~~

---

# PHẦN 5: CẤU TRÚC DỮ LIỆU, LƯU TRỮ & CẤU HÌNH (DATA MODELS & STORAGE)

## 5.1. Kiến trúc Lưu trữ
* **Vị trí lưu trữ:** `%LocalAppData%\QuickAudioSwitcher\Config\settings.json`.
* Đối với phiên bản đóng gói MSIX trên Microsoft Store, ứng dụng sử dụng thư mục `ApplicationData.Current.LocalFolder` hoặc thư mục `LocalAppData` thật để đảm bảo dữ liệu không bị mất khi cập nhật phiên bản.
* **Cơ chế Ghi An toàn (Atomic Write):** Mọi thay đổi cấu hình được ghi ra tệp tạm `settings.json.tmp`, sau đó dùng `File.Replace("settings.json.tmp", "settings.json", "settings.json.bak")` để đảm bảo nếu máy tính mất điện hoặc sập nguồn đột ngột, tệp cấu hình không bao giờ bị hỏng (Corrupted JSON).

## 5.2. Đặc tả JSON Schema Hoàn chỉnh (`settings.json`)

~~~json
{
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
    "micPillPosition": { "x": 1820, "y": 40 }
  },
  "devices": {
    "favoriteRenderDeviceIds": [
      "{0.0.0.00000000}.{a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d}",
      "{0.0.0.00000000}.{f6e5d4c3-b2a1-4f5e-9d8c-7b6a5f4e3d2c}"
    ],
    "hiddenDeviceIds": [
      "{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}"
    ],
    "deviceMetadata": {
      "{0.0.0.00000000}.{a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d}": {
        "customAlias": "Tai nghe HyperX Gaming",
        "customIcon": "Headset",
        "preventAutoHijack": false
      }
    }
  },
  "hotkeys": {
    "openFlyout": { "modifiers": ["Win", "Alt"], "key": "V", "enabled": true },
    "cycleOutputDevices": { "modifiers": ["Ctrl", "Alt"], "key": "Q", "enabled": true },
    "cycleInputDevices": { "modifiers": ["Ctrl", "Alt"], "key": "W", "enabled": true },
    "toggleGlobalMicMute": { "modifiers": ["Alt"], "key": "M", "enabled": true },
    "focusedAppVolumeScroll": {
      "enabled": true,
      "modifiers": ["Alt"],
      "useMouseWheel": true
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
    }
  ],
  "autoSwitchRules": [
    {
      "id": "rule_01",
      "name": "Auto Headset on FPS Games",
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
  ]
}
~~~

---

# PHẦN 6: XỬ LÝ NGOẠI LỆ, HIỆU NĂNG & BẢO MẬT (EDGE CASES & ANTI-CHEAT)

## 6.1. Ngân sách Hiệu năng Nghiêm ngặt (Strict Performance Budget)
Một tiện ích chạy nền 24/7 trên System Tray chỉ thành công khi người dùng quên mất sự tồn tại của nó trong Task Manager:

| Chỉ số kỹ thuật (Metric) | Ngưỡng mục tiêu (Target) | Ngưỡng tối đa cho phép (Max Limit) | Giải pháp kỹ thuật đảm bảo |
| :--- | :---: | :---: | :--- |
| **RAM khi chạy nền (Idle Working Set)** | $14\text{--}18\text{ MB}$ | $< 25\text{ MB}$ | Giải phóng tài nguyên UI khi Flyout đóng (`VirtualizingStackPanel`), gọi `GC.Collect` nhẹ sau khi đóng cửa sổ Settings. |
| **CPU khi nhàn rỗi (Idle CPU Usage)** | $0.00\%$ | $< 0.05\%$ | Tuyệt đối không dùng vòng lặp `Timer` (Polling) để quét thiết bị hay ứng dụng. Sử dụng $100\%$ cơ chế hướng sự kiện (`IMMNotificationClient`, `IAudioSessionNotification`, `SetWinEventHook`). |
| **CPU khi mở Flyout (Active Peak Meter)** | $< 0.8\%$ | $< 2.0\%$ | Chỉ kích hoạt luồng đọc `IAudioMeterInformation` ($60\text{ Hz}$) khi thuộc tính `Flyout.IsVisible == true`. Ngay khi Flyout ẩn đi, tạm dừng bộ đếm ngay lập tức. |
| **Độ trễ phản hồi Phím tắt (Hotkey Latency)** | $< 10\text{ ms}$ | $< 25\text{ ms}$ | Giữ sẵn tham chiếu COM `IPolicyConfig` trong một STA/MTA Thread chuyên biệt. |

## 6.2. Ma trận Xử lý 10 Edge Cases Khó Nhất trên Windows

1. **Tai nghe Bluetooth tự chuyển sang chế độ "Hands-Free AG Audio" (Âm thanh bị rè như radio cũ):**
   * *Nguyên nhân:* Khi vào game hoặc mở phần mềm có gọi tới Mic, Windows tự động kích hoạt Mic trên tai nghe Bluetooth, kéo theo băng thông âm thanh giảm xuống chuẩn HFP/HSP mono chất lượng thấp.
   * *Cách QAS xử lý:* Tính năng **"Bluetooth Hands-Free Guard"** sẽ tự động bắt sự kiện và khóa thiết bị thu âm mặc định về Mic rời hoặc Mic laptop ngay khi tai nghe Bluetooth kết nối, giữ cho tai nghe Bluetooth luôn ở chế độ Stereo A2DP chất lượng cao.
2. **Tay cầm PS5 DualSense / Xbox hoặc Màn hình mới cắm cướp mất âm thanh (Device Hijacking):**
   * *Nguyên nhân:* Khi cắm tay cầm PS5 qua cáp USB, Windows nhận diện tay cầm là một Loa + Mic mới và tự động chuyển toàn bộ âm thanh sang tay cầm.
   * *Cách QAS xử lý:* Lắng nghe sự kiện `IMMNotificationClient::OnDefaultDeviceChanged`. Nếu thiết bị mới nằm trong danh sách **"Prevent Auto-Hijack"** (hoặc khớp mẫu tên `Wireless Controller`, `NVIDIA High Definition Audio`), QAS lập tức gọi `IPolicyConfig::SetDefaultEndpoint` trong vòng $15\text{ ms}$ để trả âm thanh về thiết bị cũ.
3. **Vấn đề phân quyền UIPI khi Game chạy dưới quyền Administrator:**
   * *Nguyên nhân:* Nếu một tựa game chạy với quyền Administrator (Elevated), theo cơ chế bảo mật UIPI (User Interface Privilege Isolation) của Windows, một ứng dụng chạy ở quyền User thường sẽ không bắt được sự kiện `WH_MOUSE_LL` (`Alt + Scroll`) khi cửa sổ game đó đang active.
   * *Cách QAS xử lý:*
     * Các phím tắt đăng ký qua `RegisterHotKey` **vẫn hoạt động bình thường** ngay cả khi game chạy quyền Admin!
     * Đối với `Alt + Scroll`, QAS tích hợp tuỳ chọn bật `uiAccess="true"` (đối với bản cài đặt được ký chứng chỉ số) hoặc thông báo nhẹ trong Settings để người dùng khởi chạy kèm tiến trình Helper có quyền tương đương.
4. **Xung đột với các hệ thống Anti-Cheat (Riot Vanguard, Easy Anti-Cheat, BattlEye):**
   * *Nguyên nhân:* Các phần mềm vẽ OSD bằng kỹ thuật **DLL Injection / DirectX Hook** (như RivaTuner hay Discord Overlay) đôi khi bị Anti-Cheat chặn hoặc gây tụt FPS.
   * *Cách QAS xử lý:* QAS **TUYỆT ĐỐI KHÔNG** inject DLL vào bất kỳ tiến trình game nào. Thanh OSD của QAS là một cửa sổ Win32 độc lập hoàn toàn (`WS_POPUP | WS_VISIBLE`, Extended Style: `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`). Cách tiếp cận này an toàn $100\%$ trước mọi hệ thống Anti-Cheat cấp Kernel như Riot Vanguard.
5. **Ứng dụng thay đổi âm lượng nhưng chưa phát ra âm thanh (Inactive Session):**
   * *Cách QAS xử lý:* Nếu người dùng bấm phím tắt chỉnh âm lượng cho một ứng dụng vừa mở nhưng ứng dụng đó chưa khởi tạo `IAudioSessionControl2`, QAS lưu mức âm lượng mục tiêu vào bộ nhớ đệm `PendingVolumeMap[processName]` và áp dụng ngay ở mili-giây đầu tiên khi ứng dụng bắt đầu tạo phiên âm thanh (`OnSessionCreated`).
6. **Rút nóng thiết bị USB (Hot-Unplug) khi đang mở Flyout:**
   * *Cách QAS xử lý:* Bọc toàn bộ lời gọi COM trong khối xử lý mã lỗi `AUDCLNT_E_DEVICE_INVALIDATED` (`0x88890004`). Khi nhận mã lỗi này, hệ thống tự động gỡ bỏ thiết bị khỏi UI mà không gây văng ứng dụng (Crash).
7. **Thay đổi tỷ lệ thu phóng màn hình (DPI Scaling $100\% \rightarrow 150\% \rightarrow 200\%$):**
   * *Cách QAS xử lý:* Khai báo `PerMonitorV2` DPI Awareness trong Application Manifest. Tính toán tọa độ hiển thị của Flyout và OSD dựa trên `GetDpiForMonitor` để cửa sổ không bao giờ bị lệch khỏi góc màn hình.
8. **Windows Explorer khởi động lại (`explorer.exe` crash/restart):**
   * *Cách QAS xử lý:* Đăng ký lắng nghe thông điệp hệ thống `RegisterWindowMessage("TaskbarCreated")` trong `WndProc`. Khi `explorer.exe` khởi động lại, QAS tự động vẽ lại Icon trên System Tray.
9. **Chế độ Độc quyền Âm thanh (WASAPI Exclusive Mode):**
   * *Cách QAS xử lý:* Khi một phần mềm nghe nhạc audiophile (như Foobar2000, Tidal) chiếm quyền Exclusive Mode trên DAC, QAS hiển thị nhãn `[Exclusive Mode]` bên cạnh thiết bị trong Flyout để giải thích rõ cho người dùng vì sao các ứng dụng khác tạm thời không phát được tiếng.
10. **Nhiều thiết bị trùng tên (Ví dụ: 2 màn hình cùng tên "DELL U2723QE Audio"):**
    * *Cách QAS xử lý:* Kết hợp cả `PKEY_Device_FriendlyName` và `PKEY_DeviceInterface_FriendlyName` kèm hậu tố cổng kết nối hoặc cho phép đặt tên biệt danh riêng theo `Endpoint ID` duy nhất.

---

# PHẦN 7: ĐÓNG GÓI MSIX, CHỨNG NHẬN & PHÁT HÀNH MICROSOFT STORE

## 7.1. Cấu hình `Package.appxmanifest` Chuẩn Microsoft Store
Vì QAS là ứng dụng Desktop sử dụng Win32/COM API, ứng dụng sẽ được đóng gói dưới chuẩn **MSIX (Windows Application Packaging Project)** sử dụng quyền **`runFullTrust` (Desktop Bridge)**.

Dưới đây là cấu hình `Package.appxmanifest` hoàn chỉnh để tích hợp Khởi động cùng Windows (`StartupTask`) và vượt qua vòng duyệt của Microsoft:

~~~xml
<?xml version="1.0" encoding="utf-8"?>
<Package
  xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
  xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
  xmlns:uap5="http://schemas.microsoft.com/appx/manifest/uap/windows10/5"
  xmlns:desktop="http://schemas.microsoft.com/appx/manifest/desktop/windows10"
  xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
  IgnorableNamespaces="uap uap5 desktop rescap">

  <Identity
    Name="YourStudio.QuickAudioSwitcher"
    Publisher="CN=XXXX-XXXX-XXXX-XXXX"
    Version="1.0.0.0"
    ProcessorArchitecture="x64" />

  <Properties>
    <DisplayName>Quick Audio Switcher: Volume Mixer &amp; Sound Hotkeys</DisplayName>
    <PublisherDisplayName>Your Studio Name</PublisherDisplayName>
    <Logo>Assets\StoreLogo.png</Logo>
  </Properties>

  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.19041.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>

  <Resources>
    <Resource Language="en-US"/>
    <Resource Language="vi-VN"/>
  </Resources>

  <Applications>
    <Application Id="App" Executable="QuickAudioSwitcher.exe" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements
        DisplayName="Quick Audio Switcher"
        Description="Switch audio devices, control focused app volume with hotkeys, and automate sound routing."
        BackgroundColor="transparent"
        Square150x150Logo="Assets\Square150x150Logo.png"
        Square44x44Logo="Assets\Square44x44Logo.png">
      </uap:VisualElements>

      <Extensions>
        <!-- Tích hợp khởi động cùng Windows chuẩn MS Store (Không được tự ghi vào Registry Run) -->
        <desktop:Extension Category="windows.startupTask" Executable="QuickAudioSwitcher.exe" EntryPoint="Windows.FullTrustApplication">
          <desktop:StartupTask
            TaskId="QuickAudioSwitcherStartupTask"
            Enabled="true"
            DisplayName="Quick Audio Switcher Tray" />
        </desktop:Extension>

        <!-- Cho phép gọi nhanh từ Terminal / Run bằng lệnh 'qas' -->
        <uap5:Extension Category="windows.appExecutionAlias" Executable="QuickAudioSwitcher.exe" EntryPoint="Windows.FullTrustApplication">
          <uap5:AppExecutionAlias>
            <uap5:ExecutionAlias Alias="qas.exe" />
          </uap5:AppExecutionAlias>
        </uap5:Extension>
      </Extensions>
    </Application>
  </Applications>

  <Capabilities>
    <rescap:Capability Name="runFullTrust" />
  </Capabilities>
</Package>
~~~

## 7.2. Lưu ý Quan trọng để Vượt qua Vòng Kiểm duyệt (Store Certification Checklist)
Khi nộp ứng dụng sử dụng `runFullTrust` lên Microsoft Partner Center, đội ngũ kiểm duyệt của Microsoft sẽ kiểm tra thủ công. Bạn **BẮT BUỘC** phải tuân thủ $4$ quy tắc sau để được duyệt ngay trong lần đầu tiên:
1. **Sử dụng `StartupTask` API thay vì Registry:** Tuyệt đối không ghi vào `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Trong code C#, sử dụng `Windows.ApplicationModel.StartupTask.GetAsync("QuickAudioSwitcherStartupTask")` để bật/tắt khởi động cùng Windows.
2. **Không yêu cầu quyền Administrator ở tệp thực thi chính:** Trong file `app.manifest` của `QuickAudioSwitcher.exe`, thẻ `requestedExecutionLevel` bắt buộc phải là `<requestedExecutionLevel level="asInvoker" uiAccess="false" />`. Microsoft Store từ chối mọi gói MSIX có tiến trình chính đòi quyền `requireAdministrator` ngay khi mở.
3. **Khai báo rõ lý do sử dụng `runFullTrust` trong phần "Notes for Certification":**
   * *Mẫu văn bản tiếng Anh điền vào ô Notes trên Partner Center:*
     > *"This utility requires the `runFullTrust` capability to interact with Windows Core Audio APIs (`mmdeviceapi.dll`) and global keyboard shortcuts (`User32.dll` `RegisterHotKey`) so users can switch audio endpoints and adjust application volumes from the system tray."*
4. **Xử lý trạng thái khi đóng cửa sổ chính:** Khi tester của Microsoft mở ứng dụng từ nút "Open" trên Store, nếu ứng dụng chỉ tạo icon dưới System Tray mà không hiện bất kỳ cửa sổ nào trên màn hình, tester có thể đánh lỗi *"App fails to launch"*.
   * *Giải pháp:* Trong lần chạy đầu tiên (`FirstRun == true`) hoặc khi người dùng mở lại ứng dụng lúc ứng dụng đã chạy sẵn dưới khay hệ thống (Single Instance Mutex), hãy **tự động bung cửa sổ Settings hoặc cửa sổ Onboarding/Flyout** lên màn hình!

---

# PHẦN 8: CHIẾN LƯỢC THƯƠNG MẠI HÓA, ASO & TĂNG TRƯỞNG (MONETIZATION & GTM)

## 8.1. Ma trận Phân tách Tính năng Free vs. Pro (Freemium Value Matrix)
Triết lý thiết kế gói cước: **Bản Free phải đủ tốt để lấy đánh giá $5\star$ và vượt qua tính năng có sẵn của Windows, còn bản Pro giải quyết sự lười biếng và tự động hóa để người dùng vui vẻ rút hầu bao.**

| Nhóm Tính năng | Bản Miễn phí (Free Forever) | Bản Mở khóa Trọn đời (QAS Pro - $3.99 USD) |
| :--- | :---: | :---: |
| **System Tray Flyout chuẩn Fluent Design** | Có đầy đủ | Có đầy đủ + Tùy chỉnh Theme/Compact Mode |
| **Chỉnh âm lượng từng ứng dụng bằng chuột** | Có đầy đủ | Có đầy đủ + Lọc/Gộp tiến trình nâng cao |
| **Phím tắt đổi nhanh Loa / Mic mặc định** | Tối đa $2$ thiết bị | Không giới hạn thiết bị + Tạo Audio Profiles (Loa + Mic) |
| **Nút Mute Mic toàn cục (Global Mic Mute)** | Có | Có + **Mic Status Pill nổi trên màn hình** + Push-to-Talk |
| **Chỉnh Volume / Đổi cổng cho Cửa sổ đang mở (`Alt + Scroll`)** | Dùng thử $14$ ngày (hoặc giới hạn 1 phím tắt) | **Mở khóa toàn bộ + Gán phím tắt cố định cho App nền (Spotify/Discord)** |
| **Tự động chuyển đổi theo Ngữ cảnh (Auto-Switch Rules)** | Tối đa $1$ Rule cơ bản | **Không giới hạn Rules + Tự động giảm nhạc nền (Audio Ducking)** |
| **Chống cướp quyền âm thanh & Khóa Bluetooth Hands-Free** | Không | **Có đầy đủ** |

## 8.2. Tích hợp Thanh toán Nội bộ Microsoft Store (`Windows.Services.Store`)
* Sử dụng **Durable Add-on (In-App Purchase trọn đời)** với Product ID: `QAS_PRO_LIFETIME`.
* **Chính sách chia sẻ doanh thu của Microsoft Store:** Đối với các ứng dụng không phải game trên Microsoft Store, nếu sử dụng hệ thống thanh toán của Microsoft, nhà phát triển nhận **$85\%$ doanh thu ròng** (hoặc lên tới $100\%$ nếu sử dụng cổng thanh toán riêng như Stripe/LemonSqueezy, tuy nhiên dùng IAP gốc của MS Store giúp chuyển đổi mua hàng bằng 1 cú nhấp chuột cao hơn gấp $3$ lần).

## 8.3. Bài toán Kinh tế học Sản phẩm & Dự phóng Doanh thu (Unit Economics)
Giả sử định giá bản Pro là $P_{\text{pro}} = \$3.99\text{ USD}$ (hoặc $\$4.99\text{ USD}$ tại thị trường Mỹ/Châu Âu và định giá theo sức mua khu vực tại Châu Á/Mỹ Latinh).

Gọi:
* $I_m$: Số lượt tải tự nhiên (Organic Installs) mỗi tháng từ Microsoft Store + Winget.
* $r_{\text{active}} = 65\%$: Tỷ lệ người dùng giữ lại ứng dụng sau $7$ ngày (Retention Rate).
* $c_{\text{pro}} = 4.5\%$: Tỷ lệ chuyển đổi từ người dùng đang hoạt động sang mua bản Pro trọn đời.
* $s_{\text{net}} = 0.85$: Tỷ lệ doanh thu thực nhận sau phí cổng thanh toán MS Store ($15\%$).

Doanh thu thực nhận hàng tháng ($R_m$) được tính bằng công thức:

$$R_m = I_m \cdot r_{\text{active}} \cdot c_{\text{pro}} \cdot P_{\text{pro}} \cdot s_{\text{net}}$$

**Bảng dự phóng 3 kịch bản trong 12 tháng đầu tiên:**

| Kịch bản | Lượt tải/tháng ($I_m$) | Người dùng Active mới/tháng | Lượt mua Pro/tháng ($c_{\text{pro}} = 4.5\%$) | Doanh thu ròng/tháng ($R_m$) | Doanh thu ròng 1 năm ($\sum R_m$) |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Thận trọng (Conservative)** | $5,000$ | $3,250$ | $\approx 146$ | $\$495\text{ USD}$ | $\approx \$5,940\text{ USD}$ |
| **Cơ sở (Base Case)** | $18,000$ | $11,700$ | $\approx 526$ | $\$1,785\text{ USD}$ | $\approx \$21,420\text{ USD}$ |
| **Bùng nổ (Viral Hit)** | $50,000+$ | $32,500$ | $\approx 1,462$ | $\$4,960\text{ USD}$ | $\approx \$59,520\text{ USD}$ |

## 8.4. Chiến lược ASO (App Store Optimization) trên Microsoft Store
* **Tên ứng dụng chuẩn ASO:** `Quick Audio Switcher: Volume Mixer & Sound Hotkeys`
* **Subtitle / Short Description:** `Switch headphones & speakers instantly, control focused app volume with shortcuts, and automate audio routing.`
* **Bộ từ khóa (7 Keywords tối đa trên Partner Center):**
  1. `volume mixer`
  2. `audio switcher`
  3. `sound switch hotkey`
  4. `eartrumpet alternative`
  5. `per app volume control`
  6. `microphone mute shortcut`
  7. `headphone speaker switch`
* **Thiết kế bộ 5 Screenshots trên Store:**
  * *Ảnh 1 (Hero Shot):* Giao diện Flyout Mica tuyệt đẹp đặt trên nền hình nền Windows 11 Bloom, kèm dòng chữ lớn: **"The Modern Keyboard-First Audio Mixer for Windows 11"**.
  * *Ảnh 2 (Killer Feature):* Minh họa cảnh đang chơi game, bấm `Alt + Scroll` hiện thanh OSD nhỏ gọn: **"Adjust Focused Game/App Volume Without Alt+Tab"**.
  * *Ảnh 3 (Auto-Switch):* Sơ đồ trực quan: Mở Zoom/CS2 $\rightarrow$ Tự động chuyển sang Tai nghe & Mic rời.
  * *Ảnh 4 (Mic Guard):* Hình ảnh viên thuốc trạng thái Mic Mute và tính năng Global Push-to-Talk.
  * *Ảnh 5 (Performance):* Chụp bảng so sánh RAM chỉ $15\text{ MB}$, $0\%$ CPU Idle, $0\text{ ms}$ Audio Latency.

## 8.5. Chiến lược Go-To-Market (Marketing $0\text{ đồng}$)
1. **Reddit Launch Campaign:** Đăng bài giới thiệu dưới dạng video GIF $15\text{ giây}$ trực quan (quay cảnh đang chơi game bấm `Alt + Scroll` chỉnh tiếng và tự động đổi loa khi mở Discord) lên các Subreddit:
   * `r/Windows11` (Hơn $350,000$ thành viên cực kỳ chuộng các app chuẩn Fluent Design).
   * `r/pcmasterrace` & `r/software`.
   * Tặng $100$ mã Redeem Code mở khóa bản Pro miễn phí trong bài đăng để kích hoạt lượng đánh giá $5\star$ đầu tiên trên Microsoft Store (yếu tố quyết định thuật toán xếp hạng của MS Store).
2. **Đưa lên Winget (Windows Package Manager):** Tạo Pull Request đưa gói cài đặt lên kho lưu trữ `microsoft/winget-pkgs` (`winget install QuickAudioSwitcher`). Lập trình viên và Power Users rất thích cài qua Winget và sẵn sàng mua IAP mở khóa Pro.

---

# PHẦN 9: LỘ TRÌNH PHÁT TRIỂN 12 TUẦN & MA TRẬN KIỂM THỬ (ROADMAP & QA)

## 9.1. Lộ trình Phát triển Chi tiết theo 4 Giai đoạn (12 Tuần)

### Giai đoạn 1: Xây dựng Core Audio Engine & Prototype (Tuần 1 – Tuần 3)
* **Tuần 1:** Viết tầng COM Interop (`IMMDeviceEnumerator`, `IPolicyConfig`, `IAudioPolicyConfigFactory`). Kiểm thử đổi thiết bị mặc định và đổi thiết bị cho từng ứng dụng qua Console Test Runner.
* **Tuần 2:** Xây dựng `AudioSessionManager` lắng nghe sự kiện thêm/bớt ứng dụng phát âm thanh, gộp các tiến trình trùng lặp (Chrome/Edge) và thuật toán ánh xạ `GetForegroundWindow()` $\rightarrow$ `AudioSession`.
* **Tuần 3:** Xây dựng `GlobalInputManager` (`RegisterHotKey` + Low-Level Mouse Hook bất đồng bộ cho `Alt + Scroll`). Đo đạc độ trễ và rò rỉ bộ nhớ COM (`COM Reference Leak Testing`).

### Giai đoạn 2: Xây dựng Giao diện Fluent UI, Flyout & OSD (Tuần 4 – Tuần 6)
* **Tuần 4:** Dựng khung ứng dụng System Tray, tích hợp hiệu ứng nền Mica/Acrylic, xây dựng giao diện Flyout với thanh trượt mượt mà và Peak Meter $60\text{ FPS}$.
* **Tuần 5:** Xây dựng cửa sổ OSD Overlay (`WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`) và Mic Status Pill có thể kéo thả trên nhiều màn hình.
* **Tuần 6:** Xây dựng cửa sổ Settings hoàn chỉnh theo mô hình MVVM và cơ chế lưu trữ cấu hình `settings.json` an toàn.

### Giai đoạn 3: Tính năng Pro (Auto-Switch Rules, Bluetooth Guard) & MSIX (Tuần 7 – Tuần 9)
* **Tuần 7:** Xây dựng `AutoSwitchRuleEngine` bắt sự kiện mở/đóng tiến trình và trạng thái kích hoạt Mic kèm cơ chế chống nhảy loạn (Debounce).
* **Tuần 8:** Phát triển tính năng chống cướp quyền âm thanh (PS5 Controller/HDMI Guard) và khóa Bluetooth Hands-Free.
* **Tuần 9:** Tích hợp `Windows.Services.Store` cho In-App Purchase, cấu hình gói MSIX, tích hợp `StartupTask` và thiết lập GitHub Actions tự động đóng gói.

### Giai đoạn 4: Kiểm thử Thực chiến, Tối ưu Hiệu năng & Phát hành (Tuần 10 – Tuần 12)
* **Tuần 10:** Kiểm thử tương thích trên đa cấu hình phần cứng (USB DAC, Bluetooth, HDMI, Multi-Monitor DPI) và kiểm thử cùng các game có Anti-Cheat (Valorant, CS2, Apex Legends, Fortnite).
* **Tuần 11:** Tối ưu hóa bộ nhớ xuống $< 20\text{ MB}$, chuẩn bị tài sản truyền thông (Screenshots, Video Demo, ASO Text) và nộp duyệt lên Microsoft Partner Center.
* **Tuần 12:** Phát hành chính thức (Public Launch) trên Microsoft Store, Winget và triển khai chiến dịch Reddit/Product Hunt.

## 9.2. Ma trận Kiểm thử Chất lượng (QA Verification Matrix)

| Mã Test | Hạng mục kiểm thử | Kịch bản thao tác (Test Steps) | Kết quả kỳ vọng (Expected Result) |
| :--- | :--- | :--- | :--- |
| **QA-01** | **Rò rỉ bộ nhớ COM (24h Stress Test)** | Mở/đóng Flyout $500$ lần và bấm phím tắt đổi thiết bị $1,000$ lần liên tục bằng script tự động. | Dung lượng RAM không tăng quá $\pm 2\text{ MB}$ sau khi GC thu hồi; số lượng Handle không tăng bất thường. |
| **QA-02** | **Độ nhạy `Alt + Scroll` trong Game** | Mở CS2 ở chế độ Fullscreen Windowed, giữ `Alt` và lăn chuột lên/xuống nhanh. | Âm lượng riêng của `cs2.exe` tăng/giảm mượt mà; cửa sổ game không bị mất Focus; chuột trong game không bị khựng. |
| **QA-03** | **Định tuyến ứng dụng đa tiến trình** | Mở Google Chrome phát YouTube ở $3$ tab khác nhau, bấm phím tắt đổi cổng xuất cho Chrome. | Cả $3$ tiến trình Audio Worker của Chrome đều chuyển sang thiết bị mới ngay lập tức mà không cần tải lại trang. |
| **QA-04** | **Auto-Switch & Cooldown** | Mở `Zoom.exe` $\rightarrow$ bắt đầu cuộc gọi $\rightarrow$ tắt `Zoom.exe`. | Chuyển sang Profile "Họp Online" trong $< 200\text{ ms}$; sau khi đóng Zoom đúng $5\text{ giây}$, tự động trả về Loa ngoài. |
| **QA-05** | **Chứng nhận MSIX & Startup** | Cài đặt bản `.msixbundle`, bật/tắt "Start with Windows" trong Settings của QAS, kiểm tra trong Task Manager $\rightarrow$ Startup Apps. | Trạng thái đồng bộ chính xác với Windows Startup Apps; khởi động lại máy tính QAS tự chạy ngầm dưới System Tray. |

---

# PHẦN 10: PHỤ LỤC REVIEW — DANH SÁCH FIX & ĐỀ XUẤT FEATURE (v1.1 ADDENDUM)

> Phần này được thêm sau khi review tài liệu v1.0.0. Nội dung các Phần 1–9 ở trên được giữ nguyên; các mục dưới đây là điều chỉnh, cảnh báo và đề xuất bổ sung. Khi có mâu thuẫn giữa Phần 10 và các phần trước, **Phần 10 được ưu tiên**.

## 10.1. Đánh giá chung

Tài liệu có định vị rõ, kiến trúc phân tầng hợp lý, edge case thực tế (Bluetooth HFP, device hijacking, UIPI, anti-cheat) và checklist Store khá đầy đủ. Điểm trừ chính: một số cam kết kỹ thuật chưa thực tế, vài mâu thuẫn nội bộ, giả định kinh doanh lạc quan và phạm vi quá lớn cho 12 tuần.

## 10.2. FIX — Lỗi kỹ thuật và rủi ro cần sửa

| # | Mức độ | Vị trí | Vấn đề | Đề xuất sửa |
| :-: | :---: | :--- | :--- | :--- |
| F-01 | Cao | 3.1, 6.1 | Mục tiêu RAM < 20–25 MB không khả thi với .NET + WPF (thường idle khoảng 40–70 MB). Con số "WPF nhẹ hơn WinUI 3 khoảng 40%" chưa có số đo. | Đặt mục tiêu thực tế (≤ 50 MB) hoặc dùng C++/Win32 / Rust cho lõi. Tự benchmark trước khi ghi số vào tài liệu và trang Store. |
| F-02 | Cao | 3.3.2 | `IAudioPolicyConfigFactory` khác vtable/GUID giữa các bản Windows (Win10 1803–21H1 khác Win11 22H2+). Spec coi như một interface duy nhất. | Định nghĩa nhiều biến thể interface, chọn theo build number, có fallback an toàn khi gọi thất bại. Ghi rõ đây là API không công khai, có thể gãy sau mỗi bản cập nhật lớn; chạy test tự động trên Windows Insider. |
| F-03 | Cao | 3.5, 2.4 | Push-to-Talk mâu thuẫn với nguyên tắc "chỉ dùng `RegisterHotKey`": `RegisterHotKey` không báo sự kiện nhả phím (key-up). | PTT dùng `WH_KEYBOARD_LL` hoặc Raw Input. Cập nhật mục 3.5 và đánh giá lại rủi ro anti-cheat cho phần này. |
| F-04 | Cao | 3.2, 2.3 | `SetWinEventHook` chỉ bắt sự kiện cửa sổ, không phát hiện được tiến trình nền khởi chạy. | Chọn một trong: ETW Kernel-Process / WMI (cần quyền admin); dùng `IAudioSessionNotification` làm tín hiệu app bắt đầu phát tiếng; hoặc polling nhẹ 1–2 giây bằng snapshot tiến trình (chấp nhận nới nguyên tắc "không polling" cho riêng phần này). |
| F-05 | Trung bình | 2.3 | Phát hiện mic đang được dùng chỉ dựa vào audio session có thể bỏ sót. | Bổ sung đọc registry `CapabilityAccessManager\ConsentStore\microphone` (`LastUsedTimeStart/Stop`). |
| F-06 | Cao | 2.2, 3.5 | `Alt + Scroll`: nhấn rồi nhả `Alt` đơn lẻ kích hoạt menu bar ở nhiều app, gây mất focus. | Chèn phím giả (ví dụ `Ctrl` ảo) để huỷ menu activation, hoặc cho phép đổi modifier mặc định. |
| F-07 | Trung bình | 6.2 #1 | Bluetooth Hands-Free Guard bị mô tả quá mức. Đổi default capture chỉ giảm tình trạng chuyển HFP; app chủ động chọn mic của tai nghe vẫn kích hoạt HFP. | Ghi rõ là giảm thiểu (mitigation), không phải khoá tuyệt đối. Bổ sung hướng dẫn tắt dịch vụ Hands-Free Telephony cho thiết bị đó. |
| F-08 | Thấp | 6.2 #2 | Cam kết trả thiết bị về "trong 15 ms" là không thực tế (có thể nghe tiếng "tách"). | Đổi thành mục tiêu "< 100–200 ms", best-effort. |
| F-09 | Trung bình | 3.4, 5.2 | Công thức dải 60 dB (3.4) không khớp `logarithmicCurveExponent: 2.0` (5.2). Windows còn tự áp đường cong riêng lên `ISimpleAudioVolume`. | Chọn một mô hình thống nhất, đo thực tế trên nhiều thiết bị rồi mới chốt. |
| F-10 | Thấp | 3.3.1 | Tham số `bool` trong COM interop thiếu marshal chính xác. | Thêm `[MarshalAs(UnmanagedType.Bool)]` cho mọi tham số `bool` trong `IPolicyConfig`. |
| F-11 | Cao | 6.2 #3 vs 7.2 | Mâu thuẫn `uiAccess`: 6.2 gợi ý bật `uiAccess="true"`, 7.2 bắt buộc `uiAccess="false"`. | Xác minh khả năng dùng `uiAccess` với gói MSIX trên Store trước khi hứa. Nếu không được, ghi rõ giới hạn của `Alt + Scroll` với app chạy quyền admin. |
| F-12 | Cao | 8.5 | Tặng 100 mã Pro "để kích hoạt đánh giá 5★" vi phạm chính sách khuyến khích đánh giá của Store. | Đổi thành giveaway không ràng buộc review. |
| F-13 | Trung bình | 8.4 | Từ khoá `eartrumpet alternative` dùng tên thương hiệu khác, có nguy cơ bị gỡ vì metadata gây hiểu lầm. | Thay bằng từ khoá mô tả chức năng (`per app volume`, `audio output switcher`, ...). |
| F-14 | Trung bình | 8.5 | Winget: app đã lên Store thường tự có ở nguồn `msstore`. Bản GitHub/Winget riêng không dùng được Store IAP. | Nếu phát hành ngoài Store, thiết kế cơ chế license riêng (key/offline) hoặc chỉ phát hành miễn phí. |
| F-15 | Cao | Phần 7 | Thiếu Privacy Policy (Store yêu cầu, đặc biệt với app liên quan micro), kiểm tra trademark tên "Quick Audio Switcher", thuế và đăng ký tài khoản nhà phát triển. | Bổ sung vào checklist phát hành. Kiểm tra lại phí và yêu cầu đăng ký trên Partner Center. |
| F-16 | Cao | 8.3 | Giả định 18.000 lượt tải tự nhiên/tháng và chuyển đổi 4,5% quá lạc quan (đối thủ như EarTrumpet, SoundSwitch miễn phí; freemium thường 1–3%). | Hạ đầu vào, thêm kịch bản "bi quan" (500–1.500 lượt tải/tháng), tính giá theo vùng. |
| F-17 | Thấp | 8.3 | Doanh thu 1 năm = 12 × tháng là giả định phẳng. | Dùng đường cong tăng dần rồi suy giảm sau launch. |
| F-18 | Thấp | Toàn tài liệu | Ký hiệu LaTeX (`$19041+$`, `$\text{ms}$`, ...) hiển thị lỗi ngoài trình render. | Dùng văn bản thường cho đơn vị và số. |
| F-19 | Thấp | FR-2.1 | Có một từ tiếng Ba Tư lọt vào câu ("là یک ứng dụng đa tiến trình"). | Xoá, sửa thành "là một ứng dụng đa tiến trình". |
| F-20 | Trung bình | 3.3.3, 6.2 #4 | Overclaim: "độ chính xác 99,9%" của resolver và "an toàn 100% trước anti-cheat". Hook toàn cục vẫn có thể bị một số anti-cheat cấp kernel để ý. | Ghi "chưa phát hiện xung đột trong các game đã test" kèm danh sách game, phiên bản và ngày kiểm thử. |

## 10.3. FEAT — Tính năng đề xuất bổ sung

### 10.3.1. Ưu tiên cao (giá trị lớn, công sức vừa)

| # | Tính năng | Mô tả | Gợi ý gói |
| :-: | :--- | :--- | :---: |
| FT-01 | Ghi nhớ âm lượng/thiết bị theo từng app (Per-App Memory) | Lưu mức volume và thiết bị xuất cho từng app, tự áp lại khi app mở lại (mở rộng `PendingVolumeMap` ở 6.2 #5). | Free (cơ bản) / Pro |
| FT-02 | Audio Ducking thật sự | Tự giảm nhạc nền khi Discord/Zoom có tiếng, tự khôi phục khi hết tiếng (thay vì chỉ giảm cố định khi game mở). | Pro |
| FT-03 | Giới hạn âm lượng an toàn thính giác | Volume limiter tối đa theo thiết bị, chế độ ban đêm theo lịch. | Free |
| FT-04 | Tự động tắt mic khi khoá máy | Mute mic khi `Win + L`, tuỳ chọn bật lại khi mở khoá. | Free |
| FT-05 | CLI và URI scheme | Ví dụ `qas switch --profile gaming`, `qas mute --mic`; tích hợp Stream Deck, AutoHotkey, PowerToys. Mở rộng từ alias `qas.exe` đã có. | Free / Pro |

### 10.3.2. Ưu tiên trung bình

- Plugin/profile cho Stream Deck hoặc điều khiển MIDI/núm xoay phần cứng.
- Đổi nhanh định dạng/sample rate và bật/tắt Spatial Audio theo profile.
- Hiển thị pin tai nghe Bluetooth trong Flyout.
- Export/Import profile và rule để chia sẻ cộng đồng.
- Hotkey theo ngữ cảnh ứng dụng (cùng một phím, hành vi khác nhau tuỳ app đang focus).

### 10.3.3. Nền tảng chất lượng

- Crash log cục bộ và telemetry opt-in (đo tỷ lệ lỗi COM theo từng build Windows).
- Mock layer cho COM để viết unit test; CI chạy test trên nhiều build Windows.
- Chế độ an toàn: tự tắt các tính năng dùng API không công khai nếu phát hiện build Windows lạ.

## 10.4. Điều chỉnh phạm vi & lộ trình (thay thế khuyến nghị 12 tuần ở Phần 9)

12 tuần cho một người làm trọn audio engine, UI Fluent, rule engine, MSIX, IAP và marketing là rất căng. Đề xuất chia lại:

| Giai đoạn | Thời lượng | Phạm vi | Mục tiêu |
| :--- | :---: | :--- | :--- |
| **MVP (Free)** | 6–7 tuần | Flyout, đổi thiết bị mặc định bằng hotkey, per-app volume, `Alt + Scroll` cho app đang focus, OSD, mic mute toàn cục, lưu `settings.json`. | Phát hành miễn phí lên Store để lấy phản hồi và đánh giá thật. |
| **v1.1** | 3–4 tuần | Per-app routing, Audio Profiles, Auto-Switch Rules, bật Pro và IAP. | Kiểm chứng khả năng chuyển đổi trả phí. |
| **v1.2** | 3–4 tuần | Bluetooth/Hijack Guard, Push-to-Talk, Mic Pill, CLI/URI scheme. | Hoàn thiện tính năng nâng cao sau khi hook và anti-cheat đã được kiểm chứng. |

Lý do: phần khó và dễ vỡ nhất (per-app routing qua API không công khai, hook toàn cục, anti-cheat) được kiểm chứng sớm với người dùng thật trước khi gắn thanh toán.

## 10.5. Checklist việc cần làm trước khi bắt đầu code

- [ ] Quyết định runtime cuối cùng (.NET/WPF hay native) dựa trên benchmark RAM thật.
- [ ] Viết prototype `IAudioPolicyConfigFactory` trên ít nhất 3 build Windows (Win10 22H2, Win11 22H2, Win11 24H2).
- [ ] Xác minh `uiAccess` với MSIX/Store; chốt phương án cho app chạy quyền admin.
- [ ] Chốt phương án phát hiện tiến trình khởi chạy (F-04).
- [ ] Soạn Privacy Policy và kiểm tra trademark tên ứng dụng.
- [ ] Viết lại bảng dự phóng doanh thu với 3 kịch bản thận trọng hơn.
