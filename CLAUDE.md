# CampaignPoE2
Overlay WPF (.NET 11, không thư viện ngoài) chỉ dẫn rush campaign PoE2 Act 1–6.

## Commands
- Kiểm tra (build + selftest + đóng gói vào `dist\`): `powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1`
- Chạy: `dist\CampaignPoE2.exe` (đóng app trước khi build)
- Xem giao diện: `dist\CampaignPoE2.exe --selftest <thư mục>` → `overlay.png`

## Map
`Core.cs` dữ liệu, đọc log, cài đặt · `Overlay.cs` cửa sổ, phím tắt, khay · `View.cs` giao diện (chữ trong suốt) · `Program.cs` khởi động + selftest · `Simulate.cs` giả lập + đo tốc độ · `guide.json` nội dung · `Ocr.cs` chụp + đọc chữ · `Tracker.cs` khớp bảng nhiệm vụ → tự tích (`quests.json` sinh bằng `tools/gen-quests.py`, `autotick.json` ghép việc ↔ bước; thử ảnh thật: `--ocr ảnh.png kq.txt`) · `make-icon.ps1` vẽ `app.ico`

`Overlay.cs` (grep tên hàm rồi đọc đúng đoạn): khay `BuildTray` · điều hướng `Go/GoAct/TickNext/Reset` · ẩn/thu/khoá `Toggle*/SetPeek/SetLocked/ApplyMouse` · chuột xuyên qua / rê lên nút `Hover/SetSize` (`View.cs`: `OverButtons/ShowActive`) · bám cửa sổ game `GameArea/Follow/Drag/CenterGame/WarnExclusiveFullscreen` (P/Invoke user32 khai báo đầu class, có sẵn `GetWindowRect/SetWindowPos/GetMonitorInfo`) · log `Poll/PickLog/FindLog/ReadLog` · lưu `Changed/Save`

## Gotchas
- Exe một file: `release.ps1` (dùng nguồn nuget.org, bắt buộc `IncludeAllContentForSelfExtract`, nếu không WPF crash DirectWriteForwarder). Đường dẫn cạnh exe lấy từ `Environment.ProcessPath`.
- Bật cả WPF + WinForms nên tắt ImplicitUsings.
- Act 5–6 lấy từ `Content.ggpk` (bảng `data/balance/worldareas|queststates|mappins.datc64`, đọc bằng LibGGPK3 + oo2core trong `D:\Long\Code\poe smoother\libs`, máy này); chưa kiểm tra bằng chơi thật.

## Routing
Thêm tính năng / nội dung → `lam`; lỗi → `sua-loi`; kiểm tra: `verify.ps1`. Không đọc `bin/ obj/ dist/`.
