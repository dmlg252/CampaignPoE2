// Giao diện bảng: kiểu thẻ tối của macOS — chữ phân cấp, đường kẻ mảnh, một màu nhấn.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace CampaignPoE2
{
    public partial class Overlay
    {
        const double Gutter = 10;   // chừa chỗ cho bóng đổ
        const string Primary = "#F5F5F7", Secondary = "#AEAEB2", Tertiary = "#7C7C82";
        const string Accent = "#E8C27A", Warn = "#FF9F0A", Good = "#63DA7C", Hairline = "#1CFFFFFF";

        readonly TextBlock _meta = new();
        readonly Grid _progressBar = new() { Height = 2 };

        // Cỡ chữ theo cài đặt TextSize (mặc định 16 → chữ thân 13).
        double Body => _settings.TextSize - 3;
        double Small => _settings.TextSize - 4.5;

        // Mỗi màu chỉ tạo một lần rồi đóng băng: đỡ cấp phát lại mỗi lần vẽ.
        static readonly Dictionary<string, SolidColorBrush> Palette = new();
        static SolidColorBrush Brush(string hex)
        {
            if (Palette.TryGetValue(hex, out var brush)) return brush;
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return Palette[hex] = brush;
        }
        static SolidColorBrush Tint(string hex, byte alpha)
        {
            var c = Brush(hex).Color;
            return Brush($"#{alpha:X2}{c.R:X2}{c.G:X2}{c.B:X2}");
        }

        TextBlock Text(string text, string color, double size, FontWeight? weight = null) => new()
        {
            Text = text,
            Foreground = Brush(color),
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            TextWrapping = TextWrapping.Wrap,
        };

        // Ô bấm được: không viền, rê chuột mới sáng nền.
        static Border Press(UIElement content, Action click, Brush idle = null, double radius = 6)
        {
            idle ??= Brushes.Transparent;
            var box = new Border { Child = content, Background = idle, CornerRadius = new CornerRadius(radius), Cursor = Cursors.Hand };
            box.MouseEnter += (_, _) => box.Background = Brush("#22FFFFFF");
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
                FontSize = 10,
                Foreground = Brush(Secondary),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var box = Press(icon, click);
            box.Width = box.Height = 22;
            box.ToolTip = tip;
            return box;
        }

        Border Pill(string text, Action click)
        {
            var label = Text(text, Primary, Small);
            label.Margin = new Thickness(9, 2, 9, 3);
            var pill = Press(label, click, Brush("#18FFFFFF"), 9);
            pill.Margin = new Thickness(0, 0, 6, 0);
            return pill;
        }

        UIElement BuildLayout()
        {
            var bar = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll, Margin = new Thickness(14, 8, 8, 6) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(buttons, Dock.Right);
            buttons.Children.Add(IconButton("", "Vùng trước", () => Go(_settings.Index - 1)));
            buttons.Children.Add(IconButton("", "Vùng sau", () => Go(_settings.Index + 1)));
            buttons.Children.Add(IconButton("", "Reset", () => { _askReset = !_askReset; Render(); }));
            _fullOnly.AddRange(buttons.Children.Cast<UIElement>());
            var fold = IconButton("", "Thu gọn / mở rộng", ToggleCollapsed);
            _fold = (TextBlock)fold.Child;
            buttons.Children.Add(fold);
            buttons.Children.Add(IconButton("", "Thu về khay", HideToTray));
            bar.Children.Add(buttons);
            _header.Foreground = Brush(Secondary); _header.FontSize = Small; _header.FontWeight = FontWeights.SemiBold;
            _header.VerticalAlignment = VerticalAlignment.Center; _header.TextTrimming = TextTrimming.CharacterEllipsis;
            bar.Children.Add(_header);
            bar.MouseLeftButtonDown += (_, _) => Drag();

            _body.Margin = new Thickness(14, 10, 14, 12);
            _status.Foreground = Brush(Warn); _status.FontSize = Small; _status.TextWrapping = TextWrapping.Wrap;
            _status.Margin = new Thickness(14, 0, 14, 10);
            _meta.Foreground = Brush(Tertiary); _meta.FontSize = Small;

            var root = _root = new StackPanel();
            _bar = bar;
            root.Children.Add(bar); root.Children.Add(_progressBar); root.Children.Add(_body); root.Children.Add(_status);

            byte a = (byte)(Math.Clamp(0.72 + _settings.Shade * 0.45, 0.6, 0.97) * 255);
            // Bóng đổ nằm ở lớp riêng phía sau để chữ không bị làm nhoè.
            var card = new Grid { Margin = new Thickness(Gutter) };
            var shadow = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(a, 28, 28, 30)),
                Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Color = Colors.Black, Opacity = 0.5 },
            };
            _shadow = shadow;
            card.Children.Add(shadow);
            _frame = new Border { CornerRadius = new CornerRadius(12), BorderBrush = Brush("#2EFFFFFF"), BorderThickness = new Thickness(1), Child = root };
            // Kiểu gọn không có thanh tiêu đề: kéo ở đâu trên bảng cũng được.
            _frame.MouseLeftButtonDown += (_, _) => { if (_settings.Style != StyleCard) Drag(); };
            card.Children.Add(_frame);
            return card;
        }

        void Header()
        {
            var z = _zones[_settings.Index];
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            int at = act.IndexOf(z) + 1;
            _header.Text = _settings.Collapsed ? z.Name : $"ACT {z.Act}   {at} / {act.Count}";

            _meta.Text = Meta();
            _progressBar.ColumnDefinitions.Clear(); _progressBar.Children.Clear();
            _progressBar.Background = Brush(Hairline);
            _progressBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(at, GridUnitType.Star) });
            _progressBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(act.Count - at, GridUnitType.Star) });
            _progressBar.Children.Add(new Rectangle { Fill = Brush(Accent) });
        }

        string Meta()
        {
            var t = TimeSpan.FromSeconds(_settings.Seconds);
            return string.Join("  ·  ", new[]
            {
                _settings.CharLevel > 0 ? $"Lv {_settings.CharLevel}" : null,
                _settings.AreaLevel > 0 && !_settings.InTown ? $"Vùng {_settings.AreaLevel}" : null,
                _settings.Seconds > 0 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : null,
                _settings.Locked ? "Đã khoá chuột" : null,
            }.Where(s => s != null));
        }

        string RunClock()
        {
            var t = TimeSpan.FromSeconds(_settings.Seconds);
            return $"{(int)t.TotalHours}:{t.Minutes:00}";
        }

        // Mỗi giây chỉ đổi đúng dòng đồng hồ, không dựng lại bảng.
        void UpdateClock()
        {
            if (_settings.Style == StyleCard) _meta.Text = Meta();
            else if (_settings.Style == StyleSplits && _clock != null) _clock.Text = RunClock();
        }

        public void Render()
        {
            var z = _zones[_settings.Index];
            Header();
            bool small = _settings.Collapsed;
            Width = ApplyStyle() + 2 * Gutter;
            foreach (var b in _fullOnly) b.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            _fold.Text = small ? "" : "";
            _body.Visibility = _progressBar.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            _body.Children.Clear();
            if (_settings.Style != StyleCard) { RenderCompact(); return; }
            _body.Margin = new Thickness(14, 10, 14, 12);
            if (_askReset) ResetChoice();
            Missed();

            // 1. Đang ở đâu, đi đâu, được gì.
            _body.Children.Add(Text(z.Name, z.Skippable ? Secondary : Primary, _settings.TextSize + 2, FontWeights.SemiBold));
            if (_meta.Text.Length > 0) _body.Children.Add(_meta);
            if (z.Skippable) _body.Children.Add(Text("Bỏ qua được khi rush", Tertiary, Small));
            if (z.Move != null) Add(Text(z.Move, Secondary, Body), 4);
            RewardBadges(z);
            var plain = z.Reward.Where(r => Guide.Marks(new Zone { Reward = new[] { r } }).Count == 0).ToList();
            if (plain.Count > 0) Add(Text("Nhận: " + string.Join(", ", plain), Tertiary, Small), 4);
            Level();

            // 2. Việc phải làm.
            TaskList(z);

            // 3. Việc tuỳ chọn.
            if (z.Optional.Length > 0) Optional(z);

            // 4. Sau đó đi đâu.
            Footer(z);

            _status.Text = ((_log.Path == null ? "Chưa thấy log game — mở PoE2 sẽ tự nhận" : "") + _warning).Trim();
            _status.Visibility = small || _status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void Add(FrameworkElement element, double top)
        {
            element.Margin = new Thickness(0, top, 0, 0);
            _body.Children.Add(element);
        }

        // Thưởng quan trọng của vùng: nhãn màu nhạt, mỗi loại một màu.
        void RewardBadges(Zone z)
        {
            var marks = Guide.Marks(z);
            if (marks.Count == 0) return;
            var row = new WrapPanel();
            foreach (var (label, color, optional) in marks)
            {
                var text = Text($"★ {label}{(optional ? " · tuỳ chọn" : "")}", color, Small, FontWeights.SemiBold);
                text.Margin = new Thickness(8, 2, 8, 3);
                row.Children.Add(new Border { Child = text, Background = Tint(color, 0x2A), CornerRadius = new CornerRadius(9), Margin = new Thickness(0, 0, 6, 4) });
            }
            Add(row, 8);
        }

        // Chỉ hiện việc còn lại, gom trong một khung; việc kế tiếp được tô nhấn.
        void TaskList(Zone z)
        {
            var list = new StackPanel();
            int zone = _settings.Index, now = _progress.NextTask(zone);
            for (int t = 0; t < z.Must.Length; t++)
            {
                if (_progress.IsDone(zone, t)) continue;
                int task = t;
                if (list.Children.Count > 0) list.Children.Add(new Border { Height = 1, Background = Brush(Hairline), Margin = new Thickness(34, 0, 0, 0) });
                var circle = new Ellipse
                {
                    Width = 14, Height = 14, StrokeThickness = 1.5,
                    Stroke = Brush(t == now ? Accent : "#66666C"),
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 2, 10, 0),
                };
                var text = Text(z.Must[t], t == now ? Primary : Secondary, Body, t == now ? FontWeights.SemiBold : null);
                text.Margin = new Thickness(0, 0, 8, 0);
                var row = new DockPanel { Margin = new Thickness(0, 6, 0, 7) };
                DockPanel.SetDock(circle, Dock.Left);
                row.Children.Add(circle); row.Children.Add(text);
                var press = Press(row, () => { _progress.Toggle(zone, task); Changed(); }, t == now ? Tint(Accent, 0x1C) : null, 8);
                press.ToolTip = "Bấm khi xong";
                list.Children.Add(press);
            }
            if (list.Children.Count == 0)
            {
                var done = Text("✓  Xong vùng này", Good, Body, FontWeights.SemiBold);
                done.Margin = new Thickness(10, 7, 10, 8);
                list.Children.Add(done);
            }
            Add(new Border { Child = list, Background = Brush("#0DFFFFFF"), CornerRadius = new CornerRadius(8) }, 10);
        }

        void Optional(Zone z)
        {
            var head = Text($"{(_settings.ShowOptional ? "▾" : "▸")}  Tuỳ chọn · {z.Optional.Length}", Tertiary, Small, FontWeights.SemiBold);
            head.Margin = new Thickness(2, 2, 6, 3);
            var toggle = Press(head, () => { _settings.ShowOptional = !_settings.ShowOptional; Changed(); });
            toggle.HorizontalAlignment = HorizontalAlignment.Left;
            Add(toggle, 6);
            if (!_settings.ShowOptional) return;
            foreach (var s in z.Optional)
            {
                var text = Text(s, Secondary, Small);
                text.Margin = new Thickness(14, 1, 0, 1);
                _body.Children.Add(text);
            }
        }

        void Footer(Zone z)
        {
            Add(new Border { Height = 1, Background = Brush(Hairline) }, 10);
            var next = _settings.Index + 1 < _zones.Count ? _zones[_settings.Index + 1] : null;
            var line = Text("", Primary, Body);
            if (next == null) line.Text = "Hết chiến dịch — chúc farm vui.";
            else
            {
                line.Inlines.Add(new Run("Tiếp  ") { Foreground = Brush(Tertiary) });
                line.Inlines.Add(new Run((next.Act != z.Act ? $"Act {next.Act} · " : "") + next.Name));
                foreach (var m in Guide.Marks(next))
                    line.Inlines.Add(new Run("   ★ " + m.label) { Foreground = Brush(m.color), FontSize = Small });
            }
            Add(line, 8);
            var tip = Guide.Tip(_settings.CharLevel, _settings.InTown);
            if (tip != null) Add(Text(tip, Tertiary, Small), 4);
        }

        // ↺: chọn làm lại act đang đứng hay cả chiến dịch (bước chọn này chống bấm nhầm).
        void ResetChoice()
        {
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            var ask = Text("Làm lại:", Warn, Small);
            ask.Margin = new Thickness(0, 2, 8, 0);
            row.Children.Add(ask);
            row.Children.Add(Pill($"Act {_zones[_settings.Index].Act}", () => Reset(true)));
            row.Children.Add(Pill("Toàn bộ", () => Reset(false)));
            row.Children.Add(Pill("Huỷ", () => { _askReset = false; Render(); }));
            _body.Children.Add(row);
        }

        // Cảnh báo cấp: lệch quá ngưỡng thì game giảm XP. 1 = thấp cấp, -1 = dư cấp, 0 = ổn.
        int LevelGap
        {
            get
            {
                int me = _settings.CharLevel, area = _settings.AreaLevel;
                if (me <= 0 || area <= 0 || _settings.InTown) return 0;
                int safe = 3 + me / 16;
                return area - me > safe ? 1 : me - area > safe ? -1 : 0;
            }
        }

        void Level()
        {
            if (LevelGap > 0) Add(Text("Thấp cấp hơn vùng nhiều: dọn thêm quái", Warn, Small, FontWeights.SemiBold), 6);
            else if (LevelGap < 0) Add(Text("Dư cấp: chạy thẳng, khỏi giết quái", Good, Small), 6);
        }

        // Đã đi qua mà chưa thấy nhận thưởng / bỏ sót vùng → nhắc tối đa 2 dòng, bấm để ẩn.
        void Missed()
        {
            foreach (int zone in Enumerable.Reverse(_settings.Debts).Take(2))
            {
                var bonus = Guide.Bonuses(_zones[zone]).Where(b => !_progress.Earned(zone, b.label)).Select(b => b.label).ToList();
                var what = bonus.Count > 0 ? string.Join(", ", bonus) : "chưa làm";
                var text = Text($"Sót ở {_zones[zone].Name}: {what}", Warn, Small);
                text.Margin = new Thickness(9, 3, 9, 4);
                var close = Text("✕", Warn, Small);
                close.Margin = new Thickness(0, 3, 9, 0);
                var row = new DockPanel();
                DockPanel.SetDock(close, Dock.Right);
                row.Children.Add(close); row.Children.Add(text);
                var press = Press(row, () => { _progress.Dismiss(zone); Changed(); }, Tint(Warn, 0x1E), 8);
                press.ToolTip = "Bấm để ẩn";
                press.Margin = new Thickness(0, 0, 0, 6);
                _body.Children.Add(press);
            }
        }
    }
}
