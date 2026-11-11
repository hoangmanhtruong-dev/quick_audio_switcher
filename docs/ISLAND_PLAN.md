# Kế hoạch Dynamic Island theo đặc tả "Đảo thiết bị" (v3.2)

Nguồn: đặc tả người dùng gửi ngày 2026-11-11 (4 trạng thái Nghỉ / Xem nhanh / Thông báo / Bảng đầy đủ, mục tiêu "đổi loa sang tai nghe ≤ 2 lần bấm").

## 1. So đặc tả với code hiện tại
Island hiện có (3.1.0, `Views/DynamicIslandWindow`) là bản **nhạc + sự kiện**: Compact (bài đang phát / chấm mic), Event (âm lượng, thiết bị, mic, profile), Media (hover: bìa, trước/phát/sau, thanh tua).
Đặc tả mới là bản **thiết bị + âm lượng** và nói rõ "không làm điều khiển nhạc, pin Bluetooth".

| Mục đặc tả | Hiện trạng | Việc cần làm |
|---|---|---|
| Nghỉ 140×32: icon thiết bị + vạch âm lượng + chấm đỏ khi mic tắt | Compact 240×36 hiện bài hát/chấm cam mic | Thiết kế lại trạng thái Nghỉ; icon theo loại thiết bị (đã có `DeviceKinds`, icon tuỳ chỉnh) |
| Xem nhanh 360×56 (rê 150 ms vào, 400 ms ra): tên, thanh âm lượng kéo được, tắt loa, tắt mic, đổi nhanh | Hover chỉ mở thẻ nhạc | **Mới** |
| Thông báo 320×48, 2,5 s, chỉ giữ cái mới nhất, không chen vào Xem nhanh/Bảng | Event có sẵn nhưng chưa có luật "không chen / chỉ giữ cái mới" | Viết lại state machine |
| Bảng đầy đủ: danh sách Phát + Thu, tích, sao yêu thích, "Chưa cắm/Đã tắt", chuột phải (mặc định cuộc gọi, đổi tên, ẩn), mở Settings/Sound | Chưa có | **Mới** (dữ liệu đã có: `FavoriteRenderDeviceIds`, `HiddenDeviceIds`, `CustomAlias`, `DeviceSwitch`) |
| Sự kiện: đổi mặc định phát/thu, cắm (nút "Dùng ngay" 5 s), rút (+ thiết bị Windows chuyển sang), âm lượng bằng phím, tắt loa/mic | Một phần (đổi thiết bị, âm lượng, mic) | Thêm: cắm có nút "Dùng ngay", rút kèm thiết bị thay thế, bật/tắt từng loại trong cài đặt |
| Thao tác: lăn ±2 %, bấm giữa tắt loa, bấm phải menu, Ctrl+Alt+A đổi sang yêu thích kế tiếp, trong bảng ↑↓ Enter | Chưa có lăn/giữa/phải; có phím xoay vòng thiết bị (Ctrl+Alt+Q) | **Mới** (+ phím mới, nên cho xoay theo danh sách yêu thích) |
| Hiệu ứng lò xo 280/220 ms, trượt icon khi đổi thiết bị, tôn trọng "tắt hiệu ứng" của Windows | Có animation co giãn, chưa tôn trọng cài đặt Windows | Nâng cấp |
| Kỹ thuật: cửa sổ không cướp focus, click-xuyên, vị trí giữa mép trên, đa màn hình, DPI | Có (cửa sổ canvas cố định, `NOACTIVATE`, PerMonitorV2); vị trí chỉ màn hình chính | Chọn màn hình (chính / có con trỏ), tính lại khi đổi màn hình/taskbar |
| Âm thanh: gom sự kiện 150 ms, callback endpoint volume, meter khi hiện, quét lại sau ngủ/RDP/khởi động lại dịch vụ | `AudioDeviceService` đã có `IMMNotificationClient`; chưa chắc gom 150 ms và quét lại sau resume | Kiểm tra từng mục, bổ sung thiếu; thêm test |
| Cài đặt: bật/tắt đảo, màn hình, từng loại thông báo, thời gian thu 1,5–5 s, thay OSD Windows, vạch nhấp nháy, tự ẩn fullscreen, yêu thích, phím tắt | Có bật/tắt, ShowNowPlaying, ShowMicInUse; tự ẩn fullscreen đã có | Mở rộng trang cài đặt Island |
| Trường hợp đặc biệt (mục 9) | Một phần | Làm trong giai đoạn cuối, mỗi ca một test |

