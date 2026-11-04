# QUICK AUDIO SWITCHER (QAS) — ĐẶC TẢ YÊU CẦU SẢN PHẨM (PRD)
**Mã tài liệu:** SPEC-01  
**Phiên bản:** 1.1.0  
**Trạng thái:** Sẵn sàng phát triển (Ready for Implementation)

---

## 1. Chân dung Người dùng & Kịch bản Sử dụng (User Personas & Use Cases)

### 1.1. Bảng Chân dung Người dùng Mục tiêu

| Nhóm người dùng | Thiết bị & Ứng dụng thường dùng | Điểm ức chế lớn nhất (Key Pain Points) | Tính năng QAS giải quyết (Key Hooks) |
| :--- | :--- | :--- | :--- |
| **1. Game thủ & Streamer** (*Hardcore / Competitive*) | Tai nghe Gaming USB/DAC, Mic rời XLR/USB, Loa để bàn; Chơi CS2, Valorant, Apex, dùng Discord, Spotify, OBS. | Tiếng game ở sảnh chờ quá to át tiếng đàm thoại; `Alt + Tab` ra ngoài chỉnh nhạc dễ làm văng game hoặc tụt khung hình (FPS). | • `Alt + Lăn chuột` chỉnh âm lượng cửa sổ game đang active.<br>• Tự động đổi sang Tai nghe & Mic rời khi mở game.<br>• OSD nổi không cướp tiêu điểm màn hình. |
| **2. Nhân sự Làm việc Từ xa & Dev** (*Remote / Hybrid Workers*) | Tai nghe Bluetooth (AirPods, Sony WH-1000XM), Loa tích hợp màn hình, Webcam Mic; Họp Google Meet, Zoom, MS Teams. | Quên chuyển đổi thiết bị khi vào cuộc gọi; không biết chắc chắn Mic đang tắt hay mở khi rời khỏi bàn; tai nghe Bluetooth bị rè do nhảy chế độ Hands-Free. | • Tự động kích hoạt Profile "Họp Online" khi có phần mềm mở mic.<br>• Viên thuốc trạng thái Mic Pill nổi trên màn hình.<br>• Phím tắt Mute Mic toàn cục hoạt động mọi nơi. |
| **3. Power Users & Đa màn hình** (*Multi-Monitor Setups*) | 2–3 màn hình, Loa TV/Soundbar, Loa bàn, Tai nghe có dây; vừa làm việc vừa xem YouTube, Netflix, nghe podcast. | Muốn tách riêng âm thanh trình duyệt ra Loa ngoài/TV, còn âm thanh thông báo hệ thống và cuộc gọi giữ trong Tai nghe. | • Phím tắt đẩy riêng ứng dụng đang xem sang thiết bị khác (`Ctrl + Alt + S`).<br>• Gán phím tắt cứng chỉnh âm lượng riêng cho Spotify/Discord chạy ngầm. |

---

## 2. Đặc tả Chi tiết 5 Module Chức năng Cốt lõi (Functional Requirements)

### 2.1. Module 1: System Tray Flyout (Bảng Điều Khiển Trung Tâm)

* **FR-1.1 (Khởi chạy tức thì - Pre-warmed Flyout):**
  * Khi người dùng nhấp chuột trái vào biểu tượng QAS trên Khay hệ thống (System Tray) hoặc nhấn phím tắt mở Flyout (mặc định: `Win + Alt + V`), cửa sổ Flyout phải xuất hiện trong vòng **< 50 ms**.
  * Cửa sổ tự động canh chỉnh tọa độ hiển thị ngay phía trên biểu tượng Taskbar tương ứng, có tính toán chính xác thanh Taskbar đặt ở cạnh đáy, đỉnh, hoặc hai bên, tương thích đa màn hình và tỉ lệ DPI scaling.
