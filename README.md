# CampaignPoE2 — overlay rush chiến dịch PoE2 (Act 1–4)

## Chạy
1. Game chạy **Windowed** hoặc **Windowed Fullscreen** (Fullscreen thật sẽ che overlay). Kéo cửa sổ game thì overlay đi theo.
2. Mở `dist\CampaignPoE2.exe` (mở trước hay sau game đều được).

## Tự động
- Đọc `logs\Client.txt` (chỉ đọc, không đụng game): tự nhận vùng, cấp nhân vật, cấp vùng; mở app giữa chừng cũng tự đồng bộ.
- Sang vùng kế = việc vùng trước tự tích. Thưởng vĩnh viễn (Weapon Set, Spirit, res, Life, Mana) tự đánh dấu khi game báo nhận; chưa thấy thì nhắc "⚠ Sót ở …" (bấm để ẩn).
- Cảnh báo khi cấp lệch vùng, mẹo rush theo cấp, đồng hồ thời gian chơi.
- Bám cửa sổ game, tự ẩn khi bạn chuyển sang app khác. Kéo bằng dòng tiêu đề để đổi chỗ.
- Nút `↺`: chọn **Act này** (xoá ô tích của act, về đầu act) hoặc **Toàn bộ** (xoá hết, kể cả đồng hồ).
- Boss chết game không ghi log: bấm dòng việc (hoặc Ctrl+Alt+Enter) nếu muốn tích ngay.

## Phím tắt (Ctrl+Alt + …)
| Phím | Việc |
|---|---|
| → / ← | vùng tiếp / lùi |
| ↓ / ↑ | act sau / act trước |
| Enter | tích việc kế tiếp |
| O | hiện việc tuỳ chọn |
| L | khoá: chuột bấm xuyên qua overlay |
| H | ẩn / hiện |

Chuột phải icon dưới khay hệ thống: chọn `Client.txt`, nhân vật mới, thoát.

## Tự nhận vùng
App đọc `logs\Client.txt` của PoE2 (chỉ đọc) và tự nhảy tới vùng bạn vừa vào. Không tự nhận được thì chọn file qua menu khay.

## Ký hiệu
`▶` làm ngay · `☐` còn lại · `★` thưởng quan trọng · `○` tuỳ chọn

## Sửa nội dung
Sửa `guide.json` rồi chạy `verify.ps1` (đóng app trước).

Lộ trình tóm tắt từ hướng dẫn Maxroll (bản cập nhật 02/06/2026, patch 0.5). Dùng cá nhân.