## 2. Quyết định kiến trúc đề xuất
1. **Không xoá phần nhạc đã phát hành.** Bản đặc tả loại nhạc khỏi phạm vi, nhưng 3.1.0 đã có và người dùng đã quen. Đề xuất: giữ thẻ nhạc như **mô-đun tuỳ chọn** (cài đặt "Hiện bài đang phát", mặc định bật cho người đang dùng), không đưa vào bốn trạng thái của đặc tả.
2. **State machine tách khỏi phần vẽ** (lớp thuần trong Core, test tự động): đầu vào = sự kiện (chuột vào/ra, sự kiện âm thanh, hẹn giờ, phím), đầu ra = trạng thái + nội dung. Quy tắc: thông báo không chen vào Xem nhanh/Bảng; chỉ giữ thông báo mới nhất; rê chuột lúc Thông báo → Xem nhanh.
3. **Không viết lớp âm thanh mới**: `IAudioDeviceService` đã là nguồn trạng thái chung; chỉ bổ sung (gom 150 ms, resume, đăng ký lại callback). Không thêm NAudio.
4. **Cửa sổ**: giữ cách "canvas trong suốt cố định, click-xuyên" thay vì đổi kích thước cửa sổ theo hiệu ứng (ít nháy hơn); chỉ đổi kích thước cửa sổ khi mở Bảng đầy đủ để nhận focus bàn phím.
5. Gating: Island là Pro (như hiện tại). Xem câu hỏi 2.

## 3. Giai đoạn và tiêu chí xong (theo đặc tả mục 10)
| GĐ | Việc | Xong khi |
|---|---|---|
| 1 Khung đảo | Tách state machine; trạng thái Nghỉ mới; chọn màn hình; vị trí/DPI; không cướp focus | Gõ phím ở app khác không bị gián đoạn; đúng vị trí ở DPI 100/125/150 % và 2 màn hình (có chụp UI) |
| 2 Dịch vụ âm thanh | Gom sự kiện 150 ms; quét lại sau ngủ/RDP/dịch vụ audio restart | Đổi thiết bị trong Settings Windows → đảo cập nhật ≤ 300 ms (đo bằng test mock + đo thật) |
| 3 Xem nhanh + Thông báo | Hover 150/400 ms; thanh âm lượng kéo được; tắt loa/mic; 6 loại sự kiện; nút "Dùng ngay" | Cắm/rút 10 lần liên tiếp không kẹt, không trùng thông báo (test mô phỏng) |
| 4 Bảng đầy đủ | Danh sách Phát/Thu, yêu thích, ẩn, đổi tên, bàn phím ↑↓ Enter, Esc | Đổi loa → tai nghe trong 2 lần bấm |
| 5 Phím tắt + cài đặt | Ctrl+Alt+A (xoay theo yêu thích), cài đặt từng loại thông báo, lưu cấu hình | Cấu hình giữ sau khởi động lại; đăng ký phím trùng thì báo trong cài đặt |
| 6 Hoàn thiện | Mục 9 đặc tả; lăn/giữa/phải; hiệu ứng lò xo + tôn trọng tắt hiệu ứng; vạch nhấp nháy (tuỳ chọn, 30 fps) | Nghỉ ≈ 0 % CPU (đo bằng `build/soak.ps1`); 24 giờ bộ nhớ không tăng |