* **FR-1.2 (Chuyển đổi Thiết bị Xuất/Nhập 1 Chạm):**
  * Hiển thị trực quan danh sách các thiết bị **Output** (Loa, Tai nghe, HDMI/DisplayPort Audio) và **Input** (Microphone) đang kết nối và còn hoạt động (`DEVICE_STATE_ACTIVE`).
  * **Ẩn thiết bị không dùng:** Cho phép người dùng nhấp chuột phải vào thiết bị $\rightarrow$ chọn *Hide Device* để dọn dẹp các cổng âm thanh rác (ví dụ: cổng loa ảo của màn hình rời không tích hợp loa).
  * **Tùy biến biệt danh & icon:** Cho phép đặt tên gợi nhớ (Custom Alias, ví dụ: "Tai nghe Gaming HyperX" thay vì "Realtek High Definition Audio") và chọn biểu tượng minh họa (Loa bàn, Tai nghe chụp, Tai nghe in-ear, Mic thu âm).
* **FR-1.3 (Per-App Volume Mixer Thông minh):**
  * Liệt kê toàn bộ các ứng dụng hiện đang có phiên âm thanh hoạt động (Active Audio Sessions).
  * **Gộp tiến trình thông minh (Process Aggregation):** Tự động gộp các tiến trình con của cùng một ứng dụng (ví dụ: nhiều tiến trình con của Google Chrome, Microsoft Edge, hoặc WebView2) thành một thanh trượt điều khiển duy nhất.
  * **Đo cường độ âm thanh thời gian thực (Real-time Peak Meter):** Hiển thị thanh đo biên độ âm thanh mượt mà (60 FPS) ngay bên dưới thanh trượt của từng ứng dụng, giúp người dùng nhận biết tức thì ứng dụng nào đang gây ồn.
  * **Định tuyến nhanh tại chỗ:** Tích hợp menu thả xuống (Routing Dropdown) cho từng dòng ứng dụng để đổi thiết bị xuất của ứng dụng đó ngay trong Flyout.
* **FR-1.4 (Thao tác Nhanh trên Biểu tượng Khay Hệ thống):**
  * **Lăn chuột trên Icon Tray:** Tăng/giảm âm lượng Master của hệ thống theo bước nhảy cấu hình (mặc định: ± 2%).
  * **Nhấp chuột giữa (Middle Click) vào Icon Tray:** Bật/Tắt tiếng nhanh (Toggle Mute) cho Loa Master hoặc Microphone (tùy cấu hình).
  * **Nhấp đúp chuột trái (Double Click) vào Icon Tray:** Chuyển đổi luân phiên nhanh giữa 2 thiết bị âm thanh yêu thích (Quick Favorite Toggle).

---

### 2.2. Module 2: Điều khiển Cửa sổ Đang Mở & Phím tắt Ngữ cảnh (Focused App Control)

* **FR-2.1 (Chỉnh âm lượng ứng dụng đang mở - Foreground Volume Control):**
  * Khi người dùng giữ phím bổ trợ (mặc định: `Alt`) kết hợp **lăn con lăn chuột**, hoặc bấm tổ hợp phím `Ctrl + Alt + Mũi tên Lên/Xuống`:
    * Hệ thống lập tức xác định cửa sổ đang có tiêu điểm phía trước (`GetForegroundWindow()`).
    * Ánh xạ chính xác `HWND` sang `ProcessId` $\rightarrow$ tìm Audio Session tương ứng và tăng/giảm âm lượng của riêng ứng dụng đó.
  * **Cơ chế Fallback đa tiến trình:** Đối với các ứng dụng có tiến trình giao diện tách biệt với tiến trình phát âm thanh (như Chrome, Edge, Discord, Spotify), hệ thống tự động duyệt cây tiến trình cha-con hoặc so khớp theo đường dẫn tệp thực thi (`ExecutablePath`) để áp dụng cho đúng phiên âm thanh.
  * **Triệt tiêu kích hoạt Menu Bar (Fix F-06):** Hệ thống phải phát tín hiệu phím ảo để ngăn Windows kích hoạt menu bar khi người dùng nhả phím `Alt` đơn lẻ sau khi lăn chuột.
