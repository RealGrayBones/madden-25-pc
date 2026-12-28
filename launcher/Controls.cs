// The colors and the parts of the launcher's window.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Madden25
{
    static class Theme
    {
        public static readonly Color Paper = Color.FromArgb(195, 203, 217);
        public static readonly Color Bar = Color.FromArgb(11, 13, 17);
        public static readonly Color Panel = Color.FromArgb(27, 30, 36);
        public static readonly Color Edge = Color.FromArgb(12, 14, 18);
        public static readonly Color Key = Color.FromArgb(58, 64, 75);
        public static readonly Color KeyHover = Color.FromArgb(84, 92, 107);
        public static readonly Color Text = Color.White;
        public static readonly Color Dim = Color.FromArgb(205, 211, 221);
        public static readonly Color Accent = Color.FromArgb(247, 180, 19);
        public static readonly Color AccentHover = Color.FromArgb(255, 205, 84);
        public static readonly Color Ink = Color.FromArgb(21, 24, 30);
        public static readonly Color Red = Color.FromArgb(165, 40, 27);
        public static readonly Color Good = Color.FromArgb(47, 138, 58);
        public static readonly Color Bad = Color.FromArgb(179, 38, 30);
        public static float Scale = 1;
        // The whole window's picture. Every control paints its own part of it first.
        public static Bitmap Backdrop;

        public static int Px(float value) { return (int)Math.Round(value * Scale); }

        public static Font Font(float pixels, FontStyle style)
        {
            return new Font("Segoe UI", pixels * Scale, style, GraphicsUnit.Pixel);
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }

        public static void Behind(Control control, Graphics g)
        {
            Point at = Point.Empty;
            for (Control c = control; c != null && !(c is Form); c = c.Parent) at.Offset(c.Location);
            g.DrawImage(Backdrop, control.ClientRectangle, new Rectangle(at, control.ClientSize), GraphicsUnit.Pixel);
            Smooth(g);
        }

        public static void Fill(Graphics g, Rectangle area, Color color)
        {
            // With smooth edges, Windows covers the first row and column of pixels only by half.
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush brush = new SolidBrush(color)) g.FillRectangle(brush, area);
            g.SmoothingMode = before;
        }

        // A line inside the edge of an area.
        public static void Frame(Graphics g, Rectangle area, Color color, int width)
        {
            Fill(g, new Rectangle(area.X, area.Y, area.Width, width), color);
            Fill(g, new Rectangle(area.X, area.Bottom - width, area.Width, width), color);
            Fill(g, new Rectangle(area.X, area.Y, width, area.Height), color);
            Fill(g, new Rectangle(area.Right - width, area.Y, width, area.Height), color);
        }

        // The gold light around what is chosen, in the space between the frame and the control's own edge.
        public static void Glow(Graphics g, Rectangle inner, int space)
        {
            for (int i = space; i > 0; i--) Fill(g, Rectangle.Inflate(inner, i, i), Color.FromArgb(170 / Math.Max(1, space), Accent));
        }

        public static void Write(Graphics g, string text, Font font, Color color, RectangleF area, StringAlignment across, StringAlignment down)
        {
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush brush = new SolidBrush(color))
            {
                format.Alignment = across;
                format.LineAlignment = down;
                format.Trimming = StringTrimming.EllipsisCharacter;
                format.FormatFlags = StringFormatFlags.LineLimit;
                g.DrawString(text, font, brush, area, format);
            }
        }

        // A key of the keyboard, or a shoulder button of the controller.
        public static void KeyCap(Graphics g, string text, RectangleF key)
        {
            using (GraphicsPath path = new GraphicsPath())
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(233, 236, 241)))
            {
                float d = 9 * Scale;
                path.AddArc(key.X, key.Y, d, d, 180, 90);
                path.AddArc(key.Right - d, key.Y, d, d, 270, 90);
                path.AddArc(key.Right - d, key.Bottom - d, d, d, 0, 90);
                path.AddArc(key.X, key.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
            }
            Lettering.Draw(g, text, 9 * Scale, Ink, key, StringAlignment.Center);
        }

        public const ControlStyles Painted = ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer;
    }

    // Holds other controls and shows the picture, or a dark panel on it.
    class Sheet : Panel
    {
        public bool Dark;
        public Sheet() { SetStyle(Theme.Painted, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            if (!Dark) return;
            Theme.Fill(e.Graphics, ClientRectangle, Theme.Panel);
            // Only a panel of its own has an edge, not one that stands on another.
            Sheet on = Parent as Sheet;
            if (on == null || !on.Dark) Theme.Frame(e.Graphics, ClientRectangle, Theme.Edge, Theme.Px(2));
        }
    }

    // A line of text. With letters it uses the launcher's own ones, for names, and otherwise the ones of Windows.
    class Caption : Control
    {
        public StringAlignment Across = StringAlignment.Near;
        public bool OnPanel;
        public float Letters;
        public Caption() { SetStyle(Theme.Painted, true); SetStyle(ControlStyles.Selectable, false); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            if (OnPanel) Theme.Fill(e.Graphics, ClientRectangle, Theme.Panel);
            if (Letters > 0) Lettering.Draw(e.Graphics, Text, Letters * Theme.Scale, ForeColor, ClientRectangle, Across);
            else Theme.Write(e.Graphics, Text, Font, ForeColor, ClientRectangle, Across, StringAlignment.Center);
        }
    }

    // One of several choices side by side. A radio button, so the arrow keys work.
    class Choice : RadioButton
    {
        bool hover;
        public Choice()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
            CheckedChanged += delegate { Invalidate(); };
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Color back = !Enabled ? Checked ? Color.FromArgb(112, 88, 32) : Color.FromArgb(38, 42, 50) : Checked ? Theme.Accent : hover ? Theme.KeyHover : Theme.Key;
            Theme.Smooth(e.Graphics);
            Theme.Fill(e.Graphics, ClientRectangle, back);
            Theme.Frame(e.Graphics, ClientRectangle, Focused ? Color.White : Theme.Edge, Theme.Px(Focused ? 3 : 2));
            DrawName(e.Graphics, !Enabled ? Color.FromArgb(180, 187, 199) : Checked ? Theme.Ink : Theme.Text);
        }
        protected virtual void DrawName(Graphics g, Color color)
        {
            Lettering.Draw(g, Text, 11 * Theme.Scale, color, RectangleF.Inflate(ClientRectangle, -Theme.Px(6), 0), StringAlignment.Center);
        }
    }

    // The choice of another frame rate. Once chosen it is the number itself, with an arrow on each side.
    class RateChoice : Choice
    {
        public const int Wide = 178;
        const int Arrow = 44, Step = 5;
        readonly Timer typing = new Timer();
        string typed = "";
        int value = 60, over;
        bool adjusting;
        public event Action<int> Picked;
        public event Action ModeChanged;

        public RateChoice()
        {
            // Two numbers can be all, so it does not wait for a third one forever.
            typing.Interval = 1500;
            typing.Tick += delegate { FinishTyping(true); };
        }

        protected override void Dispose(bool disposing) { if (disposing) typing.Dispose(); base.Dispose(disposing); }

        public int Value { get { return value; } set { if (this.value == value) return; this.value = value; Invalidate(); } }
        // Left and right change the number and do not go to another button.
        public bool Adjusting { get { return adjusting; } }
        public bool Busy { get { return typed != ""; } }

        void SetAdjusting(bool wanted)
        {
            if (adjusting == wanted) return;
            adjusting = wanted;
            Invalidate();
            if (ModeChanged != null) ModeChanged();
        }

        void Pick(int wanted)
        {
            Value = Math.Max(Settings.Slowest, Math.Min(Settings.Fastest, wanted));
            Invalidate();
            if (Picked != null) Picked(value);
        }

        void FinishTyping(bool keep)
        {
            typing.Stop();
            string number = typed;
            typed = "";
            if (number != "" && keep) Pick(int.Parse(number)); else Invalidate();
        }

        // True when the key was for the number.
        public bool Takes(Keys key)
        {
            if (!Checked) return false;
            bool enter = key == Keys.Enter, escape = key == Keys.Escape;
            if (typed != "")
            {
                FinishTyping(!escape);
                if (enter || escape) return true;
            }
            if (!adjusting)
            {
                if (enter) SetAdjusting(true);
                return enter;
            }
            if (key == Keys.Left || key == Keys.Right) { Pick(value + (key == Keys.Left ? -Step : Step)); return true; }
            SetAdjusting(false);
            return enter || escape;
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (e.KeyChar >= '0' && e.KeyChar <= '9' && (typed != "" || e.KeyChar != '0'))
            {
                Checked = true;
                typed += e.KeyChar;
                typing.Stop();
                if (typed.Length == 3) FinishTyping(true); else typing.Start();
                Invalidate();
                e.Handled = true;
            }
            else if (e.KeyChar == '\b' && typed != "")
            {
                typed = typed.Substring(0, typed.Length - 1);
                Invalidate();
                e.Handled = true;
            }
            base.OnKeyPress(e);
        }

        int Side(int x) { return !Checked ? 0 : x < Theme.Px(Arrow) ? -1 : x >= Width - Theme.Px(Arrow) ? 1 : 0; }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int side = e.Button == MouseButtons.Left ? Side(e.X) : 0;
            if (side != 0) { FinishTyping(true); Pick(value + side * Step); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (over != Side(e.X)) { over = Side(e.X); Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { over = 0; base.OnMouseLeave(e); }
        protected override void OnMouseWheel(MouseEventArgs e) { if (Checked) { FinishTyping(true); Pick(value + (e.Delta > 0 ? 1 : -1)); } base.OnMouseWheel(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { FinishTyping(true); SetAdjusting(false); Invalidate(); base.OnLostFocus(e); }

        protected override void DrawName(Graphics g, Color color)
        {
            if (!Checked) { base.DrawName(g, color); return; }
            float s = Theme.Scale, y = Height / 2f;
            int arrow = Theme.Px(Arrow), edge = Theme.Px(Focused ? 3 : 2);
            for (int side = -1; side <= 1; side += 2)
            {
                bool end = value == (side < 0 ? Settings.Slowest : Settings.Fastest);
                Rectangle area = new Rectangle(side < 0 ? edge : Width - arrow, edge, arrow - edge, Height - 2 * edge);
                if (Enabled && !end && (over == side || adjusting)) Theme.Fill(g, area, Theme.AccentHover);
                float x = area.X + area.Width / 2f;
                using (Pen pen = new Pen(end ? Color.FromArgb(90, color) : color, 3.2f * s))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawLines(pen, new PointF[] { new PointF(x - side * 3 * s, y - 6.5f * s), new PointF(x + side * 3.5f * s, y), new PointF(x - side * 3 * s, y + 6.5f * s) });
                }
            }
            RectangleF middle = new RectangleF(arrow, 0, Width - 2 * arrow, Height);
            Lettering.Draw(g, typed != "" ? typed : value + " FPS", 12 * s, color, middle, StringAlignment.Center);
            if (typed != "") Theme.Fill(g, new Rectangle((int)(Width / 2f + Lettering.Measure(typed, 12 * s) / 2 + 3 * s), (int)(y - 9 * s), Theme.Px(2), Theme.Px(18)), color);
        }
    }

    // A box to tick, with its name beside it.
    class Tick : CheckBox
    {
        bool hover;
        public Tick()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
            CheckedChanged += delegate { Invalidate(); };
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            float s = Theme.Scale;
            Theme.Smooth(g);
            Theme.Fill(g, ClientRectangle, Theme.Panel);
            int size = Theme.Px(28);
            Rectangle box = new Rectangle(Theme.Px(8), (Height - size) / 2, size, size);
            Theme.Fill(g, box, !Enabled ? Checked ? Color.FromArgb(112, 88, 32) : Color.FromArgb(38, 42, 50) : Checked ? Theme.Accent : hover ? Theme.KeyHover : Theme.Key);
            Theme.Frame(g, box, Focused ? Color.White : Theme.Edge, Theme.Px(Focused ? 3 : 2));
            if (Checked)
                using (Pen pen = new Pen(Theme.Ink, 3.5f * s))
                {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    float x = box.X, y = box.Y;
                    g.DrawLines(pen, new PointF[] { new PointF(x + 7.5f * s, y + 14.5f * s), new PointF(x + 12 * s, y + 19 * s), new PointF(x + 20.5f * s, y + 9.5f * s) });
                }
            Lettering.Draw(g, Text, 12 * s, Enabled ? Theme.Text : Theme.Dim, new RectangleF(box.Right + 10 * s, 0, Width - box.Right - 10 * s, Height), StringAlignment.Near);
        }
    }

    class FlatButton : Button
    {
        bool hover;
        public bool Gold;
        public FlatButton()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            // The one with the focus is gold, as in the game's menus.
            bool gold = Enabled && (Focused || Gold);
            Color back = !Enabled ? Color.FromArgb(38, 42, 50) : gold ? hover ? Theme.AccentHover : Theme.Accent : hover ? Theme.KeyHover : Theme.Key;
            Theme.Smooth(e.Graphics);
            Theme.Fill(e.Graphics, ClientRectangle, back);
            Theme.Frame(e.Graphics, ClientRectangle, Focused && Enabled ? Color.White : Theme.Edge, Theme.Px(Focused ? 3 : 2));
            RectangleF text = RectangleF.Inflate(ClientRectangle, -Theme.Px(8), 0);
            Lettering.Draw(e.Graphics, Text.ToUpperInvariant(), 11 * Theme.Scale, !Enabled ? Theme.Dim : gold ? Theme.Ink : Theme.Text, text, StringAlignment.Center);
        }
    }

    // A picture with a name on it that opens something. Its edge has room for the light around the chosen one.
    class Tile : Button
    {
        public const int Space = 5;  // Around the picture, half of the gap between two tiles.
        readonly string picture;
        readonly PointF focus;
        Bitmap drawn;
        string more = "";
        public bool Big;

        public Tile(string picture, float focusX, float focusY)
        {
            this.picture = picture;
            focus = new PointF(focusX, focusY);
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
        }

        // The small line under the name.
        public string More { get { return more; } set { if (more == value) return; more = value; Invalidate(); } }

        void Forget() { if (drawn != null) drawn.Dispose(); drawn = null; Invalidate(); }

        protected override void Dispose(bool disposing) { if (disposing) Forget(); base.Dispose(disposing); }
        // Only a mouse that moves chooses a tile, not one that lies still while a page opens under it.
        public static Point Mouse = MousePosition;
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (Enabled && !Focused && Mouse != MousePosition) Focus();
            Mouse = MousePosition;
            base.OnMouseMove(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Behind(this, g);
            int space = Theme.Px(Space);
            Rectangle inner = Rectangle.Inflate(ClientRectangle, -space, -space);
            bool chosen = Focused && Enabled;
            if (chosen) Theme.Glow(g, inner, space);
            if (drawn != null && drawn.Size != inner.Size) Forget();
            if (drawn == null) drawn = Art.Tile(picture, inner.Size, focus);
            g.DrawImage(drawn, inner, new Rectangle(Point.Empty, drawn.Size), GraphicsUnit.Pixel);
            if (!Enabled) Theme.Fill(g, inner, Color.FromArgb(120, 8, 10, 14));
            Theme.Frame(g, inner, chosen ? Theme.Accent : Theme.Edge, Theme.Px(chosen ? 4 : 2));
            float s = Theme.Scale, left = inner.X + 18 * s, width = inner.Width - 36 * s, bottom = inner.Bottom - 13 * s;
            if (more != "")
            {
                float line = Big ? 23 : 20;
                using (Font font = Theme.Font(Big ? 16 : 14, FontStyle.Regular))
                    Theme.Write(g, more, font, Theme.Dim, new RectangleF(left, bottom - line * s, width, line * s), StringAlignment.Near, StringAlignment.Center);
                bottom -= (line + 2) * s;
            }
            float name = Big ? 44 : 25;
            Lettering.Draw(g, Text.ToUpperInvariant(), (Big ? 27 : 14.5f) * s, Theme.Text, new RectangleF(left, bottom - name * s, width, name * s), StringAlignment.Near);
        }
    }

    // What the launcher is doing, on the page with the tiles.
    class StatusCard : Control
    {
        string head = "";
        double part = -1;
        // A bar at the bottom, from 0 to 1. None below 0.
        public double Part { get { return part; } set { if (part == value) return; part = value; Invalidate(); } }
        public StatusCard() { SetStyle(Theme.Painted, true); SetStyle(ControlStyles.Selectable, false); }
        public string Head { get { return head; } set { head = value; Invalidate(); } }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Behind(this, g);
            int space = Theme.Px(Tile.Space);
            Rectangle inner = Rectangle.Inflate(ClientRectangle, -space, -space);
            Theme.Fill(g, inner, Color.FromArgb(35, 39, 47));
            float s = Theme.Scale;
            using (Pen chalk = new Pen(Color.FromArgb(24, 255, 255, 255), 10 * s))
            {
                chalk.StartCap = chalk.EndCap = LineCap.Round;
                chalk.LineJoin = LineJoin.Round;
                float x = inner.Right - 210 * s, y = inner.Y + 32 * s;
                Art.Cross(g, chalk, x, y, 38 * s);
                Art.Run(g, chalk, new PointF(x + 66 * s, y + 82 * s), new PointF(x + 136 * s, y + 82 * s), new PointF(x + 150 * s, y + 40 * s), new PointF(x + 150 * s, y - 8 * s), 0, -1);
            }
            Theme.Frame(g, inner, Theme.Edge, Theme.Px(2));
            float left = inner.X + 18 * s, width = inner.Width - 36 * s;
            Lettering.Draw(g, head.ToUpperInvariant(), 14.5f * s, Theme.Accent, new RectangleF(left, inner.Y + 18 * s, width, 25 * s), StringAlignment.Near);
            using (Font font = Theme.Font(16, FontStyle.Regular))
                Theme.Write(g, Text, font, Theme.Text, new RectangleF(left, inner.Y + 50 * s, width, inner.Height - 62 * s), StringAlignment.Near, StringAlignment.Near);
            if (part < 0) return;
            Rectangle bar = new Rectangle((int)left, inner.Bottom - Theme.Px(30), (int)width, Theme.Px(12));
            Theme.Fill(g, bar, Theme.Bar);
            Theme.Fill(g, new Rectangle(bar.X, bar.Y, (int)(bar.Width * part), bar.Height), Theme.Accent);
        }
    }

    // The pages side by side on the black bar. LB and RB, Q and E or the mouse change them.
    class TabBar : Control
    {
        const float Lean = 18, Keys = 86;
        readonly string[] names;
        int open;
        public event Action<int> Chosen;

        public TabBar(string[] names)
        {
            this.names = names;
            SetStyle(Theme.Painted, true);
            SetStyle(ControlStyles.Selectable, false);
            AccessibleRole = AccessibleRole.PageTabList;
            AccessibleName = string.Join(", ", names);
        }

        public int Open { get { return open; } set { if (open == value) return; open = value; Invalidate(); } }

        static float WidthOf(string name) { return Lettering.Measure(name.ToUpperInvariant(), 13) + 58; }

        int At(int x)
        {
            float left = Keys + Lean / 2, at = x / Theme.Scale;
            for (int i = 0; i < names.Length; i++)
            {
                if (at >= left && at < left + WidthOf(names[i])) return i;
                left += WidthOf(names[i]);
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e) { Cursor = At(e.X) >= 0 ? Cursors.Hand : Cursors.Default; base.OnMouseMove(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int tab = At(e.X);
            if (tab >= 0 && e.Button == MouseButtons.Left && Chosen != null) Chosen(tab);
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Behind(this, g);
            Theme.KeyCap(g, Pad.InUse ? Pad.LB : "Q", new RectangleF(0, 9 * Theme.Scale, 32 * Theme.Scale, 22 * Theme.Scale));
            Theme.KeyCap(g, Pad.InUse ? Pad.RB : "E", new RectangleF(38 * Theme.Scale, 9 * Theme.Scale, 32 * Theme.Scale, 22 * Theme.Scale));
            float s = Theme.Scale, x = Keys, h = Height;
            for (int i = 0; i < names.Length; i++)
            {
                float w = WidthOf(names[i]);
                PointF[] shape = { new PointF(x * s, 0), new PointF((x + w) * s + 1, 0), new PointF((x + w + Lean) * s + 1, h), new PointF((x + Lean) * s, h) };
                using (SolidBrush brush = new SolidBrush(i == open ? Theme.Accent : Color.FromArgb(233, 236, 241))) g.FillPolygon(brush, shape);
                Lettering.Draw(g, names[i].ToUpperInvariant(), 13 * s, Theme.Ink, new RectangleF((x + Lean / 2) * s, 0, w * s, h), StringAlignment.Center);
                x += w;
            }
        }
    }

    // What the buttons do, at the bottom, for what the player uses.
    class Hints : Control
    {
        public Hints() { SetStyle(Theme.Painted, true); SetStyle(ControlStyles.Selectable, false); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            float x = Key(e.Graphics, 0, Pad.InUse ? Pad.A : "ENTER", Pad.Sony ? Color.FromArgb(64, 104, 178) : Theme.Good, "SELECT");
            Key(e.Graphics, x, Pad.InUse ? Pad.B : "ESC", Theme.Bad, Text.ToUpperInvariant());
        }
        float Key(Graphics g, float x, string key, Color color, string text)
        {
            float s = Theme.Scale, y = (Height - 22 * s) / 2;
            float w = Pad.InUse ? 22 * s : Lettering.Measure(key, 9 * s) + 16 * s;
            RectangleF ring = new RectangleF(x, y, w, 22 * s);
            if (Pad.InUse)
            {
                using (SolidBrush brush = new SolidBrush(color)) g.FillEllipse(brush, ring);
                Lettering.Draw(g, key, 9 * s, Color.White, ring, StringAlignment.Center);
            }
            else Theme.KeyCap(g, key, ring);
            Lettering.Draw(g, text, 11 * s, Color.White, new RectangleF(x + w + 8 * s, 0, 120 * s, Height), StringAlignment.Near);
            return x + w + 8 * s + Lettering.Measure(text, 11 * s) + 26 * s;
        }
    }

    // Moves while something is built or downloaded.
    class ProgressLine : Control
    {
        double part = -1;
        // From 0 to 1, or -1 when nobody can say how far it is.
        public double Part { get { return part; } set { if (part == value) return; part = value; Invalidate(); } }
        public ProgressLine() { SetStyle(Theme.Painted, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            if (part >= 0) { Theme.Fill(e.Graphics, new Rectangle(0, 0, (int)(Width * part), Height), Theme.Accent); return; }
            int wide = Width / 4;
            int x = (int)((Environment.TickCount & int.MaxValue) / 1800.0 % 1 * (Width + wide)) - wide;
            Theme.Fill(e.Graphics, new Rectangle(x, 0, wide, Height), Theme.Accent);
        }
    }

    // A line of the setup list: a mark, a name, what is wrong, and a button to fix it.
    class RequirementRow : Sheet
    {
        readonly Requirement item;
        public RequirementRow(Requirement item, string action, int width, int height, EventHandler click)
        {
            this.item = item;
            Dark = true;
            Size = new Size(width, height);
            if (action == "") return;
            FlatButton button = new FlatButton();
            button.Text = action;
            button.AccessibleName = action + " " + item.Name;
            button.SetBounds(Width - Theme.Px(150), (Height - Theme.Px(44)) / 2, Theme.Px(130), Theme.Px(44));
            button.Click += click;
            Controls.Add(button);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            float s = Theme.Scale, y = Height / 2f, left = (item.Plain ? 26 : 70) * s;
            if (!item.Plain) Mark(g, s, y);
            float width = Width - left - (Controls.Count > 0 ? 166 : 20) * s, high = 0;
            using (Font font = Theme.Font(15, FontStyle.Regular))
            {
                // One line or two, as the row has room.
                float line = font.GetHeight(g);
                bool two = g.MeasureString(item.Detail, font, 9999, StringFormat.GenericTypographic).Width > width && Height > 26 * s + 2 * line + 8 * s;
                high = (two ? 2 : 1) * line + 3 * s;
                float top = y - (26 * s + high) / 2;
                Lettering.Draw(g, item.Name, 13.5f * s, Theme.Text, new RectangleF(left, top, width, 26 * s), StringAlignment.Near);
                Theme.Write(g, item.Detail, font, Theme.Dim, new RectangleF(left, top + 26 * s, width, high), StringAlignment.Near, StringAlignment.Near);
            }
        }

        void Mark(Graphics g, float s, float y)
        {
            using (SolidBrush brush = new SolidBrush(item.Ok ? Theme.Good : Theme.Accent)) g.FillEllipse(brush, 22 * s, y - 15 * s, 30 * s, 30 * s);
            using (Pen pen = new Pen(item.Ok ? Color.White : Theme.Ink, 3 * s))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (item.Ok) g.DrawLines(pen, new PointF[] { new PointF(30.5f * s, y + .5f * s), new PointF(35 * s, y + 5 * s), new PointF(43.5f * s, y - 5 * s) });
                else
                {
                    g.DrawLine(pen, 37 * s, y - 8 * s, 37 * s, y + 1 * s);
                    g.DrawLine(pen, 37 * s, y + 7 * s, 37 * s, y + 7.5f * s);
                }
            }
        }
    }
}
