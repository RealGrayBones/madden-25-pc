// The launcher without its window: files, settings, checks and the scripts that it runs.
// C# 5 only: the compiler that comes with Windows builds this.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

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

        // A release brings the engine ready to use. It counts only for the patches that it was made with, the
        // same check as in tools\common.ps1.
        public static bool HasReadyEngine
        {
            get
            {
                string made = At("engine", "made-from.txt");
                return File.Exists(made) && string.Equals(File.ReadAllText(made).Trim(), Hash(At("patches", "rexglue-v0.15.0.diff")), StringComparison.OrdinalIgnoreCase);
            }
        }

        public static string Hash(string file)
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
        // Above 60 is experimental. The player can also type another number, from Slowest to Fastest.
        public static readonly string[] FrameRates = { "30", "60", "90", "120" };
        public string FrameRate = "60";
        public const int Slowest = 30, Fastest = 240;

        public static bool IsFrameRate(string text)
        {
            int rate;
            return Regex.IsMatch(text, "^[1-9][0-9]{1,2}$") && int.TryParse(text, out rate) && rate >= Slowest && rate <= Fastest;
        }

        public string Display = "borderless";
        // Off shows more pictures than the monitor has refreshes, and can tear.
        public bool VSync = true;
        // Installs new versions when the launcher opens.
        public bool AutoUpdate;
        // Gets test versions too.
        public bool Beta;
        // The version whose news the player has seen, "" for a launcher that did not save it yet.
        public string Seen = "";

        public static readonly string[] Presets = { "Low", "Medium", "High", "Custom" };
        static readonly string[] PresetResolutions = { "720p", "1080p", "1440p" };
        static readonly string[] PresetRates = { "60", "60", "60" };

        // Follows the graphics card and the monitor until the player picks something else.
        public bool Automatic;
        // The player has seen the settings, or played before there was this question.
        public bool Looked;  // The player started the game from the settings page in this version.

        public void PickAutomatic()
        {
            Automatic = true;
            Preset = Hardware.Preset(MonitorHeight());
        }

        public string PresetName { get { return Automatic ? "Automatic" : Presets[Preset]; } }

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

        // The lines that the monitor can show of the game, which is 16:9.
        public static int MonitorHeight()
        {
            System.Drawing.Size size = Screen.PrimaryScreen.Bounds.Size;
            return Math.Min(size.Height, size.Width * 9 / 16);
        }

        // Such as 1080 for "1080p"
        static int Lines(string resolution) { return resolution == "4K" ? 2160 : int.Parse(resolution.TrimEnd('p')); }

        // For a player who draws more than the monitor can show, or null. 1080p is the least that it suggests.
        public string FasterChoice()
        {
            int monitor = MonitorHeight();
            string best = monitor >= 1440 ? "1440p" : "1080p";
            return Lines(Resolution) > Math.Max(monitor, 1080) && Lines(Resolution) > Lines(best) ? best : null;
        }

        static string FilePath { get { return Project.At("launcher.json"); } }

        public static Settings Load()
        {
            Settings settings = new Settings();
            settings.Resolution = MonitorHeight() < 1440 ? "1080p" : "1440p";
            if (!File.Exists(FilePath))
            {
                // There is no older version to tell a new player about.
                settings.Seen = Updater.CurrentText;
                settings.PickAutomatic();
            }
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
                if (saved.TryGetValue("frame_rate", out value) && IsFrameRate(Convert.ToString(value)))
                    settings.FrameRate = Convert.ToString(value);
                // Has what was picked then. Something else in the file means that the player changed it, in F1 or by hand.
                if (saved.TryGetValue("automatic", out value) && Convert.ToString(value) == settings.Resolution + " " + settings.FrameRate) settings.PickAutomatic();
                if (saved.TryGetValue("looked", out value)) settings.Looked = Convert.ToString(value) == Updater.CurrentText;
                if (saved.TryGetValue("vsync", out value)) settings.VSync = Convert.ToString(value) != "off";
                if (saved.TryGetValue("updates", out value)) settings.Beta = Convert.ToString(value) == "beta";
                if (saved.TryGetValue("auto_update", out value)) settings.AutoUpdate = Convert.ToString(value) == "yes";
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
                // Otherwise it keeps the place, because the drive can be back the next time.
                string[] found = Directory.GetFiles(Project.Root, "*.iso");
                if (found.Length == 1) settings.Iso = found[0];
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
            values["automatic"] = Automatic ? Resolution + " " + FrameRate : "off";
            // What Automatic would pick, for the F1 menu.
            int fits = Hardware.Preset(MonitorHeight());
            values["recommended"] = PresetResolutions[fits] + " " + PresetRates[fits];
            values["looked"] = Looked ? Updater.CurrentText : "no";
            values["iso"] = Iso;
            values["updates"] = Beta ? "beta" : "normal";
            values["auto_update"] = AutoUpdate ? "yes" : "no";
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
            // Pictures drawn, steps of the game and vertical blanks per second, as in SetFrameRate of
            // src\madden25_menu.cpp. 0 is the game's own choice, 60.
            int wanted = int.Parse(FrameRate);
            string rate = "fps.rate=0,fps.steps=0,gpu.vblank_rate=0";
            // Below 60 the game still plays 60 steps, so its speed is the same.
            if (wanted < 60) rate = "fps.rate=" + wanted + ",fps.steps=0,gpu.vblank_rate=0";
            if (wanted > 60) rate = "fps.rate=" + wanted + ",fps.steps=" + wanted + ",gpu.vblank_rate=" + wanted * 2;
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
        public string Name;
        public bool Ok;
        public string Detail;
        public string Url;
        public bool Plain;  // Only told, without a mark
    }

    // The tools that building the game needs. The scripts check them again.
    static class Toolchain
    {
        // The installed ones, or else a copy that tools\get-tools.py puts in the toolchain folder.
        public static List<Requirement> Check()
        {
            Requirement item = new Requirement();
            item.Name = "Build tools";
            item.Url = "https://visualstudio.microsoft.com/license-terms/";
            bool own = HasOwn();
            item.Ok = own || HasInstalled();
            item.Detail = own ? "Ready, in the toolchain folder"
                        : item.Ok ? "Visual Studio and LLVM are installed"
                        : "About 450 MB, mostly from Microsoft. Nothing is installed in Windows.";
            List<Requirement> all = new List<Requirement>();
            all.Add(item);
            return all;
        }

        public static bool HasOwn() { return File.Exists(Project.At("toolchain", "build", "ready.json")); }

        // What Initialize-InstalledTools in tools\common.ps1 looks for.
        static bool HasInstalled()
        {
            if (File.Exists(Project.At("toolchain", "only-portable.txt"))) return false;
            string studio = FindVisualStudio();
            if (studio == null) return false;
            string cmake = Combine(studio, "Common7", "IDE", "CommonExtensions", "Microsoft", "CMake");
            if (!File.Exists(Combine(cmake, "CMake", "bin", "cmake.exe")) && FindOnPath("cmake.exe") == null) return false;
            if (!File.Exists(Combine(cmake, "Ninja", "ninja.exe")) && FindOnPath("ninja.exe") == null) return false;
            string llvm = Combine(Environment.GetEnvironmentVariable("ProgramFiles"), "LLVM", "bin", "clang.exe");
            return IsForThisPc(llvm) && ClangVersion(llvm) >= 22 ||
                   ClangVersion(Combine(studio, "VC", "Tools", "Llvm", "x64", "bin", "clang.exe")) >= 22;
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

    // A program and all that it starts. Windows ends them when this program ends, however that happens.
    class ProcessGroup
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr security, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int kind, byte[] information, int size);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, uint exitCode);

        readonly Process process;
        readonly IntPtr job;

        public ProcessGroup(Process process)
        {
            this.process = process;
            try
            {
                IntPtr made = CreateJobObject(IntPtr.Zero, null);
                if (made == IntPtr.Zero) return;
                // JOBOBJECT_EXTENDED_LIMIT_INFORMATION with only JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE, which stands at 16.
                byte[] limits = new byte[IntPtr.Size == 8 ? 144 : 112];
                BitConverter.GetBytes(0x2000).CopyTo(limits, 16);
                // Never closed here: Windows does it when the launcher ends.
                if (SetInformationJobObject(made, 9, limits, limits.Length) && AssignProcessToJobObject(made, process.Handle)) job = made;
            }
            catch (DllNotFoundException) { }
            catch (InvalidOperationException) { }  // It has ended already.
        }

        public void End()
        {
            if (job != IntPtr.Zero && TerminateJobObject(job, 1)) return;
            if (process.HasExited) return;
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/T /F /PID " + process.Id);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            using (Process end = Process.Start(info)) end.WaitForExit(5000);
        }
    }

    enum JobKind { Update, Game }

    // One of the scripts in tools, run without a console window.
    class Job
    {
        public readonly JobKind Kind;
        public readonly DateTime Started = DateTime.Now;
        readonly Process process;
        readonly StringBuilder errors = new StringBuilder();
        readonly ProcessGroup group;

        Job(JobKind kind, string arguments, BuildProgress progress)
        {
            Kind = kind;
            Progress = progress;
            if (progress != null) progress.Look(Started, Started);
            process = new Process();
            ProcessStartInfo info = process.StartInfo;
            info.FileName = Path.Combine(Path.Combine(Path.Combine(Path.Combine(
                Environment.GetEnvironmentVariable("SystemRoot") ?? "", "System32"), "WindowsPowerShell"), "v1.0"), "powershell.exe");
            info.Arguments = "-NoProfile -ExecutionPolicy Bypass -OutputFormat Text " + arguments;
            info.WorkingDirectory = Project.Root;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardError = true;
            process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            {
                if (e.Data != null) lock (errors) errors.AppendLine(e.Data);
            };
            process.Start();
            // A build ends together with the launcher, so that there are never two. A game does not.
            if (kind == JobKind.Update) group = new ProcessGroup(process);
            process.BeginErrorReadLine();
        }

        // Ends a build with everything that it started. The next one goes on from what is done.
        public void Stop()
        {
            if (group != null) group.End();
            process.WaitForExit(5000);
        }

        static string ProgressFile { get { return Path.Combine(Project.Reports, "update-progress.txt"); } }

        // With getTools, the player accepted the license terms of Microsoft for the build tools.
        public static Job StartUpdate(bool getTools)
        {
            Directory.CreateDirectory(Project.Reports);
            File.WriteAllText(ProgressFile, "Starting...");
            BuildProgress progress = new BuildProgress(Project.Reports, getTools, !File.Exists(Project.GameExe), Environment.ProcessorCount);
            return new Job(JobKind.Update, "-File \"" + Project.At("tools", "update.ps1") + "\"" + (getTools ? " -AcceptLicense" : ""), progress);
        }

        public static Job StartGame(Settings settings, bool saveTextures)
        {
            return new Job(JobKind.Game, "-File \"" + Project.At("tools", "4-boot.ps1") + "\" -Launcher" + (saveTextures ? " -SaveTextures" : "") + " -Set \"" + settings.ToGameSettings() + "\"", null);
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

        // Only for a build. Reads files, so not for every frame.
        public readonly BuildProgress Progress;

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
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Madden 25 PC.lnk");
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
