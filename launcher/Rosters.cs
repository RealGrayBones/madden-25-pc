// Roster mods. A pack can have a roster.csv and a teams.csv with changes only. They are put into a copy of the player's
// own roster, which is a save that the game loads from its own menu. So a pack never has the game's roster in it.
// C# 5 only, like the rest.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Madden25
{
    // A roster as the game saves it: a header "MC02", and behind it a database with four tables. All numbers are big endian,
    // and the values of a record are bits without gaps. Every part has a checksum.
    class Roster
    {
        const int Start = 72;  // Of the database in the file

        public class Field { public string Name; public bool IsText; public int At, Bits; }

        public class Table
        {
            internal int Head, Records, RecordSize;
            internal Dictionary<string, Field> Fields = new Dictionary<string, Field>(StringComparer.Ordinal);
            internal List<string> Names = new List<string>();
            public int Count, Most;
            public bool Has(string field) { return Fields.ContainsKey(field); }
        }

        readonly byte[] data;
        readonly List<Table> tables = new List<Table>();
        public readonly Table Players, Teams, Depth;

        public Roster(byte[] file)
        {
            data = (byte[])file.Clone();
            if (data.Length < Start + 28 || Encoding.ASCII.GetString(data, 0, 4) != "MC02" || Get32(4) != data.Length || Get32(8) != 44 ||
                Get32(12) != data.Length - Start || Get32(Start) != 0x44420008 || Get32(Start + 8) != data.Length - Start) throw Bad();
            try
            {
                long count = Get32(Start + 16);
                if (count > 64) throw Bad();
                int first = Start + 24 + (int)count * 8;
                for (int i = 0; i < count; i++)
                {
                    Table table = new Table();
                    string name = Code(Start + 24 + i * 8);
                    table.Head = checked(first + (int)Get32(Start + 28 + i * 8));
                    table.RecordSize = checked((int)Get32(table.Head + 8));
                    table.Most = Get16(table.Head + 20);
                    table.Count = Get16(table.Head + 22);
                    int fields = data[table.Head + 28];
                    table.Records = table.Head + 40 + fields * 16;
                    for (int k = 0; k < fields; k++)
                    {
                        int at = table.Head + 40 + k * 16;
                        Field field = new Field();
                        field.Name = Code(at + 8);
                        field.IsText = Get32(at) == 0;
                        field.At = checked((int)Get32(at + 4));
                        field.Bits = checked((int)Get32(at + 12));
                        if (field.Bits < 1 || (long)field.At + field.Bits > table.RecordSize * 8L || !field.IsText && field.Bits > 32) throw Bad();
                        table.Fields[field.Name] = field;
                        table.Names.Add(field.Name);
                    }
                    if (table.Count > table.Most || table.Records + (long)table.Most * table.RecordSize > data.Length - 4) throw Bad();
                    tables.Add(table);
                    if (name == "PLAY") Players = table;
                    if (name == "TEAM") Teams = table;
                    if (name == "DCHT") Depth = table;
                }
            }
            catch (IndexOutOfRangeException) { throw Bad(); }
            catch (ArgumentOutOfRangeException) { throw Bad(); }
            catch (OverflowException) { throw Bad(); }
            if (Players == null || Teams == null || Depth == null) throw Bad();
            foreach (string field in new string[] { "PGID", "TGID", "PPOS", "POVR", "PSPD", "PFNA", "PLNA" }) if (!Players.Has(field)) throw Bad();
            foreach (string field in new string[] { "PGID", "TGID", "PPOS", "ddep" }) if (!Depth.Has(field)) throw Bad();
            foreach (string field in new string[] { "TGID", "TDNA" }) if (!Teams.Has(field)) throw Bad();
            // The way to find out whether this really is how the file works.
            tables.Sort(delegate(Table a, Table b) { return a.Head.CompareTo(b.Head); });
            byte[] same = ToFile();
            for (int i = 0; i < same.Length; i++) if (same[i] != file[i]) throw Bad();
        }

        static Exception Bad() { return new InvalidDataException("This roster is damaged, or not one of Madden NFL 25."); }

        uint Get32(int at) { return (uint)(data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3]); }
        int Get16(int at) { return data[at] << 8 | data[at + 1]; }
        void Put32(int at, uint value) { for (int i = 0; i < 4; i++) data[at + i] = (byte)(value >> 24 - 8 * i); }
        // The names of tables and fields are stored from the back.
        string Code(int at) { return new string(new char[] { (char)data[at + 3], (char)data[at + 2], (char)data[at + 1], (char)data[at] }); }

        public static bool IsText(Table table, string field) { return table.Fields[field].IsText; }
        public static IEnumerable<string> FieldsOf(Table table) { return table.Names; }

        public uint Number(Table table, int record, string name)
        {
            Field field = table.Fields[name];
            int start = table.Records + record * table.RecordSize;
            uint value = 0;
            for (int bit = field.At; bit < field.At + field.Bits; bit++) value = value << 1 | (uint)(data[start + bit / 8] >> 7 - bit % 8 & 1);
            return value;
        }

        public string Words(Table table, int record, string name)
        {
            Field field = table.Fields[name];
            string text = Encoding.GetEncoding(28591).GetString(data, table.Records + record * table.RecordSize + field.At / 8, field.Bits / 8);
            int end = text.IndexOf('\0');
            return end < 0 ? text : text.Substring(0, end);
        }

        public static uint Largest(Table table, string name) { int bits = table.Fields[name].Bits; return bits == 32 ? uint.MaxValue : (1u << bits) - 1; }

        public void Set(Table table, int record, string name, uint value)
        {
            Field field = table.Fields[name];
            if (field.IsText || value > Largest(table, name)) throw new ArgumentOutOfRangeException(name);
            int start = table.Records + record * table.RecordSize;
            for (int i = 0; i < field.Bits; i++)
            {
                int bit = field.At + field.Bits - 1 - i, mask = 1 << 7 - bit % 8;
                if ((value >> i & 1) != 0) data[start + bit / 8] |= (byte)mask; else data[start + bit / 8] &= (byte)~mask;
            }
        }

        // Null when it is fine
        public static string Unfit(Table table, string name, string text)
        {
            int most = table.Fields[name].Bits / 8;
            if (text.Length > most) return "is longer than " + most + " letters";
            foreach (char c in text) if (c < 32 || c > 255 || c > 126 && c < 160) return "has a letter that the game does not have";
            return null;
        }

        public void Set(Table table, int record, string name, string text)
        {
            if (Unfit(table, name, text) != null) throw new ArgumentOutOfRangeException(name);
            Field field = table.Fields[name];
            int start = table.Records + record * table.RecordSize + field.At / 8;
            Array.Clear(data, start, field.Bits / 8);
            Encoding.GetEncoding(28591).GetBytes(text, 0, text.Length, data, start);
        }

        public void SetCount(Table table, int count)
        {
            if (count < 0 || count > table.Most) throw new InvalidDataException("There is no room for more in this roster.");
            for (int at = table.Records + count * table.RecordSize; at < table.Records + table.Count * table.RecordSize; at++) data[at] = 0;
            table.Count = count;
            data[table.Head + 22] = (byte)(count >> 8);
            data[table.Head + 23] = (byte)count;
        }

        static uint[] sums;

        static uint Sum(byte[] bytes, int from, int to)
        {
            if (sums == null)
            {
                uint[] made = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint value = i << 24;
                    for (int k = 0; k < 8; k++) value = (value & 0x80000000) != 0 ? value << 1 ^ 0x04C11DB7 : value << 1;
                    made[i] = value;
                }
                sums = made;
            }
            uint sum = 0xFFFFFFFF;
            for (int i = from; i < to; i++) sum = sum << 8 ^ sums[sum >> 24 ^ bytes[i]];
            return sum;
        }

        public byte[] ToFile()
        {
            Put32(Start + 20, Sum(data, Start, Start + 20));
            int from = Start + 24;
            foreach (Table table in tables)
            {
                Put32(table.Head, Sum(data, from, table.Head));
                Put32(table.Head + 36, Sum(data, table.Head + 4, table.Head + 36));
                from = table.Head + 40;
            }
            Put32(data.Length - 4, Sum(data, from, data.Length - 4));
            Put32(16, ~Sum(data, 28, Start));
            Put32(20, ~Sum(data, Start, data.Length));
            Put32(24, ~Sum(data, 0, 24));
            return (byte[])data.Clone();
        }
    }

    static class RosterMod
    {
        public const string PlayersFile = "roster.csv", TeamsFile = "teams.csv";

        public static readonly string[] Positions = { "QB", "HB", "FB", "WR", "TE", "LT", "LG", "C", "RG", "RT", "LE", "RE", "DT", "LOLB", "MLB", "ROLB", "CB", "FS", "SS", "K", "P" };

        // The columns with a name of their own. Any other field of the game goes by its four letters.
        static readonly string[] PlayerColumns =
        {
            "first=PFNA", "last=PLNA", "team=TGID", "position=PPOS", "number=PJEN", "age=PAGE", "years=PYRP", "height=PHGT", "weight=PWGT", "overall=POVR",
            "photo=PSXP", "head=PGHE", "skin=PSKI", "hair=PHCL", "announcer=PCMT",
            "speed=PSPD", "acceleration=PACC", "strength=PSTR", "agility=PAGI", "awareness=PAWR", "jumping=PJMP", "stamina=PSTA", "injury=PINJ", "toughness=PTGH",
            "throw power=PTHP", "throw accuracy=PTHA", "short accuracy=PTAS", "medium accuracy=PTAM", "deep accuracy=PTAD", "throw on run=PTOR", "play action=PPLA",
            "carrying=PCAR", "vision=PBCV", "trucking=PLTR", "elusiveness=PELU", "stiff arm=PLSA", "spin=PLSM", "juke=PLJM",
            "catching=PCTH", "catch in traffic=PLCI", "spectacular catch=PLSC", "route running=PLRR", "release=PLRL",
            "run block=PRBK", "pass block=PPBK", "impact block=PLIB",
            "tackle=PTAK", "hit power=PLHT", "power moves=PLPm", "finesse moves=PFMS", "block shedding=PBSG", "pursuit=PLPU", "play recognition=PLPR",
            "man coverage=PLMC", "zone coverage=PLZC", "press=PLPE", "kick power=PKPR", "kick accuracy=PKAC", "kick return=PKRT"
        };
        static readonly string[] TeamColumns = { "overall=TROV", "offense=TROF", "defense=TRDE", "offensive playbook=TOPB", "defensive playbook=TDPB" };
        // What only the game may choose
        static readonly string[] Fixed = { "PGID", "POID", "TGID", "TOID" };

        public class Result
        {
            public int Players, Teams;
            public byte[] File;
        }

        static Exception Wrong(string file, int line, string what) { return new InvalidDataException(file + ", line " + line + ": " + what + "."); }

        // Rows of a table with commas, as a spreadsheet saves it. Each has its line in the file in front.
        static List<KeyValuePair<int, string[]>> ReadTable(string text, string file)
        {
            List<KeyValuePair<int, string[]>> rows = new List<KeyValuePair<int, string[]>>();
            List<string> row = new List<string>();
            StringBuilder cell = new StringBuilder();
            bool quoted = false;
            int line = 1, first = 1;
            text = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n') + "\n";
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\n') line++;
                if (quoted)
                {
                    if (c != '"') cell.Append(c);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                    else quoted = false;
                }
                else if (c == '"') quoted = true;
                else if (c != ',' && c != '\n') cell.Append(c);
                else
                {
                    row.Add(cell.ToString().Trim());
                    cell.Length = 0;
                    if (c == ',') continue;
                    if (row.Exists(delegate(string value) { return value != ""; })) rows.Add(new KeyValuePair<int, string[]>(first, row.ToArray()));
                    row.Clear();
                    first = line;
                }
            }
            if (quoted) throw Wrong(file, first, "a quotation mark has no end");
            if (rows.Count < 2) throw new InvalidDataException(file + " has no changes in it.");
            return rows;
        }

        static string[] FindColumns(string[] titles, string key, string[] known, Roster.Table table, string file)
        {
            string[] fields = new string[titles.Length];
            List<string> seen = new List<string>();
            for (int i = 0; i < titles.Length; i++)
            {
                string title = titles[i].Replace('_', ' ');
                if (string.Equals(title, key, StringComparison.OrdinalIgnoreCase)) fields[i] = "";
                else
                {
                    foreach (string pair in known)
                        if (string.Equals(pair.Split('=')[0], title, StringComparison.OrdinalIgnoreCase)) fields[i] = pair.Split('=')[1];
                    if (fields[i] == null && table.Has(titles[i]) && Array.IndexOf(Fixed, titles[i]) < 0) fields[i] = titles[i];
                }
                if (fields[i] == null || !(fields[i] == "" || table.Has(fields[i]))) throw Wrong(file, 1, "there is no column \"" + titles[i] + "\"");
                if (seen.Contains(fields[i])) throw Wrong(file, 1, "the column \"" + titles[i] + "\" is there twice");
                seen.Add(fields[i]);
            }
            if (!seen.Contains("")) throw Wrong(file, 1, "the column \"" + key + "\" is missing");
            return fields;
        }

        static void SetValue(Roster roster, Roster.Table table, int record, string field, string title, string value, Dictionary<string, uint> teams, string file, int line)
        {
            if (Roster.IsText(table, field))
            {
                string unfit = Roster.Unfit(table, field, value);
                if (unfit != null) throw Wrong(file, line, "\"" + value + "\" " + unfit);
                roster.Set(table, record, field, value);
                return;
            }
            uint number;
            if (field == "TGID")
            {
                if (!teams.TryGetValue(value, out number)) throw Wrong(file, line, "there is no team \"" + value + "\"");
            }
            else if (field == "PPOS")
            {
                int at = Array.FindIndex(Positions, delegate(string name) { return string.Equals(name, value, StringComparison.OrdinalIgnoreCase); });
                if (at < 0) throw Wrong(file, line, "there is no position \"" + value + "\"");
                number = (uint)at;
            }
            else
            {
                uint least = 0, most = Roster.Largest(table, field);
                if (title != field)  // One of the columns above
                {
                    if (field == "PWGT") { least = 160; most = 400; }
                    else if (field == "PHGT") { least = 60; most = 90; }
                    // The highest ones in the game's own roster
                    else if (field == "PSXP") most = 6325;
                    else if (field == "PGHE") { least = 1; most = 233; }
                    else if (field == "PSKI") most = 2;
                    else if (field == "PHCL") most = 4;
                    else if (field == "PCMT") most = 5618;
                    else most = Math.Min(most, 99);
                }
                if (!uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number < least || number > most)
                    throw Wrong(file, line, title + " is \"" + value + "\", but must be a number from " + least + " to " + most);
                // The game stores what is above 160 pounds.
                if (title != field && field == "PWGT") number -= 160;
            }
            roster.Set(table, record, field, number);
        }

        // The announcers say no name for a player with this one.
        const uint NoName = 1;

        // A new last name makes a new player. He must not have the photo of the old one, or be called by the old name. The
        // announcers have most last names that are in the roster already.
        static void Rename(Roster roster, int player, string last, Dictionary<string, uint> spoken)
        {
            uint name;
            if (string.Equals(last, roster.Words(roster.Players, player, "PLNA"), StringComparison.OrdinalIgnoreCase)) return;
            if (roster.Players.Has("PSXP")) roster.Set(roster.Players, player, "PSXP", 0);
            if (roster.Players.Has("PCMT")) roster.Set(roster.Players, player, "PCMT", spoken.TryGetValue(last, out name) ? name : NoName);
        }

        static int Change(Roster roster, Roster.Table table, string text, string file, string key, string[] known, Dictionary<string, int> records, Dictionary<string, uint> teams)
        {
            List<KeyValuePair<int, string[]>> rows = ReadTable(text, file);
            string[] titles = rows[0].Value, fields = FindColumns(titles, key, known, table, file);
            int keyAt = Array.IndexOf(fields, "");
            HashSet<int> done = new HashSet<int>();
            int last = table == roster.Players ? Array.IndexOf(fields, "PLNA") : -1;
            Dictionary<string, uint> spoken = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            if (last >= 0 && table.Has("PCMT"))
                for (int i = 0; i < table.Count; i++)
                    if (roster.Number(table, i, "PCMT") > NoName) spoken[roster.Words(table, i, "PLNA")] = roster.Number(table, i, "PCMT");
            for (int i = 1; i < rows.Count; i++)
            {
                string[] row = rows[i].Value;
                int line = rows[i].Key, record;
                if (row.Length > titles.Length) throw Wrong(file, line, "it has more values than there are columns");
                string who = keyAt < row.Length ? row[keyAt] : "";
                if (!records.TryGetValue(who, out record)) throw Wrong(file, line, "there is no " + (key == "id" ? "player with the id" : "team") + " \"" + who + "\" in your roster");
                if (!done.Add(record)) throw Wrong(file, line, "\"" + who + "\" is there twice");
                // First, so that the columns of the pack win.
                if (last >= 0 && last < row.Length && row[last] != "") Rename(roster, record, row[last], spoken);
                for (int k = 0; k < row.Length; k++)
                    // An empty value changes nothing.
                    if (k != keyAt && row[k] != "") SetValue(roster, table, record, fields[k], titles[k], row[k], teams, file, line);
            }
            return done.Count;
        }

        static void AddTeam(Dictionary<string, uint> teams, Dictionary<string, int> records, Roster roster, int record)
        {
            string name = roster.Words(roster.Teams, record, "TDNA");
            teams[name] = roster.Number(roster.Teams, record, "TGID");
            records[name] = record;
        }

        // The changes of a pack in a copy of a roster. Either text can be null.
        public static Result Apply(byte[] file, string players, string teams)
        {
            Roster roster = new Roster(file);
            Dictionary<string, uint> teamIds = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> teamRecords = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase), playerRecords = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < roster.Teams.Count; i++) AddTeam(teamIds, teamRecords, roster, i);
            uint[] before = new uint[roster.Players.Count], overall = new uint[roster.Players.Count];
            for (int i = 0; i < roster.Players.Count; i++)
            {
                playerRecords[roster.Number(roster.Players, i, "PGID").ToString(CultureInfo.InvariantCulture)] = i;
                before[i] = Place(roster, i);
                overall[i] = roster.Number(roster.Players, i, "POVR");
            }
            Result result = new Result();
            if (players != null) result.Players = Change(roster, roster.Players, players, PlayersFile, "id", PlayerColumns, playerRecords, teamIds);
            if (teams != null) result.Teams = Change(roster, roster.Teams, teams, TeamsFile, "team", TeamColumns, teamRecords, teamIds);
            HashSet<uint> moved = new HashSet<uint>();
            for (int i = 0; i < before.Length; i++)
                if (Place(roster, i) != before[i] || roster.Number(roster.Players, i, "POVR") != overall[i]) { moved.Add(before[i]); moved.Add(Place(roster, i)); }
            HashSet<uint> changed = new HashSet<uint>();
            foreach (uint place in moved) changed.Add(place >> 8);
            foreach (uint team in changed) OrderTeam(roster, team, moved);
            result.File = roster.ToFile();
            return result;
        }

        static uint Place(Roster roster, int player) { return roster.Number(roster.Players, player, "TGID") << 8 | roster.Number(roster.Players, player, "PPOS"); }

        // Who plays the special roles of the depth chart: kick return, punt return, kickoff, long snapper and third down back.
        static bool Fits(uint role, uint position)
        {
            if (role < 21) return role == position;
            if (role == 21 || role == 22) return position == 1 || position == 3 || position == 16;
            if (role == 23) return position == 19 || position == 20;
            if (role == 24) return position == 4 || position >= 5 && position <= 9;
            return role == 25 && position == 1;
        }

        // Orders the positions of a team that somebody left or joined, or where an overall changed, the best first. All others stay as
        // the player has them, and so do the special roles while everybody in them still fits.
        static void OrderTeam(Roster roster, uint team, HashSet<uint> moved)
        {
            List<int> players = new List<int>();
            Dictionary<uint, int> byId = new Dictionary<uint, int>();
            for (int i = 0; i < roster.Players.Count; i++)
                if (roster.Number(roster.Players, i, "TGID") == team) { players.Add(i); byId[roster.Number(roster.Players, i, "PGID")] = i; }
            SortedDictionary<uint, List<int>> roles = new SortedDictionary<uint, List<int>>();
            for (int i = 0; i < roster.Depth.Count; i++)
            {
                if (roster.Number(roster.Depth, i, "TGID") != team) continue;
                uint role = roster.Number(roster.Depth, i, "PPOS");
                if (!roles.ContainsKey(role)) roles[role] = new List<int>();
                roles[role].Add(i);
            }
            // Free agents have none.
            if (roles.Count == 0) return;
            List<int> empty = new List<int>();
            foreach (KeyValuePair<uint, List<int>> role in roles)
            {
                List<int> records = role.Value, order = players.FindAll(delegate(int player) { return Fits(role.Key, roster.Number(roster.Players, player, "PPOS")); });
                records.Sort(delegate(int a, int b) { return roster.Number(roster.Depth, a, "ddep").CompareTo(roster.Number(roster.Depth, b, "ddep")); });
                if (role.Key < 21 && !moved.Contains(team << 8 | role.Key)) continue;
                if (role.Key >= 21 && records.TrueForAll(delegate(int record)
                {
                    int now;
                    return byId.TryGetValue(roster.Number(roster.Depth, record, "PGID"), out now) && order.Contains(now);
                })) continue;
                string by = role.Key == 21 || role.Key == 22 ? "PSPD" : role.Key == 23 && roster.Players.Has("PKPR") ? "PKPR" : "POVR";
                order.Sort(delegate(int a, int b)
                {
                    int better = roster.Number(roster.Players, b, by).CompareTo(roster.Number(roster.Players, a, by));
                    return better != 0 ? better : a.CompareTo(b);
                });
                if (order.Count == 0 && role.Key < 21)
                    throw new InvalidDataException("After these changes, the " + NameOf(roster, team) + " have nobody at " + Positions[role.Key] + ".");
                for (int i = 0; i < records.Count; i++)
                {
                    if (i >= order.Count) { empty.Add(records[i]); continue; }
                    roster.Set(roster.Depth, records[i], "PGID", roster.Number(roster.Players, order[i], "PGID"));
                    roster.Set(roster.Depth, records[i], "ddep", (uint)i);
                }
            }
            // The last record takes the place of one that is not needed.
            empty.Sort();
            for (int i = empty.Count - 1; i >= 0; i--)
            {
                int last = roster.Depth.Count - 1;
                if (empty[i] != last)
                    foreach (string field in Roster.FieldsOf(roster.Depth)) roster.Set(roster.Depth, empty[i], field, roster.Number(roster.Depth, last, field));
                roster.SetCount(roster.Depth, last);
            }
        }

        static string NameOf(Roster roster, uint team)
        {
            for (int i = 0; i < roster.Teams.Count; i++) if (roster.Number(roster.Teams, i, "TGID") == team) return roster.Words(roster.Teams, i, "TDNA");
            return "players";
        }

        static string Cell(string text) { return text.IndexOfAny(new char[] { ',', '"', '\n' }) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\""; }

        // All players of a roster as a table, for people who make a pack. It is the game's, so it is not to be shared.
        public static string List(byte[] file)
        {
            Roster roster = new Roster(file);
            Dictionary<uint, string> teams = new Dictionary<uint, string>();
            for (int i = 0; i < roster.Teams.Count; i++) teams[roster.Number(roster.Teams, i, "TGID")] = roster.Words(roster.Teams, i, "TDNA");
            StringBuilder text = new StringBuilder("id");
            foreach (string pair in PlayerColumns) text.Append(',').Append(pair.Split('=')[0]);
            text.Append("\r\n");
            for (int i = 0; i < roster.Players.Count; i++)
            {
                text.Append(roster.Number(roster.Players, i, "PGID"));
                foreach (string pair in PlayerColumns)
                {
                    string field = pair.Split('=')[1], value;
                    if (Roster.IsText(roster.Players, field)) value = roster.Words(roster.Players, i, field);
                    else
                    {
                        uint number = roster.Number(roster.Players, i, field);
                        if (field == "TGID") { if (!teams.TryGetValue(number, out value)) value = ""; }
                        else if (field == "PPOS") value = number < Positions.Length ? Positions[number] : "";
                        else value = (field == "PWGT" ? number + 160 : number).ToString(CultureInfo.InvariantCulture);
                    }
                    text.Append(',').Append(Cell(value));
                }
                text.Append("\r\n");
            }
            return text.ToString();
        }
    }
}
