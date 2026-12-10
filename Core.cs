// Logic không dính giao diện: dữ liệu hướng dẫn, đọc log game, cài đặt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CampaignPoE2
{
    public class Zone
    {
        public int Act { get; set; }
        public string Name { get; set; }          // tên vùng trong game (tiếng Anh) — dùng để tự nhận từ log
        public bool Town { get; set; }
        public bool Skippable { get; set; }       // cả vùng bỏ qua được khi rush
        public string Move { get; set; }          // lộ trình di chuyển trong / ra khỏi vùng
        public string[] Must { get; set; } = Array.Empty<string>();
        public string[] Reward { get; set; } = Array.Empty<string>();
        public string[] Optional { get; set; } = Array.Empty<string>();
    }

    public static class Guide
    {
        public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

        public static List<Zone> Load(string path) =>
            JsonSerializer.Deserialize<List<Zone>>(File.ReadAllText(path, Encoding.UTF8), Json);

        public static string Normalize(string name)
        {
            var s = name.Trim().ToLowerInvariant();
            return s.StartsWith("the ") ? s.Substring(4) : s;
        }

        // Vùng nào trong hướng dẫn ứng với vùng vừa vào; -1 = giữ nguyên.
        public static int Match(IReadOnlyList<Zone> zones, int current, string entered)
        {
            var key = Normalize(entered);
            if (Normalize(zones[current].Name) == key) return -1;
            // Ưu tiên bước phía trước gần đây (vùng đi qua 2 lần), rồi tới bước gần nhất.
            for (int i = current + 1; i <= current + 4 && i < zones.Count; i++)
                if (Normalize(zones[i].Name) == key) return i;
            int best = -1;
            for (int i = 0; i < zones.Count; i++)
                if (!zones[i].Town && Normalize(zones[i].Name) == key &&
                    (best < 0 || Math.Abs(i - current) < Math.Abs(best - current)))
                    best = i;
            return best;
        }

        static readonly Regex Entered = new(@"\] (?:: You have entered (?<z>.+?)\.|\[SCENE\] Set Source \[(?<z>[^\]]+)\])\s*$", RegexOptions.Compiled);

        public static string ParseZone(string logLine)
        {
            var m = Entered.Match(logLine);
            return m.Success ? m.Groups["z"].Value : null;
        }
    }

    // Tiến độ: ô đã tích, vùng đang đứng, vùng còn nợ việc. Lưu trong Settings.
    public class Progress
    {
        readonly IReadOnlyList<Zone> _zones;
        readonly Settings _s;

        public Progress(IReadOnlyList<Zone> zones, Settings s)
        {
            _zones = zones; _s = s;
            _s.Done ??= new();
            _s.Debts ??= new();
            _s.Index = Math.Clamp(_s.Index, 0, zones.Count - 1);
            _s.Debts.RemoveAll(i => i < 0 || i >= zones.Count || Complete(i));
        }

        string Key(int zone, int task) => $"{_zones[zone].Act}|{_zones[zone].Name}|{_zones[zone].Must[task]}";
        public bool IsDone(int zone, int task) => _s.Done.Contains(Key(zone, task));
        public bool Complete(int zone) => Enumerable.Range(0, _zones[zone].Must.Length).All(t => IsDone(zone, t));
        public int NextTask(int zone) => Enumerable.Range(0, _zones[zone].Must.Length).Where(t => !IsDone(zone, t)).DefaultIfEmpty(-1).First();

        // Tích / bỏ tích. Tích xong việc cuối của vùng đang đứng thì tự sang vùng sau.
        public void Toggle(int zone, int task)
        {
            if (!_s.Done.Add(Key(zone, task))) { _s.Done.Remove(Key(zone, task)); return; }
            if (!Complete(zone)) return;
            _s.Debts.Remove(zone);
            if (zone == _s.Index && zone + 1 < _zones.Count) _s.Index = zone + 1;
        }

        public void FinishAll(int zone)
        {
            for (int t = 0; t < _zones[zone].Must.Length; t++) _s.Done.Add(Key(zone, t));
            _s.Debts.Remove(zone);
        }

        public void Dismiss(int zone) => _s.Debts.Remove(zone);

        // Chuyển vùng; rời vùng còn việc chưa tích thì ghi nợ để hỏi.
        public void MoveTo(int index, bool ask)
        {
            index = Math.Clamp(index, 0, _zones.Count - 1);
            if (index == _s.Index) return;
            if (ask && !Complete(_s.Index)) { _s.Debts.Remove(_s.Index); _s.Debts.Add(_s.Index); }
            _s.Debts.Remove(index);
            _s.Index = index;
        }

        // Game báo vừa vào vùng `name`.
        public bool Enter(string name)
        {
            // Vào lại vùng đầu tiên khi đã đi xa = nhân vật mới.
            if (_s.Index > 3 && Guide.Normalize(name) == Guide.Normalize(_zones[0].Name)) { Reset(); return true; }
            int i = Guide.Match(_zones, _s.Index, name);
            if (i < 0 || (i < _s.Index && Complete(i))) return false;
            MoveTo(i, true);
            return true;
        }

        public void Reset()
        {
            _s.Done.Clear();
            _s.Debts.Clear();
            _s.Index = 0;
        }
    }

    // Đọc phần mới thêm vào Client.txt (chỉ đọc, không đụng vào game).
    public class LogTail
    {
        string _path;
        long _pos;
        string _partial = "";

        public string Path => _path;

        public void Open(string path)
        {
            _path = path;
            _partial = "";
            _pos = File.Exists(path) ? new FileInfo(path).Length : 0;
        }

        public IEnumerable<string> ReadNewLines()
        {
            if (_path == null || !File.Exists(_path)) return Array.Empty<string>();
            using var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length < _pos) _pos = 0;
            if (fs.Length == _pos) return Array.Empty<string>();
            if (fs.Length - _pos > 1_000_000) _pos = fs.Length - 1_000_000;
            fs.Position = _pos;
            var buf = new byte[fs.Length - _pos];
            int n = fs.ReadAtLeast(buf, buf.Length, false);
            _pos += n;
            // Chỉ xử lý tới dòng hoàn chỉnh cuối cùng; phần dư ghép vào lần sau.
            var text = _partial + Encoding.UTF8.GetString(buf, 0, n);
            int cut = text.LastIndexOf('\n');
            _partial = text.Substring(cut + 1);
            return cut < 0 ? Array.Empty<string>() : text.Substring(0, cut).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
    }

    public class Settings
    {
        public int Index { get; set; }
        public double Left { get; set; } = 20;
        public double Top { get; set; } = 200;
        public double Width { get; set; } = 360;
        public double Opacity { get; set; } = 0.85;
        public double FontSize { get; set; } = 14;
        public bool ShowOptional { get; set; }
        public bool Locked { get; set; }
        public string LogPath { get; set; }
        public HashSet<string> Done { get; set; } = new();
        public List<int> Debts { get; set; } = new();

        public static Settings Load(string path)
        {
            try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Guide.Json); }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException) { return new Settings(); }
        }

        public void Save(string path)
        {
            try { File.WriteAllText(path, JsonSerializer.Serialize(this, Guide.Json)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }
}
