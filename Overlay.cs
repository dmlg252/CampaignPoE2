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
    public partial class Overlay : Window
    {
        const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        const uint MOD_ALT = 1, MOD_CONTROL = 2;
        const int WM_HOTKEY = 0x0312;
        const uint EVENT_SYSTEM_FOREGROUND = 3;
        const int TickMs = 500;

        [StructLayout(LayoutKind.Sequential)] struct Rect32 { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Point32 { public int X, Y; }
        delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point32 p);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);

        readonly List<Zone> _zones;
        readonly Settings _settings;
        readonly string _settingsPath;
        readonly Progress _progress;
        readonly LogTail _log = new();
        readonly List<(Key key, string label, Action run)> _hotkeys;
        readonly StackPanel _body = new();
        readonly TextBlock _header = new();
        readonly TextBlock _status = new();
        readonly List<UIElement> _fullOnly = new();
        TextBlock _fold;
        Forms.NotifyIcon _tray;
        WinEventProc _onForeground;     // giữ tham chiếu để bộ dọn rác không thu mất
        IntPtr _hwnd, _game, _hook;
        uint _gamePid;
        bool _userHidden, _dragging, _shown, _askReset, _peek;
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
            Width = settings.PanelWidth; Opacity = 0;   // Follow() cho hiện khi thấy game
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); FontSize = settings.TextSize - 3;
            UseLayoutRounding = true;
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
                (Key.S, "S đổi giao diện", () => SetStyle(_settings.Style + 1)),
            };

            Content = BuildLayout();
            Render();

            SourceInitialized += (_, _) => OnReady();
            Closed += (_, _) => OnClosedCleanup();
        }

        void OnReady()
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(_hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == WM_HOTKEY)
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

            BuildTray();
            FindLog();
            SetLocked(_settings.Locked);
            // Alt-tab vào / ra game: hiện, ẩn ngay chứ không đợi nhịp đồng hồ.
            _onForeground = (_, _, _, _, _, _, _) => Follow();
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _onForeground, 0, 0, 0);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TickMs) };
            timer.Tick += (_, _) => Poll();
            timer.Start();
        }

        void BuildTray()
        {
            _tray = new Forms.NotifyIcon { Icon = AppIcon(), Text = "CampaignPoE2", Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip() };
            var menu = _tray.ContextMenuStrip.Items;
            menu.Add("Xem bảng (không cần game)", null, (_, _) => SetPeek(!_peek));
            _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) SetPeek(!_peek); };
            var styles = new Forms.ToolStripMenuItem("Giao diện");
            for (int i = 0; i < StyleNames.Length; i++)
            {
                int style = i;
                styles.DropDownItems.Add(StyleNames[i], null, (_, _) => SetStyle(style));
            }
            menu.Add(styles);
            menu.Add("Ẩn / hiện", null, (_, _) => ToggleHidden());
            menu.Add("Khoá / mở chuột", null, (_, _) => SetLocked(!_settings.Locked));
            menu.Add("Chọn file Client.txt…", null, (_, _) => PickLog());
            menu.Add("Reset act này", null, (_, _) => Reset(true));
            menu.Add("Reset toàn bộ (nhân vật mới)", null, (_, _) => Reset(false));
            menu.Add("Phím tắt…", null, (_, _) => MessageBox.Show("Ctrl+Alt +\n" + string.Join("\n", _hotkeys.Select(h => h.label)), "CampaignPoE2"));
            menu.Add("Thoát", null, (_, _) => Close());
        }

        // Icon khay đúng cỡ màn hình, lấy từ app.ico nhúng trong exe.
        static System.Drawing.Icon AppIcon()
        {
            using var s = typeof(Overlay).Assembly.GetManifestResourceStream("app.ico");
            return new System.Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
        }

        void OnClosedCleanup()
        {
            if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
            for (int i = 0; i < _hotkeys.Count; i++) UnregisterHotKey(_hwnd, i);
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            Save();
        }

        // ---- Thao tác ----

        public void Go(int index)
        {
            _progress.MoveTo(index);
            Changed();
        }

        void GoAct(int delta)
        {
            int act = _zones[_settings.Index].Act + delta;
            int i = _zones.FindIndex(z => z.Act == act);
            if (i >= 0) Go(i);
        }

        void TickNext()
        {
            int t = _progress.NextTask(_settings.Index);
            if (t >= 0) _progress.Toggle(_settings.Index, t); else _progress.MoveTo(_settings.Index + 1);
            Changed();
        }

        void Reset(bool actOnly)
        {
            _askReset = false;
            if (actOnly) _progress.ResetAct(); else _progress.Reset();
            Changed();
        }

        void ToggleCollapsed() { _settings.Collapsed = !_settings.Collapsed; _askReset = false; Changed(); }

        void ToggleHidden() { if (_peek) SetPeek(false); else { _userHidden = !_userHidden; Follow(); } }

        // Xem bảng dù chưa mở game (bấm icon khay). Đang xem thì luôn bấm chuột được, kể cả khi đã khoá.
        void SetPeek(bool peek)
        {
            _peek = peek;
            if (peek) _userHidden = false;   // HideToTray gọi SetPeek(false) nên vẫn giữ trạng thái ẩn
            ApplyMouse();
            Follow();
        }

        // Nút ✕: chỉ thu về khay, thoát hẳn bằng menu khay.
        void HideToTray() { _userHidden = true; SetPeek(false); }

        void SetLocked(bool locked)
        {
            _settings.Locked = locked;
            ApplyMouse();
            Changed();
        }

        void ApplyMouse()
        {
            int style = GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            SetWindowLong(_hwnd, GWL_EXSTYLE, _settings.Locked && !_peek ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT);
        }

        void Changed() { Render(); Save(); }

        void Save() => _settings.Save(_settingsPath);

        // ---- Bám cửa sổ game ----

        bool GameRunning => _game != IntPtr.Zero && IsWindow(_game);

        // Vùng vẽ của cửa sổ game (pixel màn hình).
        bool GameArea(out Point32 origin, out Rect32 size)
        {
            origin = default; size = default;
            return GameRunning && !IsIconic(_game)
                && GetClientRect(_game, out size) && size.Right > 0 && size.Bottom > 0 && ClientToScreen(_game, ref origin);
        }

        // Chỉ hiện khi đang ở trong game (hoặc đang bấm overlay), và bám theo chỗ cửa sổ game.
        void Follow()
        {
            bool running = GameRunning;
            GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
            // Quay lại game thì bỏ chế độ xem, bám game như thường.
            if (_peek && running && front == _gamePid) { _peek = false; ApplyMouse(); }
            // Bình thường chỉ hiện khi có game: chưa mở / thu nhỏ / tắt game đều ẩn.
            bool show = _peek || !_userHidden && running && !IsIconic(_game) && (front == _gamePid || front == (uint)Environment.ProcessId);
            Opacity = show ? 1 : 0;   // không Hide(): Hide/Show làm cửa sổ co lại còn 160x28
            _shown = show;
            Title = show ? "CampaignPoE2" : "CampaignPoE2 (ẩn)";
            if (!show || _peek || _dragging || !GameArea(out var origin, out var size) || !GetWindowRect(_hwnd, out var me)) return;
            bool bar = _settings.Style == StyleBar;
            int x = origin.X + (int)((bar ? _settings.BarAnchorX : _settings.AnchorX) * size.Right);
            int y = origin.Y + (int)((bar ? _settings.BarAnchorY : _settings.AnchorY) * size.Bottom);
            if (x != me.Left || y != me.Top) SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, 0x15); // NOSIZE | NOZORDER | NOACTIVATE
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
                double ax = (me.Left - origin.X) / (double)size.Right, ay = (me.Top - origin.Y) / (double)size.Bottom;
                // Thanh ngang nhớ chỗ riêng (mặc định sát mép trên).
                if (_settings.Style == StyleBar) { _settings.BarAnchorX = ax; _settings.BarAnchorY = ay; }
                else { _settings.AnchorX = ax; _settings.AnchorY = ay; }
            }
            Save();
        }

        // ---- Nhịp nền & log game ----

        void Poll()
        {
            _tick++;
            if (_tick % 6 == 0) FindLog();          // 3 giây
            Follow();
            bool running = GameRunning;
            if (_tick % 2 == 0 && running && _shown && !_peek)
            {
                _settings.Seconds++;
                UpdateClock();
                if (_settings.Seconds % 30 == 0) Save();
            }
            if (running || _tick % 4 == 0) ReadLog();   // không có game thì 2 giây ngó một lần
        }

        void PickLog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Client.txt|Client.txt|Text|*.txt" };
            if (dlg.ShowDialog() != true) return;
            _settings.LogPath = dlg.FileName;
            _log.Open(dlg.FileName, -1);
            Changed();
        }

        // Tìm cửa sổ game và Client.txt: cạnh exe của game đang chạy, đường dẫn đã lưu, hoặc chỗ cài thường gặp.
        void FindLog()
        {
            if (GameRunning && _log.Path != null) return;   // đã bám được rồi thì khỏi dò tiến trình
            var candidates = new List<string>();
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (!p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase)) continue;
                    if (p.MainWindowHandle != IntPtr.Zero) { _game = p.MainWindowHandle; _gamePid = (uint)p.Id; }
                    try { candidates.Add(Path.Combine(Path.GetDirectoryName(p.MainModule.FileName), "logs", "Client.txt")); }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is InvalidOperationException) { }
                }
            if (_settings.LogPath != null) candidates.Add(_settings.LogPath);
            if (_log.Path == null)      // chỉ lục ổ đĩa khi chưa có log nào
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
    }
}
