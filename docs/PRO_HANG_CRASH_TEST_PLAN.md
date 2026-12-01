# Kế hoạch kiểm tra treo và crash

Chạy trên Windows với bản Release dùng để phát hành. Ghi lại build, phiên bản Windows, thiết bị âm thanh, game, phiên bản OBS và thời điểm cho từng lần thử. So sánh bản mới với bản ổn định bằng cùng cấu hình và thao tác.

## 1. Kiểm thử tự động trước khi chạy thực tế

```powershell
dotnet build QuickAudioSwitcher.sln -c Release
dotnet run --project src/QuickAudioSwitcher.Tests -c Release --no-build
```

- Kiểm tra các ca Rule Engine về ưu tiên, xem trước, lịch sử, tạm dừng có hẹn giờ và khôi phục sau khi thoát game.
- Chạy riêng benchmark `CHAL2_P3_M4_20` với app đã build. Ghi đường dẫn binary mà test chọn. Ngưỡng hiện tại là 500 ms.
- Thử dữ liệu nhập sai JSON, thiếu profile được rule tham chiếu, quá 4 MB, và nhập lặp. Kiểm tra cấu hình hiện có nếu tệp bị từ chối.

## 2. Kiểm thử Windows, thiết bị và OBS

| Luồng | Cách thử | Đạt khi |
|---|---|---|
| Khởi động và IPC | Mở Settings khi app đã chạy nền. Lặp 20 lần sau cold start và 20 lần khi app đã nóng. | Settings phản hồi, chỉ một tiến trình chính, benchmark đạt ngưỡng. |
| Vào và thoát game | Dùng hai game có thứ tự ưu tiên khác nhau. Lặp 30 lượt gồm Alt+Tab, tắt nhanh rồi mở lại và đổi loa hoặc âm lượng giữa trận. | Rule thắng đúng ưu tiên. Trạng thái do người dùng chỉnh vẫn giữ sau khi thoát. |
| Bluetooth và USB | Ngắt loa hoặc mic trước lúc mở game, dùng thiết bị dự phòng, ngắt tiếp khi đang chơi rồi sleep/resume. | Thiết bị dự phòng được chọn khi áp profile. UI phản hồi và thao tác khôi phục bỏ qua thiết bị đang vắng mặt. |
| Game/Chat | Đặt game và Discord ra hai thiết bị. Bật tắt phím ưu tiên chat liên tiếp, đổi đầu ra Discord thủ công rồi thoát game. | Âm lượng game thay đổi, Discord giữ mức riêng, route người dùng đặt được giữ. |
| Rules và nhập tệp | Tạm dừng trong khi game đang chạy, xem trước, bật lại, lưu profile rồi đóng và mở Settings trong lúc nhập. | Không treo UI hoặc đổi âm thanh do thao tác xem trước. Rule nhập ở trạng thái tắt. |
| OBS | Bật WebSocket Server cục bộ. Trong Settings của Quick Audio Switcher, thử mật khẩu sai, rồi thử với Desktop Audio đang bật. Sau đó tắt hoặc mute nguồn toàn cục, tạo scene với game và mic, chọn scene trong OBS rồi ghi thử khi đang mở nhạc và Discord. | Mật khẩu sai hoặc nguồn toàn cục đang phát không tạo scene. Scene mới có đúng hai nguồn âm thanh và app không đổi scene đang phát. Bản ghi chỉ chứa game và mic. Máy người chơi vẫn phát nhạc theo route đã đặt. |

## 3. Chạy dài và thu bằng chứng

1. Đóng Quick Audio Switcher trên máy kiểm thử trước khi chạy `build/soak.ps1`. Truyền `-BinaryPath` để chọn đúng layout Release và `-OutputDirectory` để lưu CSV, log và cấu hình thử nghiệm. Chạy sàng lọc 10 phút, sau đó chạy 8 giờ với `-KeepAwake` để Windows không tự sleep vì máy rảnh. Windows vẫn có thể sleep khi người dùng yêu cầu. Chạy ca sleep/resume riêng với tùy chọn này tắt.
2. Chạy thêm một lượt có workload với Game Mode, rule chồng nhau, OBS đang ghi và máy sleep/resume. Lấy mẫu private memory, handle, thread và CPU. Dùng ngưỡng hiện có của script là 5 MB và 5 handle mỗi giờ sau giai đoạn làm nóng.
3. Khi treo, lấy dump tiến trình trước khi đóng app và lưu log chẩn đoán cùng thời điểm. Khi crash, lấy mục Application Error hoặc .NET Runtime từ Event Viewer, dump nếu có, thao tác cuối cùng và cấu hình đã lọc thông tin cá nhân.
4. Chỉ duyệt phát hành sau khi không có lần treo hoặc thoát bất ngờ trong ma trận, tất cả test bắt buộc qua và kết quả benchmark, soak và bản ghi OBS đã được lưu.
