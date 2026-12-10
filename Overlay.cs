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
        Rect32 _gameRect;
        bool _hideDebt;

        [StructLayout(LayoutKind.Sequential)] struct Rect32 { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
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
            Width = settings.Width; FontFamily = new FontFamily("Segoe UI"); FontSize = settings.FontSize;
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
                (Key.Space, "Space tích việc", TickNext),
                (Key.O, "O tuỳ chọn", () => { _settings.ShowOptional = !_settings.ShowOptional; Render(); }),
                (Key.L, "L khoá chuột", () => SetLocked(!_settings.Locked)),
                (Key.H, "H ẩn/hiện", () => { if (IsVisible) Hide(); else Show(); }),
            };

            Content = BuildLayout();
            Render();

            SourceInitialized += (_, _) => OnReady();
            Closed += (_, _) => OnClosedCleanup();
        }

        UIElement BuildLayout()
        {
            var bar = new DockPanel { Background = Brush("#CC2A2118"), Cursor = Cursors.SizeAll };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(buttons, Dock.Right);
            buttons.Children.Add(Button("◀", () => Go(_settings.Index - 1)));
            buttons.Children.Add(Button("▶", () => Go(_settings.Index + 1)));
            buttons.Children.Add(Button("✕", Close));
            bar.Children.Add(buttons);
            _header.Foreground = Brush("#E8C27A"); _header.FontWeight = FontWeights.Bold;
            _header.Margin = new Thickness(8, 4, 4, 4); _header.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(_header);
            bar.MouseLeftButtonDown += (_, _) => { DragMove(); _settings.Left = Left; _settings.Top = Top; Save(); };

            _body.Margin = new Thickness(8, 4, 8, 6);
            _status.Foreground = Brush("#8A8A8A"); _status.FontSize = _settings.FontSize - 3;
            _status.Margin = new Thickness(8, 0, 8, 5); _status.TextWrapping = TextWrapping.Wrap;

            var root = new StackPanel();
            root.Children.Add(bar); root.Children.Add(_body); root.Children.Add(_status);
            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb((byte)(Math.Clamp(_settings.Opacity, 0.2, 1) * 255), 14, 14, 16)),
                BorderBrush = Brush("#66E8C27A"), BorderThickness = new Thickness(1), Child = root,
            };
        }

        static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex);

        static UIElement Button(string text, Action click)
        {
            var t = new TextBlock { Text = text, Foreground = Brushes.White, Padding = new Thickness(8, 4, 8, 4), Cursor = Cursors.Hand, Background = Brushes.Transparent };
            t.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
            return t;
        }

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

        public void Render()
        {
            var z = _zones[_settings.Index];
            var act = _zones.Where(x => x.Act == z.Act).ToList();
            _header.Text = $"Act {z.Act} · {act.IndexOf(z) + 1}/{act.Count}";
            _body.Children.Clear();
            Question();
            _body.Children.Add(new TextBlock
            {
                Text = z.Name + (z.Skippable ? "  (bỏ qua được)" : ""), TextWrapping = TextWrapping.Wrap,
                Foreground = Brush(z.Skippable ? "#9A9A9A" : "#FFFFFF"), FontSize = _settings.FontSize + 4, FontWeight = FontWeights.Bold,
            });
            if (z.Move != null) Line("➜", z.Move, "#8FE3E8");
            for (int t = 0; t < z.Must.Length; t++) Task(_settings.Index, t);
            foreach (var s in z.Reward) Line("★", s, "#FFD24A", true);
            if (_settings.ShowOptional) foreach (var s in z.Optional) Line("○", s, "#8FB8D8");
            else if (z.Optional.Length > 0) Line("○", $"{z.Optional.Length} việc tuỳ chọn (Ctrl+Alt+O)", "#6E8496");

            var next = _settings.Index + 1 < _zones.Count ? _zones[_settings.Index + 1] : null;
            _body.Children.Add(new TextBlock
            {
                Text = next == null ? "Hết dữ liệu — Act 5, 6 chưa ra." : $"Tiếp: {(next.Act != z.Act ? $"[Act {next.Act}] " : "")}{next.Name}",
                Foreground = Brush("#7FD48A"), Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap,
            });
            _status.Text = (_settings.Locked ? "🔒 Chuột xuyên qua · " : "")
                + (_log.Path == null ? "Chưa thấy log game (mở PoE2 sẽ tự nhận)" : "Tự nhận vùng: bật")
                + "\nCtrl+Alt + " + string.Join(" · ", _hotkeys.Select(h => h.label)) + _warning;
        }

        public void Go(int index)
        {
            _progress.MoveTo(index, false);
            Changed();
        }

        void Changed() { Render(); Save(); }

        // Ô nhiệm vụ: bấm để tích / bỏ tích.
        void Task(int zone, int task)
        {
            bool done = _progress.IsDone(zone, task);
            var row = Line(done ? "☑" : "☐", _zones[zone].Must[task], done ? "#7A7A7A" : "#F0F0F0");
            row.Background = Brushes.Transparent; row.Cursor = Cursors.Hand;
            row.MouseLeftButtonDown += (_, e) => { e.Handled = true; _progress.Toggle(zone, task); Changed(); };
        }

        void TickNext()
        {
            int t = _progress.NextTask(_settings.Index);
            if (t >= 0) _progress.Toggle(_settings.Index, t); else _progress.MoveTo(_settings.Index + 1, false);
            Changed();
        }

        // Đã rời vùng mà còn việc chưa tích → hỏi lại.
        void Question()
        {
            if (_settings.Debts.Count == 0) return;
            int zone = _settings.Debts[_settings.Debts.Count - 1];
            string more = _settings.Debts.Count > 1 ? $" (+{_settings.Debts.Count - 1} vùng)" : "";
            if (_hideDebt)
            {
                var link = Line("⚠", $"Còn việc chưa tích: {_zones[zone].Name}{more} — bấm xem", "#FF9F6B");
                link.Background = Brushes.Transparent; link.Cursor = Cursors.Hand;
                link.MouseLeftButtonDown += (_, e) => { e.Handled = true; _hideDebt = false; Render(); };
                return;
            }
            Line("❓", $"Ở {_zones[zone].Name} bạn làm xong chưa?{more}", "#FF9F6B", true);
            for (int t = 0; t < _zones[zone].Must.Length; t++)
                if (!_progress.IsDone(zone, t)) Task(zone, t);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Button("✔ Xong hết", () => { _progress.FinishAll(zone); Changed(); }));
            buttons.Children.Add(Button("Để sau", () => { _hideDebt = true; Render(); }));
            buttons.Children.Add(Button("Bỏ qua", () => { _progress.Dismiss(zone); Changed(); }));
            _body.Children.Add(buttons);
            _body.Children.Add(new Separator { Margin = new Thickness(0, 3, 0, 5), Opacity = 0.4 });
        }

        // Chơi chế độ cửa sổ: kéo cửa sổ game đi đâu, overlay đi theo.
        void Follow()
        {
            if (_game == IntPtr.Zero || !IsWindow(_game) || IsIconic(_game)) return;
            if (!GetWindowRect(_game, out var r)) return;
            if (_gameRect.Right != 0 && (r.Left != _gameRect.Left || r.Top != _gameRect.Top))
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                Left += (r.Left - _gameRect.Left) / dpi.DpiScaleX;
                Top += (r.Top - _gameRect.Top) / dpi.DpiScaleY;
                _settings.Left = Left; _settings.Top = Top; Save();
            }
            _gameRect = r;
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
            int style = GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            SetWindowLong(_hwnd, GWL_EXSTYLE, locked ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT);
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
            menu.Add("Ẩn / hiện", null, (_, _) => { if (IsVisible) Hide(); else Show(); });
            menu.Add("Khoá / mở chuột", null, (_, _) => SetLocked(!_settings.Locked));
            menu.Add("Chọn file Client.txt…", null, (_, _) => PickLog());
            menu.Add("Nhân vật mới (xoá ô tích, về đầu)", null, (_, _) => { _progress.Reset(); Changed(); });
            menu.Add("Thoát", null, (_, _) => Close());

            FindLog();
            SetLocked(_settings.Locked);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) => Poll();
            timer.Start();
        }

        void PickLog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Client.txt|Client.txt|Text|*.txt" };
            if (dlg.ShowDialog() != true) return;
            _settings.LogPath = dlg.FileName;
            _log.Open(dlg.FileName);
            Render(); Save();
        }

        // Đường dẫn đã lưu, hoặc cạnh file exe của game đang chạy, hoặc chỗ cài thường gặp.
        void FindLog()
        {
            var candidates = new List<string>();
            foreach (var p in Process.GetProcesses())
            {
                if (!p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase)) continue;
                if (p.MainWindowHandle != IntPtr.Zero && p.MainWindowHandle != _game) { _game = p.MainWindowHandle; _gameRect = default; }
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
                _log.Open(found);
                _settings.LogPath = found;
                Changed();
            }
        }

        void Poll()
        {
            if (++_tick % 20 == 0) FindLog();
            Follow();
            try
            {
                foreach (var line in _log.ReadNewLines())
                {
                    var name = Guide.ParseZone(line.TrimEnd('\r'));
                    if (name != null && _progress.Enter(name)) { _hideDebt = false; Changed(); }
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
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
