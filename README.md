# Quick Audio Switcher (QAS)

[![Platform: Windows 10/11](https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-blue)](https://www.microsoft.com/store)
[![Target: .NET 8.0](https://img.shields.io/badge/.NET-8.0%20LTS-purple)](https://dotnet.microsoft.com/)
[![License: Proprietary / Freemium](https://img.shields.io/badge/License-Freemium-brightgreen)](#)

> **Keyboard-First & Context-Aware Audio Controller chuẩn Fluent Design cho Windows 10 & 11.**  
> Chuyển đổi thiết bị âm thanh tức thì, điều khiển âm lượng ứng dụng đang mở bằng phím tắt mà không cần `Alt + Tab`, và tự động hóa định tuyến âm thanh theo tiến trình.

---

## 📖 Bộ Tài liệu Đặc tả Kỹ thuật (Full Technical Specifications)

Toàn bộ tài liệu phân tích nghiệp vụ, kiến trúc kỹ thuật và quy trình kiểm duyệt Microsoft Store được quản lý tại thư mục [`docs/specs/`](docs/specs/):

* **[`00_overview_and_matrix.md`](docs/specs/00_overview_and_matrix.md):** Tổng quan sản phẩm, định vị thị trường, Glossary và Ma trận truy vết (Traceability Matrix).
* **[`01_prd_functional_specs.md`](docs/specs/01_prd_functional_specs.md):** Yêu cầu chức năng (FR-1 đến FR-5), tính năng mở rộng (FT-01 đến FT-05) và ma trận Free vs. Pro.
* **[`02_architecture_core_engine.md`](docs/specs/02_architecture_core_engine.md):** Kiến trúc hệ thống, COM Interop (`IPolicyConfig`, `IAudioPolicyConfigFactory`), Zero-lag Input Engine, Process Watcher và Audio Math.
* **[`03_ui_ux_design_specs.md`](docs/specs/03_ui_ux_design_specs.md):** Thiết kế Fluent Design (Acrylic/Mica), No-Activate Overlay và ASCII Wireframes.
* **[`04_data_schema_and_config.md`](docs/specs/04_data_schema_and_config.md):** JSON Schema cấu hình v1.0, cơ chế ghi file nguyên tử chống hỏng file.
* **[`05_store_and_deployment.md`](docs/specs/05_store_and_deployment.md):** Đóng gói MSIX, `Package.appxmanifest`, `StartupTask`, Privacy Policy, tối ưu ASO và IAP.
* **[`06_roadmap_and_qa_matrix.md`](docs/specs/06_roadmap_and_qa_matrix.md):** Lộ trình 3 pha (MVP $\rightarrow$ v1.1 $\rightarrow$ v1.2), ma trận 10 Edge Cases và kế hoạch kiểm thử QA.

---

## 🏗️ Cấu trúc Thư mục Mã nguồn (Source Code Tree)

```text
Quick Audio Switcher/
├── docs/                               # Toàn bộ tài liệu đặc tả & plan
│   ├── quick_audio_switcher_v1.1.md    # Master blueprint v1.1
│   └── specs/                          # 7 file đặc tả chuẩn hóa (SPEC-00 đến SPEC-06)
├── src/
│   ├── QuickAudioSwitcher.Core/        # Tầng lõi: COM Interop, WASAPI, Hooks, Math, Models
│   ├── QuickAudioSwitcher/             # Tầng UI: WPF Fluent UI, Tray Icon, OSD, Settings
│   └── QuickAudioSwitcher.Tests/       # Runner & Unit Tests / Benchmark RAM
├── QuickAudioSwitcher.sln              # Visual Studio Solution
├── .gitignore                          # Cấu hình bỏ qua tệp tạm .NET/MSIX
└── README.md
```

---

## ⚡ Hướng dẫn Bắt đầu Nhanh (Getting Started)

### Yêu cầu Tiên quyết:
* Hệ điều hành: Windows 10 (Build 19041+) hoặc Windows 11.
* SDK: Microsoft .NET 8.0 SDK (x64).
  * *Tệp cài đặt đã được tải sẵn tại máy:* `C:\Users\ADMIN\AppData\Local\Temp\WinGet\Microsoft.DotNet.SDK.8.8.0.426\dotnet-sdk-8.0.426-win-x64.exe` (chạy với quyền Administrator).
* Visual Studio 2022 (với Workload *.NET Desktop Development*) hoặc Visual Studio Code.

### Biên dịch qua dòng lệnh:
```powershell
dotnet build QuickAudioSwitcher.sln -c Debug
```

### Đóng gói MSIX (self-contained, kèm .NET runtime):
```powershell
.\build\package.ps1                                  # gói để nộp Store
.\build\package.ps1 -CertThumbprint <thumbprint>     # ký thêm để sideload test
```
* Version lấy duy nhất từ `Directory.Build.props` — **tăng version trước mỗi lần nộp Store**.
* Output: `artifacts\QuickAudioSwitcher_<version>_x64.msix`.
* Plan phát triển: [`docs/V3_PLAN.md`](docs/V3_PLAN.md).
