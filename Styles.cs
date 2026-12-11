// Các kiểu nhỏ gọn để không vướng khi chơi: chỉ còn vùng, việc đang làm, thưởng, vùng kế.
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace CampaignPoE2
{
    public partial class Overlay
    {
        public static readonly string[] StyleNames = { "Thẻ đầy đủ", "Thẻ mini", "Chữ trong suốt", "Thanh ngang", "Kiểu game", "Tối giản", "Speedrun" };
        const int StyleCard = 0, StyleMini = 1, StyleText = 2, StyleBar = 3, StyleGame = 4, StylePlain = 5, StyleSplits = 6;

        FrameworkElement _bar, _shadow;
        Border _frame;
        StackPanel _root;

        public void SetStyle(int style)
        {
            _settings.Style = (style + StyleNames.Length) % StyleNames.Length;
            _askReset = false;
            Changed();
        }

        // Bật / tắt khung, bóng, thanh tiêu đề theo kiểu; trả về bề rộng bảng.
        double ApplyStyle()
        {
            int s = _settings.Style;
            _bar.Visibility = s == StyleCard ? Visibility.Visible : Visibility.Collapsed;
            bool bare = s == StyleText || s >= StyleGame;
            _body.ClearValue(TextElement.FontFamilyProperty);
            _shadow.Visibility = bare ? Visibility.Collapsed : Visibility.Visible;
            _frame.BorderThickness = new Thickness(bare ? 0 : 1);
            _root.Effect = bare ? new DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Color = Colors.Black, Opacity = 1 } : null;
            // Nền gần như vô hình để vẫn nắm kéo được bảng trong suốt.
            _frame.Background = bare ? Brush("#01000000") : null;
            return s switch
            {
                StyleMini => 270,
                StyleText => 350,
                StyleBar => 700,
                >= StyleGame => 350,
                _ => _settings.Collapsed ? 260 : _settings.PanelWidth,
            };
        }

        void RenderCompact()
        {
            switch (_settings.Style)
            {
                case StyleText: RenderText(); return;
                case StyleGame: Prepare(); RenderGame(); return;
                case StylePlain: Prepare(); RenderPlain(); return;
                case StyleSplits: Prepare(); RenderSplits(); return;
            }
            var z = _zones[_settings.Index];
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            bool wide = _settings.Style == StyleBar;
            string dim = Tertiary;
            _body.Visibility = Visibility.Visible;
            _progressBar.Visibility = _status.Visibility = Visibility.Collapsed;
            _body.Margin = wide ? new Thickness(12, 7, 12, 8) : new Thickness(12, 9, 12, 10);

            var title = Text("", Primary, Body + 1, FontWeights.SemiBold);
            title.Inlines.Add(new Run(z.Name));
            title.Inlines.Add(new Run($"  {act.IndexOf(z) + 1}/{act.Count}") { Foreground = Brush(dim), FontSize = Small, FontWeight = FontWeights.Normal });

            var marks = Text("", Primary, Small, FontWeights.SemiBold);
            foreach (var m in Guide.Marks(z))
                marks.Inlines.Add(new Run($"★ {m.label}{(m.optional ? " (tuỳ chọn)" : "")}   ") { Foreground = Brush(m.color) });

            int zone = _settings.Index, now = _progress.NextTask(zone);
            var circle = new Ellipse { Width = 11, Height = 11, StrokeThickness = 1.5, Stroke = Brush(Accent), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 7, 0) };
            var task = Text(now < 0 ? "Xong vùng này" : z.Must[now], now < 0 ? Good : Primary, Body);
            task.MaxWidth = wide ? 300 : double.PositiveInfinity;
            var row = new DockPanel();
            DockPanel.SetDock(circle, Dock.Left);
            row.Children.Add(circle); row.Children.Add(task);
            var tick = Press(row, TickNext);
            tick.ToolTip = "Bấm khi xong";

            var next = _settings.Index + 1 < _zones.Count ? _zones[_settings.Index + 1] : null;
            var then = Text(next == null ? "Hết chiến dịch" : $"Tiếp: {next.Name}", dim, Small);
            if (next != null)
                foreach (var m in Guide.Marks(next)) then.Inlines.Add(new Run("  ★") { Foreground = Brush(m.color) });

            var debt = _settings.Debts.Count == 0 ? null : Text($"Sót: {_zones[_settings.Debts[^1]].Name}", Warn, Small);
            if (debt != null)
            {
                int missed = _settings.Debts[^1];
                debt.Cursor = System.Windows.Input.Cursors.Hand;
                debt.MouseLeftButtonDown += (_, e) => { e.Handled = true; _progress.Dismiss(missed); Changed(); };
            }

            if (wide)
            {
                var line = new WrapPanel();
                void Put(FrameworkElement e)
                {
                    if (line.Children.Count > 0) line.Children.Add(new Border { Width = 1, Background = Brush(Hairline), Margin = new Thickness(10, 2, 10, 2) });
                    e.VerticalAlignment = VerticalAlignment.Center;
                    line.Children.Add(e);
                }
                Put(title);
                Put(tick);
                if (marks.Inlines.Count > 0) Put(marks);
                Put(then);
                if (debt != null) Put(debt);
                _body.Children.Add(line);
                return;
            }

            _body.Children.Add(title);
            if (marks.Inlines.Count > 0) _body.Children.Add(marks);
            Add(tick, 4);
            if (z.Move != null) Add(Text("→ " + z.Move, Secondary, Small), 4);
            Add(then, 4);
            if (debt != null) Add(debt, 2);
        }

        void Prepare()
        {
            _body.Visibility = Visibility.Visible;
            _progressBar.Visibility = _status.Visibility = Visibility.Collapsed;
        }

        // Bộ màu Catppuccin Mocha: tươi nhưng cùng độ sáng nên không chỏi nhau.
        const string White = "#FFFFFF", Mauve = "#CBA6F7", Yellow = "#F9E2AF", Teal = "#94E2D5", Blue = "#89B4FA",
                     Peach = "#FAB387", Green = "#A6E3A1", Base = "#E61E1E2E";

        // Đổi màu loại thưởng (Guide.Marks) sang màu tương ứng trong bộ.
        static string Mocha(string mark) => mark switch
        {
            "#FFD24A" => Yellow,
            "#7FE6FF" => "#89DCEB",
            "#A8CCFF" => Blue,
            "#FF9A7A" => Peach,
            "#FFF07A" => Yellow,
            "#FF9FB0" => "#F38BA8",
            "#AAB8FF" => "#B4BEFE",
            "#C9A0FF" => Mauve,
            "#FF9FE5" => "#F5C2E7",
            _ => mark,
        };

        // Nhãn đặc màu, chữ sẫm.
        Border Label(string text, string color, double size)
        {
            var label = Text(text, "#1E1E2E", size, FontWeights.Bold);
            label.Margin = new Thickness(10, 3, 10, 4);
            return new Border { Child = label, Background = Brush(color), CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left };
        }

        // Chữ trong suốt: chữ to, thoáng; chỉ việc đang làm có nền tối, thưởng là nhãn đặc màu.
        void RenderText()
        {
            var z = _zones[_settings.Index];
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            _body.Visibility = Visibility.Visible;
            _progressBar.Visibility = _status.Visibility = Visibility.Collapsed;
            _body.Margin = new Thickness(8, 8, 8, 10);

            var title = Text("", Mauve, Body + 5, FontWeights.Bold);
            title.Inlines.Add(new Run(z.Name));
            title.Inlines.Add(new Run($"   {act.IndexOf(z) + 1}/{act.Count}") { Foreground = Brush(Blue),FontSize = Body, FontWeight = FontWeights.Normal });
            _body.Children.Add(title);

            var marks = Guide.Marks(z);
            if (marks.Count > 0)
            {
                var pills = new WrapPanel();
                foreach (var m in marks)
                {
                    var pill = Label($"★  {m.label}{(m.optional ? " (tuỳ chọn)" : "")}", Mocha(m.color), Body + 1);
                    pill.Margin = new Thickness(0, 0, 8, 4);
                    pills.Children.Add(pill);
                }
                Add(pills, 8);
            }

            int zone = _settings.Index, now = _progress.NextTask(zone);
            var task = Text(now < 0 ? "✓ Xong vùng này" : z.Must[now], now < 0 ? Green : White, Body + 3, FontWeights.SemiBold);
            task.LineHeight = (Body + 3) * 1.4;
            task.Margin = new Thickness(11, 7, 11, 8);
            var strip = new Border { Child = task, BorderBrush = Brush(now < 0 ? Green : Yellow), BorderThickness = new Thickness(5, 0, 0, 0), CornerRadius = new CornerRadius(5) };
            var tick = Press(strip, TickNext, Brush(Base), 5);
            tick.ToolTip = "Bấm khi xong";
            Add(tick, 10);

            if (z.Move != null)
            {
                var move = Text("→  " + z.Move, Teal, Body + 1);
                move.LineHeight = (Body + 1) * 1.45;
                Add(move, 10);
            }

            int me = _settings.CharLevel, area = _settings.AreaLevel;
            if (me > 0 && area > 0 && !_settings.InTown && area - me > 3 + me / 16)
                Add(Label("⚠  Thấp cấp: dọn thêm quái", Peach, Body), 10);
            if (_settings.Debts.Count > 0)
            {
                int missed = _settings.Debts[^1];
                var debt = Label($"⚠  Sót: {_zones[missed].Name}   ✕", Peach, Body);
                debt.Cursor = System.Windows.Input.Cursors.Hand;
                debt.MouseLeftButtonDown += (_, e) => { e.Handled = true; _progress.Dismiss(missed); Changed(); };
                Add(debt, 10);
            }

            var next = _settings.Index + 1 < _zones.Count ? _zones[_settings.Index + 1] : null;
            var then = Text(next == null ? "Hết chiến dịch" : $"Tiếp: {next.Name}", Blue, Body);
            if (next != null)
                foreach (var m in Guide.Marks(next)) then.Inlines.Add(new Run("   ★ " + m.label) { Foreground = Brush(Mocha(m.color)), FontWeight = FontWeights.SemiBold });
            Add(then, 10);
        }
    }
}
