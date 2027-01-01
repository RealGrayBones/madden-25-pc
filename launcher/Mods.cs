// The player's packs. Each is a folder with .dds files, a roster.csv or a teams.csv in mods\textures, and the ones that are off are in
// mods\textures-off. The game reads mods\textures itself, so this works with any launcher. C# 5 only, like the rest.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Madden25
{
    class TexturePack
    {
        public string Name, Folder;
        public bool On;
        public long Size;
        // The part of a file's name that says which texture it is for
        public HashSet<string> Textures = new HashSet<string>();
        // Its changes to players and teams, or null
        public string Players, Teams;
        public bool HasRoster { get { return Players != null || Teams != null; } }
        public string Preview, About = "";
        // The first file that the game cannot use and why, and how many there are
        public string Problem;
        public int Problems;
    }

    static class Mods
    {
        const long MostBytes = 4L * 1024 * 1024 * 1024;
        const int MostFiles = 20000;
        const long MostTable = 4 * 1024 * 1024;
        public static string PlayerList { get { return Project.At("mods", "players.csv"); } }
        public static string OnFolder { get { return Project.At("mods", "textures"); } }
        public static string OffFolder { get { return Project.At("mods", "textures-off"); } }
        public static string SavedFolder { get { return Project.At("mods", "saved-textures"); } }

        // As in src\textures_core.h
        static string TextureOf(string file)
        {
            Match match = Regex.Match(Path.GetFileName(file), @"^([0-9a-f]{16}-\d{1,5}x\d{1,5}-(?:argb|dxt1|dxt3|dxt5|bc4|bc5))(?![0-9a-z]).*\.dds$", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.ToLowerInvariant() : null;
        }

        // Why the game would leave a file out, or null. The same rules as ReadFile in src\textures_core.h.
        static string Check(string file, string texture)
        {
            string[] parts = texture.Split('-'), size = parts[1].Split('x');
            string format = parts[2];
            byte[] head = new byte[148];
            using (FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int got = 0, part;
                while (got < head.Length && (part = stream.Read(head, got, head.Length - got)) > 0) got += part;
                if (got < 128 || head[0] != 'D' || head[1] != 'D' || head[2] != 'S') return "it is not a DDS file";
            }
            int height = BitConverter.ToInt32(head, 12), width = BitConverter.ToInt32(head, 16);
            int across = int.Parse(size[0]), down = int.Parse(size[1]), times = width / Math.Max(1, across);
            if (times < 1 || times > 8 || width != across * times || height != down * times || times > 1 && Math.Max(width, height) > 16384)
                return "it is " + width + " x " + height + ", but must be " + size[0] + " x " + size[1] + ", or 2 to 8 times that";
            string wanted = format == "dxt1" ? "BC1 (DXT1)" : format == "dxt3" ? "BC2 (DXT3)" : format == "dxt5" ? "BC3 (DXT5)" : format == "bc4" ? "BC4" : format == "bc5" ? "BC5" : "A8R8G8B8, without compression";
            string code = System.Text.Encoding.ASCII.GetString(head, 84, 4);
            bool right;
            if (code == "DX10")
            {
                int kind = BitConverter.ToInt32(head, 128), first = format == "dxt1" ? 70 : format == "dxt3" ? 73 : format == "dxt5" ? 76 : format == "bc4" ? 79 : format == "bc5" ? 82 : 87;
                right = kind >= first && kind <= first + (format == "argb" ? 0 : 2);
            }
            else if (format == "argb") right = (head[80] & 0x40) != 0 && BitConverter.ToInt32(head, 88) == 32 && BitConverter.ToInt32(head, 92) == 0xFF0000;
            else right = code == format.ToUpperInvariant() || format == "bc4" && (code == "BC4U" || code == "ATI1") || format == "bc5" && (code == "BC5U" || code == "ATI2");
            if (!right) return "it must be saved as " + wanted;
            string saved = Path.Combine(SavedFolder, texture + ".dds");
            int sizes = Math.Max(1, BitConverter.ToInt32(head, 28));
            if (sizes == 1 && File.Exists(saved))
                using (FileStream stream = new FileStream(saved, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader reader = new BinaryReader(stream))
                {
                    stream.Position = 28;
                    if (stream.Length > 128 && reader.ReadInt32() > 1) return "it was saved without mipmaps";
                }
            return null;
        }

        public static List<TexturePack> List()
        {
            List<TexturePack> packs = new List<TexturePack>();
            foreach (string home in new string[] { OnFolder, OffFolder })
            {
                if (!Directory.Exists(home)) continue;
                foreach (string folder in Directory.GetDirectories(home))
                {
                    TexturePack pack = new TexturePack();
                    pack.Name = Path.GetFileName(folder);
                    pack.Folder = folder;
                    pack.On = home == OnFolder;
                    string[] files = Directory.GetFiles(folder, "*", SearchOption.AllDirectories);
                    Array.Sort(files, StringComparer.Ordinal);
                    foreach (string file in files)
                    {
                        pack.Size += new FileInfo(file).Length;
                        string texture = TextureOf(file);
                        if (texture != null) pack.Textures.Add(texture);
                        string problem = texture != null ? Check(file, texture) : file.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) ? "its name does not begin like the saved one" : null;
                        if (problem != null && pack.Problems++ == 0) pack.Problem = Path.GetFileName(file) + ": " + problem;
                        string name = Path.GetFileName(file).ToLowerInvariant();
                        if (name == "preview.jpg" || name == "preview.png") pack.Preview = file;
                        if (name == RosterMod.PlayersFile) pack.Players = file;
                        if (name == RosterMod.TeamsFile) pack.Teams = file;
                        if (name == "about.txt" && new FileInfo(file).Length < 4096) pack.About = Regex.Replace(File.ReadAllText(file), @"\s+", " ").Trim();
                    }
                    packs.Add(pack);
                }
            }
            packs.Sort(delegate(TexturePack a, TexturePack b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
            return packs;
        }

        // The pack whose files the game shows where both have one: the first by name, as in src\madden25_textures.cpp.
        public static TexturePack Winner(TexturePack pack, List<TexturePack> all, out int shared)
        {
            shared = 0;
            if (!pack.On) return null;
            foreach (TexturePack other in all)
            {
                if (!other.On || other == pack || string.CompareOrdinal(other.Name, pack.Name) > 0) continue;
                foreach (string texture in pack.Textures) if (other.Textures.Contains(texture)) shared++;
                if (shared > 0) return other;
            }
            return null;
        }

        static string TextOf(string file)
        {
            if (file == null) return null;
            if (new FileInfo(file).Length > MostTable) throw new InvalidDataException(Path.GetFileName(file) + " is too large.");
            return File.ReadAllText(file);
        }

        // Puts the pack's changes into a copy of the player's roster. Returns the name of the new save.
        public static string MakeRoster(TexturePack pack)
        {
            CheckGame();
            string own = Saves.OwnRoster();
            if (own == null) throw new InvalidOperationException("Save a roster in the game once, then try again. The pack's changes go into a copy of it.");
            RosterMod.Result made = RosterMod.Apply(File.ReadAllBytes(Saves.RosterFile(own)), TextOf(pack.Players), TextOf(pack.Teams));
            string name = Saves.RosterNameFor(pack.Name);
            Saves.AddRoster(name, own, made.File);
            return name;
        }

        // For people who make a pack: all players of the own roster with their ids. False without a roster.
        public static bool ListPlayers()
        {
            string own = Saves.OwnRoster();
            if (own == null) return false;
            string list = RosterMod.List(File.ReadAllBytes(Saves.RosterFile(own)));
            Directory.CreateDirectory(Path.GetDirectoryName(PlayerList));
            // With the mark that tells a spreadsheet how the letters are stored.
            File.WriteAllText(PlayerList, list, new System.Text.UTF8Encoding(true));
            return true;
        }

        static void CheckGame()
        {
            if (Project.IsGameRunning()) throw new InvalidOperationException("Close the game first, then try again.");
        }

        public static void Turn(TexturePack pack, bool on)
        {
            CheckGame();
            string home = on ? OnFolder : OffFolder, target = Path.Combine(home, pack.Name);
            if (Directory.Exists(target)) throw new IOException("There is already a pack with this name that is " + (on ? "on" : "off") + ". Delete one of the two.");
            Directory.CreateDirectory(home);
            Directory.Move(pack.Folder, target);
        }

        public static void Delete(TexturePack pack)
        {
            CheckGame();
            Directory.Delete(pack.Folder, true);
        }

        // Takes only pictures, tables and the text about them, so a pack can never bring a program. Returns the name of the pack.
        public static string Import(string path)
        {
            CheckGame();
            string name = Regex.Replace(Path.GetFileNameWithoutExtension(path), @"[^\w .()\-]+", " ").Trim(' ', '.');
            if (name == "") name = "Texture pack";
            if (name.Length > 60) name = name.Substring(0, 60).Trim(' ', '.');
            string target = Path.Combine(OnFolder, name), unfinished = Project.At("mods", "unfinished");
            if (Directory.Exists(target) || Directory.Exists(Path.Combine(OffFolder, name)))
                throw new IOException("You already have a pack called \"" + name + "\". Delete it first to get the new one.");
            if (Directory.Exists(unfinished)) Directory.Delete(unfinished, true);
            try
            {
                int textures = 0, tables = 0, files = 0;
                long left = MostBytes;
                using (FileStream source = File.OpenRead(path))
                using (ZipArchive zip = new ZipArchive(source, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        string file = SafeName(entry.FullName);
                        if (file == null) continue;
                        bool texture = file.EndsWith(".dds", StringComparison.OrdinalIgnoreCase);
                        if (texture && TextureOf(file) == null) continue;
                        if (++files > MostFiles || entry.Length > left) throw new InvalidDataException("This pack is too large.");
                        string to = Path.Combine(unfinished, file);
                        if (File.Exists(to)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        left -= Copy(entry, to, left);
                        if (texture) textures++;
                        if (file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) tables++;
                    }
                }
                if (textures + tables == 0) throw new InvalidDataException("This zip has nothing for this game. Textures have names like 0123456789abcdef-1024x512-dxt5.dds, and rosters are a roster.csv or teams.csv.");
                Directory.CreateDirectory(OnFolder);
                Directory.Move(unfinished, target);
                return name;
            }
            finally
            {
                if (Directory.Exists(unfinished)) Directory.Delete(unfinished, true);
            }
        }

        // The size that a zip states can be wrong, so this counts for itself.
        static long Copy(ZipArchiveEntry entry, string to, long most)
        {
            long total = 0;
            byte[] part = new byte[81920];
            using (Stream from = entry.Open())
            using (FileStream file = new FileStream(to, FileMode.CreateNew))
            {
                int got;
                while ((got = from.Read(part, 0, part.Length)) > 0)
                {
                    total += got;
                    if (total > most) throw new InvalidDataException("This pack is too large.");
                    file.Write(part, 0, got);
                }
            }
            return total;
        }

        // Null for a file that does not belong into a pack or wants to go to another folder.
        static string SafeName(string name)
        {
            string[] parts = name.Replace('\\', '/').Split('/');
            string last = parts[parts.Length - 1].ToLowerInvariant();
            if (!last.EndsWith(".dds", StringComparison.Ordinal) && last != "preview.jpg" && last != "preview.png" && last != "about.txt" && last != RosterMod.PlayersFile && last != RosterMod.TeamsFile) return null;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Trim(' ', '.') == "" || parts[i].Length > 120 || parts[i].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || parts[i].IndexOf(':') >= 0) return null;
                parts[i] = parts[i].Trim(' ').TrimEnd('.');
                if (Regex.IsMatch(parts[i], @"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase)) return null;
            }
            return string.Join(Path.DirectorySeparatorChar.ToString(), parts);
        }

        // For a report
        public static string Describe()
        {
            List<string> on = new List<string>();
            try { foreach (TexturePack pack in List()) if (pack.On) on.Add(pack.Name + " (" + pack.Textures.Count + ")"); }
            catch (IOException) { return "unknown"; }
            catch (UnauthorizedAccessException) { return "unknown"; }
            return on.Count == 0 ? "none" : string.Join(", ", on.ToArray());
        }
    }
}
