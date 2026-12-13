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

        // guide.json cạnh exe được ưu tiên (để tự sửa); không có thì dùng bản nhúng trong exe.
        public static List<Zone> Load(string path)
        {
            if (File.Exists(path)) return JsonSerializer.Deserialize<List<Zone>>(File.ReadAllText(path, Encoding.UTF8), Json);
            using var built = typeof(Guide).Assembly.GetManifestResourceStream("guide.json");
            return JsonSerializer.Deserialize<List<Zone>>(built, Json);
        }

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
            // Ưu tiên bước phía trước gần đây. Vùng quay lại lần 2 chỉ nhận khi là bước kế ngay.
            for (int i = current + 1; i <= current + 4 && i < zones.Count; i++)
                if (Normalize(zones[i].Name) == key &&
                    (i == current + 1 || !zones.Take(i).Any(z => Normalize(z.Name) == key)))
                    return i;
            int best = -1;
            for (int i = 0; i < zones.Count; i++)
                if (!zones[i].Town && Normalize(zones[i].Name) == key &&
                    (best < 0 || Math.Abs(i - current) < Math.Abs(best - current)))
                    best = i;
            return best;
        }

        // Thưởng vĩnh viễn của vùng: (nhãn hiển thị, chuỗi game ghi trong log khi nhận được).
        static readonly (Regex text, string log)[] BonusRules =
        {
            (new(@"\d+ điểm Weapon Set"), "Weapon Set"),
            (new(@"\+(30 )?Spirit"), "Spirit"),
            (new(@"\+\d+ Life"), "maximum Life"),
            (new(@"\+\d+% Mana \("), "Mana"),
            (new(@"\+\d+% Cold res"), "Cold Resistance"),
            (new(@"\+\d+% Fire res"), "Fire Resistance"),
            (new(@"\+\d+% Lightning res"), "Lightning Resistance"),
        };

        public static List<(string label, string log)> Bonuses(Zone z) =>
            BonusRules.Select(r => (m: z.Must.Concat(z.Reward).Select(t => r.text.Match(t)).FirstOrDefault(m => m.Success), r.log))
                .Where(x => x.m != null).Select(x => (x.m.Value, x.log)).ToList();

        // Thưởng đáng chú ý để làm nổi bật trên bảng: (chuỗi trong guide.json, màu).
        static readonly (Regex text, string color)[] MarkRules =
        {
            (new(@"\d+ điểm Weapon Set"), "#FFD24A"),
            (new(@"\+(30 )?Spirit"), "#7FE6FF"),
            (new(@"\+\d+% Cold res"), "#A8CCFF"),
            (new(@"\+\d+% Fire res"), "#FF9A7A"),
            (new(@"\+\d+% Lightning res"), "#FFF07A"),
            (new(@"\+\d+ Life"), "#FF9FB0"),
            (new(@"\+\d+% Mana(?= \()"), "#AAB8FF"),
            (new(@"\+1 ô Charm"), "#C9A0FF"),
            (new(@"\+\d+% hồi Life/Mana từ Flask"), "#C9A0FF"),
            (new(@"[Aa]scension \d"), "#FF9FE5"),
            (new(@"buff vĩnh viễn"), "#C9A0FF"),
        };

        public static List<(string label, string color, bool optional)> Marks(Zone z) =>
            MarkRules.SelectMany(r =>
                    z.Must.Concat(z.Reward).Select(t => (m: r.text.Match(t), optional: false))
                        .Concat(z.Optional.Select(t => (m: r.text.Match(t), optional: true)))
                        .Where(x => x.m.Success).Take(1)
                        .Select(x => (x.m.Value, r.color, x.optional)))
                .ToList();

        // Phần lớn dòng log không liên quan: lọc bằng chuỗi trước, khỏi chạy cả loạt regex.
        public static bool Relevant(string line) =>
            line.Contains("] : ", StringComparison.Ordinal) || line.Contains("[SCENE]", StringComparison.Ordinal)
            || line.Contains("Generating level", StringComparison.Ordinal);

        static readonly Regex Entered = new(@"\] (?:: You have entered (?<z>.+?)\.|\[SCENE\] Set Source \[(?<z>[^\]]+)\])\s*$");
        static readonly Regex Area = new(@"Generating level (\d+) area ""([^""]+)""");
        static readonly Regex Level = new(@"\] : .+? \([^)]+\) is now level (\d+)");
        static readonly Regex Received = new(@"\] : [^:]*?(?:has|have) received (.+)");

        public static string ParseZone(string logLine)
        {
            var m = Entered.Match(logLine);
            return m.Success ? m.Groups["z"].Value : null;
        }

        public static bool ParseArea(string line, out int level, out bool town)
        {
            var m = Area.Match(line);
            level = m.Success ? int.Parse(m.Groups[1].Value) : 0;
            town = m.Success && m.Groups[2].Value.EndsWith("_town", StringComparison.OrdinalIgnoreCase);
            return m.Success;
        }

        static readonly Regex Joined = new(@"\] : (.+?) has joined the area\.");

        public static string ParseJoined(string line)
        {
            var m = Joined.Match(line);
            return m.Success ? m.Groups[1].Value : null;
        }

        public static int ParseLevel(string line)
        {
            var m = Level.Match(line);
            return m.Success ? int.Parse(m.Groups[1].Value) : 0;
        }

        public static string ParseReceived(string line)
        {
            var m = Received.Match(line);
            return m.Success ? m.Groups[1].Value : null;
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

        string BonusKey(int zone, string label) => $"bonus|{_zones[zone].Act}|{_zones[zone].Name}|{label}";
        public bool Earned(int zone, string label) => _s.Done.Contains(BonusKey(zone, label));

        // Tích / bỏ tích. Tích xong việc cuối của vùng đang đứng thì tự sang vùng sau.
        public void Toggle(int zone, int task)
        {
            if (!_s.Done.Add(Key(zone, task))) { _s.Done.Remove(Key(zone, task)); return; }
            if (!Complete(zone)) return;
            if (zone == _s.Index && zone + 1 < _zones.Count) _s.Index = zone + 1;
        }

        public void FinishAll(int zone)
        {
            for (int t = 0; t < _zones[zone].Must.Length; t++) _s.Done.Add(Key(zone, t));
        }

        public void Dismiss(int zone) => _s.Debts.Remove(zone);

        // Vùng nợ đã làm xong hết (và không còn thiếu thưởng) → thôi nhắc.
        public void Settle() => _s.Debts.RemoveAll(i => Complete(i) && !Owes(i));

        // Còn nợ thưởng: chỉ tính thưởng mà game có ghi log (điểm Weapon Set). Spirit / máu / kháng không ghi → nhắc là báo sai.
        bool Owes(int zone) => Guide.Bonuses(_zones[zone]).Any(b => b.log == "Weapon Set" && !Earned(zone, b.label));

        // Tự tích được việc sau trong vùng → các việc đứng trước mà bảng nhiệm vụ không báo được (`ruled` = false) coi như xong.
        public void FillBefore(int zone, int task, Func<string, bool> ruled)
        {
            for (int t = 0; t < task; t++)
                if (!ruled(Key(zone, t))) _s.Done.Add(Key(zone, t));
        }

        // Chuyển vùng bằng tay.
        public void MoveTo(int index)
        {
            index = Math.Clamp(index, 0, _zones.Count - 1);
            _s.Debts.Remove(index);
            _s.Index = index;
        }

        // Đi tiếp theo game: vùng vừa rời coi như xong; vùng nhảy qua / thưởng chưa nhận thì nhắc.
        void Advance(int index)
        {
            if (index > _s.Index && index - _s.Index <= 4)
            {
                for (int i = _s.Index; i < index; i++)
                {
                    bool skipped = i != _s.Index && !Complete(i) && !_zones[i].Skippable;
                    if (i == _s.Index) FinishAll(i);
                    if (skipped || Owes(i))
                    {
                        _s.Debts.Remove(i);
                        _s.Debts.Add(i);
                    }
                }
            }
            MoveTo(index);
        }

        // Game báo nhận thưởng → đánh dấu thưởng gần vị trí hiện tại nhất.
        public bool Receive(string what)
        {
            foreach (int i in Enumerable.Range(0, _zones.Count)
                         .Where(i => i >= _s.Index - 4 && i <= _s.Index + 1 || _s.Debts.Contains(i))
                         .OrderBy(i => Math.Abs(i - _s.Index)))
                foreach (var (label, log) in Guide.Bonuses(_zones[i]))
                    if (what.Contains(log, StringComparison.OrdinalIgnoreCase) && !Earned(i, label))
                    {
                        _s.Done.Add(BonusKey(i, label));
                        // Nhận thưởng = việc ghi thưởng đó đã xong.
                        for (int t = 0; t < _zones[i].Must.Length; t++)
                            if (_zones[i].Must[t].Contains(label) && !IsDone(i, t)) Toggle(i, t);
                        if (Complete(i) && !Owes(i)) _s.Debts.Remove(i);
                        return true;
                    }
            return false;
        }

        // Người cùng tổ đội (game báo "has joined the area"): bỏ qua cấp / thưởng của họ.
        readonly HashSet<string> _others = new();
        bool FromOther(string line) => _others.Any(n => line.Contains($"] : {n} ", StringComparison.Ordinal));

        // Một dòng log game → cập nhật tiến độ. true = cần vẽ lại.
        public bool Feed(string line)
        {
            if (!Guide.Relevant(line)) return false;
            if (Guide.ParseArea(line, out int area, out bool town)) { _s.AreaLevel = area; _s.InTown = town; return true; }
            var joined = Guide.ParseJoined(line);
            if (joined != null) { _others.Add(joined); return false; }
            if (FromOther(line)) return false;
            int level = Guide.ParseLevel(line);
            if (level > 0) { _s.CharLevel = level; return true; }
            var got = Guide.ParseReceived(line);
            if (got != null) return Receive(got);
            var name = Guide.ParseZone(line);
            return name != null && Enter(name);
        }

        // Game báo vừa vào vùng `name`.
        public bool Enter(string name)
        {
            // Vào lại vùng đầu tiên khi đã đi xa = nhân vật mới.
            if (_s.Index > 3 && Guide.Normalize(name) == Guide.Normalize(_zones[0].Name)) { Reset(); return true; }
            int i = Guide.Match(_zones, _s.Index, name);
            // Vùng đi hai lần (Cemetery…): lượt trước xong rồi thì đây là lượt sau đang chờ phía trước.
            if (i >= 0 && i < _s.Index && Complete(i))
                i = Enumerable.Range(_s.Index + 1, Math.Max(0, Math.Min(4, _zones.Count - _s.Index - 1)))
                    // Chỉ khi mọi vùng xen giữa đã xong (đang giữa hai lăng mà quay về thì đứng yên).
                    .Where(j => Guide.Normalize(_zones[j].Name) == Guide.Normalize(name) && !Complete(j)
                        && Enumerable.Range(_s.Index + 1, j - _s.Index - 1).All(Complete))
                    .DefaultIfEmpty(-1).First();
            if (i < 0) return false;
            Advance(i);
            return true;
        }

        // Xoá tiến độ của act đang đứng, về vùng đầu act.
        public void ResetAct()
        {
            int act = _zones[_s.Index].Act;
            _s.Done.RemoveWhere(k => k.StartsWith($"{act}|") || k.StartsWith($"bonus|{act}|"));
            _s.Debts.RemoveAll(i => _zones[i].Act == act);
            _s.Index = Enumerable.Range(0, _zones.Count).First(i => _zones[i].Act == act);
        }

        public void Reset()
        {
            _s.Done.Clear();
            _s.Debts.Clear();
            _s.Index = 0;
            _s.CharLevel = 0;
            _s.AreaLevel = 0;
        }
    }

    // Đọc phần mới thêm vào Client.txt (chỉ đọc, không đụng vào game).
    public class LogTail
    {
        string _path;
        long _pos;
        string _partial = "";

        public string Path => _path;
        public long Position => _pos;

        // resume = vị trí đọc dở lần trước; không có thì đọc lại 200 KB cuối để biết đang ở đâu.
        public void Open(string path, long resume)
        {
            _path = path;
            _partial = "";
            long length = File.Exists(path) ? new FileInfo(path).Length : 0;
            _pos = resume >= 0 && resume <= length ? resume : Math.Max(0, length - 200_000);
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
        public double PanelWidth { get; set; } = 270;
        public double TextSize { get; set; } = 13.5;
        public double Alpha { get; set; } = 0.85;       // độ đậm của bảng khi không rê chuột vào
        public int Look { get; set; }                   // đời giao diện của file cài đặt
        public double AnchorX { get; set; } = 0.005;    // vị trí so với cửa sổ game (tỉ lệ)
        public double AnchorY { get; set; } = 0.09;
        public int CharLevel { get; set; }
        public int AreaLevel { get; set; }
        public bool InTown { get; set; }
        public long LogPos { get; set; } = -1;
        public bool ShowOptional { get; set; }
        public bool Locked { get; set; }
        public bool AutoTick { get; set; } = true;    // đọc bảng nhiệm vụ để tự tích
        public bool Collapsed { get; set; }             // thu gọn còn một dòng
        public bool CenterGame { get; set; } = true;    // game Windowed: tự đặt cửa sổ game vào giữa màn hình
        public string LogPath { get; set; }
        public HashSet<string> Done { get; set; } = new();
        public List<int> Debts { get; set; } = new();

        public static Settings Load(string path)
        {
            Settings s;
            try { s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Guide.Json); }
            catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException) { s = new Settings(); }
            // Cài đặt từ bản cũ (bảng to, đậm) → đổi một lần sang cỡ mặc định mới; sau đó tôn trọng lựa chọn ở menu khay.
            if (s.Look < 3) { s.PanelWidth = 270; s.TextSize = 13.5; s.Alpha = 0.85; s.Look = 3; }
            return s;
        }

        public void Save(string path)
        {
            try { File.WriteAllText(path, JsonSerializer.Serialize(this, Guide.Json)); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }
}
