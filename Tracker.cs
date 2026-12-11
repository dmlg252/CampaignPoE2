using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// Khớp chữ đọc được trên bảng nhiệm vụ của game với bước trong quests.json, rồi tự tích việc tương ứng.
namespace CampaignPoE2
{
    public class QuestStep { public int O { get; set; } public string M { get; set; } }
    public class Quest { public string Id { get; set; } public int Act { get; set; } public string Name { get; set; } public QuestStep[] Steps { get; set; } }
    // Việc coi như xong khi bảng nhiệm vụ hiện quest Q ở bước có thứ tự < Before (thứ tự giảm dần khi tiến).
    public class AutoRule { public string Key { get; set; } public string Q { get; set; } public int Before { get; set; } }

    public class Tracker
    {
        readonly List<Quest> _quests;
        readonly Dictionary<string, AutoRule> _rules;
        readonly Dictionary<string, int> _idx;      // thứ tự quest trong quests.json (≈ thứ tự trong game)
        Dictionary<string, int> _last = new();
        readonly HashSet<string> _ticked = new();   // mỗi việc chỉ tự tích một lần: người chơi bỏ tích thì thôi

        public Tracker(List<Quest> quests, IEnumerable<AutoRule> rules)
        {
            _quests = quests;
            _rules = rules.ToDictionary(r => r.Key);
            _idx = quests.Select((q, i) => (q.Id, i)).ToDictionary(x => x.Id, x => x.i);
        }

        static T Embedded<T>(string name)
        {
            using var s = typeof(Tracker).Assembly.GetManifestResourceStream(name);
            return JsonSerializer.Deserialize<T>(s, Guide.Json);
        }

        public static Tracker Load() => new(Embedded<List<Quest>>("quests.json"), Embedded<List<AutoRule>>("autotick.json"));

        public IEnumerable<AutoRule> Rules => _rules.Values;
        public IEnumerable<Quest> Quests => _quests;

        public bool Unsure { get; private set; }    // lượt vừa đọc khác lượt trước

        // Chơi lại (reset): cho tự tích lại từ đầu.
        public void Reset() { _ticked.Clear(); _last.Clear(); _synced = false; _probeAct = 0; }
        Dictionary<string, List<(int zone, int before)>> _byQuest;   // quest → các việc của nó nằm ở vùng nào

        Dictionary<string, List<(int zone, int before)>> BuildByQuest(IReadOnlyList<Zone> zones)
        {
            var map = new Dictionary<string, List<(int, int)>>();
            for (int i = 0; i < zones.Count; i++)
                foreach (var m in zones[i].Must)
                    if (_rules.TryGetValue($"{zones[i].Act}|{zones[i].Name}|{m}", out var r))
                    {
                        if (!map.TryGetValue(r.Q, out var l)) map[r.Q] = l = new();
                        l.Add((i, r.Before));
                    }
            return map;
        }

        int _probeAct;  // act khác đoán được ở lượt đọc trước
        bool _synced;   // false = chưa bắt kịp tiến độ lần nào

        static string Letters(string s) => new(s.ToLowerInvariant().Where(c => c >= 'a' && c <= 'z').ToArray());

        // Tìm `pattern` gần đúng trong `text`: trả vị trí kết thúc, -1 nếu sai quá 1/7 số chữ (ít nhất cho sai 1).
        static int Find(string text, string pattern)
        {
            int m = pattern.Length;
            if (m == 0) return -1;
            var col = Enumerable.Range(0, m + 1).ToArray();
            int best = Math.Max(1, m / 7) + 1, end = -1;
            for (int j = 0; j < text.Length; j++)
            {
                int diag = col[0];
                for (int i = 1; i <= m; i++)
                {
                    int up = col[i];
                    col[i] = Math.Min(diag + (pattern[i - 1] == text[j] ? 0 : 1), Math.Min(up, col[i - 1]) + 1);
                    diag = up;
                }
                if (col[m] < best) { best = col[m]; end = j + 1; }
            }
            return end;
        }

        static bool Same(string a, string b) => Math.Abs(a.Length - b.Length) <= b.Length / 8 && Find(a, b) >= 0;

