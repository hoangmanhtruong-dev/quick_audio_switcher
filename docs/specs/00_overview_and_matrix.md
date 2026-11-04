# QUICK AUDIO SWITCHER (QAS) — TỔNG QUAN HỆ THỐNG & MA TRẬN TRUY VẾT
**Mã tài liệu:** SPEC-00  
**Phiên bản:** 1.1.0 (Enterprise Specification)  
**Nền tảng mục tiêu:** Windows 10 (Build 19041+) & Windows 11 (21H2, 22H2, 23H2, 24H2+)  
**Kênh phân phối chính:** Microsoft Store (MSIX) & Winget / GitHub Releases  
**Mô hình kinh doanh:** Freemium (Miễn phí vĩnh viễn các tính năng cốt lõi + In-App Purchase mở khóa trọn đời bản Pro)

---

## 1. Tổng quan & Định vị Sản phẩm

### 1.1. Tuyên bố Sứ mệnh (Mission & Vision)
**Quick Audio Switcher (QAS)** là **"Trình điều khiển và định tuyến âm thanh ưu tiên bàn phím & ngữ cảnh tự động (Keyboard-First & Context-Aware Audio Controller)"** chuẩn giao diện Fluent Design dành cho Windows 10/11.

QAS giải quyết sự cồng kềnh của giao diện Windows truyền thống bằng cách:
* Rút ngắn thời gian thao tác âm thanh từ **5–10 giây** (rời cửa sổ đang làm việc, dùng chuột mở flyout hệ thống, tìm ứng dụng, kéo thanh trượt) xuống còn **< 0.2 giây** thông qua phím tắt ngữ cảnh hoặc **0 giây** thông qua cơ chế tự động hóa theo tiến trình (Auto-Switch Rules).
* Hoạt động như một tiện ích khay hệ thống (System Tray utility) cực nhẹ, không cài đặt driver âm thanh ảo (Virtual Audio Cable), không gây trễ âm thanh (0 ms latency WASAPI).

### 1.2. Phân tích Vấn đề & Nỗi đau Thị trường

| # | Vấn đề của người dùng Windows 10/11 | Cách giải quyết của QAS |
| :-: | :--- | :--- |
| **P1** | **Gián đoạn luồng làm việc/chơi game:** Phải `Alt + Tab` hoặc mở Xbox Game Bar cồng kềnh để giảm âm lượng game/video khi Discord hoặc cuộc gọi có tiếng. | Phím tắt ngữ cảnh `Alt + Lăn chuột` hoặc `Ctrl + Alt + Mũi tên` chỉnh trực tiếp âm lượng ứng dụng đang mở trước mặt mà không mất tiêu điểm (Focus). |
| **P2** | **Độ trễ giao diện gốc:** Giao diện âm thanh Windows 11 (`Win + Ctrl + V`) mất 400–1200 ms để khởi tạo danh sách, thường xuyên bị đơ hoặc không phản hồi. | Flyout Pre-warmed bật lên trong < 50 ms với danh sách thiết bị và thanh trượt trực quan. |
| **P3** | **Thiếu định tuyến nhanh cho cửa sổ đang xem:** Windows không có phím tắt nào để đẩy âm thanh của một cửa sổ sang thiết bị khác (ví dụ: đẩy YouTube sang Loa ngoài, giữ Game ở Tai nghe). | Phím tắt Per-App Routing Cycle (`Ctrl + Alt + S`) đẩy ngay luồng âm thanh sang thiết bị âm thanh tiếp theo. |
| **P4** | **Thao tác lặp đi lặp lại hàng ngày:** Mỗi lần vào họp Zoom/Teams hoặc mở game phải tự chọn lại Loa/Tai nghe/Mic, sau đó lại đổi ngược lại khi kết thúc. | Rule Engine tự động nhận diện tiến trình hoặc sự kiện Mic active để đổi Profile âm thanh và tự động hoàn trả khi đóng ứng dụng. |
| **P5** | **Bất an về Microphone:** Không biết chắc chắn Mic đang bật hay tắt khi làm việc từ xa; thiếu phím tắt Push-to-Talk toàn cục hoạt động xuyên suốt mọi ứng dụng. | Phím tắt Global Mic Mute trực tiếp ở tầng driver, viên thuốc trạng thái Mic Pill nổi trên màn hình và chế độ Push-to-Talk toàn hệ thống. |

### 1.3. Ma trận Phân tích Đối thủ Cạnh tranh (Competitive Analysis)

