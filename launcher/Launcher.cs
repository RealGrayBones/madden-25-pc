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
[assembly: AssemblyVersion("0.1.1.0")]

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
            if (!Directory.Exists(Project.At("launcher")) || !File.Exists(Project.At("Setup.cmd"))) return false;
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
        public bool Dark;
        public Sheet() { SetStyle(Theme.Painted, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            if (Dark) Theme.Fill(e.Graphics, ClientRectangle, Color.FromArgb(226, 10, 13, 20), 10);
        }
    }

    class Caption : Control
    {
        public StringAlignment Across = StringAlignment.Near;
        public Caption() { SetStyle(Theme.Painted, true); SetStyle(ControlStyles.Selectable, false); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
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
            Color color = !Enabled ? Color.FromArgb(120, 128, 142) : Checked || hover ? Theme.Text : Theme.Dim;
            Theme.Write(e.Graphics, Text, Font, color, new RectangleF(0, 0, Width + 4, Height - Theme.Px(6)), StringAlignment.Near, StringAlignment.Center);
            if (!Checked && !Focused) return;
            using (SolidBrush brush = new SolidBrush(!Checked || !Enabled ? Color.FromArgb(120, 128, 142) : Theme.Accent))
                e.Graphics.FillRectangle(brush, 0, Height - Theme.Px(3), Width, Theme.Px(3));
        }
    }

    class FlatButton : Button
    {
        bool hover;
        public Color Back = Theme.Accent, BackHover = Theme.AccentHover;
        public float Big;  // The height of display letters, or 0 for normal text.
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
            Color back = !Enabled ? Theme.Field : hover ? BackHover : Back;
            Theme.Fill(e.Graphics, ClientRectangle, back, 6);
            if (Focused && Enabled) Theme.Outline(e.Graphics, ClientRectangle, Color.White, 5);
            Color ink = Enabled ? Theme.Ink : Theme.Dim;
            if (Big > 0)
                Lettering.Draw(e.Graphics, Text, Theme.Px(Big), ink,
                               new RectangleF(Theme.Px(16), 0, Width - Theme.Px(32), Height), StringAlignment.Center);
            else Theme.Write(e.Graphics, Text, Font, ink, ClientRectangle, StringAlignment.Center, StringAlignment.Center);
        }
    }

    class TextLink : Button
    {
        bool hover;
        public TextLink()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            bool lit = hover || Focused;
            Theme.Write(e.Graphics, Text, Font, lit ? Theme.Text : Theme.Dim, new RectangleF(0, 0, Width + 4, Height), StringAlignment.Near, StringAlignment.Center);
            if (lit) using (Pen pen = new Pen(Theme.Text)) e.Graphics.DrawLine(pen, 0, Height - 2, Width, Height - 2);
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
            Size = new Size(Theme.Px(332), Theme.Px(56));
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
            using (SolidBrush sheet = new SolidBrush(Color.FromArgb(226, 10, 13, 20))) g.FillRectangle(sheet, ClientRectangle);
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
            SetBounds(Theme.Px(16), Theme.Px(12), Theme.Px(332), Theme.Px(44));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Behind(this, e.Graphics);
            using (SolidBrush sheet = new SolidBrush(Color.FromArgb(226, 10, 13, 20))) e.Graphics.FillRectangle(sheet, ClientRectangle);
Lettering.Draw(e.Graphics, Text, Theme.Px(20), Theme.Text, ClientRectangle, StringAlignment.Near);
        }
    }

    class LauncherForm : Form
    {
        const int BaseWidth = 960, BaseHeight = 540;
        readonly string self;
        Settings settings;
        bool loading, closeAfterGame;
        readonly List<Choice> choices = new List<Choice>();
        readonly Sheet setup = new Sheet();
        readonly FlatButton play = new FlatButton();
        readonly ProgressLine progress = new ProgressLine();
        readonly Caption status = new Caption();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        Job job;
        IsoState iso = IsoState.Missing;
        bool upToDate;
        List<Requirement> tools;
        bool checking, known;
        readonly Sheet news = new Sheet();
        TextLink updates;
        Release release;
        bool showNews, updating, asking;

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

        // Adds a link and returns where the next one starts.
        int AddLink(string text, int x, MethodInvoker click)
        {
            TextLink link = new TextLink();
            link.Text = text;
            link.Font = Theme.Font(12, FontStyle.Regular);
            link.SetBounds(x, Theme.Px(494), Theme.Measure(text, link.Font), Theme.Px(24));
            link.Click += delegate { Guard(click); };
            Controls.Add(link);
            return link.Right + Theme.Px(24);
        }

        // Adds a row of choices and returns its right edge.
        int AddChoices(string title, int x, string[] names, Action<int> chosen, int selected)
        {
            Sheet group = new Sheet();
            group.AccessibleName = title;
            Font font = Theme.Font(15, FontStyle.Bold);
            int at = 0;
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Choice choice = new Choice();
                choice.Text = names[i];
                choice.Font = font;
                choice.SetBounds(at, Theme.Px(22), Theme.Measure(names[i], font), Theme.Px(32));
                choice.Checked = i == selected;
                choice.CheckedChanged += delegate { if (choice.Checked) chosen(index); };
                group.Controls.Add(choice);
                choices.Add(choice);
                at = choice.Right + Theme.Px(20);
            }
            group.Controls.Add(MakeCaption(title, Theme.Font(12, FontStyle.Regular), Theme.Dim, 0, 0, 120, 20));
            group.SetBounds(x, Theme.Px(420), at, Theme.Px(56));
            Controls.Add(group);
            return group.Right;
        }

        static readonly string[] Displays = { "borderless", "exclusive", "window" };

        // Saved at once, because the F1 menu in the game changes the same file.
        void Chosen()
        {
            if (loading) return;
            Guard(settings.Save);
            if (known) ShowState();
        }

        // Shows what the player chose in the F1 menu.
        void Reload()
        {
            settings = Settings.Load();
            loading = true;
            try
            {
                foreach (Choice choice in choices)
                    if (choice.Text == settings.Resolution || choice.Text == DisplayNames[Math.Max(0, Array.IndexOf(Displays, settings.Display))])
                        choice.Checked = true;
            }
            finally { loading = false; }
        }

        static readonly string[] DisplayNames = { "Borderless", "Fullscreen", "Window" };

        void Build()
        {
            Controls.Add(MakeCorner("\u2013", 880, "Minimize", delegate { WindowState = FormWindowState.Minimized; }));
            Controls.Add(MakeCorner("\u00D7", 916, "Close", delegate { Close(); }));

            int next = AddChoices("Resolution", Theme.Px(42), Settings.Resolutions,
                                  delegate(int i) { settings.Resolution = Settings.Resolutions[i]; Chosen(); },
                                  Array.IndexOf(Settings.Resolutions, settings.Resolution));
            AddChoices("Display", next + Theme.Px(32), DisplayNames,
                       delegate(int i) { settings.Display = Displays[i]; Chosen(); }, Math.Max(0, Array.IndexOf(Displays, settings.Display)));

            setup.Dark = true;
            setup.SetBounds(Theme.Px(556), Theme.Px(52), Theme.Px(364), Theme.Px(320));
            setup.Visible = false;
            Controls.Add(setup);

            play.Big = 32;
            play.SetBounds(Theme.Px(684), Theme.Px(400), Theme.Px(236), Theme.Px(76));
            play.Click += delegate { Guard(OnPlay); };
            Controls.Add(play);
            AcceptButton = play;

            progress.SetBounds(0, Theme.Px(BaseHeight - 4), Theme.Px(BaseWidth), Theme.Px(4));
            Controls.Add(progress);

            int x = AddLink("Desktop shortcut", Theme.Px(42), delegate
            {
                Shortcut.Create(self);
                status.Text = "The shortcut is on your desktop.";
            });
            x = AddLink("Change ISO", x, ChooseIso);
            x = AddLink("Background", x, ChooseBackground);
            x = AddLink("Logs", x, delegate
            {
                Directory.CreateDirectory(Project.Reports);
                Process.Start("explorer.exe", "\"" + Project.Reports + "\"");
            });

            x = AddLink("Check for updates", x, delegate { CheckForUpdates(true); });
            updates = (TextLink)Controls[Controls.Count - 1];

            news.Dark = true;
            news.SetBounds(setup.Left, setup.Top, setup.Width, setup.Height);
            news.Visible = false;
            Controls.Add(news);

            status.Font = Theme.Font(12, FontStyle.Regular);
            status.ForeColor = Theme.Dim;
            status.Across = StringAlignment.Far;
            status.SetBounds(x, Theme.Px(482), Theme.Px(920) - x, Theme.Px(46));
            Controls.Add(status);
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
            string path = settings.Iso;
            ThreadPool.QueueUserWorkItem(delegate
            {
                IsoState foundIso = IsoCheck.Check(path);
                bool current = false;
                List<Requirement> found = null;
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
                        checking = false;
                        known = true;
                        iso = foundIso;
                        upToDate = current;
                        tools = found;
                        ShowState();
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
            bool ready = IsUsable(iso);
            if (tools != null) foreach (Requirement tool in tools) ready = ready && tool.Ok;
            bool first = !File.Exists(Project.GameExe);
            news.Visible = !busy && showNews;
            bool showSetup = !busy && known && !ready && !showNews;

            if (showSetup) FillSetup();
            setup.Visible = showSetup;
            foreach (Choice choice in choices) choice.Enabled = !busy;
            progress.Visible = updating || job != null && job.Kind == JobKind.Update;
            play.Enabled = !busy && known && ready;
            updates.Enabled = !busy;
            if (updating)
            {
                play.Text = "UPDATING";
                status.Text = "Downloading version " + release.Version + "...";
                return;
            }
            if (busy)
            {
                play.Text = job.Kind == JobKind.Update ? "BUILDING" : "PLAYING";
                return;
            }
            if (!known)
            {
                play.Text = "PLAY";
                status.Text = "Checking...";
            }
            else if (!ready)
            {
                play.Text = "PLAY";
                status.Text = "Fix the items above, then come back here.";
            }
            else if (!upToDate)
            {
                play.Text = first ? "BUILD AND PLAY" : "UPDATE AND PLAY";
                status.Text = first ? "The first build makes the game from your ISO. It takes 10 minutes on a fast PC, longer on others."
                                    : "An update is ready. It takes a few minutes, then the game starts.";
            }
            else
            {
                play.Text = "PLAY";
                if (settings.Resolution == "1080p" && settings.Display == "borderless" && Screen.FromControl(this).Bounds.Height > 1080)
                    status.Text = "Borderless uses your monitor's size. Pick Fullscreen or Window for 1080p.";
                else status.Text = iso == IsoState.OtherVersion ? "Ready, but this is a different version of the game." : "Ready to play.";
            }
        }

        void FillSetup()
        {
            while (setup.Controls.Count > 0) setup.Controls[0].Dispose();
            setup.Controls.Add(new SheetTitle("Before you play"));
            List<Control> rows = new List<Control>();
            rows.Add(new RequirementRow(DescribeIso(), "Choose", delegate { Guard(ChooseIso); }));
            if (tools != null)
                foreach (Requirement tool in tools)
                {
                    string url = tool.Url;
                    rows.Add(new RequirementRow(tool, "Get", delegate { Guard(delegate { Process.Start(url); }); }));
                }
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Location = new Point(Theme.Px(16), Theme.Px(66 + i * 62));
                setup.Controls.Add(rows[i]);
            }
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
            if (release != null) { showNews = true; ShowState(); return; }
            if (asking || job != null) return;
            asking = true;
            if (clicked) status.Text = "Checking for updates...";
            InBackground(delegate { return Updater.Find(); }, delegate(object found, Exception error)
            {
                asking = false;
                release = (Release)found;
                if (release != null)
                {
                    updates.Text = "Update to " + release.Version;
                    FillNews();
                    showNews = true;
                    if (job == null) ShowState();
                }
                else if (clicked && job == null)
                    status.Text = error == null ? "You have the newest version, " + Updater.Current + "." : "Could not check for updates. Try again later.";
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

        void FillNews()
        {
            while (news.Controls.Count > 0) news.Controls[0].Dispose();
            news.Controls.Add(new SheetTitle("New version"));
            TextBox notes = new TextBox();
            notes.Multiline = notes.ReadOnly = true;
            notes.ScrollBars = ScrollBars.Vertical;
            notes.BorderStyle = BorderStyle.None;
            notes.BackColor = Color.FromArgb(10, 13, 20);
            notes.ForeColor = Theme.Dim;
            notes.Font = Theme.Font(13, FontStyle.Regular);
            notes.Text = release.Notes == "" ? "No description." : release.Notes;
            notes.AccessibleName = "What is new";
            notes.TabStop = false;
            notes.SetBounds(Theme.Px(16), Theme.Px(60), Theme.Px(336), Theme.Px(196));
            news.Controls.Add(notes);
            FlatButton install = new FlatButton(), later = new FlatButton();
            install.Text = "Update now";
            install.Font = later.Font = Theme.Font(13, FontStyle.Bold);
            install.SetBounds(Theme.Px(16), Theme.Px(272), Theme.Px(116), Theme.Px(34));
            install.Click += delegate { Guard(InstallUpdate); };
            later.Text = "Later";
            later.Back = Color.FromArgb(176, 184, 198);
            later.BackHover = Theme.Text;
            later.SetBounds(Theme.Px(142), Theme.Px(272), Theme.Px(76), Theme.Px(34));
            later.Click += delegate { showNews = false; ShowState(); };
            news.Controls.Add(install);
            news.Controls.Add(later);
        }

        void OnPlay()
        {
            if (job != null || updating || !known) return;
            if (Project.IsGameRunning()) { Problem("The game is already running."); return; }
            settings.Save();
            if (upToDate) StartGame(); else job = Job.StartUpdate();
            ShowState();
        }

        void StartGame()
        {
            job = Job.StartGame(settings);
            status.Text = "Starting the game...";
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
                if (job.Kind == JobKind.Update)
                {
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
            Recheck();
            if (done.ExitCode != 0) { Problem("The game could not start.\n\n" + done.Errors); return; }
            string crash = done.FindCrash();
            if (closeAfterGame && crash == null) { Close(); return; }
            closeAfterGame = false;
            if (crash != null) Problem("The game closed unexpectedly. The log is in reports\\" + crash + ".");
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (job != null && job.Kind == JobKind.Update && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Problem("The game is still building. You can close this window when it is done.");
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

    // The picture behind everything: the player's own, or a play drawn in chalk.
    static class Art
    {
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
                if (picture != null)
                {
                    // Fills the window and keeps the proportions. What is too tall loses more at the bottom.
                    float scale = Math.Max(width / (float)picture.Width, height / (float)picture.Height);
                    float w = picture.Width * scale, h = picture.Height * scale;
                    g.DrawImage(picture, new RectangleF((width - w) / 2, (height - h) * .35f, w, h));
                    picture.Dispose();
                }
                else Chalkboard(g, width, height);
                Shade(g, new RectangleF(0, 0, width, height * .22f), 110, 0);
                Shade(g, new RectangleF(0, height * .38f, width, height * .42f), 0, 232);
                using (SolidBrush solid = new SolidBrush(Color.FromArgb(232, Theme.Night))) g.FillRectangle(solid, 0, height * .8f, width, height * .2f + 1);
                float s = Theme.Scale;
                RectangleF area = new RectangleF(40 * s, 308 * s, 640 * s, 82 * s), shadow = area;
                shadow.Offset(0, 3 * s);
                Lettering.Draw(g, "MADDEN 25", 80 * s, Color.FromArgb(110, 0, 0, 0), shadow, StringAlignment.Near);
                Lettering.Draw(g, "MADDEN 25", 80 * s, Color.White, area, StringAlignment.Near);
            }
            return result;
        }

        static void Shade(Graphics g, RectangleF area, int from, int to)
        {
            RectangleF brushArea = new RectangleF(area.X, area.Y - 1, area.Width, area.Height + 2);
            using (LinearGradientBrush brush = new LinearGradientBrush(brushArea, Color.FromArgb(from, Theme.Night), Color.FromArgb(to, Theme.Night), 90f))
                g.FillRectangle(brush, area);
        }

        static readonly Color Chalk = Color.FromArgb(235, 243, 241, 228);
        static readonly Color ChalkYellow = Color.FromArgb(245, 255, 216, 77);

        static void Chalkboard(Graphics g, int width, int height)
        {
            using (SolidBrush board = new SolidBrush(Color.FromArgb(15, 44, 37))) g.FillRectangle(board, 0, 0, width, height);
            using (GraphicsPath glow = new GraphicsPath())
            {
                glow.AddEllipse(width * .15f, -height * .5f, width * 1.0f, height * 1.5f);
                using (PathGradientBrush brush = new PathGradientBrush(glow))
                {
                    brush.CenterColor = Color.FromArgb(37, 92, 72);
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, 15, 44, 37) };
                    g.FillPath(brush, glow);
                }
            }
            GraphicsState state = g.Save();
            g.ScaleTransform(Theme.Scale, Theme.Scale);
            Random random = new Random(25);
            Color faint = Color.FromArgb(34, 243, 241, 228);
            foreach (float y in new float[] { 60, 130, 270, 340 }) Stroke(g, random, faint, 40, y, 920, y);
            for (float x = 330; x < 910; x += 17) Stroke(g, random, Color.FromArgb(120, Chalk), x, 200, x + 6, 200);
            foreach (float x in new float[] { 510, 560, 660, 710, 380, 868 }) Ring(g, random, x, 228);
            Ring(g, random, 778, 250);
            Ring(g, random, 610, 278);
            Ring(g, random, 610, 326);
            Stroke(g, random, Chalk, 597, 215, 623, 215); Stroke(g, random, Chalk, 623, 215, 623, 241);
            Stroke(g, random, Chalk, 623, 241, 597, 241); Stroke(g, random, Chalk, 597, 241, 597, 215);
            foreach (PointF p in new PointF[] { new PointF(520, 172), new PointF(582, 172), new PointF(642, 172), new PointF(704, 172), new PointF(552, 118),
                                                new PointF(668, 118), new PointF(380, 146), new PointF(868, 140), new PointF(700, 58) })
            {
                Stroke(g, random, Color.FromArgb(190, Chalk), p.X - 9, p.Y - 9, p.X + 9, p.Y + 9);
                Stroke(g, random, Color.FromArgb(190, Chalk), p.X + 9, p.Y - 9, p.X - 9, p.Y + 9);
            }
            Route(g, random, new PointF[] { new PointF(380, 210), new PointF(380, 34) });
            Route(g, random, new PointF[] { new PointF(868, 210), new PointF(868, 96), new PointF(862, 76), new PointF(846, 64), new PointF(770, 40) });
            Route(g, random, new PointF[] { new PointF(778, 232), new PointF(778, 160), new PointF(772, 148), new PointF(758, 144), new PointF(616, 144) });
            g.Restore(state);
        }

        // Three thin uneven lines look like one line of chalk.
        static void Stroke(Graphics g, Random random, Color color, float x1, float y1, float x2, float y2)
        {
            float length = (float)Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            int steps = Math.Max(2, (int)(length / 3));
            for (int pass = 0; pass < 3; pass++)
            {
                PointF[] points = new PointF[steps + 1];
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps;
                    points[i] = new PointF(x1 + (x2 - x1) * t + (float)random.NextDouble() * 1.9f - .95f, y1 + (y2 - y1) * t + (float)random.NextDouble() * 1.9f - .95f);
                }
                using (Pen pen = new Pen(Color.FromArgb(color.A * 3 / 4, color), 1.7f)) g.DrawLines(pen, points);
            }
        }

        static void Ring(Graphics g, Random random, float x, float y)
        {
            for (int pass = 0; pass < 3; pass++)
            {
                PointF[] points = new PointF[28];
                for (int i = 0; i < points.Length; i++)
                {
                    double angle = i * 2 * Math.PI / points.Length, radius = 13 + random.NextDouble() * 1.9 - .95;
                    points[i] = new PointF(x + (float)(Math.Cos(angle) * radius), y + (float)(Math.Sin(angle) * radius));
                }
                using (Pen pen = new Pen(Color.FromArgb(180, Chalk), 1.7f)) g.DrawPolygon(pen, points);
            }
        }

        static void Route(Graphics g, Random random, PointF[] points)
        {
            for (int i = 1; i < points.Length; i++) Stroke(g, random, ChalkYellow, points[i - 1].X, points[i - 1].Y, points[i].X, points[i].Y);
            PointF end = points[points.Length - 1], before = points[points.Length - 2];
            double angle = Math.Atan2(end.Y - before.Y, end.X - before.X);
            foreach (double side in new double[] { 2.55, -2.55 })
                Stroke(g, random, ChalkYellow, end.X, end.Y, end.X + (float)Math.Cos(angle + side) * 19, end.Y + (float)Math.Sin(angle + side) * 19);
        }
    }
}
