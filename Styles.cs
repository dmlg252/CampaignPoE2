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
        public static readonly string[] StyleNames = { "Thẻ đầy đủ", "Thẻ mini", "Chữ trong suốt", "Thanh ngang" };
        const int StyleCard = 0, StyleMini = 1, StyleText = 2, StyleBar = 3;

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
            _shadow.Visibility = s == StyleText ? Visibility.Collapsed : Visibility.Visible;
            _frame.BorderThickness = new Thickness(s == StyleText ? 0 : 1);
            _root.Effect = s == StyleText ? new DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Color = Colors.Black, Opacity = 1 } : null;
            return s switch
            {
                StyleMini => 270,
                StyleText => 290,
                StyleBar => 700,
                _ => _settings.Collapsed ? 260 : _settings.PanelWidth,
            };
        }

        void RenderCompact()
        {
            var z = _zones[_settings.Index];
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            bool bare = _settings.Style == StyleText, wide = _settings.Style == StyleBar;
            string dim = bare ? "#D8D8DC" : Tertiary;
            _body.Visibility = Visibility.Visible;
            _progressBar.Visibility = _status.Visibility = Visibility.Collapsed;
            _body.Margin = wide ? new Thickness(12, 7, 12, 8) : new Thickness(12, 9, 12, 10);

            var title = Text("", bare ? Accent : Primary, Body + 1, FontWeights.SemiBold);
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
            if (z.Move != null) Add(Text("→ " + z.Move, bare ? "#8FE3E8" : Secondary, Small), 4);
            Add(then, 4);
            if (debt != null) Add(debt, 2);
        }
    }
}
