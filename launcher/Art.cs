// The picture behind the launcher, drawn here, and the pictures on the tiles, from the .jpg files in this folder.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace Madden25
{
    static class Art
    {
        // The drawing is made for this size and scales with the window.
        public const int Width = 1280, Height = 720;
        // The black bars, and the pages between them.
        public const int BarTop = 90, BarHeight = 40, FootTop = 658;
        public const int Left = 80, Top = 150, PageWidth = 1120, PageHeight = 484;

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

        // The picture of a tile, or null when its file is missing.
        static Bitmap Find(string name)
        {
            try
            {
                // A texture pack brings its own with a full path.
                string file = Path.IsPathRooted(name) ? name : Project.At("launcher", "tile-" + name + ".jpg");
                return File.Exists(file) ? Read(File.ReadAllBytes(file)) : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // A tile's picture at its size, dark at the bottom for the words. The focus is the part to keep in view, from 0 to 1.
        public static Bitmap Tile(string name, Size size, PointF focus)
        {
            Bitmap result = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.Clear(Theme.Panel);
                if (name[0] == '#') { Icon(g, name, size); return result; }
                using (Bitmap picture = Find(name))
                {
                    if (picture == null) return result;
                    // Fills the tile and keeps the proportions.
                    float scale = Math.Max(size.Width / (float)picture.Width, size.Height / (float)picture.Height);
                    float w = picture.Width * scale, h = picture.Height * scale;
                    float x = (size.Width - w) * focus.X, y = (size.Height - h) * focus.Y;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using (ImageAttributes edges = new ImageAttributes())
                    {
                        // Without this the edges get lighter.
                        edges.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(picture, new PointF[] { new PointF(x, y), new PointF(x + w, y), new PointF(x, y + h) },
                                    new RectangleF(0, 0, picture.Width, picture.Height), GraphicsUnit.Pixel, edges);
                    }
                }
                // A wide tile has its words on the left, so its right side stays bright.
                bool wide = size.Width > size.Height * 2.5f;
                Shade(g, size, 90, wide ? new int[] { 0, 0, 95, 205 } : new int[] { 0, 0, 158, 240 }, new float[] { 0, wide ? .45f : .32f, wide ? .75f : .66f, 1 });
                if (wide) Shade(g, size, 0, new int[] { 170, 140, 0, 0 }, new float[] { 0, .25f, .55f, 1 });
            }
            return result;
        }

        static void Shade(Graphics g, Size size, float angle, int[] dark, float[] at)
        {
            using (LinearGradientBrush shade = new LinearGradientBrush(new RectangleF(-1, -1, size.Width + 2, size.Height + 2), Color.Black, Color.Black, angle))
            {
                ColorBlend blend = new ColorBlend();
                blend.Positions = at;
                blend.Colors = Array.ConvertAll<int, Color>(dark, delegate(int alpha) { return Color.FromArgb(alpha, 8, 10, 14); });
                shade.InterpolationColors = blend;
                g.FillRectangle(shade, 0, 0, size.Width, size.Height);
            }
        }

        // The dark tiles with a large sign, for what is about the program and not the game.
        static void Icon(Graphics g, string name, Size size)
        {
            Theme.Smooth(g);
            using (LinearGradientBrush back = new LinearGradientBrush(new RectangleF(0, -1, size.Width, size.Height + 2), Color.FromArgb(66, 67, 70), Color.FromArgb(28, 29, 32), 90f))
                g.FillRectangle(back, 0, 0, size.Width, size.Height);
            float u = size.Height / 154f, step = 7 * Theme.Scale;
            using (Pen stripe = new Pen(Color.FromArgb(26, 0, 0, 0), 2.4f * Theme.Scale))
                for (float x = -size.Height; x < size.Width; x += step) g.DrawLine(stripe, x, size.Height, x + size.Height, 0);
            using (LinearGradientBrush metal = new LinearGradientBrush(new RectangleF(0, -1, size.Width, 118 * u), Color.FromArgb(142, 143, 147), Color.FromArgb(60, 61, 65), 90f))
            using (Pen line = new Pen(metal, 8 * u))
            {
                metal.WrapMode = WrapMode.TileFlipXY;
                line.StartCap = line.EndCap = LineCap.Round;
                line.LineJoin = LineJoin.Round;
                if (name == "#gears") { Gear(g, metal, 58 * u, 52 * u, 66 * u, 9, 8); Gear(g, metal, 158 * u, 44 * u, 34 * u, 8, 4); }
                if (name == "#page") Paper(g, line, u);
                if (name == "#disc") Disc(g, metal, line, u);
                if (name == "#news") Megaphone(g, metal, line, u);
                if (name == "#wrench") Wrench(g, metal, u);
                if (name == "#drive") Drive(g, line, u);
                if (name == "#chat" && !Logo(g, size)) Bubble(g, metal, line, u);
            }
        }

        static void Gear(Graphics g, Brush brush, float x, float y, float radius, int teeth, float turn)
        {
            using (GraphicsPath path = new GraphicsPath(FillMode.Alternate))
            {
                PointF[] edge = new PointF[teeth * 4];
                double part = Math.PI * 2 / teeth, start = turn * Math.PI / 180;
                double[] at = { 0, .13, .45, .58 };
                for (int i = 0; i < edge.Length; i++)
                {
                    double angle = start + (i / 4 + at[i % 4]) * part;
                    float r = i % 4 == 1 || i % 4 == 2 ? radius : radius * .8f;
                    edge[i] = new PointF(x + (float)Math.Cos(angle) * r, y + (float)Math.Sin(angle) * r);
                }
                path.AddPolygon(edge);
                float hole = radius * .4f;
                path.AddEllipse(x - hole, y - hole, hole * 2, hole * 2);
                g.FillPath(brush, path);
            }
        }

        // A sheet with a folded corner.
        static void Paper(Graphics g, Pen line, float u)
        {
            float w = 34 * u, h = 44 * u, fold = 20 * u;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(new PointF[] { new PointF(-w, -h), new PointF(w - fold, -h), new PointF(w, -h + fold), new PointF(w, h), new PointF(-w, h) });
                path.StartFigure();
                path.AddLines(new PointF[] { new PointF(w - fold, -h), new PointF(w - fold, -h + fold), new PointF(w, -h + fold) });
                for (int i = 0; i < 3; i++) Stroke(path, -w + 16 * u, (-12 + i * 17) * u, (i == 2 ? 4 : w / u - 16) * u, (-12 + i * 17) * u);
                Turn(path, 74 * u, 54 * u, -16, 1);
                g.DrawPath(line, path);
            }
        }

        static void Stroke(GraphicsPath path, float x, float y, float toX, float toY)
        {
            path.StartFigure();
            path.AddLine(x, y, toX, toY);
        }

        // Puts a drawing in its place. The path turns and not the picture, so that the light on it stays the same.
        static void Turn(GraphicsPath path, float x, float y, float angle, float scale)
        {
            using (Matrix matrix = new Matrix())
            {
                matrix.Translate(x, y);
                matrix.Rotate(angle);
                matrix.Scale(scale, scale);
                path.Transform(matrix);
            }
        }

        static void Disc(Graphics g, Brush metal, Pen line, float u)
        {
            float x = 68 * u, y = 52 * u, r = 44 * u;
            using (GraphicsPath path = new GraphicsPath(FillMode.Alternate))
            {
                path.AddEllipse(x - r, y - r, r * 2, r * 2);
                path.AddEllipse(x - 15 * u, y - 15 * u, 30 * u, 30 * u);
                g.FillPath(metal, path);
            }
            // The light on it.
            using (GraphicsPath shine = new GraphicsPath())
            using (SolidBrush light = new SolidBrush(Color.FromArgb(46, 255, 255, 255)))
                foreach (float from in new float[] { 205, 25 })
                {
                    shine.Reset();
                    shine.AddArc(x - r, y - r, r * 2, r * 2, from, 34);
                    shine.AddArc(x - 15 * u, y - 15 * u, 30 * u, 30 * u, from + 34, -34);
                    shine.CloseFigure();
                    g.FillPath(light, shine);
                }
            using (Pen ring = new Pen(Color.FromArgb(110, 20, 21, 24), 2.5f * u)) g.DrawEllipse(ring, x - 22 * u, y - 22 * u, 44 * u, 44 * u);
            g.DrawEllipse(line, x - 6 * u, y - 6 * u, 12 * u, 12 * u);
        }

        static void Megaphone(Graphics g, Brush metal, Pen line, float u)
        {
            // The horn and the part to speak into, then the grip and the sound.
            using (GraphicsPath solid = new GraphicsPath())
            using (GraphicsPath lines = new GraphicsPath())
            {
                solid.AddPolygon(new PointF[] { new PointF(-20 * u, -15 * u), new PointF(32 * u, -38 * u), new PointF(32 * u, 38 * u), new PointF(-20 * u, 15 * u) });
                solid.AddRectangle(new RectangleF(-46 * u, -15 * u, 21 * u, 30 * u));
                Stroke(lines, 36 * u, -36 * u, 36 * u, 36 * u);
                lines.StartFigure();
                lines.AddLines(new PointF[] { new PointF(-35 * u, 17 * u), new PointF(-29 * u, 38 * u), new PointF(-15 * u, 38 * u), new PointF(-19 * u, 20 * u) });
                Stroke(lines, 54 * u, 0, 72 * u, 0);
                Stroke(lines, 52 * u, -20 * u, 67 * u, -30 * u);
                Stroke(lines, 52 * u, 20 * u, 67 * u, 30 * u);
                foreach (GraphicsPath path in new GraphicsPath[] { solid, lines }) Turn(path, 66 * u, 48 * u, -14, .84f);
                g.FillPath(metal, solid);
                float width = line.Width;
                line.Width = 6.5f * u;
                g.DrawPath(line, lines);
                line.Width = width;
            }
        }

        static void Wrench(Graphics g, Brush metal, float u)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                // Around the head, into the jaw, and down the handle.
                float r = 27 * u, jaw = 11 * u, hand = 10 * u, end = 62 * u, y = -34 * u;
                float open = (float)(Math.Asin(jaw / r) * 180 / Math.PI), neck = (float)(Math.Asin(hand / r) * 180 / Math.PI);
                path.AddArc(-r, y - r, r * 2, r * 2, -90 + open, 180 - open - neck);
                path.AddArc(-hand, end - hand * 2, hand * 2, hand * 2, 0, 180);
                path.AddArc(-r, y - r, r * 2, r * 2, 90 + neck, 180 - open - neck);
                path.AddLine(-jaw, y + 2 * u, jaw, y + 2 * u);
                path.CloseFigure();
                path.AddEllipse(-4.5f * u, 47.5f * u, 9 * u, 9 * u);
                Turn(path, 80 * u, 56 * u, 45, 1);
                g.FillPath(metal, path);
            }
        }

        // A drive with room in it.
        static void Drive(Graphics g, Pen line, float u)
        {
            float x = 24 * u, y = 22 * u, w = 112 * u, h = 68 * u;
            g.DrawLines(line, new PointF[] { new PointF(x, y + 38 * u), new PointF(x + 20 * u, y), new PointF(x + w - 20 * u, y), new PointF(x + w, y + 38 * u) });
            g.DrawRectangle(line, x, y + 38 * u, w, h - 38 * u);
            g.DrawLine(line, x + 18 * u, y + 53 * u, x + 54 * u, y + 53 * u);
            g.DrawLine(line, x + w - 18 * u, y + 53 * u, x + w - 17 * u, y + 53 * u);
        }

        static void Bubble(Graphics g, Brush metal, Pen line, float u)
        {
            float x = 24 * u, y = 16 * u, w = 116 * u, h = 72 * u, d = 36 * u;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(x, y, d, d, 180, 90);
                path.AddArc(x + w - d, y, d, d, 270, 90);
                path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
                path.AddLine(x + 62 * u, y + h, x + 34 * u, y + h + 24 * u);
                path.AddLine(x + 34 * u, y + h + 24 * u, x + 34 * u, y + h);
                path.AddArc(x, y + h - d, d, d, 90, 90);
                path.CloseFigure();
                g.DrawPath(line, path);
            }
            for (int i = 0; i < 3; i++) g.FillEllipse(metal, x + (26 + i * 26) * u, y + h / 2 - 6 * u, 12 * u, 12 * u);
        }

        // Discord's own logo, when its file is here. It is theirs, so it is never drawn or changed, only shown.
        static bool Logo(Graphics g, Size size)
        {
            string file = Project.At("launcher", "discord-logo.png");
            Bitmap logo = null;
            try { if (File.Exists(file)) logo = Read(File.ReadAllBytes(file)); }
            catch (IOException) { }
            if (logo == null) return false;
            using (logo)
            {
                float scale = Math.Min(size.Width * .62f / logo.Width, size.Height * .4f / logo.Height), w = logo.Width * scale, h = logo.Height * scale;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(logo, new RectangleF((size.Width - w) / 2, (size.Height * .76f - h) / 2, w, h));
            }
            return true;
        }

        public static Bitmap Draw(int width, int height)
        {
            Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                Theme.Smooth(g);
                g.Clear(Theme.Paper);
                g.ScaleTransform(width / (float)Width, height / (float)Height);
                using (Pen chalk = new Pen(Color.FromArgb(128, 255, 255, 255), 4)) Playbook(g, chalk);
                using (SolidBrush black = new SolidBrush(Theme.Bar))
                {
                    g.FillRectangle(black, 0, BarTop, Width, BarHeight);
                    g.FillRectangle(black, 0, FootTop, Width, Height - FootTop);
                }
                const float letters = 29;
                float name = Lettering.MeasureName("MADDEN ", letters);
                Lettering.DrawName(g, "MADDEN", letters, Theme.Ink, new RectangleF(Left, 24, 400, 50));
                Lettering.DrawName(g, "25", letters, Theme.Red, new RectangleF(Left + name, 24, 200, 50));
                // A plate behind it, as under the logo in the game.
                float x = Left + name + Lettering.MeasureName("25", letters) + 8;
                using (SolidBrush plate = new SolidBrush(Theme.Ink))
                    g.FillPolygon(plate, new PointF[] { new PointF(x + 7, 34.5f), new PointF(x + 58, 34.5f), new PointF(x + 51, 63.5f), new PointF(x, 63.5f) });
                // Leaning like the name.
                using (Matrix lean = new Matrix(1, 0, -.21f, 1, .21f * 49, 0)) g.MultiplyTransform(lean);
                Lettering.Draw(g, "PC", 17, Color.White, new RectangleF(x, 24, 58, 50), StringAlignment.Center);
                g.ResetTransform();
            }
            return result;
        }

        // Plays as a coach draws them, around the pages.
        static void Playbook(Graphics g, Pen pen)
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            Cross(g, pen, 28, 190, 26);
            Run(g, pen, new PointF(18, 420), new PointF(18, 360), new PointF(52, 360), new PointF(52, 292), 0, -1);
            Ring(g, pen, 36, 556, 16);
            Ring(g, pen, 1238, 193, 13);
            Run(g, pen, new PointF(1238, 212), new PointF(1238, 282), new PointF(1248, 272), new PointF(1248, 346), 0, 1);
            Cross(g, pen, 1226, 470, 26);
            g.DrawLine(pen, 1239, 520, 1239, 600);
            Ring(g, pen, 430, 58, 15);
            g.DrawLine(pen, 470, 60, 620, 60);
            Run(g, pen, new PointF(620, 60), new PointF(680, 60), new PointF(680, 26), new PointF(732, 26), 1, 0);
            Cross(g, pen, 820, 30, 24);
            g.DrawLine(pen, 890, 70, 980, 70);
        }

        public static void Cross(Graphics g, Pen pen, float x, float y, float size)
        {
            g.DrawLine(pen, x, y, x + size, y + size);
            g.DrawLine(pen, x + size, y, x, y + size);
        }

        static void Ring(Graphics g, Pen pen, float x, float y, float radius) { g.DrawEllipse(pen, x - radius, y - radius, radius * 2, radius * 2); }

        // A route with an arrow. The last two say where it points.
        public static void Run(Graphics g, Pen pen, PointF from, PointF bend, PointF bend2, PointF to, float dx, float dy)
        {
            float tip = pen.Width * 3.5f;
            g.DrawBezier(pen, from, bend, bend2, to);
            g.DrawLines(pen, new PointF[] { new PointF(to.X - (dx + dy) * tip, to.Y - (dx + dy) * tip), to,
                                            new PointF(to.X - (dx - dy) * tip, to.Y - (dy - dx) * tip) });
        }
    }
}
