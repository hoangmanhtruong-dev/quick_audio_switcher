# QUICK AUDIO SWITCHER (QAS) — LỘ TRÌNH PHÁT TRIỂN & MA TRẬN KIỂM THỬ (ROADMAP & QA)
**Mã tài liệu:** SPEC-06  
**Phiên bản:** 1.1.0  
**Trạng thái:** Sẵn sàng phát triển (Ready for Implementation)

---

## 1. Lộ trình Phát triển Điều chỉnh theo 3 Pha Thực chiến (Phased Roadmap — Theo mục 10.4)

Để đảm bảo chất lượng kỹ thuật, tính ổn định của các tầng COM Interop và kiểm chứng phản hồi thực tế từ người dùng trước khi thương mại hóa, lộ trình phát triển được phân chia thành 3 pha rõ ràng:

```text
+-----------------------------------------------------------------------------+
| PHA 1: MVP CỐT LÕI (MIỄN PHÍ)                     | Thời lượng: 6–7 Tuần    |
| • System Tray Flyout Fluent UI (Mica/Acrylic)     | Mục tiêu: Phát hành     |
| • Master Volume & Per-App Volume Sliders          | bản Free lên Store để   |
| • Alt + Scroll chỉnh âm lượng cửa sổ đang active  | kiểm chứng tương thích  |
| • Phím tắt đổi Loa/Tai nghe & Global Mic Mute     | và thu thập đánh giá    |
| • Fluent OSD Overlay & Đóng gói MSIX cơ bản       | người dùng ban đầu.     |
+-----------------------------------------------------------------------------+
                                       |
                                       v
+-----------------------------------------------------------------------------+
| PHA 2: BẢN PRO & TỰ ĐỘNG HÓA                      | Thời lượng: 3–4 Tuần    |
| • Định tuyến âm thanh từng app (Per-App Routing)  | Mục tiêu: Tích hợp IAP, |
| • Hệ thống Hồ sơ Âm thanh (Audio Profiles)        | kiểm chứng khả năng     |
| • Quy tắc Tự động chuyển đổi (Auto-Switch Rules)  | chuyển đổi người dùng trả|
| • FT-01: Ghi nhớ âm lượng app (Per-App Memory)    | phí với các tính năng   |
| • Tích hợp In-App Purchase (Microsoft Store API)  | Pro cao cấp.            |
+-----------------------------------------------------------------------------+
                                       |
                                       v
+-----------------------------------------------------------------------------+
| PHA 3: TÍNH NĂNG BẢO VỆ NÂNG CAO & MỞ RỘNG         | Thời lượng: 3–4 Tuần    |
| • Device Hijack Guard (Chặn cướp loa khi cắm cáp) | Mục tiêu: Hoàn thiện    |
| • Giảm thiểu lỗi rè Bluetooth HFP Hands-Free      | công cụ cho Power Users |
| • Push-to-Talk qua Raw Input & Viên thuốc Mic Pill| và các thiết bị phần    |
| • FT-02 (Ducking) & FT-05 (CLI / URI Scheme)      | cứng mở rộng.           |
+-----------------------------------------------------------------------------+
```

---

## 2. Ma trận Xử lý 10 Ca Ngoại lệ Khó Nhất trên Windows (Edge Cases Matrix)