        // Dòng chữ (từ trên xuống) → bước hiện tại của từng quest trong act đó.
        public Dictionary<string, int> Parse(IEnumerable<string> lines, int act)
        {
            var blocks = new List<(List<Quest> quests, System.Text.StringBuilder text)>();
            foreach (var line in lines.Select(Letters))
            {
                // Nhận tên quest của mọi act để chữ của quest act khác không bị gán cho quest phía trên.
                var heads = _quests.Where(q => Same(line, Letters(q.Name))).ToList();
                if (heads.Count > 0) blocks.Add((heads.Where(q => q.Act == act).ToList(), new()));
                else if (blocks.Count > 0) blocks[^1].text.Append(line);
            }

            var seen = new Dictionary<string, int>();
            foreach (var (heads, text) in blocks)
                foreach (var q in heads)
                {
                    var rest = text.ToString();
                    int order = int.MinValue;
                    // Câu dài khớp trước rồi cắt đi, để câu ngắn nằm trong nó không khớp ké.
                    foreach (var g in q.Steps.GroupBy(s => Letters(s.M)).OrderByDescending(g => g.Key.Length))
                    {
                        if (g.Key.Length < 8) continue;
                        int end = Find(rest, g.Key);
                        if (end < 0) continue;
                        rest = rest.Remove(Math.Max(0, end - g.Key.Length), Math.Min(g.Key.Length, end));
                        order = Math.Max(order, g.Max(s => s.O));   // còn dòng ở bước trước thì tính theo nó
                    }
                    if (order > int.MinValue) seen[q.Id] = order;
                }
            return seen;
        }

        // Một lượt đọc màn hình. Chỉ tin khi hai lượt liền nhau giống nhau. true = có việc vừa được tích.
        public bool Feed(IEnumerable<string> lines, IReadOnlyList<Zone> zones, Settings s, Progress progress)
        {
            var lineList = lines as IReadOnlyList<string> ?? lines.ToList();
            var seen = Parse(lineList, zones[s.Index].Act);
            // Chưa bắt kịp mà bảng không có quest nào của act đang hiện: thử act khác, hai lượt liền cùng act thì chuyển sang.
            if (!_synced && seen.Count == 0)
            {
                int bestAct = 0; Dictionary<string, int> best = null;
                foreach (int a in zones.Select(z => z.Act).Distinct())
                {
                    if (a == zones[s.Index].Act) continue;
                    var other = Parse(lineList, a);
                    if (other.Count > (best?.Count ?? 0)) { best = other; bestAct = a; }
                }
                if (best == null) { _probeAct = 0; return false; }
                bool again = _probeAct == bestAct;
                _probeAct = bestAct; _last = best; Unsure = !again;
                if (!again) return false;
                progress.MoveTo(zones.ToList().FindIndex(z => z.Act == bestAct));
                seen = best;
            }
            var sure = seen.Where(x => _last.TryGetValue(x.Key, out int o) && o == x.Value).ToDictionary(x => x.Key, x => x.Value);
            Unsure = sure.Count < seen.Count;
            _last = seen;
            if (sure.Count == 0) return false;

            bool changed = false;
            int far = -1;
            // Mốc tiến độ F: vùng xa nhất mà các quest đang hiện trên bảng cho thấy người chơi đã tới.
            // Mỗi quest hiện → vùng của việc đầu tiên nó còn dở (hoặc việc cuối cùng nếu hết việc). Quest vắng mà việc nằm ở vùng trước F → đã xong.
            _byQuest ??= BuildByQuest(zones);
            int front = -1;
            foreach (var (q, o) in sure)
            {
                if (!_byQuest.TryGetValue(q, out var rs) || rs.Count == 0) continue;
                var pending = rs.Where(x => o >= x.before).Select(x => x.zone).ToList();
                front = Math.Max(front, pending.Count > 0 ? pending.Min() : rs.Max(x => x.zone));
            }
            // Lần đọc chắc đầu tiên (mở app giữa chừng): quét cả act để bắt kịp tiến độ thật.
            bool catchUp = !_synced;
            _synced = true;
            int act = zones[s.Index].Act;
            var near = Enumerable.Range(0, zones.Count)
                .Where(i => catchUp ? zones[i].Act == act : i >= s.Index - 4 && i <= s.Index + 1 || s.Debts.Contains(i)).ToList();
            foreach (int i in near)
                for (int t = 0; t < zones[i].Must.Length; t++)
                {
                    var key = $"{zones[i].Act}|{zones[i].Name}|{zones[i].Must[t]}";
                    if (!_rules.TryGetValue(key, out var r)) continue;
                    // Quest xong thì biến mất khỏi bảng: vắng mà đã thấy quest sau nó → coi như xong hẳn.
                    int o;
                    if (!sure.TryGetValue(r.Q, out o))
                    {
                        if (i >= front) continue;
                        o = -1;
                    }
                    if (o >= r.Before) continue;
                    if (progress.IsDone(i, t) || !_ticked.Add($"{i}|{t}")) continue;
                    progress.Toggle(i, t);
                    changed = true;
                    far = Math.Max(far, i);
                }
            // Bắt kịp xong: nhảy tới vùng xa nhất đã tích được, rồi qua các vùng đã xong hết việc.
            if (catchUp && changed)
            {
                if (far > s.Index) progress.MoveTo(far);
                while (s.Index + 1 < zones.Count && zones[s.Index + 1].Act == act && progress.Complete(s.Index)) progress.MoveTo(s.Index + 1);
            }
            return changed;
        }
    }
}
