Xong: v1.9.0 đã phát hành (overlay giành lại trên cùng + báo Fullscreen độc quyền, DPI theo từng màn hình, tự căn giữa game Windowed).
Tiếp: chỉnh theo phản hồi khi chơi thử.
Mở: chưa đo / thử khi game đang chạy; Act 5–6 chưa chơi thử; chưa có mẹo boss.

- Tự tích: xong phương án (`.ai/AUTO-TICK.md`). Tiếp: ghép việc + OCR, không cần game. Còn mở: chỉnh vùng đọc và dạng log thoại, chờ mùa mới mới thử thật.
- Tự tích bằng đọc bảng nhiệm vụ: xong, selftest đạt (2026-12-11). Tiếp: thử trong game khi vào được; thêm lời thoại boss từ log thật.
- Tối ưu (2026-12-11): mở app ~0,3 s (trước 0,65), CPU chờ 0,3% (trước 1,5%), đọc màn hình 20–45 ms; giả lập trong `Simulate.cs` (chạy cùng verify).
- Mô hình vị trí (2026-12-12): `Tracker.Locate` = low (vùng chắc đã tới: việc xong + vùng nhắc tên trong bước đã xong) → pos (vùng đầu ≥ low còn việc dở); bắt kịp tích hết vùng trước pos, việc dở → nợ. Hiểu "Travel to <vùng>", OCR nát (≤25%), quest league = act 0. quests.json sinh lại từ ggpk 1.0. Mở: thử trong game.
- Giả lập hàng loạt (2026-12-12, `SimTracker.cs`, chạy trong verify): 2101 lần mở app giữa chừng ở 91 vị trí, nhiễu OCR 0–12% → vượt quá 0, nợ sai 0, đúng vùng 74% (còn lại chậm, an toàn). Feed trung vị 0,07 ms, p99 2,2 ms (Myers + nhớ kết quả). Mở: thử trong game.
- Chỉ dẫn dễ hiểu (2026-12-12): viết lại guide.json (động từ đầu câu, nói rõ về town/nói ai), việc đánh số 1-2-3, việc kế ▶ vàng, xong ✓ gạch; chữ nhỏ hơn 2 cỡ. Khoá autotick đổi theo chữ mới (tiến độ đã tích theo chữ cũ sẽ mất). Mở: thử trong game.
- Không hiện trong game (2026-12-12): game borderless/fullscreen tự lên trên cùng khi được bấm → `Follow` đặt lại HWND_TOPMOST mỗi nhịp khi đang hiện; Fullscreen độc quyền thì Windows chặn mọi overlay → bóng khay báo đổi sang "Windowed Fullscreen" (dò bằng SHQueryUserNotificationState). Mở: thử trong game thật.
- Nhiều màn hình khác độ phóng to (2026-12-12): thêm `app.manifest` PerMonitorV2 (+ NoWarn WFO0003) → toạ độ game/overlay/OCR cùng là pixel thật; đã đo exe nhận DPI = 2. Mở: thử trên máy 2 màn hình thật.

- 2026-12-12: overlay tự căn giữa cửa sổ game Windowed (khi gặp cửa sổ mới/đổi kích thước; kéo tay thì giữ). Tắt ở menu khay.
- 2026-12-13: chuột xuyên qua bảng, chỉ bấm được khi dừng trên cụm nút (`Hover`), kéo bằng nút ✥, menu "Cỡ bảng". Đã thử với cửa sổ game giả. Mở: thử trong game.
- 2026-12-13: mặc định chữ 13, rộng 270, đậm 85% (`Settings.Look=2`), menu "Cỡ bảng"/"Độ mờ". Đã đóng gói, chạy từ dist\release. Mở: người dùng xem lại trong game.
- 2026-12-13 (v1.10.0): bỏ tích tay; sửa nhắc Sót sai (chỉ Weapon Set có log), quay lại Cemetery, việc không có luật (`FillBefore`), thưởng tích luôn việc. Đã thử trong game thật (Act 2). Chẩn đoán: `--replay Client.txt kq.txt`. Gotcha test bằng computer-use: bảng nổi của Claude che góc bảng nhiệm vụ, kéo cửa sổ game sang trái.
