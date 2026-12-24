// Puts what helps to find a problem into one zip. Sends nothing: the player attaches it to a report.
// Only the files named here go in, so never saves or anything from the game. C# 5 only, like the rest.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Madden25
{
    static class Report
    {
        public const string IssuePage = "https://github.com/RealGrayBones/madden-25-pc/issues/new";
        // Of a longer file the start and the end are kept.
        const int KeptStart = 24 * 1024 * 1024, KeptEnd = 24 * 1024 * 1024;
        static readonly string[] RunFiles = { "madden25_001.log", "freeze.txt", "exit.txt", "arguments.txt", "frames.csv", "frames.csv.info" };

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
                        foreach (string name in RunFiles) AddFile(zip, Path.GetFileName(runs[i]) + "/" + name, Path.Combine(runs[i], name), settings);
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

        static string Describe(Settings settings)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Madden 25 PC port " + Updater.CurrentText);
            text.AppendLine("Windows: " + Windows());
            text.AppendLine("Processor: " + Machine(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") + ", " + Environment.ProcessorCount + " threads");
            for (int i = 0; i < 10; i++)
            {
                string key = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\" + i.ToString("0000");
                string name = Machine(key, "DriverDesc");
                if (name != "unknown") text.AppendLine("Graphics: " + name + ", driver " + Machine(key, "DriverVersion"));
            }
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
            return Machine(key, "ProductName") + " " + Machine(key, "DisplayVersion") + ", build " + Machine(key, "CurrentBuildNumber");
        }

        static string Machine(string key, string name)
        {
            try
            {
                using (RegistryKey opened = Registry.LocalMachine.OpenSubKey(key))
                {
                    object value = opened == null ? null : opened.GetValue(name);
                    return value == null ? "unknown" : Convert.ToString(value).Trim();
                }
            }
            catch (Exception) { return "unknown"; }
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