## 4. Rủi ro / lưu ý
- **Phím Ctrl+Alt+A** đặc tả đề xuất có thể trùng phím app khác; đã có cơ chế báo lỗi đăng ký trong cài đặt.
- **Chuột phải / bấm giữa / lăn trên đảo** chỉ có hiệu lực khi con trỏ đang ở trên đảo; vùng trong suốt vẫn click-xuyên.
- **Đổi mặc định cuộc gọi** dùng `DeviceSwitch`/`IPolicyConfig` hiện có (giao diện không công bố chính thức, như đặc tả đã lưu ý).
- **Toàn màn hình độc quyền** vẫn không vẽ được (chỉ borderless); giữ nguyên hành vi tự ẩn.
- Thay thanh âm lượng của Windows (mục 8) cần chặn/ẩn OSD hệ thống bằng thủ thuật không chính thức; đề xuất **làm cuối cùng và là tuỳ chọn** (mặc định tắt), có thể bỏ nếu không ổn định.

## 5. Câu hỏi cần chốt
1. Giữ thẻ nhạc hiện có như mô-đun tuỳ chọn (đề xuất), hay bỏ hẳn theo đặc tả?
2. Island có vẫn **chỉ dành cho Pro** không? (Đặc tả không nói. Nếu cho Free dùng bản thiết bị/âm lượng cơ bản thì phải chốt phần nào là Pro.)
3. Có làm "thay thanh âm lượng của Windows" (rủi ro cao) không, hay bỏ khỏi phiên bản này?
4. Làm theo thứ tự GĐ1 → GĐ6 trong một đợt dài, hay chia thành các bản phát hành nhỏ (ví dụ GĐ1–3 ra 3.2, GĐ4–6 ra 3.3)?

## 6. Nhật ký
- 2026-11-12: người dùng chưa trả lời 4 câu hỏi → dùng mặc định đề xuất (giữ thẻ nhạc làm mô-đun tuỳ chọn; Island vẫn Pro; bỏ "thay thanh âm lượng Windows" khỏi đợt này; chia bản: GĐ1–3 → 3.2).
- 2026-11-12: **GĐ1 (một phần) xong**: trạng thái Nghỉ 140×32 (icon thiết bị + vạch âm lượng + chấm đỏ khi mic tắt, gom sự kiện âm thanh), chọn màn hình (chính / có con trỏ), khoảng cách mép 6 DIP đặt bằng pixel vật lý theo DPI từng màn hình (`IslandPlacement`, `IslandMonitor`), 2 công tắc trong Settings, ảnh chụp `island-rest`.
  Còn lại của GĐ1: tách state machine (làm cùng GĐ3 vì cần Xem nhanh), kiểm tay DPI 125/150 % và 2 màn hình.
- 2026-11-12: **GĐ2 xong (trừ một ca)**: viên Nghỉ cập nhật 150 ms sau sự kiện đầu tiên (gom các sự kiện theo vai trò); `IAudioDeviceService.Rescan()` (bỏ cache, huỷ/đăng ký lại callback, đọc lại thiết bị) chạy 2 s sau khi máy thức dậy, mở khoá, vào/ra Remote Desktop, đăng nhập; có test với bộ liệt kê thật.
  **Chưa làm**: tự phát hiện dịch vụ âm thanh Windows khởi động lại (cần theo dõi dịch vụ hoặc bắt lỗi RPC_E_DISCONNECTED; đang không có cách rẻ để làm mà không thêm polling). Chưa đo thực tế "≤ 300 ms" trên Windows thật.
- 2026-11-12: **GĐ3 xong**: `IslandStateMachine` (Nghỉ/Xem nhanh/Thông báo; hover 150 ms, rời 400 ms, thông báo 2,5 s hoặc 5 s khi có nút, không chen vào Xem nhanh, chỉ giữ cái mới nhất, không polling khi rảnh) + `DeviceChangeDetector` (cắm / rút thiết bị đang dùng / đổi mặc định phát và thu, không báo lúc khởi động hay sau rescan). Xem nhanh 360×56: tên, thanh âm lượng kéo được (hiện %), tắt loa, tắt mic, đổi thiết bị kế tiếp (ưu tiên yêu thích). Thông báo cắm thiết bị có nút "Dùng ngay" (5 s). 2 công tắc cài đặt mới. Test mới: 5; ảnh chụp `island-peek`, `island-plug`.
  Chưa làm (để GĐ4–6): Bảng đầy đủ khi bấm, lăn chuột/bấm giữa/bấm phải, phím tắt Ctrl+Alt+A, hiệu ứng trượt icon, tôn trọng "tắt hiệu ứng" của Windows, ca "Bluetooth đang kết nối".
