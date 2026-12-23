// The launcher without its window: files, settings, checks and the scripts that it runs.
// C# 5 only: the compiler that comes with Windows builds this.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Madden25
{
    static class Project
    {
        public static readonly string Root =
            Path.GetDirectoryName(Path.GetFullPath(Assembly.GetExecutingAssembly().Location));

        public static string At(params string[] parts)
        {
            string path = Root;
            foreach (string part in parts) path = Path.Combine(path, part);
            return path;
        }

        public static string GameExe { get { return At("out", "build", "win-amd64", "RelWithDebInfo", "madden25.exe"); } }
        public static string Reports { get { return At("reports"); } }

        // The same files as Get-SourceHash in tools\common.ps1. Order does not matter here.
        public static bool IsUpToDate()
        {
            string stamp = At("out", "built-from.txt");
            if (!File.Exists(GameExe) || !File.Exists(stamp)) return false;
            List<string> files = new List<string>(Directory.GetFiles(At("src")));
            files.Add(At("patches", "rexglue-v0.15.0.diff"));
            files.Add(At("CMakeLists.txt"));
            files.Add(At("CMakePresets.json"));
            files.Add(At("madden25_manifest.in"));
            List<string> now = new List<string>();
            foreach (string file in files) now.Add(Hash(file));
            List<string> built = new List<string>(File.ReadAllText(stamp).Trim().Split('-'));
            now.Sort(StringComparer.OrdinalIgnoreCase);
            built.Sort(StringComparer.OrdinalIgnoreCase);
            if (now.Count != built.Count) return false;
            for (int i = 0; i < now.Count; i++)
                if (!string.Equals(now[i], built[i], StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        static string Hash(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        public static string HashLauncher()
        {
            List<string> hashes = new List<string>();
            foreach (string file in Directory.GetFiles(At("launcher"))) hashes.Add(Path.GetFileName(file).ToLowerInvariant() + " " + Hash(file));
            hashes.Add(Hash(At("Setup.cmd")));
            hashes.Sort(StringComparer.Ordinal);
            return string.Join("\n", hashes.ToArray());
        }

        public static bool IsGameRunning()
        {
            return Process.GetProcessesByName("madden25").Length > 0;
        }
    }

    class Settings
    {
        // 4K is experimental.
        public static readonly string[] Resolutions = { "720p", "1080p", "1440p", "4K" };
        public string Resolution = "1440p";
        // Above 60 is experimental.
        public static readonly string[] FrameRates = { "30", "60", "90", "120" };
        public string FrameRate = "60";
        public string Display = "borderless";
        // Off shows more pictures than the monitor has refreshes, and can tear.
        public bool VSync = true;
        // Gets test versions too.
        public bool Beta;
        // The version whose news the player has seen, "" for a launcher that did not save it yet.
        public string Seen = "";

        public static readonly string[] Presets = { "Low", "Medium", "High", "Custom" };
        static readonly string[] PresetResolutions = { "720p", "1080p", "1440p" };
        static readonly string[] PresetRates = { "60", "60", "60" };

        // The preset that the choices match. Setting it makes the choices, except for "Custom".
        public int Preset
        {
            get
            {
                for (int i = 0; i < PresetRates.Length; i++)
                    if (Resolution == PresetResolutions[i] && FrameRate == PresetRates[i]) return i;
                return PresetRates.Length;
            }
            set
            {
                if (value >= PresetRates.Length) return;
                Resolution = PresetResolutions[value];
                FrameRate = PresetRates[value];
            }
        }
        public string Iso = "";

        static string FilePath { get { return Project.At("launcher.json"); } }

        public static Settings Load()
        {
            Settings settings = new Settings();
            // There is no older version to tell a new player about.
            if (!File.Exists(FilePath)) settings.Seen = Updater.CurrentText;
            try
            {
                Dictionary<string, object> saved =
                    new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(FilePath));
                object value;
                // Written by the first launcher.
                if (saved.TryGetValue("scale", out value))
                    settings.Resolution = Convert.ToInt32(value) == 1 ? "720p" : Convert.ToInt32(value) == 3 ? "4K" : "1440p";
                if (saved.TryGetValue("resolution", out value) && Array.IndexOf(Resolutions, Convert.ToString(value)) >= 0)
                    settings.Resolution = Convert.ToString(value);
                if (saved.TryGetValue("frame_rate", out value) && Array.IndexOf(FrameRates, Convert.ToString(value)) >= 0)
                    settings.FrameRate = Convert.ToString(value);
                if (saved.TryGetValue("vsync", out value)) settings.VSync = Convert.ToString(value) != "off";
                if (saved.TryGetValue("updates", out value)) settings.Beta = Convert.ToString(value) == "beta";
                if (saved.TryGetValue("seen_version", out value)) settings.Seen = Convert.ToString(value);
                if (saved.TryGetValue("display", out value)) settings.Display = Convert.ToString(value);
                if (saved.TryGetValue("iso", out value)) settings.Iso = Convert.ToString(value);
            }
            catch (Exception)
            {
                // No file yet, or a broken one: the defaults apply.
            }
            if (settings.Iso == "" || !File.Exists(settings.Iso))
            {
                string[] found = Directory.GetFiles(Project.Root, "*.iso");
                settings.Iso = found.Length == 1 ? found[0] : "";
            }
            return settings;
        }

        public void Save()
        {
            Dictionary<string, object> values = new Dictionary<string, object>();
            values["resolution"] = Resolution;
            values["display"] = Display;
            values["frame_rate"] = FrameRate;
            values["vsync"] = VSync ? "on" : "off";
            values["iso"] = Iso;
            values["updates"] = Beta ? "beta" : "normal";
            values["seen_version"] = Seen;
            File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(values));
        }

        public string ToGameSettings()
        {
            // The engine draws at multiples of 720p.
            // 1080p is 1.5 times the game's 720p, which has a setting of its own.
            int scale = Resolution == "4K" ? 3 : Resolution == "1440p" ? 2 : 1;
            string real = Resolution == "1080p" ? "true" : "false";
            string display = "ui.fullscreen=true,ui.fullscreen_exclusive=false";
            if (Display == "exclusive") display = "ui.fullscreen=true,ui.fullscreen_exclusive=true";
            // Sets the monitor to 1080p. The game still sees the 720p that it was made for.
            if (Display == "exclusive" && Resolution == "1080p")
                display += ",ui.resolution=1920x1080,ui.video_mode_width=1280,ui.video_mode_height=720";
            if (Display == "window")
                display = "ui.fullscreen=false," + (Resolution == "720p" ? "ui.window_width=1280,ui.window_height=720" : "ui.window_width=1920,ui.window_height=1080");
            // Pictures drawn, steps of the game and vertical blanks per second, as in kFrameRates of
            // src\madden25_menu.cpp. 0 is the game's own choice, 60.
            string rate = "fps.rate=0,fps.steps=0,gpu.vblank_rate=0";
            if (FrameRate == "30") rate = "fps.rate=30,fps.steps=0,gpu.vblank_rate=0";
            if (FrameRate == "90") rate = "fps.rate=90,fps.steps=90,gpu.vblank_rate=180";
            if (FrameRate == "120") rate = "fps.rate=120,fps.steps=120,gpu.vblank_rate=240";
            return string.Format("gpu.resolution_scale_x={0},gpu.resolution_scale_y={0},gpu.resolution_scale_three_halves={3},{1},{2}",
                                 scale, display, rate, real) + ",gpu.host_vsync=" + (VSync ? "true" : "false");
        }
    }

    enum IsoState { Good, OtherVersion, WrongGame, NotXbox, Missing }

    // Reads the game's program from an Xbox 360 disc image and says whether this project fits it.
    static class IsoCheck
    {
        const uint TitleId = 0x454109C1;
        // The version that the hooks in src and the tests are for.
        const uint KnownSize = 38100992;
        static readonly long[] Partitions = { 0L, 64288L, 132608L, 34078720L, 265879552L };

        public static IsoState Check(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return IsoState.Missing;
            try
            {
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    foreach (long partition in Partitions)
                    {
                        byte[] header = Read(file, partition + 65536, 28);
                        if (header == null || Encoding.ASCII.GetString(header, 0, 20) != "MICROSOFT*XBOX*MEDIA") continue;
                        long start;
                        uint size;
                        if (!Find(file, partition, header, "default.xex", out start, out size)) return IsoState.WrongGame;
                        uint title = ReadTitleId(file, start, size);
                        if (title != 0 && title != TitleId) return IsoState.WrongGame;
                        return size == KnownSize ? IsoState.Good : IsoState.OtherVersion;
                    }
                }
            }
            catch (IOException)
            {
                return IsoState.NotXbox;
            }
            catch (UnauthorizedAccessException)
            {
                return IsoState.Missing;
            }
            return IsoState.NotXbox;
        }

        static byte[] Read(Stream file, long offset, int count)
        {
            if (offset < 0 || count < 0 || offset + count > file.Length) return null;
            byte[] data = new byte[count];
            file.Position = offset;
            int got = 0;
            while (got < count)
            {
                int n = file.Read(data, got, count - got);
                if (n <= 0) return null;
                got += n;
            }
            return data;
        }

        // Searches the root folder, a binary tree of entries.
        static bool Find(Stream file, long partition, byte[] header, string wanted, out long start, out uint size)
        {
            start = 0;
            size = 0;
            uint tableSize = BitConverter.ToUInt32(header, 24);
            if (tableSize < 14 || tableSize > 33554432) return false;
            byte[] table = Read(file, partition + BitConverter.ToUInt32(header, 20) * 2048L, (int)tableSize);
            if (table == null) return false;
            Stack<int> open = new Stack<int>();
            HashSet<int> seen = new HashSet<int>();
            open.Push(0);
            while (open.Count > 0)
            {
                int at = open.Pop();
                if (at + 14 > table.Length || !seen.Add(at)) continue;
                int length = table[at + 13];
                if (at + 14 + length <= table.Length &&
                    string.Equals(Encoding.ASCII.GetString(table, at + 14, length), wanted, StringComparison.OrdinalIgnoreCase))
                {
                    start = partition + BitConverter.ToUInt32(table, at + 4) * 2048L;
                    size = BitConverter.ToUInt32(table, at + 8);
                    return true;
                }
                int left = BitConverter.ToUInt16(table, at) * 4, right = BitConverter.ToUInt16(table, at + 2) * 4;
                if (left != 0) open.Push(left);
                if (right != 0) open.Push(right);
            }
            return false;
        }

        static uint BigEndian(byte[] data, int at)
        {
            return (uint)(data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3]);
        }

        static uint ReadTitleId(Stream file, long start, uint size)
        {
            byte[] head = Read(file, start, 24);
            if (head == null || Encoding.ASCII.GetString(head, 0, 4) != "XEX2") return 0;
            uint count = BigEndian(head, 20);
            if (count > 512) return 0;
            byte[] entries = Read(file, start + 24, (int)count * 8);
            if (entries == null) return 0;
            for (int i = 0; i < count; i++)
            {
                if (BigEndian(entries, i * 8) != 0x00040006) continue;  // Execution info
                byte[] info = Read(file, start + BigEndian(entries, i * 8 + 4), 16);
                return info == null ? 0 : BigEndian(info, 12);
            }
            return 0;
        }
    }

    class Requirement
    {
        public string Id;  // For tools\install-tools.ps1.
        public string Name;
        public bool Ok;
        public string Detail;
        public string Url;
    }

    // The tools that building the game needs. The scripts check them again.
    static class Toolchain
    {
        // The x64 installer itself. The list of releases also has one for ARM PCs with almost the same name.
        const string LlvmInstaller =
            "https://github.com/llvm/llvm-project/releases/download/llvmorg-22.1.8/LLVM-22.1.8-win64.exe";

        public static List<Requirement> Check()
        {
            RefreshPath();
            List<Requirement> all = new List<Requirement>();
            all.Add(Make("git", "Git", FindOnPath("git.exe") != null, "Installed", "Needed to download the engine",
                         "https://git-scm.com/downloads/win"));
            string studio = FindVisualStudio();
            all.Add(Make("studio", "Visual Studio C++", studio != null, "Installed", "Get the Build Tools, tick \"Desktop development with C++\"",
                         "https://visualstudio.microsoft.com/visual-cpp-build-tools/"));
            string llvm = Combine(Environment.GetEnvironmentVariable("ProgramFiles"), "LLVM", "bin", "clang.exe");
            bool arm = File.Exists(llvm) && !IsForThisPc(llvm);
            int clang = Math.Max(arm ? 0 : ClangVersion(llvm),
                                 studio == null ? 0 : ClangVersion(Combine(studio, "VC", "Tools", "Llvm", "x64", "bin", "clang.exe")));
            all.Add(Make("llvm", "LLVM 22 or newer", clang >= 22, "Version " + clang,
                         arm ? "This one is for ARM PCs. Uninstall it, then press Get"
                         : clang > 0 ? "Version " + clang + " is too old" : "Press Get to download the installer",
                         LlvmInstaller));
            return all;
        }

        // Windows 11 and up to date Windows 10 have winget.
        public static bool CanInstall
        {
            get
            {
                return File.Exists(Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Microsoft", "WindowsApps", "winget.exe")) ||
                       FindOnPath("winget.exe") != null;
            }
        }

        // A program keeps the PATH it started with. Adds what an installer added since then, for the
        // check here and for the scripts, which inherit it.
        static void RefreshPath()
        {
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            List<string> folders = new List<string>(path.Split(Path.PathSeparator));
            foreach (EnvironmentVariableTarget target in new EnvironmentVariableTarget[] { EnvironmentVariableTarget.Machine, EnvironmentVariableTarget.User })
            {
                string saved = Environment.GetEnvironmentVariable("PATH", target) ?? "";
                foreach (string folder in saved.Split(Path.PathSeparator))
                    if (folder != "" && !folders.Exists(delegate(string known) { return string.Equals(known, folder, StringComparison.OrdinalIgnoreCase); }))
                        folders.Add(folder);
            }
            Environment.SetEnvironmentVariable("PATH", string.Join(Path.PathSeparator.ToString(), folders.ToArray()));
        }

        static Requirement Make(string id, string name, bool ok, string good, string bad, string url)
        {
            Requirement item = new Requirement();
            item.Id = id;
            item.Name = name;
            item.Ok = ok;
            item.Detail = ok ? good : bad;
            item.Url = url;
            return item;
        }

        static string Combine(string first, params string[] rest)
        {
            string path = first ?? "";
            foreach (string part in rest) path = Path.Combine(path, part);
            return path;
        }

        static string FindOnPath(string file)
        {
            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                try
                {
                    string path = Path.Combine(folder.Trim('"', ' '), file);
                    if (File.Exists(path)) return path;
                }
                catch (ArgumentException)
                {
                    // PATH can hold anything.
                }
            }
            return null;
        }

        static string FindVisualStudio()
        {
            string finder = Combine(Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
                                    "Microsoft Visual Studio", "Installer", "vswhere.exe");
            string found = Run(finder, "-latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath");
            return Directory.Exists(found) ? found : null;
        }

        // Running a program for another processor makes Windows show an error window, so look first. The
        // build needs the x64 one.
        static bool IsForThisPc(string path)
        {
            try
            {
                using (FileStream file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader reader = new BinaryReader(file))
                {
                    file.Position = 60;
                    file.Position = reader.ReadInt32() + 4;
                    return reader.ReadUInt16() == 0x8664;
                }
            }
            catch (IOException) { return false; }
            catch (ArgumentException) { return false; }
        }

        static int ClangVersion(string path)
        {
            Match match = Regex.Match(Run(path, "--version"), @"version (\d+)");
            return match.Success ? int.Parse(match.Groups[1].Value) : 0;
        }

        static string Run(string path, string arguments)
        {
            if (!File.Exists(path)) return "";
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(path, arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                using (Process process = Process.Start(info))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    return output.Trim();
                }
            }
            catch (Exception)
            {
                return "";
            }
        }
    }

    enum JobKind { Update, Game, Tools }

    // One of the scripts in tools, run without a console window.
    class Job
    {
        public readonly JobKind Kind;
        public readonly DateTime Started = DateTime.Now;
        readonly Process process;
        readonly StringBuilder errors = new StringBuilder();

        Job(JobKind kind, string arguments)
        {
            Kind = kind;
            process = new Process();
            ProcessStartInfo info = process.StartInfo;
            info.FileName = Path.Combine(Path.Combine(Path.Combine(Path.Combine(
                Environment.GetEnvironmentVariable("SystemRoot") ?? "", "System32"), "WindowsPowerShell"), "v1.0"), "powershell.exe");
            info.Arguments = "-NoProfile -ExecutionPolicy Bypass -OutputFormat Text " + arguments;
            info.WorkingDirectory = Project.Root;
            if (kind == JobKind.Tools)
            {
                // Windows asks for permission. Such a program cannot send its output here.
                info.UseShellExecute = true;
                info.Verb = "runas";
                info.WindowStyle = ProcessWindowStyle.Hidden;
                process.Start();
                return;
            }
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardError = true;
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) lock (errors) errors.AppendLine(e.Data);
            };
            process.Start();
            process.BeginErrorReadLine();
        }

        static string ProgressFile { get { return Path.Combine(Project.Reports, "update-progress.txt"); } }
        static string ToolsProgressFile { get { return Path.Combine(Project.Reports, "tools-progress.txt"); } }

        public static Job StartTools(List<string> ids)
        {
            Directory.CreateDirectory(Project.Reports);
            File.WriteAllText(ToolsProgressFile, "Starting...");
            return new Job(JobKind.Tools, "-File \"" + Project.At("tools", "install-tools.ps1") + "\" -Tools " + string.Join(",", ids.ToArray()));
        }

        public static Job StartUpdate()
        {
            Directory.CreateDirectory(Project.Reports);
            File.WriteAllText(ProgressFile, "Starting...");
            return new Job(JobKind.Update, "-File \"" + Project.At("tools", "update.ps1") + "\"");
        }

        public static Job StartGame(Settings settings)
        {
            return new Job(JobKind.Game, "-File \"" + Project.At("tools", "4-boot.ps1") + "\" -Launcher -Set \"" + settings.ToGameSettings() + "\"");
        }

        public bool HasExited { get { return process.HasExited; } }
        public int ExitCode { get { return process.ExitCode; } }

        public string Errors
        {
            get
            {
                string text;
                lock (errors) text = errors.ToString().Trim();
                return text.Length > 700 ? text.Substring(0, 700) + "..." : text;
            }
        }

        public string Progress
        {
            get
            {
                try { return File.ReadAllText(Kind == JobKind.Tools ? ToolsProgressFile : ProgressFile).Trim(); }
                catch (IOException) { return "Working..."; }
            }
        }

        // The game's exit code when the player chose to restart in the F1 menu. The same as in src\madden25_menu.h.
        const string Restart = "Exit code 75 ";

        public bool WantsRestart { get { string run = LastRun(); return run != null && ReadExit(run).StartsWith(Restart, StringComparison.Ordinal); } }

        // The folder of the run if the game did not end normally, or null.
        public string FindCrash()
        {
            string run = LastRun();
            return run == null || ReadExit(run).StartsWith("Exit code 0 ", StringComparison.Ordinal) ? null : Path.GetFileName(run);
        }

        static string ReadExit(string run) { return File.ReadAllText(Path.Combine(run, "exit.txt")); }

        // The folder of this run once it has ended, or null.
        string LastRun()
        {
            string[] runs = Directory.GetDirectories(Project.Reports, "run-*");
            Array.Sort(runs, StringComparer.Ordinal);
            if (runs.Length == 0) return null;
            string last = runs[runs.Length - 1];
            bool ended = Directory.GetCreationTime(last) >= Started.AddSeconds(-5) && File.Exists(Path.Combine(last, "exit.txt"));
            return ended ? last : null;
        }
    }

    static class Shortcut
    {
        public static void Create(string target)
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Madden 25.lnk");
            Type type = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(type);
            object link = type.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
            Set(link, "TargetPath", target);
            Set(link, "Arguments", "");
            Set(link, "WorkingDirectory", Project.Root);
            Set(link, "IconLocation", target + ",0");
            Set(link, "WindowStyle", 1);
            link.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }

        static void Set(object link, string name, object value)
        {
            link.GetType().InvokeMember(name, BindingFlags.SetProperty, null, link, new object[] { value });
        }
    }
}
