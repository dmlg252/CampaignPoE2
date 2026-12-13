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
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point32 p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point32 p);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MonitorInfo mi);
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect32 Monitor, Work; public uint Flags; }
        const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000;
        static readonly IntPtr HWND_TOPMOST = new(-1);
        const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;

        readonly List<Zone> _zones;
        readonly Settings _settings;
        readonly string _settingsPath;
        readonly Progress _progress;
        readonly LogTail _log = new();
        readonly List<(Key key, string label, Action run)> _hotkeys;
        Forms.NotifyIcon _tray;
        WinEventProc _onForeground;     // giữ tham chiếu để bộ dọn rác không thu mất
        IntPtr _hwnd, _game, _hook;
        uint _gamePid;
        bool _userHidden, _dragging, _peek, _warnedFullscreen;
        string _warning = "";
        int _tick;
        Tracker _tracker;                // nạp khi cần, để mở app không phải chờ
        DispatcherTimer _timer;
        bool _reading;

        public Overlay(List<Zone> zones, Settings settings, string settingsPath)
        {
            _zones = zones; _settings = settings; _settingsPath = settingsPath;
            _progress = new Progress(zones, settings);

            Title = "CampaignPoE2";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height;
            Opacity = 0;   // Follow() cho hiện khi thấy game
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
                (Key.O, "O tuỳ chọn", () => { _settings.ShowOptional = !_settings.ShowOptional; Changed(); }),
                (Key.L, "L khoá chuột", () => SetLocked(!_settings.Locked)),
                (Key.H, "H ẩn/hiện", ToggleHidden),
                (Key.M, "M thu gọn", ToggleCollapsed),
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
            var hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoverMs) };
            hover.Tick += (_, _) => Hover();
            hover.Start();
            // Alt-tab vào / ra game: hiện, ẩn ngay chứ không đợi nhịp đồng hồ.
            _onForeground = (_, _, _, _, _, _, _) => { if (!GameRunning && FrontIsGame()) FindLog(); Follow(); };
            _hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _onForeground, 0, 0, 0);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TickMs) };
            _timer.Tick += (_, _) => Poll();
            _timer.Start();
            // Nhường CPU cho game.
            using var self = Process.GetCurrentProcess();
            self.PriorityClass = ProcessPriorityClass.BelowNormal;
        }

        void BuildTray()
        {
            _tray = new Forms.NotifyIcon { Icon = AppIcon(), Text = "CampaignPoE2", Visible = true, ContextMenuStrip = new Forms.ContextMenuStrip() };
            var menu = _tray.ContextMenuStrip.Items;
            menu.Add("Xem bảng (không cần game)", null, (_, _) => SetPeek(!_peek));
            _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) SetPeek(!_peek); };
            menu.Add("Ẩn / hiện", null, (_, _) => ToggleHidden());
            menu.Add("Khoá chuột hoàn toàn (bật / tắt)", null, (_, _) => SetLocked(!_settings.Locked));
            var sizes = new Forms.ToolStripMenuItem("Cỡ bảng");
            foreach (var (name, width, text) in new[] { ("Tí hon", 230, 11.0), ("Nhỏ", 250, 12), ("Vừa (mặc định)", 270, 13.5), ("Hơi to", 310, 15), ("Lớn", 350, 16) })
                sizes.DropDownItems.Add(name, null, (_, _) => SetSize(width, text));
            menu.Add(sizes);
            var fade = new Forms.ToolStripMenuItem("Độ mờ");
            foreach (var (name, alpha) in new[] { ("Đậm", 1.0), ("Hơi mờ (mặc định)", 0.85), ("Mờ", 0.65), ("Rất mờ", 0.45) })
                fade.DropDownItems.Add(name, null, (_, _) => { _settings.Alpha = alpha; Follow(); Save(); });
            menu.Add(fade);
            var auto = new Forms.ToolStripMenuItem("Tự tích (đọc bảng nhiệm vụ)") { Checked = _settings.AutoTick, CheckOnClick = true };
            auto.CheckedChanged += (_, _) => { _settings.AutoTick = auto.Checked; Save(); };
            menu.Add(auto);
            var center = new Forms.ToolStripMenuItem("Căn giữa cửa sổ game (Windowed)") { Checked = _settings.CenterGame, CheckOnClick = true };
            center.CheckedChanged += (_, _) => { _settings.CenterGame = center.Checked; _centeredGame = IntPtr.Zero; Save(); };
            menu.Add(center);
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
            _tracker?.Reset();
            if (actOnly) _progress.ResetAct(); else _progress.Reset();
            Changed();
        }

        void ToggleCollapsed() { _settings.Collapsed = !_settings.Collapsed; Changed(); }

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

        // Chuột xuyên qua bảng xuống game, trừ khi đã rê vào cụm nút (hoặc đang xem khi không có game).
        void ApplyMouse()
        {
            bool active = _peek || _hover && !_settings.Locked;
            int style = GetWindowLong(_hwnd, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
            SetWindowLong(_hwnd, GWL_EXSTYLE, active ? style & ~WS_EX_TRANSPARENT : style | WS_EX_TRANSPARENT);
            ShowActive(active);
            if (Opacity > 0) Opacity = Shade;
        }

        // Đã rê vào cụm nút thì hiện đậm cho dễ đọc, còn lại mờ theo cài đặt.
        double Shade => _hover && !_settings.Locked ? 1 : Math.Clamp(_settings.Alpha, 0.2, 1);

        const int HoverMs = 120;
        bool _hover;
        int _hoverTicks;

        // Cửa sổ đang xuyên chuột không nhận được sự kiện chuột → tự hỏi vị trí con trỏ.
        // Phải dừng trên cụm nút 2 nhịp và không giữ chuột trái, để lướt qua / đang chạy nhân vật không dính.
        void Hover()
        {
            if (_dragging || _peek) return;
            bool hover = false;
            if (Opacity > 0 && !_settings.Locked && GetCursorPos(out var p))
            {
                if (_hover) hover = GetWindowRect(_hwnd, out var r) && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
                else if (OverButtons(p.X, p.Y) && (GetAsyncKeyState(1) & 0x8000) == 0) hover = ++_hoverTicks >= 2;
                else _hoverTicks = 0;
            }
            if (hover == _hover) return;
            _hover = hover; _hoverTicks = 0;
            ApplyMouse();
        }

        void SetSize(int width, double text)
        {
            _settings.PanelWidth = width; _settings.TextSize = text;
            FontSize = text - 3;
            Changed();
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
            if (running) CenterGame();
            GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
            // Quay lại game thì bỏ chế độ xem, bám game như thường.
            if (_peek && running && front == _gamePid) { _peek = false; ApplyMouse(); }
            // Bình thường chỉ hiện khi có game: chưa mở / thu nhỏ / tắt game đều ẩn.
            bool show = _peek || !_userHidden && running && !IsIconic(_game) && (front == _gamePid || front == (uint)Environment.ProcessId);
            Opacity = show ? Shade : 0;     // không Hide(): Hide/Show làm cửa sổ co lại còn 160x28
            Title = show ? "CampaignPoE2" : "CampaignPoE2 (ẩn)";
            if (show)
            {
                // Game borderless / fullscreen tự đẩy mình lên trên cùng khi được bấm vào → giành lại chỗ trên cùng.
                SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, 0x13); // NOSIZE | NOMOVE | NOACTIVATE
                if (front == _gamePid) WarnExclusiveFullscreen();
            }
            if (!show || _peek || _dragging || !GameArea(out var origin, out var size) || !GetWindowRect(_hwnd, out var me)) return;
            int x = origin.X + (int)(_settings.AnchorX * size.Right);
            int y = origin.Y + (int)(_settings.AnchorY * size.Bottom);
            if (x != me.Left || y != me.Top) SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, 0x15); // NOSIZE | NOZORDER | NOACTIVATE
        }

        // Game chế độ Windowed (có thanh tiêu đề) hay mở lệch màn hình → đặt vào giữa màn hình nó đang ở.
        // Chỉ căn khi gặp cửa sổ mới hoặc cửa sổ đổi kích thước, nên người dùng tự kéo đi chỗ khác vẫn giữ nguyên.
        IntPtr _centeredGame;
        (int W, int H) _centeredSize;
        void CenterGame()
        {
            if (!_settings.CenterGame || IsIconic(_game) || (GetWindowLong(_game, GWL_STYLE) & WS_CAPTION) != WS_CAPTION
                || !GetWindowRect(_game, out var r)) return;
            var size = (r.Right - r.Left, r.Bottom - r.Top);
            if (_game == _centeredGame && size == _centeredSize) return;
            _centeredGame = _game; _centeredSize = size;
            var mi = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(MonitorFromWindow(_game, 2 /* NEAREST */), ref mi)) return;
            var w = mi.Work;
            int x = Math.Max(w.Left, w.Left + (w.Right - w.Left - size.Item1) / 2);
            int y = Math.Max(w.Top, w.Top + (w.Bottom - w.Top - size.Item2) / 2);
            if (x != r.Left || y != r.Top) SetWindowPos(_game, IntPtr.Zero, x, y, 0, 0, 0x15); // NOSIZE | NOZORDER | NOACTIVATE
        }

        // Fullscreen độc quyền (DirectX/Vulkan): Windows không cho cửa sổ nào vẽ đè → báo một lần qua khay.
        void WarnExclusiveFullscreen()
        {
            if (_warnedFullscreen || SHQueryUserNotificationState(out int state) != 0 || state != QUNS_RUNNING_D3D_FULL_SCREEN) return;
            _warnedFullscreen = true;
            _tray?.ShowBalloonTip(10000, "CampaignPoE2 không hiện được trên game",
                "Game đang ở chế độ Fullscreen. Vào Options › Graphics › Display Mode chọn \"Windowed Fullscreen\" để thấy bảng.", Forms.ToolTipIcon.Warning);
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

        // ---- Nhịp nền & log game ----

        void Poll()
        {
            _tick++;
            bool running = GameRunning;
            // Không có game thì ngủ thưa; bấm sang cửa sổ game là nhận ra ngay nhờ _onForeground.
            var wait = TimeSpan.FromMilliseconds(running ? TickMs : TickMs * 4);
            if (_timer.Interval != wait) _timer.Interval = wait;
            if (_tick % (running ? 6 : 3) == 0) FindLog();  // 3 giây / 6 giây
            Follow();
            ReadLog();
            if (running && _tick % 4 == 0) ReadScreen();    // 2 giây
        }

        bool FrontIsGame()
        {
            GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
            try
            {
                using var p = Process.GetProcessById((int)front);
                return p.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { return false; }
        }

        // Chỉ đọc màn hình khi game đang ở trước mặt.
        async void ReadScreen()
        {
            if (_reading || !_settings.AutoTick || !Ocr.Available || !GameArea(out var origin, out var size)) return;
            GetWindowThreadProcessId(GetForegroundWindow(), out uint front);
            if (front != _gamePid) return;
            _reading = true;
            try
            {
                _tracker ??= Tracker.Load();
                var area = Ocr.TrackerArea(origin.X, origin.Y, size.Right, size.Bottom);
                int height = size.Bottom;
                // Đọc 2 lượt cách nhau 0,3 giây khi thấy khác lần trước, để tích ngay chứ không đợi nhịp sau.
                for (int pass = 0; pass < 2; pass++)
                {
                    var lines = await System.Threading.Tasks.Task.Run(async () =>
                    {
                        using var shot = Ocr.Capture(area);
                        return await Ocr.Read(shot, height);
                    });
                    if (_tracker.Feed(lines, _zones, _settings, _progress)) Changed();
                    if (!_tracker.Unsure) break;
                    await System.Threading.Tasks.Task.Delay(300);
                }
            }
            // Màn hình khoá / chụp hụt: bỏ lượt này.
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is System.Runtime.InteropServices.COMException || e is ArgumentException) { }
            finally { _reading = false; }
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