- 2026-11-12: **GĐ4 xong (một phần)**: bấm vào đảo → Bảng đầy đủ 380 px (tối đa 480): nhóm Phát / Thu, thiết bị yêu thích lên đầu, dấu tích thiết bị đang dùng, "Đã tắt tiếng", sao yêu thích (lưu cài đặt), chuột phải (đặt mặc định cho cuộc gọi / đổi tên tại chỗ / ẩn), "Hiện thiết bị đã ẩn", mở Cài đặt, mở Âm thanh Windows; ↑/↓/Enter/Esc; đóng khi bấm ra ngoài hoặc chọn xong, trả focus về app trước đó. State machine có thêm trạng thái Panel (có test). Chọn thiết bị = 2 lần bấm (mở, chọn).
  Chưa làm: thiết bị "Chưa cắm / Đã tắt" (dịch vụ thiết bị hiện chỉ liệt kê thiết bị đang hoạt động; cần API liệt kê thiết bị không hoạt động), "Đang kết nối…" của Bluetooth, kiểm tay bằng chuột/phím thật.
- 2026-11-12: **GĐ5 xong**: phím tắt Ctrl+Alt+A (`IslandQuickSwitch`, đổi được, đăng ký lỗi/trùng báo trong Settings như các phím khác): đổi sang thiết bị phát yêu thích kế tiếp (không đủ 2 yêu thích thì xoay trong tất cả), báo "Chỉ có một thiết bị" / "Không đổi được sang …" khi không đổi được (thiết bị cũ giữ nguyên); thời gian hiện thông báo chỉnh 1,5–5 s; cấu hình Island + yêu thích + phím lưu và nạp lại đúng (có test). Lưu ý: đặc tả đề xuất Ctrl+Alt+M cho phím mic nhưng app đã dùng Ctrl+Alt+M cho "tắt tiếng app đang mở" (mic hiện là Alt+M) → giữ nguyên, đổi được trong Settings.
- 2026-11-12: **GĐ6 xong (trừ vài ca)**: lăn chuột ±2 %, bấm giữa tắt/bật loa, bấm phải menu (Cài đặt / Ẩn đảo tạm thời / Thoát; tắt-bật lại Island trong Settings thì hiện lại); icon trượt khi đổi thiết bị; tôn trọng "hiệu ứng động" của Windows (tắt thì đổi hình dạng tức thì); ẩn viên nghỉ/nhạc khi có app toàn màn hình hoặc đang thuyết trình (bắt sự kiện đổi cửa sổ trước bằng WinEventHook, không polling); vạch nhấp nháy tuỳ chọn 30 fps (mặc định tắt, chỉ chạy khi viên nghỉ đang hiện); tên thiết bị trùng được đánh số (2), (3).
  Đo trên app thật (Release, dữ liệu tạm, sau 100 s khởi động): idle CPU Island tắt 0,43 %, Island bật (viên nghỉ hiện) 0,31 % một nhân; working set 23–25 MB. (Lần đo đầu sau khi build mới cao bất thường 11,6 % — nhiễu JIT lần chạy đầu, đo lại thì bình thường.)
  Chưa làm / chưa kiểm: chạy thử 24 giờ (bạn chạy), thiết bị "Chưa cắm / Đã tắt" và "Đang kết nối…" của Bluetooth (cần API liệt kê thiết bị không hoạt động), tự phát hiện dịch vụ âm thanh Windows khởi động lại, đảo "rung nhẹ" khi đổi thất bại (đang chỉ hiện thông báo), ẩn Island khi toàn màn hình chỉ cập nhật theo sự kiện đổi cửa sổ trước (F11 trong cửa sổ đang ở trước thì chưa).
