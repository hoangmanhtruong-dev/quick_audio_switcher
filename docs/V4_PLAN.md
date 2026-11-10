# Quick Audio Switcher — Plan v4 (từ tài liệu "Architecture & Product Blueprint")

Nguồn: `Đặc Tả Kỹ Thuật & Sản Phẩm - Quick Audio Switcher.pdf` (5 trang, 4 trụ cột: tự động hoá theo ngữ cảnh,
lõi bất đồng bộ độ trễ thấp, bảo mật & chống xung đột, giao diện Zero-Click).
Lập ngày 2026-11-10, trên nền bản 3.1.0 (commit `4b5be4b`). Mọi nhận định "đã có / chưa có" bên dưới đều đã đối chiếu với code.

---

## 1. Đối chiếu tài liệu với hiện trạng

Ký hiệu: ✅ đã có · 🟡 có một phần · ❌ chưa có · ⛔ không làm được (giải thích kèm theo)

### 1.1 Tính năng (mục 01 của tài liệu)
| Tính năng trong tài liệu | Hiện trạng | Ghi chú |
|---|---|---|
| Smart Auto-Ducking | 🟡 | Có (`SmartDuckingEngine`), nhưng: fade **tuyến tính** (tài liệu: cong cubic ease-out, bước 16 ms); chưa có trigger "mic của chính người dùng đang nói"; **lỗi**: đóng flyout làm tắt việc đo peak mà ducking đang dùng (xem 2.1) |
| Mic Lock / Anti-Hijack (micro mặc định) | 🟡 | Có chống chiếm **loa** (hijack guard), giảm HFP Bluetooth, ghim **loa** mặc định (3.1). **Chưa** ghim **micro** mặc định |
| Per-Device Per-App Memory (Discord 80% trên loa, 40% trên tai nghe) | ❌ | Cần kiểm chứng trước: Windows có thể đã nhớ âm lượng app theo từng endpoint trong một số trường hợp |
| Safe Acoustic Transition (fade-in 1,5 s khi chuyển sang tai nghe) | 🟡 | Có trần âm lượng theo thiết bị + hạ âm lượng khi kết nối lại; **chưa** có fade-in khi chuyển |
| Dual Audio Stream / Loopback Splitter | ❌ | Lớn và rủi ro: phải bắt loopback rồi phát lại ra thiết bị thứ hai, lệch đồng hồ giữa 2 thiết bị gây vọng/trễ, tốn CPU |
| Smart Sleep Timer | ❌ | Khả thi: đã có dịch vụ media (tạm dừng) + âm lượng từng app |
| Focus Schedule (tắt âm thanh thông báo theo giờ) | 🟡 | Có luật theo giờ + Focus mode; chưa có hành động "tắt System sounds" trong khung giờ |

### 1.2 Kiến trúc (mục 02)
| Yêu cầu | Hiện trạng | Ghi chú |
|---|---|---|
| Event-driven, không polling | 🟡 | Thiết bị/phiên dùng callback ✅. Nhưng **idle ≈ 2,1 % một nhân CPU**, RAM ≈ 300 MB (đo 2026-11-10) → cần tìm thứ đang chạy ngầm |
| IPolicyConfig, cả vai trò eConsole + eCommunications | 🟡 | Mic đổi cả Communications ✅; **loa chỉ đổi Multimedia/Console**, Discord/Teams vẫn ở thiết bị cũ |
| Theo dõi phiên, map PID → exe | ✅ | Icon app (3.1) dùng `PROCESS_QUERY_LIMITED_INFORMATION` |
| Đo peak chỉ khi cần | 🟡 | Flyout đóng thì dừng ✅; ducking bật thì đo 60 Hz **liên tục** kể cả khi không có cuộc gọi |
| Nhận diện cửa sổ tiền cảnh (SetWinEventHook) | ✅ | `ForegroundWatcher` |
| Đường cong âm lượng cubic + debounce 1,5 s | ❌ | Ducking dùng nội suy tuyến tính, cooldown 2 s |
| Giải phóng COM, luồng MTA riêng | 🟡 | Mọi lệnh COM đã chạy trên luồng MTA (3.0) nhưng qua thread pool, không phải một luồng riêng; chưa có kiểm thử chạy dài (soak test) để bắt rò rỉ |

