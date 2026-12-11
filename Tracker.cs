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

        // Chỉ giữ chữ a–z; chữ OCR đọc thành có dấu (é, å, ö) đưa về chữ gốc thay vì bỏ.
        static string Letters(string s) => new(s.Normalize(System.Text.NormalizationForm.FormD).ToLowerInvariant().Where(c => c >= 'a' && c <= 'z').ToArray());

        // Tên vùng → chữ để tìm trong câu nhiệm vụ (bỏ "the" đầu: game viết "Travel to the Grelwood" lẫn "Search Grelwood").
        static string ZoneKey(string name) { var k = Letters(name); return k.StartsWith("the") && k.Length > 6 ? k[3..] : k; }

        IReadOnlyList<Zone> _zones;                             // danh sách vùng của guide, có từ lượt Feed đầu
        Dictionary<(string q, int o), List<int>> _mentions;     // bước (quest, thứ tự) → vùng nhắc tên trong câu (lần đầu trong act)

        void Bind(IReadOnlyList<Zone> zones)
        {
            if (_zones == zones) return;
            _zones = zones; _byQuest = null;
            _mentions = new();
            foreach (var q in _quests)
                foreach (var st in q.Steps)
                {
                    var text = Letters(st.M);
                    var hit = Enumerable.Range(0, zones.Count)
                        .Where(i => zones[i].Act == q.Act && text.Contains(ZoneKey(zones[i].Name)))
                        .GroupBy(i => zones[i].Name).Select(g => g.Min()).ToList();
                    if (hit.Count == 0) continue;
                    var key = (q.Id, st.O);
                    if (!_mentions.TryGetValue(key, out var l)) _mentions[key] = l = new();
                    l.AddRange(hit);
                }
        }

        // Câu game tự sinh khi việc nằm ở vùng khác: "Travel to <vùng>". Trả bước tương ứng của quest, hoặc MinValue.
        int Travel(Quest q, string text)
        {
            if (_zones == null) return int.MinValue;
            int at = text.IndexOf("travelto", StringComparison.Ordinal);
            if (at < 0) return int.MinValue;
            var rest = text[(at + 8)..];
            if (rest.StartsWith("the")) rest = rest[3..];
            _byQuest ??= BuildByQuest(_zones);
            if (!_byQuest.TryGetValue(q.Id, out var rs)) return int.MinValue;
            // Việc của quest nằm ở vùng tên đó → quest đang ở mốc của việc đầu tiên tại vùng ấy.
            var there = rs.Where(x => _zones[x.zone].Act == q.Act && rest.StartsWith(ZoneKey(_zones[x.zone].Name))).ToList();
            return there.Count == 0 ? int.MinValue : there.Max(x => x.before);
        }

        // Tìm `pattern` gần đúng trong `text`: trả vị trí kết thúc, -1 nếu sai quá 1/7 số chữ (ít nhất cho sai 1).
        static int Find(string text, string pattern) => Near(text, pattern, Math.Max(1, pattern.Length / 7)).end;

        // Vị trí kết thúc + số chữ sai của đoạn giống `pattern` nhất trong `text` (chỉ nhận khi sai ≤ limit).
        static (int end, int dist) Near(string text, string pattern, int limit)
        {
            int m = pattern.Length;
            if (m == 0) return (-1, 0);
            var col = Enumerable.Range(0, m + 1).ToArray();
            int best = limit + 1, end = -1;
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
            return (end, best);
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
                    if (order == int.MinValue) order = Travel(q, rest);
                    // Chữ đọc quá nát: lấy câu giống nhất nếu sai ≤ 1/4 và hơn hẳn câu thứ nhì.
                    if (order == int.MinValue && rest.Length >= 12)
                    {
                        var tries = q.Steps.Select(st => (st.O, key: Letters(st.M))).Where(x => x.key.Length >= 12)
                            .Select(x => (x.O, d: Near(rest, x.key, x.key.Length / 4).dist / (double)x.key.Length))
                            .Where(x => x.d <= 0.25).OrderBy(x => x.d).ToList();
                        if (tries.Count > 0 && (tries.Count == 1 || tries[1].d - tries[0].d >= 0.05 || tries.TakeWhile(x => x.d == tries[0].d).All(x => x.O == tries[0].O)))
                            order = tries[0].O;
                    }
                    if (order > int.MinValue) seen[q.Id] = order;
                }
            return seen;
        }

        // Một lượt đọc màn hình. Chỉ tin khi hai lượt liền nhau giống nhau. true = có việc vừa được tích.
        public bool Feed(IEnumerable<string> lines, IReadOnlyList<Zone> zones, Settings s, Progress progress)
        {
            Bind(zones);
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
            int act = zones[s.Index].Act;
            var (low, pos) = Locate(sure, act);
            // Lần đọc chắc đầu tiên (mở app giữa chừng): quét cả act để bắt kịp tiến độ thật.
            bool catchUp = !_synced;
            _synced = true;
            var near = Enumerable.Range(0, zones.Count)
                .Where(i => catchUp ? zones[i].Act == act : i >= s.Index - 4 && i <= s.Index + 1 || s.Debts.Contains(i)).ToList();
            foreach (int i in near)
                for (int t = 0; t < zones[i].Must.Length; t++)
                {
                    var key = $"{zones[i].Act}|{zones[i].Name}|{zones[i].Must[t]}";
                    if (!_rules.TryGetValue(key, out var r)) continue;
                    // Quest xong thì biến mất khỏi bảng: vắng mà việc nằm trước vị trí suy ra → coi như xong hẳn.
                    int o;
                    if (!sure.TryGetValue(r.Q, out o))
                    {
                        if (pos < 0 || i >= pos) continue;
                        o = -1;
                    }
                    if (o >= r.Before) continue;
                    if (progress.IsDone(i, t) || !_ticked.Add($"{i}|{t}")) continue;
                    progress.Toggle(i, t);
                    changed = true;
                }
            // Bắt kịp: mọi vùng trước vị trí đã đi qua → tích hết, trừ việc mà quest còn hiện trên bảng chưa làm (ghi nợ).
            if (catchUp && pos > s.Index)
            {
                for (int i = 0; i < pos; i++)
                {
                    if (zones[i].Act != act) continue;
                    bool owed = false;
                    for (int t = 0; t < zones[i].Must.Length; t++)
                    {
                        if (progress.IsDone(i, t)) continue;
                        if (_rules.TryGetValue($"{zones[i].Act}|{zones[i].Name}|{zones[i].Must[t]}", out var r)
                            && sure.TryGetValue(r.Q, out int o) && o >= r.Before) { owed = true; continue; }
                        progress.Toggle(i, t);
                        _ticked.Add($"{i}|{t}");
                    }
                    if (owed && !s.Debts.Contains(i)) s.Debts.Add(i);
                }
                progress.MoveTo(pos);
                changed = true;
            }
            if (catchUp)
                while (s.Index + 1 < zones.Count && zones[s.Index + 1].Act == act && progress.Complete(s.Index)) progress.MoveTo(s.Index + 1);
            LastLow = low; LastPos = pos;
            return changed;
        }

        public int LastLow { get; private set; } = -1;   // để kiểm thử / ghi log
        public int LastPos { get; private set; } = -1;

        // Mô hình vị trí từ bảng nhiệm vụ (thứ tự bước giảm dần khi tiến, bước có thứ tự > bước đang hiện là đã xong):
        //   low = vùng xa nhất CHẮC CHẮN đã tới: vùng của việc đã xong (theo luật) hoặc vùng được nhắc tên trong bước đã xong.
        //   pos = vùng đầu tiên từ low trở đi còn việc dở của một quest đang hiện; không có thì = low.
        // Việc dở nằm trước low = người chơi đã bỏ qua (nợ), không kéo vị trí lùi lại.
        public (int low, int pos) Locate(IReadOnlyDictionary<string, int> seen, int act)
        {
            if (_zones == null) return (-1, -1);
            _byQuest ??= BuildByQuest(_zones);
            int low = -1;
            var pending = new List<int>();
            foreach (var (q, o) in seen)
            {
                if (_byQuest.TryGetValue(q, out var rs))
                    foreach (var (zone, before) in rs)
                        if (_zones[zone].Act != act) continue;
                        else if (o < before) low = Math.Max(low, zone);
                        else pending.Add(zone);
                foreach (var ((mq, mo), zs) in _mentions)
                    if (mq == q && mo > o) low = Math.Max(low, zs.Where(z => _zones[z].Act == act).DefaultIfEmpty(-1).Max());
            }
            var ahead = pending.Where(z => z >= low).ToList();
            int pos = ahead.Count > 0 ? ahead.Min() : low;
            return (low, pos);
        }
    }
}
