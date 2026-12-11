# Tự tích nhiệm vụ — phương án đã chốt (2026-12-11, chưa code)

## Dữ liệu (đã bóc từ `D:\Long\Game\Path of Exile 2\Content.ggpk`, máy này)
- `queststates`: Quest@0, Order@16 (giảm dần khi tiến), FlagsPresent@20 (list→`questflags`), Text@52, Message@61 = dòng mục tiêu trên bảng nhiệm vụ ("Slay the Bloated Miller" → "Enter town"). `quest`: Id@0, Act@8, Name@12.
- `npctextaudio`: Id@0, Text@16. Có lời lúc boss chết cho một số boss (`JamanraDeath`, `ClearfellGuardMillerDeath*`, `RenlyCountDead`…).
- Cách đọc: LibBundledGGPK3, `new BundledGGPK(stream, false, false)` rồi `Index.ParsePaths()` (true thì ném lỗi); file `data/balance/<tên>.datc64`; dòng cố định, sau mốc 8×0xBB là chuỗi UTF-16.
- `Client.txt` hiện chỉ có dòng tải game (chưa chơi): dạng dòng thoại `] Tên: câu` CHƯA kiểm chứng. `chat_language=en`.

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
