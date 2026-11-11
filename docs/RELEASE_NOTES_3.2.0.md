# Quick Audio Switcher 3.2.0 — release notes

Bản 3.2.0 gộp mọi thứ làm từ 3.0.0 (bản 3.1.0 chưa từng được nộp lên Store, nên 3.2.0 là bản phát hành kế tiếp sau 3.0.0).
Gói: `artifacts\QuickAudioSwitcher_3.2.0.0_x64.msix`.

---

## Mục "What's new" dán vào Partner Center (giới hạn 1500 ký tự mỗi ngôn ngữ)

### English (en-US)
```
Big update: a new Dynamic Island, a Radial Wheel, a sleep timer and many safety features.

NEW (Pro)
- Dynamic Island: a small pill at the top of the screen that shows your current output and volume. Hover for quick controls (volume slider, mute speakers, mute mic, next device); click for the full device list with favourites, rename and hide. It announces device changes, new devices (with a "Use now" button) and unplugged devices. Scroll over it to change the volume.
- Radial Wheel: hold Ctrl+Alt+R, point at headphones, speakers, mute mic or app volume down, release.
- Sleep timer: fades the sound out, pauses playback and restores your volume.
- Ctrl+Alt+A switches to your next favourite output.
- Drag an app onto a device in the flyout to play it there.
- Pin your default microphone; calls can follow your playback device.
- Safe transition: switching from speakers to headphones fades the volume in.
- Volume memory, per-device maximum volume, microphone level lock, pause when the output disconnects.
- Focus rules can mute Windows system sounds.

IMPROVED
- Much lighter: idle CPU about 0.4% and about 25 MB of memory.
- The flyout follows volume changes made with the Windows keys.
- Overlays stay hidden while a fullscreen game or presentation is in front.

The "free Pro for a month" offer ends 3 days after you first open this version. Thank you for your patience and support.
```

### Tiếng Việt (vi-VN)
```
Bản cập nhật lớn: Dynamic Island mới, Radial Wheel, hẹn giờ ngủ và nhiều tính năng an toàn.

MỚI (Pro)
- Dynamic Island: viên nhỏ ở đầu màn hình hiện thiết bị phát và âm lượng hiện tại. Rê chuột để dùng nhanh (thanh âm lượng, tắt loa, tắt mic, đổi thiết bị); bấm để mở danh sách thiết bị đầy đủ, có yêu thích, đổi tên, ẩn. Báo khi đổi thiết bị, khi có thiết bị mới (kèm nút "Dùng ngay") và khi rút thiết bị. Lăn chuột trên viên để chỉnh âm lượng.
- Radial Wheel: giữ Ctrl+Alt+R, chỉ vào tai nghe, loa, tắt mic hoặc giảm âm lượng app, rồi thả.
- Hẹn giờ ngủ: giảm dần âm thanh, tạm dừng phát và trả lại âm lượng.
- Ctrl+Alt+A đổi sang thiết bị phát yêu thích kế tiếp.
- Kéo một app thả lên thiết bị trong flyout để phát ở đó.
- Ghim micro mặc định; cuộc gọi có thể đi theo thiết bị phát.
- Chuyển an toàn: từ loa sang tai nghe thì âm lượng tăng dần.
- Nhớ âm lượng, âm lượng tối đa theo thiết bị, khoá mức micro, tạm dừng khi thiết bị phát bị ngắt.
- Luật Focus có thể tắt âm thanh hệ thống Windows.

CẢI THIỆN
- Nhẹ hơn nhiều: CPU lúc rảnh khoảng 0,4% và khoảng 25 MB bộ nhớ.
- Flyout chạy theo âm lượng đổi bằng phím Windows.
- Lớp phủ tự ẩn khi game hoặc bài thuyết trình toàn màn hình đang ở trước.

Ưu đãi "Pro miễn phí 1 tháng" kết thúc 3 ngày sau khi bạn mở phiên bản này lần đầu. Cảm ơn sự kiên nhẫn và ủng hộ của bạn.
```

---

## Ghi chú phát hành đầy đủ (cho GitHub / website)

