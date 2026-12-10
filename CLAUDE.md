# CampaignPoE2
Overlay WPF (.NET 11, không thư viện ngoài) chỉ dẫn rush campaign PoE2 Act 1–4.

## Commands
- Kiểm tra (build + selftest + đóng gói vào `dist\`): `powershell -NoProfile -ExecutionPolicy Bypass -File .\verify.ps1`
- Chạy: `dist\CampaignPoE2.exe` (đóng app trước khi build)
- Xem giao diện: `dist\CampaignPoE2.exe --selftest <thư mục>` → `overlay.png`

## Map
`Core.cs` dữ liệu, đọc log, cài đặt · `Overlay.cs` cửa sổ, phím tắt, khay · `Program.cs` khởi động + selftest · `guide.json` nội dung

## Gotchas
- Máy này không có nguồn NuGet cho runtime pack: không dùng `-r` / `PublishSingleFile`.
- Bật cả WPF + WinForms nên tắt ImplicitUsings.
- Act 5–6 chưa ra: thêm vào `guide.json` và sửa kiểm tra act trong `Program.cs`.

## Routing
Thêm tính năng / nội dung → `lam`; lỗi → `sua-loi`; kiểm tra: `verify.ps1`. Không đọc `bin/ obj/ dist/`.
