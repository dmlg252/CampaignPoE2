using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;

// Giả lập chơi để kiểm tra (chạy trong --selftest) và đo tốc độ; kết quả đo ghi ra bench.txt.
namespace CampaignPoE2
{
    static class Simulate
    {
        public static void Run(List<Zone> z, Action<bool, string> check, string outDir)
        {
            var report = new List<string>();
            string pre = "2026/12/11 10:00:00 1 a [INFO Client 1] : ";

            // 1. Đi hết campaign chỉ bằng log vào vùng.
            var st = new Settings();
            var p = new Progress(z, st);
            var watch = Stopwatch.StartNew();
            for (int i = 1; i < z.Count; i++) p.Feed(pre + $"You have entered {z[i].Name}.");
            report.Add($"đi hết {z.Count} vùng bằng log: {watch.Elapsed.TotalMilliseconds:F1} ms, dừng ở vùng {st.Index + 1}");
            check(st.Index >= z.Count - 2, "walkthrough must reach the end, stopped at " + st.Index);

            // 2. Log rác nhiều không được làm đổi gì.
            int before = st.Index;
            watch.Restart();
            for (int i = 0; i < 100_000; i++) p.Feed("2026/12/11 10:00:00 1 a [INFO Client 1] Queue file to download: Bundles2/x.bin");
            report.Add($"100.000 dòng log rác: {watch.Elapsed.TotalMilliseconds:F1} ms");
            check(st.Index == before, "noise lines must not move");

            // 3. Đọc log: dòng ghi dở, file bị xoá làm lại.
            var file = Path.Combine(outDir, "sim-client.txt");
            File.WriteAllText(file, "");
            var tail = new LogTail();
            tail.Open(file, -1);
            File.AppendAllText(file, "a\nhalf");
            check(tail.ReadNewLines().SequenceEqual(new[] { "a" }), "tail keeps half line");
            File.AppendAllText(file, " done\n");
            check(tail.ReadNewLines().SequenceEqual(new[] { "half done" }), "tail joins half line");
            File.WriteAllText(file, "b\n");
            check(tail.ReadNewLines().SequenceEqual(new[] { "b" }), "tail restarts after truncate");
            File.Delete(file);

            // 4. Từng luật tự tích: giả bảng nhiệm vụ ở bước kế, đọc 2 lượt phải tích.
            var tracker = Tracker.Load();
            var quests = tracker.Quests.ToDictionary(q => q.Id);
            var dead = new List<string>();
            foreach (var r in tracker.Rules)
            {
                var q = quests[r.Q];
                bool fires = q.Steps.Where(s => s.O < r.Before && s.M.Length >= 8)
                    .Any(s => tracker.Parse(new[] { q.Name.ToUpperInvariant(), s.M }, q.Act).TryGetValue(q.Id, out int o) && o < r.Before);
                if (!fires) dead.Add(r.Key);
            }
            report.Add($"luật tự tích bắn được: {tracker.Rules.Count() - dead.Count}/{tracker.Rules.Count()}");
            report.AddRange(dead.Select(d => "  không bắn: " + d));
            check(dead.Count * 10 <= tracker.Rules.Count(), "too many dead rules: " + dead.Count);

            // 5. Trường hợp khó: câu xuống dòng, quest act khác, chữ lạ, đọc sai vài chữ.
            var wrapped = tracker.Parse(new[] { "THE LOST LUTE", "Search Ogham Farmlands for Una's", "Lute" }, 1);
            check(wrapped.ContainsKey("UnaLute"), "wrapped objective");
            check(tracker.Parse(new[] { "REACHING CLEARFELL", "Enter town" }, 2).Count == 0, "other act ignored");
            check(tracker.Parse(new[] { "Enter town", "some chat text", "" }, 1).Count == 0, "no heading no match");
            check(tracker.Parse(new[] { "REACH1NG CLEARFELL", "Slay the Bloatcd Miller" }, 1).GetValueOrDefault("TheMiller", -1) == 5, "typos tolerated");
            check(tracker.Parse(Array.Empty<string>(), 1).Count == 0, "empty screen");

            // 5b. Giả lập hàng loạt mở app giữa chừng ở mọi vị trí.
            SimTracker.Run(z, check, outDir);

            // 6. Đọc màn hình ở nhiều độ phân giải, nền lốm đốm; đo thời gian.
            if (!Ocr.Available) return;
            var lines = new[] { "REACHING CLEARFELL", "Enter town", "TREACHEROUS GROUND", "Slay the Devourer", "THE LOST LUTE", "Search Ogham Farmlands for Una's", "Lute" };
            foreach (var (w, h) in new[] { (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160) })
            {
                var area = Ocr.TrackerArea(0, 0, w, h);
                using var bmp = new Bitmap(area.Width, area.Height);
                float size = h / 72f;
                using (var g = Graphics.FromImage(bmp))
                using (var font = new Font("Segoe UI", size, GraphicsUnit.Pixel))
                {
                    g.Clear(Color.FromArgb(30, 26, 22));
                    var random = new Random(1);
                    for (int i = 0; i < area.Width * area.Height / 300; i++)
                    {
                        int v = random.Next(20, 90);
                        using var dot = new SolidBrush(Color.FromArgb(v, v - 5, v - 10));
                        g.FillEllipse(dot, random.Next(area.Width), random.Next(area.Height), 6, 6);
                    }
                    for (int i = 0; i < lines.Length; i++) g.DrawString(lines[i], font, Brushes.Gainsboro, area.Width / 12f, size + i * size * 1.7f);
                }
                bmp.Save(Path.Combine(outDir, $"sim-{h}p.png"));   // để người xem được ảnh giả
                System.Threading.Tasks.Task.Run(() => Ocr.Read(bmp, h)).Wait();   // làm nóng
                watch.Restart();
                var read = System.Threading.Tasks.Task.Run(() => Ocr.Read(bmp, h)).Result;
                double ocr = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                var seen = tracker.Parse(read, 1);
                report.Add($"{w}x{h}: đọc {ocr:F0} ms, khớp {watch.Elapsed.TotalMilliseconds:F1} ms, nhận {seen.Count}/3 quest");
                check(seen.Count == 3, $"ocr at {h}p saw {seen.Count}/3: " + string.Join(" / ", read));
            }

            // 7. Đọc liên tục 100 lượt: bộ nhớ không được phình.
            using (var bmp = new Bitmap(480, 594))
            using (var self = Process.GetCurrentProcess())
            {
                void Loop(int n) { for (int i = 0; i < n; i++) System.Threading.Tasks.Task.Run(() => Ocr.Read(bmp, 1080)).Wait(); }
                Loop(10); GC.Collect(); self.Refresh(); long start = self.PrivateMemorySize64;
                Loop(100); GC.Collect(); self.Refresh(); long grow = (self.PrivateMemorySize64 - start) >> 20;
                report.Add($"100 lượt đọc: RAM tăng {grow} MB");
                check(grow < 60, "ocr memory grows " + grow + " MB");
            }
            File.WriteAllLines(Path.Combine(outDir, "bench.txt"), report);
        }
    }
}
