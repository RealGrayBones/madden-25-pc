// Updates the project from its releases on GitHub. Replaces the project's own files only: the ISO, saves,
// settings and everything built stay. C# 5 only, like the rest.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Madden25
{
    class Release
    {
        public string Version;  // As in version.txt: 0.2.1 or 0.3.0-beta.1
        public string Tag;
        public string Notes;
        public string Package;  // The file for players, with the engine ready to use. Older releases have none.
    }

    static class Updater
    {
        static string all = "https://api.github.com/repos/RealGrayBones/madden-25-pc/releases?per_page=30";
        static string archive = "https://github.com/RealGrayBones/madden-25-pc/archive/refs/tags/{0}.zip";
        const int MaxSize = 64 * 1024 * 1024;

        // These folders hold only project files, so a file that a new version no longer has must go.
        static readonly string[] Owned = { "launcher", "patches", "src", "tools" };
        // What belongs to the player or is made on this PC. A release never has these.
        static readonly string[] Kept =
        {
            "backup", "generated", "metadata", "mods", "out", "recordings", "reports", "sdk", "toolchain", "user",
            "launcher.json", "madden25_manifest.toml", "background.image", "background.image.old", "notes.md"
        };

        // What version.txt says. A test version has a second part, as in 0.2.0-beta.1.
        public static string CurrentText
        {
            get
            {
                try { return File.ReadAllText(Project.At("version.txt")).Trim(); }
                catch (Exception) { return "0.1.0"; }
            }
        }

        // Makes versions comparable, or null for another text. The fourth number is the test version, and
        // the finished version is newer than all of them.
        static Version Order(string text)
        {
            Match match = Regex.Match(text, @"^(\d{1,5})\.(\d{1,5})\.(\d{1,5})(?:-beta\.(\d{1,5}))?$");
            if (!match.Success) return null;
            int test = match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : int.MaxValue;
            return new Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), int.Parse(match.Groups[3].Value), test);
        }

        // RecompLauncher installs new versions itself and sets this for what it starts. Replacing files here would
        // break its own updates.
        public static bool IsManaged { get { return Environment.GetEnvironmentVariable("RECOMPLAUNCHER") == "1"; } }

        // The newest release, or null when this is the newest. Test versions only if the player wants them.
        // Its notes have all versions since the installed one, and then the older ones.
        public static Release Find(bool beta)
        {
            if (IsManaged) return null;
            JavaScriptSerializer reader = new JavaScriptSerializer();
            reader.MaxJsonLength = MaxSize;
            string answer = Encoding.UTF8.GetString(Get(all));
            List<Dictionary<string, object>> releases = reader.Deserialize<List<Dictionary<string, object>>>(answer);
            Version current = Order(CurrentText);
            List<Release> newer = new List<Release>();
            bool any = false;
            foreach (Dictionary<string, object> found in releases)
            {
                object value;
                if (found.TryGetValue("draft", out value) && Convert.ToBoolean(value)) continue;
                string tag = found.TryGetValue("tag_name", out value) ? Convert.ToString(value) : "";
                Version order = tag.StartsWith("v", StringComparison.Ordinal) ? Order(tag.Substring(1)) : null;
                if (order == null || !beta && tag.Contains("-")) continue;
                any = true;
                if (current != null && order <= current) continue;
                Release one = new Release();
                one.Version = tag.Substring(1);
                one.Tag = tag;
                one.Notes = ToPlainText("# Version " + one.Version + "\n\n" + (found.TryGetValue("body", out value) ? Convert.ToString(value) : ""));
                one.Package = FindPackage(found);
                newer.Add(one);
            }
            if (!any) throw new InvalidDataException("GitHub gave an answer that the launcher does not understand.");
            if (newer.Count == 0) return null;
            newer.Sort(delegate(Release a, Release b) { return Order(b.Version).CompareTo(Order(a.Version)); });
            List<string> notes = new List<string>();
            foreach (Release one in newer) notes.Add(one.Notes);
            notes.Add(InstalledNotes());
            newer[0].Notes = string.Join("\r\n\r\n\r\n", notes.ToArray()).Trim();
            return newer[0];
        }

        // The release that is installed, to get its files again.
        public static Release FindInstalled()
        {
            JavaScriptSerializer reader = new JavaScriptSerializer();
            reader.MaxJsonLength = MaxSize;
            string tag = "v" + CurrentText;
            foreach (Dictionary<string, object> found in reader.Deserialize<List<Dictionary<string, object>>>(Encoding.UTF8.GetString(Get(all))))
            {
                object value;
                if (!found.TryGetValue("tag_name", out value) || Convert.ToString(value) != tag || found.TryGetValue("draft", out value) && Convert.ToBoolean(value)) continue;
                Release one = new Release();
                one.Tag = tag;
                one.Version = CurrentText;
                one.Package = FindPackage(found);
                return one;
            }
            throw new InvalidDataException("Version " + CurrentText + " is not on GitHub, so its files cannot be downloaded again. Nothing was changed.");
        }

        static string FindPackage(Dictionary<string, object> release)
        {
            object value;
            System.Collections.IEnumerable assets = release.TryGetValue("assets", out value) ? value as System.Collections.IEnumerable : null;
            if (assets == null) return null;
            foreach (object item in assets)
            {
                Dictionary<string, object> asset = item as Dictionary<string, object>;
                object name, url;
                if (asset != null && asset.TryGetValue("name", out name) && asset.TryGetValue("browser_download_url", out url) &&
                    Convert.ToString(name).EndsWith("-Windows-x64.zip", StringComparison.OrdinalIgnoreCase)) return Convert.ToString(url);
            }
            return null;
        }

        // What is new in the installed version and was new in the older ones, or "". The file comes with each release.
        public static string InstalledNotes()
        {
            try { return ToPlainText(File.ReadAllText(Project.At("WHATS-NEW.md"))); }
            catch (Exception) { return ""; }
        }

        public static void Install(Release release)
        {
            if (IsManaged) throw new InvalidOperationException("RecompLauncher keeps this up to date.");
            if (Project.IsGameRunning()) throw new InvalidOperationException("Close the game first, then update.");
            Dictionary<string, byte[]> files = release.Package != null
                ? Unpack(Get(release.Package), 0) : Unpack(Get(string.Format(archive, release.Tag)), 1);
            byte[] version;
            if (!files.TryGetValue("version.txt", out version) || Encoding.ASCII.GetString(version).Trim() != release.Version ||
                !files.ContainsKey("Setup.cmd") || !files.ContainsKey(Path.Combine("launcher", "Launcher.cs")))
                throw new InvalidDataException("The download is not a complete version of this project. Nothing was changed.");

            string backup = Project.At("backup", "v" + CurrentText + " " + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            List<string> changed = new List<string>(), added = new List<string>();
            try
            {
                foreach (string stale in FindStale(files))
                {
                    Save(backup, stale);
                    changed.Add(stale);
                    File.Delete(Project.At(stale));
                }
                foreach (KeyValuePair<string, byte[]> file in files)
                {
                    string path = Project.At(file.Key);
                    if (File.Exists(path))
                    {
                        if (IsSame(File.ReadAllBytes(path), file.Value)) continue;
                        Save(backup, file.Key);
                        changed.Add(file.Key);
                    }
                    else added.Add(file.Key);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, file.Value);
                }
            }
            catch (Exception)
            {
                // Back to the version that worked.
                foreach (string file in changed) File.Copy(Path.Combine(backup, file), Project.At(file), true);
                foreach (string file in added) if (File.Exists(Project.At(file))) File.Delete(Project.At(file));
                throw;
            }
        }

        static void Save(string backup, string file)
        {
            string copy = Path.Combine(backup, file);
            Directory.CreateDirectory(Path.GetDirectoryName(copy));
            File.Copy(Project.At(file), copy, true);
        }

        static List<string> FindStale(Dictionary<string, byte[]> files)
        {
            List<string> stale = new List<string>();
            foreach (string folder in Owned)
            {
                if (!Directory.Exists(Project.At(folder))) continue;
                foreach (string path in Directory.GetFiles(Project.At(folder)))
                {
                    string name = Path.Combine(folder, Path.GetFileName(path));
                    if (!files.ContainsKey(name)) stale.Add(name);
                }
            }
            // The engine has folders of its own. A download without one keeps the old engine, and step 2 sees
            // that it does not fit any more.
            string engine = Project.At("engine");
            if (files.ContainsKey(Path.Combine("engine", "made-from.txt")) && Directory.Exists(engine))
                foreach (string path in Directory.GetFiles(engine, "*", SearchOption.AllDirectories))
                {
                    string name = Path.Combine("engine", path.Substring(engine.Length + 1));
                    if (!files.ContainsKey(name)) stale.Add(name);
                }
            return stale;
        }

        static bool IsSame(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // The files of the archive by their path in the project. GitHub puts the source in one more folder,
        // which is skipped.
        static Dictionary<string, byte[]> Unpack(byte[] data, int skip)
        {
            Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            using (ZipArchive zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string[] parts = entry.FullName.Split('/');
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                    if (parts.Length <= skip) throw new InvalidDataException("The download has an unexpected layout. Nothing was changed.");
                    for (int i = skip; i < parts.Length; i++)
                        if (!Regex.IsMatch(parts[i], @"^[A-Za-z0-9_.+\- ]+$") || parts[i].Trim('.', ' ') == "")
                            throw new InvalidDataException("The download has a file with an unexpected name. Nothing was changed.");
                    // This program itself is running. Setup.cmd makes the new one.
                    if (string.Equals(entry.FullName, "Madden 25.exe", StringComparison.OrdinalIgnoreCase)) continue;
                    if (Array.IndexOf(Kept, parts[skip].ToLowerInvariant()) >= 0)
                        throw new InvalidDataException("The download would replace your own files. Nothing was changed.");
                    using (Stream stream = entry.Open())
                        files[string.Join(Path.DirectorySeparatorChar.ToString(), parts, skip, parts.Length - skip)] = Read(stream);
                }
            }
            return files;
        }

        static byte[] Get(string url)
        {
            // GitHub needs TLS 1.2, which this .NET version does not use by itself.
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "Madden25-launcher";
            request.Timeout = request.ReadWriteTimeout = 20000;
            using (WebResponse response = request.GetResponse())
            using (Stream stream = response.GetResponseStream()) return Read(stream);
        }

        static byte[] Read(Stream stream)
        {
            using (MemoryStream all = new MemoryStream())
            {
                byte[] part = new byte[65536];
                int got;
                while ((got = stream.Read(part, 0, part.Length)) > 0)
                {
                    all.Write(part, 0, got);
                    if (all.Length > MaxSize) throw new InvalidDataException("The download is too large. Nothing was changed.");
                }
                return all.ToArray();
            }
        }

        // Where a version begins, so that it can get a wider gap.
        const string Mark = "\u0001";

        // Release notes are Markdown.
        static string ToPlainText(string text)
        {
            text = text.Replace("\r\n", "\n");
            text = Regex.Replace(text, @"\[([^\]]*)\]\([^)]*\)", "$1");
            // The names of versions stand out by capitals, because a text box has only one font.
            text = Regex.Replace(text, @"(?m)^# (Version .*)$", delegate(Match match) { return Mark + match.Groups[1].Value.ToUpperInvariant(); });
            text = Regex.Replace(text, @"(?m)^#+\s*", "");
            text = Regex.Replace(text, @"(?m)^\s*[-*]\s+", "\u2022 ");
            text = Regex.Replace(text, @"(?m)^-{3,}$", "");
            text = text.Replace("**", "").Replace("`", "");
            text = Regex.Replace(text, @"\n{3,}", "\n\n");
            return text.Replace(Mark, "\n").Trim().Replace("\n", "\r\n");
        }
    }
}
