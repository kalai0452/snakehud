// hud.json -> Model (what the collector saw) -> Board (the plan's rules 1 to 8) -> bands on the snake.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SnakeHud
{
    enum State { Working, Needs, Done, Anti, Failed, More }

    class Band
    {
        public string Name;
        public State State;
        public double Ctx;       // 0..1, how full the chat is
        public Band(string name, State state, double ctx) { Name = name; State = state; Ctx = ctx; }
    }

    class Session
    {
        public string Id, Title, Sub, Proj, Status, Entry, Host;
        public double Age, Since, Fresh, Out, Ctx = -1;      // Ctx: percent full, -1 = not known
        public bool Finished, Auto;
    }

    class AntiTask
    {
        public string Id, Title, Acct, Owner, Status, Last, Kind, Log;
        public double Prog = -1, Elapsed, Age;
        public bool Auth, Quota;
        public string Label { get { return Kind == "task" ? "#" + Id : Data.ShortName(Title); } }
        public bool Background { get { return Status == "idle" || Title.StartsWith("keepalive", StringComparison.OrdinalIgnoreCase); } }
        public bool Bad { get { return Status == "failed" || Status == "stalled"; } }
    }

    class Model
    {
        public double T, Use5 = -1, UseWeek = -1, UseAge;
        public List<Session> Sessions = new List<Session>();
        public List<AntiTask> Tasks = new List<AntiTask>();
    }

    static class Data
    {
        public static string ReadShared(string path)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader r = new StreamReader(f, Encoding.UTF8))
                        return r.ReadToEnd();
                }
                catch (IOException)
                {
                    if (attempt >= 1) throw;          // hud.json can be replaced while we read: retry once
                    System.Threading.Thread.Sleep(50);
                }
            }
        }

        static object Get(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) ? v : null; }
        static string Str(Dictionary<string, object> d, string key) { return (Get(d, key) as string) ?? ""; }
        static double Num(Dictionary<string, object> d, string key, double missing) { object v = Get(d, key); return v is double ? (double)v : missing; }
        static bool Yes(Dictionary<string, object> d, string key) { return object.Equals(Get(d, key), true); }

        static IEnumerable<Dictionary<string, object>> Rows(Dictionary<string, object> root, string key)
        {
            List<object> list = Get(root, key) as List<object>;
            if (list == null) yield break;
            foreach (object o in list) { Dictionary<string, object> d = o as Dictionary<string, object>; if (d != null) yield return d; }
        }

        public static Model Load(string path)
        {
            Dictionary<string, object> root = Json.Parse(ReadShared(path)) as Dictionary<string, object>;
            if (root == null) throw new FormatException("hud.json: not an object");
            if (!(Get(root, "sessions") is List<object>)) throw new FormatException("hud.json: no sessions list");
            Model m = new Model();
            m.T = Num(root, "t", 0);
            Dictionary<string, object> use = Get(root, "usage") as Dictionary<string, object>;
            if (use != null) { m.Use5 = Num(use, "session", -1); m.UseWeek = Num(use, "week", -1); m.UseAge = Num(use, "age", 0); }
            foreach (string key in new string[] { "sessions", "auto" })
                foreach (Dictionary<string, object> d in Rows(root, key))
                {
                    Session s = new Session();
                    s.Id = Str(d, "id"); s.Title = Str(d, "title"); s.Sub = Str(d, "sub"); s.Proj = Str(d, "proj"); s.Status = Str(d, "status");
                    s.Age = Num(d, "age", 0); s.Since = Num(d, "since", 0); s.Fresh = Num(d, "fresh", 0); s.Out = Num(d, "out", 0);
                    s.Ctx = Num(d, "ctx_pct", -1); s.Finished = Yes(d, "finished"); s.Entry = Str(d, "entry"); s.Host = Str(d, "host"); s.Auto = key == "auto";
                    m.Sessions.Add(s);
                }
            foreach (Dictionary<string, object> d in Rows(root, "anti"))
            {
                AntiTask a = new AntiTask();
                a.Id = Str(d, "id"); a.Title = Str(d, "title"); a.Acct = Str(d, "acct"); a.Owner = Str(d, "owner"); a.Status = Str(d, "status");
                a.Last = Str(d, "last"); a.Kind = Str(d, "kind"); a.Log = Str(d, "log");
                a.Prog = Num(d, "prog", -1); a.Elapsed = Num(d, "elapsed", 0); a.Age = Num(d, "age", 0);
                a.Auth = Yes(d, "auth"); a.Quota = Yes(d, "quota");
                m.Tasks.Add(a);
            }
            return m;
        }

        // the bands of a test or picture file, with the file's own time as "now"
        public static List<Band> Fixture(string path)
        {
            Model m = Load(path);
            return new Board().Bands(m, m.T);
        }

        // First words of the title that fit in 12 letters.
        public static string ShortName(string title)
        {
            if (title == null || title.Trim().Length == 0) return "session";
            string[] words = title.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            string name = words[0];
            if (name.Length > Cfg.NameLetters) return name.Substring(0, Cfg.NameLetters);
            for (int i = 1; i < words.Length && name.Length + 1 + words[i].Length <= Cfg.NameLetters; i++) name += " " + words[i];
            return name;
        }
    }

    // When to make the "needs you" sound: once for every session that starts waiting, then a few reminders while it still does.
    class Nudge
    {
        class Wait { public double Next; public int Left; }
        readonly Dictionary<string, Wait> waits = new Dictionary<string, Wait>();

        public bool Due(IList<string> waiting, double now)
        {
            bool due = false;
            List<string> gone = new List<string>();
            foreach (string id in waits.Keys) if (!waiting.Contains(id)) gone.Add(id);
            foreach (string id in gone) waits.Remove(id);
            foreach (string id in waiting)
            {
                Wait w;
                if (!waits.TryGetValue(id, out w)) { w = new Wait(); w.Left = Cfg.Reminders; waits[id] = w; }
                else if (w.Left > 0 && now >= w.Next) w.Left--;
                else continue;
                w.Next = now + Cfg.RemindEvery;
                due = true;
            }
            return due;
        }
    }

    // Decides what is on the snake. Remembers who came first (so bands do not swap places) and which failures were seen.
    class Board
    {
        class Item { public Band Band; public int Rank, Seq; public string Owner; public bool Task; public string Id; }

        readonly Dictionary<string, int> seq = new Dictionary<string, int>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        readonly HashSet<string> seen = new HashSet<string>();
        int next;

        public static State? StateOf(Session s, double late)
        {
            if (s.Status == "attention") return State.Needs;
            if (s.Status == "working") return State.Working;
            if (s.Finished && s.Since + late < Cfg.DoneSeconds) return State.Done;
            return null;
        }

        public static State? StateOf(AntiTask a, double late)
        {
            if (a.Status == "running") return State.Anti;
            if (a.Status == "done" && a.Age + late < Cfg.AntiDoneSeconds) return State.Done;
            if (a.Bad && a.Age + late < Cfg.FailedSeconds) return State.Failed;
            return null;
        }

        // the details panel was opened: failures have been seen and leave the snake
        public void MarkSeen(Model m)
        {
            if (m != null) foreach (AntiTask a in m.Tasks) if (a.Bad) seen.Add(a.Id);
        }

        int Seq(string id)
        {
            int n;
            if (!seq.TryGetValue(id, out n)) { n = next++; seq[id] = n; }
            return n;
        }

        // "BOM", then "BOM 2": a name stays with its session as long as the session is known
        string Name(string id, string wanted, HashSet<string> alive)
        {
            string have;
            if (names.TryGetValue(id, out have) && (have == wanted || (have.StartsWith(wanted + " ") && IsNumber(have.Substring(wanted.Length + 1))))) return have;
            HashSet<string> taken = new HashSet<string>();
            foreach (KeyValuePair<string, string> p in names) if (p.Key != id && alive.Contains(p.Key)) taken.Add(p.Value);
            string name = wanted;
            for (int n = 2; taken.Contains(name); n++) name = wanted + " " + n;
            names[id] = name;
            return name;
        }

        static bool IsNumber(string s) { int n; return int.TryParse(s, out n); }

        static double Fat(double pct) { return pct < 0 ? 0 : Math.Min(1, Math.Round(pct / 5) * 0.05); }      // steps of 5%, so it is not redrawn for every token

        public static List<Band> NoData()
        {
            List<Band> l = new List<Band>();
            l.Add(new Band("! no data", State.Failed, 0));
            return l;
        }

        // now = seconds since 1970; late = how old the file is
        public List<Band> Bands(Model m, double now)
        {
            double late = Math.Max(0, now - m.T);
            if (late > Cfg.StaleSeconds) return NoData();
            HashSet<string> alive = new HashSet<string>();
            foreach (Session s in m.Sessions) alive.Add(s.Id);
            foreach (AntiTask a in m.Tasks) alive.Add("a" + a.Id);

            List<Item> items = new List<Item>();
            foreach (Session s in m.Sessions)
            {
                State? st = StateOf(s, late);
                if (s.Auto || st == null) continue;
                Item it = new Item();
                it.Id = s.Id; it.Seq = Seq(s.Id);
                it.Rank = st == State.Needs ? 0 : st == State.Working ? 2 : 3;
                string name = Name(s.Id, Data.ShortName(s.Title), alive);
                it.Band = new Band(st == State.Needs ? name + " needs you" : name, st.Value, Fat(s.Ctx));
                items.Add(it);
            }
            foreach (AntiTask a in m.Tasks)
            {
                State? st = StateOf(a, late);
                if (!a.Bad) seen.Remove(a.Id);                       // a re-used task may fail again
                if (st == null || a.Background || (a.Bad && seen.Contains(a.Id))) continue;
                Item it = new Item();
                it.Id = "a" + a.Id; it.Seq = Seq(it.Id); it.Task = true; it.Owner = a.Owner;
                it.Rank = st == State.Failed ? 1 : st == State.Anti ? 2 : 3;
                string name = a.Kind == "task" ? a.Label : Name(it.Id, a.Label, alive);
                it.Band = new Band(st == State.Failed ? "! " + name.TrimStart('#') + " " + a.Status : name, st.Value, 0);
                items.Add(it);
            }
            Forget(alive);

            items.Sort(delegate(Item x, Item y) { return x.Rank != y.Rank ? x.Rank.CompareTo(y.Rank) : x.Seq.CompareTo(y.Seq); });
            int over = Math.Max(0, items.Count - Cfg.MaxBands);
            if (over > 0) items.RemoveRange(Cfg.MaxBands, over);

            // order on the body: needs you, failed, then each session with its own tasks behind it, then tasks without an owner
            List<Band> bands = new List<Band>();
            List<Item> loose = new List<Item>();
            foreach (Item it in items)
            {
                if (it.Task && it.Band.State != State.Failed)
                {
                    if (!items.Exists(delegate(Item o) { return !o.Task && o.Id == it.Owner; })) loose.Add(it);
                    continue;
                }
                bands.Add(it.Band);
                if (!it.Task) foreach (Item t in items) if (t.Task && t.Band.State != State.Failed && t.Owner == it.Id) bands.Add(t.Band);
            }
            foreach (Item it in loose) bands.Add(it.Band);
            if (over > 0) bands.Add(new Band("+" + over, State.More, 0));
            return bands;
        }

        void Forget(HashSet<string> alive)
        {
            List<string> gone = new List<string>();
            foreach (string id in seq.Keys) if (!alive.Contains(id)) gone.Add(id);
            foreach (string id in gone) { seq.Remove(id); names.Remove(id); seen.Remove(id.Substring(1)); }
        }

        public static string Signature(List<Band> bands)
        {
            StringBuilder s = new StringBuilder();
            foreach (Band b in bands) s.Append(b.Name).Append('|').Append((int)b.State).Append('|').Append((int)Math.Round(b.Ctx * 100)).Append(';');
            return s.ToString();
        }
    }
}
