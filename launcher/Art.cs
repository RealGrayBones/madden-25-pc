// The picture behind the launcher: the player's own, or a stadium at night that this draws.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;

namespace Madden25
{
    static class Art
    {
        // The drawing is made for this size and scales with the window.
        public const int Width = 1040, Height = 640;
        const float VanishX = 700, Horizon = 262;

        // Ignored by git, so nobody uploads a picture that is not theirs to share.
        public static string BackgroundFile { get { return Project.At("background.image"); } }

        public static Bitmap Read(byte[] data)
        {
            try
            {
                using (MemoryStream stream = new MemoryStream(data))
                using (Image image = Image.FromStream(stream)) return new Bitmap(image);
            }
            catch (ArgumentException) { return null; }
            catch (ExternalException) { return null; }
        }

        public static Bitmap Draw(int width, int height)
        {
            Bitmap picture = null;
            try { if (File.Exists(BackgroundFile)) picture = Read(File.ReadAllBytes(BackgroundFile)); }
            catch (IOException) { }
            Bitmap result = new Bitmap(width, height);
            using (Graphics g = Graphics.FromImage(result))
            {
                Theme.Smooth(g);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(width / (float)Width, height / (float)Height);
                if (picture != null)
                {
                    // Fills the window and keeps the proportions. What is too tall loses more at the bottom.
                    float scale = Math.Max(Width / (float)picture.Width, Height / (float)picture.Height);
                    float w = picture.Width * scale, h = picture.Height * scale;
                    g.DrawImage(picture, new RectangleF((Width - w) / 2, (Height - h) * .35f, w, h));
                    picture.Dispose();
                }
                else Stadium(g);
                // Dark on the left for the menu, and at the edges.
                Shade(g, new RectangleF(0, 0, 560, Height), 236, 0, 0f);
                Shade(g, new RectangleF(0, 0, Width, 70), 150, 0, 90f);
                Shade(g, new RectangleF(0, 520, Width, 120), 0, 225, 90f);
                Logo(g);
            }
            return result;
        }

        static void Shade(Graphics g, RectangleF area, int from, int to, float angle)
        {
            RectangleF brushArea = RectangleF.Inflate(area, 1, 1);
            using (LinearGradientBrush brush = new LinearGradientBrush(brushArea, Color.FromArgb(from, Theme.Night), Color.FromArgb(to, Theme.Night), angle))
                g.FillRectangle(brush, area);
        }

        static void Logo(Graphics g)
        {
            GraphicsState state = g.Save();
            using (Matrix lean = new Matrix(1, 0, -.12f, 1, 66, 0)) g.MultiplyTransform(lean);
            // Several dark copies make a solid edge.
            for (int i = 7; i > 0; i--)
            {
                Word(g, "MADDEN", 0, 60 + i, 74, Color.FromArgb(150, 40, 8));
                Word(g, "25", 304, 60 + i, 74, Color.FromArgb(120, 74, 0));
            }
            Word(g, "MADDEN", 0, 60, 74, Color.White);
            Word(g, "25", 304, 60, 74, Theme.Accent);
            using (SolidBrush brush = new SolidBrush(Theme.Accent)) g.FillRectangle(brush, 6, 150, 386, 4);
            // Hash marks, as on the field.
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                for (int x = 6; x < 392; x += 14) g.FillRectangle(brush, x, 159, 2.5f, x % 70 == 6 ? 10 : 6);
            g.Restore(state);
        }

        static void Word(Graphics g, string text, float x, float y, float height, Color color)
        {
            Lettering.Draw(g, text, height, color, new RectangleF(x, y, 400, height), StringAlignment.Near);
        }

