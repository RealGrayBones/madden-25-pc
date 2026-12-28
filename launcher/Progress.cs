// How far a build is, and how long it still takes.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Madden25
{
    class BuildProgress
    {
        // Seconds on a usual PC, until the build itself shows how fast it is. The game has about 490 files of the
        // same size, which take about 4000 seconds together.
        const double ToolTime = 180, CodeTime = 70, AllFiles = 490, FileTime = 4000 / AllFiles;
        const int Few = 40;  // With fewer files, one large file counts too much for a time.

        static readonly Regex Count = new Regex(@"^\[(\d+)/(\d+)\]", RegexOptions.Multiline);

        readonly string folder;
        readonly bool getsTools, first;
        readonly int cores;
        string phase = "", text = "Starting...";
        double inPhase, shown, left = -1;
        DateTime phaseStart, lastLook;
        int done, all;

        // The folder has update-progress.txt and game-build.log.
        public BuildProgress(string folder, bool getsTools, bool first, int cores)
        {
            this.folder = folder;
            this.getsTools = getsTools;
            this.first = first;
            this.cores = Math.Max(1, cores);
        }

        // From 0 to 1, or -1 when nobody can say.
        public double Part { get; private set; }

        public string Text { get; private set; }

        public void Look(DateTime started, DateTime now)
        {
            ReadPhase(now);
            if (phase == "build") ReadCount();
            double time = (now - phaseStart).TotalSeconds;

            double files = all > 0 ? all : first ? AllFiles : 0, build = files * FileTime / cores + 15;
            double tools = getsTools ? ToolTime : 0, total = tools + CodeTime + build, before, rest;
            bool known = first || all >= Few;
            if (phase == "tools")
            {
                before = tools * inPhase;
                rest = (inPhase > .15 ? time * (1 - inPhase) / inPhase : ToolTime * (1 - inPhase)) + CodeTime + build;
                known = known && getsTools;
            }
            else if (phase == "code")
            {
                // Nothing counts here, so it only gets closer to the end.
                double part = 1 - Math.Exp(-time / (CodeTime / 2));
                before = tools + CodeTime * part;
                rest = Math.Max(5, CodeTime - time) + build;
            }
            else if (phase == "build")
            {
                double part = all > 0 ? (double)done / all : 0;
                before = tools + CodeTime + build * part;
                rest = done > all * .03 && done >= 5 ? time * (all - done) / done + 10 : build;
            }
            else { before = 0; rest = 0; known = false; }

            string line;
            if (known)
            {
                // Never back, and full only when it has ended.
                shown = Math.Max(shown, Math.Min(.99, before / total));
                Part = shown;
                // Without jumps from one look to the next.
                double passed = lastLook == DateTime.MinValue ? 0 : (now - lastLook).TotalSeconds;
                left = left < 0 ? rest : left - passed + (rest - left + passed) * Math.Min(1, passed / 4);
                line = (int)(shown * 100) + "% done, " + Say(left);
            }
            else
            {
                Part = -1;
                TimeSpan since = now - started;
                line = string.Format("{0}:{1:00} so far", (int)since.TotalMinutes, since.Seconds);
            }
            lastLook = now;
            Text = Step() + text + "\n" + line;
        }

        static string Say(double seconds)
        {
            if (seconds < 50) return "less than a minute left";
            int minutes = (int)Math.Round(seconds / 60);
            return "about " + minutes + (minutes == 1 ? " minute left" : " minutes left");
        }

        string Step()
        {
            int all = getsTools ? 3 : 2, now = phase == "tools" ? 1 : phase == "code" ? all - 1 : phase == "build" ? all : 0;
            return !first || now == 0 || phase == "tools" && !getsTools ? "" : "Step " + now + " of " + all + ": ";
        }

        void ReadPhase(DateTime now)
        {
            string[] lines = Read("update-progress.txt", 4096).Replace("\r", "").Split('\n');
            if (lines[0] == "") return;  // It is being written.
            text = lines[0];
            string[] words = lines.Length > 1 ? lines[1].Split(' ') : new string[0];
            if (words.Length != 2) return;
            double part;
            if (double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out part)) inPhase = Math.Max(0, Math.Min(1, part));
            if (words[0] == phase) return;
            phase = words[0];
            phaseStart = now;
        }

        // The build says [12/494] at the start of each line. A few of its own steps come before that.
        void ReadCount()
        {
            MatchCollection found = Count.Matches(Read("game-build.log", 16384));
            if (found.Count == 0) return;
            Match last = found[found.Count - 1];
            int to = int.Parse(last.Groups[2].Value, CultureInfo.InvariantCulture);
            if (to <= 2) return;
            all = to;
            done = int.Parse(last.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        // The end of a file that another program can be writing.
        string Read(string name, int most)
        {
            try
            {
                using (FileStream file = new FileStream(Path.Combine(folder, name), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (file.Length > most) file.Seek(-most, SeekOrigin.End);
                    using (StreamReader reader = new StreamReader(file, Encoding.UTF8)) return reader.ReadToEnd();
                }
            }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }
    }
}
