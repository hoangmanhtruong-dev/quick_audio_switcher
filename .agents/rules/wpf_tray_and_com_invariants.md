# WPF System Tray & Win32/COM Invariants

## 1. Hardcodet.NotifyIcon.Wpf Guidelines
- Always provide an embedded `.ico` resource with Build Action = `Resource`.
- Use `IconSource` with absolute pack URI (`pack://application:,,,/<AssemblyName>;component/<icon>.ico`).
- NEVER assign both `Icon` and `IconSource` simultaneously to prevent handle overwrite and invisible tray icons on Windows 11.
- Explicitly set `Visibility = Visibility.Visible` after icon initialization.
- Always tie `TaskbarIcon` to application lifecycle (e.g., register in `Application.Current.Resources` or dispose in `App.OnExit`).

## 2. Windows Core Audio / WASAPI COM Interop Safety
- Verify standard COM Interface GUIDs with official Windows SDK headers (e.g., `IPropertyStore` is `{886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99}`).
- Always wrap `OpenPropertyStore`, `Activate`, and device enumeration loops in defensive `try-catch` blocks to prevent driver-level faults from crashing the UI thread.