        static void Glow(Graphics g, float x, float y, float rx, float ry, Color color)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(x - rx, y - ry, rx * 2, ry * 2);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = color;
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, color) };
                    g.FillPath(brush, path);
                }
            }
        }

        static void Stadium(Graphics g)
        {
            Random random = new Random(25);
            using (LinearGradientBrush sky = new LinearGradientBrush(new RectangleF(0, -1, Width, 300), Color.FromArgb(6, 10, 26), Color.FromArgb(36, 62, 118), 90f))
                g.FillRectangle(sky, 0, 0, Width, 300);
            Glow(g, VanishX, 250, 620, 190, Color.FromArgb(120, 120, 165, 235));
            Stands(g, random);
            Field(g, random);
            foreach (float x in new float[] { 560, 948 }) Lights(g, x, 74);
            Posts(g);
            Football(g);
        }

        // Two rings of seats with the crowd as dots.
        static void Stands(Graphics g, Random random)
        {
            float[][] rings = { new float[] { 128, 196 }, new float[] { 206, Horizon + 8 } };
            foreach (float[] ring in rings)
            {
                PointF[] shape =
                {
                    new PointF(-20, ring[0] - 64), new PointF(260, ring[0] - 8), new PointF(VanishX, ring[0] + 14), new PointF(Width + 20, ring[0] - 30),
                    new PointF(Width + 20, ring[1] + 12), new PointF(-20, ring[1] + 12)
                };
                using (LinearGradientBrush brush = new LinearGradientBrush(new RectangleF(0, ring[0] - 70, Width, ring[1] - ring[0] + 90), Color.FromArgb(17, 24, 46), Color.FromArgb(30, 41, 74), 90f))
                    g.FillPolygon(brush, shape);
                using (Pen rail = new Pen(Color.FromArgb(150, 150, 185, 235), 1.6f)) g.DrawLines(rail, new PointF[] { shape[0], shape[1], shape[2], shape[3] });
            }
            Color[] crowd = { Color.FromArgb(214, 60, 48), Color.FromArgb(240, 240, 244), Color.FromArgb(70, 116, 210), Color.FromArgb(255, 196, 46), Color.FromArgb(120, 132, 160) };
            for (int i = 0; i < 5200; i++)
            {
                float x = (float)random.NextDouble() * Width, y = 92 + (float)random.NextDouble() * 172;
                float rim = x < 260 ? 128 - 64 + 56 * (x + 20) / 280 : x < VanishX ? 120 + 22 * (x - 260) / (VanishX - 260) : 142 - 44 * (x - VanishX) / (Width - VanishX);
                if (y < rim + 5 || y > rim + 62 && y < rim + 84) continue;
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(50 + random.Next(120), crowd[random.Next(crowd.Length)]))) g.FillEllipse(dot, x, y, 2.3f, 2.3f);
            }
        }

        static float X(float across, float y) { return VanishX + across * (y - Horizon + 26) / 100; }

        static void Field(Graphics g, Random random)
        {
            Rectangle ground = new Rectangle(0, (int)Horizon, Width, Height - (int)Horizon);
            using (LinearGradientBrush grass = new LinearGradientBrush(ground, Color.FromArgb(38, 104, 52), Color.FromArgb(20, 74, 34), 90f)) g.FillRectangle(grass, ground);
            // Bands of 5 yards, wider the closer they are.
            float y = Horizon;
            for (int i = 0; y < Height; i++)
            {
                float next = Horizon + 3 + 1.6f * (i + 1) + 1.9f * (i + 1) * (i + 1);
                if (i % 2 == 0) using (SolidBrush band = new SolidBrush(Color.FromArgb(34, 190, 255, 150))) g.FillRectangle(band, 0, y, Width, next - y);
                float depth = (y - Horizon) / (Height - Horizon);
                using (Pen line = new Pen(Color.FromArgb(90 + (int)(130 * depth), 255, 255, 255), .8f + 5 * depth)) g.DrawLine(line, X(-330, y), y, X(330, y), y);
                // Four short marks between two lines, in two rows.
                for (int mark = 1; mark < 5 && next - y > 6; mark++)
                {
                    float at = y + (next - y) * mark / 5, size = 9 * (at - Horizon + 26) / 100;
                    using (Pen pen = new Pen(Color.FromArgb(150, 255, 255, 255), .6f + 3 * depth))
                        foreach (float side in new float[] { -52, 52 }) g.DrawLine(pen, X(side, at) - size / 2, at, X(side, at) + size / 2, at);
                }
                y = next;
            }
            using (Pen edge = new Pen(Color.FromArgb(200, 255, 255, 255), 3))
                foreach (float side in new float[] { -330, 330 }) g.DrawLine(edge, X(side, Horizon), Horizon, X(side, Height), Height);
            for (int i = 0; i < 2600; i++)
            {
                float at = Horizon + (float)Math.Pow(random.NextDouble(), .7) * (Height - Horizon), x = (float)random.NextDouble() * Width;
                using (Pen blade = new Pen(Color.FromArgb(38, random.Next(2) == 0 ? Color.Black : Color.FromArgb(180, 255, 150)), 1)) g.DrawLine(blade, x, at, x + 1, at - 2 - 5 * (at - Horizon) / Height);
            }
            Glow(g, VanishX + 40, 470, 520, 190, Color.FromArgb(70, 225, 255, 215));
        }

        static void Lights(Graphics g, float x, float y)
        {
            using (Pen pole = new Pen(Color.FromArgb(24, 30, 50), 7)) g.DrawLine(pole, x, y, x, 150);
            Glow(g, x, y, 230, 170, Color.FromArgb(150, 205, 226, 255));
            using (SolidBrush frame = new SolidBrush(Color.FromArgb(28, 36, 60))) g.FillRectangle(frame, x - 48, y - 20, 96, 40);
            for (int row = 0; row < 3; row++)
                for (int i = 0; i < 7; i++)
                {
                    float cx = x - 39 + i * 13, cy = y - 12 + row * 12;
                    Glow(g, cx, cy, 10, 10, Color.FromArgb(220, 255, 255, 240));
                    using (SolidBrush bulb = new SolidBrush(Color.White)) g.FillEllipse(bulb, cx - 3.4f, cy - 3.4f, 6.8f, 6.8f);
                }
        }

        static void Posts(Graphics g)
        {
            foreach (Pen pen in new Pen[] { new Pen(Color.FromArgb(120, 70, 0), 6), new Pen(Color.FromArgb(255, 206, 60), 3.6f) })
                using (pen)
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLine(pen, VanishX, Horizon + 8, VanishX, 222);
                    g.DrawLines(pen, new PointF[] { new PointF(VanishX - 46, 118), new PointF(VanishX - 46, 222), new PointF(VanishX + 46, 222), new PointF(VanishX + 46, 118) });
                }
        }

        static GraphicsPath Shape(float length, float girth)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddBezier(-length, 0, -length * .62f, -girth * 1.12f, -length * .3f, -girth * 1.3f, 0, -girth * 1.3f);
            path.AddBezier(0, -girth * 1.3f, length * .3f, -girth * 1.3f, length * .62f, -girth * 1.12f, length, 0);
            path.AddBezier(length, 0, length * .62f, girth * 1.12f, length * .3f, girth * 1.3f, 0, girth * 1.3f);
            path.AddBezier(0, girth * 1.3f, -length * .3f, girth * 1.3f, -length * .62f, girth * 1.12f, -length, 0);
            path.CloseFigure();
            return path;
        }

        // A ball on a tee, close to the camera.
        static void Football(Graphics g)
        {
            const float x = 800, y = 400;
            Glow(g, x + 6, 556, 150, 30, Color.FromArgb(210, 0, 12, 0));
            using (LinearGradientBrush tee = new LinearGradientBrush(new RectangleF(x - 50, 520, 100, 44), Color.FromArgb(255, 120, 40), Color.FromArgb(150, 44, 6), 90f))
                g.FillPolygon(tee, new PointF[] { new PointF(x - 20, 522), new PointF(x + 28, 522), new PointF(x + 56, 560), new PointF(x - 46, 560) });
            GraphicsState state = g.Save();
            g.TranslateTransform(x, y);
            g.RotateTransform(-76);
            using (GraphicsPath ball = Shape(138, 62))
            {
                using (PathGradientBrush leather = new PathGradientBrush(ball))
                {
                    leather.CenterPoint = new PointF(34, -30);
                    leather.CenterColor = Color.FromArgb(206, 112, 58);
                    leather.SurroundColors = new Color[] { Color.FromArgb(66, 24, 10) };
                    g.FillPath(leather, ball);
                }
                g.SetClip(ball);
                Random random = new Random(7);
                using (SolidBrush pebble = new SolidBrush(Color.FromArgb(30, 30, 8, 0)))
                    for (int i = 0; i < 1500; i++) g.FillEllipse(pebble, -138 + (float)random.NextDouble() * 276, -82 + (float)random.NextDouble() * 164, 2.4f, 2.4f);
                foreach (float side in new float[] { -1, 1 })
                    using (Pen band = new Pen(Color.FromArgb(232, 240, 238, 230), 13)) g.DrawArc(band, side > 0 ? 58 : -86, -92, 28, 184, side > 0 ? -90 : 90, 180);
                using (Pen seam = new Pen(Color.FromArgb(150, 40, 12, 4), 2)) g.DrawArc(seam, -150, -34, 300, 60, 180, 180);
                Glow(g, 40, -46, 74, 26, Color.FromArgb(90, 255, 232, 205));
                g.ResetClip();
                using (Pen rim = new Pen(Color.FromArgb(130, 205, 226, 255), 2)) g.DrawPath(rim, ball);
            }
            using (Pen lace = new Pen(Color.FromArgb(245, 243, 236), 5))
            {
                lace.StartCap = lace.EndCap = LineCap.Round;
                g.DrawLine(lace, -44, -32, 44, -32);
                for (int i = 0; i < 7; i++) g.DrawLine(lace, -42 + i * 14, -43, -42 + i * 14, -21);
            }
            g.Restore(state);
        }
    }
}