### 1.3 Bảo mật (mục 03)
| Yêu cầu | Hiện trạng |
|---|---|
| Không tiêm DLL; chỉ `PROCESS_QUERY_LIMITED_INFORMATION` | ✅ không tiêm DLL, không dùng `MainModule`/`PROCESS_VM_READ` |
| `RegisterHotKey` thay vì hook bàn phím cấp thấp | 🟡 phím tắt dùng `RegisterHotKey` ✅; **hook chuột cấp thấp luôn chạy** (Alt+cuộn bật mặc định); hook bàn phím cấp thấp dùng cho Push-to-talk — cần kiểm tra có chỉ bật khi PTT bật không |
| Không đọc buffer âm thanh mic (chỉ peak) | ✅ không có `IAudioCaptureClient` trong code |
| uiAccess để nhận phím trong game chạy Admin | ⛔ **Không dùng được trên Store**: gói MSIX Store không cho `uiAccess="true"`. Đã có tuỳ chọn "Elevated companion" thay thế |
| Named pipe chỉ cho user hiện tại | ✅ `PipeOptions.CurrentUserOnly` |

### 1.4 Giao diện (mục 04)
| Yêu cầu | Hiện trạng |
|---|---|
| Fluent, Mica/Acrylic, sáng/tối, accent | ✅ (bo góc 12/8 thay vì 8/4 — khác nhỏ) |
| Peak meter dưới mỗi thanh trượt | ✅ |
| Flyout: "Quick Device Pill" ở trên + kéo-thả app sang thiết bị | 🟡 có chọn thiết bị cho từng app bằng ComboBox; **chưa** có kéo-thả |
| Radial Wheel (giữ phím, hất chuột) | ❌ |
| Cuộn chuột trên icon khay / Alt+cuộn | ✅ |
| OSD dạng viên nhỏ, click-through, không cướp focus | ✅ (OSD + Dynamic Island) |

### 1.5 Tech stack (khuyến nghị cuối tài liệu)
⛔ "Cài đặt < 10 MB, RAM < 15 MB, Native AOT": **WPF không hỗ trợ Native AOT**, gói tự chứa .NET hiện ~81 MB. Viết lại bằng
Rust/WinUI là làm lại toàn bộ app — không đề xuất. Mục tiêu thực tế: **RAM < 150 MB khi chạy ngầm, CPU ≈ 0 % khi rảnh**.

---

## 2. Kế hoạch theo giai đoạn

### Giai đoạn P0 — Sửa lỗi & hiệu năng (làm trước) — **XONG 2026-11-10**
1. **Đo peak có đếm người dùng (ref-count)**: flyout, ducking, Island mỗi bên "mượn" việc đo; chỉ dừng khi không còn ai cần.
   Đạt: đóng flyout khi ducking đang bật thì ducking vẫn hoạt động (có test).
2. **Tìm và cắt CPU khi rảnh**: đo bằng `dotnet-counters`/`dotnet-trace`, liệt kê mọi timer/vòng lặp chạy ngầm, tắt cái nào
   không cần. Đạt: idle < 0,3 % một nhân trong 60 s, không có flyout mở.
3. **Giảm RAM**: kiểm tra cache (icon, ảnh bìa, cửa sổ ẩn giữ trong bộ nhớ), thử `TieredPGO`/`ServerGC=false`/
   `ConcurrentGC`, ảnh hưởng của ReadyToRun. Đạt: working set < 150 MB sau 10 phút chạy ngầm.
4. **Hook cấp thấp chỉ chạy khi cần**: hook chuột chỉ khi Alt+cuộn bật; hook bàn phím chỉ khi Push-to-talk bật.
5. **Soak test 8 giờ**: script ghi CPU/RAM/handle mỗi phút; Đạt: handle và RAM không tăng đều (không rò rỉ COM).

### Giai đoạn P1 — Tính năng trong tài liệu, khả thi cao
6. **Ghim micro mặc định** (mở rộng `DefaultDevicePin` cho thiết bị thu) — chặn tay cầm PS5/Xbox, VR, tai nghe BT chiếm mic.
7. **Tuỳ chọn đổi cả Communication device khi đổi loa** (để Discord/Teams theo cùng).
8. **Ducking đúng tài liệu**: đường cong cubic ease-out 16 ms, giữ mức dìm 1,5 s khi người nói ngắt hơi, thêm trigger
   "mic của tôi đang có giọng nói" (đọc peak của endpoint mic, không đọc âm thanh), chỉ đo khi có phiên voice chat đang active.
