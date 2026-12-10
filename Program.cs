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
            var dir = AppContext.BaseDirectory;
            var guidePath = Path.Combine(dir, "guide.json");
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
            var app = new Application();
            app.Run(new Overlay(zones, Settings.Load(settingsPath), settingsPath));
            return 0;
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
                Check(z.Select(x => x.Act).Distinct().SequenceEqual(new[] { 1, 2, 3, 4 }), "acts must be 1..4 in order");
                Check(z.All(x => !string.IsNullOrWhiteSpace(x.Name) && x.Must.Length > 0), "every zone needs a name and a step");
                int At(string n, int from = 0) => z.FindIndex(from, x => x.Name == n);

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

                var log = Path.Combine(outDir, "selftest.log");
                File.WriteAllText(log, "old\n");
                var tail = new LogTail();
                tail.Open(log);
                File.AppendAllText(log, "a\nb");
                Check(tail.ReadNewLines().SequenceEqual(new[] { "a" }), "tail complete lines only");
                File.AppendAllText(log, "c\n");
                Check(tail.ReadNewLines().SequenceEqual(new[] { "bc" }), "tail joins partial line");
                File.Delete(log);

                _ = new Application();
                var settings = new Settings { Index = At("Freythorn"), ShowOptional = true };
                var window = new Overlay(z, settings, Path.Combine(outDir, "selftest-settings.json"));
                var root = (FrameworkElement)window.Content;
                window.Content = null;
                root.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, window.FontFamily);
                root.SetValue(System.Windows.Documents.TextElement.FontSizeProperty, window.FontSize);
                root.Measure(new Size(settings.Width, double.PositiveInfinity));
                root.Arrange(new Rect(root.DesiredSize));
                root.UpdateLayout();
                var bmp = new RenderTargetBitmap((int)settings.Width, (int)Math.Ceiling(root.DesiredSize.Height), 96, 96, PixelFormats.Pbgra32);
                bmp.Render(root);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                using var f = File.Create(Path.Combine(outDir, "overlay.png"));
                png.Save(f);
            }
            catch (Exception e) { errors.Add(e.ToString()); }
            File.WriteAllLines(Path.Combine(outDir, "selftest.txt"), errors.Count == 0 ? new[] { "PASS" } : errors.ToArray());
            return errors.Count == 0 ? 0 : 1;
        }
    }
}
