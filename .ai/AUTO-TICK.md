# Tự tích nhiệm vụ — phương án đã chốt (2026-12-11, đã code: `Ocr.cs`, `Tracker.cs`, `autotick.json` 130/179; còn thiếu log thoại + thử trong game)

## Dữ liệu (đã bóc từ `D:\Long\Game\Path of Exile 2\Content.ggpk`, máy này)
- `queststates`: Quest@0, Order@16 (giảm dần khi tiến), FlagsPresent@20 (list→`questflags`), Text@52, chữ trên bảng nhiệm vụ = cột 89 (dự phòng Message@61) ("Slay the Bloated Miller" → "Enter town"). `quest`: Id@0, Act@8, Name@12.
- `npctextaudio`: Id@0, Text@16. Có lời lúc boss chết cho một số boss (`JamanraDeath`, `ClearfellGuardMillerDeath*`, `RenlyCountDead`…).
- Cách đọc: LibBundledGGPK3, `new BundledGGPK(stream, false, false)` rồi `Index.ParsePaths()` (true thì ném lỗi); file `data/balance/<tên>.datc64`; dòng cố định, sau mốc 8×0xBB là chuỗi UTF-16.
- `Client.txt` hiện chỉ có dòng tải game (chưa chơi): dạng dòng thoại `] Tên: câu` CHƯA kiểm chứng. `chat_language=en`.

## Bảng nhiệm vụ trên màn hình (từ ảnh trên mạng, bản Early Access 2024)
- Cạnh phải, dưới minimap, căn phải. Vùng chụp: x 75–100% chiều rộng, y 15–65% chiều cao.
- Mỗi nhiệm vụ: dòng tên chữ in hoa nhỏ (= `quest.Name`), dưới là các dòng "← mục tiêu", dài thì xuống 2 dòng (ghép lại trước khi so). Hiện nhiều nhiệm vụ cùng lúc.
- Ảnh mẫu: https://staticg.sportskeeda.com/editor/2024/12/65dda-17339053763756-1920.jpg (4 nhiệm vụ) · https://static0.gamerantimages.com/wordpress/wp-content/uploads/wm/2024/12/forest-environment-in-path-of-exile-2-with-quest-objectives-displayed-on-the-right.jpg
- Bản 1.0 (ra 2026-12-11) có thể đổi giao diện; chỉnh lại bằng ảnh thật.

## Cách tích theo loại (179 việc trong guide.json, phân loại thô)
| Loại | ~Số | Chính | Dự phòng |
|---|---|---|---|
| Đến vùng / tìm lối | 26 | log vào vùng (đã có) | — |
| Giết boss | 56 | OCR bảng nhiệm vụ đổi dòng | lời thoại trong log; rời vùng (đã có) |
| Nói chuyện town | 33 | log lời thoại NPC | OCR |
| Nhặt đồ / bấm vật | 30 | OCR | rời vùng |
| Khác (gộp nhiều ý) | 34 | theo ý chính của dòng | bấm tay |

## Thứ tự làm
1. Bảng ghép `guide.json` việc → (quest, order) hoặc id thoại; sinh sẵn lúc build, app không đọc ggpk.
2. OCR: `Windows.Media.Ocr` (TargetFramework `net11.0-windows10.0.19041.0`), chụp vùng bảng nhiệm vụ ~1 lần/giây khi game đang ở trước, so mờ (fuzzy) với Message; thấy order nhỏ hơn mốc của việc → tích. Chỉ tiến, không bỏ tích; có công tắc tắt.
3. Thêm khớp lời thoại sau khi có log chơi thật.
- Không đọc bộ nhớ / chèn vào game.
- Giới hạn: thưởng phụ, bước không hiện trên bảng nhiệm vụ vẫn bấm tay; cần ảnh chụp màn hình thật để chỉnh vùng OCR.
- Bản 1.0: bảng nhiệm vụ có quest league (A Call to Arms, Forged in Blood) chen giữa → quests.json giữ tên act 0 làm vách ngăn; game tự viết "Travel to <vùng>" khi việc ở vùng khác (không có trong ggpk).
