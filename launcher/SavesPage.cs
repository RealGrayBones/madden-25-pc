// The page with the saves and their backups, and the one that frees up space.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Madden25
{
    // A line of a list. The one that is chosen is gold around, also while a button beside the list has the focus.
    class ListRow : Button
    {
        public string More = "", Side = "";
        public bool Chosen;
        public ListRow()
        {
            SetStyle(Theme.Painted, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Behind(this, g);
            int space = Theme.Px(Tile.Space);
            Rectangle inner = Rectangle.Inflate(ClientRectangle, -space, -space);
            if (Focused) Theme.Glow(g, inner, space);
            Theme.Fill(g, inner, Theme.Panel);
            Theme.Frame(g, inner, Focused || Chosen ? Theme.Accent : Theme.Edge, Theme.Px(Focused ? 4 : Chosen ? 3 : 2));
            float s = Theme.Scale, left = inner.X + 20 * s, width = inner.Width - 40 * s, middle = inner.Y + inner.Height / 2f;
            Lettering.Draw(g, Text.ToUpperInvariant(), 14 * s, Theme.Text, new RectangleF(left, middle - 27 * s, width - 100 * s, 26 * s), StringAlignment.Near);
            using (Font font = Theme.Font(15, FontStyle.Regular))
            {
                Theme.Write(g, More, font, Theme.Dim, new RectangleF(left, middle + 2 * s, width, 24 * s), StringAlignment.Near, StringAlignment.Center);
                Theme.Write(g, Side, font, Theme.Dim, new RectangleF(left, middle - 27 * s, width, 26 * s), StringAlignment.Far, StringAlignment.Center);
            }
        }
    }

    // A picture with a name and some lines, for what is chosen in the list. The buttons stand on it.
    class DetailCard : Sheet
    {
        readonly string picture;
        string own;
        Bitmap drawn;
        public string Head = "", Body = "";
        public DetailCard(string picture) { this.picture = picture; }

        // Another picture from a file, or null for the usual one.
        public void Show(string file)
        {
            if (own == file) return;
            if (file != null)
            {
                Bitmap test = null;
                try { test = Art.Read(File.ReadAllBytes(file)); }
                catch (IOException) { }
                if (test == null) file = null; else test.Dispose();
                if (own == file) return;
            }
            own = file;
            if (drawn != null) drawn.Dispose();
            drawn = null;
        }

        protected override void Dispose(bool disposing) { if (disposing && drawn != null) drawn.Dispose(); base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (drawn == null || drawn.Size != ClientSize)
            {
                if (drawn != null) drawn.Dispose();
                drawn = Art.Tile(own ?? picture, ClientSize, new PointF(.6f, .3f));
            }
            g.DrawImage(drawn, ClientRectangle, ClientRectangle, GraphicsUnit.Pixel);
            Theme.Smooth(g);
            float s = Theme.Scale, bottom = Height - 82 * s;
            // Darker behind the words.
            Theme.Fill(g, new Rectangle(0, (int)(bottom - 118 * s), Width, Height - (int)(bottom - 118 * s)), Color.FromArgb(120, 8, 10, 14));
            Theme.Frame(g, ClientRectangle, Theme.Edge, Theme.Px(2));
            Lettering.Draw(g, Head.ToUpperInvariant(), 20 * s, Theme.Text, new RectangleF(24 * s, bottom - 108 * s, Width - 48 * s, 36 * s), StringAlignment.Near);
            using (Font font = Theme.Font(16, FontStyle.Regular))
                Theme.Write(g, Body, font, Theme.Dim, new RectangleF(24 * s, bottom - 68 * s, Width - 48 * s, 68 * s), StringAlignment.Near, StringAlignment.Near);
        }
    }

    partial class LauncherForm
    {
        const int Rows = 5;
        readonly Sheet savesPage = new Sheet(), spacePage = new Sheet();
        readonly ListRow[] rows = new ListRow[Rows];
        readonly DetailCard detail = new DetailCard("coach");
        FlatButton[] saveButtons, listButtons;
        List<SaveFile> saves = new List<SaveFile>();
        List<SaveBackup> backups = new List<SaveBackup>();
        bool showsBackups, savesBusy;
        int firstRow, chosenRow;

        int ListCount { get { return showsBackups ? backups.Count : saves.Count; } }

        void BuildSaves()
        {
            const float gap = Tile.Space * 2, half = (Art.PageWidth - gap) / 2, high = 78;
            for (int i = 0; i < Rows; i++)
            {
                int index = i;
                ListRow row = rows[i] = new ListRow();
                Place(row, 0, i * (high + gap), half + gap, high + gap);
                row.GotFocus += delegate { Choose(firstRow + index); };
                row.Click += delegate { Choose(firstRow + index); };
                savesPage.Controls.Add(row);
            }
            detail.Dark = true;
            Place(detail, half + gap + Tile.Space, Tile.Space, half, Art.PageHeight);
            savesPage.Controls.Add(detail);
            float third = (half - 2 * gap) / 3, y = Tile.Space + Rows * (high + gap);
            listButtons = new FlatButton[]
            {
                AddButton(savesPage, "Import a save", 0, 0, 10, OnFirstButton), AddButton(savesPage, "Back up now", 0, 0, 10, BackUpNow),
                AddButton(savesPage, "Open folder", 0, 0, 10, delegate
                {
                    string folder = showsBackups ? Project.At("backup", "saves") : Saves.FolderToShow;
                    Directory.CreateDirectory(folder);
                    Process.Start("explorer.exe", "\"" + folder + "\"");
                })
            };
            for (int i = 0; i < 3; i++) Place(listButtons[i], Tile.Space + i * (third + gap), y, third, 44);
            saveButtons = new FlatButton[]
            {
                AddButton(detail, "Restore a backup", 24, Art.PageHeight - 68, 200, OnRestoreButton), AddButton(detail, "Share", 234, Art.PageHeight - 68, 110, ShareSave),
                AddButton(detail, "Delete", 354, Art.PageHeight - 68, 110, DeleteSave)
            };
            savesPage.MouseWheel += OnListWheel;
            foreach (ListRow row in rows) row.MouseWheel += OnListWheel;
        }

        void OnListWheel(object sender, MouseEventArgs e) { ScrollList(e.Delta > 0 ? -1 : 1); }

        bool ScrollList(int by)
        {
            int first = Math.Max(0, Math.Min(firstRow + by, ListCount - Rows));
            if (first == firstRow) return false;
            firstRow = first;
            FillList();
            return true;
        }

        // Up and down at the end of the list bring the next line into view.
        bool ScrollRows(Control at, Keys key)
        {
            int row = page == Page.Saves ? Array.IndexOf(rows, at as ListRow) : -1;
            if (row < 0 || key != Keys.Down && key != Keys.Up || row != (key == Keys.Down ? Rows - 1 : 0) || !ScrollList(key == Keys.Down ? 1 : -1)) return false;
            Choose(firstRow + row);
            return true;
        }

        void LoadSaves()
        {
            try { saves = Saves.List(); backups = Saves.Backups(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            chosenRow = Math.Max(0, Math.Min(chosenRow, ListCount - 1));
            firstRow = Math.Max(0, Math.Min(firstRow, ListCount - Rows));
            FillList();
            ShowChosen();
        }

        static string Day(DateTime when)
        {
            string day = when.Date == DateTime.Today ? "Today" : when.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : when.ToString(when.Year == DateTime.Today.Year ? "MMM d" : "MMM d, yyyy");
            return day + ", " + when.ToShortTimeString();
        }

        void FillList()
        {
            for (int i = 0; i < Rows; i++)
            {
                int index = firstRow + i;
                ListRow row = rows[i];
                // Asking the row does not work, because it says no while its page is hidden.
                row.Visible = index < ListCount;
                if (index >= ListCount) continue;
                if (showsBackups)
                {
                    SaveBackup backup = backups[index];
                    row.Text = Day(backup.When);
                    row.More = backup.Automatic ? "Made by itself" : "Made by you, or before a change";
                    row.Side = Disk.Show(backup.Size);
                }
                else
                {
                    SaveFile save = saves[index];
                    row.Text = save.Kind;
                    row.More = "Saved " + Day(save.When);
                    row.Side = Disk.Show(save.Size);
                }
                row.Chosen = index == chosenRow;
                row.Invalidate();
            }
        }

        void Choose(int index)
        {
            if (index == chosenRow || index >= ListCount) return;
            chosenRow = index;
            for (int i = 0; i < Rows; i++)
            {
                rows[i].Chosen = firstRow + i == chosenRow;
                rows[i].Invalidate();
            }
            ShowChosen();
        }

        void ShowChosen()
        {
            bool any = chosenRow < ListCount;
            string kept = "The launcher backs up your saves after you play. The last " + Saves.KeptAutomatic + " are kept, and all that you make yourself.";
            if (showsBackups)
            {
                detail.Head = "Backups";
                detail.Body = kept;
                if (any)
                {
                    detail.Head = Day(backups[chosenRow].When);
                    try { detail.Body = "Has " + Saves.Describe(Saves.NamesIn(backups[chosenRow].File)) + ". Restoring puts all of them back. Newer saves with other names stay, and what you have now is backed up first."; }
                    catch (Exception) { detail.Body = "This backup cannot be read."; }
                }
                else detail.Body = "There are none yet. " + kept;
            }
            else
            {
                detail.Head = any ? saves[chosenRow].Kind : "No saves yet";
                detail.Body = any ? saves[chosenRow].Name + "\n" + kept : "They show up here once you save in the game. You can also import one that somebody shared.";
            }
            saveButtons[0].Text = showsBackups ? "Restore" : "Restore a backup";
            saveButtons[0].Visible = showsBackups ? any : backups.Count > 0;
            saveButtons[1].Visible = saveButtons[2].Visible = any && !showsBackups;
            listButtons[0].Text = showsBackups ? "Back to saves" : "Import a save";
            foreach (FlatButton button in saveButtons) button.Enabled = !savesBusy;
            foreach (FlatButton button in listButtons) button.Enabled = !savesBusy;
            detail.Invalidate();
        }

        void ShowBackups(bool wanted)
        {
            showsBackups = wanted;
            firstRow = chosenRow = 0;
            LoadSaves();
            FocusPage();
        }

        // Off the window's thread, because a franchise takes a moment to pack.
        void WithSaves(string doing, string done, MethodInvoker work)
        {
            if (savesBusy) return;
            savesBusy = true;
            status.Text = doing;
            ShowChosen();
            InBackground(delegate { work(); return null; }, delegate(object nothing, Exception error)
            {
                savesBusy = false;
                LoadSaves();
                status.Text = error == null ? done : "That did not work.";
                FocusPage();
                if (error != null) Problem(error.Message);
            });
        }

        bool Sure(string question) { return Sure(question, "Yes", "No"); }
        bool Sure(string question, string yes, string no) { return Open(new Ask(question, yes, no)) == DialogResult.Yes; }

        void BackUpNow()
        {
            if (saves.Count == 0) { status.Text = "There are no saves to back up yet."; return; }
            WithSaves("Backing up your saves...", "Your saves are backed up.", delegate { Saves.Backup(false); });
        }

        void OnFirstButton()
        {
            if (showsBackups) { ShowBackups(false); return; }
            string file;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose a save that was shared from this launcher";
                dialog.Filter = "Shared saves (*.zip)|*.zip";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                file = dialog.FileName;
            }
            List<string> names;
            try { names = Saves.NamesIn(file); }
            catch (Exception error) { Problem("That file cannot be imported.\n\n" + error.Message); return; }
            int same = names.FindAll(delegate(string name) { return saves.Exists(delegate(SaveFile save) { return string.Equals(save.Name, name, StringComparison.OrdinalIgnoreCase); }); }).Count;
            if (!Sure("Import " + Saves.Describe(names) + "?\n\n" + (same > 0 ? "It replaces a save of yours with the same name. " : "") + "Your saves are backed up first.")) return;
            WithSaves("Importing...", "Imported " + Saves.Describe(names) + ".", delegate { Saves.Restore(file); });
        }

        void OnRestoreButton()
        {
            if (!showsBackups) { ShowBackups(true); return; }
            SaveBackup backup = backups[chosenRow];
            if (!Sure("Put back the saves from " + Day(backup.When) + "?\n\nThey replace the ones with the same names. What you have now is backed up first.")) return;
            WithSaves("Restoring...", "Your saves from " + Day(backup.When) + " are back.", delegate { Saves.Restore(backup.File); });
        }

        void ShareSave()
        {
            SaveFile save = saves[chosenRow];
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Where should the shared save go?";
                dialog.Filter = "Shared saves (*.zip)|*.zip";
                dialog.FileName = save.Name + ".zip";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string file = dialog.FileName;
                WithSaves("Packing the save...", "Done. Send " + Path.GetFileName(file) + " to a friend. They import it on this page.", delegate { Saves.Share(save.Name, file); });
            }
        }

        void DeleteSave()
        {
            SaveFile save = saves[chosenRow];
            if (!Sure("Delete this " + save.Kind.ToLowerInvariant() + " from " + Day(save.When) + "?\n\nAll your saves are backed up first, so you can get it back.")) return;
            WithSaves("Deleting...", "The " + save.Kind.ToLowerInvariant() + " is deleted. A backup has it.", delegate { Saves.Delete(save.Name); });
        }

        // After a game, without a question. A problem must not get in the way.
        void BackUpQuietly()
        {
            InBackground(delegate { return Saves.Backup(true); }, delegate(object made, Exception error)
            {
                if (error != null && job == null) status.Text = "Your saves could not be backed up: " + error.Message;
                if (page == Page.Saves) LoadSaves();
            });
        }

        List<Leftover> leftovers;

        void OpenSpace()
        {
            leftovers = null;
            FillSpace();
            Go(Page.Space);
            InBackground(delegate { return Disk.All(); }, delegate(object found, Exception error)
            {
                leftovers = (List<Leftover>)found;
                FillSpace();
                if (page == Page.Space) FocusPage();
                if (error != null) Problem(error.Message);
            });
        }

        void FillSpace()
        {
            while (spacePage.Controls.Count > 0) spacePage.Controls[0].Dispose();
            const float gap = Tile.Space * 2;
            float high = leftovers == null || leftovers.Count < 5 ? 97 : (430 - (leftovers.Count - 1) * gap) / leftovers.Count;
            if (leftovers == null)
            {
                Requirement wait = new Requirement();
                wait.Name = "Free up space";
                wait.Detail = "Looking for what can go...";
                wait.Plain = true;
                RequirementRow only = new RequirementRow(wait, "", Theme.Px(Art.PageWidth), Theme.Px(high), null);
                only.Location = new Point(Theme.Px(Tile.Space), Theme.Px(Tile.Space));
                spacePage.Controls.Add(only);
            }
            else
                for (int i = 0; i < leftovers.Count; i++)
                {
                    Leftover one = leftovers[i];
                    Requirement line = new Requirement();
                    line.Name = one.Name + ": " + Disk.Show(one.Size);
                    line.Detail = one.Detail;
                    line.Plain = true;
                    RequirementRow row = new RequirementRow(line, one.Size > 0 ? "Remove" : "", Theme.Px(Art.PageWidth), Theme.Px(high), delegate { Guard(delegate { RemoveLeftover(one); }); });
                    row.Location = new Point(Theme.Px(Tile.Space), Theme.Px(Tile.Space + i * (high + gap)));
                    spacePage.Controls.Add(row);
                }
            AddButton(spacePage, "Back", Tile.Space, Tile.Space + Art.PageHeight - 44, 130, delegate { Press(Keys.Escape); });
        }

        void RemoveLeftover(Leftover one)
        {
            if (job != null || updating) { Problem("Wait until the game is closed or built, then try again."); return; }
            if (!Sure("Remove " + Disk.Show(one.Size) + " of " + one.Name.ToLowerInvariant() + "?\n\n" + one.Detail + " This cannot be undone.")) return;
            status.Text = "Removing...";
            leftovers = null;
            FillSpace();
            InBackground(delegate { return Disk.Remove(one); }, delegate(object gone, Exception error)
            {
                // The page shows what is left.
                OpenSpace();
                Recheck();
            });
        }

        // The project's files again from GitHub, and the game built from nothing.
        void Repair()
        {
            if (job != null || updating || !known) return;
            if (Project.IsGameRunning()) { Problem("Close the game first, then try again."); return; }
            // Here the files can be newer than any release.
            bool own = Directory.Exists(Project.At("release")), keep = own || Updater.IsManaged;
            if (!Sure((own ? "This folder makes the releases, so its files stay as they are. Only the game is built again."
                           : keep ? "RecompLauncher keeps the files up to date, so they stay as they are. Only the game is built again."
                           : "This gets the files of version " + Updater.CurrentText + " again and builds the game from the start. It takes about as long as the first time.") +
                      "\n\nYour ISO, saves and settings stay. Go on?")) return;
            bool toolsToo = Toolchain.HasOwn() && Sure("Get the build tools again too?\n\nThat is about 450 MB. Choose Yes if building keeps failing, or No to keep them.");
            updating = true;
            repairing = true;
            ShowState();
            InBackground(delegate
            {
                Saves.Backup(true);
                if (!keep) Updater.Install(Updater.FindInstalled());
                foreach (string folder in new string[] { Project.At("out", "build"), Project.At("generated"), toolsToo ? Project.At("toolchain", "build") : "" })
                    if (folder != "" && Directory.Exists(folder)) Directory.Delete(folder, true);
                // Without these, the next build makes the game's code again too.
                foreach (string file in new string[] { Project.At("out", "built-from.txt"), Project.At("out", "configured-for.txt"), Project.At("out", "decoded-from.txt") })
                    if (File.Exists(file)) File.Delete(file);
                return null;
            }, delegate(object nothing, Exception error)
            {
                updating = repairing = false;
                if (error == null && !keep) { Program.Rebuild(); Close(); return; }
                ShowState();
                Recheck();
                if (error != null) Problem("The repair did not work.\n\n" + error.Message);
                else Go(Page.Home);
            });
        }

        bool repairing;
    }
}
