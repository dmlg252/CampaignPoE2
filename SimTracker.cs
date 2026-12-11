using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

// Giả lập hàng loạt bảng nhiệm vụ: với mỗi vị trí thật P trong guide, dựng bảng nhiệm vụ mà game sẽ hiện lúc đó
// (quest nào đang làm, ở bước nào), thêm nhiễu (OCR sai chữ, xuống dòng, quest league chen giữa, chữ rác),
// mở app ở vùng 0 rồi đọc → so vị trí app nhảy tới với P. Kết quả ghi ra sim-tracker.txt.
namespace CampaignPoE2
{
    static class SimTracker
    {
        static readonly string[] League = { "A Call to Arms", "Forged in Blood", "The Trial of the Sekhemas", "Powerful Foe" };
        static readonly string[] Junk = { "well", "öre", "Stash", "Waypoint", "04:39", "Life 193/193" };

        public static void Run(List<Zone> z, Action<bool, string> check, string outDir)
        {
            // So chữ nhanh (bit) phải ra đúng như cách tính theo cột.
            var r0 = new Random(3);
            string Rand(int n) => new(Enumerable.Range(0, n).Select(_ => (char)('a' + r0.Next(4))).ToArray());
            int differ = 0;
            for (int i = 0; i < 20000; i++)
            {
                string t = Rand(r0.Next(0, 90)), pat = Rand(r0.Next(1, 65));
                int lim = r0.Next(0, 20);
                if (Tracker.Near(t, pat, lim) != Tracker.Columns(t, pat, lim)) differ++;
            }
            check(differ == 0, $"fast matcher differs in {differ}/20000");

            var tracker = Tracker.Load();
            var quests = tracker.Quests.Where(q => q.Act > 0).ToDictionary(q => q.Id);
            // Luật → (quest, vùng, mốc)
            var rules = new List<(string q, int zone, int before)>();
            var byKey = tracker.Rules.ToDictionary(r => r.Key);
            for (int i = 0; i < z.Count; i++)
                foreach (var m in z[i].Must)
                    if (byKey.TryGetValue($"{z[i].Act}|{z[i].Name}|{m}", out var r)) rules.Add((r.Q, i, r.Before));
            tracker.Bind(z);

            var rnd = new Random(7);
            var report = new List<string>();
            int runs = 0, soft = 0, exact = 0, over = 0, lag = 0, falseDebt = 0, noInfo = 0, skipRuns = 0, skipOk = 0;
            var overList = new List<string>();
            var debtList = new List<string>();
            var lagByZone = new Dictionary<int, int>();
            var feedTimes = new List<double>();
            var coldTimes = new List<double>();   // lượt đầu sau khi bảng đổi chữ (phải so lại từ đầu)
            var watch = new Stopwatch();

            for (int P = 0; P < z.Count; P++)
            {
                int act = z[P].Act;
                for (int trial = 0; trial < 24; trial++)
                {
                    double noise = new[] { 0, 0.04, 0.08, 0.12 }[trial % 4];
                    bool skip = trial % 6 == 5;          // ca bỏ qua: một quest phụ kẹt ở việc trước P
                    var shown = new List<(Quest q, int o)>();
                    var stuck = new List<int>();          // vùng bị bỏ qua (phải thành nợ)
                    var skipQuest = skip ? rules.Where(r => z[r.zone].Act == act && r.zone < P && rules.Where(x => x.q == r.q).All(x => x.zone < P))
                        .Select(r => r.q).Distinct().OrderBy(_ => rnd.Next()).FirstOrDefault() : null;
                    foreach (var q in quests.Values.Where(q => q.Act == act))
                    {
                        var rs = rules.Where(r => r.q == q.Id && z[r.zone].Act == act).ToList();
                        var done = rs.Where(r => r.zone < P).ToList();
                        var pend = rs.Where(r => r.zone >= P).ToList();
                        if (q.Id == skipQuest) { done.Clear(); pend = rs; stuck.AddRange(rs.Select(r => r.zone)); }
                        int hi = done.Count > 0 ? done.Min(r => r.before) - 1 : int.MaxValue;   // o < mọi mốc đã xong
                        int lo = pend.Count > 0 ? pend.Max(r => r.before) : int.MinValue;      // o ≥ mọi mốc còn dở
                        if (pend.Count == 0 && rs.Count > 0 && rnd.NextDouble() < 0.8) continue;    // xong hẳn → biến mất
                        if (done.Count == 0 && q.Id != skipQuest && !pend.Any(r => r.zone == P) && rnd.NextDouble() < 0.5) continue; // chưa nhận (việc ngay tại P thì đang làm → luôn hiện)
                        // Bước hợp lệ: trong [lo, hi], và mọi bước đã qua (O lớn hơn) chỉ nhắc vùng đã tới (≤ P).
                        var ok = q.Steps.Select(s => s.O).Distinct().Where(o => o >= lo && o <= hi)
                            .Where(o => tracker.Reached(q, o) <= (q.Id == skipQuest ? stuck.DefaultIfEmpty(P).Min() : P))
                            .ToList();
                        if (ok.Count == 0) continue;
                        shown.Add((q, ok[rnd.Next(ok.Count)]));
                    }
                    // Quest nhận theo thứ tự: V chỉ hiện khi mọi quest đứng trước nó có việc nằm hết trước việc dở đầu tiên của V
                    // đã xong (hoặc đang hiện). Không thoả thì V chưa được nhận → bỏ khỏi bảng.
                    var order = quests.Values.Select((q, i) => (q.Id, i)).ToDictionary(x => x.Id, x => x.i);
                    bool removed = true;
                    while (removed)
                    {
                        removed = false;
                        foreach (var v in shown.ToList())
                        {
                            int first = rules.Where(r => r.q == v.q.Id && z[r.zone].Act == act && v.o >= r.before).Select(r => r.zone).DefaultIfEmpty(-1).Min();
                            if (first < 0) continue;
                            bool bad = quests.Values.Where(q => q.Act == act && order[q.Id] < order[v.q.Id] && !shown.Any(x => x.q == q)).Any(q =>
                            {
                                var mine = rules.Where(r => r.q == q.Id && z[r.zone].Act == act).ToList();
                                return mine.Count > 0 && mine.Max(r => r.zone) < first && mine.Any(r => r.zone >= P || q.Id == skipQuest);
                            });
                            if (bad) { shown.Remove(v); removed = true; }
                        }
                    }
                    if (skip && (skipQuest == null || !shown.Any(x => x.q.Id == skipQuest))) continue;
                    var lines = Screen(shown, noise, rnd);

                    var st = new Settings { Index = 0 };
                    var p = new Progress(z, st);
                    tracker.Reset();
                    for (int k = 0; k < 3; k++)
                    {
                        watch.Restart();
                        tracker.Feed(lines, z, st, p);
                        feedTimes.Add(watch.Elapsed.TotalMilliseconds);
                        if (k == 0) coldTimes.Add(watch.Elapsed.TotalMilliseconds);
                    }
                    runs++;
                    if (skip) skipRuns++;
                    int got = st.Index;
                    string tag = $"P={P} {z[P].Name} (act {act}) nhiễu {noise:P0}{(skip ? " bỏ " + skipQuest : "")}: tới #{got} {z[got].Name}";
                    bool ruled(int i) => rules.Any(r => r.zone == i);
                    if (got > P && z[got].Act == act && !Enumerable.Range(P, got - P).Any(ruled)) soft++;   // chỉ vượt vùng toàn việc bấm tay
                    else if (got > P)
                    {
                        over++;
                        if (overList.Count < 25) overList.Add(tag + $" low {tracker.LastLow} pos {tracker.LastPos} | đọc: " + string.Join(", ", tracker.Parse(lines, act).Select(x => $"{x.Key}={x.Value}")) + " | thật: " + string.Join(", ", shown.Select(x => $"{x.q.Id}={x.o}")) + " | chữ: " + string.Join(" / ", lines));
                    }
                    else if (got == P) exact++;
                    else
                    {
                        lag++;
                        if (tracker.LastPos < 0) noInfo++;
                        lagByZone[P] = lagByZone.GetValueOrDefault(P) + 1;
                    }
                    if (st.Debts.Any(d => !stuck.Contains(d) && d < P))
                    {
                        falseDebt++;
                        if (debtList.Count < 12) debtList.Add(tag + $" nợ [{string.Join(",", st.Debts)}] | đọc: " + string.Join(", ", tracker.Parse(lines, act).Select(x => $"{x.Key}={x.Value}")) + " | thật: " + string.Join(", ", shown.Select(x => $"{x.q.Id}={x.o}")));
                    }
                    if (skip && got >= P - 1 && stuck.Where(s => s < got).All(st.Debts.Contains)) skipOk++;
                }
            }
            feedTimes.Sort(); coldTimes.Sort();
            report.Add($"giả lập {runs} lần mở app giữa chừng ({z.Count} vị trí × nhiễu 0–12% × quest league/chữ rác/xuống dòng)");
            report.Add($"  đúng vùng: {exact} ({100.0 * exact / runs:F1}%) · chậm hơn: {lag} (không đủ dấu hiệu: {noInfo}) · vượt vùng bấm tay: {soft} · VƯỢT QUÁ: {over} · nợ sai: {falseDebt}");
            report.Add($"  ca bỏ qua việc: {skipOk}/{skipRuns} ghi nợ đúng");
            report.Add($"  Feed: trung vị {feedTimes[feedTimes.Count / 2]:F2} ms, p99 {feedTimes[feedTimes.Count * 99 / 100]:F2} ms, max {feedTimes[^1]:F2} ms · lượt đầu khi bảng đổi: trung vị {coldTimes[coldTimes.Count / 2]:F2} ms, p99 {coldTimes[coldTimes.Count * 99 / 100]:F2} ms");
            report.Add("  vùng hay chậm (vùng: số lần): " + string.Join(", ", lagByZone.OrderByDescending(x => x.Value).Take(15).Select(x => $"{z[x.Key].Act}/{z[x.Key].Name}#{x.Key}:{x.Value}")));
            report.AddRange(overList.Select(s => "  vượt: " + s));
            report.AddRange(debtList.Select(s => "  nợ sai: " + s));
            File.WriteAllLines(Path.Combine(outDir, "sim-tracker.txt"), report);
            check(over == 0, $"tracker overshoot {over}/{runs} (xem sim-tracker.txt)");
            check(falseDebt * 100 <= runs, $"false debts {falseDebt}/{runs}");
            check(soft * 100 <= runs * 3, $"soft overshoot {soft}/{runs}");
            check(exact * 100 >= runs * 70, $"exact only {exact}/{runs}");
            check(feedTimes[feedTimes.Count * 99 / 100] < 5 && coldTimes[coldTimes.Count * 99 / 100] < 15, "feed too slow");
        }

