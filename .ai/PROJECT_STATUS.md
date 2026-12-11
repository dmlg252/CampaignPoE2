# Trạng thái (2026-12-10)
- Xong: overlay Act 1–4, ô tích + hỏi "xong chưa", lộ trình di chuyển, bám cửa sổ game, tự nhận vùng; selftest PASS.
- Log thật (máy `o`, `D:\Game\Grinding Gear Games\Path of Exile 2\logs\Client.txt`): `[SCENE] Set Source [Clearfell]` đúng định dạng; mới thấy tên Clearfell.
- Tiếp: người dùng chơi thử, báo vùng nào không tự nhảy / chỉ đường sai.
- (2026-12-11) Xong: đồng bộ từ log (vùng/cấp/thưởng), tự tích khi sang vùng, giao diện bám game kiểu quest tracker, mẹo rush; selftest PASS, đã xem cạnh game (town Act 1). Không dùng Hide()/Show() (cửa sổ co còn 160x28).
- Còn mở: chưa thử tự nhảy khi chơi thật tiếp; định dạng log nhận Weapon Set/Spirit/Life chưa thấy thật (mới thấy Cold Resistance); chơi tổ đội thì cấp có thể lẫn của bạn.
- (2026-12-11) Công khai: github.com/dmlg252/CampaignPoE2, release v1.0.0. Bản mới: `release.ps1` rồi `gh release create`.
- (2026-12-11) v1.1.0: nút thu gọn (Ctrl+Alt+M), ẩn theo khi thu nhỏ/tắt game (đã thử với cửa sổ game giả; tiêu đề cửa sổ có "(ẩn)" khi đang ẩn).
- (2026-12-11) v1.1.1: chỉ hiện overlay khi có game (trước đó mở app mà chưa mở game thì vẫn hiện). Tiêu đề cửa sổ có "(ẩn)" khi ẩn, dùng để kiểm tra.