* **FR-2.2 (Mute nhanh ứng dụng đang mở):**
  * Phím tắt (mặc định: `Ctrl + Alt + M`) tắt/bật tiếng tức thì cho ứng dụng đang chiếm tiêu điểm trên màn hình.
* **FR-2.3 (Đổi thiết bị xuất cho riêng ứng dụng đang mở):**
  * Phím tắt (mặc định: `Ctrl + Alt + S`) chuyển luồng âm thanh của ứng dụng đang mở sang thiết bị tiếp theo trong danh sách yêu thích (Per-App Endpoint Cycling) mà không cần mở cài đặt Windows.
* **FR-2.4 (Gán phím tắt cố định cho ứng dụng chạy ngầm - Pinned App Hotkeys):**
  * Cho phép người dùng gán các tổ hợp phím riêng biệt cho một ứng dụng cụ thể. Ví dụ: `Ctrl + NumPad +` / `Ctrl + NumPad -` luôn điều khiển âm lượng của Spotify dù người dùng đang ở bất kỳ màn hình nào.

---

### 2.3. Module 3: Hồ sơ Âm thanh (Audio Profiles) & Tự Động Hóa (Auto-Switch Rules)

* **FR-3.1 (Audio Profiles):**
  * Cho phép đóng gói cấu hình âm thanh hoàn chỉnh thành một Profile, gồm:
    * `Default Playback Device` (Loa/Tai nghe mặc định).
    * `Default Communication Playback Device` (Thiết bị đàm thoại ra).
    * `Default Recording Device` (Microphone thu vào).
    * `Default Volume Levels` (Mức âm lượng đầu ra và độ nhạy Mic mặc định khi kích hoạt Profile).
  * Ví dụ các profile dựng sẵn:
    * **Profile "Gaming":** Tai nghe HyperX (Output: 85%) + Mic Elgato Wave (Input: 90%).
    * **Profile "Meeting":** Tai nghe Sony WH-1000XM5 + Mic Webcam (Input Mute: OFF).
    * **Profile "Relax / Speakers":** Loa ngoài Edifier (Output: 40%) + Khóa Mic hoàn toàn (Muted).
* **FR-3.2 (Quy tắc tự động chuyển đổi theo Ngữ cảnh - Auto-Switch Engine):**
  * Hỗ trợ cấu hình quy tắc theo cấu trúc: `IF [Trigger] THEN [Apply Profile / Action] ELSE [Revert / Cooldown]`.
  * **Bộ kích hoạt (Triggers):**
    * *Process Trigger:* Khi một tiến trình trong danh sách bắt đầu chạy (ví dụ: `cs2.exe`, `valorant-win64-shipping.exe`, `Zoom.exe`).
    * *Mic In-Use Trigger:* Khi bất kỳ ứng dụng nào bắt đầu yêu cầu luồng thu âm từ micro.
    * *Hardware Trigger:* Khi cắm hoặc rút một thiết bị cụ thể qua cổng USB hoặc Bluetooth.
  * **Hàng đợi chống nhảy loạn (Debounce & Cooldown Queue):** Khi tiến trình kích hoạt đóng lại, hệ thống đếm ngược một khoảng thời gian chờ cấu hình được (mặc định: 5 giây) trước khi hoàn trả lại Profile cũ. Nếu ứng dụng khởi động lại trong thời gian này, quá trình hoàn trả sẽ bị hủy để tránh chớp giật thiết bị âm thanh.

---

### 2.4. Module 4: Kiểm soát Microphone Toàn cục (Global Mic Guard)

* **FR-4.1 (Global Mic Mute Hotkey):**
  * Phím tắt toàn cục (mặc định: `Alt + M` hoặc phím `Pause/Break`) khóa trực tiếp ở mức phần cứng/driver của thiết bị thu âm mặc định (`IAudioEndpointVolume::SetMute`).
  * Hoạt động xuyên suốt mọi ứng dụng (kể cả game toàn màn hình và cuộc họp trình duyệt).
