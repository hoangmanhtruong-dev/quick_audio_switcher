# Quick Audio Switcher — Plan v2.1 → v3.0

> Khởi tạo: 2026-11-04. Nguồn gốc: audit sau review 1★ "everything was in Vietnamese" (US, 2026-11-01).

## Quyết định đã chốt (mặc định theo đề xuất — sửa tại đây nếu đổi)
- [x] Hotfix **v2.1** trước (Phase 0 + 1 + localization trên UI cũ), rồi mới v3 rebuild UI.
- [x] UI stack v3: **WPF + WPF-UI (lepoco)** trên **.NET 10 LTS** (không chuyển WinUI 3).
- [x] Giữ danh sách tính năng P0–P2 bên dưới; giá Pro giữ nguyên, lấy giá từ Store.

## Nguyên tắc
- UI v3 sẽ viết lại → chuỗi chỉ chuyển sang resource khi đụng tới từng màn.
- Mọi thay đổi trên branch git, commit nhỏ theo từng mục.

---

## Phase 0 — Chuẩn bị
- [x] `git init`, commit baseline v2, branch `v3`
- [x] Dọn repo: `.agents/teamwork/`, `build_output/`, `Assets/stitch_*`, `cert.cer`, logs
- [ ] Nâng target .NET 8 → .NET 10 LTS — *hoãn sang đầu v3: máy chưa có SDK .NET 10*
- [x] Build script tái lập được (`build/package.ps1`): publish self-contained win-x64 → makepri → makeappx → sign; version một nguồn; không có `.pdb`; không sửa manifest nguồn

## Phase 1 — Fix lỗi nghiêm trọng (audit)
- [x] 1. Gói self-contained (máy không có .NET vẫn chạy)
- [x] 2. Gắn hwnd cho `StoreContext` trước khi mua/review (`IInitializeWithWindow`)
- [x] 3. Popup review → `RequestRateAndReviewAppAsync()`, câu chữ trung lập, điều kiện theo số ngày sử dụng
- [x] 4. Bỏ key Run trong registry, chỉ dùng `StartupTask`
- [x] 5. Night-mode timer chạy qua Dispatcher
- [x] 6. Gom việc lưu settings về một nơi (không load/save rời rạc trong service)
- [x] 7a. 81 `catch {}` rỗng → `DiagnosticLogger.LogSwallowed` (giới hạn 3 dòng/phút mỗi chỗ)
- [x] 7b. CrashGuard hiện thông báo thân thiện — *làm cùng localization*
- [x] 8. Trial → `ApplicationData.LocalSettings` + kiểm tra hash (hoặc trial chính thức của Store)
- [x] 9. Privacy Policy viết đúng sự thật (freemium, IAP, chỉ kết nối Microsoft Store)

## Phase 2 — Nền móng kiến trúc
- [x] Localization: `Strings.resx` (en-US mặc định) + `Strings.vi-VN.resx`, `LocalizationService` đổi ngôn ngữ ngay, markup extension `{loc:Tr}`, mặc định `"System"`
- [x] Test: mọi key có ở cả hai file; không còn chuỗi có dấu tiếng Việt trong `.xaml`/`.cs` của UI
- [ ] CommunityToolkit.Mvvm; tách `SettingsViewModel` (2123 dòng) thành một ViewModel mỗi trang
- [ ] Design tokens (màu/spacing/radius/typography, sáng/tối); xoá 172 mã màu viết thẳng
- [ ] Settings `SchemaVersion` + migration từ v2

**→ Mốc phát hành v2.1** = Phase 0 + 1 + localization (UI cũ). ✅ Code xong 2026-11-04, còn kiểm tra tay:
- [ ] Cài MSIX (`build\package.ps1 -CertThumbprint ...`) và xem từng màn hình ở English + Tiếng Việt: chữ tràn/cắt, layout
- [ ] Mua thử Pro (flight/sandbox): giá hiện đúng, hộp thoại Store mở được
- [ ] Cập nhật bản Privacy Policy đang host (URL khai báo trong Partner Center)
- [ ] Partner Center: thêm listing tiếng Việt, release notes 2.1, nộp bản 2.1.0.0