### English
**Dynamic Island (Pro)**
- Resting pill (device icon + volume bar; red dot when the mic is muted), choice of screen (main, or the one with the pointer), correct on mixed-DPI setups.
- Quick controls on hover: volume slider (drag), mute speakers, mute mic, switch to the next device (favourites first).
- Full panel on click: playback and recording devices, favourites (star), in-use tick, keyboard (arrows, Enter, Esc), right-click: set as default for calls, rename, hide; "Show hidden", Settings, Windows sound.
- Announcements (each can be turned off; length 1.5–5 s): default device changed (also when Windows or another app did it), device connected (with "Use now", 5 s), device in use unplugged (says where the sound went), volume, mute, profile.
- Gestures: scroll = ±2% volume, middle click = mute speakers, right click = menu.
- Hides for fullscreen apps and presentations; respects "animation effects" in Windows; optional level meter (off by default).
- Music card with cover art, timeline and previous / play-pause / next stays as an option.

**Other Pro features**
- Radial Wheel (Ctrl+Alt+R), quick switch (Ctrl+Alt+A), sleep timer (tray menu and command palette), drag-and-drop app routing, pinned default output and microphone, calls follow playback, safe transition, volume memory, per-device maximum volume, microphone level lock, pause when the output disconnects, Focus rules that mute system sounds.

**Everyone**
- Idle CPU about 0.4% (was about 4%), memory about 25 MB (was about 200 MB).
- Overlays hidden during exclusive fullscreen; flyout follows Windows volume keys; app icons in the mixer; configurable tray double-click.
- Device lists are re-read after sleep, unlock and Remote Desktop.

**Pro offer:** the free Pro month ends 3 days after first launch of this version; Pro is then a one-time purchase.

### Tiếng Việt
**Dynamic Island (Pro)**
- Viên nghỉ (icon thiết bị + vạch âm lượng; chấm đỏ khi mic tắt), chọn màn hình (chính hoặc màn hình có con trỏ), đúng trên máy nhiều màn hình khác DPI.
- Xem nhanh khi rê chuột: thanh âm lượng kéo được, tắt loa, tắt mic, đổi sang thiết bị kế tiếp (yêu thích trước).
- Bảng đầy đủ khi bấm: thiết bị phát và thu, yêu thích (sao), dấu tích đang dùng, bàn phím (mũi tên, Enter, Esc), chuột phải: đặt mặc định cho cuộc gọi, đổi tên, ẩn; "Hiện thiết bị đã ẩn", Cài đặt, Âm thanh Windows.
- Thông báo (tắt được từng loại; 1,5–5 giây): đổi thiết bị mặc định (kể cả khi Windows hay app khác đổi), cắm thiết bị (có "Dùng ngay", 5 giây), rút thiết bị đang dùng (báo âm thanh chuyển đi đâu), âm lượng, tắt tiếng, profile.
- Thao tác: lăn chuột = ±2% âm lượng, bấm giữa = tắt loa, bấm phải = menu.
- Ẩn khi có app toàn màn hình hoặc thuyết trình; tôn trọng "hiệu ứng động" của Windows; vạch nhấp nháy theo âm thanh (tuỳ chọn, mặc định tắt).
- Thẻ nhạc có ảnh bìa, thanh tua và trước / phát-dừng / sau vẫn còn, dạng tuỳ chọn.

**Tính năng Pro khác**
- Radial Wheel (Ctrl+Alt+R), đổi nhanh (Ctrl+Alt+A), hẹn giờ ngủ (menu khay và command palette), kéo-thả app sang thiết bị, ghim thiết bị phát và micro mặc định, cuộc gọi đi theo thiết bị phát, chuyển an toàn, nhớ âm lượng, âm lượng tối đa theo thiết bị, khoá mức micro, tạm dừng khi thiết bị phát bị ngắt, luật Focus tắt âm thanh hệ thống.

**Cho mọi người dùng**
- CPU lúc rảnh khoảng 0,4% (trước đây khoảng 4%), bộ nhớ khoảng 25 MB (trước đây khoảng 200 MB).
- Ẩn lớp phủ khi game toàn màn hình độc quyền; flyout theo phím âm lượng Windows; icon app trong mixer; nhấp đúp khay chọn được hành động.
- Danh sách thiết bị được đọc lại sau khi máy ngủ, mở khoá và Remote Desktop.

**Ưu đãi Pro:** Pro miễn phí 1 tháng kết thúc 3 ngày sau lần mở đầu tiên của bản này; sau đó Pro là mua một lần.
