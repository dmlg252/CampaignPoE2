# CampaignPoE2 — overlay rush chiến dịch PoE2 (Act 1–6)

Bảng nhỏ nổi trên game, luôn cho bạn biết **đang ở đâu, làm gì tiếp, đi lối nào** để qua chiến dịch nhanh nhất:
- **Việc cần làm** ở từng vùng (boss phải giết, đồ phải nhặt, NPC phải nói) — làm xong tự tích, khỏi nhớ.
- **Lối đi** ngắn nhất trong vùng và vùng kế tiếp, không lạc, không chạy thừa.
- **Không sót thưởng vĩnh viễn**: Weapon Set, Spirit, kháng, Life — quên là app nhắc.
- **Biết lúc nào nên dừng**: cảnh báo khi cấp thấp hơn vùng (mất XP, dễ chết), việc phụ đáng làm thì gợi ý, việc bỏ được thì ghi rõ.

## Tải về
Vào [Releases](https://github.com/dmlg252/CampaignPoE2/releases/latest), tải `CampaignPoE2.exe` rồi mở (Windows 10/11 64-bit, không cần cài .NET). Windows SmartScreen có thể cảnh báo vì file chưa ký số: bấm *More info → Run anyway*. App chỉ đọc file log và chụp màn hình để đọc bảng nhiệm vụ (xử lý tại máy, không gửi đi đâu); không đụng vào game.

## Chạy
1. Game chạy **Windowed** hoặc **Windowed Fullscreen** (Fullscreen thật sẽ che overlay). Kéo cửa sổ game thì overlay đi theo.
2. Mở `CampaignPoE2.exe` (mở trước hay sau game đều được). Chưa mở game thì app nằm chờ ở khay hệ thống, bảng chưa hiện; bấm chuột trái vào icon khay (hoặc menu **Xem bảng**) để xem, bấm lần nữa để ẩn.

## Tự động
- Đọc `logs\Client.txt` (chỉ đọc, không đụng game): tự nhận vùng, cấp nhân vật, cấp vùng; mở app giữa chừng cũng tự đồng bộ.
- Sang vùng kế = việc vùng trước tự tích. Thưởng vĩnh viễn (Weapon Set, Spirit, res, Life, Mana) tự đánh dấu khi game báo nhận; chưa thấy thì nhắc "⚠ Sót ở …" (bấm để ẩn).
- Cảnh báo khi cấp lệch vùng, mẹo rush theo cấp, đồng hồ thời gian chơi.
- Bám cửa sổ game, tự ẩn khi bạn thu nhỏ, tắt game hoặc chuyển sang app khác. Chuột bấm **xuyên qua** bảng xuống game; muốn bấm vào bảng thì rê lên cụm nút góc phải và dừng một chút. Kéo nút ✥ để đổi chỗ. Mặc định chữ cỡ vừa, bảng hơi mờ; đổi ở menu khay: **Cỡ bảng**, **Độ mờ**.
- Làm lại từ đầu: chuột phải icon khay → **Reset act này** hoặc **Reset toàn bộ**.
- Boss, đồ, vật: app đọc chữ bảng nhiệm vụ bên phải màn hình (2 giây một lần, khi game ở trước) rồi tự tích. Cần game tiếng Anh, chạy cửa sổ / fullscreen không viền; tắt được ở menu khay. Chưa thử với bản 1.0. Việc nào không tự tích thì bấm dòng việc (hoặc Ctrl+Alt+Enter).

## Phím tắt (Ctrl+Alt + …)
| Phím | Việc |
|---|---|
| → / ← | vùng tiếp / lùi |
| ↓ / ↑ | act sau / act trước |
| Enter | tích việc kế tiếp |
| O | hiện việc tuỳ chọn |
| L | khoá hẳn: bảng không nhận chuột kể cả khi rê lên nút |
| H | ẩn / hiện |
| M | thu gọn / mở rộng (nút `—`) |

Chuột phải icon dưới khay hệ thống: chọn `Client.txt`, nhân vật mới, thoát.

## Tự nhận vùng
App đọc `logs\Client.txt` của PoE2 (chỉ đọc) và tự nhảy tới vùng bạn vừa vào. Không tự nhận được thì chọn file qua menu khay.

## Ký hiệu
Khung tối vạch vàng = việc làm ngay (bấm khi xong) · `★` thưởng quan trọng · nút trên cùng: lùi, tiến, thu gọn, ✕ thu về khay · Ctrl+Alt+O hiện việc tuỳ chọn

Thưởng quan trọng hiện thành **nhãn màu** dưới tên vùng (vàng = Weapon Set, xanh = Spirit, đỏ/lam = res, tím = buff, Charm); dòng "Tiếp:" báo trước thưởng của vùng sau. Nút `✕` chỉ thu app về khay, thoát hẳn bằng menu khay → **Thoát**.

## Sửa nội dung
Đặt `guide.json` đã sửa cạnh file exe để ghi đè bản có sẵn. Khi phát triển: `verify.ps1` để kiểm tra, `release.ps1` để đóng gói exe.

Lộ trình tóm tắt từ hướng dẫn Maxroll (bản cập nhật 02/06/2026, patch 0.5). Dùng cá nhân.
