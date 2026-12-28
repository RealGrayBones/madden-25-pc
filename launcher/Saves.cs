// The game's saves: lists them, keeps backups, and puts one save into a zip to share. C# 5 only, like the rest.
// Nothing is replaced or deleted without a backup of all saves first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Madden25
{
    class SaveFile
    {
        public string Name, Kind;
        public DateTime When;
        public long Size;
    }

    class SaveBackup
    {
        public string File;
        public DateTime When;
        public int Number;  // Of several in one second
        public bool Automatic;
        public long Size;
    }

    static class Saves
    {
        const string Title = "454109C1", Content = Title + "/00000001/", Headers = Title + "/Headers/00000001/";
        // What the engine calls the player when nobody signed in.
        const string Player = "B13EBABEBABEBABE";
        const string Info = "info.txt";
        const string Part = @"[A-Za-z0-9_][A-Za-z0-9_ .\-]{0,80}";
        const long MaxSize = 256L * 1024 * 1024;
        public const int KeptAutomatic = 10;

        static string Folder { get { return Project.At("backup", "saves"); } }

        // The folder that holds the title's folder.
        static string Root
        {
            get
            {
                string user = Project.At("user");
                if (Directory.Exists(user))
                    foreach (string folder in Directory.GetDirectories(user))
                        if (Regex.IsMatch(Path.GetFileName(folder), "^[0-9A-Fa-f]{16}$") && Directory.Exists(Path.Combine(folder, Title))) return folder;
                return Path.Combine(user, Player);
            }
        }

        static string PathOf(string entry) { return Path.Combine(Root, entry.Replace('/', Path.DirectorySeparatorChar)); }

        public static string FolderToShow { get { string folder = PathOf(Content.TrimEnd('/')); return Directory.Exists(folder) ? folder : Project.At("user"); } }

        static string KindOf(string name)
        {
            string word = name.Split('-')[0].ToUpperInvariant();
            if (word == "CAREER") return "Franchise";
            return word.Length < 2 ? name : word.Substring(0, 1) + word.Substring(1).ToLowerInvariant();
        }

        // Newest first
        public static List<SaveFile> List()
        {
            List<SaveFile> saves = new List<SaveFile>();
            string content = PathOf(Content);
            if (!Directory.Exists(content)) return saves;
            foreach (string folder in Directory.GetDirectories(content))
            {
                SaveFile save = new SaveFile();
                save.Name = Path.GetFileName(folder);
                save.Kind = KindOf(save.Name);
                foreach (string file in Directory.GetFiles(folder))
                {
                    FileInfo info = new FileInfo(file);
                    save.Size += info.Length;
                    if (info.LastWriteTime > save.When) save.When = info.LastWriteTime;
                }
                if (save.Size > 0) saves.Add(save);
            }
            saves.Sort(delegate(SaveFile a, SaveFile b) { return b.When.CompareTo(a.When); });
            return saves;
        }

        // The files of one save, or of all with null, by their name in a zip.
        static SortedDictionary<string, string> FilesOf(string only)
        {
            SortedDictionary<string, string> files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (SaveFile save in List())
            {
                if (only != null && save.Name != only) continue;
                foreach (string file in Directory.GetFiles(PathOf(Content + save.Name))) files[Content + save.Name + "/" + Path.GetFileName(file)] = file;
                string header = PathOf(Headers + save.Name + ".header");
                if (File.Exists(header)) files[Headers + save.Name + ".header"] = header;
            }
            return files;
        }

        // Changes when any save does.
        static string Fingerprint(SortedDictionary<string, string> files)
        {
            List<string> lines = new List<string>();
            foreach (KeyValuePair<string, string> file in files) lines.Add(file.Key + " " + Project.Hash(file.Value));
            return string.Join("\n", lines.ToArray());
        }

        static void WriteZip(string path, SortedDictionary<string, string> files, string info)
        {
            string unfinished = path + ".new";
            try
            {
                using (FileStream stream = new FileStream(unfinished, FileMode.Create))
                using (ZipArchive zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    using (StreamWriter text = new StreamWriter(zip.CreateEntry(Info).Open())) text.Write(info);
                    foreach (KeyValuePair<string, string> file in files)
                    {
                        ZipArchiveEntry entry = zip.CreateEntry(file.Key);
                        entry.LastWriteTime = File.GetLastWriteTime(file.Value);
                        using (FileStream from = new FileStream(file.Value, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (Stream to = entry.Open()) from.CopyTo(to);
                    }
                }
                // Reads it back, because a backup that cannot be read is none.
                if (Read(unfinished).Count != files.Count) throw new InvalidDataException("The zip is not complete.");
                if (File.Exists(path)) File.Delete(path);
                File.Move(unfinished, path);
            }
            finally { if (File.Exists(unfinished)) File.Delete(unfinished); }
        }

        // Newest first
        public static List<SaveBackup> Backups()
        {
            List<SaveBackup> backups = new List<SaveBackup>();
            if (!Directory.Exists(Folder)) return backups;
            foreach (string file in Directory.GetFiles(Folder, "*.zip"))
            {
                Match match = Regex.Match(Path.GetFileName(file), @"^(\d{8}-\d{6})(-\d{1,4})?(-auto)?\.zip$");
                DateTime when;
                if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out when)) continue;
                SaveBackup backup = new SaveBackup();
                backup.File = file;
                backup.When = when;
                backup.Number = match.Groups[2].Success ? int.Parse(match.Groups[2].Value.Substring(1), CultureInfo.InvariantCulture) : 1;
                backup.Automatic = match.Groups[3].Success;
                backup.Size = new FileInfo(file).Length;
                backups.Add(backup);
            }
            backups.Sort(delegate(SaveBackup a, SaveBackup b) { return a.When != b.When ? b.When.CompareTo(a.When) : b.Number.CompareTo(a.Number); });
            return backups;
        }

        // Puts all saves into a new zip. Returns false when there are none, or for an automatic one, when nothing changed
        // since the last. Only automatic ones are ever removed, the oldest first.
        public static bool Backup(bool automatic)
        {
            SortedDictionary<string, string> files = FilesOf(null);
            if (files.Count == 0) return false;
            string print = Fingerprint(files);
            List<SaveBackup> before = Backups();
            if (automatic && before.Count > 0 && ReadInfo(before[0].File) == print) return false;
            Directory.CreateDirectory(Folder);
            string name = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), end = automatic ? "-auto.zip" : ".zip";
            int number = 1;
            while (Directory.GetFiles(Folder, name + (number == 1 ? "" : "-" + number) + "*.zip").Length > 0) number++;
            string path = Path.Combine(Folder, name + (number == 1 ? "" : "-" + number) + end);
            WriteZip(path, files, print);
            int kept = 0;
            foreach (SaveBackup backup in Backups())
                if (backup.Automatic && ++kept > KeptAutomatic) File.Delete(backup.File);
            return true;
        }

        static string ReadInfo(string path)
        {
            try
            {
                using (ZipArchive zip = OpenZip(path))
                {
                    ZipArchiveEntry entry = zip.GetEntry(Info);
                    if (entry == null) return "";
                    using (StreamReader text = new StreamReader(entry.Open())) return text.ReadToEnd();
                }
            }
            catch (Exception) { return ""; }
        }

        static ZipArchive OpenZip(string path)
        {
            return new ZipArchive(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite), ZipArchiveMode.Read);
        }

        class Item
        {
            public byte[] Data;
            public DateTime When;
        }

        // The files of a backup or a shared save. Refuses a zip with anything else in it, because it can come from someone else.
        static Dictionary<string, Item> Read(string path)
        {
            Dictionary<string, Item> files = new Dictionary<string, Item>(StringComparer.Ordinal);
            long total = 0;
            using (ZipArchive zip = OpenZip(path))
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName;
                    if (name == Info || name.EndsWith("/", StringComparison.Ordinal)) continue;
                    if (!Regex.IsMatch(name, "^" + Content + Part + "/" + Part + "$") && !Regex.IsMatch(name, "^" + Headers + Part + @"\.header$") || name.Contains(".."))
                        throw new InvalidDataException("This zip is not a save that was shared from this launcher.");
                    Item item = new Item();
                    item.When = entry.LastWriteTime.LocalDateTime;
                    using (Stream from = entry.Open())
                    using (MemoryStream to = new MemoryStream())
                    {
                        byte[] part = new byte[65536];
                        int got;
                        while ((got = from.Read(part, 0, part.Length)) > 0)
                        {
                            total += got;
                            if (total > MaxSize) throw new InvalidDataException("This zip is too large for a save.");
                            to.Write(part, 0, got);
                        }
                        item.Data = to.ToArray();
                    }
                    files[name] = item;
                }
            return files;
        }

        static string SaveOf(string entry)
        {
            return entry.StartsWith(Headers, StringComparison.Ordinal) ? entry.Substring(Headers.Length, entry.Length - Headers.Length - ".header".Length)
                                                                       : entry.Substring(Content.Length).Split('/')[0];
        }

        // The names of the saves in a zip
        public static List<string> NamesIn(string path)
        {
            List<string> names = new List<string>();
            foreach (string entry in Read(path).Keys)
                if (entry.StartsWith(Content, StringComparison.Ordinal) && !names.Contains(SaveOf(entry))) names.Add(SaveOf(entry));
            names.Sort(StringComparer.Ordinal);
            if (names.Count == 0) throw new InvalidDataException("There is no save in this zip.");
            return names;
        }

        // For a player to read: "2 franchises, 1 profile"
        public static string Describe(List<string> names)
        {
            SortedDictionary<string, int> kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (string name in names)
            {
                int before;
                kinds.TryGetValue(KindOf(name), out before);
                kinds[KindOf(name)] = before + 1;
            }
            List<string> words = new List<string>();
            foreach (KeyValuePair<string, int> kind in kinds) words.Add(kind.Value + " " + kind.Key.ToLowerInvariant() + (kind.Value == 1 ? "" : "s"));
            return string.Join(", ", words.ToArray());
        }

        static void NeedsClosedGame()
        {
            if (Project.IsGameRunning()) throw new InvalidOperationException("Close the game first.");
        }

        // Puts the saves of a zip in their places. Saves that are not in it stay.
        public static void Restore(string path)
        {
            NeedsClosedGame();
            Dictionary<string, Item> files = Read(path);
            NamesIn(path);
            Backup(false);
            foreach (KeyValuePair<string, Item> file in files)
            {
                string target = PathOf(file.Key), unfinished = target + ".new";
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.WriteAllBytes(unfinished, file.Value.Data);
                File.SetLastWriteTime(unfinished, file.Value.When);
                // In one step, so that a save is never half there.
                if (File.Exists(target)) File.Replace(unfinished, target, null);
                else File.Move(unfinished, target);
            }
        }

        const string RosterKind = "ROSTER-", ModKind = "ROSTER-MOD";

        // The newest roster that the player saved in the game, not one with a mod in it. Null without one.
        public static string OwnRoster()
        {
            foreach (SaveFile save in List())
                if (save.Name.StartsWith(RosterKind, StringComparison.OrdinalIgnoreCase) && !save.Name.StartsWith(ModKind, StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(RosterFile(save.Name)) && File.Exists(PathOf(Headers + save.Name + ".header"))) return save.Name;
            return null;
        }

        public static string RosterFile(string name) { return PathOf(Content + name + "/" + name); }

        // The name of the save for a pack. The game shows it in its list of rosters.
        public static string RosterNameFor(string pack)
        {
            string word = Regex.Replace(pack, "[^A-Za-z0-9]+", "_").Trim('_');
            if (word.Length > 20) word = word.Substring(0, 20).Trim('_');
            return ModKind + "_" + (word == "" ? "Roster" : word);
        }

        // A roster with a mod in it, beside the player's own ones. One of the same name is replaced, after a backup.
        public static void AddRoster(string name, string from, byte[] data)
        {
            NeedsClosedGame();
            byte[] header = File.ReadAllBytes(PathOf(Headers + from + ".header"));
            // Twice the name: in 128 letters of 16 bits from byte 8 on, and in 42 of 8 bits from byte 264 on.
            if (header.Length < 306 || name.Length > 41) throw new InvalidDataException("The roster has an unexpected header.");
            Array.Clear(header, 8, 256);
            Array.Clear(header, 264, 42);
            System.Text.Encoding.BigEndianUnicode.GetBytes(name, 0, name.Length, header, 8);
            System.Text.Encoding.ASCII.GetBytes(name, 0, name.Length, header, 264);
            Backup(false);
            string folder = PathOf(Content + name), picture = Path.Combine(PathOf(Content + from), "__thumbnail.png");
            Directory.CreateDirectory(folder);
            if (File.Exists(picture)) File.Copy(picture, Path.Combine(folder, "__thumbnail.png"), true);
            Put(PathOf(Headers + name + ".header"), header);
            Put(RosterFile(name), data);
        }

        // In one step, so that a save is never half there.
        static void Put(string target, byte[] data)
        {
            string unfinished = target + ".new";
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.WriteAllBytes(unfinished, data);
            if (File.Exists(target)) File.Replace(unfinished, target, null);
            else File.Move(unfinished, target);
        }

        public static void Share(string name, string path)
        {
            SortedDictionary<string, string> files = FilesOf(name);
            if (files.Count == 0) throw new FileNotFoundException("This save is not there any more.");
            WriteZip(path, files, "A save of Madden NFL 25, shared from the PC port's launcher. Open the launcher, Saves, Import.");
        }

        public static void Delete(string name)
        {
            NeedsClosedGame();
            if (!Regex.IsMatch(name, "^" + Part + "$") || name.Contains("..")) throw new ArgumentException("This save has an unexpected name.");
            if (!Backup(false)) return;
            Directory.Delete(PathOf(Content + name), true);
            string header = PathOf(Headers + name + ".header");
            if (File.Exists(header)) File.Delete(header);
        }
    }
}