        // Dựng các dòng chữ OCR: tên quest in hoa, mục tiêu (có thể xuống dòng), quest league và chữ rác chen vào.
        static List<string> Screen(List<(Quest q, int o)> shown, double noise, Random rnd)
        {
            var lines = new List<string>();
            if (rnd.NextDouble() < 0.5) lines.Add(Junk[rnd.Next(Junk.Length)]);
            foreach (var (q, o) in shown.OrderBy(_ => rnd.Next()))
            {
                lines.Add(Noise(rnd.NextDouble() < 0.5 ? q.Name.ToUpperInvariant() : q.Name, noise, rnd));
                var steps = q.Steps.Where(s => s.O == o).ToList();
                foreach (var part in steps[rnd.Next(steps.Count)].M.Split('\n'))
                {
                    var t = Noise(part, noise, rnd);
                    int cut = t.Length > 30 && rnd.NextDouble() < 0.5 ? t.LastIndexOf(' ', t.Length - 8) : -1;
                    if (cut > 8) { lines.Add(t[..cut]); lines.Add(t[(cut + 1)..]); } else lines.Add(t);
                }
                if (rnd.NextDouble() < 0.2)
                {
                    lines.Add(League[rnd.Next(League.Length)]);
                    lines.Add(Noise("Gather Supplies and then speak to Varric to travel to the Corrupted Hamlet (35/35)", noise, rnd));
                }
            }
            return lines;
        }

        static readonly (string a, string b)[] Swaps = { ("rn", "m"), ("o", "ö"), ("e", "é"), ("a", "å"), ("l", "1"), ("i", "l"), ("c", "e"), ("h", "b") };
        static string Noise(string s, double rate, Random rnd)
        {
            if (rate <= 0) return s;
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsLetter(s[i]) && rnd.NextDouble() < rate)
                {
                    var sw = Swaps.FirstOrDefault(x => string.CompareOrdinal(s, i, x.a, 0, x.a.Length) == 0);
                    if (sw.a != null) { sb.Append(sw.b); i += sw.a.Length - 1; continue; }
                    int k = rnd.Next(3);
                    if (k == 0) continue;                                  // mất chữ
                    if (k == 1) { sb.Append((char)('a' + rnd.Next(26))); continue; }  // sai chữ
                    sb.Append(s[i]).Append('\'');                          // thêm ký tự rác
                    continue;
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

    }
}