| Tiêu chí | Windows 11 Native (`Win+Ctrl+V`) | EarTrumpet (MS Store) | SoundSwitch (GitHub) | SteelSeries Sonar / Voicemeeter | **Quick Audio Switcher (QAS)** |
| :--- | :---: | :---: | :---: | :---: | :---: |
| **Phân phối trên Microsoft Store** | Tích hợp sẵn | Có | Không | Không | **Có (Đóng gói MSIX chuẩn)** |
| **Giao diện Fluent Win 11 (Mica/Acrylic)** | Có | Không (Chuẩn Win 10 cũ) | Không (WinForms cổ điển) | Nặng nề, cồng kềnh | **Có (WPF + DWM Backdrop)** |
| **Đổi Loa/Mic bằng Hotkey** | Không | Hạn chế | Có | Phức tạp | **Có (Hỗ trợ Profiles Combo)** |
| **Chỉnh Volume App đang mở bằng Hotkey** | Không | Không | Không | Không | **CÓ (Killer Feature)** |
| **Đổi thiết bị cho riêng App đang mở bằng Hotkey** | Không | Phải kéo chuột | Rối rắm | Cần Virtual Cable | **CÓ (Per-App Routing Hotkey)** |
| **Tự động chuyển đổi theo Ngữ cảnh (Rules)** | Không | Không | Không có quy tắc sâu | Không | **CÓ (Auto-Switch Rules Engine)** |
| **Độ trễ âm thanh (Audio Latency)** | 0 ms | 0 ms | 0 ms | 15–50 ms (Virtual Driver) | **0 ms (Can thiệp WASAPI trực tiếp)** |
| **Mức tiêu thụ RAM khi nhàn rỗi (Idle)** | Hệ thống | 35–50 MB | 20–30 MB | 150–400 MB | **≤ 35–50 MB (.NET 8/9 Native)** |

---

## 2. Thuật ngữ & Khái niệm Chuyên ngành (Glossary)

* **WASAPI (Windows Audio Session API):** API cấp thấp của Windows dùng để quản lý luồng âm thanh, các phiên âm thanh (Audio Sessions) của ứng dụng và điều khiển âm lượng phần cứng.
* **IMMDevice / IMMDeviceEnumerator:** COM Interfaces chuẩn của Windows Core Audio để liệt kê và giám sát trạng thái cắm/rút của các thiết bị âm thanh phần cứng (Render/Playback và Capture/Recording).
* **IPolicyConfig / CPolicyConfigClient:** COM Interface nội bộ (Undocumented) của Windows dùng để thay đổi thiết bị âm thanh mặc định của hệ thống theo từng vai trò (`eConsole`, `eMultimedia`, `eCommunications`).
* **IAudioPolicyConfigFactory:** WinRT Activation Factory nội bộ của Windows dùng để cấu hình định tuyến âm thanh từng ứng dụng (Per-App Audio Routing) sang một thiết bị phát cụ thể mà không cần khởi động lại ứng dụng.
* **UIPI (User Interface Privilege Isolation):** Cơ chế bảo mật của Windows ngăn chặn các tiến trình có mức đặc quyền thấp hơn (Standard User) gửi thông điệp hoặc bắt thông điệp cửa sổ từ tiến trình có mức đặc quyền cao hơn (Administrator/Elevated).
* **DWM (Desktop Window Manager):** Hệ thống dựng hình cửa sổ của Windows chịu trách nhiệm về các hiệu ứng vật liệu Acrylic, Mica, bo góc tròn và đổ bóng phần cứng.
* **MSIX / Desktop Bridge:** Chuẩn đóng gói ứng dụng desktop của Microsoft, cho phép ứng dụng Win32/WPF chạy trong môi trường container hóa nhẹ, quản lý tự động cập nhật và phân phối qua Microsoft Store với quyền `runFullTrust`.

---

## 3. Ma trận Truy vết Sửa đổi Kỹ thuật v1.1 (Fixes & Enhancements Traceability Matrix)

Bảng đối chiếu toàn diện 20 điểm rủi ro kỹ thuật (**F-01 đến F-20**) và 5 tính năng bổ sung (**FT-01 đến FT-05**) từ quá trình phản biện v1.1, chỉ rõ vị trí tài liệu đặc tả xử lý:

