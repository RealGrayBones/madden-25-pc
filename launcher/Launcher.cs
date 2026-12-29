// The launcher window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Madden 25 PC")]
[assembly: AssemblyProduct("Madden 25 PC port (unofficial)")]
[assembly: AssemblyVersion("0.3.0.0")]

namespace Madden25
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            string self = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
            if (!Directory.Exists(Project.At("tools")) && !File.Exists(Project.At("version.txt")))
            {
                // Windows unpacks only this program when a player opens it inside the zip.
                MessageBox.Show("The other files of the launcher are not here. If you opened it inside the zip, close this, unzip everything into a new folder such as D:\\Madden25, and open Madden 25.exe there.",
                                "Madden 25 PC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            bool built = Array.IndexOf(args, "/built") >= 0, failed = Array.IndexOf(args, "/failed") >= 0;
            // A failed one is still the older one.
            if (built && !failed) RememberSources(self);
            else if (!built && IsOutdated(self)) { Rebuild(); return; }
            bool first;
            using (EventWaitHandle show = new EventWaitHandle(false, EventResetMode.AutoReset, "Madden25LauncherShow"))
            using (Mutex single = new Mutex(true, "Madden25Launcher", out first))
            {
                // After an update the older one can take a moment to close.
                if (!first && (built || failed))
                {
                    try { first = single.WaitOne(10000); }
                    catch (AbandonedMutexException) { first = true; }
                }
                if (!first)
                {
                    // The one that is open can be out of sight, so it comes back to the front.
                    AllowSetForegroundWindow(-1);
                    show.Set();
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                LauncherForm form = new LauncherForm(self, failed);
                RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(show, delegate { form.ComeBack(); }, null, Timeout.Infinite, false);
                Application.Run(form);
                wait.Unregister(null);
                GC.KeepAlive(single);
            }
        }

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);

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
                                "Madden 25 PC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (File.Exists(SourceStamp)) return File.ReadAllText(SourceStamp) != Project.HashLauncher();
            DateTime built = File.GetLastWriteTimeUtc(self);
            foreach (string file in Directory.GetFiles(Project.At("launcher")))
                if (File.GetLastWriteTimeUtc(file) > built) return true;
            return false;
        }
    }

    enum Page { Home, Saves, Mods, Settings, Files, News, Space }

    partial class LauncherForm : Form
    {
        const string DiscordPage = "https://discord.gg/C85HmfAYMU";
        // The pages with a tab, in the order of the tabs.
        static readonly Page[] Tabbed = { Page.Home, Page.Saves, Page.Mods, Page.Settings, Page.Files };
        readonly string self;
        Settings settings;
        bool loading, closeAfterGame;
        readonly List<Choice> choices = new List<Choice>();
        readonly TabBar tabs = new TabBar(new string[] { "Home", "Saves", "Mods", "Settings", "Game files" });
        readonly Tile play = new Tile("play", .5f, .12f), saveTile = new Tile("saves", .5f, .5f), options = new Tile("#gears", 0, 0),
                      files = new Tile("#page", 0, 0), updates = new Tile("#news", 0, 0), discord = new Tile("#chat", 0, 0);
        readonly Tile isoTile = new Tile("#disc", 0, 0), logs = new Tile("logs", .5f, .5f), report = new Tile("report", .5f, .5f), repair = new Tile("#wrench", 0, 0), space = new Tile("#drive", 0, 0);
        readonly StatusCard status = new StatusCard();
        readonly Sheet home = new Sheet(), setup = new Sheet(), settingsPage = new Sheet(), news = new Sheet();
        readonly Hints hints = new Hints();
        readonly Caption more = new Caption(), foot = new Caption();
        readonly Pad pad = new Pad();
        Page page = Page.Home;
        Control lastTile;
        Point lastMouse = MousePosition;
        FlatButton start;
        Caption picked, rateHint;
        readonly RateChoice rate = new RateChoice();
        bool installAlone;
        readonly Tick autoUpdate = new Tick(), beta = new Tick();
        int activated;
        readonly ProgressLine progress = new ProgressLine();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        Job job;
        IsoState iso = IsoState.Missing;
        bool upToDate;
        List<Requirement> tools;
        bool checking, known;
        Release release;
        bool updating, asking, opening = true;
        int checks;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        public LauncherForm(string self, bool failed)
        {
            this.self = self;
            Size screen = Screen.PrimaryScreen.WorkingArea.Size;
            // Smaller on a screen that it does not fit on.
            float fits = Math.Min(screen.Width / (float)Art.Width, screen.Height / (float)Art.Height);
            using (Graphics g = CreateGraphics()) Theme.Scale = Math.Max(.6f, Math.Min(fits, Math.Max(1f, g.DpiX / 96f)));
            settings = Settings.Load();
            Text = "Madden 25 PC";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Theme.Px(Art.Width), Theme.Px(Art.Height));
            BackColor = Theme.Paper;
            ForeColor = Theme.Text;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(self); } catch (Exception) { }
            Theme.Backdrop = Art.Draw(ClientSize.Width, ClientSize.Height);
            Build();
            MouseDown += Drag;
            Activated += delegate { activated = Environment.TickCount; if (job == null && !checking) Recheck(); LookAgain(); };
            FormClosing += OnClosing;
            timer.Interval = 100;
            timer.Tick += OnTick;
            timer.Start();
            Recheck();
            if (failed) Shown += delegate { BeginInvoke((MethodInvoker)TellFailed); };
            CheckForUpdates(false);
        }

        // Setup.cmd could not make the new launcher and opened this one again.
        void TellFailed()
        {
            string reason = "";
            try { foreach (string line in File.ReadAllLines(Path.Combine(Project.Reports, "launcher-build.log"))) if (line.Trim() != "") reason = line.Trim().Replace(" The message is above.", ""); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Problem("The launcher could not update itself, so this is still the older one. The other files are from version " + Updater.CurrentText + ".\n\n" +
                    (reason == "" ? "" : reason + "\n\n") + "It tries again the next time you open it. If this comes back, press Report a problem under Game files.");
        }

        // Someone opened the launcher again while this one is out of sight or behind other windows.
        public void ComeBack()
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    closeAfterGame = false;
                    if (!Visible) Show();
                    if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                    Activate();
                    if (job == null && !updating && !checking) Recheck();
                });
            }
            catch (InvalidOperationException) { }  // It is just opening or closing.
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

        static void Place(Control control, float x, float y, float width, float height)
        {
            // From the edges, so that neighbours never overlap or leave a gap when the size is not a whole number.
            int left = Theme.Px(x), top = Theme.Px(y);
            control.SetBounds(left, top, Theme.Px(x + width) - left, Theme.Px(y + height) - top);
        }

        Caption MakeCaption(string text, float size, Color color, float x, float y, float width, float height)
        {
            Caption caption = new Caption();
            caption.Text = text;
            caption.Font = Theme.Font(size, FontStyle.Regular);
            caption.ForeColor = color;
            Place(caption, x, y, width, height);
            return caption;
        }

        // The page of tiles is a little larger than the others, for the light around a tile at its edge.
        void AddTile(Sheet sheet, Tile tile, string text, string line, float x, float y, float width, float height, MethodInvoker click)
        {
            tile.Text = text;
            tile.More = line;
            Place(tile, x, y, width + Tile.Space * 2, height + Tile.Space * 2);
            tile.Click += delegate { Guard(click); };
            tile.GotFocus += delegate { if (sheet == home) lastTile = tile; };
            sheet.Controls.Add(tile);
        }

        const int RowStep = 58;
        static int RowTop(int row) { return 26 + row * RowStep; }

        void AddHint(string text, int row, float x)
        {
            Caption hint = MakeCaption(text, 14, Theme.Dim, x, RowTop(row), Art.PageWidth - x - 16, 44);
            hint.OnPanel = true;
            settingsPage.Controls.Add(hint);
        }

        void AddName(string text, int row)
        {
            Caption name = MakeCaption(text, 14, Theme.Text, 28, RowTop(row), 190, 44);
            name.Letters = 12.5f;
            name.OnPanel = true;
            settingsPage.Controls.Add(name);
        }

        // Adds a setting with its choices side by side, and a word about it.
        void AddChoices(string title, int row, string[] names, Action<int> chosen, int selected, string hint)
        {
            AddName(title, row);
            Sheet group = new Sheet();
            group.AccessibleName = title;
            group.Dark = true;
            Place(group, 228, RowTop(row), names.Length * 118 - 8, 44);
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Choice choice = new Choice();
                choice.Text = names[i];
                choice.SetBounds(Theme.Px(i * 118), 0, Theme.Px(110), Theme.Px(44));
                choice.Checked = i == selected;
                choice.CheckedChanged += delegate { if (choice.Checked && !loading) chosen(index); };
                group.Controls.Add(choice);
                choices.Add(choice);
            }
            settingsPage.Controls.Add(group);
            if (hint != "") AddHint(hint, row, 228 + names.Length * 118 + 8);
        }

        void AddTick(Tick tick, string text, int row, float x, MethodInvoker changed)
        {
            tick.Text = text;
            Place(tick, x, RowTop(row), 46 + Lettering.Measure(text, 12) + 14, 44);
            tick.CheckedChanged += delegate { if (!loading) changed(); };
            settingsPage.Controls.Add(tick);
        }

        FlatButton AddButton(Control sheet, string text, int x, int y, int width, MethodInvoker click)
        {
            FlatButton button = new FlatButton();
            button.Text = text;
            Place(button, x, y, width, 44);
            button.Click += delegate { Guard(click); };
            sheet.Controls.Add(button);
            return button;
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

        static readonly string[] Graphics = { "Automatic", "Low", "Medium", "High", "Custom" };
        static readonly string[] OffOn = { "Off", "On" };
        // The player may have changed the folders in another window.
        void LookAgain()
        {
            if (page == Page.Mods && !modsBusy) LoadMods();
            if (page == Page.Saves && !savesBusy) LoadSaves();
        }

        static readonly string[] FrameRates = { "30", "60", "90", "120", "Other" };

        bool HasOwnRate { get { return Array.IndexOf(Settings.FrameRates, settings.FrameRate) < 0; } }

        void ChooseRate(int i)
        {
            settings.Automatic = false;
            settings.FrameRate = Settings.FrameRates[i];
            Chosen();
        }

        // The last button of the row becomes the number.
        void BuildRate(Control group)
        {
            Choice last = (Choice)group.Controls[group.Controls.Count - 1];
            Place(group, 228, RowTop(2), 4 * 118 + RateChoice.Wide, 44);
            rate.Text = last.Text;
            rate.SetBounds(last.Left, 0, last.Width, last.Height);
            choices[choices.IndexOf(last)] = rate;
            last.Dispose();
            group.Controls.Add(rate);
            rate.CheckedChanged += delegate { if (rate.Checked && !loading) ShowRate(true); };
            rate.Picked += SetRate;
            rate.ModeChanged += delegate { ShowRate(rate.Checked); };
        }

        void ShowRate(bool own)
        {
            if (!rate.Busy) rate.Value = int.Parse(settings.FrameRate);
            rate.Width = Theme.Px(own ? RateChoice.Wide : 110);
            rate.Parent.Width = rate.Right;
            rateHint.Text = !own ? "Above 60 is experimental. If you see a bug, try 60 first."
                          : rate.Adjusting ? "Left and right change it. Press " + (Pad.InUse ? Pad.A : "Enter") + " when done."
                          : "Any number from " + Settings.Slowest + " to " + Settings.Fastest + ". If you see a bug, try 60 first.";
            Place(rateHint, own ? 228 + 4 * 118 + RateChoice.Wide + 16 : 228 + 5 * 118 + 8, RowTop(2), own ? 212 : 278, 44);
        }

        // Also a number that has a button of its own, so that the arrows can pass it.
        void SetRate(int wanted)
        {
            settings.Automatic = false;
            settings.FrameRate = wanted.ToString();
            Guard(settings.Save);
            loading = true;
            foreach (Choice choice in choices) if (choice.Text == settings.PresetName) choice.Checked = true;
            loading = false;
            if (known) ShowState();
        }

        void ShowUpdateTile()
        {
            updates.Text = release != null ? "New version" : "What's new";
            updates.More = release != null ? release.Version + " is ready" : "Version " + Updater.CurrentText;
        }

        void ChooseBeta()
        {
            settings.Beta = beta.Checked;
            // What was found can be a test version that is not wanted any more.
            release = null;
            ShowUpdateTile();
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
            string faster = settings.FasterChoice();
            more.Text = faster != null ? "Your monitor is " + Settings.MonitorHeight() + "p. " + settings.Resolution + " looks a bit sharper on it, but " + faster + " runs faster."
                             : "Press F1 in the game for more: smooth edges, texture detail, controller, sound and Discord.";
            if (picked != null)
                picked.Text = !settings.Automatic ? "Automatic picks what fits your graphics card and monitor."
                            : "Picked " + Settings.Presets[settings.Preset] + " for your " + (Hardware.Card == "" ? "PC" : Hardware.Card) + " and " + Settings.MonitorHeight() + "p monitor.";
            more.ForeColor = faster != null ? Theme.Accent : Theme.Dim;
            string[] chosen =
            {
                settings.PresetName, settings.Resolution, DisplayNames[Math.Max(0, Array.IndexOf(Displays, settings.Display))],
                HasOwnRate ? "Other" : settings.FrameRate, OffOn[settings.VSync ? 1 : 0]
            };
            if (rate.Parent != null) ShowRate(HasOwnRate);
            loading = true;
            try
            {
                foreach (Choice choice in choices)
                    if (Array.IndexOf(chosen, choice.Text) >= 0) choice.Checked = true;
                autoUpdate.Checked = settings.AutoUpdate;
                beta.Checked = settings.Beta;
            }
            finally { loading = false; }
        }

        static readonly string[] DisplayNames = { "Borderless", "Fullscreen", "Window" };

        void Build()
        {
            const float w = Art.PageWidth, h = Art.PageHeight, gap = Tile.Space * 2;
            float column = (w - 3 * gap) / 4, row = (h - 2 * gap) / 3;
            float x2 = 2 * (column + gap), x3 = 3 * (column + gap), y1 = row + gap, y2 = 2 * (row + gap), wide = 2 * column + gap;

            Place(tabs, Art.Left, Art.BarTop, w, Art.BarHeight);
            tabs.Chosen += delegate(int tab) { Go(Tabbed[tab]); };
            Controls.Add(tabs);
            Controls.Add(MakeCorner("\u2013", 1204, "Minimize", delegate { WindowState = FormWindowState.Minimized; }));
            Controls.Add(MakeCorner("\u00D7", 1240, "Close", delegate { Close(); }));
            foreach (string text in new string[] { "Unofficial PC port", "v" + Updater.CurrentText })
            {
                Caption caption = MakeCaption(text, 14, Theme.Ink, 1000, text[0] == 'U' ? 32 : 52, 200, 20);
                caption.Across = StringAlignment.Far;
                Controls.Add(caption);
            }

            foreach (Sheet sheet in new Sheet[] { home, setup, savesPage, modsPage, spacePage })
                Place(sheet, Art.Left - Tile.Space, Art.Top - Tile.Space, w + gap, h + gap);
            foreach (Sheet sheet in new Sheet[] { settingsPage, news })
            {
                sheet.Dark = true;
                Place(sheet, Art.Left, Art.Top, w, h);
            }
            foreach (Sheet sheet in new Sheet[] { home, setup, savesPage, modsPage, spacePage, settingsPage, news })
            {
                sheet.Visible = sheet == home;
                Controls.Add(sheet);
            }

            play.Big = true;
            AddTile(home, play, "Play", "", 0, 0, wide, 2 * row + gap, OnPlay);
            AddTile(home, saveTile, "Saves", "Back up, restore and share", x2, 0, wide, row, delegate { Go(Page.Saves); });
            AddTile(home, options, "Settings", "", x2, y1, column, row, delegate { Go(Page.Settings); });
            AddTile(home, files, "Game files", "", x3, y1, column, row, delegate { Go(Page.Files); });
            AddTile(home, updates, "What's new", "", x2, y2, column, row, delegate { CheckForUpdates(true); });
            AddTile(home, discord, "Discord", "", x3, y2, column, row, delegate
            {
                Process.Start(DiscordPage);
                if (job == null && !updating) status.Text = "Help, news and other players. It opens in your browser.";
            });
            Place(status, 0, y2, wide + gap, row + gap);
            home.Controls.Add(status);
            lastTile = play;

            float third = (w - 2 * gap) / 3, half = (w - gap) / 2, tall = (h - SetupTop - gap) / 2, low = SetupTop + tall + gap;
            AddTile(setup, isoTile, "Change ISO", "Your own copy of the game", 0, SetupTop, third, tall, ChooseIso);
            AddTile(setup, repair, "Repair", "Builds the game from the start", third + gap, SetupTop, third, tall, Repair);
            AddTile(setup, space, "Free up space", "Old logs and build files", 2 * (third + gap), SetupTop, third, tall, OpenSpace);
            AddTile(setup, logs, "Open logs", "One folder for each time you played", 0, low, half, tall, delegate
            {
                Directory.CreateDirectory(Project.Reports);
                Process.Start("explorer.exe", "\"" + Project.Reports + "\"");
            });
            AddTile(setup, report, "Report a problem", "Puts your logs into one zip", half + gap, low, half, tall, MakeReport);
            BuildSaves();
            BuildMods();
            ShowUpdateTile();

            AddChoices("Graphics", 0, Graphics, delegate(int i)
            {
                settings.Automatic = i == 0;
                if (i == 0) settings.PickAutomatic();
                else settings.Preset = i - 1;
                // "Custom" changes nothing yet.
                if (i < 4) Chosen(); else Guard(settings.Save);
            }, 0, " ");
            picked = (Caption)settingsPage.Controls[settingsPage.Controls.Count - 1];
            AddChoices("Resolution", 1, Settings.Resolutions,
                       delegate(int i) { settings.Automatic = false; settings.Resolution = Settings.Resolutions[i]; Chosen(); }, Array.IndexOf(Settings.Resolutions, settings.Resolution), "4K is experimental. Expect bugs.");
            AddChoices("Frame rate", 2, FrameRates, ChooseRate, 0, "Above 60 is experimental. If you see a bug, try 60 first.");
            rateHint = (Caption)settingsPage.Controls[settingsPage.Controls.Count - 1];
            BuildRate(settingsPage.Controls[settingsPage.Controls.Count - 2]);
            AddChoices("Display", 3, DisplayNames,
                       delegate(int i) { settings.Display = Displays[i]; Chosen(); }, Math.Max(0, Array.IndexOf(Displays, settings.Display)), "");
            AddChoices("VSync", 4, OffOn, delegate(int i) { settings.VSync = i == 1; Chosen(); }, settings.VSync ? 1 : 0, "Off ignores your monitor's limit, but the picture can tear.");
            AddName("Updates", 5);
            AddTick(autoUpdate, "Automatic updates", 5, 220, delegate
            {
                settings.AutoUpdate = autoUpdate.Checked;
                Chosen();
                if (settings.AutoUpdate) status.Text = "New versions install when you open the launcher.";
            });
            AddTick(beta, "Beta releases", 5, 452, ChooseBeta);
            AddHint(Updater.IsManaged ? "RecompLauncher keeps this up to date." : "Beta releases come early and can have more bugs.", 5, 648);
            AddName("Launcher", 6);
            AddButton(settingsPage, "Make a shortcut", 228, RowTop(6), 176, delegate { Shortcut.Create(self); status.Text = "The shortcut is on your desktop."; });
            AddHint("Puts the launcher on your desktop.", 6, 420);
            more.OnPanel = true;
            more.Font = Theme.Font(14, FontStyle.Regular);
            Place(more, 28, RowTop(7) + 4, 740, 26);
            settingsPage.Controls.Add(more);
            start = AddButton(settingsPage, "Play", (int)w - 348, RowTop(7) - 5, 320, delegate
            {
                settings.Looked = true;
                settings.Save();
                Go(Page.Home);
                OnPlay();
            });
            start.Gold = true;
            ShowChoices();

            Place(hints, Art.Left, Art.FootTop + 11, 330, 40);
            Controls.Add(hints);
            foot.Font = Theme.Font(15, FontStyle.Regular);
            foot.ForeColor = Theme.Dim;
            foot.Across = StringAlignment.Far;
            Place(foot, 420, Art.FootTop + 11, 780, 40);
            Controls.Add(foot);
            status.TextChanged += delegate { ShowFoot(); };

            Place(progress, 0, Art.FootTop, Art.Width, 4);
            Controls.Add(progress);

            System.Windows.Forms.Timer reader = new System.Windows.Forms.Timer();
            reader.Interval = 40;
            reader.Tick += delegate
            {
                Form front = Form.ActiveForm;
                Ask question = front as Ask;
                if (front != this && question == null) { pad.Rest(); return; }
                if (lastMouse != MousePosition) { lastMouse = MousePosition; Uses(false); }
                foreach (Keys key in pad.Read())
                {
                    Uses(true);
                    if (question != null) question.Press(key); else Press(key);
                    // It opened or closed a question, and the next key was not for that.
                    if (Form.ActiveForm != front) break;
                }
            };
            pad.Start();
            reader.Start();
            Shown += delegate { play.Focus(); };
        }

        // The other pages do not show the status, so it is at the bottom there.
        void ShowFoot() { foot.Text = page != Page.Home ? status.Text.Replace("\n", " ") : Pad.InUse ? Pad.LB + " and " + Pad.RB + " change the page" : "Q and E change the page"; }

        bool sony;

        // Shows the buttons of what the player used last.
        void Uses(bool controller)
        {
            if (Pad.InUse == controller && (!controller || sony == Pad.Sony)) return;
            Pad.InUse = controller;
            sony = Pad.Sony;
            tabs.Invalidate();
            hints.Invalidate();
            ShowFoot();
        }

        Sheet SheetOf(Page which)
        {
            return which == Page.Saves ? savesPage : which == Page.Mods ? modsPage : which == Page.Settings ? settingsPage : which == Page.Files ? setup : which == Page.News ? news : which == Page.Space ? spacePage : home;
        }

        void Go(Page wanted)
        {
            if (wanted == Page.Mods) LoadMods();
            if (wanted == Page.Saves && page != Page.Saves)
            {
                showsBackups = false;
                firstRow = chosenRow = 0;
                LoadSaves();
            }
            page = wanted;
            Tile.Mouse = MousePosition;
            ShowState();
            FocusPage();
        }

        // Puts the focus on the first thing of the page, for a player without a mouse.
        void FocusPage()
        {
            if (Form.ActiveForm != this) return;
            if (page == Page.Home && lastTile != null && lastTile.Enabled) { lastTile.Focus(); return; }
            if (page == Page.News && news.Controls.Count > 2) { news.Controls[2].Focus(); return; }
            if (page == Page.Mods) { FocusMods(); return; }
            List<Control> all = new List<Control>();
            Collect(SheetOf(page), all);
            // The rows of the files stand above the tiles.
            Control first = null;
            foreach (Control control in all)
                if (control is Choice ? ((Choice)control).Checked && first == null : first == null || !(first is Choice) && control.PointToScreen(Point.Empty).Y < first.PointToScreen(Point.Empty).Y) first = control;
            if (first != null) first.Focus();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys key)
        {
            Uses(false);
            // Windows presses only buttons with Enter.
            if (key == Keys.Enter && (ActiveControl is Tick || ActiveControl is Choice)) return Press(key);
            if (key == Keys.Q) key = Keys.PageUp;
            if (key == Keys.E) key = Keys.PageDown;
            return key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right || key == Keys.Escape || key == Keys.PageUp || key == Keys.PageDown
                 ? Press(key) : base.ProcessCmdKey(ref message, key);
        }

        // One key of the keyboard, or a button of the controller as a key.
        bool Press(Keys key)
        {
            Control at = ActiveControl;
            while (at is ContainerControl && ((ContainerControl)at).ActiveControl != null) at = ((ContainerControl)at).ActiveControl;
            if (at == rate && rate.Takes(key)) return true;
            if (key == Keys.PageUp || key == Keys.PageDown)
            {
                int tab = Math.Max(0, Array.IndexOf(Tabbed, page)) + (key == Keys.PageDown ? 1 : -1);
                if (tab >= 0 && tab < Tabbed.Length) Go(Tabbed[tab]);
            }
            else if (key == Keys.Escape)
            {
                if (page == Page.Saves && showsBackups) ShowBackups(false);
                else if (page == Page.Space) Go(Page.Files);
                else if (page != Page.Home) Go(Page.Home);
                // Not right after coming back, because the same button is often pressed in the game.
                else if (Environment.TickCount - activated > 1500 && job == null && !updating) Close();
            }
            else if (key == Keys.Enter)
            {
                if (at is Button && at.Enabled) ((Button)at).PerformClick();
                else if (at is Choice && at.Enabled) ((Choice)at).PerformClick();
                else if (at is Tick && at.Enabled) ((Tick)at).Checked = !((Tick)at).Checked;
            }
            else if (!ScrollNews(at, key) && !ScrollRows(at, key) && !packList.Takes(at, key)) MoveFocus(at, key);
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
                if (control is Tile || control is ListRow || control is FlatButton || control is Choice || control is Tick) all.Add(control);
                else Collect(control, all);
            }
        }

        Caption MakeCorner(string text, int x, string name, EventHandler click)
        {
            Caption button = MakeCaption(text, 20, Theme.Ink, x, 4, 32, 26);
            button.AccessibleName = name;
            button.Across = StringAlignment.Center;
            button.Cursor = Cursors.Hand;
            button.MouseEnter += delegate { button.ForeColor = Theme.Red; };
            button.MouseLeave += delegate { button.ForeColor = Theme.Ink; };
            button.Click += click;
            return button;
        }

        void Problem(string text)
        {
            Open(new Ask(text, "OK", null));
        }

        // A question of a window that is out of sight would be out of sight too.
        DialogResult Open(Ask question)
        {
            using (question)
            {
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                return question.Over(this);
            }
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
                        : settings.Iso != "" ? "Not found: " + settings.Iso
                        : "Madden NFL 25 for Xbox 360, from your disc";
            return item;
        }

        void ShowState()
        {
            bool busy = job != null || updating;
            bool ready = IsUsable(iso) && !NeedsTools;
            bool first = !File.Exists(Project.GameExe);
            if (page == Page.Files) FillSetup();
            foreach (Sheet sheet in new Sheet[] { home, setup, savesPage, modsPage, spacePage, settingsPage, news })
                sheet.Visible = sheet == SheetOf(page);
            tabs.Open = page == Page.Space ? Array.IndexOf(Tabbed, Page.Files) : Math.Max(0, Array.IndexOf(Tabbed, page));
            hints.Text = page == Page.Home ? "Quit" : "Back";
            foreach (Choice choice in choices) choice.Enabled = !busy;
            autoUpdate.Enabled = beta.Enabled = !busy && !Updater.IsManaged;
            isoTile.Enabled = repair.Enabled = space.Enabled = !busy;
            progress.Visible = updating || job != null && job.Kind != JobKind.Game;
            if (job == null || job.Kind == JobKind.Game) status.Part = progress.Part = -1;
            bool hadFocus = play.Focused;
            bool building = job != null && job.Kind == JobKind.Update;
            play.Enabled = !busy || building;
            updates.Enabled = !updating;
            if (hadFocus && !play.Enabled) options.Focus();
            options.More = settings.Looked ? "" : "Look here before you play";
            start.Visible = !settings.Looked && !busy;
            play.More = building ? "Press to stop" : !busy && known && ready && upToDate ? settings.Resolution + ", " + settings.FrameRate + " FPS, " + DisplayNames[Math.Max(0, Array.IndexOf(Displays, settings.Display))].ToLowerInvariant() : "";
            ShowFoot();
            if (repairing) { Say("Repairing", "REPAIRING", "Getting the files ready..."); return; }
            if (updating) { Say("Updating", "UPDATING", "Downloading version " + release.Version + "..."); return; }
            if (busy) { Say(job.Kind == JobKind.Update ? "Building the game" : "Have fun", job.Kind == JobKind.Update ? "BUILDING" : "PLAYING", job.Kind == JobKind.Update ? job.Progress.Text : "The game is running."); return; }
            if (!known) { Say("One moment", "PLAY", "Checking your files..."); return; }
            if (iso == IsoState.Missing && settings.Iso != "")
            {
                Say("Your ISO is not there", "CHOOSE ISO", "It was " + settings.Iso + ". Connect its drive and come back here, or choose the ISO again.");
                return;
            }
            if (!IsUsable(iso)) { Say("Needs your game", "CHOOSE ISO", "Choose the ISO of your own copy of Madden NFL 25."); return; }
            if (NeedsTools)
            {
                Say("Ready to build", "GET TOOLS AND BUILD", "Building gets tools from Microsoft. By starting it you accept Microsoft's license terms for them.");
                return;
            }
            if (!upToDate)
            {
                if (first) Say("Ready to build", "BUILD AND PLAY", "About 5 to 10 minutes on a fast PC, longer on others. Only once.");
                else Say("An update is ready", "UPDATE AND PLAY", "Takes a few minutes, then the game starts.");
                return;
            }
            if (settings.Resolution == "1080p" && settings.Display == "borderless" && Screen.FromControl(this).Bounds.Height > 1080)
                Say("Ready to play", "PLAY", "Borderless uses your monitor's size. Pick Fullscreen or Window for 1080p.");
            else if (settings.FasterChoice() != null && iso != IsoState.OtherVersion)
                Say("Ready to play", "PLAY", "You draw at " + settings.Resolution + ", but your monitor is " + Settings.MonitorHeight() + "p. Pick " + settings.FasterChoice() + " in Settings for more speed.");
            else Say("Ready to play", "PLAY", iso == IsoState.OtherVersion ? "This is a different version of the game." : "The game is built and up to date.");
        }

        bool NeedsTools { get { return tools != null && tools.Exists(delegate(Requirement tool) { return !tool.Ok; }); } }

        void Say(string head, string button, string text)
        {
            status.Head = head;
            play.Text = button;
            start.Text = button;
            status.Text = text;
        }

        const float SetupTop = 118;  // Where the tiles begin on the page of the files

        // The cards above the tiles of the files.
        void FillSetup()
        {
            for (int i = setup.Controls.Count - 1; i >= 0; i--) if (setup.Controls[i] is RequirementRow) setup.Controls[i].Dispose();
            int count = 1 + (tools != null ? tools.Count : known ? 1 : 0);
            float gap = Tile.Space * 2, wide = (Art.PageWidth - (count - 1) * gap) / count, height = SetupTop - gap;
            int width = Theme.Px(wide);
            List<Control> rows = new List<Control>();
            rows.Add(new RequirementRow(DescribeIso(), IsUsable(iso) ? "" : "Choose", width, Theme.Px(height), delegate { Guard(ChooseIso); }));
            if (tools != null)
                foreach (Requirement tool in tools)
                {
                    string url = tool.Url;
                    rows.Add(new RequirementRow(tool, tool.Ok ? "" : "License", width, Theme.Px(height), delegate { Guard(delegate { if (job == null) Process.Start(url); }); }));
                }
            else if (known)
            {
                Requirement game = new Requirement();
                game.Name = "The game";
                game.Ok = true;
                game.Detail = "Built and up to date";
                rows.Add(new RequirementRow(game, "", width, Theme.Px(height), null));
            }
            for (int i = 0; i < rows.Count; i++)
            {
                rows[i].Location = new Point(Theme.Px(Tile.Space + i * (wide + gap)), Theme.Px(Tile.Space));
                setup.Controls.Add(rows[i]);
            }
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
                if (Sure("The report is ready:\n" + Path.GetFileName((string)path) + "\n\nIt has logs, your settings and your PC's hardware. It has no game files or saves, and nothing was sent. " +
                                    (Report.HasSnapshot((string)path) ? "It also has a small snapshot of the game's memory from the crash, which can hold names, such as your player's. " : "") +
                                    "\n\nOpen GitHub now? Say what you were doing and drag the zip into the text. Everyone can read it there. " +
                                    "You can also post the zip in our Discord.", "Open GitHub", "Not now"))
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
            // During a build or a game there is only something to read, and nothing to install.
            if (job != null)
            {
                if (clicked && release != null) { FillNews("Version " + release.Version, release.Notes, false); Go(Page.News); }
                else if (clicked) ShowInstalledNews();
                return;
            }
            if (release != null) { if (clicked) ShowRelease(); return; }
            if (asking) return;
            asking = true;
            if (clicked && !Updater.IsManaged) status.Text = "Checking for updates...";
            bool early = settings.Beta;
            InBackground(delegate { return Updater.Find(early); }, delegate(object found, Exception error)
            {
                asking = false;
                if (error != null || found == null) opening = false;
                if (early != settings.Beta) { CheckForUpdates(clicked); return; }
                release = (Release)found;
                if (release != null)
                {
                    ShowUpdateTile();
                    // Only right after the launcher opens, so that it never closes under the player's hands.
                    bool quiet = page == Page.Home && !clicked && opening && settings.AutoUpdate && job == null && !updating && !Project.IsGameRunning();
                    opening = false;
                    if (quiet && !Directory.Exists(Project.At("release"))) { installAlone = true; InstallUpdate(); return; }
                    if (page == Page.Home || clicked) ShowRelease();
                }
                else if (clicked && job == null)
                {
                    ShowInstalledNews();
                    status.Text = Updater.IsManaged ? "RecompLauncher keeps this up to date." : error == null ? "You have the newest version, " + Updater.CurrentText + "." : "Could not check for updates. Try again later.";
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
            bool alone = installAlone;
            installAlone = false;
            InBackground(delegate
            {
                // A save that cannot be read must not stop an update.
                try { Saves.Backup(true); }
                catch (Exception) { }
                Updater.Install(release);
                return null;
            }, delegate(object nothing, Exception error)
            {
                updating = false;
                if (error == null) { Program.Rebuild(); Close(); return; }
                ShowState();
                if (alone) status.Text = "Version " + release.Version + " could not be installed: " + error.Message;
                else Problem("The update did not work, so nothing was changed.\n\n" + error.Message);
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

        void ShowRelease()
        {
            FillNews("Version " + release.Version, release.Notes, true);
            Go(Page.News);
        }

        void ShowInstalledNews()
        {
            string notes = Updater.InstalledNotes();
            if (notes == "") return;
            FillNews("What's new", notes, false);
            Go(Page.News);
        }

        void FillNews(string title, string text, bool canUpdate)
        {
            while (news.Controls.Count > 0) news.Controls[0].Dispose();
            newsLine = 0;
            Caption name = MakeCaption(title, 14, Theme.Text, 28, 20, 900, 40);
            name.Letters = 20;
            name.OnPanel = true;
            news.Controls.Add(name);
            TextBox notes = new TextBox();
            notes.Multiline = notes.ReadOnly = true;
            notes.ScrollBars = ScrollBars.Vertical;
            notes.BorderStyle = BorderStyle.None;
            notes.BackColor = Theme.Panel;
            notes.ForeColor = Theme.Dim;
            notes.Font = Theme.Font(15, FontStyle.Regular);
            notes.Text = text == "" ? "No description." : text;
            notes.AccessibleName = "What is new";
            notes.TabStop = false;
            Place(notes, 28, 72, Art.PageWidth - 44, 334);
            news.Controls.Add(notes);
            if (!canUpdate) { AddButton(news, "OK", 28, 422, 110, delegate { Press(Keys.Escape); }); return; }
            AddButton(news, "Update to " + release.Version, 28, 422, 260, InstallUpdate).Gold = true;
            AddButton(news, "Later", 296, 422, 110, delegate { Press(Keys.Escape); });
        }

        Ask stopping;

        // Returns true when the build ended because the player wanted it.
        bool StopBuild()
        {
            Job build = job;
            if (build == null || build.Kind != JobKind.Update || stopping != null) return false;
            stopping = new Ask("Stop building the game?\n\nWhat is done stays, so the next build goes on from there.", "Stop building", "Keep building", true);
            DialogResult answer;
            try { answer = Open(stopping); }
            finally { stopping = null; }
            // It can have ended by itself while the question was open.
            if (answer != DialogResult.Yes || job != build) return false;
            job = null;
            try { build.Stop(); }
            finally
            {
                ShowState();
                Recheck();
            }
            return true;
        }

        void OnPlay()
        {
            if (job != null && job.Kind == JobKind.Update) { StopBuild(); return; }
            if (job != null || updating || !known) return;
            if (!IsUsable(iso)) { ChooseIso(); return; }
            if (Project.IsGameRunning()) { Problem("The game is already running."); return; }
            // Before the first game, and the first one after an update, a look at the settings. Only the button there counts.
            if (!settings.Looked) { Go(Page.Settings); return; }
            settings.Save();
            if (upToDate) StartGame(); else job = Job.StartUpdate(NeedsTools);
            ShowState();
        }

        void StartGame() { StartGame(false); }

        void StartGame(bool saveTextures)
        {
            job = Job.StartGame(settings, saveTextures);
            status.Text = "Starting the game...";
            page = Page.Home;
            // Out of the way, so the game's window gets the focus.
            WindowState = FormWindowState.Minimized;
        }

        int ticks;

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
                    // The build tools came with this job. Shows it now and not when the game is built too.
                    if (NeedsTools && Toolchain.HasOwn())
                    {
                        tools = Toolchain.Check();
                        ShowState();
                    }
                    if (ticks++ % 5 == 0)
                    {
                        job.Progress.Look(job.Started, DateTime.Now);
                        status.Text = job.Progress.Text;
                        status.Part = progress.Part = job.Progress.Part;
                    }
                    if (progress.Part < 0) progress.Invalidate();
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
            if (stopping != null) stopping.DialogResult = DialogResult.No;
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
            BackUpQuietly();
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
            if (crash != null && Sure("The game closed unexpectedly. The log is in reports\\" + crash + ".\n\nMake a report now, so that we can find out why? " +
                                      "It puts the logs into one zip on your PC and sends nothing. Later you find it as Report a problem under Game files.", "Make a report", "Not now"))
                MakeReport();
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (job != null && job.Kind != JobKind.Game && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = !StopBuild();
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