* **FR-4.2 (Chế độ Push-to-Talk Toàn hệ thống - Global PTT):**
  * Hỗ trợ Push-to-Talk ở mức hệ điều hành: Microphone luôn ở trạng thái Muted, chỉ tạm thời Unmute khi người dùng nhấn giữ một phím tắt được chỉ định (bắt chính xác cả sự kiện phím nhấn xuống và phím nhả ra qua Raw Input / Low-Level Keyboard Hook, Fix F-03).
* **FR-4.3 (Viên thuốc Trạng thái Mic Pill & Âm thanh Phản hồi):**
  * Hiển thị một widget nhỏ gọn hình viên thuốc (Mic Status Pill) ghim trên màn hình:
    * Màu đỏ khi Mic đang bị khóa (Muted - An toàn).
    * Màu xanh khi Mic đang mở và hiển thị tên tiến trình đang sử dụng Mic.
  * Hỗ trợ kéo thả tự do, nhớ vị trí theo từng màn hình và cho phép bấm xuyên qua (Click-through) khi không tương tác.
  * Phát âm báo âm thanh không gian cực ngắn (< 150 ms) khi bật/tắt mic để người dùng nhận biết ngay cả khi đang tập trung nhìn nơi khác.

---

### 2.5. Module 5: Hệ thống Hiển thị Nổi trên Màn hình (Fluent OSD Overlay)

* **FR-5.1 (Hiển thị Ngữ cảnh Trực quan):**
  * Khi người dùng thay đổi âm lượng ứng dụng hoặc đổi thiết bị bằng phím tắt, một thanh OSD chuẩn Fluent Design (bo góc 12px, nền hiệu ứng Acrylic mờ) xuất hiện mượt mà trong 1.5 giây.
  * Hiển thị đầy đủ: Icon ứng dụng/thiết bị + Tên đối tượng + Giá trị phần trăm âm lượng + Thanh tiến trình.
* **FR-5.2 (Thân thiện với Trò chơi Toàn màn hình):**
  * Cửa sổ OSD được tạo với các thuộc tính không cướp tiêu điểm (`WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT`), đảm bảo các game đang chạy chế độ Fullscreen Exclusive không bị văng ra desktop hoặc mất tiêu điểm chuột.
  * Tùy chọn tự động ẩn OSD và chỉ phát âm thanh thông báo nhẹ khi đang chơi game.

---

## 3. Đặc tả 5 Tính năng Mở rộng Bổ sung (FT-01 đến FT-05)

### 3.1. FT-01: Ghi nhớ Âm lượng & Định tuyến Từng Ứng dụng (Per-App Memory)
* **Mô tả:** Hệ thống tự động lưu trữ mức âm lượng tùy chỉnh và thiết bị xuất cuối cùng của từng tệp thực thi vào bộ nhớ đệm (`settings.json`).
* **Hành vi:** Khi ứng dụng đó được bật lại ở các phiên làm việc tiếp theo, ngay khi phiên âm thanh đầu tiên được khởi tạo (`OnSessionCreated`), QAS sẽ tự động khôi phục đúng mức âm lượng và định tuyến thiết bị đã lưu mà người dùng không cần chỉnh lại.

### 3.2. FT-02: Giảm Nhạc Nền Thông Minh (Real-time Audio Ducking)
* **Mô tả:** Khác với việc giảm âm lượng cố định khi mở game, Real-time Ducking liên tục giám sát trạng thái phát tiếng của các ứng dụng đàm thoại (Discord, Teams, Zoom).
* **Hành vi:** Khi có người nói trong cuộc họp/kênh Discord, hệ thống tự động giảm âm lượng các ứng dụng giải trí (Spotify, YouTube) xuống mức cấu hình (ví dụ: 15–20%). Khi cuộc hội thoại im lặng trong 2 giây, âm lượng giải trí tự động tăng dần (Fade-in) về mức ban đầu.