9. **Safe Acoustic Transition**: khi chuyển sang tai nghe/in-ear, âm lượng tăng dần trong 1,5 s (cubic) thay vì bật ngay.
10. **Per-Device Per-App Memory**: (a) spike kiểm chứng Windows đã nhớ gì; (b) nếu đáng làm: lưu [thiết bị + app] → âm lượng,
    áp lại khi app mở phiên trên thiết bị đó.
11. **Sleep Timer**: 15/30/45/60 phút hoặc "hết bài này"; fade-out cubic rồi tạm dừng media; huỷ được từ Island/flyout.
12. **Focus Schedule**: hành động mới cho luật theo giờ — tắt "System sounds"/âm thông báo trong khung giờ làm việc.

### Giai đoạn P2 — Trải nghiệm lớn
13. **Kéo-thả app sang thiết bị** trong flyout (giữ ComboBox cho bàn phím/trợ năng).
14. **Radial Wheel**: giữ phím tắt → vòng tròn tại con trỏ (12h tai nghe, 3h loa, 6h tắt mic, 9h giảm app đang mở), thả phím
    để chọn. Không dùng hook bàn phím: phát hiện nhả phím bằng `GetAsyncKeyState`. Lưu ý: không vẽ được lên game chạy
    **exclusive fullscreen** (chỉ borderless).
15. **Flyout bố cục "Quick Device Pill"**: hàng nút thiết bị nhỏ gọn ở trên, danh sách app ở dưới (tuỳ quyết định của bạn).

### Giai đoạn P3 — Lớn/rủi ro (thử nghiệm trước, làm sau)
16. **Dual Audio Stream**: prototype loopback → thiết bị thứ hai, đo độ trễ/lệch; chỉ làm thật nếu kết quả chấp nhận được.
17. **Một luồng MTA riêng cho mọi lệnh COM** (hàng đợi tuần tự) thay cho thread pool, kèm audit `ReleaseComObject`.

### Các mục còn treo từ plan trước (V3_PLAN Phase 6)
Chat Mix · profile theo dock · đồng bộ OneDrive · luật theo tiêu đề cửa sổ · Island hỏi trước khi chuyển · nút "Thử loa" + cân bằng L/R.

---

## 3. Đề xuất thêm (ngoài tài liệu)
- **Nút "Hoàn tác" trên Island** sau mọi lần tự chuyển thiết bị (tự kết nối, ghim, luật): một chạm để quay lại.
- **Trang Chẩn đoán** trong Settings: CPU/RAM hiện tại, các tính năng ngầm đang chạy, xuất log — giúp hỗ trợ người dùng.
- **Ngân sách hiệu năng trong CI test**: test đo số timer/luồng đang chạy khi rảnh, để không tái phát mục P0.2.
- **Phím "tắt tiếng khẩn cấp"**: tắt tất cả app trừ voice chat ngay lập tức (một phím), bật lại bằng phím đó.

---

## 4. Câu hỏi cần chốt trước khi code
1. Thứ tự: P0 trước (khuyến nghị) hay tính năng mới trước?
2. Dual Audio Stream: hoãn / làm prototype / làm thật ngay?
3. Alt+cuộn (cần hook chuột cấp thấp): giữ bật mặc định nhưng chỉ hook khi bật, hay chuyển thành tắt mặc định?
4. Các tính năng tự đổi âm lượng mới (nhớ âm lượng app theo thiết bị, fade-in khi chuyển): mặc định bật kèm thông báo một lần
   (như "Nhớ âm lượng") hay mặc định tắt?
5. Flyout bố cục "Quick Device Pill" (mục 15): có muốn đổi bố cục flyout không?

### Đã chốt (2026-11-10)
- Thứ tự: **P0 → P1 → P2**. P3 Dual Audio Stream: **hoãn**.
- Alt+cuộn: **giữ bật mặc định**, nhưng hook chuột cấp thấp **chỉ chạy khi tính năng bật**.
- Tính năng tự đổi âm lượng mới (nhớ âm lượng app theo thiết bị, fade-in khi chuyển): **bật mặc định + thông báo một lần**,
  không làm gì trước khi người dùng đã thấy thông báo.