## Phase 3 — Dựng lại UI (WPF-UI)
- [x] Flyout kiểu Quick Settings Win11: Thiết bị (icon + pin BT) / Mixer theo app (icon, peak meter, output riêng) / Profiles chip; animation; bám vị trí taskbar — xong (chưa có icon app thật)
- [x] Settings: NavigationView (General, Hotkeys, Devices, Profiles & Rules, Mic, OSD, Pro, About) + tìm kiếm — xong, sidebar tự dựng; **chưa có ô tìm kiếm**
- [x] OSD: pill gọn giống OSD volume Win11
- [x] Mic Pill: nhỏ hơn, màu theo trạng thái, level meter — xong (level meter để Phase 4 cùng peak meter)
- [x] Paywall: so sánh Free/Pro, giá lấy từ Store
- [x] Onboarding lần chạy đầu: ngôn ngữ + theme → 3 phím tắt chính → autostart
- [x] Tray: lăn chuột chỉnh volume, chuột giữa để mute, menu đã localize — đã có sẵn từ v2; menu nhận style WPF-UI
- [ ] Tiêu chí mỗi màn: Light/Dark ✅ (kiểm bằng snapshot), có nhãn cho trình đọc màn hình ✅; **còn phải kiểm tay**: High Contrast, DPI 125–200%, điều khiển hoàn toàn bằng bàn phím

## Phase 4 — Tính năng mới ✅ (2026-11-04)
| Ưu tiên | Tính năng | Free/Pro | Trạng thái |
|---|---|---|---|
| P0 | Peak meter trực tiếp (thiết bị + mic + app) | Free | ✅ meter endpoint thật |
| P0 | Chuyển nhanh A/B | Free | ✅ dạng "Alt+Tab cho âm thanh" (Ctrl+Alt+D), không cần cấu hình |
| P0 | Ẩn / đổi tên / chọn icon cho thiết bị | Free | ✅ (đã có trong Settings; flyout giờ dùng icon tự chọn) |
| P1 | Nhớ volume theo thiết bị | Pro | ❌ bỏ — Windows đã nhớ volume riêng cho từng endpoint |
| P1 | Tự chuyển khi thiết bị kết nối, quay về khi ngắt | Pro | ✅ |
| P1 | Rule theo giờ | Pro | ✅ trigger "khung giờ mỗi ngày" (Night mode vẫn tách riêng) |
| P1 | Xuất/nhập cài đặt | Free | ✅ (không xuất license) |
| P2 | Command palette | Pro | ✅ Ctrl+Alt+P, tìm không dấu |
| P2 | Focus mode | Pro | ✅ Ctrl+Alt+F |
| — | **Sửa lỗi:** trình sửa hồ sơ / quy tắc chưa từng có giao diện (từ v2.0) | Pro | ✅ |

## Phase 5 — QA & Store
- [ ] VM Windows 10 + 11 sạch, chưa có .NET; WACK pass
- [ ] Test IAP (sandbox/flight)
- [ ] Ngôn ngữ hệ thống en-US và vi-VN → app tự chọn đúng
- [ ] Store listing: ảnh chụp tiếng Anh, release notes en/vi, ghi "English & Vietnamese"
- [ ] Trả lời review sau khi bản sửa đã lên Store

## Nhật ký tiến độ
- 2026-11-04: Tạo plan.
- 2026-11-04: Xong Phase 0 + Phase 1 (trừ 7b). Phát hiện thêm trong lúc sửa:
  - `RequestPurchaseAsync` nhận Product ID `qas_pro_lifetime` thay vì Store ID → mua luôn lỗi. Đã tra Store ID lúc chạy.
  - Cast `IInitializeWithWindow` kiểu ComImport không chạy trên .NET 5+ → dùng `WinRT.Interop.InitializeWithWindow`.
  - `LoadSettings()` tạo bản sao mới ở ~20 chỗ → các nơi ghi đè dữ liệu của nhau (mất ngày trial). Giờ dùng chung `CurrentSettings`.
  - "Khôi phục mặc định" từng reset luôn trial → nay giữ nguyên license.
  - Gói MSIX self-contained: 78 MB (trước 8 MB, vì kèm .NET runtime).
- 2026-11-04: Xong localization (275 key, en mặc định). Người dùng v2.0 có `Language="vi-VN"` lưu sẵn → migration chuyển sang `System`.
  - Sửa chuỗi: `src/QuickAudioSwitcher/Localization/strings.json` rồi chạy `python build/gen_resx.py`.
  - Sau khi thêm resx phải build `--no-incremental` một lần (deps.json không tự cập nhật satellite).
- 2026-11-04: Phase 3 (UI) xong phần chính trên WPF-UI 4.0.3 (.NET 8):
  - Công cụ chụp UI: `QuickAudioSwitcher.Tests.exe --snapshots <thư mục> [--only flyout,settings,...]` → PNG Dark/Light × en/vi.
  - Flyout, OSD, Mic pill, Paywall, Settings (4 trang), Onboarding đều theo theme; flyout bám cạnh taskbar + animation.
  - Chưa làm: ô tìm kiếm trong Settings, kiểm tra High Contrast/DPI/bàn phím bằng tay, nâng .NET 10.
