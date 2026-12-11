// Ba kiểu trong suốt "người làm": giống game, chữ trần, bảng speedrun. Không nhãn bo tròn, không thẻ bóng.
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CampaignPoE2
{
    public partial class Overlay
    {
        // Dữ liệu chung của một lần vẽ.
        (Zone z, string place, string task, Zone next, string warn) Now()
        {
            var z = _zones[_settings.Index];
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            int t = _progress.NextTask(_settings.Index);
            int me = _settings.CharLevel, area = _settings.AreaLevel;
            string warn = me > 0 && area > 0 && !_settings.InTown && area - me > 3 + me / 16 ? "Thấp cấp: dọn thêm quái" : null;
            return (z, $"{act.IndexOf(z) + 1}/{act.Count}", t < 0 ? null : z.Must[t],
                    _settings.Index + 1 < _zones.Count ? _zones[_settings.Index + 1] : null, warn);
        }

        TextBlock Clickable(TextBlock text, System.Action click)
        {
            text.Cursor = System.Windows.Input.Cursors.Hand;
            text.Background = Brushes.Transparent;
            text.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
            return text;
        }

        TextBlock Debt()
        {
            if (_settings.Debts.Count == 0) return null;
            int missed = _settings.Debts[^1];
            var text = Text($"Bỏ sót: {_zones[missed].Name}  (bấm để ẩn)", Warn, Body, FontWeights.SemiBold);
            return Clickable(text, () => { _progress.Dismiss(missed); Changed(); });
        }

        static string Reward((string label, string color, bool optional) m) => m.label + (m.optional ? " (tuỳ chọn)" : "");

        // 1. Kiểu game: chữ có chân, căn giữa, vạch vàng mảnh — giống bảng mô tả đồ của PoE.
        void RenderGame()
        {
            var (z, place, task, next, warn) = Now();
            TextElement.SetFontFamily(_body, new FontFamily("Palatino Linotype, Cambria"));
            _body.Margin = new Thickness(0, 6, 0, 10);

            void Center(TextBlock t, double top)
            {
                t.TextAlignment = TextAlignment.Center;
                t.Margin = new Thickness(24, top, 24, 0);
                _body.Children.Add(t);
            }
            void Rule()
            {
                var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
                fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 200, 170, 110), 0));
                fade.GradientStops.Add(new GradientStop(Color.FromRgb(200, 170, 110), 0.5));
                fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 200, 170, 110), 1));
                _body.Children.Add(new Border { Height = 1, Background = fade, Margin = new Thickness(0, 7, 0, 0) });
            }

            var soft = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            soft.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0));
            soft.GradientStops.Add(new GradientStop(Color.FromArgb(150, 0, 0, 0), 0.5));
            soft.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1));
            _frame.Background = soft;

            Center(Text($"{z.Name}  ·  {place}", "#D9B77A", Body + 4, FontWeights.Bold), 0);
            Rule();
            Center(Clickable(Text(task ?? "Xong vùng này", "#FFFFFF", Body + 4, FontWeights.Bold), TickNext), 8);
            foreach (var m in Guide.Marks(z)) Center(Text("◆ " + Reward(m) + " ◆", m.color, Body + 2, FontWeights.Bold), 6);
            if (z.Move != null) Center(Text(z.Move, "#C8C2B4", Body + 1), 8);
            if (warn != null) Center(Text(warn, Warn, Body + 1, FontWeights.Bold), 6);
            var debt = Debt();
            if (debt != null) Center(debt, 6);
            Rule();
            if (next != null) Center(Text("Kế tiếp: " + next.Name + string.Concat(Guide.Marks(next).Select(m => "  ◆ " + m.label)), "#A39C8C", Body), 6);
        }

        // 2. Tối giản: chỉ chữ, không nền, không ký hiệu; thứ bậc bằng cỡ chữ và màu.
        void RenderPlain()
        {
            var (z, place, task, next, warn) = Now();
            TextElement.SetFontFamily(_body, new FontFamily("Segoe UI"));
            _body.Margin = new Thickness(10, 8, 10, 10);

            _body.Children.Add(Text($"{z.Name.ToUpper()}   {place}", "#C7C7CC", Body, FontWeights.Bold));
            var big = Clickable(Text(task ?? "Xong vùng này", "#FFFFFF", Body + 6, FontWeights.Bold), TickNext);
            big.LineHeight = (Body + 6) * 1.3;
            Add(big, 6);
            foreach (var m in Guide.Marks(z)) Add(Text(Reward(m).ToUpper(), m.color, Body + 3, FontWeights.Black), 8);
            if (z.Move != null) Add(Text(z.Move, "#E5E5EA", Body + 1), 10);
            if (warn != null) Add(Text(warn.ToUpper(), Warn, Body + 1, FontWeights.Bold), 8);
            var debt = Debt();
            if (debt != null) Add(debt, 8);
            if (next != null) Add(Text("sau đó  " + next.Name, "#AEAEB2", Body), 12);
        }

        // 3. Speedrun: hàng ngang vuông vức, cột nhãn bên trái như bảng giờ của dân chạy nhanh.
        void RenderSplits()
        {
            var (z, place, task, next, warn) = Now();
            TextElement.SetFontFamily(_body, new FontFamily("Bahnschrift, Segoe UI"));
            _body.Margin = new Thickness(0, 4, 0, 6);

            void Row(string label, TextBlock value, string back, string labelColor = "#9A9AA0")
            {
                var key = Text(label, labelColor, Body - 1, FontWeights.SemiBold);
                key.Width = 52;
                key.Margin = new Thickness(10, 2, 0, 0);
                value.Margin = new Thickness(0, 0, 10, 0);
                var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
                DockPanel.SetDock(key, Dock.Left);
                row.Children.Add(key); row.Children.Add(value);
                _body.Children.Add(new Border { Child = row, Background = Brush(back), Margin = new Thickness(0, 0, 0, 1) });
            }
            const string Dark = "#99000000";

            var t = System.TimeSpan.FromSeconds(_settings.Seconds);
            var head = Text($"{z.Name}  {place}", "#FFFFFF", Body + 2, FontWeights.Bold);
            Row($"{(int)t.TotalHours}:{t.Minutes:00}", head, "#E6000000", "#7FE08A");
            Row("LÀM", Clickable(Text(task ?? "Xong vùng này", "#111111", Body + 3, FontWeights.Bold), TickNext), "#F2E3C27A", "#111111");
            foreach (var m in Guide.Marks(z)) Row("NHẬN", Text(Reward(m), m.color, Body + 2, FontWeights.Bold), Dark);
            if (z.Move != null) Row("ĐI", Text(z.Move, "#E5E5EA", Body + 1), Dark);
            if (warn != null) Row("CẤP", Text(warn, Warn, Body + 1, FontWeights.Bold), Dark);
            var debt = Debt();
            if (debt != null) Row("SÓT", debt, Dark);
            if (next != null) Row("TIẾP", Text(next.Name, "#C7C7CC", Body), Dark);
        }
    }
}
