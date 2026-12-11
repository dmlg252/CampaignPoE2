using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

// Đọc chữ trên ảnh bằng bộ nhận chữ có sẵn của Windows. Chỉ chụp màn hình, không đụng vào game.
namespace CampaignPoE2
{
    public static class Ocr
    {
        static readonly OcrEngine Engine =
            OcrEngine.TryCreateFromLanguage(new Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages();

        public static bool Available => Engine != null;

        // Vùng bảng nhiệm vụ: cạnh phải, dưới minimap.
        public static Rectangle TrackerArea(int x, int y, int width, int height) =>
            new(x + width * 3 / 4, y + height * 12 / 100, width / 4, height * 55 / 100);

        public static Bitmap Capture(Rectangle area)
        {
            var bmp = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            return bmp;
        }

        // Các dòng chữ, từ trên xuống.
        public static async Task<List<string>> Read(Bitmap source)
        {
            // Chữ trong game nhỏ: phóng đôi cho dễ nhận, trong giới hạn của bộ đọc.
            double scale = Math.Min(2.0, (double)OcrEngine.MaxImageDimension / Math.Max(source.Width, source.Height));
            using var big = new Bitmap((int)(source.Width * scale), (int)(source.Height * scale), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(big))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(source, 0, 0, big.Width, big.Height);
            }

            var data = big.LockBits(new Rectangle(0, 0, big.Width, big.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var bytes = new byte[data.Stride * data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            big.UnlockBits(data);

            using var soft = SoftwareBitmap.CreateCopyFromBuffer(bytes.AsBuffer(), BitmapPixelFormat.Bgra8, big.Width, big.Height);
            var result = await Engine.RecognizeAsync(soft);
            return result.Lines.OrderBy(l => l.Words[0].BoundingRect.Y).Select(l => l.Text).ToList();
        }
    }
}
