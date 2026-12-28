// What can be removed to free up space. Only folders of this project, and only what can be made or downloaded again.
using System;
using System.Collections.Generic;
using System.IO;

namespace Madden25
{
    class Leftover
    {
        public string Name, Detail;
        public Func<List<string>> Find;  // The files to remove
        public long Size;
    }

    static class Disk
    {
        const int KeptRuns = 10;

        public static List<Leftover> All()
        {
            List<Leftover> all = new List<Leftover>();
            Add(all, "Old logs", "From before your last 10 games, and old reports.", OldLogs);
            Add(all, "Build leftovers", "The game still runs. The next update takes a few minutes longer.", BuildFiles);
            Add(all, "Build tools", "The game still runs. The next update downloads them again, about 450 MB.", delegate { return FilesIn(Project.At("toolchain"), null); });
            if (Directory.Exists(Mods.SavedFolder)) Add(all, "Saved textures", "The game's own, for making packs. Your texture packs stay.", delegate { return FilesIn(Mods.SavedFolder, null); });
            Add(all, "Older launcher files", "Copies from before each update. Your saves' backups stay.", OldVersions);
            foreach (Leftover one in all)
                foreach (string file in one.Find()) one.Size += SizeOf(file);
            return all;
        }

        static void Add(List<Leftover> all, string name, string detail, Func<List<string>> find)
        {
            Leftover one = new Leftover();
            one.Name = name;
            one.Detail = detail;
            one.Find = find;
            all.Add(one);
        }

        static long SizeOf(string file)
        {
            try { return new FileInfo(file).Length; }
            catch (IOException) { return 0; }
        }

        // Does not follow links to other folders.
        static List<string> FilesIn(string folder, string[] kinds)
        {
            List<string> files = new List<string>();
            if (!Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return files;
            foreach (string file in Directory.GetFiles(folder))
                if (kinds == null || Array.IndexOf(kinds, Path.GetExtension(file).ToLowerInvariant()) >= 0) files.Add(file);
            foreach (string inner in Directory.GetDirectories(folder)) files.AddRange(FilesIn(inner, kinds));
            return files;
        }

        static List<string> OldLogs()
        {
            List<string> files = new List<string>();
            if (!Directory.Exists(Project.Reports)) return files;
            string[] runs = Directory.GetDirectories(Project.Reports, "run-*"), reports = Directory.GetFiles(Project.Reports, "report-*.zip");
            Array.Sort(runs, StringComparer.Ordinal);
            Array.Sort(reports, StringComparer.Ordinal);
            for (int i = 0; i < runs.Length - KeptRuns; i++) files.AddRange(FilesIn(runs[i], null));
            for (int i = 0; i < reports.Length - 1; i++) files.Add(reports[i]);
            return files;
        }

        static List<string> BuildFiles() { return FilesIn(Project.At("out", "build"), new string[] { ".obj", ".pdb", ".ilk", ".pch" }); }

        static List<string> OldVersions()
        {
            List<string> files = new List<string>();
            if (Directory.Exists(Project.At("backup")))
                foreach (string folder in Directory.GetDirectories(Project.At("backup"), "v*")) files.AddRange(FilesIn(folder, null));
            return files;
        }

        // Returns how much went away. A file that is in use stays.
        public static long Remove(Leftover what)
        {
            long gone = 0;
            HashSet<string> folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Without this file the tools count as missing, so it goes first: half of them must never look complete.
            List<string> files = what.Find();
            files.Sort(delegate(string a, string b) { return IsReady(b).CompareTo(IsReady(a)); });
            foreach (string file in files)
            {
                long size = SizeOf(file);
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                    gone += size;
                    folders.Add(Path.GetDirectoryName(file));
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            foreach (string folder in folders) RemoveEmpty(folder);
            return gone;
        }

        static bool IsReady(string file) { return Path.GetFileName(file) == "ready.json"; }

        // The folders of the project itself stay.
        static void RemoveEmpty(string folder)
        {
            try
            {
                while (folder.Length > Project.Root.Length + 1 && Directory.Exists(folder) && Path.GetDirectoryName(folder) != Project.Root.TrimEnd(Path.DirectorySeparatorChar) &&
                       Directory.GetFileSystemEntries(folder).Length == 0)
                {
                    Directory.Delete(folder);
                    folder = Path.GetDirectoryName(folder);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        public static string Show(long size)
        {
            return size >= 1000000000 ? (size / 1e9).ToString("0.0") + " GB" : size >= 1000000 ? (size / 1000000) + " MB" : size > 0 ? Math.Max(1, size / 1000) + " KB" : "Nothing";
        }
    }
}