- 2026-11-04: Phase 4 xong (21 test mới, tổng 879). Phát hiện: nút Tạo/Sửa hồ sơ & quy tắc không làm gì từ v2.0 vì thiếu UI → đã làm trình sửa.
  - Smart App Control có thể chặn satellite `vi` mới build (0x800711C7) → test runner nạp satellite từ bộ nhớ.
- 2026-11-04: Sửa GUID IAudioEndpointVolume sai từ v2.0 (gốc rễ lỗi slider 100%). Version 3.0.0, đã build artifacts\QuickAudioSwitcher_3.0.0.0_x64.msix (chưa ký, Store tự ký). Còn: WACK, VM sạch, IAP sandbox, screenshots.
- 2026-11-10: v3.1.0 — Pro extras: Dynamic Island (+ Now Playing via SMTC), pause media on output disconnect, mic level lock. 888 tests (887 pass; only the process-startup timing test fails). Package: artifacts\QuickAudioSwitcher_3.1.0.0_x64.msix. Pro add-on qas_pro_lifetime still needs tax/payout verification before submit.

## Phase 6 — Pro 3.2 (kế hoạch chốt 2026-11-10)
Người dùng chọn cả 7 mục; mục 1 mặc định BẬT và phải có thông báo cho người dùng trước khi nó bắt đầu can thiệp.
- [x] 1. **Nhớ âm lượng khi thiết bị kết nối lại** (Windows đã lưu âm lượng riêng từng thiết bị; cái thiếu là thiết bị Bluetooth/USB tự nhảy về 100% khi nối lại). Mặc định bật; chỉ hoạt động sau khi hộp thoại thông báo một lần đã hiện (`Devices.VolumeMemoryNoticeShown`). Ghi nhận mức âm lượng chạy ngầm trước đó, chỉ KHÔI PHỤC sau khi đã thông báo.
- [x] 2. **Trần âm lượng theo thiết bị** (ví dụ tai nghe tối đa 60%). Slider của flyout lấy trần làm mức tối đa; phím âm lượng Windows bị kẹp lại.
- [x] 3. **Island nâng cấp** (xong: ảnh bìa, thanh tua bấm được, pin Bluetooth khi kết nối, chấm/dòng báo app dùng mic, ẩn khi toàn màn hình; CHƯA làm: chọn màn hình khác màn hình chính): ảnh bìa album, thanh tua, pin Bluetooth khi vừa kết nối, chấm "đang có app dùng mic", tôn trọng toàn màn hình (hiện Island KHÔNG tôn trọng `Osd.SuppressInFullscreenExclusive`), chọn màn hình.
- [ ] 4. **Chat Mix**: một thanh trượt cân bằng game ↔ voice chat (dùng danh sách app voice chat của Smart Ducking).
- [ ] 5. **Profile theo dock/màn hình** (cắm dock/màn hình ngoài thì chuyển profile). Cần thử nhiều thiết bị.
- [ ] 6. **Đồng bộ cài đặt qua thư mục OneDrive** (chọn thư mục; nhập/xuất tự động).
- [ ] 7. **Equalizer / bass boost toàn hệ thống — KHÔNG khả thi đúng nghĩa trong gói MSIX Store**: cần Audio Processing Object (DLL nạp vào audio engine, phải đăng ký hệ thống và ký đặc biệt) hoặc driver ảo. Thay thế khả thi: lối tắt tới "Audio enhancements" của Windows/Loudness Equalization nếu driver có (phụ thuộc driver).
- [x] 8. Thông báo thân thiện khi bấm "Unlock Pro" mà add-on chưa mở bán (thay hộp thoại lỗi tiếng Anh).
- 2026-11-10: xong mục 1, 2, 8 (+ Island/OSD tôn trọng toàn màn hình exclusive, + sửa lỗi cũ: cửa sổ cha gọi mua Pro lần 2 cùng Paywall). Còn: 3 (Island nâng cấp, trừ phần toàn màn hình đã xong), 4, 5, 6; 7 không khả thi.
- 2026-11-10: xong mục 3 (trừ chọn màn hình). Còn: 4 (Chat Mix), 5 (dock), 6 (OneDrive).
- 2026-11-10: tham khảo EarTrumpet / SoundSwitch (GPL-3.0: chỉ lấy ý tưởng, không chép code) / Windows Sound Mixer; xong 3 mục: (a) icon app trong mixer, (b) double-click icon khay chọn được hành động (+ sửa lỗi cũ: chỉ đổi qua lại 2 thiết bị đầu), (c) ghim thiết bị phát mặc định (Pro; thay đổi bằng chính app luôn được tôn trọng). Còn đề xuất: trigger theo tiêu đề cửa sổ, Island hỏi trước khi chuyển, nút "Thử loa" + cân bằng trái/phải.
