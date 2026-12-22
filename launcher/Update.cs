// Updates the project from its releases on GitHub. Replaces the project's own files only: the ISO, saves,
// settings, the engine and everything built stay. C# 5 only, like the rest.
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
        public Version Version;
        public string Tag;
        public string Notes;
    }

    static class Updater
    {
        static string latest = "https://api.github.com/repos/RealGrayBones/madden-25-pc/releases/latest";
        static string archive = "https://github.com/RealGrayBones/madden-25-pc/archive/refs/tags/{0}.zip";
        const int MaxSize = 64 * 1024 * 1024;

        // These folders hold only project files, so a file that a new version no longer has must go.
        static readonly string[] Owned = { "launcher", "patches", "src", "tools" };
        // What belongs to the player or is made on this PC. A release never has these.
        static readonly string[] Kept =
        {
            "backup", "generated", "metadata", "out", "recordings", "reports", "sdk", "toolchain", "user",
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

        public static Version Current
        {
            get
            {
                try { return Version.Parse(CurrentText.Split('-')[0]); }
                catch (Exception) { return new Version(0, 1, 0); }
            }
        }

        // The newest release, or null when this is the newest.
        public static Release Find()
        {
            Dictionary<string, object> answer = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(
                Encoding.UTF8.GetString(Get(latest)));
            object tag, notes;
            Match match = Regex.Match(answer.TryGetValue("tag_name", out tag) ? Convert.ToString(tag) : "", @"^v(\d+\.\d+\.\d+)$");
            if (!match.Success) throw new InvalidDataException("GitHub gave an answer that the launcher does not understand.");
            Release release = new Release();
            release.Version = Version.Parse(match.Groups[1].Value);
            release.Tag = match.Value;
            release.Notes = ToPlainText(answer.TryGetValue("body", out notes) ? Convert.ToString(notes) : "");
            // The finished version replaces its own test versions.
            bool finished = release.Version == Current && CurrentText.Contains("-");
            return release.Version > Current || finished ? release : null;
        }

        public static void Install(Release release)
        {
            if (Project.IsGameRunning()) throw new InvalidOperationException("Close the game first, then update.");
            Dictionary<string, byte[]> files = Unpack(Get(string.Format(archive, release.Tag)));
            byte[] version;
            if (!files.TryGetValue("version.txt", out version) || Encoding.ASCII.GetString(version).Trim() != release.Version.ToString() ||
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
            return stale;
        }

        static bool IsSame(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // The files of the archive by their path in the project. GitHub puts them all in one folder.
        static Dictionary<string, byte[]> Unpack(byte[] data)
        {
            Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            using (ZipArchive zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string[] parts = entry.FullName.Split('/');
                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal)) continue;
                    if (parts.Length < 2) throw new InvalidDataException("The download has an unexpected layout. Nothing was changed.");
                    for (int i = 1; i < parts.Length; i++)
                        if (!Regex.IsMatch(parts[i], @"^[A-Za-z0-9_.\- ]+$") || parts[i].Trim('.', ' ') == "")
                            throw new InvalidDataException("The download has a file with an unexpected name. Nothing was changed.");
                    if (Array.IndexOf(Kept, parts[1].ToLowerInvariant()) >= 0)
                        throw new InvalidDataException("The download would replace your own files. Nothing was changed.");
                    using (Stream stream = entry.Open())
                        files[string.Join(Path.DirectorySeparatorChar.ToString(), parts, 1, parts.Length - 1)] = Read(stream);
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

        // Release notes are Markdown.
        static string ToPlainText(string text)
        {
            text = text.Replace("\r\n", "\n");
            text = Regex.Replace(text, @"\[([^\]]*)\]\([^)]*\)", "$1");
            text = Regex.Replace(text, @"(?m)^#+\s*", "");
            text = Regex.Replace(text, @"(?m)^\s*[-*]\s+", "\u2022 ");
            text = Regex.Replace(text, @"(?m)^-{3,}$", "");
            text = text.Replace("**", "").Replace("`", "");
            return Regex.Replace(text, @"\n{3,}", "\n\n").Trim().Replace("\n", "\r\n");
        }
    }
}
