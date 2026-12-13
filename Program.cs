using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CampaignPoE2
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            // Thư mục chứa exe (bản một file giải nén ra chỗ tạm nên không dùng AppContext.BaseDirectory).
            var dir = Path.GetDirectoryName(Environment.ProcessPath);
            var guidePath = Path.Combine(dir, "guide.json");
            // --ocr <ảnh chụp cả màn hình game> <file kết quả>: xem app đọc được gì từ bảng nhiệm vụ.
            if (args.Length >= 3 && args[0] == "--ocr") return OcrFile(args[1], args[2]);
            // --replay <Client.txt> <file kết quả>: chạy lại log từ đầu, ghi mỗi lần đổi vùng / việc được tích.
            if (args.Length >= 3 && args[0] == "--replay") return Replay(guidePath, args[1], args[2]);
            if (args.Length >= 1 && args[0] == "--selftest")
                return SelfTest(guidePath, args.Length > 1 ? args[1] : dir);

            using var once = new Mutex(true, "CampaignPoE2.single", out bool first);
            if (!first) return 0;
            List<Zone> zones;
            try { zones = Guide.Load(guidePath); }
            catch (Exception e)
            {
                MessageBox.Show("Không đọc được guide.json:\n" + e.Message, "CampaignPoE2");
                return 1;
            }
            var settingsPath = Path.Combine(dir, "settings.json");
            // Vẽ bằng CPU: bảng nhỏ, hiếm khi đổi — không đụng card đồ hoạ của game và đỡ RAM.
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            var app = new Application();
            app.Run(new Overlay(zones, Settings.Load(settingsPath), settingsPath));
            return 0;
        }

        static int Replay(string guidePath, string log, string output)
        {
            var zones = Guide.Load(guidePath);
            var s = new Settings();
            var progress = new Progress(zones, s);
            var seen = new HashSet<string>();
            var result = new List<string>();
            // Game đang mở vẫn ghi log → mở cho phép chia sẻ ghi.
            using var reader = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            while (reader.ReadLine() is { } line)
            {
                if (!progress.Feed(line)) continue;
                var added = s.Done.Where(seen.Add).ToList();
                var zone = Guide.ParseZone(line);
                if (zone == null && added.Count == 0) continue;
                result.Add($"{line[..Math.Min(19, line.Length)]} {zone} => [{s.Index}] {zones[s.Index].Name}"
                    + (added.Count > 0 ? "  +" + string.Join(" +", added) : "") + (s.Debts.Count > 0 ? "  nợ " + string.Join(",", s.Debts) : ""));
            }
            File.WriteAllLines(output, result);
            return 0;
        }

        static int OcrFile(string image, string output)
        {
            using var full = new System.Drawing.Bitmap(image);
            var area = Ocr.TrackerArea(0, 0, full.Width, full.Height);
            using var shot = full.Clone(area, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var lines = System.Threading.Tasks.Task.Run(() => Ocr.Read(shot, full.Height)).Result;
            var tracker = Tracker.Load();
            var found = Enumerable.Range(1, 6).SelectMany(act => tracker.Parse(lines, act).Select(x => $"act {act}: {x.Key} bước {x.Value}"));
            File.WriteAllLines(output, lines.Append("---").Concat(found));
            return 0;
        }

        // Đọc màn hình: dữ liệu khớp guide, khớp chữ, và bộ nhận chữ của Windows đọc ảnh giả lập bảng nhiệm vụ.
        static void CheckAutoTick(List<Zone> z, Action<bool, string> check)
        {
            var tracker = Tracker.Load();
            var keys = z.SelectMany(x => x.Must.Select(m => $"{x.Act}|{x.Name}|{m}")).ToHashSet();
            var quests = tracker.Quests.ToDictionary(q => q.Id);
            foreach (var r in tracker.Rules)
                check(keys.Contains(r.Key) && quests.TryGetValue(r.Q, out var q) && q.Steps.Min(x => x.O) <= r.Before, "bad autotick rule: " + r.Key);

            var lines = new[] { "REACHING CLEARFELL", "← Enter town", "TREACHEROUS GROUND", "← Slay the Devourer" };
            var seen = tracker.Parse(lines, 1);
            check(seen.GetValueOrDefault("TheMiller", -1) == 4 && seen.ContainsKey("MudBurrower"), "tracker parse");

            if (!Ocr.Available) { check(false, "Windows chưa có bộ nhận chữ tiếng Anh"); return; }
            using var bmp = new System.Drawing.Bitmap(480, 160);
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            using (var font = new System.Drawing.Font("Segoe UI", 15, System.Drawing.GraphicsUnit.Pixel))
            {
                g.Clear(System.Drawing.Color.FromArgb(20, 18, 16));
                for (int i = 0; i < lines.Length; i++) g.DrawString(lines[i], font, System.Drawing.Brushes.Silver, 12, 12 + i * 30);
            }
            var read = System.Threading.Tasks.Task.Run(() => Ocr.Read(bmp, 1080)).Result;
            check(tracker.Parse(read, 1).GetValueOrDefault("TheMiller", -1) == 4, "ocr read: " + string.Join(" / ", read));

            // Hai lượt đọc giống nhau thì tích việc giết boss Miller.
            var st = new Settings();
            var p = new Progress(z, st);
            int river = z.FindIndex(x => x.Name == "The Riverbank");
            int task = Array.FindIndex(z[river].Must, m => m.Contains("Miller"));
            check(!tracker.Feed(lines, z, st, p) && !p.IsDone(river, task), "one read must not tick");
            check(tracker.Feed(lines, z, st, p) && p.IsDone(river, task), "two reads tick the boss");

            // Mở app giữa chừng: đứng xa vùng đó mà vẫn bắt kịp.
            var st2 = new Settings { Index = z.FindLastIndex(x => x.Act == 1) };
            var p2 = new Progress(z, st2);
            var t2 = Tracker.Load();
            t2.Feed(lines, z, st2, p2);
            check(t2.Feed(lines, z, st2, p2) && p2.IsDone(river, task), "catch-up when started mid-game");

            // Overlay đang ở act 1 mà bảng game toàn quest act 2: tự chuyển sang act 2.
            var q2 = tracker.Quests.First(x => x.Act == 2 && x.Steps.Any(s => s.M.Length > 12));
            var l4 = new[] { q2.Name.ToUpperInvariant(), q2.Steps.First(s => s.M.Length > 12).M };
            var st4 = new Settings { Index = 0 };
            var p4 = new Progress(z, st4);
            var t4 = Tracker.Load();
            t4.Feed(l4, z, st4, p4);
            t4.Feed(l4, z, st4, p4);
            check(z[st4.Index].Act == 2, "auto-switch act from tracker");

            // Quest đã xong biến mất khỏi bảng: chỉ còn "Finding the Forge" thì bước Renly (Secrets in the Dark) phải được tích.
            int vale = z.FindIndex(x => x.Act == 1 && x.Name == "The Red Vale");
            int renly = Array.FindIndex(z[vale].Must, m => m.Contains("Renly"));
            var st3 = new Settings { Index = vale };
            var p3 = new Progress(z, st3);
            var t3 = Tracker.Load();
            var l3 = new[] { "FINDING THE FORGE", "Travel to Ogham Village", "OMINOUS ALTARS", "Search for Freythorn above the Hunting Grounds" };
            t3.Feed(l3, z, st3, p3);
            check(t3.Feed(l3, z, st3, p3) && p3.IsDone(vale, renly), "finished quest absent from tracker ticks its steps");

            // Mô hình vị trí: mở app từ đầu (vùng 0), đọc bảng nhiệm vụ → phải nhảy đúng vùng cao nhất còn việc.
            int Zi(string name, int nth = 0) => Enumerable.Range(0, z.Count).Where(i => z[i].Act == 1 && z[i].Name == name).ElementAt(nth);
            void Case(string label, string[] l, int want, params int[] debts)
            {
                var st5 = new Settings { Index = 0 };
                var p5 = new Progress(z, st5);
                var t5 = Tracker.Load();
                t5.Feed(l, z, st5, p5); t5.Feed(l, z, st5, p5);
                bool before = Enumerable.Range(0, want).Where(i => !debts.Contains(i)).All(p5.Complete);
                check(st5.Index == want && before && debts.All(st5.Debts.Contains),
                    $"{label}: tới {z[st5.Index].Name}#{st5.Index} (cần #{want}), low {t5.LastLow} pos {t5.LastPos}, nợ [{string.Join(",", st5.Debts)}]");
            }
            // Ảnh thật bản 1.0 (chữ OCR đọc y nguyên, có lỗi và quest league chen giữa).
            Case("shot 1.0", new[] { "öre", "well", "*Finding thé Forge", "Travel toOgham Village", "- Ominous Altars'",
                "Se'åiiéfi$for Freythom above the Hunting Grounds", "The Trail of Corruption", "Travel to Ogham Farmlands",
                "A Call to Arms", "ELL CåtWéöSåpplies gna'then speak to Varic to travel to", "the Corrupted Hamlet (35/35)",
                "Forged in Blood", "of the Praetor" }, Zi("Hunting Grounds"));
            // Bỏ qua Freythorn, đang ở Ogham Village: vị trí là Village, Hunting Grounds + Freythorn thành nợ.
            Case("skip Freythorn", new[] { "OMINOUS ALTARS", "Find Freythorn", "THE TRAIL OF CORRUPTION", "Kill the Executioner" },
                Zi("Ogham Village"), Zi("Hunting Grounds"), Zi("Freythorn"));
            // Đầu act: đang tìm rune ở Red Vale.
            Case("red vale", new[] { "SECRETS IN THE DARK", "Search the Red Vale for the 3 Runes of Power" }, Zi("The Red Vale"));
            // Quay lại Grelwood cắm spikes (Grelwood lần 2).
            Case("grelwood 2", new[] { "SECRETS IN THE DARK", "Stab the 2 remaining Rune Spikes into the Tree of Souls" }, Zi("The Grelwood", 1));
        }

        // Kiểm tra tự động: dữ liệu, nhận vùng, đọc log, và chụp ảnh overlay ra PNG.
        static int SelfTest(string guidePath, string outDir)
        {
            var errors = new List<string>();
            void Check(bool ok, string what) { if (!ok) errors.Add(what); }
            Directory.CreateDirectory(outDir);
            try
            {
                var z = Guide.Load(guidePath);
                Check(z.Select(x => x.Act).Distinct().SequenceEqual(new[] { 1, 2, 3, 4, 5, 6 }), "acts must be 1..6 in order");
                Check(z.All(x => !string.IsNullOrWhiteSpace(x.Name) && x.Must.Length > 0), "every zone needs a name and a step");
                int At(string n, int from = 0) => z.FindIndex(from, x => x.Name == n);
                CheckAutoTick(z, Check);
                Simulate.Run(z, Check, outDir);

                Check(Guide.ParseZone("2026/12/10 10:00:00 1 a [INFO Client 1] : You have entered Clearfell.") == "Clearfell", "parse entered");
                Check(Guide.ParseZone("2026/12/10 10:00:00 1 a [INFO Client 1] [SCENE] Set Source [The Grelwood]") == "The Grelwood", "parse scene");
                Check(Guide.ParseZone("2026/12/10 10:00:00 1 a [INFO Client 1] #bob: You have entered Clearfell.") == null, "chat must be ignored");

                Check(Guide.Match(z, 0, "Clearfell") == At("Clearfell"), "match next");
                Check(Guide.Match(z, At("Clearfell"), "Clearfell") == -1, "same zone stays");
                Check(Guide.Match(z, At("Clearfell"), "Nowhere") == -1, "unknown ignored");
                int red = At("The Red Vale");
                Check(Guide.Match(z, red, "The Grelwood") == red + 1, "return visit goes forward");
                int jungle = At("Jungle Ruins");
                Check(Guide.Match(z, At("The Venom Crypts"), "Jungle Ruins") == jungle, "side zone return stays near");

                var st = new Settings { Index = At("The Red Vale") };
                var p = new Progress(z, st);
                int clear = st.Index;
                p.Toggle(clear, 0);
                Check(st.Index == clear, "one tick stays");
                Check(p.Enter("The Grelwood") && st.Index == clear + 1 && p.Complete(clear) && st.Debts.Count == 0, "moving on finishes zone");
                Check(!p.Enter("The Red Vale") && st.Index == clear + 1, "finished zone does not pull back");
                for (int t = 0; t < z[clear + 1].Must.Length; t++) p.Toggle(clear + 1, t);
                Check(st.Index == clear + 2, "all ticked advances");

                // Hai lăng: quay về Cemetery không được nhảy qua lăng còn lại.
                int tomb = At("Tomb of the Consort");
                st.Index = tomb; p.FinishAll(tomb - 1);
                Check(!p.Enter("Cemetery of the Eternals") && st.Index == tomb, "return between tombs stays");

                p.FinishAll(tomb + 1);
                int cemetery2 = tomb + 2;
                Check(p.Enter("Cemetery of the Eternals") && st.Index == cemetery2 && p.Complete(tomb), "return after both tombs goes on");

                // Thưởng game không ghi log (kháng lạnh ở Clearfell) thì không nhắc sót.
                st.Index = At("Clearfell"); st.Debts.Clear();
                Check(p.Enter("The Grelwood") && st.Debts.Count == 0, "unlogged reward is not nagged");

                int hunt = At("Hunting Grounds");
                st.Index = hunt; st.Debts.Clear();
                Check(p.Enter("Freythorn") && st.Debts.SequenceEqual(new[] { hunt }), "missed reward is reminded");
                const string pre = "2026/12/10 21:45:24 1 a [INFO Client 1] : bob ";
                Check(p.Feed(pre + "has received 2 Weapon Set Passive Skill Points.") && st.Debts.Count == 0, "reward from log clears reminder");
                st.Done.Remove($"2|Keth|{z[At("Keth")].Must[0]}");
                st.Index = At("Keth");
                Check(p.Feed(pre + "has received 2 Weapon Set Passive Skill Points.") && p.IsDone(At("Keth"), 0), "reward ticks its task");
                Check(p.Feed(pre.Replace("bob ", "bob (Sorceress) ") + "is now level 7") && st.CharLevel == 7, "parse level");
                Check(p.Feed("x [DEBUG Client 1] Generating level 15 area \"G1_town\" with seed 1") && st.InTown && st.AreaLevel == 15, "parse town area");
                st.Debts.Add(0); p.FinishAll(0); p.Settle();
                Check(!st.Debts.Contains(0), "finished debt is dropped");
                Check(Guide.ParseReceived("x [INFO Client 1] #bob: i have received 2 Weapon Set") == null, "chat reward ignored");
                Check(z.Sum(x => Guide.Bonuses(x).Count) >= 15, "bonus rules cover guide");

                Check(Guide.Marks(z[At("Freythorn")]).Any(m => m.label == "+30 Spirit"), "reward badge");
                Check(Guide.Marks(z[At("Abandoned Prison")]).Any(m => m.optional), "optional reward badge");

                int two = z.FindIndex(x => x.Act == 2);
                p.FinishAll(0); p.FinishAll(two); st.Index = two + 3;
                p.ResetAct();
                Check(st.Index == two && !p.Complete(two) && p.Complete(0), "reset act keeps other acts");

                p.Feed("x [INFO Client 1] : friend has joined the area.");
                Check(!p.Feed(pre.Replace("bob ", "friend (Witch) ") + "is now level 40") && st.CharLevel == 7, "party member level ignored");
                Check(Guide.Load(Path.Combine(outDir, "no-such.json")).Count == z.Count, "embedded guide");

                st.Index = At("Freythorn");
                Check(p.Enter("The Riverbank") && st.Index == 0 && st.Done.Count == 0, "new character resets");
                Check(Guide.ParseZone("2026/12/10 21:17:29 1 a [INFO Client 1] [SCENE] Set Source [(null)]") == "(null)" && !p.Enter("(null)"), "null scene ignored");

                var log = Path.Combine(outDir, "selftest.log");
                File.WriteAllText(log, "old\n");
                var tail = new LogTail();
                tail.Open(log, -1);
                Check(tail.ReadNewLines().SequenceEqual(new[] { "old" }), "first open replays recent lines");
                File.AppendAllText(log, "a\nb");
                Check(tail.ReadNewLines().SequenceEqual(new[] { "a" }), "tail complete lines only");
                File.AppendAllText(log, "c\n");
                Check(tail.ReadNewLines().SequenceEqual(new[] { "bc" }), "tail joins partial line");
                File.Delete(log);

                using (var icon = typeof(Program).Assembly.GetManifestResourceStream("app.ico"))
                    Check(icon != null, "embedded icon");

                _ = new Application();
                var settings = new Settings { Index = At("Freythorn"), CharLevel = 9, AreaLevel = 10, Debts = new() { At("Clearfell") } };
                var window = new Overlay(z, settings, Path.Combine(outDir, "selftest-settings.json"));
                var root = (FrameworkElement)window.Content;
                window.Content = null;
                root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, window.FontFamily);
                root.SetValue(System.Windows.Documents.TextElement.FontSizeProperty, window.FontSize);
                // Ảnh bảng mở và thu gọn trên nền xám xanh giả cảnh game.
                foreach (var (name, folded) in new[] { ("overlay.png", false), ("overlay-thu-gon.png", true) })
                {
                    settings.Collapsed = folded;
                    window.Render();
                    root.Measure(new Size(window.Width, double.PositiveInfinity));
                    root.Arrange(new Rect(root.DesiredSize));
                    root.UpdateLayout();
                    int w = (int)window.Width, h = (int)Math.Ceiling(root.DesiredSize.Height);
                    var back = new DrawingVisual();
                    using (var dc = back.RenderOpen())
                        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(92, 98, 84), Color.FromRgb(48, 44, 40), 35), null, new Rect(0, 0, w, h));
                    var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(back);
                    bmp.Render(root);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bmp));
                    using var f = File.Create(Path.Combine(outDir, name));
                    png.Save(f);
                }
            }
            catch (Exception e) { errors.Add(e.ToString()); }
            File.WriteAllLines(Path.Combine(outDir, "selftest.txt"), errors.Count == 0 ? new[] { "PASS" } : errors.ToArray());
            return errors.Count == 0 ? 0 : 1;
        }
    }
}
