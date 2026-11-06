using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 图形验证码。4 位字符 + 干扰线，输出 PNG 字节流。
    /// 字符集去掉了 0/O/1/I/l 这些容易看错的。
    /// </summary>
    public static class CaptchaHelper
    {
        private const string Chars = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

        /// <summary>生成验证码文本（4 位）。</summary>
        public static string CreateCode(int length = 4)
        {
            var random = new Random(Guid.NewGuid().GetHashCode());
            var sb = new StringBuilder(length);
            for (int i = 0; i < length; i++)
            {
                sb.Append(Chars[random.Next(Chars.Length)]);
            }
            return sb.ToString();
        }

        /// <summary>把验证码画成 PNG。</summary>
        public static byte[] CreateImage(string code, int width = 100, int height = 38)
        {
            using (var bitmap = new Bitmap(width, height))
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(248, 249, 251));

                var random = new Random(Guid.NewGuid().GetHashCode());

                // 干扰线
                for (int i = 0; i < 6; i++)
                {
                    var pen = new Pen(Color.FromArgb(120, random.Next(120, 200), random.Next(120, 200), random.Next(120, 200)), 1);
                    g.DrawLine(pen,
                        random.Next(0, width), random.Next(0, height),
                        random.Next(0, width), random.Next(0, height));
                    pen.Dispose();
                }

                // 噪点
                for (int i = 0; i < 40; i++)
                {
                    bitmap.SetPixel(random.Next(width), random.Next(height),
                        Color.FromArgb(random.Next(150, 220), random.Next(150, 220), random.Next(150, 220)));
                }

                // 字符
                int charWidth = width / Math.Max(code.Length, 1);
                for (int i = 0; i < code.Length; i++)
                {
                    using (var font = new Font("Arial", 17, FontStyle.Bold))
                    using (var brush = new SolidBrush(Color.FromArgb(40, random.Next(40, 90), random.Next(60, 120), random.Next(90, 160))))
                    {
                        float x = i * charWidth + 6;
                        float y = random.Next(2, 6);
                        g.DrawString(code[i].ToString(), font, brush, x, y);
                    }
                }

                using (var ms = new MemoryStream())
                {
                    bitmap.Save(ms, ImageFormat.Png);
                    return ms.ToArray();
                }
            }
        }
    }
}
