// Picks the preset that fits the graphics card and the monitor.
using System;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Madden25
{
    static class Hardware
    {
        // The places in Settings.Presets.
        public const int Low = 0, Medium = 1, High = 2;

        // A text about this PC from the registry, or "unknown".
        public static string Read(string key, string name)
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

        // Where Windows keeps the first ten graphics cards.
        public static string CardKey(int i) { return @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\" + i.ToString("0000"); }

        static string card;
        static int level = -1;

        // The strongest card, without the maker's name: a laptop often has a second, slow one. "" for none that is known.
        public static string Card { get { Look(); return card; } }

        public static int Preset(int monitorHeight)
        {
            Look();
            // High draws 1440p, which a smaller monitor cannot show.
            return Math.Min(level, monitorHeight < 1440 ? Medium : High);
        }

        static void Look()
        {
            if (level >= 0) return;
            string found = "";
            int best = -1;
            for (int i = 0; i < 10; i++)
            {
                string name = Read(CardKey(i), "DriverDesc");
                if (name == "unknown" || name.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                int one = Rate(name);
                if (one > best) { best = one; found = name; }
            }
            card = Regex.Replace(found, @"\(R\)|\(TM\)|NVIDIA|AMD|GeForce|\bGPU\b", "").Replace("  ", " ").Trim();
            level = best < 0 ? Medium : best;
        }

        // From what testers measured: 1440p at 60 FPS needs more than an RTX 5060 Ti or a 4070 Laptop, and 1080p at 60 FPS
        // about an RTX 2060. The AMD and Intel cards are placed next to the NVIDIA cards that are about as fast. Nobody
        // measured those here.
        public static int Rate(string name)
        {
            bool laptop = Regex.IsMatch(name, @"Laptop|Mobile|Max-Q|\d{3,4}M\b", RegexOptions.IgnoreCase);
            Match m = Regex.Match(name, @"RTX (\d)0(\d)0\b", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                int age = int.Parse(m.Groups[1].Value), size = int.Parse(m.Groups[2].Value);
                if (age >= 3 && size >= (age == 3 ? 8 : 7) + (laptop ? 1 : 0)) return High;
                return size >= 6 || age >= 4 ? Medium : Low;
            }
            if (Regex.IsMatch(name, @"GTX 1080", RegexOptions.IgnoreCase)) return Medium;
            if (Regex.IsMatch(name, @"GTX|\bMX\d|GeForce (GT|\d)", RegexOptions.IgnoreCase)) return Low;
            m = Regex.Match(name, @"RX (\d)(\d)\d0\s*(XTX|XT|GRE)?(M|S)?\b", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                int age = int.Parse(m.Groups[1].Value), size = int.Parse(m.Groups[2].Value);
                if (m.Groups[4].Success) laptop = true;
                if (!laptop && (age == 6 && size >= 8 || age == 7 && size >= 8 || age == 9)) return age == 9 && size == 0 && Regex.IsMatch(name, "9060") ? Medium : High;
                return age == 5 && size >= 6 || age >= 6 && size >= 6 || age == 9 ? Medium : Low;
            }
            if (Regex.IsMatch(name, @"Arc.*(A7\d0|B5\d0|B7\d0)\b", RegexOptions.IgnoreCase)) return Medium;
            // Part of the processor.
            if (Regex.IsMatch(name, @"Intel|Radeon", RegexOptions.IgnoreCase) && !Regex.IsMatch(name, @"Radeon (Pro|VII)", RegexOptions.IgnoreCase)) return Low;
            return Medium;
        }
    }
}