| Mã | Mức độ | Tóm tắt Vấn đề / Khuyến nghị v1.1 | Tài liệu Đặc tả & Mục Xử lý | Tóm tắt Giải pháp Triển khai |
| :-: | :---: | :--- | :--- | :--- |
| **F-01** | Cao | Mục tiêu RAM < 20 MB không khả thi với WPF; thiếu số đo thực tế. | `SPEC-02` (Mục 1.2, 5.1) | Đặt mục tiêu RAM thực tế: Idle Working Set ≤ 35–50 MB. Tối ưu thu hồi tài nguyên UI và virtualization. |
| **F-02** | Cao | `IAudioPolicyConfigFactory` khác biệt vtable/GUID giữa các bản Windows (1803 vs 21H1 vs 22H2+). | `SPEC-02` (Mục 2.2) | Định nghĩa đa interface C# theo từng thế hệ Windows Build; cơ chế tự dò phiên bản tại runtime và fallback an toàn. |
| **F-03** | Cao | Push-to-Talk (PTT) không thể dùng `RegisterHotKey` vì không bắt được sự kiện Key-Up. | `SPEC-02` (Mục 3.2, 3.3) | Chuyển PTT sang dùng Raw Input API hoặc Low-Level Keyboard Hook (`WH_KEYBOARD_LL`) bắt cả Down và Up. |
| **F-04** | Cao | `SetWinEventHook` không bắt được tiến trình chạy nền không có cửa sổ. | `SPEC-02` (Mục 4.1) | Kết hợp sự kiện `IAudioSessionNotification` với cơ chế snapshot tiến trình chu kỳ nhẹ (1–2 giây) cho Auto-Switch. |
| **F-05** | Vừa | Phát hiện Mic in-use qua WASAPI session có thể bỏ sót ứng dụng UWP. | `SPEC-02` (Mục 4.2) | Bổ sung cơ chế đọc Registry `CapabilityAccessManager\ConsentStore\microphone` kiểm tra thời gian sử dụng thực tế. |
| **F-06** | Cao | `Alt + Scroll` nhả phím Alt làm kích hoạt thanh Menu bar của ứng dụng. | `SPEC-02` (Mục 3.2) | Gửi phím ảo triệt tiêu (Dummy Virtual Key / Key Event Suppression) hoặc hỗ trợ đổi modifier mặc định. |
| **F-07** | Vừa | "Bluetooth Hands-Free Guard" không thể khóa tuyệt đối nếu app tự chọn mic tai nghe. | `SPEC-01` (Mục 3.3)<br>`SPEC-06` (Mục 2.1) | Chuẩn hóa lại định nghĩa thành "Giảm thiểu (Mitigation)"; bổ sung hướng dẫn người dùng tắt Hands-Free Telephony. |
| **F-08** | Thấp | Cam kết trả thiết bị trong 15 ms không thực tế với driver Bluetooth/USB. | `SPEC-06` (Mục 2.2) | Điều chỉnh cam kết kỹ thuật sang best-effort mục tiêu < 100–200 ms, tránh tiếng lách tách phần cứng. |
| **F-09** | Vừa | Mâu thuẫn giữa công thức dải 60 dB và hệ số logarit bậc 2.0. | `SPEC-02` (Mục 5.2) | Thống nhất mô hình chuyển đổi âm lượng chuẩn hóa logarit thực tế phù hợp với cách Windows scale âm lượng. |
| **F-10** | Thấp | Tham số `bool` trong COM Interop thiếu chỉ định Marshal chính xác. | `SPEC-02` (Mục 2.1) | Bổ sung thuộc tính `[MarshalAs(UnmanagedType.Bool)]` cho toàn bộ tham số boolean trong `IPolicyConfig`. |
| **F-11** | Cao | Mâu thuẫn giữa khuyến nghị `uiAccess="true"` và yêu cầu Store `uiAccess="false"`. | `SPEC-05` (Mục 1.2)<br>`SPEC-06` (Mục 2.3) | Tuân thủ tuyệt đối `uiAccess="false"` để nộp Store. Ghi rõ giới hạn chức năng `Alt+Scroll` đối với app quyền Admin. |
| **F-12** | Cao | Tặng mã Pro đổi đánh giá 5 sao vi phạm chính sách Microsoft Store. | `SPEC-05` (Mục 4.2) | Chuyển đổi thành chiến dịch cộng đồng (Community Giveaway) minh bạch, không ràng buộc điều kiện review. |
| **F-13** | Vừa | Dùng từ khóa `eartrumpet alternative` vi phạm bản quyền thương hiệu trên Store. | `SPEC-05` (Mục 4.1) | Loại bỏ tên đối thủ, thay bằng các cụm từ khóa mô tả chức năng chuẩn ASO (`per app volume`, `audio switcher`...). |
| **F-14** | Vừa | Gói tải ngoài qua Winget/GitHub không truy cập được Microsoft Store IAP. | `SPEC-05` (Mục 3.2) | Định hình bản phân phối ngoài Store là bản Free Feature-complete hoặc tích hợp license key offline riêng biệt. |
| **F-15** | Cao | Thiếu Privacy Policy cho ứng dụng giám sát micro; thiếu kiểm tra trademark. | `SPEC-05` (Mục 2.1, 2.2) | Soạn thảo đầy đủ văn bản Privacy Policy chuyên biệt cho Micro/Audio và checklist đăng ký bản quyền tên app. |
| **F-16** | Cao | Dự phóng doanh thu và lượt tải ban đầu quá lạc quan. | `SPEC-05` (Mục 3.3) | Điều chỉnh bảng dự phóng tài chính với kịch bản thận trọng (Conservative: 1.000–3.000 lượt tải, conversion 1.5–2.5%). |
| **F-17** | Thấp | Giả định doanh thu cả năm phẳng theo từng tháng. | `SPEC-05` (Mục 3.3) | Áp dụng mô hình đường cong doanh thu thực tế (Tăng trưởng sau ra mắt, bình ổn sau 6 tháng). |
| **F-18** | Thấp | Ký hiệu LaTeX vỡ định dạng khi xem văn bản thường. | Toàn bộ Specs | Loại bỏ các khối LaTeX toán học phức tạp trong văn xuôi, chuyển sang định dạng text và ký hiệu thông dụng. |
| **F-19** | Thấp | Lọt từ tiếng Ba Tư "یک" trong tài liệu v1.0. | `SPEC-01` (Mục 2.1) | Đã làm sạch và chuẩn hóa lại toàn bộ câu chữ tiếng Việt chuyên ngành. |
| **F-20** | Vừa | Tuyên bố quá mức "độ chính xác 99.9%" và "100% an toàn anti-cheat". | `SPEC-02` (Mục 2.3)<br>`SPEC-06` (Mục 2.4) | Bỏ overclaim; công bố danh sách game đã kiểm thử tương thích thực tế và ngày kiểm thử chi tiết. |