### 3.3. FT-03: Giới hạn Âm lượng An toàn Thính giác (Safe Hearing Guard)
* **Mô tả:** Cho phép đặt mức âm lượng tối đa an toàn (ví dụ: tối đa 75%) riêng cho từng thiết bị tai nghe để bảo vệ tai người dùng trước các vụ nổ âm thanh bất ngờ.
* **Lịch ban đêm (Night Mode):** Tự động hạ ngưỡng âm lượng tối đa sau 23:00 hàng ngày.

### 3.4. FT-04: Tự động Tắt Mic khi Khóa Màn hình (Auto Mute on Lock)
* **Mô tả:** Lắng nghe sự kiện khóa phiên làm việc của Windows (`SessionSwitchEvent - SessionLock` hoặc tổ hợp `Win + L`).
* **Hành vi:** Ngay lập tức kích hoạt Global Mic Mute để đảm bảo an toàn riêng tư khi người dùng rời máy tính; tùy chọn tự động mở khóa lại Mic khi người dùng đăng nhập lại thành công.

### 3.5. FT-05: Giao diện Dòng lệnh & URI Scheme (CLI & URI Integration)
* **Mô tả:** Cung cấp lệnh thực thi nhanh qua alias `qas.exe` và URI scheme `qas://`:
  * `qas.exe switch --profile "Gaming"`
  * `qas.exe mute --mic toggle`
  * `qas.exe volume --app "Spotify.exe" --step +5`
* **Ứng dụng:** Cho phép người dùng liên kết với các thiết bị phần cứng bên ngoài (Elgato Stream Deck, Loupedeck), các script AutoHotkey, hoặc tìm kiếm kích hoạt từ PowerToys Run.

---

## 4. Ma trận Phân tách Tính năng Bản Miễn phí vs. Bản Pro (Freemium Value Matrix)

| Nhóm Tính Năng | Bản Miễn Phí (Free Forever) | Bản Pro Mở Khóa Trọn Đời ($3.99 USD) |
| :--- | :---: | :---: |
| **System Tray Flyout Fluent UI** | Đầy đủ giao diện Mica/Acrylic | Đầy đủ + Chế độ hiển thị thu gọn (Compact Mode) |
| **Chỉnh Volume từng App bằng chuột** | Đầy đủ | Đầy đủ + Gộp tiến trình nâng cao |
| **Phím tắt đổi thiết bị Mặc định** | Tối đa 2 thiết bị yêu thích | Không giới hạn thiết bị + Audio Profiles (Loa + Mic) |
| **Phím tắt Global Mic Mute** | Có đầy đủ | Có + **Viên thuốc Mic Status Pill** + Push-to-Talk |
| **Chỉnh Volume App đang mở (`Alt+Scroll`)** | Dùng thử 14 ngày hoặc giới hạn 1 modifier | **Mở khóa vĩnh viễn + Phím tắt gán cố định cho Spotify/Discord** |
| **Tự động hóa Ngữ cảnh (Auto-Switch)** | Tối đa 1 Rule cơ bản | **Không giới hạn Rules + Real-time Ducking (FT-02)** |
| **Chống Cướp Quyền Âm Thanh (Device Hijack Guard)** | Không hỗ trợ | **Hỗ trợ đầy đủ (Chặn cướp Loa/Mic khi cắm tay cầm PS5/Xbox)** |
| **Giảm thiểu lỗi Bluetooth HFP Hands-Free** | Không hỗ trợ | **Tự động điều phối giữ chất lượng âm thanh stereo** |
| **Tự động lưu Volume theo App (FT-01)** | Nhớ 2 ứng dụng | **Không giới hạn ứng dụng** |
| **Hỗ trợ CLI & URI Scheme (FT-05)** | Cơ bản (Mute/Unmute) | **Đầy đủ mọi tham số (Switch Profile, Per-app volume)** |
