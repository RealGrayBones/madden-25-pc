// The launcher window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Madden 25 launcher")]
[assembly: AssemblyProduct("Madden 25 PC port (unofficial)")]
[assembly: AssemblyVersion("0.2.2.0")]

namespace Madden25
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            string self = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
            if (Array.IndexOf(args, "/built") >= 0) RememberSources(self);
            else if (IsOutdated(self)) { Rebuild(); return; }
            bool first;
            using (Mutex single = new Mutex(true, "Madden25Launcher", out first))
            {
                if (!first) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new LauncherForm(self));
                GC.KeepAlive(single);
            }
        }

        // Compiles the launcher again and opens it. This one has to close.
        public static void Rebuild()
        {
            ProcessStartInfo info = new ProcessStartInfo("cmd.exe", "/c \"\"" + Project.At("Setup.cmd") + "\" rebuild\"");
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WorkingDirectory = Project.Root;
            Process.Start(info);
        }

        static string SourceStamp { get { return Project.At("out", "launcher-from.txt"); } }

        // Files from a zip keep their old dates, so the dates alone cannot show an update.
        static void RememberSources(string self)
        {
            try
            {
                // An older program means that the new sources did not compile.
                if (File.GetLastWriteTimeUtc(self) < DateTime.UtcNow.AddMinutes(-10)) return;
                Directory.CreateDirectory(Project.At("out"));
                File.WriteAllText(SourceStamp, Project.HashLauncher());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // The sources are not the ones that this program was made from.
        static bool IsOutdated(string self)
        {
            if (!Directory.Exists(Project.At("launcher"))) return false;
            if (!File.Exists(Project.At("Setup.cmd")))
            {
                MessageBox.Show("Setup.cmd is missing from this folder, so the launcher cannot update itself. Get it from the project's page on GitHub and put it back.",
                                "Madden 25", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (File.Exists(SourceStamp)) return File.ReadAllText(SourceStamp) != Project.HashLauncher();
            DateTime built = File.GetLastWriteTimeUtc(self);
            foreach (string file in Directory.GetFiles(Project.At("launcher")))
                if (File.GetLastWriteTimeUtc(file) > built) return true;
            return false;
        }
    }

    static class Theme
    {
        public static readonly Color Night = Color.FromArgb(5, 8, 14);
        public static readonly Color Field = Color.FromArgb(54, 62, 78);
        public static readonly Color Text = Color.White;
        public static readonly Color Dim = Color.FromArgb(176, 184, 198);
        public static readonly Color Accent = Color.FromArgb(255, 196, 46);
        public static readonly Color AccentHover = Color.FromArgb(255, 214, 104);
        public static readonly Color Ink = Color.FromArgb(20, 22, 26);
        public static readonly Color Good = Color.FromArgb(52, 184, 104);
        public static float Scale = 1;
        // The whole window's picture. Every control paints its own part of it first.
        public static Bitmap Backdrop;

        public static int Px(float value) { return (int)Math.Round(value * Scale); }

        public static Font Font(float pixels, FontStyle style)
        {
            return new Font("Segoe UI", pixels * Scale, style, GraphicsUnit.Pixel);
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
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

        public static readonly Color SheetColor = Color.FromArgb(232, 9, 13, 24);
        public static void Dark(Graphics g, Rectangle area)
        {
            // With smooth edges, Windows covers the first row and column of pixels only by half.
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush brush = new SolidBrush(SheetColor)) g.FillRectangle(brush, area);
            g.SmoothingMode = before;
        }

        public static void Fill(Graphics g, Rectangle bounds, Color back, float radius)
        {
            using (GraphicsPath path = Round(new RectangleF(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1), Px(radius)))
            using (SolidBrush brush = new SolidBrush(back)) g.FillPath(brush, path);
        }

        public static void Outline(Graphics g, Rectangle bounds, Color color, float radius)
        {
            using (GraphicsPath path = Round(new RectangleF(bounds.X + 1, bounds.Y + 1, bounds.Width - 3, bounds.Height - 3), Px(radius)))
            using (Pen pen = new Pen(color, Px(2))) g.DrawPath(pen, path);
        }

        public static void Write(Graphics g, string text, Font font, Color color, RectangleF area, StringAlignment across, StringAlignment down)
        {
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            using (SolidBrush brush = new SolidBrush(color))
            {
                format.Alignment = across;
                format.LineAlignment = down;
                format.Trimming = StringTrimming.EllipsisCharacter;
                g.DrawString(text, font, brush, area, format);
            }
        }

        public static int Measure(string text, Font font)
        {
            using (Graphics g = Graphics.FromImage(Backdrop))
            {
                Smooth(g);
                return (int)Math.Ceiling(g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width) + 1;
            }
        }

        public const ControlStyles Painted = ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer;
    }

    // Holds other controls and shows the picture, or a dark sheet on it.
    class Sheet : Panel
    {
        public bool Dark, OnSheet;
        public Sheet() { SetStyle(Theme.Painted, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            if (OnSheet) Theme.Dark(e.Graphics, ClientRectangle);
            if (Dark) Theme.Fill(e.Graphics, ClientRectangle, Theme.SheetColor, 10);
        }
    }

    class Caption : Control
    {
        public StringAlignment Across = StringAlignment.Near;
        public bool OnSheet;
        public Caption() { SetStyle(Theme.Painted, true); SetStyle(ControlStyles.Selectable, false); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            if (OnSheet) Theme.Dark(e.Graphics, ClientRectangle);
            Theme.Write(e.Graphics, Text, Font, ForeColor, ClientRectangle, Across, StringAlignment.Center);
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
            Theme.Behind(this, e.Graphics);
            Theme.Dark(e.Graphics, ClientRectangle);
            Color back = !Enabled ? Color.FromArgb(28, 34, 48) : Checked ? Theme.Accent : hover ? Color.FromArgb(62, 74, 100) : Color.FromArgb(38, 46, 66);
            Theme.Fill(e.Graphics, ClientRectangle, back, 5);
            if (Focused) Theme.Outline(e.Graphics, ClientRectangle, Color.White, 5);
            Theme.Write(e.Graphics, Text, Font, !Enabled ? Theme.Dim : Checked ? Theme.Ink : Theme.Text, ClientRectangle, StringAlignment.Center, StringAlignment.Center);
        }
    }

    class FlatButton : Button
    {
        bool hover;
        public Color Back = Theme.Accent, BackHover = Theme.AccentHover;
        public FlatButton()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            Theme.Dark(e.Graphics, ClientRectangle);
            Color back = !Enabled ? Theme.Field : hover ? BackHover : Back;
            Theme.Fill(e.Graphics, ClientRectangle, back, 6);
            if (Focused && Enabled) Theme.Outline(e.Graphics, ClientRectangle, Color.White, 5);
            Color ink = Enabled ? Theme.Ink : Theme.Dim;
            Theme.Write(e.Graphics, Text, Font, ink, ClientRectangle, StringAlignment.Center, StringAlignment.Center);
        }
    }

    // A line of the main menu. The one with the focus is a bar with the laces of a football.
    class MenuItem : Button
    {
        public bool Open;  // Its page is showing.
        public MenuItem()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { if (Enabled) Focus(); base.OnMouseEnter(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Behind(this, g);
            float s = Theme.Scale, w = Width, h = Height;
            RectangleF text = new RectangleF(22 * s, 0, w - 80 * s, h);
            if (Focused && Enabled)
            {
                PointF[] bar = { new PointF(12 * s, 3 * s), new PointF(w - 3 * s, 3 * s), new PointF(w - 13 * s, h - 3 * s), new PointF(2 * s, h - 3 * s) };
                using (LinearGradientBrush brush = new LinearGradientBrush(new RectangleF(0, 0, w, h), Color.FromArgb(255, 218, 104), Color.FromArgb(248, 170, 22), 90f)) g.FillPolygon(brush, bar);
                using (Pen edge = new Pen(Color.White, 2 * s)) g.DrawPolygon(edge, bar);
                using (Pen lace = new Pen(Color.FromArgb(150, 74, 20), 2.6f * s))
                {
                    lace.StartCap = lace.EndCap = LineCap.Round;
                    float y = h / 2, x = w - 52 * s;
                    g.DrawLine(lace, x, y, x + 28 * s, y);
                    for (int i = 0; i < 4; i++) g.DrawLine(lace, x + (2 + i * 8) * s, y - 7 * s, x + (2 + i * 8) * s, y + 7 * s);
                }
                Lettering.Draw(g, Text, 21 * s, Theme.Ink, text, StringAlignment.Near);
                return;
            }
            if (Open) using (SolidBrush mark = new SolidBrush(Theme.Accent)) g.FillRectangle(mark, 6 * s, 12 * s, 4 * s, h - 24 * s);
            RectangleF shadow = text;
            shadow.Offset(1.5f * s, 2 * s);
            Lettering.Draw(g, Text, 21 * s, Color.FromArgb(150, 0, 0, 0), shadow, StringAlignment.Near);
            Lettering.Draw(g, Text, 21 * s, Enabled ? Theme.Text : Color.FromArgb(130, 140, 160), text, StringAlignment.Near);
        }
    }

    class ProgressLine : Control
    {
        public ProgressLine() { SetStyle(Theme.Painted, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            int part = Width / 4;
            int x = (int)((Environment.TickCount & int.MaxValue) / 1800.0 % 1 * (Width + part)) - part;
            using (SolidBrush brush = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(brush, x, 0, part, Height);
        }
    }

    // A line of the setup list: a mark, a name, what is wrong, and a button to fix it.
    class RequirementRow : Control
    {
        readonly Requirement item;
        readonly Font bold = Theme.Font(14, FontStyle.Bold), normal = Theme.Font(12, FontStyle.Regular);
        public RequirementRow(Requirement item, string action, EventHandler click)
        {
            this.item = item;
            SetStyle(Theme.Painted, true);
            Size = new Size(Theme.Px(522), Theme.Px(54));
            if (item.Ok) return;
            FlatButton button = new FlatButton();
            button.Text = action;
            button.AccessibleName = action + " " + item.Name;
            button.Font = Theme.Font(12, FontStyle.Bold);
            button.SetBounds(Width - Theme.Px(74), Theme.Px(7), Theme.Px(74), Theme.Px(32));
            button.Click += click;
            Controls.Add(button);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Behind(this, g);
            Theme.Dark(g, ClientRectangle);
            using (SolidBrush brush = new SolidBrush(item.Ok ? Theme.Good : Theme.Accent))
                g.FillEllipse(brush, 0, Theme.Px(4), Theme.Px(20), Theme.Px(20));
            using (Pen pen = new Pen(item.Ok ? Color.White : Theme.Ink, Theme.Px(2)))
            {
                float s = Theme.Scale;
                if (item.Ok)
                    g.DrawLines(pen, new PointF[] { new PointF(5.5f * s, 14.5f * s), new PointF(9 * s, 18 * s), new PointF(14.5f * s, 10.5f * s) });
                else
                {
                    g.DrawLine(pen, 10 * s, 9 * s, 10 * s, 15 * s);
                    g.DrawLine(pen, 10 * s, 17.5f * s, 10 * s, 19.5f * s);
                }
            }
            int width = Width - Theme.Px(item.Ok ? 30 : 114);
            Theme.Write(g, item.Name, bold, Theme.Text, new RectangleF(Theme.Px(30), Theme.Px(3), width, Theme.Px(20)), StringAlignment.Near, StringAlignment.Center);
            Theme.Write(g, item.Detail, normal, Theme.Dim, new RectangleF(Theme.Px(30), Theme.Px(24), width, Theme.Px(33)), StringAlignment.Near, StringAlignment.Near);
        }
    }

    class SheetTitle : Control
    {
        public SheetTitle(string text)
        {
            SetStyle(Theme.Painted, true);
            Text = text;
            SetBounds(Theme.Px(20), Theme.Px(14), Theme.Px(500), Theme.Px(34));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            Theme.Dark(e.Graphics, ClientRectangle);
Lettering.Draw(e.Graphics, Text, Theme.Px(20), Theme.Text, ClientRectangle, StringAlignment.Near);
        }
    }

    enum Page { Home, Files, Settings, News }

    class LauncherForm : Form
    {
        const int BaseWidth = Art.Width, BaseHeight = Art.Height;
        readonly string self;
        Settings settings;
        bool loading, closeAfterGame;
        readonly List<Choice> choices = new List<Choice>();
        readonly Sheet setup = new Sheet();
        readonly MenuItem play = new MenuItem(), files = new MenuItem(), options = new MenuItem(), updates = new MenuItem(), quit = new MenuItem();
        readonly Sheet settingsPage = new Sheet(), card = new Sheet();
        readonly Caption headline = new Caption(), more = new Caption();
        readonly Pad pad = new Pad();
        Page page = Page.Home;
        bool guided;
        readonly ProgressLine progress = new ProgressLine();
        readonly Caption status = new Caption();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        Job job;
        IsoState iso = IsoState.Missing;
        bool upToDate;
        List<Requirement> tools;
        bool checking, known;
        readonly Sheet news = new Sheet();
        Release release;
        bool updating, asking, canInstall, afterTools;
        string lastProgress = "";
        int checks;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        public LauncherForm(string self)
        {
            this.self = self;
            using (Graphics g = CreateGraphics()) Theme.Scale = Math.Max(1f, g.DpiX / 96f);
            settings = Settings.Load();
            Text = "Madden 25";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Theme.Px(BaseWidth), Theme.Px(BaseHeight));
            BackColor = Theme.Night;
            ForeColor = Theme.Text;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(self); } catch (Exception) { }
            Theme.Backdrop = Art.Draw(ClientSize.Width, ClientSize.Height);
            Build();
            MouseDown += Drag;
            Activated += delegate { if (job == null && !checking) Recheck(); };
            FormClosing += OnClosing;
            timer.Interval = 100;
            timer.Tick += OnTick;
            timer.Start();
            Recheck();
            CheckForUpdates(false);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ClassStyle |= 0x20000;    // Drop shadow
                p.Style |= 0x20000;         // Minimize from the taskbar
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e) { e.Graphics.DrawImage(Theme.Backdrop, ClientRectangle, ClientRectangle, GraphicsUnit.Pixel); }

        void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }

        Caption MakeCaption(string text, Font font, Color color, float x, float y, float width, float height)
        {
            Caption caption = new Caption();
            caption.Text = text;
            caption.Font = font;
            caption.ForeColor = color;
            caption.SetBounds(Theme.Px(x), Theme.Px(y), Theme.Px(width), Theme.Px(height));
            return caption;
        }

        // Adds a setting with its choices side by side.
        void AddChoices(string title, int y, string[] names, Action<int> chosen, int selected)
        {
            settingsPage.Controls.Add(OnSheet(title, 20, y, 130, 32, Theme.Text));
            Sheet group = new Sheet();
            group.AccessibleName = title;
            group.OnSheet = true;
            group.SetBounds(Theme.Px(152), Theme.Px(y), Theme.Px(names.Length * 98 - 6), Theme.Px(32));
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Choice choice = new Choice();
                choice.Text = names[i];
                choice.Font = Theme.Font(13, FontStyle.Bold);
                choice.SetBounds(Theme.Px(i * 98), 0, Theme.Px(92), Theme.Px(32));
                choice.Checked = i == selected;
                choice.CheckedChanged += delegate { if (choice.Checked && !loading) chosen(index); };
                group.Controls.Add(choice);
                choices.Add(choice);
            }
            settingsPage.Controls.Add(group);
        }

        Caption OnSheet(string text, int x, int y, int width, int height, Color color)
        {
            Caption caption = new Caption();
            caption.OnSheet = true;
            caption.Text = text;
            caption.Font = Theme.Font(14, FontStyle.Bold);
            caption.ForeColor = color;
            caption.SetBounds(Theme.Px(x), Theme.Px(y), Theme.Px(width), Theme.Px(height));
            return caption;
        }

        FlatButton AddButton(Control sheet, string text, int x, int y, int width, MethodInvoker click)
        {
            FlatButton button = new FlatButton();
            button.Text = text;
            button.Font = Theme.Font(13, FontStyle.Bold);
            button.Back = Color.FromArgb(176, 184, 198);
            button.BackHover = Theme.Text;
            button.SetBounds(Theme.Px(x), Theme.Px(y), Theme.Px(width), Theme.Px(34));
            button.Click += delegate { Guard(click); };
            sheet.Controls.Add(button);
            return button;
        }

        void AddMenu(MenuItem item, string text, int row, MethodInvoker click)
        {
            item.Text = text;
            item.SetBounds(Theme.Px(46), Theme.Px(208 + row * 54), Theme.Px(318), Theme.Px(48));
            item.Click += delegate { Guard(click); };
            Controls.Add(item);
        }

        static readonly string[] Displays = { "borderless", "exclusive", "window" };

        // Saved at once, because the F1 menu in the game changes the same file.
        void Chosen()
        {
            if (loading) return;
            Guard(settings.Save);
            ShowChoices();
            if (known) ShowState();
        }

        static readonly string[] OffOn = { "Off", "On" };
        static readonly string[] Channels = { "Normal", "Beta" };

        void ChooseChannel(int channel)
        {
            settings.Beta = channel == 1;
            // What was found can be a test version that is not wanted any more.
            release = null;
            updates.Text = "Check for updates";
            updates.Invalidate();
            Chosen();
            CheckForUpdates(false);
        }

        // Shows what the player chose in the F1 menu.
        void Reload()
        {
            settings = Settings.Load();
            ShowChoices();
        }

        void ShowChoices()
        {
            // Its own way of drawing in the engine, patches\README.md, 10.
            bool isNew = settings.Resolution == "1080p";
            more.Text = isNew ? "1080p is new and experimental. Expect bugs. If something looks wrong, pick 1440p."
                             : "Press F1 in the game for more: smooth edges, texture detail, controller, sound and Discord.";
            more.ForeColor = isNew ? Theme.Accent : Theme.Dim;
            string[] chosen =
            {
                Settings.Presets[settings.Preset], settings.Resolution, DisplayNames[Math.Max(0, Array.IndexOf(Displays, settings.Display))],
                settings.FrameRate, OffOn[settings.VSync ? 1 : 0], Channels[settings.Beta ? 1 : 0]
            };
            loading = true;
            try
            {
                foreach (Choice choice in choices)
                    if (Array.IndexOf(chosen, choice.Text) >= 0) choice.Checked = true;
            }
            finally { loading = false; }
        }

        static readonly string[] DisplayNames = { "Borderless", "Fullscreen", "Window" };

        void Build()
        {
            AddMenu(play, "Play", 0, OnPlay);
            AddMenu(files, "Game files", 1, delegate { Toggle(Page.Files); });
            AddMenu(options, "Settings", 2, delegate { Toggle(Page.Settings); });
            AddMenu(updates, "Check for updates", 3, delegate { CheckForUpdates(true); });
            AddMenu(quit, "Quit", 4, Close);
            Controls.Add(MakeCorner("\u2013", BaseWidth - 80, "Minimize", delegate { WindowState = FormWindowState.Minimized; }));
            Controls.Add(MakeCorner("\u00D7", BaseWidth - 44, "Close", delegate { Close(); }));

            foreach (Sheet sheet in new Sheet[] { setup, settingsPage, news })
            {
                sheet.Dark = true;
                sheet.Visible = false;
                sheet.SetBounds(Theme.Px(430), Theme.Px(178), Theme.Px(562), Theme.Px(344));
                Controls.Add(sheet);
            }
            settingsPage.Controls.Add(new SheetTitle("Settings"));
            AddChoices("Preset", 52, Settings.Presets, delegate(int i) { settings.Preset = i; if (i < 3) Chosen(); }, settings.Preset);
            AddChoices("Resolution", 86, Settings.Resolutions,
                       delegate(int i) { settings.Resolution = Settings.Resolutions[i]; Chosen(); }, Array.IndexOf(Settings.Resolutions, settings.Resolution));
            AddChoices("Display", 120, DisplayNames,
                       delegate(int i) { settings.Display = Displays[i]; Chosen(); }, Math.Max(0, Array.IndexOf(Displays, settings.Display)));
            AddChoices("Frame rate", 154, Settings.FrameRates,
                       delegate(int i) { settings.FrameRate = Settings.FrameRates[i]; Chosen(); }, Array.IndexOf(Settings.FrameRates, settings.FrameRate));
            Caption experimental = OnSheet("4K, 90 FPS and 120 FPS are experimental. Expect bugs.", 152, 187, 390, 20, Theme.Accent);
            experimental.Font = Theme.Font(12, FontStyle.Regular);
            settingsPage.Controls.Add(experimental);
            AddChoices("VSync", 207, OffOn, delegate(int i) { settings.VSync = i == 1; Chosen(); }, settings.VSync ? 1 : 0);
            Caption tearing = OnSheet("Off ignores your monitor's limit, but the picture can tear.", 356, 207, 196, 32, Theme.Dim);
            tearing.Font = Theme.Font(12, FontStyle.Regular);
            settingsPage.Controls.Add(tearing);
            AddChoices("Updates", 241, Channels, ChooseChannel, settings.Beta ? 1 : 0);
            Caption early = OnSheet("Beta gets test versions early.", 356, 241, 196, 32, Theme.Dim);
            early.Font = Theme.Font(12, FontStyle.Regular);
            settingsPage.Controls.Add(early);
            settingsPage.Controls.Add(OnSheet("Launcher", 20, 276, 130, 34, Theme.Text));
            AddButton(settingsPage, "Choose picture", 152, 276, 124, ChooseBackground);
            AddButton(settingsPage, "Use the stadium", 282, 276, 128, delegate
            {
                // Kept as a copy, so a picture never gets lost.
                if (File.Exists(Art.BackgroundFile)) { File.Copy(Art.BackgroundFile, Art.BackgroundFile + ".old", true); File.Delete(Art.BackgroundFile); }
                Redraw();
            });
            AddButton(settingsPage, "Make a shortcut", 416, 276, 126, delegate { Shortcut.Create(self); status.Text = "The shortcut is on your desktop."; });
            more.OnSheet = true;
            more.SetBounds(Theme.Px(20), Theme.Px(313), Theme.Px(522), Theme.Px(28));
            more.Font = Theme.Font(12, FontStyle.Regular);
            settingsPage.Controls.Add(more);
            ShowChoices();

            card.Dark = true;
            card.SetBounds(Theme.Px(672), Theme.Px(534), Theme.Px(320), Theme.Px(62));
            headline.OnSheet = status.OnSheet = true;
            headline.Font = Theme.Font(14, FontStyle.Bold);
            headline.ForeColor = Theme.Accent;
            headline.SetBounds(Theme.Px(14), Theme.Px(6), Theme.Px(292), Theme.Px(19));
            status.Font = Theme.Font(12, FontStyle.Regular);
            status.ForeColor = Theme.Text;
            status.SetBounds(Theme.Px(14), Theme.Px(25), Theme.Px(292), Theme.Px(33));
            card.Controls.Add(headline);
            card.Controls.Add(status);
            Controls.Add(card);

            Controls.Add(MakeCaption("Unofficial PC port  v" + Updater.CurrentText, Theme.Font(12, FontStyle.Regular), Theme.Dim, 48, 604, 300, 22));
            Caption hints = MakeCaption("\u25B2\u25BC  Move      Enter or A  Select      Esc or B  Back", Theme.Font(12, FontStyle.Regular), Theme.Dim, 592, 604, 400, 22);
            hints.Across = StringAlignment.Far;
            Controls.Add(hints);

            progress.SetBounds(0, Theme.Px(BaseHeight - 4), Theme.Px(BaseWidth), Theme.Px(4));
            Controls.Add(progress);

            System.Windows.Forms.Timer reader = new System.Windows.Forms.Timer();
            reader.Interval = 40;
            reader.Tick += delegate { if (Form.ActiveForm == this) foreach (Keys key in pad.Read()) Press(key); };
            reader.Start();
            Shown += delegate { play.Focus(); };
        }

        void Toggle(Page wanted) { page = page == wanted ? Page.Home : wanted; ShowState(); }

        protected override bool ProcessCmdKey(ref Message message, Keys key)
        {
            return key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right || key == Keys.Escape ? Press(key) : base.ProcessCmdKey(ref message, key);
        }

        // One key of the keyboard, or a button of the controller as a key.
        bool Press(Keys key)
        {
            Control at = ActiveControl;
            while (at is ContainerControl && ((ContainerControl)at).ActiveControl != null) at = ((ContainerControl)at).ActiveControl;
            if (key == Keys.Escape)
            {
                MenuItem back = page == Page.Files ? files : page == Page.Settings ? options : page == Page.News ? updates : null;
                if (back == null) return true;
                page = Page.Home;
                ShowState();
                back.Focus();
            }
            else if (key == Keys.Enter)
            {
                if (at is Button && at.Enabled) ((Button)at).PerformClick();
            }
            else if (!ScrollNews(at, key)) MoveFocus(at, key);
            return true;
        }

        // The first line in view
        int newsLine;

        // Up and down read on in the news, for a player without a mouse.
        bool ScrollNews(Control at, Keys key)
        {
            if (page != Page.News || at == null || at.Parent != news || key != Keys.Up && key != Keys.Down) return false;
            TextBox text = news.Controls[1] as TextBox;
            if (text == null) return false;
            int last = text.GetLineFromCharIndex(text.TextLength), rows = text.ClientSize.Height / text.Font.Height;
            newsLine = Math.Max(0, Math.Min(newsLine + (key == Keys.Up ? -3 : 3), last + 1 - rows));
            // From the end up, so the line becomes the first one in view.
            text.Select(text.TextLength, 0);
            text.ScrollToCaret();
            text.Select(Math.Max(0, text.GetFirstCharIndexFromLine(newsLine)), 0);
            text.ScrollToCaret();
            return true;
        }

        // Goes to the closest control in a direction.
        void MoveFocus(Control at, Keys key)
        {
            List<Control> all = new List<Control>();
            Collect(this, all);
            if (all.Count == 0) return;
            if (at == null || !all.Contains(at)) { all[0].Focus(); return; }
            Rectangle from = at.RectangleToScreen(at.ClientRectangle);
            bool sideways = key == Keys.Left || key == Keys.Right;
            int sign = key == Keys.Right || key == Keys.Down ? 1 : -1;
            Control best = null;
            float least = float.MaxValue;
            foreach (Control control in all)
            {
                Rectangle to = control.RectangleToScreen(control.ClientRectangle);
                // The menu is a column of its own: up and down stay on their side.
                if (!sideways && control is MenuItem != at is MenuItem) continue;
                float ahead = sign * (sideways ? to.Left - from.Left : to.Top - from.Top);
                float beside = Math.Abs(sideways ? to.Top - from.Top : to.Left - from.Left);
                if (control == at || ahead < Theme.Px(6)) continue;
                float cost = ahead + beside * (sideways ? 3 : .4f);
                if (cost < least) { least = cost; best = control; }
            }
            if (best is Choice && best.Parent != at.Parent)
                foreach (Control other in best.Parent.Controls) if (other is Choice && ((Choice)other).Checked) best = other;
            if (best != null) best.Focus();
        }

        static void Collect(Control parent, List<Control> all)
        {
            foreach (Control control in parent.Controls)
            {
                if (!control.Visible || !control.Enabled) continue;
                if (control is MenuItem || control is FlatButton || control is Choice) all.Add(control);
                else Collect(control, all);
            }
        }

        Caption MakeCorner(string text, int x, string name, EventHandler click)
        {
            Caption button = MakeCaption(text, Theme.Font(20, FontStyle.Bold), Theme.Text, x, 8, 32, 30);
            button.AccessibleName = name;
            button.Across = StringAlignment.Center;
            button.Cursor = Cursors.Hand;
            button.MouseEnter += delegate { button.ForeColor = Theme.Accent; };
            button.MouseLeave += delegate { button.ForeColor = Theme.Text; };
            button.Click += click;
            return button;
        }

        void ChooseBackground()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose a picture for the launcher";
                dialog.Filter = "Pictures (*.jpg, *.png, *.bmp)|*.jpg;*.jpeg;*.png;*.bmp";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                byte[] data = File.ReadAllBytes(dialog.FileName);
                using (Bitmap test = Art.Read(data))
                    if (test == null) { Problem("Windows cannot read that picture. Try a .jpg or .png file."); return; }
                File.WriteAllBytes(Art.BackgroundFile, data);
            }
            Redraw();
        }

        void Redraw()
        {
            Bitmap old = Theme.Backdrop;
            Theme.Backdrop = Art.Draw(ClientSize.Width, ClientSize.Height);
            old.Dispose();
            Invalidate(true);
        }

        void Problem(string text)
        {
            MessageBox.Show(this, text, "Madden 25", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void Guard(MethodInvoker action)
        {
            try { action(); }
            catch (Exception e) { Problem(e.Message); }
        }

        // Reads the disc image and looks for the build tools off the window's thread.
        void Recheck()
        {
            checking = true;
            int check = ++checks;
            string path = settings.Iso;
            ThreadPool.QueueUserWorkItem(delegate
            {
                IsoState foundIso = IsoCheck.Check(path);
                bool current = false;
                List<Requirement> found = null;
                bool winget = Toolchain.CanInstall;
                try
                {
                    current = Project.IsUpToDate();
                    if (!current) found = Toolchain.Check();
                }
                catch (Exception)
                {
                    found = Toolchain.Check();
                }
                try
                {
                    while (!IsHandleCreated) Thread.Sleep(20);
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (check != checks) return;  // A newer check is on its way.
                        checking = false;
                        known = true;
                        iso = foundIso;
                        upToDate = current;
                        tools = found;
                        canInstall = winget;
                        ShowState();
                        if (afterTools) { afterTools = false; TellWhatIsMissing(); }
                    });
                }
                catch (InvalidOperationException)
                {
                    // The window closed first.
                }
            });
            // A later check keeps what the window shows until it is done.
            if (!known) ShowState();
        }

        static bool IsUsable(IsoState state) { return state == IsoState.Good || state == IsoState.OtherVersion; }

        Requirement DescribeIso()
        {
            Requirement item = new Requirement();
            item.Name = "Your game ISO";
            item.Ok = IsUsable(iso);
            item.Detail = iso == IsoState.Good ? Path.GetFileName(settings.Iso)
                        : iso == IsoState.OtherVersion ? "A different version. It may not work."
                        : iso == IsoState.WrongGame ? "That ISO is a different game"
                        : iso == IsoState.NotXbox ? "That file is not an Xbox 360 disc image"
                        : "Madden NFL 25 for Xbox 360, from your disc";
            return item;
        }

        void ShowState()
        {
            bool busy = job != null || updating;
            bool installing = job != null && job.Kind == JobKind.Tools;
            List<string> missing = new List<string>();
            if (tools != null) foreach (Requirement tool in tools) if (!tool.Ok) missing.Add(tool.Id);
            bool ready = IsUsable(iso) && missing.Count == 0;
            bool first = !File.Exists(Project.GameExe);
            // Shows a new player what to do.
            if (known && !ready && !guided) { guided = true; if (page == Page.Home) page = Page.Files; }

            if (page == Page.Files || installing) FillSetup();
            setup.Visible = page == Page.Files;
            settingsPage.Visible = page == Page.Settings;
            news.Visible = page == Page.News;
            files.Open = page == Page.Files;
            options.Open = page == Page.Settings;
            updates.Open = page == Page.News;
            foreach (MenuItem item in new MenuItem[] { files, options, updates }) item.Invalidate();
            foreach (Choice choice in choices) choice.Enabled = !busy;
            progress.Visible = updating || job != null && job.Kind != JobKind.Game;
            bool hadFocus = play.Focused;
            play.Enabled = !busy;
            updates.Enabled = !busy;
            if (hadFocus && !play.Enabled) files.Focus();
            if (updating) { Say("Updating", "UPDATING", "Downloading version " + release.Version + "..."); return; }
            if (installing) { Say("Installing the tools", "INSTALLING", job.Progress); return; }
            if (busy) { Say(job.Kind == JobKind.Update ? "Building the game" : "Have fun", job.Kind == JobKind.Update ? "BUILDING" : "PLAYING", job.Kind == JobKind.Update ? job.Progress : "The game is running."); return; }
            if (!known) { Say("One moment", "PLAY", "Checking your files..."); return; }
            if (!IsUsable(iso)) { Say("Needs your game", "CHOOSE ISO", "Choose the ISO of your own copy of Madden NFL 25."); return; }
            if (missing.Count > 0)
            {
                if (canInstall) Say("Needs " + missing.Count + (missing.Count == 1 ? " tool" : " tools"), "INSTALL TOOLS", "Uses Windows' own installer. By pressing it you accept the licenses of the tools.");
                else Say("Needs tools", "GET TOOLS", "Use the Get buttons, then come back here.");
                return;
            }
            if (!upToDate)
            {
                if (first) Say("Ready to build", "BUILD AND PLAY", "About 10 minutes on a fast PC, longer on others. Only once.");
                else Say("An update is ready", "UPDATE AND PLAY", "Takes a few minutes, then the game starts.");
                return;
            }
            if (settings.Resolution == "1080p" && settings.Display == "borderless" && Screen.FromControl(this).Bounds.Height > 1080)
                Say("Ready to play", "PLAY", "Borderless uses your monitor's size. Pick Fullscreen or Window for 1080p.");
            else Say("Ready to play", "PLAY", iso == IsoState.OtherVersion ? "This is a different version of the game." : settings.Resolution + ", " + settings.FrameRate + " FPS, " + DisplayNames[Math.Max(0, Array.IndexOf(Displays, settings.Display))].ToLowerInvariant());
        }

        void Say(string head, string button, string text)
        {
            headline.Text = head;
            play.Text = button;
            play.Invalidate();
            status.Text = text;
        }

        void FillSetup()
        {
            bool hadFocus = setup.ContainsFocus;
            while (setup.Controls.Count > 0) setup.Controls[0].Dispose();
            setup.Controls.Add(new SheetTitle("Game files"));
            List<Control> rows = new List<Control>();
            rows.Add(new RequirementRow(DescribeIso(), "Choose", delegate { Guard(ChooseIso); }));
            if (tools != null)
                foreach (Requirement tool in tools)
                {
                    string url = tool.Url;
                    rows.Add(new RequirementRow(tool, "Get", delegate { Guard(delegate { if (job == null) Process.Start(url); }); }));
                }
            else if (known)
            {
                Requirement game = new Requirement();
                game.Name = "The game";
                game.Ok = true;
                game.Detail = "Built and up to date";
                rows.Add(new RequirementRow(game, "", null));
            }
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Location = new Point(Theme.Px(20), Theme.Px(56 + i * 58));
                setup.Controls.Add(rows[i]);
            }
            AddButton(setup, "Change ISO", 20, 296, 110, ChooseIso);
            AddButton(setup, "Open logs", 138, 296, 104, delegate
            {
                Directory.CreateDirectory(Project.Reports);
                Process.Start("explorer.exe", "\"" + Project.Reports + "\"");
            });
            AddButton(setup, "Report a problem", 250, 296, 136, MakeReport);
            if (hadFocus && page == Page.Files) files.Focus();
        }

        bool reporting;

        void MakeReport()
        {
            if (reporting) return;
            reporting = true;
            status.Text = "Making the report...";
            string more = "Monitor: " + Screen.FromControl(this).Bounds.Width + "x" + Screen.FromControl(this).Bounds.Height + "\r\n" +
                          "Disc image: " + iso + "\r\nGame built: " + (upToDate ? "yes, up to date" : File.Exists(Project.GameExe) ? "yes, an older one" : "no") + "\r\n";
            // The F1 menu can have changed the file while the game runs.
            Settings now = Settings.Load();
            InBackground(delegate { return Report.Make(now, more); }, delegate(object path, Exception error)
            {
                reporting = false;
                ShowState();
                if (error != null) { Problem("The report could not be made.\n\n" + error.Message); return; }
                Guard(delegate { Process.Start("explorer.exe", "/select,\"" + path + "\""); });
                if (MessageBox.Show(this, "The report is ready:\n" + Path.GetFileName((string)path) + "\n\nIt has logs, your settings and your PC's hardware. " +
                                    "It has no game files or saves, and nothing was sent.\n\nOpen GitHub now? Say what happened and drag the zip into the text. " +
                                    "Everyone can read it there.", "Madden 25", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Guard(delegate { Process.Start(Report.IssuePage); });
            });
        }

        void ChooseIso()
        {
            if (job != null) return;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose your Madden NFL 25 ISO";
                dialog.Filter = "Disc images (*.iso)|*.iso|All files (*.*)|*.*";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                IsoState state = IsoCheck.Check(dialog.FileName);
                if (state == IsoState.WrongGame) { Problem("That ISO is a different game. This needs Madden NFL 25 for Xbox 360."); return; }
                if (!IsUsable(state)) { Problem("That file is not an Xbox 360 disc image."); return; }
                if (state == IsoState.OtherVersion)
                    Problem("This is a different version of Madden NFL 25 than the one this project was made for. It may crash or not build.");
                settings.Iso = dialog.FileName;
                settings.Save();
            }
            Recheck();
        }

        // Asks GitHub. Without a click it says nothing when there is no news or no connection.
        void CheckForUpdates(bool clicked)
        {
            if (release != null) { if (clicked) Toggle(Page.News); return; }
            if (asking || job != null) return;
            asking = true;
            if (clicked) status.Text = "Checking for updates...";
            bool beta = settings.Beta;
            InBackground(delegate { return Updater.Find(beta); }, delegate(object found, Exception error)
            {
                asking = false;
                if (beta != settings.Beta) { CheckForUpdates(clicked); return; }
                release = (Release)found;
                if (release != null)
                {
                    updates.Text = "New version";
                    FillNews("New version", release.Notes, true);
                    if (page == Page.Home || clicked) page = Page.News;
                    ShowState();
                    if (page == Page.News && Form.ActiveForm == this) news.Controls[2].Focus();
                }
                else if (clicked && job == null)
                {
                    ShowInstalledNews();
                    status.Text = error == null ? "You have the newest version, " + Updater.CurrentText + "." : "Could not check for updates. Try again later.";
                }
                else if (page == Page.Home && job == null && settings.Seen != Updater.CurrentText)
                {
                    // Once after an update.
                    ShowInstalledNews();
                    settings.Seen = Updater.CurrentText;
                    Guard(settings.Save);
                }
            });
        }

        void InstallUpdate()
        {
            if (job != null || updating) return;
            if (Project.IsGameRunning()) { Problem("Close the game first, then update."); return; }
            updating = true;
            ShowState();
            InBackground(delegate { Updater.Install(release); return null; }, delegate(object nothing, Exception error)
            {
                updating = false;
                if (error == null) { Program.Rebuild(); Close(); return; }
                ShowState();
                Problem("The update did not work, so nothing was changed.\n\n" + error.Message);
            });
        }

        // Runs work off the window's thread, then done on it.
        void InBackground(Func<object> work, Action<object, Exception> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                object result = null;
                Exception problem = null;
                try { result = work(); }
                catch (Exception e) { problem = e; }
                try
                {
                    while (!IsHandleCreated) Thread.Sleep(20);
                    BeginInvoke((MethodInvoker)delegate { done(result, problem); });
                }
                catch (InvalidOperationException)
                {
                    // The window closed first.
                }
            });
        }

        void ShowInstalledNews()
        {
            string notes = Updater.InstalledNotes();
            if (notes == "") return;
            FillNews("What's new", notes, false);
            page = Page.News;
            ShowState();
            if (Form.ActiveForm == this) news.Controls[2].Focus();
        }

        void FillNews(string title, string text, bool canUpdate)
        {
            while (news.Controls.Count > 0) news.Controls[0].Dispose();
            newsLine = 0;
            news.Controls.Add(new SheetTitle(title));
            TextBox notes = new TextBox();
            notes.Multiline = notes.ReadOnly = true;
            notes.ScrollBars = ScrollBars.Vertical;
            notes.BorderStyle = BorderStyle.None;
            notes.BackColor = Color.FromArgb(10, 13, 20);
            notes.ForeColor = Theme.Dim;
            notes.Font = Theme.Font(13, FontStyle.Regular);
            notes.Text = text == "" ? "No description." : text;
            notes.AccessibleName = "What is new";
            notes.TabStop = false;
            notes.SetBounds(Theme.Px(20), Theme.Px(56), Theme.Px(526), Theme.Px(226));
            news.Controls.Add(notes);
            if (!canUpdate) { AddButton(news, "OK", 20, 296, 80, delegate { Press(Keys.Escape); }); return; }
            FlatButton install = AddButton(news, "Update to " + release.Version, 20, 296, 190, InstallUpdate);
            install.Back = Theme.Accent;
            install.BackHover = Theme.AccentHover;
            AddButton(news, "Later", 218, 296, 80, delegate { Press(Keys.Escape); });
        }

        void OnPlay()
        {
            if (job != null || updating || !known) return;
            if (!IsUsable(iso)) { ChooseIso(); return; }
            if (tools != null && tools.Exists(delegate(Requirement tool) { return !tool.Ok; }))
            {
                page = Page.Files;
                if (canInstall) InstallTools(); else ShowState();
                return;
            }
            if (Project.IsGameRunning()) { Problem("The game is already running."); return; }
            settings.Save();
            if (upToDate) StartGame(); else job = Job.StartUpdate();
            ShowState();
        }

        void InstallTools()
        {
            List<string> ids = new List<string>();
            foreach (Requirement tool in tools) if (!tool.Ok) ids.Add(tool.Id);
            try { job = Job.StartTools(ids); }
            catch (System.ComponentModel.Win32Exception)
            {
                Problem("Windows did not get permission, so nothing was installed. Press the button again and choose Yes, or use the Get buttons.");
                return;
            }
            ShowState();
        }

        void TellWhatIsMissing()
        {
            if (tools == null) return;
            List<string> names = new List<string>();
            foreach (Requirement tool in tools) if (!tool.Ok) names.Add(tool.Name);
            if (names.Count > 0)
                Problem("Still missing: " + string.Join(", ", names.ToArray()) + ".\n\nRestart your PC and open the launcher again. " +
                        "If it is still missing then, use its Get button. The log is install-tools.log in the reports folder.");
        }

        void StartGame()
        {
            job = Job.StartGame(settings);
            status.Text = "Starting the game...";
            page = Page.Home;
            // Out of the way, so the game's window gets the focus.
            WindowState = FormWindowState.Minimized;
        }

        void OnTick(object sender, EventArgs e)
        {
            if (updating) progress.Invalidate();
            if (job == null) return;
            try
            {
                if (job.HasExited) { Finish(); return; }
                TimeSpan time = DateTime.Now - job.Started;
                if (job.Kind != JobKind.Game)
                {
                    // One tool is done, so its line in the list can change.
                    if (job.Kind == JobKind.Tools && job.Progress != lastProgress && !checking) { lastProgress = job.Progress; Recheck(); }
                    status.Text = string.Format("{0} {1}:{2:00}", job.Progress, (int)time.TotalMinutes, time.Seconds);
                    progress.Invalidate();
                }
                else if (time.TotalSeconds > 5) status.Text = "The game is running.";
            }
            catch (Exception error)
            {
                job = null;
                ShowState();
                Recheck();
                Problem(error.Message);
            }
        }

        void Finish()
        {
            Job done = job;
            job = null;
            if (done.Kind == JobKind.Tools)
            {
                afterTools = true;
                Recheck();
                ShowState();
                return;
            }
            if (done.Kind == JobKind.Update)
            {
                if (done.ExitCode == 0)
                {
                    upToDate = true;
                    tools = null;
                    StartGame();
                    ShowState();
                    return;
                }
                ShowState();
                Recheck();
                Problem("The build failed. The logs are in the reports folder.\n\n" + done.Errors);
                return;
            }
            Reload();
            if (done.WantsRestart)
            {
                StartGame();
                ShowState();
                return;
            }
            if (!Visible) Show();
            WindowState = FormWindowState.Normal;
            Activate();
            ShowState();
            play.Focus();
            Recheck();
            if (done.ExitCode != 0) { Problem("The game could not start.\n\n" + done.Errors); return; }
            string crash = done.FindCrash();
            if (closeAfterGame && crash == null) { Close(); return; }
            closeAfterGame = false;
            if (crash != null) Problem("The game closed unexpectedly. The log is in reports\\" + crash + ".");
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (job != null && job.Kind != JobKind.Game && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Problem(job.Kind == JobKind.Tools ? "The tools are still installing. You can close this window when they are done."
                                                  : "The game is still building. You can close this window when it is done.");
                return;
            }
            if (updating && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; return; }
            // Waits out of sight while the game runs, so "Restart now" in the F1 menu can start it again.
            if (job != null && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                closeAfterGame = true;
                Hide();
            }
        }
    }
}