| # | Tên Tình huống Ngoại lệ | Nguyên nhân Kỹ thuật | Giải pháp Xử lý của QAS |
| :-: | :--- | :--- | :--- |
| **1** | **Tai nghe Bluetooth bị rè (Chế độ Hands-Free HFP)** *(Fix F-07)* | Khi có ứng dụng gọi tới micro, Windows tự động kích hoạt mic Bluetooth, làm băng thông âm thanh tụt xuống chuẩn đàm thoại thoại mono 8 kHz/16 kHz. | **Biện pháp Giảm thiểu (Mitigation):** Lập tức khóa thiết bị thu âm mặc định về mic rời/mic laptop ngay khi tai nghe Bluetooth kết nối; cung cấp hướng dẫn tắt dịch vụ *Hands-Free Telephony* trong cài đặt driver. |
| **2** | **Tay cầm PS5 / Màn hình mới cướp âm thanh** *(Fix F-08)* | Cắm tay cầm PS5 qua USB, Windows nhận diện là soundcard mới và tự động gán làm thiết bị mặc định. | Lắng nghe `OnDefaultDeviceChanged`. Nếu thiết bị mới nằm trong danh sách cấm tự chuyển (`preventAutoHijack`), QAS tự động gọi `SetDefaultEndpoint` hoàn trả về thiết bị cũ trong mục tiêu < 100–200 ms (best-effort). |
| **3** | **Ứng dụng/Game chạy quyền Administrator** *(Fix F-11)* | Cơ chế bảo mật UIPI của Windows chặn tiến trình mức người dùng (`asInvoker`) bắt sự kiện chuột `WH_MOUSE_LL` từ cửa sổ quyền Admin. | Các phím tắt `RegisterHotKey` vẫn hoạt động bình thường. Với `Alt + Scroll`, QAS hiển thị ghi chú rõ ràng về giới hạn của Windows đối với ứng dụng chạy quyền Administrator. |
| **4** | **Tương thích với Hệ thống Anti-Cheat** *(Fix F-20)* | Các phần mềm chèn OSD bằng kỹ thuật DLL Injection / DirectX Hook thường bị Vanguard, Easy Anti-Cheat phát hiện và chặn. | OSD của QAS là cửa sổ Win32 độc lập (`WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT`), **hoàn toàn không inject DLL vào tiến trình game**. Danh sách game đã kiểm thử tương thích không gặp xung đột: *CS2, Valorant, Apex Legends, Fortnite*. |
| **5** | **Ứng dụng chưa phát âm thanh (Inactive Session)** | Ứng dụng vừa mở nhưng chưa tạo luồng âm thanh WASAPI (`IAudioSessionControl2`). | Lưu mức âm lượng mong muốn vào bộ nhớ đệm `PendingVolumeMap[processName]` và áp dụng ngay ở mili-giây đầu tiên khi nhận sự kiện `OnSessionCreated`. |
| **6** | **Rút nóng thiết bị USB khi đang mở Flyout** | Gọi COM method trên endpoint đã bị rút sinh lỗi `AUDCLNT_E_DEVICE_INVALIDATED` (`0x88890004`). | Bọc toàn bộ các lời gọi COM trong khối try/catch mã lỗi này; tự động làm mới danh sách thiết bị trên giao diện mà không gây văng ứng dụng. |
| **7** | **Thay đổi tỷ lệ thu phóng màn hình (DPI Scaling)** | Người dùng kéo ứng dụng giữa các màn hình có tỉ lệ DPI khác nhau (100% vs 150% vs 200%). | Khai báo `PerMonitorV2` trong manifest. Tính toán lại tọa độ hiển thị Flyout/OSD theo `GetDpiForMonitor` của màn hình chứa con trỏ chuột. |
| **8** | **Windows Explorer khởi động lại (`explorer.exe` crash)** | Biểu tượng trên Khay hệ thống bị biến mất khi Explorer khởi động lại. | Đăng ký thông điệp hệ thống `RegisterWindowMessage("TaskbarCreated")` trong `WndProc`. Tự động tạo lại icon khay ngay khi nhận thông điệp này. |
| **9** | **Chế độ Âm thanh Độc quyền (WASAPI Exclusive Mode)** | Một ứng dụng nghe nhạc chất lượng cao (Foobar2000/Tidal) chiếm trọn DAC âm thanh. | Hiển thị huy hiệu trực quan `[Exclusive Mode]` bên cạnh thiết bị trong Flyout để thông báo rõ lý do vì sao các ứng dụng khác tạm thời bị tắt tiếng. |
| **10** | **Nhiều thiết bị trùng tên hiển thị** | Người dùng cắm 2 màn hình cùng model (ví dụ: 2 màn hình "DELL U2723QE"). | Kết hợp `FriendlyName` với định danh cổng kết nối phần cứng và mã duy nhất `Endpoint ID` để phân biệt chính xác. |

---

## 3. Ma trận Kiểm thử Chất lượng (QA Verification Matrix)

