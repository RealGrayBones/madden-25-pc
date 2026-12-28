// The page with the player's packs.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Madden25
{
    // Lines of a list of any length, of which some are in view.
    class RowList
    {
        readonly ListRow[] rows;
        int first, count;
        public int Chosen;
        public Action<ListRow, int> Fill;
        public event MethodInvoker Changed;

        public RowList(int visible)
        {
            rows = new ListRow[visible];
            for (int i = 0; i < visible; i++)
            {
                int index = i;
                ListRow row = rows[i] = new ListRow();
                row.GotFocus += delegate { Choose(first + index); };
                row.Click += delegate { Choose(first + index); };
                row.MouseWheel += OnWheel;
            }
        }

        public ListRow[] Rows { get { return rows; } }

        public void OnWheel(object sender, MouseEventArgs e) { Scroll(e.Delta > 0 ? -1 : 1); }

        public void Show(int count)
        {
            this.count = count;
            Chosen = Math.Max(0, Math.Min(Chosen, count - 1));
            first = Math.Max(0, Math.Min(first, count - rows.Length));
            if (Chosen < first) first = Chosen;
            if (Chosen >= first + rows.Length) first = Chosen - rows.Length + 1;
            Draw();
            if (Changed != null) Changed();
        }

        void Draw()
        {
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i].Visible = first + i < count;
                if (first + i >= count) continue;
                Fill(rows[i], first + i);
                rows[i].Chosen = first + i == Chosen;
                rows[i].Invalidate();
            }
        }

        void Choose(int index)
        {
            if (index == Chosen || index >= count) return;
            Chosen = index;
            Draw();
            if (Changed != null) Changed();
        }

        bool Scroll(int by)
        {
            int to = Math.Max(0, Math.Min(first + by, count - rows.Length));
            if (to == first) return false;
            first = to;
            Draw();
            return true;
        }

        // Up and down at the end of the list bring the next line into view.
        public bool Takes(Control at, Keys key)
        {
            int row = Array.IndexOf(rows, at as ListRow);
            if (row < 0 || key != Keys.Down && key != Keys.Up || row != (key == Keys.Down ? rows.Length - 1 : 0) || !Scroll(key == Keys.Down ? 1 : -1)) return false;
            Choose(first + row);
            return true;
        }
    }

    partial class LauncherForm
    {
        const string ModdingGuide = "https://github.com/RealGrayBones/madden-25-pc/blob/main/MODDING.md";
        readonly Sheet modsPage = new Sheet();
        readonly RowList packList = new RowList(5);
        readonly DetailCard packCard = new DetailCard("mods");
        List<TexturePack> packs = new List<TexturePack>();
        FlatButton[] packButtons, modButtons;
        bool modsBusy;

        void BuildMods()
        {
            const float gap = Tile.Space * 2, half = (Art.PageWidth - gap) / 2, note = 44, top = note + gap;
            const float high = (Art.PageHeight - top - 44) / 5 - gap;
            Sheet about = new Sheet();
            about.Dark = true;
            Place(about, Tile.Space, Tile.Space, Art.PageWidth, note);
            Caption text = MakeCaption("Work in progress: textures work, and rosters are new. Find and share packs in the mod sharing channel on our Discord.",
                                       14, Theme.Text, 16, 4, Art.PageWidth - 170, note - 8);
            text.OnPanel = true;
            about.Controls.Add(text);
            modsPage.Controls.Add(about);
            FlatButton join = AddButton(modsPage, "Discord", 0, 0, 10, delegate { Process.Start(DiscordPage); });
            Place(join, Tile.Space + Art.PageWidth - 140, Tile.Space, 140, note);
            join.BringToFront();
            for (int i = 0; i < packList.Rows.Length; i++)
            {
                Place(packList.Rows[i], 0, top + i * (high + gap), half + gap, high + gap);
                modsPage.Controls.Add(packList.Rows[i]);
            }
            modsPage.MouseWheel += packList.OnWheel;
            packList.Fill = delegate(ListRow row, int index)
            {
                TexturePack pack = packs[index];
                row.Text = pack.Name;
                row.More = (pack.HasRoster ? "Roster, " : "") + (pack.HasRoster && pack.Textures.Count == 0 ? "" : pack.Textures.Count + (pack.Textures.Count == 1 ? " texture, " : " textures, ")) + Disk.Show(pack.Size);
                row.Side = pack.On ? "On" : "Off";
            };
            packList.Changed += ShowPack;
            packCard.Dark = true;
            Place(packCard, half + gap + Tile.Space, Tile.Space + top, half, Art.PageHeight - top);
            modsPage.Controls.Add(packCard);
            float part = (half - 3 * gap) / 4, y = Tile.Space + top + packList.Rows.Length * (high + gap);
            modButtons = new FlatButton[]
            {
                AddButton(modsPage, "Import", 0, 0, 10, ImportPack),
                AddButton(modsPage, "Open folder", 0, 0, 10, delegate
                {
                    Directory.CreateDirectory(Mods.OnFolder);
                    Process.Start("explorer.exe", "\"" + Mods.OnFolder + "\"");
                }),
                AddButton(modsPage, "Make a pack", 0, 0, 10, SaveTextures),
                AddButton(modsPage, "Guide", 0, 0, 10, delegate { Process.Start(ModdingGuide); })
            };
            for (int i = 0; i < modButtons.Length; i++) Place(modButtons[i], Tile.Space + i * (part + gap), y, part, 44);
            packButtons = new FlatButton[]
            {
                AddButton(packCard, "Turn off", 24, (int)(Art.PageHeight - top) - 68, 150, TurnPack), AddButton(packCard, "Delete", 184, (int)(Art.PageHeight - top) - 68, 110, DeletePack),
                AddButton(packCard, "Make roster", 304, (int)(Art.PageHeight - top) - 68, 140, MakeRoster)
            };
        }

        // The packs come first, not the button to Discord above them.
        void FocusMods()
        {
            foreach (ListRow row in packList.Rows)
                if (row.Visible && row.Chosen) { row.Focus(); return; }
            modButtons[0].Focus();
        }

        void LoadMods()
        {
            string chosen = packList.Chosen < packs.Count ? packs[packList.Chosen].Name : null;
            try { packs = Mods.List(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            int at = packs.FindIndex(delegate(TexturePack pack) { return pack.Name == chosen; });
            if (at >= 0) packList.Chosen = at;
            packList.Show(packs.Count);
        }

        void ShowPack()
        {
            bool any = packList.Chosen < packs.Count;
            if (any)
            {
                TexturePack pack = packs[packList.Chosen];
                int shared;
                TexturePack winner = Mods.Winner(pack, packs, out shared);
                packCard.Head = pack.Name;
                packCard.Body = pack.About != "" ? pack.About + "\n" : "";
                if (pack.Problem != null) packCard.Body = (pack.Problems == 1 ? "One file does not work. " : pack.Problems + " files do not work. ") + pack.Problem + ".";
                else if (winner != null) packCard.Body += shared + " of its textures are also in " + winner.Name + ", which goes first by name.";
                else if (pack.HasRoster) packCard.Body += "Make roster puts its changes into a copy of your roster. Then load " + Saves.RosterNameFor(pack.Name) + " in the game.";
                else if (pack.Textures.Count == 0) packCard.Body += "This folder has nothing for the game.";
                else if (pack.About == "") packCard.Body += (pack.On ? "The game shows it the next time it starts." : "It is off. The game shows its own pictures.") +
                                                                (pack.Preview == null ? "\nFor a picture here, put a preview.jpg in its folder." : "");
                packButtons[0].Text = pack.On ? "Turn off" : "Turn on";
                packCard.Show(pack.Preview);
            }
            else
            {
                packCard.Head = "No packs yet";
                packCard.Body = "A pack changes how uniforms, helmets, fields and logos look, or who plays for a team. Import a zip that somebody made, or make your own.";
                packCard.Show(null);
            }
            foreach (FlatButton button in packButtons) { button.Visible = any; button.Enabled = !modsBusy; }
            packButtons[2].Visible = any && packs[packList.Chosen].HasRoster;
            foreach (FlatButton button in modButtons) button.Enabled = !modsBusy;
            packCard.Invalidate();
        }

        // Off the window's thread, because a pack can be large.
        void WithMods(string doing, string done, MethodInvoker work)
        {
            if (modsBusy) return;
            modsBusy = true;
            status.Text = doing;
            ShowPack();
            InBackground(delegate { work(); return null; }, delegate(object nothing, Exception error)
            {
                modsBusy = false;
                LoadMods();
                status.Text = error == null ? done : "That did not work.";
                if (page == Page.Mods) FocusPage();
                if (error != null) Problem(error.Message);
            });
        }

        void ImportPack()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Choose a pack";
                dialog.Filter = "Packs (*.zip)|*.zip";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string file = dialog.FileName;
                WithMods("Importing the pack...", "The pack is on. Textures show the next time the game starts.", delegate { Mods.Import(file); });
            }
        }

        void TurnPack()
        {
            TexturePack pack = packs[packList.Chosen];
            Mods.Turn(pack, !pack.On);
            LoadMods();
            status.Text = pack.Name + (pack.On ? " is off." : " is on.") + " You see it the next time the game starts.";
        }

        void MakeRoster()
        {
            TexturePack pack = packs[packList.Chosen];
            WithMods("Making the roster...", "Load " + Saves.RosterNameFor(pack.Name) + " in the game. Your own roster is unchanged.", delegate { Mods.MakeRoster(pack); });
        }

        void DeletePack()
        {
            TexturePack pack = packs[packList.Chosen];
            if (!Sure("Delete the pack \"" + pack.Name + "\"?\n\nThis cannot be undone. Turn it off instead to keep it.")) return;
            WithMods("Deleting the pack...", "The pack is deleted.", delegate { Mods.Delete(pack); });
        }

        void SaveTextures()
        {
            if (job != null || updating || !known) return;
            if (!upToDate || !IsUsable(iso)) { Problem("Build the game first, on the first page."); return; }
            if (Project.IsGameRunning()) { Problem("The game is already running."); return; }
            if (!Sure("To make a pack, you need the game's own textures to paint on.\n\nThe game starts now and saves each one that you see in mods\\saved-textures. It stutters while it does that, " +
                      "so just show the teams that you want to change and quit.\n\nThe guide on this page explains the rest.\n\n" +
                      "The saved ones belong to the game's makers, so do not share them. Start now?")) return;
            try { Mods.ListPlayers(); }
            catch (InvalidDataException) { }  // Only pictures then
            StartGame(true);
            ShowState();
        }
    }
}