---

## 4. Ma trận Tính năng Mới Đề xuất (FT-01 đến FT-05)

| Mã | Tên tính năng | Tóm tắt Chức năng | Phân loại Gói | Pha Triển khai |
| :-: | :--- | :--- | :---: | :---: |
| **FT-01** | **Ghi nhớ âm lượng/thiết bị từng ứng dụng (Per-App Memory)** | Tự động ghi nhớ mức volume và thiết bị đã gán cho từng tiến trình, tự áp lại khi ứng dụng khởi chạy lại sau này. | Miễn phí (Cơ bản) / Pro | **Pha 2 (v1.1)** |
| **FT-02** | **Audio Ducking thời gian thực (Real-time Ducking)** | Tự động hạ âm lượng các ứng dụng giải trí/nhạc khi phát hiện Discord, Zoom hoặc Teams bắt đầu có tín hiệu âm thanh đàm thoại. | Pro | **Pha 2 (v1.1)** |
| **FT-03** | **Giới hạn Âm lượng An toàn (Safe Hearing Guard)** | Khóa mức âm lượng tối đa theo từng thiết bị (đặc biệt là tai nghe in-ear) để bảo vệ thính giác và tự giảm âm lượng theo lịch ban đêm. | Miễn phí | ~~Pha 3~~ → **Ngoài phạm vi v1.1 — Lên kế hoạch v1.2+** |
| **FT-04** | **Tự động tắt Mic khi Khóa máy (Auto Mute on Lock)** | Tự động kích hoạt Global Mic Mute ngay khi người dùng bấm `Win + L` hoặc máy tính chuyển sang màn hình Lock screen. | Miễn phí | **Pha 3 (v1.2)** |
| **FT-05** | **Giao diện Dòng lệnh & URI Scheme (CLI & URI)** | Hỗ trợ lệnh qua terminal `qas.exe switch --profile gaming` hoặc URI `qas://mute/toggle` để tích hợp Stream Deck, AutoHotkey, PowerToys Run. | Miễn phí / Pro | **Pha 3 (v1.2)** |

---

## 5. Danh mục Tài liệu Kế tiếp trong Bộ Đặc tả

* **`01_prd_functional_specs.md`**: Chi tiết yêu cầu chức năng (FR-1 đến FR-5), Use cases, User Personas và logic nghiệp vụ.
* **`02_architecture_core_engine.md`**: Thiết kế kỹ thuật chi tiết, COM Interop Code, Input Hooks, Process Resolver và Performance Budget.
* **`03_ui_ux_design_specs.md`**: Thiết kế giao diện Fluent, DWM Window Attributes, Hệ thống OSD Overlay, Floating Mic Pill và Wireframes.
* **`04_data_schema_and_config.md`**: Mô tả JSON Schema v1.0, cơ chế lưu trữ an toàn chống hỏng file và cấu trúc dữ liệu.
* **`05_store_and_deployment.md`**: Hướng dẫn đóng gói MSIX, manifest, chứng nhận Store, chính sách bảo mật, ASO và monetization.
* **`06_roadmap_and_qa_matrix.md`**: Lộ trình 3 pha chi tiết, xử lý 10 edge cases hóc búa nhất và ma trận kiểm thử chất lượng (QA).