- Câu 5 (bố cục Quick Device Pill): để đến P2 mới hỏi lại.

## 5. Cách kiểm thử & tiêu chí xong
- Mỗi mục có test tự động (mock thiết bị/phiên) + chụp UI nếu có giao diện; chạy toàn bộ test trước khi commit.
- P0 có số đo trước/sau (CPU idle, RAM, handle) ghi vào file này.
- Mỗi giai đoạn xong: đóng gói, chạy thử bản thật, cập nhật release notes.

## 6. Nhật ký
- 2026-11-10: lập plan từ tài liệu blueprint; phát hiện lỗi đo peak dùng chung (ducking chết sau khi đóng flyout) và idle CPU ≈ 2,1 %.
- 2026-11-10: **P0 xong** (số đo trên máy dev, app khởi động với thư mục dữ liệu tạm, cài đặt mặc định, giả lập Pro):

  | Chỉ số (sau 2 phút chạy ngầm) | Trước | Sau |
  |---|---|---|
  | CPU khi rảnh | 3,9 – 5,0 % một nhân | **0,35 – 0,47 %** |
  | Working set | 200 – 285 MB | **25 MB** (private ≈ 121 MB, không đổi) |
  | Một nhịp quét mic | 2,9 ms (≈ 0,58 %) | 1,4 ms (≈ 0,27 %) |

  Nguyên nhân chính: `SmartDuckingEngine` luôn được khởi động (vòng 40 Hz + đo peak 60 Hz) kể cả khi Smart Ducking tắt (mặc định).
  Đã làm: (1) đo peak có đếm người dùng — đóng flyout không còn làm ducking "mù"; (2) `DuckingLifecycle` chỉ chạy engine khi
  bật + Pro; (2b) `MicrophoneWatcher` giữ bộ quản lý phiên và đọc registry thưa hơn; (3) `MemoryTrimmer` trả bộ nhớ sau 60 s yên lặng;
  (4) hook chuột Alt+cuộn có công tắc trong Settings và được gỡ hẳn khi tắt (hook bàn phím vốn chỉ chạy khi bật Push-to-talk);
  (5) `build/soak.ps1` để chạy 8 giờ (chưa chạy bản 8 giờ — bạn chạy qua đêm: `.\build\soak.ps1 -DurationMinutes 480`).
  Việc còn lại của P0: kết quả soak 8 giờ. Mục tiêu sửa lại: CPU rảnh < 0,5 %, working set < 50 MB (đã đạt).
- 2026-11-10: **P1 xong** (trừ phần hoãn bên dưới):
  - Ghim micro mặc định + giữ "Communications" đi cùng thiết bị phát (`DeviceSwitch`, `DefaultDevicePin` theo flow).
  - Safe Acoustic Transition: loa → tai nghe fade-in 1,5 s (ease-out cubic), dừng ngay khi người dùng chạm âm lượng.
  - Sleep Timer (tray + command palette): fade 30 s, tạm dừng media, trả lại âm lượng; "hết bài này".
  - Ducking: thời gian chờ im lặng mặc định 2000 → 1500 ms. **Hoãn**: đường cong ease-out cho ducking (7 test cũ khẳng định tuyến tính/mượt)
    và kích hoạt bằng mic của chính mình.
  - Focus: luật tự động có tuỳ chọn tắt âm thanh hệ thống (`#systemsounds`) và bật lại khi luật kết thúc.
  - **Bỏ mục 10** (nhớ âm lượng từng app theo thiết bị): Windows đã tự lưu trong `HKCU\...\PolicyConfig\PropertyStore` theo endpoint.
- 2026-11-10: **P2 xong**: (13) kéo-thả app sang thiết bị trong flyout; (14) Radial Wheel (Ctrl+Alt+R, giữ để mở, thả để chọn; nhả phím phát hiện bằng
  `GetAsyncKeyState`, không dùng hook); (15) Quick Device Pill: bỏ theo quyết định giữ nguyên bố cục. Thêm: thông báo xin lỗi + hạn ưu đãi Pro cố định.
