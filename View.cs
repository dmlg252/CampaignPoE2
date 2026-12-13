// Giao diện duy nhất: chữ trong suốt đè lên game, màu Catppuccin Mocha.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CampaignPoE2
{
    public partial class Overlay
    {
        const double Edge = 10;

        // Các màu cùng độ sáng nên tươi mà không chỏi nhau.
        const string White = "#FFFFFF", Mauve = "#CBA6F7", Yellow = "#F9E2AF", Teal = "#94E2D5", Blue = "#89B4FA",
                     Peach = "#FAB387", Green = "#A6E3A1", Base = "#E61E1E2E";

        readonly StackPanel _body = new() { Margin = new Thickness(8, 8, 8, 10) };

        // Cỡ chữ theo cài đặt TextSize (mặc định 16 → chữ thân 13).
        double Body => _settings.TextSize - 3;

        // Mỗi màu chỉ tạo một lần rồi đóng băng: đỡ cấp phát lại mỗi lần vẽ.
        static readonly Dictionary<string, SolidColorBrush> Palette = new();
        static SolidColorBrush Brush(string hex)
        {
            if (Palette.TryGetValue(hex, out var brush)) return brush;
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return Palette[hex] = brush;
        }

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

        TextBlock Text(string text, string color, double size, FontWeight? weight = null) => new()
        {
            Text = text,
            Foreground = Brush(color),
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
        };

        // Ô bấm được: rê chuột thì sáng viền.
        static Border Press(UIElement content, Action click, Brush idle, double radius = 5)
        {
            var box = new Border { Child = content, Background = idle, CornerRadius = new CornerRadius(radius), Cursor = Cursors.Hand };
            box.MouseEnter += (_, _) => box.Background = Brush("#F2383850");
            box.MouseLeave += (_, _) => box.Background = idle;
            box.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
            return box;
        }

        static Border IconButton(string glyph, string tip, Action click)
        {
            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 11,
                Foreground = Brush(White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var box = Press(icon, click, Brush(Base));
            box.Width = box.Height = 24;
            box.Margin = new Thickness(4, 0, 0, 0);
            box.ToolTip = tip;
            return box;
        }

        Border _frame;
        StackPanel _buttons;

        bool OverButtons(int x, int y)
        {
            if (_buttons == null || !_buttons.IsVisible) return false;
            Point a = _buttons.PointToScreen(new Point()), b = _buttons.PointToScreen(new Point(_buttons.ActualWidth, _buttons.ActualHeight));
            return x >= a.X && x < b.X && y >= a.Y && y < b.Y;
        }

        // Đang bấm được thì có nền mờ và nút rõ; bình thường nút mờ cho đỡ vướng mắt.
        void ShowActive(bool active)
        {
            _frame.Background = active ? Brush("#8011111B") : Brushes.Transparent;
            if (_buttons != null) _buttons.Opacity = active ? 1 : 0.45;
        }

        UIElement BuildLayout()
        {
            // Viền tối quanh chữ vì không có nền.
            var outline = new DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Color = Colors.Black, Opacity = 1 };
            outline.Freeze();
            _body.Effect = outline;
            TextOptions.SetTextFormattingMode(_body, TextFormattingMode.Display);   // chữ nhỏ vẫn nét
            _frame = new Border { Margin = new Thickness(Edge), Background = Brushes.Transparent, CornerRadius = new CornerRadius(8), Child = _body };
            return _frame;
        }

        void Add(FrameworkElement element, double top)
        {
            element.Margin = new Thickness(0, top, 0, 0);
            _body.Children.Add(element);
        }

        // Nhãn đặc màu, chữ sẫm.
        Border Label(string text, string color, double size)
        {
            var label = Text(text, "#1E1E2E", size, FontWeights.Bold);
            label.Margin = new Thickness(10, 3, 10, 4);
            return new Border { Child = label, Background = Brush(color), CornerRadius = new CornerRadius(5), HorizontalAlignment = HorizontalAlignment.Left };
        }

        // Tên vùng bên trái, nút lùi / tiến / thu gọn / ✕ bên phải.
        void TitleRow(Zone z)
        {
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            var title = Text("", Mauve, Body + 3, FontWeights.Bold);
            title.Inlines.Add(new Run(z.Name));
            title.Inlines.Add(new Run($"   Act {z.Act} · {act.IndexOf(z) + 1}/{act.Count}") { Foreground = Brush(Blue), FontSize = Body, FontWeight = FontWeights.Normal });
            title.VerticalAlignment = VerticalAlignment.Center;

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            buttons.Children.Add(IconButton("\uE7C2", "Giữ và kéo để di chuyển", Drag));
            buttons.Children.Add(IconButton("", "Vùng trước", () => Go(_settings.Index - 1)));
            buttons.Children.Add(IconButton("", "Vùng sau", () => Go(_settings.Index + 1)));
            buttons.Children.Add(IconButton(_settings.Collapsed ? "" : "", _settings.Collapsed ? "Mở rộng" : "Thu gọn", ToggleCollapsed));
            buttons.Children.Add(IconButton("", "Thu về khay", HideToTray));

            buttons.Opacity = _peek || _hover && !_settings.Locked ? 1 : 0.45;
            // Chữ nhỏ thì nút nhỏ theo, để tên vùng còn chỗ.
            double scale = Math.Min(1, _settings.TextSize / 16);
            buttons.LayoutTransform = new ScaleTransform(scale, scale);
            _buttons = buttons;

            var row = new DockPanel();
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons); row.Children.Add(title);
            _body.Children.Add(row);
        }

        public void Render()
        {
            Width = _settings.PanelWidth + 2 * Edge;
            _body.Children.Clear();
            var z = _zones[_settings.Index];
            TitleRow(z);
            if (_settings.Collapsed) return;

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

            // Việc đang làm: bấm khi xong.
            // Vùng có nhiều việc thì hiện hết: việc đã xong mờ + ✓, việc kế tiếp viền vàng. Bấm một việc để tích / bỏ tích.
            int t = _progress.NextTask(_settings.Index);
            for (int i = 0; i < z.Must.Length; i++)
            {
                int ti = i;
                bool done = _progress.IsDone(_settings.Index, ti), cur = ti == t;
                bool several = z.Must.Length > 1;
                // Nhiều việc: đánh số theo thứ tự; việc xong ✓ + gạch, việc kế tiếp ▶ màu vàng.
                var task = Text("", done ? Green : cur ? Yellow : White, Body + 1, cur || !several ? FontWeights.SemiBold : FontWeights.Normal);
                if (!several) task.Inlines.Add(new Run(done ? "✓ Xong vùng này" : z.Must[ti]));
                else
                {
                    task.Inlines.Add(new Run(done ? "✓ " : cur ? $"▶ {ti + 1}. " : $"{ti + 1}. ") { FontWeight = FontWeights.Bold });
                    var run = new Run(z.Must[ti]);
                    if (done) run.TextDecorations = TextDecorations.Strikethrough;
                    task.Inlines.Add(run);
                }
                if (done && several) task.Opacity = 0.6;
                else if (several && !cur) task.Opacity = 0.85;
                task.LineHeight = (Body + 1) * 1.45;
                task.Margin = new Thickness(10, 5, 10, 6);
                var strip = new Border { Child = task, BorderBrush = Brush(done ? Green : cur ? Yellow : Base), BorderThickness = new Thickness(5, 0, 0, 0), CornerRadius = new CornerRadius(5) };
                var tick = Press(strip, () => { _progress.Toggle(_settings.Index, ti); Changed(); }, Brush("#401E1E2E"));
                tick.ToolTip = done ? "Bấm để bỏ tích" : "Bấm khi xong";
                Add(tick, ti == 0 ? 10 : 5);
            }

            if (z.Move != null)
            {
                var move = Text("→  " + z.Move, Teal, Body);
                move.LineHeight = Body * 1.5;
                Add(move, 10);
            }

            if (_settings.ShowOptional)
                foreach (var s in z.Optional) Add(Text("○  " + s, White, Body), 6);

            // Thấp cấp hơn vùng quá ngưỡng thì game giảm XP.
            int me = _settings.CharLevel, area = _settings.AreaLevel;
            if (me > 0 && area > 0 && !_settings.InTown && area - me > 3 + me / 16)
                Add(Label("⚠  Thấp cấp: dọn thêm quái", Peach, Body), 10);

            if (_settings.Debts.Count > 0)
            {
                int missed = _settings.Debts[^1];
                var debt = Label($"⚠  Sót: {_zones[missed].Name}   ✕", Peach, Body);
                debt.Cursor = Cursors.Hand;
                debt.MouseLeftButtonDown += (_, e) => { e.Handled = true; _progress.Dismiss(missed); Changed(); };
                Add(debt, 10);
            }

            var next = _settings.Index + 1 < _zones.Count ? _zones[_settings.Index + 1] : null;
            var then = Text(next == null ? "Hết chiến dịch" : $"Tiếp: {next.Name}", Blue, Body);
            if (next != null)
                foreach (var m in Guide.Marks(next)) then.Inlines.Add(new Run("   ★ " + m.label) { Foreground = Brush(Mocha(m.color)), FontWeight = FontWeights.SemiBold });
            Add(then, 10);

            if (_warning.Length > 0) Add(Text(_warning, Peach, Body - 1), 6);
        }
    }
}
