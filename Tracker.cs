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
        readonly Dictionary<string, int> _idx;      // thứ tự quest trong quests.json (≈ thứ tự nhận trong game)
        readonly HashSet<string> _ruled;            // quest có luật tự tích
        Dictionary<string, int> _last = new();
        readonly HashSet<string> _ticked = new();   // mỗi việc chỉ tự tích một lần: người chơi bỏ tích thì thôi

        public Tracker(List<Quest> quests, IEnumerable<AutoRule> rules)
        {
            _quests = quests;
            _rules = rules.ToDictionary(r => r.Key);
            _idx = quests.Select((q, i) => (q.Id, i)).ToDictionary(x => x.Id, x => x.i);
            _ruled = _rules.Values.Select(r => r.Q).ToHashSet();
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
        Dictionary<(string q, int o), List<int>> _goes;         // bước → vùng mà bước đó bảo đi tới ("Travel to X", "Enter X", "Find X"…)
        Dictionary<(string q, int o), List<int>> _names;        // bước → mọi vùng được nhắc tên
        Dictionary<string, Quest> _byId;

        static readonly string[] Verbs = { "travelto", "travelthrough", "goto", "enter", "find", "findtheentranceto", "searchfor", "search", "explore", "returnto" };

        public void Bind(IReadOnlyList<Zone> zones)
        {
            if (_zones == zones) return;
            _zones = zones; _byQuest = null;
            _goes = new(); _names = new();
            _byId = _quests.ToDictionary(q => q.Id);
            foreach (var q in _quests)
                foreach (var st in q.Steps)
                {
                    var text = Letters(st.M);
                    // Lần đầu tên vùng xuất hiện trong act (vùng đi lại hai lần: lấy lần đầu cho chắc).
                    var first = Enumerable.Range(0, zones.Count).Where(i => zones[i].Act == q.Act)
                        .GroupBy(i => zones[i].Name).Select(g => g.Min()).ToList();
                    var named = first.Where(i => text.Contains(ZoneKey(zones[i].Name))).ToList();
                    var goes = named.Where(i => Verbs.Any(v => text.Contains(v + ZoneKey(zones[i].Name)) || text.Contains(v + "the" + ZoneKey(zones[i].Name)))).ToList();
                    Add(_names, (q.Id, st.O), named);
                    Add(_goes, (q.Id, st.O), goes);
                }
            static void Add(Dictionary<(string, int), List<int>> d, (string, int) k, List<int> v)
            {
                if (v.Count == 0) return;
                if (!d.TryGetValue(k, out var l)) d[k] = l = new();
                l.AddRange(v);
            }
        }

        // Vùng xa nhất chắc chắn đã tới theo bước hiện tại `o` của quest: bước đã qua (thứ tự lớn hơn) bảo "đi tới X",
        // và bước hiện tại lẫn các bước sau không còn nhắc X (còn nhắc = vẫn đang tìm đường tới X / nhánh khác).
        public int Reached(Quest q, int o)
        {
            // Quest rẽ nhánh lặp lại câu ở nhiều bước: vùng còn được nhắc ở bước hiện tại hoặc bước sau thì chưa chắc đã tới.
            var now = q.Steps.Where(s => s.O <= o).SelectMany(s => _names.GetValueOrDefault((q.Id, s.O)) ?? new()).ToHashSet();
            int low = -1;
            foreach (var st in q.Steps)
                if (st.O > o && _goes.TryGetValue((q.Id, st.O), out var zs))
                    foreach (var zi in zs)
                        if (!now.Contains(zi)) low = Math.Max(low, zi);
            return low;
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
        internal static (int end, int dist) Near(string text, string pattern, int limit)
        {
            int m = pattern.Length;
            if (m == 0) return (-1, 0);
            if (m <= 64 && Plain(pattern) && Plain(text)) return Myers(text, pattern, limit);
            return Columns(text, pattern, limit);
        }

        internal static (int end, int dist) Columns(string text, string pattern, int limit)
        {
            int m = pattern.Length;
            Span<int> col = m < 256 ? stackalloc int[m + 1] : new int[m + 1];   // không cấp phát bộ nhớ mỗi lần so
            for (int i = 0; i <= m; i++) col[i] = i;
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

        static bool Plain(string s) { foreach (char c in s) if (c < 'a' || c > 'z') return false; return true; }

        // Cùng kết quả với cách tính theo cột ở trên, nhưng mỗi chữ của `text` chỉ tốn vài phép tính bit (Myers 1999, câu ≤ 64 chữ).
        static (int end, int dist) Myers(string text, string pattern, int limit)
        {
            int m = pattern.Length;
            Span<ulong> peq = stackalloc ulong[26];
            for (int i = 0; i < m; i++) peq[pattern[i] - 'a'] |= 1UL << i;
            ulong pv = ~0UL, mv = 0, last = 1UL << (m - 1);
            int score = m, best = limit + 1, end = -1;
            for (int j = 0; j < text.Length; j++)
            {
                ulong eq = peq[text[j] - 'a'];
                ulong xv = eq | mv;
                ulong xh = (((eq & pv) + pv) ^ pv) | eq;
                ulong ph = mv | ~(xh | pv);
                ulong mh = pv & xh;
                if ((ph & last) != 0) score++;
                else if ((mh & last) != 0) score--;
                ph <<= 1; mh <<= 1;                 // không đẩy 1 vào: đoạn khớp được bắt đầu ở bất kỳ đâu trong text
                pv = mh | ~(xv | ph);
                mv = ph & xv;
                if (score < best) { best = score; end = j + 1; }
            }
            return (end, best);
        }

        readonly Dictionary<Quest, string> _nameKey = new();
        readonly Dictionary<string, List<Quest>> _heads = new();   // dòng chữ → quest có tên khớp (mọi act), nhớ lại giữa các lượt
        readonly Dictionary<Quest, (string key, int o, int safe, int min)[]> _groups = new();
        string Name(Quest q) => _nameKey.TryGetValue(q, out var k) ? k : _nameKey[q] = Letters(q.Name);
        // Câu của quest (chỉ chữ) + từng dòng của câu nhiều dòng; gộp câu trùng, giữ thứ tự lớn nhất.
        // safe = thứ tự lớn nhất trong các câu chứa câu này (câu ngắn khớp ké câu dài bị OCR làm nát → lấy bước sớm hơn cho chắc).
        (string key, int o, int safe, int min)[] Groups(Quest q)
        {
            if (_groups.TryGetValue(q, out var g)) return g;
            var all = q.Steps.SelectMany(s => s.M.Split('\n').Select(l => (key: Letters(l), s.O, line: true)).Where(x => x.key.Length >= 12)
                    .Append((key: Letters(s.M), s.O, line: false)))
                .GroupBy(x => x.key).Select(x => (key: x.Key, o: x.Max(y => y.O), min: x.Min(y => y.O))).ToList();
            return _groups[q] = all.Select(x => (x.key, x.o, all.Where(y => y.key.Contains(x.key)).Max(y => y.o), x.min)).ToArray();
        }

        static bool Same(string a, string b) => Math.Abs(a.Length - b.Length) <= b.Length / 8 && Find(a, b) >= 0;

        // Dòng chữ (từ trên xuống) → bước hiện tại của từng quest trong act đó.
        public const string Lost = "?";   // dấu trong `vague`: có thể một quest trên bảng bị đọc mất

        public Dictionary<string, int> Parse(IEnumerable<string> lines, int act, HashSet<string> vague = null)
        {
            var blocks = new List<(List<Quest> quests, System.Text.StringBuilder text)>();
            var orphan = new System.Text.StringBuilder();   // chữ không thuộc quest nào của act: trước tên đầu tiên, trong khối quest league/act khác
            foreach (var line in lines.Select(Letters))
            {
                // Nhận tên quest của mọi act để chữ của quest act khác không bị gán cho quest phía trên.
                if (!_heads.TryGetValue(line, out var heads))
                {
                    if (_heads.Count > 2000) _heads.Clear();
                    _heads[line] = heads = _quests.Where(q => Same(line, Name(q))).ToList();
                }
                if (heads.Count > 0) blocks.Add((heads.Where(q => q.Act == act).ToList(), new()));
                else if (blocks.Count > 0) blocks[^1].text.Append(line);
                else orphan.Append(line);
            }

            var seen = new Dictionary<string, int>();
            foreach (var (heads, text) in blocks)
                if (heads.Count == 0) orphan.Append(text);
            foreach (var (heads, text) in blocks)
                foreach (var q in heads)
                {
                    var rest = text.ToString();
                    int order = int.MinValue;
                    // Lần lượt lấy câu khớp ít sai nhất (bằng nhau thì câu dài hơn) rồi cắt đi,
                    // để câu ngắn nằm trong câu dài không khớp ké và câu gần giống ("Enter…"/"Explore…") không lấn nhau.
                    var left = Groups(q).Where(g => g.key.Length >= 5).ToList();   // câu 5-7 chữ (Set Sail) phải khớp đúng y
                    var hit = new List<(int o, int safe, int min)>();
                    while (left.Count > 0)
                    {
                        int bi = -1, bd = int.MaxValue, be = -1;
                        for (int k = 0; k < left.Count; k++)
                        {
                            var (end, d) = Near(rest, left[k].key, left[k].key.Length < 8 ? 0 : Math.Max(1, left[k].key.Length / 7));
                            if (end < 0) continue;
                            if (d < bd || d == bd && left[k].key.Length > left[bi].key.Length) { bi = k; bd = d; be = end; }
                        }
                        if (bi < 0) break;
                        var key = left[bi].key;
                        rest = rest.Remove(Math.Max(0, be - key.Length), Math.Min(key.Length, be));
                        hit.Add((left[bi].o, left[bi].safe, left[bi].min));
                        left.RemoveAt(bi);
                    }
                    // Còn thừa chữ không khớp gì = có câu dài bị đọc nát → câu ngắn chưa chắc đúng bước, lấy bước sớm nhất chứa nó.
                    // Nhiều dòng thì tính theo dòng ở bước trước nhất (thứ tự lớn nhất).
                    if (hit.Count > 0) order = hit.Max(h => rest.Length >= 6 ? h.safe : h.o);
                    // Đọc rõ: mọi chữ đều khớp, và câu không lặp lại ở bước khác nằm bên kia mốc của một luật (câu trùng = mơ hồ).
                    bool clear = hit.Count > 0 && rest.Length < 6
                        && !hit.Any(h => _rules.Values.Any(r => r.Q == q.Id && r.Before > h.min && r.Before <= h.o));
                    if (order == int.MinValue) order = Travel(q, rest);
                    // Chữ đọc quá nát: lấy câu giống nhất nếu sai ≤ 1/4 và hơn hẳn câu thứ nhì.
                    if (order == int.MinValue && rest.Length >= 12)
                    {
                        var tries = Groups(q).Where(x => x.key.Length >= 12)
                            .Select(x => (O: x.o, d: Near(rest, x.key, x.key.Length / 4).dist / (double)x.key.Length))
                            .Where(x => x.d <= 0.25).OrderBy(x => x.d).ToList();
                        if (tries.Count > 0 && (tries.Count == 1 || tries[1].d - tries[0].d >= 0.05 || tries.TakeWhile(x => x.d == tries[0].d).All(x => x.O == tries[0].O)))
                            order = tries[0].O;
                    }
                    if (order > int.MinValue) seen[q.Id] = order;
                    if (order > int.MinValue && !clear) vague?.Add(q.Id);
                    if (order == int.MinValue && text.Length >= 8) vague?.Add(Lost);   // có tên quest mà không đọc ra bước
                }
            // Chữ mồ côi giống câu của một quest act này mà không có trên bảng → tên quest đó bị đọc hỏng (mất dấu).
            if (vague != null && vague.Count == 0 && orphan.Length >= 12)
            {
                var o = orphan.ToString();
                if (_quests.Any(q => q.Act == act && !seen.ContainsKey(q.Id) && _ruled.Contains(q.Id)
                        && Groups(q).Any(g => g.key.Length >= 12 && Near(o, g.key, g.key.Length / 5).end >= 0)))
                    vague.Add(Lost);
            }
            return seen;
        }

        string _memoText;
        readonly Dictionary<int, (Dictionary<string, int> seen, string[] vague)> _memo = new();
        Dictionary<string, int> Memo(IReadOnlyList<string> lines, int act, HashSet<string> vague)
        {
            if (!_memo.TryGetValue(act, out var m))
            {
                var v = new HashSet<string>();
                _memo[act] = m = (Parse(lines, act, v), v.ToArray());
            }
            vague.UnionWith(m.vague);
            return new Dictionary<string, int>(m.seen);
        }

        // Một lượt đọc màn hình. Chỉ tin khi hai lượt liền nhau giống nhau. true = có việc vừa được tích.
        public bool Feed(IEnumerable<string> lines, IReadOnlyList<Zone> zones, Settings s, Progress progress)
        {
            Bind(zones);
            var lineList = lines as IReadOnlyList<string> ?? lines.ToList();
            // Bảng nhiệm vụ thường đứng yên nhiều giây: chữ y hệt lượt trước thì dùng lại kết quả đọc, khỏi so lại.
            var text = string.Join("\n", lineList);
            if (text != _memoText) { _memoText = text; _memo.Clear(); }
            var vague = new HashSet<string>();
            var seen = Memo(lineList, zones[s.Index].Act, vague);
            // Chưa bắt kịp mà bảng không có quest nào của act đang hiện: thử act khác, hai lượt liền cùng act thì chuyển sang.
            if (!_synced && seen.Count == 0)
            {
                int bestAct = 0; Dictionary<string, int> best = null;
                foreach (int a in zones.Select(z => z.Act).Distinct())
                {
                    if (a == zones[s.Index].Act) continue;
                    var other = Memo(lineList, a, vague);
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
            var (low, pos) = Locate(sure, act, vague.Count == 0);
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
                    int zone = i;
                    progress.FillBefore(zone, t, _rules.ContainsKey);
                    progress.Toggle(zone, t);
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
                            && sure.TryGetValue(r.Q, out int o) && o >= r.Before) { owed |= !vague.Contains(r.Q); continue; }   // đọc nát thì không ghi nợ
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
            if (changed) progress.Settle();
            LastLow = low; LastPos = pos;
            return changed;
        }

        public int LastLow { get; private set; } = -1;   // để kiểm thử / ghi log
        public int LastPos { get; private set; } = -1;

        // Mô hình vị trí từ bảng nhiệm vụ (thứ tự bước giảm dần khi tiến, bước có thứ tự > bước đang hiện là đã xong):
        //   low = vùng xa nhất CHẮC CHẮN đã tới: vùng của việc đã xong (theo luật) hoặc vùng mà bước đã xong bảo đi tới.
        //   pos = vùng đầu tiên từ low trở đi còn việc: việc dở của quest đang hiện, hoặc việc của quest vắng mặt
        //         (vắng mà việc nằm sau low thì chưa biết đã nhận hay xong → coi như chưa làm, để không tích nhầm).
        // Việc dở nằm trước low = người chơi đã bỏ qua (nợ), không kéo vị trí lùi lại.
        public (int low, int pos) Locate(IReadOnlyDictionary<string, int> seen, int act, bool byOrder = true)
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
                if (_byId.TryGetValue(q, out var quest) && quest.Act == act) low = Math.Max(low, Reached(quest, o));
            }
            if (low < 0 && pending.Count == 0) return (-1, -1);   // bảng không cho biết gì
            // Quest được nhận theo thứ tự: quest vắng mặt, đứng trước một quest đang hiện V, và mọi việc của nó nằm trước
            // việc dở đầu tiên của V → đã xong (chỉ khi bảng đọc rõ hết: đọc nát có thể làm rơi cả một quest). Còn lại (vắng mà việc nằm sau) chưa biết đã nhận hay xong → coi như chưa làm.
            var firsts = seen.Where(x => _byQuest.ContainsKey(x.Key))
                .Select(x => (idx: _idx[x.Key], first: _byQuest[x.Key].Where(r => _zones[r.zone].Act == act && x.Value >= r.before).Select(r => r.zone).DefaultIfEmpty(-1).Min()))
                .Where(x => x.first >= 0).ToList();
            foreach (var (q, rs) in _byQuest)
            {
                if (seen.ContainsKey(q)) continue;
                var mine = rs.Where(x => _zones[x.zone].Act == act).Select(x => x.zone).ToList();
                if (mine.Count == 0) continue;
                if (byOrder && firsts.Any(v => v.idx > _idx[q] && mine.Max() < v.first)) low = Math.Max(low, mine.Max());
                else pending.AddRange(mine);
            }
            var ahead = pending.Where(z => z >= low).ToList();
            int pos = ahead.Count > 0 ? ahead.Min() : Math.Max(low, 0);
            return (low, pos);
        }
    }
}
