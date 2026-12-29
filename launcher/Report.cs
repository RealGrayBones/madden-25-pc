// Puts what helps to find a problem into one zip. Sends nothing: the player attaches it to a report.
// Only the files named here go in, so never saves or files of the game. C# 5 only, like the rest.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Madden25
{
    static class Report
    {
        public const string IssuePage = "https://github.com/RealGrayBones/madden-25-pc/issues/new";
        // Of a longer file the start and the end are kept.
        const int KeptStart = 24 * 1024 * 1024, KeptEnd = 24 * 1024 * 1024;
        static readonly string[] RunFiles = { "madden25_001.log", "freeze.txt", "exit.txt", "arguments.txt", "frames.csv", "frames.csv.info" };
        // Parts of the memory of a game that crashed, from src\crash_snapshot.h, which makes it no larger than 32 MB.
        const string Snapshot = "crash.dmp";
        const int MostSnapshot = 64 * 1024 * 1024;

        // Returns the path of the zip.
        public static string Make(Settings settings, string more)
        {
            Directory.CreateDirectory(Project.Reports);
            string path = Path.Combine(Project.Reports, "report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            string unfinished = path + ".new";
            try
            {
                using (FileStream file = new FileStream(unfinished, FileMode.Create))
                using (ZipArchive zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    Add(zip, "info.txt", Describe(settings) + more, settings);
                    AddFile(zip, "settings.toml", Project.At("user", "settings.toml"), settings);
                    foreach (string log in Directory.GetFiles(Project.Reports, "*.log")) AddFile(zip, "build/" + Path.GetFileName(log), log, settings);
                    AddFile(zip, "build/summary.txt", Path.Combine(Project.Reports, "summary.txt"), settings);
                    AddFile(zip, "build/update-progress.txt", Path.Combine(Project.Reports, "update-progress.txt"), settings);
                    // The names hold the time. Two, because a player often starts the game again first.
                    List<string> runs = new List<string>(Directory.GetDirectories(Project.Reports, "run-*"));
                    runs.Sort(StringComparer.OrdinalIgnoreCase);
                    for (int i = runs.Count - 1; i >= 0 && i >= runs.Count - 2; i--)
                    {
                        foreach (string name in RunFiles) AddFile(zip, Path.GetFileName(runs[i]) + "/" + name, Path.Combine(runs[i], name), settings);
                        AddSnapshot(zip, Path.GetFileName(runs[i]) + "/" + Snapshot, Path.Combine(runs[i], Snapshot), settings);
                    }
                }
                File.Move(unfinished, path);
            }
            catch (Exception)
            {
                File.Delete(unfinished);
                throw;
            }
            return path;
        }

        public static bool HasSnapshot(string report)
        {
            using (ZipArchive zip = new ZipArchive(File.OpenRead(report), ZipArchiveMode.Read))
                foreach (ZipArchiveEntry entry in zip.Entries) if (entry.Name == Snapshot) return true;
            return false;
        }

        static string Describe(Settings settings)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Madden 25 PC port " + Updater.CurrentText);
            text.AppendLine("Windows: " + Windows());
            text.AppendLine("Processor: " + Hardware.Read(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") + ", " + Environment.ProcessorCount + " threads");
            for (int i = 0; i < 10; i++)
            {
                string key = Hardware.CardKey(i);
                string name = Hardware.Read(key, "DriverDesc");
                if (name != "unknown") text.AppendLine("Graphics: " + name + ", driver " + Hardware.Read(key, "DriverVersion"));
            }
            text.AppendLine("Preset: " + settings.PresetName);
            text.AppendLine("Texture packs: " + Mods.Describe());
            text.AppendLine("Resolution: " + settings.Resolution);
            text.AppendLine("Display: " + settings.Display);
            text.AppendLine("Frame rate: " + settings.FrameRate);
            text.AppendLine("VSync: " + (settings.VSync ? "on" : "off"));
            text.AppendLine("Updates: " + (settings.Beta ? "beta" : "normal"));
            return text.ToString();
        }

        static string Windows()
        {
            const string key = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            return Hardware.Read(key, "ProductName") + " " + Hardware.Read(key, "DisplayVersion") + ", build " + Hardware.Read(key, "CurrentBuildNumber");
        }

        // A file that is missing or cannot be read must not stop the report.
        static void AddFile(ZipArchive zip, string name, string path, Settings settings)
        {
            string text;
            try
            {
                if (!File.Exists(path)) return;
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (file.Length <= KeptStart + KeptEnd) text = Read(file, (int)file.Length);
                    else
                    {
                        text = Read(file, KeptStart);
                        file.Seek(-KeptEnd, SeekOrigin.End);
                        text += "\n[a part is left out here]\n" + Read(file, KeptEnd);
                    }
                }
            }
            catch (IOException e) { text = "Could not be read: " + e.Message; }
            catch (UnauthorizedAccessException e) { text = "Could not be read: " + e.Message; }
            Add(zip, name, text, settings);
        }

        static string Read(Stream file, int length)
        {
            byte[] data = new byte[length];
            int have = 0, got;
            while (have < length && (got = file.Read(data, have, length - have)) > 0) have += got;
            // Windows PowerShell writes some logs as UTF-16.
            bool wide = have > 1 && data[0] == 0xFF && data[1] == 0xFE;
            return (wide ? Encoding.Unicode : Encoding.UTF8).GetString(data, 0, have);
        }

        static void Add(ZipArchive zip, string name, string text, Settings settings)
        {
            using (StreamWriter writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false))) writer.Write(Clean(text, settings.Iso));
        }

        static void AddSnapshot(ZipArchive zip, string name, string path, Settings settings)
        {
            byte[] data;
            try
            {
                FileInfo file = new FileInfo(path);
                if (!file.Exists || file.Length > MostSnapshot) return;
                data = File.ReadAllBytes(path);
            }
            catch (IOException e) { Add(zip, name + ".txt", "Could not be read: " + e.Message, settings); return; }
            catch (UnauthorizedAccessException e) { Add(zip, name + ".txt", "Could not be read: " + e.Message, settings); return; }
            Mask(data, settings.Iso, new string[] { Environment.UserName, Environment.MachineName });
            using (Stream stream = zip.CreateEntry(name).Open()) stream.Write(data, 0, data.Length);
        }

        // Like Clean, for a file that is not text. Everything has to stay in its place, so an x takes the place of each
        // letter. A name counts inside a longer word too, because what stands next to it can be anything. Windows writes
        // text with one or two bytes for a letter, and the game with two the other way around.
        public static void Mask(byte[] data, string iso, string[] names)
        {
            List<string> folders = new List<string>();
            if (!string.IsNullOrEmpty(iso)) folders.Add(Path.GetDirectoryName(iso));
            folders.Add(Project.Root);
            folders.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            foreach (Encoding encoding in new Encoding[] { new UTF8Encoding(false), Encoding.Unicode, Encoding.BigEndianUnicode })
            {
                // The snapshot should have no environment variables, but they can hold passwords. Before the names, which are in some.
                if (encoding != Encoding.BigEndianUnicode)
                    foreach (System.Collections.DictionaryEntry variable in Environment.GetEnvironmentVariables())
                        if (((string)variable.Value).Length > 5) Mask(data, variable.Key + "=" + variable.Value, encoding);
                foreach (string folder in folders)
                {
                    string text = (folder ?? "").TrimEnd('\\', '/');
                    if (text.Length < 3) continue;  // The root of a drive says nothing.
                    Mask(data, text, encoding);
                    if (text.IndexOf('\\') >= 0) Mask(data, text.Replace('\\', '/'), encoding);
                }
                foreach (string name in names) if (name.Length > 2) Mask(data, name, encoding);
                foreach (string users in new string[] { "\\Users\\", "/Users/" }) MaskAfter(data, users, encoding);
            }
        }

        static void Mask(byte[] data, string text, Encoding encoding)
        {
            byte[] low = encoding.GetBytes(text.ToLowerInvariant()), high = encoding.GetBytes(text.ToUpperInvariant());
            if (low.Length != high.Length) high = low;
            byte[] x = encoding.GetBytes("x");
            for (int at = Find(data, low, high, 0); at >= 0; at = Find(data, low, high, at + 1))
            {
                for (int i = 0; i < low.Length; i++) data[at + i] = x[i % x.Length];
            }
        }

        // The name of a folder in Users, which can be the short form of the player's name.
        static void MaskAfter(byte[] data, string text, Encoding encoding)
        {
            byte[] low = encoding.GetBytes(text.ToLowerInvariant()), high = encoding.GetBytes(text.ToUpperInvariant()), x = encoding.GetBytes("x");
            for (int at = Find(data, low, high, 0); at >= 0; at = Find(data, low, high, at + 1))
                for (int i = at + low.Length, count = 0; i + x.Length <= data.Length && count < 64; i += x.Length, count++)
                {
                    int letter = x.Length == 1 ? data[i] : x[0] == 0 ? data[i] << 8 | data[i + 1] : data[i + 1] << 8 | data[i];
                    if (letter < ' ' || "\\/\"'<>|:*?".IndexOf((char)letter) >= 0) break;
                    Array.Copy(x, 0, data, i, x.Length);
                }
        }

        static int Find(byte[] data, byte[] low, byte[] high, int from)
        {
            for (int at = from; at <= data.Length - low.Length; at++)
            {
                if (data[at] != low[0] && data[at] != high[0]) continue;
                int same = 1;
                while (same < low.Length && (data[at + same] == low[same] || data[at + same] == high[same])) same++;
                if (same == low.Length) return at;
            }
            return -1;
        }

        // Takes out folder names of this PC, which often hold the player's own name.
        public static string Clean(string text, string iso)
        {
            if (!string.IsNullOrEmpty(iso)) text = Replace(text, Path.GetDirectoryName(iso), "<iso folder>");
            text = Replace(text, Project.Root, "<Madden 25>");
            text = Replace(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "<user>");
            text = Regex.Replace(text, @"([\\/]Users[\\/]+)[^\\/""'<>|:*?\r\n]+", "$1<user>", RegexOptions.IgnoreCase);
            foreach (string name in new string[] { Environment.UserName, Environment.MachineName })
                if (name.Length > 2) text = Regex.Replace(text, @"(?<![\p{L}\p{N}])" + Regex.Escape(name) + @"(?![\p{L}\p{N}])", "<name>", RegexOptions.IgnoreCase);
            return text;
        }

        // Tools write a folder with one, two or turned slashes.
        static string Replace(string text, string folder, string with)
        {
            if (string.IsNullOrEmpty(folder)) return text;
            folder = folder.TrimEnd('\\', '/');
            if (folder.Length < 3) return text;  // The root of a drive says nothing.
            string pattern = string.Join(@"[\\/]+", Array.ConvertAll(folder.Split('\\', '/'), new Converter<string, string>(Regex.Escape)));
            return Regex.Replace(text, pattern + @"(?![\p{L}\p{N}])", with.Replace("$", "$$"), RegexOptions.IgnoreCase);
        }
    }
}
