// Cửa sổ overlay: luôn nổi trên game, không cướp focus, có phím tắt toàn cục.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace CampaignPoE2
{
    public class Overlay : Window
    {
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const uint MOD_ALT = 1, MOD_CONTROL = 2;
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

        readonly List<Zone> _zones;
        readonly Settings _settings;
        readonly string _settingsPath;
        readonly LogTail _log = new();
        readonly StackPanel _body = new();
        readonly TextBlock _header = new();
        readonly TextBlock _status = new();
        readonly List<(Key key, string label, Action run)> _hotkeys;
        readonly Progress _progress;
        IntPtr _hwnd;
        Forms.NotifyIcon _tray;
        IntPtr _game;
        bool _userHidden, _dragging, _shown, _askReset;
        readonly List<UIElement> _fullOnly = new();
        TextBlock _fold;
        uint _gamePid;
        [StructLayout(LayoutKind.Sequential)] struct Rect32 { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point32 p);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Point32 { public int X, Y; }
        string _warning = "";
        int _tick;

        public Overlay(List<Zone> zones, Settings settings, string settingsPath)
        {
            _zones = zones; _settings = settings; _settingsPath = settingsPath;
            _progress = new Progress(zones, settings);

            Title = "CampaignPoE2";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height;
            Width = settings.PanelWidth; Opacity = 0;   // Follow() cho hiện khi thấy game FontFamily = new FontFamily("Segoe UI"); FontSize = settings.TextSize;
            Left = settings.Left; Top = settings.Top;
            // Màn hình đổi → kéo cửa sổ về vùng nhìn thấy.
            if (Left < SystemParameters.VirtualScreenLeft || Left > SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 50) Left = 20;
            if (Top < SystemParameters.VirtualScreenTop || Top > SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 50) Top = 200;

            _hotkeys = new()
            {
                (Key.Right, "→ tiếp", () => Go(_settings.Index + 1)),
                (Key.Left, "← lùi", () => Go(_settings.Index - 1)),
                (Key.Down, "↓ act sau", () => GoAct(1)),
                (Key.Up, "↑ act trước", () => GoAct(-1)),
                (Key.Enter, "Enter tích việc", TickNext),
                (Key.O, "O tuỳ chọn", () => { _settings.ShowOptional = !_settings.ShowOptional; Render(); }),
                (Key.L, "L khoá chuột", () => SetLocked(!_settings.Locked)),
                (Key.H, "H ẩn/hiện", ToggleHidden),
                (Key.M, "M thu gọn", ToggleCollapsed),
            };

            Content = BuildLayout();
            Render();

            SourceInitialized += (_, _) => OnReady();
            Closed += (_, _) => OnClosedCleanup();
        }

        UIElement BuildLayout()
        {
            var bar = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(buttons, Dock.Right);
            buttons.Children.Add(Button("◀", () => Go(_settings.Index - 1)));
            buttons.Children.Add(Button("▶", () => Go(_settings.Index + 1)));
            buttons.Children.Add(Button("↺", () => { _askReset = !_askReset; Render(); }));
            _fullOnly.AddRange(buttons.Children.Cast<UIElement>());
            var fold = Button("—", ToggleCollapsed);
            _fold = (TextBlock)fold.Child;
            buttons.Children.Add(fold);
            buttons.Children.Add(Button("✕", HideToTray));
            bar.Children.Add(buttons);
            _header.TextWrapping = TextWrapping.Wrap; _header.Foreground = Brush("#C9B38A"); _header.FontSize = _settings.TextSize - 1;
            _header.Margin = new Thickness(8, 3, 4, 2); _header.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(_header);
            bar.MouseLeftButtonDown += (_, _) => Drag();

            _body.Margin = new Thickness(8, 0, 8, 6);
            _status.Foreground = Brush("#FF9F6B"); _status.FontSize = _settings.TextSize - 2;
            _status.Margin = new Thickness(8, 0, 8, 4); _status.TextWrapping = TextWrapping.Wrap;

            var root = new StackPanel { Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 1, Color = Colors.Black, Opacity = 1 } };
            root.Children.Add(bar); root.Children.Add(_body); root.Children.Add(_status);
            // Nền mờ dần sang phải, giống bảng nhiệm vụ trong game.
            byte a = (byte)(Math.Clamp(_settings.Shade, 0.05, 1) * 255);
            var box = new Border
            {
                Background = new LinearGradientBrush(Color.FromArgb(a, 8, 8, 10), Color.FromArgb((byte)(a / 3), 8, 8, 10), 0),
                BorderBrush = Brush("#99E8C27A"),
                BorderThickness = new Thickness(2, 0, 0, 0),
                Child = root,
            };
            return box;
        }

        // Kéo thả: nhớ vị trí theo tỉ lệ cửa sổ game.
        void Drag()
        {
            _dragging = true;
            DragMove();
            _dragging = false;
            _settings.Left = Left; _settings.Top = Top;
            if (GameArea(out var origin, out var size) && GetWindowRect(_hwnd, out var me))
            {
                _settings.AnchorX = (me.Left - origin.X) / (double)size.Right;
                _settings.AnchorY = (me.Top - origin.Y) / (double)size.Bottom;
            }
            Save();
        }

        void ToggleHidden() { if (_peek) SetPeek(false); else { _userHidden = !_userHidden; Follow(); } }

        // Xem bảng dù chưa mở game (bấm icon khay). Đang xem thì luôn bấm chuột được, kể cả khi đã khoá.
        bool _peek;
        void SetPeek(bool peek)
        {
            _peek = peek;
            if (peek) _userHidden = false;   // HideToTray gọi SetPeek(false) nên vẫn giữ trạng thái ẩn
            ApplyMouse();
            Follow();
        }

        // Nút ✕: chỉ thu về khay, thoát hẳn bằng menu khay.
        bool _toldTray;
        void HideToTray()
        {
            _userHidden = true;
            SetPeek(false);
            if (_toldTray) return;
            _toldTray = true;
            _tray?.ShowBalloonTip(4000, "CampaignPoE2", "Đã thu về khay. Bấm icon để mở lại; chuột phải → Thoát để tắt hẳn.", Forms.ToolTipIcon.Info);
        }

        void ApplyMouse()
        {
            int style = GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            SetWindowLong(_hwnd, GWL_EXSTYLE, _settings.Locked && !_peek ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT);
        }

        static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex);

        // Mọi thứ bấm được đều là một ô có viền vàng, rê chuột thì sáng lên.
        static Border Chip(UIElement content, Action click, bool strong = false)
        {
            var idle = Brush(strong ? "#66E8A93C" : "#33FFFFFF");
            var box = new Border
            {
                Child = content,
                Background = idle,
                Cursor = Cursors.Hand,
                BorderBrush = Brush(strong ? "#FFFFC857" : "#99E8C27A"),
                BorderThickness = new Thickness(strong ? 2 : 1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 2, 6, 3),
                Margin = new Thickness(0, 2, 4, 2),
            };
            box.MouseEnter += (_, _) => box.Background = Brush("#99E8A93C");
            box.MouseLeave += (_, _) => box.Background = idle;
            box.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
            return box;
        }

        static Border Button(string text, Action click) =>
            Chip(new TextBlock { Text = text, Foreground = Brushes.White }, click);

        DockPanel Line(string mark, string text, string color, bool bold = false)
        {
            var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
            var bullet = new TextBlock { Text = mark, Width = 16, Foreground = Brush(color) };
            DockPanel.SetDock(bullet, Dock.Left);
            row.Children.Add(bullet);
            row.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Brush(color), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal });
            _body.Children.Add(row);
            return row;
        }

        void ToggleCollapsed() { _settings.Collapsed = !_settings.Collapsed; _askReset = false; Changed(); }

        void Header()
        {
            var z = _zones[_settings.Index];
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            var t = TimeSpan.FromSeconds(_settings.Seconds);
            if (_settings.Collapsed) { _header.Text = $"{z.Name} · {act.IndexOf(z) + 1}/{act.Count}"; return; }
            _header.Text = $"{(_settings.Locked ? "🔒 " : "")}Act {z.Act} · {act.IndexOf(z) + 1}/{act.Count}"
                + (_settings.CharLevel > 0 ? $" · Lv {_settings.CharLevel}" : "")
                + (_settings.AreaLevel > 0 && !_settings.InTown ? $"/vùng {_settings.AreaLevel}" : "")
                + (_settings.Seconds > 0 ? $" · {(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : "");
        }

        public void Render()
        {
            var z = _zones[_settings.Index];
            Header();
            bool small = _settings.Collapsed;
            Width = small ? 260 : _settings.PanelWidth;
            foreach (var b in _fullOnly) b.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            _fold.Text = small ? "▢" : "—";
            _body.Visibility = small ? Visibility.Collapsed : Visibility.Visible;
            _body.Children.Clear();
            if (_askReset) ResetChoice();
            Missed();
            _body.Children.Add(new TextBlock
            {
                Text = z.Name + (z.Skippable ? "  (bỏ qua được)" : ""),
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush(z.Skippable ? "#9A9A9A" : "#E8C27A"),
                FontSize = _settings.TextSize + 3,
                FontWeight = FontWeights.Bold,
            });
            RewardBadges(z);
            // Chỉ hiện việc còn lại; việc kế tiếp nổi bật nhất.
            int now = _progress.NextTask(_settings.Index);
            for (int t = 0; t < z.Must.Length; t++)
                if (!_progress.IsDone(_settings.Index, t)) Task(_settings.Index, t, t == now);
            if (now < 0) Line("✔", "Xong vùng này", "#7FD48A");
            if (z.Move != null) Line("➜", z.Move, "#8FE3E8");
            foreach (var s in z.Reward) Line("★", s, "#FFD24A");
            Level();
            if (_settings.ShowOptional) foreach (var s in z.Optional) Line("○", s, "#8FB8D8");
            if (z.Optional.Length > 0)
            {
                var toggle = Button(_settings.ShowOptional ? "▴ Ẩn việc tuỳ chọn" : $"▾ Xem {z.Optional.Length} việc tuỳ chọn",
                    () => { _settings.ShowOptional = !_settings.ShowOptional; Changed(); });
                toggle.HorizontalAlignment = HorizontalAlignment.Left;
                _body.Children.Add(toggle);
            }
            var tip = Guide.Tip(_settings.CharLevel, _settings.InTown);
            if (tip != null) Line("💡", tip, "#B9C9A0");

            var next = _settings.Index + 1 < _zones.Count ? _zones[_settings.Index + 1] : null;
            _body.Children.Add(new TextBlock
            {
                Text = next == null ? "Hết chiến dịch — chúc farm vui." : $"Tiếp: {(next.Act != z.Act ? $"[Act {next.Act}] " : "")}{next.Name}"
                    + string.Concat(Guide.Marks(next).Select(m => $"  ★ {m.label}")),
                Foreground = Brush("#7FD48A"),
                Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
            _status.Text = ((_log.Path == null ? "Chưa thấy log game (mở PoE2 sẽ tự nhận)" : "") + _warning).Trim();
            _status.Visibility = small || _status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        // Thưởng quan trọng của vùng: nhãn màu đặc, mỗi loại một màu.
        void RewardBadges(Zone z)
        {
            var marks = Guide.Marks(z);
            if (marks.Count == 0) return;
            var row = new WrapPanel();
            foreach (var (label, color, optional) in marks)
                row.Children.Add(new Border
                {
                    Background = Brush(color),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(6, 1, 6, 2),
                    Margin = new Thickness(0, 2, 4, 2),
                    Child = new TextBlock { Text = $"★ {label}{(optional ? " (tuỳ chọn)" : "")}", Foreground = Brushes.Black, FontWeight = FontWeights.Bold },
                });
            _body.Children.Add(row);
        }

        // ↺: chọn làm lại act đang đứng hay cả chiến dịch (bước chọn này chống bấm nhầm).
        void ResetChoice()
        {
            var row = new WrapPanel();
            row.Children.Add(new TextBlock { Text = "Reset:", Foreground = Brush("#FF9F6B"), Padding = new Thickness(0, 4, 4, 4) });
            row.Children.Add(Button($"Act {_zones[_settings.Index].Act}", () => Reset(true)));
            row.Children.Add(Button("Toàn bộ", () => Reset(false)));
            row.Children.Add(Button("Huỷ", () => { _askReset = false; Render(); }));
            _body.Children.Add(row);
        }

        void Reset(bool actOnly)
        {
            _askReset = false;
            if (actOnly) _progress.ResetAct(); else _progress.Reset();
            Changed();
        }

        // Cảnh báo cấp: lệch quá ngưỡng thì game giảm XP.
        void Level()
        {
            int me = _settings.CharLevel, area = _settings.AreaLevel;
            if (me <= 0 || area <= 0 || _settings.InTown) return;
            int safe = 3 + me / 16;
            if (area - me > safe) Line("⚠", "Thấp cấp hơn vùng nhiều: dọn thêm quái dọc đường", "#FF9F6B", true);
            else if (me - area > safe) Line("»", "Dư cấp: chạy thẳng, khỏi giết quái thường", "#7FD48A");
        }

        public void Go(int index)
        {
            _progress.MoveTo(index);
            Changed();
        }

        void Changed() { Render(); Save(); }

        // Việc cần làm: ô bấm được; việc đang làm viền đậm và ghi rõ "bấm khi xong".
        void Task(int zone, int task, bool now)
        {
            var text = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brush(now ? "#FFFFFF" : "#D0D0D0") };
            text.Inlines.Add(new System.Windows.Documents.Run(_zones[zone].Must[task]) { FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal });
            if (now) text.Inlines.Add(new System.Windows.Documents.Run("  ← bấm khi xong") { Foreground = Brush("#FFC857"), FontSize = _settings.TextSize - 3 });
            var mark = new TextBlock { Text = "☐", Width = 22, FontSize = _settings.TextSize + 3, Foreground = Brush("#FFC857"), VerticalAlignment = VerticalAlignment.Center };
            var row = new DockPanel();
            DockPanel.SetDock(mark, Dock.Left);
            row.Children.Add(mark); row.Children.Add(text);
            _body.Children.Add(Chip(row, () => { _progress.Toggle(zone, task); Changed(); }, now));
        }

        void TickNext()
        {
            int t = _progress.NextTask(_settings.Index);
            if (t >= 0) _progress.Toggle(_settings.Index, t); else _progress.MoveTo(_settings.Index + 1);
            Changed();
        }

        // Đã đi qua mà chưa thấy nhận thưởng / bỏ sót vùng → nhắc 2 dòng, bấm để ẩn.
        void Missed()
        {
            foreach (int zone in Enumerable.Reverse(_settings.Debts).Take(2))
            {
                var bonus = Guide.Bonuses(_zones[zone]).Where(b => !_progress.Earned(zone, b.label)).Select(b => b.label).ToList();
                var what = bonus.Count > 0 ? string.Join(", ", bonus) : "chưa làm";
                var text = new TextBlock { Text = $"⚠ Sót ở {_zones[zone].Name}: {what}   ✕ ẩn", TextWrapping = TextWrapping.Wrap, Foreground = Brush("#FF9F6B") };
                _body.Children.Add(Chip(text, () => { _progress.Dismiss(zone); Changed(); }));
            }
        }

        // Vùng vẽ của cửa sổ game (pixel màn hình).
        bool GameArea(out Point32 origin, out Rect32 size)
        {
            origin = default; size = default;
            return _game != IntPtr.Zero && IsWindow(_game) && !IsIconic(_game)
                && GetClientRect(_game, out size) && size.Right > 0 && size.Bottom > 0 && ClientToScreen(_game, ref origin);
        }

        // Bám cửa sổ game; chỉ hiện khi đang ở trong game (hoặc đang bấm overlay).
        void Follow()
        {
            bool running = _game != IntPtr.Zero && IsWindow(_game);
            GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
            // Quay lại game thì bỏ chế độ xem, bám game như thường.
            if (_peek && running && front == _gamePid) { _peek = false; ApplyMouse(); }
            // Bình thường chỉ hiện khi có game: chưa mở / thu nhỏ / tắt game đều ẩn.
            bool show = _peek || !_userHidden && running && !IsIconic(_game) && (front == _gamePid || front == (uint)Environment.ProcessId);
            Opacity = show ? 1 : 0;   // không Hide(): Hide/Show làm cửa sổ co lại còn 160x28
            _shown = show;
            Title = show ? "CampaignPoE2" : "CampaignPoE2 (ẩn)";
            if (!show || _peek || _dragging || !GameArea(out var origin, out var size) || !GetWindowRect(_hwnd, out var me)) return;
            int x = origin.X + (int)(_settings.AnchorX * size.Right), y = origin.Y + (int)(_settings.AnchorY * size.Bottom);
            if (x != me.Left || y != me.Top) SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, 0x15); // NOSIZE | NOZORDER | NOACTIVATE
        }

        void GoAct(int delta)
        {
            int act = _zones[_settings.Index].Act + delta;
            int i = _zones.FindIndex(z => z.Act == act);
            if (i >= 0) Go(i);
        }

        void SetLocked(bool locked)
        {
            _settings.Locked = locked;
            ApplyMouse();
            Render(); Save();
        }

        void OnReady()
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(_hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x0312) // WM_HOTKEY
                {
                    int id = w.ToInt32();
                    if (id >= 0 && id < _hotkeys.Count) { _hotkeys[id].run(); handled = true; }
                }
                return IntPtr.Zero;
            });
            var failed = new List<Key>();
            for (int i = 0; i < _hotkeys.Count; i++)
                if (!RegisterHotKey(_hwnd, i, MOD_CONTROL | MOD_ALT, (uint)KeyInterop.VirtualKeyFromKey(_hotkeys[i].key)))
                    failed.Add(_hotkeys[i].key);
            if (failed.Count > 0) _warning = "\n⚠ Phím bị app khác chiếm: " + string.Join(", ", failed);

            _tray = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Information, Text = "CampaignPoE2", Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip() };
            var menu = _tray.ContextMenuStrip.Items;
            menu.Add("Xem bảng (không cần game)", null, (_, _) => SetPeek(!_peek));
            _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) SetPeek(!_peek); };
            menu.Add("Ẩn / hiện", null, (_, _) => ToggleHidden());
            menu.Add("Khoá / mở chuột", null, (_, _) => SetLocked(!_settings.Locked));
            menu.Add("Chọn file Client.txt…", null, (_, _) => PickLog());
            menu.Add("Reset act này", null, (_, _) => Reset(true));
            menu.Add("Reset toàn bộ (nhân vật mới)", null, (_, _) => Reset(false));
            menu.Add("Phím tắt…", null, (_, _) => MessageBox.Show("Ctrl+Alt +\n" + string.Join("\n", _hotkeys.Select(h => h.label)), "CampaignPoE2"));
            menu.Add("Thoát", null, (_, _) => Close());

            FindLog();
            if (_game == IntPtr.Zero) _tray.ShowBalloonTip(4000, "CampaignPoE2", "Đang chờ game. Mở PoE2 thì bảng tự hiện; bấm icon này để xem trước.", Forms.ToolTipIcon.Info);
            SetLocked(_settings.Locked);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            timer.Tick += (_, _) => Poll();
            timer.Start();
        }

        void PickLog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Client.txt|Client.txt|Text|*.txt" };
            if (dlg.ShowDialog() != true) return;
            _settings.LogPath = dlg.FileName;
            _log.Open(dlg.FileName, -1);
            Render(); Save();
        }

        // Đường dẫn đã lưu, hoặc cạnh file exe của game đang chạy, hoặc chỗ cài thường gặp.
        void FindLog()
        {
            var candidates = new List<string>();
            foreach (var p in Process.GetProcesses())
            {
                if (!p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase)) continue;
                if (p.MainWindowHandle != IntPtr.Zero) { _game = p.MainWindowHandle; _gamePid = (uint)p.Id; }
                try { candidates.Add(Path.Combine(Path.GetDirectoryName(p.MainModule.FileName), "logs", "Client.txt")); }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { }
            }
            if (_settings.LogPath != null) candidates.Add(_settings.LogPath);
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
                foreach (var dir in new[] { @"Program Files (x86)\Grinding Gear Games", @"Program Files (x86)\Steam\steamapps\common", @"SteamLibrary\steamapps\common", @"Steam\steamapps\common", "Games" })
                    candidates.Add(Path.Combine(d.Name, dir, "Path of Exile 2", "logs", "Client.txt"));

            var found = candidates.FirstOrDefault(File.Exists);
            if (found != null && !string.Equals(found, _log.Path, StringComparison.OrdinalIgnoreCase))
            {
                _log.Open(found, string.Equals(found, _settings.LogPath, StringComparison.OrdinalIgnoreCase) ? _settings.LogPos : -1);
                _settings.LogPath = found;
                Changed();
            }
        }

        void Poll()
        {
            if (++_tick % 8 == 0) FindLog();
            Follow();
            if (_tick % 4 == 0 && _shown && !_peek && _game != IntPtr.Zero && IsWindow(_game)) { _settings.Seconds++; Header(); if (_settings.Seconds % 30 == 0) Save(); }
            if (_tick % 2 == 0) ReadLog();
        }

        void ReadLog()
        {
            bool changed = false;
            try
            {
                foreach (var line in _log.ReadNewLines()) changed |= _progress.Feed(line.TrimEnd('\r'));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return; }
            if (_log.Path != null) _settings.LogPos = _log.Position;
            if (changed) Changed();
        }

        void Save() => _settings.Save(_settingsPath);

        void OnClosedCleanup()
        {
            for (int i = 0; i < _hotkeys.Count; i++) UnregisterHotKey(_hwnd, i);
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            Save();
        }
    }
}