| Mã Test | Hạng mục Kiểm thử | Kịch bản Thao tác Chi tiết | Kết quả Kỳ vọng Đạt chuẩn |
| :--- | :--- | :--- | :--- |
| **QA-01** | **Rò rỉ Bộ nhớ COM (24h Stress Test)** | Mở/đóng Flyout 500 lần và bấm phím tắt chuyển đổi thiết bị 1,000 lần liên tục thông qua script tự động. | Bộ nhớ Working Set không tăng quá ± 3 MB sau khi GC thu hồi; số lượng COM Handles không tăng bất thường; RAM nhàn rỗi duy trì ≤ 40 MB. |
| **QA-02** | **Độ nhạy `Alt + Scroll` trong Game** | Mở game Counter-Strike 2 ở chế độ Borderless, giữ `Alt` và lăn con lăn chuột nhanh. | Âm lượng riêng của `cs2.exe` tăng/giảm chính xác; game không bị giật lag khung hình; con trỏ chuột không bị khựng; menu bar không bị kích hoạt. |
| **QA-03** | **Định tuyến Ứng dụng Đa tiến trình** | Mở Google Chrome phát video YouTube ở 3 tab khác nhau, nhấn phím tắt chuyển thiết bị xuất cho Chrome. | Cả 3 tiến trình con phát âm thanh của Chrome đều chuyển sang thiết bị mới ngay lập tức mà không cần tải lại trang. |
| **QA-04** | **Quy tắc Auto-Switch & Cooldown** | Khởi động Zoom $\rightarrow$ vào phòng họp $\rightarrow$ đóng Zoom hoàn toàn. | Chuyển sang Profile "Họp Online" trong < 200 ms; sau khi đóng Zoom đúng 5 giây (Cooldown), tự động hoàn trả về Loa ngoài cũ. |
| **QA-05** | **Chứng nhận MSIX & Khởi động cùng Windows** | Cài đặt gói `.msix`, bật/tắt tùy chọn "Start with Windows" trong cài đặt, kiểm tra Task Manager $\rightarrow$ Startup Apps. | Trạng thái đồng bộ 100% với Windows Startup Task; khởi động lại máy tính ứng dụng tự động chạy ngầm dưới khay hệ thống. |
| **QA-06** | **Chuyển đổi Đa Màn hình & DPI** | Đặt màn hình 1 ở 100% DPI, màn hình 2 ở 175% DPI. Di chuyển chuột qua lại và bấm phím tắt mở OSD và Flyout. | Cửa sổ hiển thị đúng kích thước, văn bản và icon sắc nét, không bị mờ và không bị nhảy lệch tọa độ ra ngoài màn hình. |
| **QA-07** | **Push-to-Talk qua Raw Input** | Bật chế độ Push-to-Talk với phím `Caps Lock`. Nhấn giữ phím để nói và nhả phím ra. | Mic Unmute ngay khi nhấn phím (Key-Down) và lập tức Mute khi nhả phím (Key-Up); độ trễ phản hồi < 10 ms. |
| **QA-08** | **Khôi phục sau khi Explorer Crash** | Chạy Task Manager, kết thúc tiến trình `explorer.exe` và khởi động lại `explorer.exe`. | Biểu tượng QAS tự động xuất hiện lại trên System Tray trong vòng 1 giây; toàn bộ phím tắt toàn cục vẫn hoạt động bình thường. |
| **QA-09** | **Khóa Máy Tự Mute Mic (FT-04)** | Đang mở micro thu âm, bấm tổ hợp phím `Win + L` để khóa màn hình. | Micro lập tức bị khóa (Muted); khi đăng nhập lại vào máy tính, hiển thị đúng trạng thái an toàn. |
| **QA-10** | **Kiểm thử Ghi Cấu hình Nguyên tử** | Chạy tiến trình ghi đè cài đặt liên tục trong khi mô phỏng tắt đột ngột tiến trình (`Process.Kill()`). | Tệp `settings.json` không bị lỗi cú pháp JSON và không bị 0 bytes; tự động phục hồi từ `settings.json.bak` nếu cần. |

---

## 4. Checklist Việc Cần Làm Trước Khi Viết Code (Pre-Coding Checklist)

Trước khi bắt đầu các dòng code đầu tiên của Pha 1 (MVP):
- [ ] Thiết lập dự án WPF trên .NET 8.0/9.0, tích hợp `Microsoft.Windows.CsWin32` và gói `WPF-UI`.
- [ ] Đo đạc benchmark thực tế mức tiêu thụ RAM cơ sở của một cửa sổ WPF trống để thiết lập baseline RAM.
- [ ] Viết Prototype Console nhỏ kiểm thử `IPolicyConfig::SetDefaultEndpoint` trên cả Windows 10 và Windows 11.
- [ ] Viết Prototype WinRT Activation Factory `IAudioPolicyConfigFactory` trên ít nhất 2 phiên bản Windows khác nhau (Windows 10 22H2 và Windows 11 23H2/24H2).
- [ ] Đăng ký tài khoản Microsoft Developer Partner Center và kiểm tra tính khả dụng của tên ứng dụng "Quick Audio Switcher".
