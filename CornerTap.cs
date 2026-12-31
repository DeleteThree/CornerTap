using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class Pt { public float X, Y; }

enum GKind { Tap, Double, Hold, Roll, Swipe, Diagonal, Edge } // Swipe and later move the finger

// The gesture table. Gesture ids are "fingers-name": 1-tap, 2-left, 4-upright and so on.
class GestureDef {
    public string Name, Label; public GKind Kind;
    GestureDef(string name, string label, GKind kind) { Name = name; Label = label; Kind = kind; }
    public static readonly string[] FN = { "One finger", "Two fingers", "Three fingers", "Four fingers" };
    public static readonly GestureDef[] All = {
        new GestureDef("tap", "Tap", GKind.Tap), new GestureDef("double", "Double tap", GKind.Double), new GestureDef("hold", "Hold", GKind.Hold),
        new GestureDef("rollright", "Tap left to right", GKind.Roll), new GestureDef("rollleft", "Tap right to left", GKind.Roll),
        new GestureDef("left", "Swipe left", GKind.Swipe), new GestureDef("right", "Swipe right", GKind.Swipe),
        new GestureDef("up", "Swipe up", GKind.Swipe), new GestureDef("down", "Swipe down", GKind.Swipe),
        new GestureDef("upleft", "Swipe up-left", GKind.Diagonal), new GestureDef("upright", "Swipe up-right", GKind.Diagonal),
        new GestureDef("downleft", "Swipe down-left", GKind.Diagonal), new GestureDef("downright", "Swipe down-right", GKind.Diagonal),
        new GestureDef("edgeleft", "Swipe from left edge", GKind.Edge), new GestureDef("edgeright", "Swipe from right edge", GKind.Edge),
        new GestureDef("edgetop", "Swipe from top edge", GKind.Edge), new GestureDef("edgebottom", "Swipe from bottom edge", GKind.Edge) };
    // Where an id's gesture is in the table, or -1.
    public static int Index(string id) {
        for (int i = 0; i < All.Length; i++) if (string.CompareOrdinal(id, 2, All[i].Name, 0, int.MaxValue) == 0) return i;
        return -1;
    }
    // Edge swipes are for one finger only, taps in a direction for two or more.
    public static bool Fits(GKind kind, int fingers) { return kind == GKind.Edge ? fingers == 1 : kind != GKind.Roll || fingers > 1; }
    // Fingers 1-4 and a name from the table that fits them.
    public static bool Valid(string id) {
        if (id.Length < 3 || id[0] < '1' || id[0] > '4' || id[1] != '-') return false;
        int i = Index(id); return i >= 0 && Fits(All[i].Kind, id[0] - '0');
    }
    public static GKind KindOf(string id) { return All[Index(id)].Kind; }
    public static string Full(string id) { return FN[id[0] - '1'] + ", " + All[Index(id)].Label.ToLowerInvariant(); }
}

enum DeedType { Key, Open, Text, Steps, Toggle, Popup, Pause, HoldButton, Scroll }
enum Place { Gesture, Choice, Step } // Choice is a toggle side or a popup choice

// What a gesture does. Value holds the keys, the Open target or the text; Kids the steps, sides or choices.
class Deed {
    public DeedType Type; public string Value = "", Args = "", Name = ""; public bool Enter; public int Wait;
    public List<Deed> Kids = new List<Deed>();
    public const int MaxSteps = 20, MaxChoices = 12, MinWait = 50, MaxWait = 60000;
    // For Scroll: how fast the wheel follows, and how long it coasts after the lift, in ms.
    public int Speed = 2500, Coast = 325;
    public const int MinSpeed = 500, MaxSpeed = 10000, MaxCoast = 1000;
    // True if this gesture can have this kind of action. A null id is an action inside another.
    public static bool Fits(DeedType t, string id) {
        if (t == DeedType.HoldButton) return id != null && GestureDef.KindOf(id) == GKind.Hold;
        if (t == DeedType.Scroll) return id != null && id[0] != '1' && GestureDef.KindOf(id) == GKind.Swipe;
        return true;
    }
    public static Deed Key(string keys) { Deed d = new Deed(); d.Value = keys; return d; }
    public static bool Allowed(Place place, DeedType t) {
        if (t == DeedType.Pause) return place == Place.Step;
        return place == Place.Gesture || t == DeedType.Key || t == DeedType.Open || t == DeedType.Text || (place == Place.Choice && t == DeedType.Steps);
    }
    public Deed Clone() {
        Deed d = (Deed)MemberwiseClone(); d.Kids = new List<Deed>(); foreach (Deed k in Kids) d.Kids.Add(k.Clone()); return d;
    }
    static string Count(int n, string what) { return n + " " + what + (n == 1 ? "" : "s"); }
    // At most n characters and "...", never splitting an emoji.
    public static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, char.IsHighSurrogate(s[n - 1]) ? n - 1 : n) + "..."; }
    // The short name.
    public string Label() {
        switch (Type) {
            case DeedType.Open: return "Open: " + Short(Value);
            case DeedType.Text: return "Type: " + Value.Replace("\r", "").Replace('\n', ' ');
            case DeedType.Steps: return Count(Kids.Count, "step");
            case DeedType.Toggle: return "Toggle: " + string.Join(" / ", Kids.ConvertAll<string>(delegate(Deed k) { return k.Label(); }).ToArray());
            case DeedType.Popup: return "Popup: " + Count(Kids.Count, "choice");
            case DeedType.Pause: return "Pause " + (Wait / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + " s";
            case DeedType.HoldButton: return "Hold " + Value + " button";
            case DeedType.Scroll: return "Scroll, speed " + Speed + ", coasting " + Coast + " ms";
            default: return KeySender.Show(Value);
        }
    }
    // A file or folder by its name without the extension; an address (two or more letters and a colon) as it is.
    // Done by hand: the Path functions throw on some of what can be typed here.
    static string Short(string target) {
        if (target.IndexOf(':') > 1 || target.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) return target;
        string s = target.TrimEnd('\\', '/'); s = s.Substring(s.LastIndexOfAny(new char[] { '\\', '/' }) + 1);
        int dot = s.LastIndexOf('.'); if (dot > 0) s = s.Substring(0, dot);
        return s.Length == 0 ? target : s;
    }
    // Everything it does, a line for each part.
    public string Details() { StringBuilder b = new StringBuilder(); Tell(b, ""); return b.ToString(); }
    void Tell(StringBuilder b, string pad) {
        string inner = pad + "  ";
        if (Type == DeedType.Open) { b.Append("Open: " + Value); if (Args.Length > 0) b.Append("\n" + inner + "Arguments: " + Args); }
        else if (Type == DeedType.Text) { b.Append("Type: " + Value.Replace("\n", "\n" + inner)); if (Enter) b.Append("\n" + inner + "Then press Enter"); }
        else b.Append(Type == DeedType.Toggle ? "Toggle" : Label());
        for (int i = 0; i < Kids.Count; i++) {
            string head = Type == DeedType.Toggle ? (i == 0 ? "First" : "Then") : Type == DeedType.Popup && Kids[i].Name.Length > 0 ? Kids[i].Name : null;
            b.Append("\n" + inner + (head == null ? (i + 1) + ". " : head + ": ")); Kids[i].Tell(b, inner);
        }
    }
}

// A rectangle on the pad (0..1) and what each gesture in it does.
class Zone {
    public string Name = "Zone", When = ""; // When is only used while reading version 2 settings
    public float L, T, R, B;
    public SortedDictionary<string, Deed> Act = new SortedDictionary<string, Deed>();
    public HashSet<string> Override = new HashSet<string>(); // gestures used here although Windows has them
    public bool Contains(float x, float y) { return x >= L && x <= R && y >= T && y <= B; }
    public bool HasSwipe(int fingers) {
        foreach (string k in Act.Keys) if (k[0] == (char)('0' + fingers) && GestureDef.KindOf(k) >= GKind.Swipe) return true;
        return false;
    }
    // True if a touch starting here could be one of this zone's swipes, so the pointer has to be held.
    public bool HoldsPointer(int fingers, float x, float y) { return HoldsPointer(fingers, x, y, null); }
    // skip: the gestures that count as not set.
    public bool HoldsPointer(int fingers, float x, float y, Func<string, bool> skip) {
        foreach (string k in Act.Keys) {
            if (k[0] != (char)('0' + fingers) || (skip != null && skip(k))) continue;
            GKind kind = GestureDef.KindOf(k);
            if (kind == GKind.Swipe || kind == GKind.Diagonal || (kind == GKind.Edge && InStrip(k.Substring(2), x, y))) return true;
        }
        return false;
    }
    // The strip along the rim where an edge swipe has to start.
    public static bool InStrip(string edge, float x, float y) {
        return edge == "edgeleft" ? x <= .05f : edge == "edgeright" ? x >= .95f : edge == "edgetop" ? y <= .07f : edge == "edgebottom" && y >= .90f;
    }
    // What to say about an edge swipe in a zone that doesn't reach its strip, or null.
    public string Warning(string id) {
        if (GestureDef.KindOf(id) != GKind.Edge) return null;
        string e = id.Substring(2);
        return InStrip(e, e == "edgeright" ? R : L, e == "edgebottom" ? B : T) ? null : "Zone must touch the " + e.Substring(4) + " edge";
    }
    // The ids set here, by fingers and then in table order.
    public List<string> Ids() {
        List<string> r = new List<string>(Act.Keys);
        r.Sort(delegate(string a, string b) { return a[0] != b[0] ? a[0] - b[0] : GestureDef.Index(a) - GestureDef.Index(b); });
        return r;
    }
    // The gestures to offer for this many fingers. old, the id being edited, is always among them.
    public List<GestureDef> Offers(int fingers, string old) {
        return new List<GestureDef>(GestureDef.All).FindAll(delegate(GestureDef g) {
            string id = fingers + "-" + g.Name; return GestureDef.Fits(g.Kind, fingers) && (g.Kind != GKind.Edge || id == old || Warning(id) == null);
        });
    }
    public Zone Clone() {
        Zone z = (Zone)MemberwiseClone(); z.Act = new SortedDictionary<string, Deed>();
        foreach (KeyValuePair<string, Deed> a in Act) z.Act[a.Key] = a.Value.Clone();
        z.Override = new HashSet<string>(Override);
        return z;
    }
}

// A set of zones and the windows it applies to: everywhere or certain apps, optionally narrowed by window title.
// Where two fit a window, the one higher in the list wins. The one marked Default fits every window.
class Profile {
    public string Name = "New profile", Apps = "", Title = ""; public bool InApps, IsDefault;
    public List<Zone> Zones = new List<Zone>();
    public static bool Blank(string s) { return s.Trim(' ', ';').Length == 0; }
    // The order before version 8, kept to sort older files: app + title, then title, then app, then everywhere.
    public int Score { get { return (Blank(Title) ? 0 : 2) + (InApps ? 1 : 0); } }
    public Profile Clone() {
        Profile p = (Profile)MemberwiseClone(); p.Zones = new List<Zone>(); foreach (Zone z in Zones) p.Zones.Add(z.Clone()); return p;
    }
    // An app's name as it is matched: trimmed, without .exe.
    public static string Bare(string a) { a = a.Trim(); return a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a.Substring(0, a.Length - 4) : a; }
    public bool Matches(string title, string app) {
        if (InApps) {
            bool hit = false;
            foreach (string a0 in Apps.Split(';')) {
                string a = Bare(a0);
                if (a.Length > 0 && string.Equals(a, app, StringComparison.OrdinalIgnoreCase)) hit = true;
            }
            if (!hit) return false;
        }
        if (Blank(Title)) return true;
        foreach (string t0 in Title.Split(';')) { string t = t0.Trim(); if (t.Length > 0 && title.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) return true; }
        return false;
    }
}

// The limits of a touch with one number of fingers. Roll: first to last landing at least, in ms.
// Spacing: the least gap between landings for a roll, as a share of the pad width; 0 is off.
class Limits {
    public int Tap = 350; public int Roll; public float Spacing; public float Swipe = 0.07f;
    public int Hold = 500; // how long the fingers rest before a hold runs, in ms
    public Limits Clone() { return (Limits)MemberwiseClone(); }
}

class Config {
    Limits[] rows = { new Limits(), new Limits { Roll = 25 }, new Limits { Roll = 40 }, new Limits { Roll = 70 } };
    public Limits Of(int fingers) { return rows[Math.Max(1, Math.Min(4, fingers)) - 1]; }
    public bool Log = true; public int LogDays = 7;
    public List<Profile> Profiles = new List<Profile>();

    public Config Clone() {
        Config c = new Config(); c.Log = Log; c.LogDays = LogDays;
        for (int i = 0; i < rows.Length; i++) c.rows[i] = rows[i].Clone();
        foreach (Profile p in Profiles) c.Profiles.Add(p.Clone());
        return c;
    }
    Zone First(Func<Zone, bool> want, Func<Profile, bool> ok) {
        foreach (Profile p in Profiles) {
            foreach (Zone z in p.Zones) if (want(z)) { if (ok(p)) return z; break; }
        }
        return null;
    }
    // The gestures Windows has taken; null: none. A zone's action for one is ignored unless the zone overrides it.
    // Asked on the input path, so it must not read the registry.
    public Func<string, bool> Locked;
    public Func<Zone, string, bool> Barred; // what may not run where the fingers are now
    bool Off(Zone z, string id) { return Barred != null && Barred(z, id) || Locked != null && Locked(id) && !z.Override.Contains(id); }
    bool Has(Zone z, string id) { return z.Act.ContainsKey(id) && !Off(z, id); }
    public Zone Find(string g, float x, float y, Func<Profile, bool> ok) {
        return First(delegate(Zone z) { return Has(z, g) && z.Contains(x, y); }, ok);
    }
    // True if a gesture with one finger is set where this point is.
    public bool HasOne(float x, float y, Func<Profile, bool> ok) {
        return First(delegate(Zone z) { if (z.Contains(x, y)) foreach (string k in z.Act.Keys) if (k[0] == '1' && !Off(z, k)) return true; return false; }, ok) != null;
    }
    public bool HasSwipe(int fingers, float x, float y, Func<Profile, bool> ok) {
        return First(delegate(Zone z) { return z.HoldsPointer(fingers, x, y, delegate(string k) { return Off(z, k); }) && z.Contains(x, y); }, ok) != null;
    }
    // The zone holding the start point for the first of these ids it can find. A profile is asked
    // for all of them before the next one, in list order.
    public Zone Resolve(string[] ids, float x, float y, Func<Profile, bool> ok, out string id) {
        foreach (Profile p in Profiles) {
            foreach (string g in ids) {
                Zone z = p.Zones.Find(delegate(Zone q) { return Has(q, g) && q.Contains(x, y); });
                if (z == null) continue;
                if (ok(p)) { id = g; return z; }
                break;
            }
        }
        id = null; return null;
    }
    static float F(string s) { return Math.Max(0, Math.Min(1, float.Parse(s.Trim(), CultureInfo.InvariantCulture) / 100f)); }
    static string P(float f) { return (f * 100).ToString("0.#", CultureInfo.InvariantCulture); }
    static void SetRect(Zone z, string[] p, int i) { z.L = F(p[i]); z.T = F(p[i + 1]); z.R = F(p[i + 2]); z.B = F(p[i + 3]); }
    // One zone's action lines. A path is a gesture id, then up to two child numbers: 4-tap, 4-tap.1, 4-tap.1.2.
    class Lines {
        public Dictionary<string, string> Value = new Dictionary<string, string>(); // by path, or path.args, .name, .enter
        public Dictionary<string, SortedDictionary<int, string>> Under = new Dictionary<string, SortedDictionary<int, string>>(); // a path's children, by number
        public void Add(string k, string v) {
            Value[k] = v;
            int dot = k.LastIndexOf('.'), n;
            if (dot < 0 || !int.TryParse(k.Substring(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out n)) return;
            string parent = k.Substring(0, dot); SortedDictionary<int, string> kids;
            if (!Under.TryGetValue(parent, out kids)) Under[parent] = kids = new SortedDictionary<int, string>();
            kids[n] = k;
        }
    }
    static bool ActLine(string k) { int dot = k.IndexOf('.'); return GestureDef.Valid(dot < 0 ? k : k.Substring(0, dot)); }
    static bool Prefix(string v, string p) { return v.StartsWith(p, StringComparison.OrdinalIgnoreCase); }
    static bool Word(string v, string w) { return string.Equals(v, w, StringComparison.OrdinalIgnoreCase); }
    // The action at this path, or null when it is broken or may not be in this place.
    static Deed Read(Lines lines, string path, Place place) {
        string v = lines.Value[path], extra; Deed d = new Deed();
        if (Prefix(v, "open:")) {
            d.Type = DeedType.Open; d.Value = v.Substring(5).Trim(); if (d.Value.Length == 0) return null;
            if (lines.Value.TryGetValue(path + ".args", out extra)) d.Args = extra;
        } else if (Prefix(v, "text:")) {
            d.Type = DeedType.Text; d.Value = Unescape(v.Substring(5)); if (d.Value.Length == 0) return null;
            d.Enter = lines.Value.TryGetValue(path + ".enter", out extra) && extra == "1";
        } else if (Prefix(v, "wait:")) {
            d.Type = DeedType.Pause;
            if (!int.TryParse(v.Substring(5).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out d.Wait) || d.Wait < Deed.MinWait || d.Wait > Deed.MaxWait) return null;
        } else if (Prefix(v, "hold:")) {
            d.Type = DeedType.HoldButton; d.Value = v.Substring(5).Trim().ToLowerInvariant(); if (d.Value != "left" && d.Value != "right" && d.Value != "middle") return null;
        } else if (Prefix(v, "scroll:")) {
            d.Type = DeedType.Scroll; d.Coast = 0; // no .coast line: it stops at the lift
            if (!int.TryParse(v.Substring(7).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out d.Speed) || d.Speed < Deed.MinSpeed || d.Speed > Deed.MaxSpeed) return null;
            if (lines.Value.TryGetValue(path + ".coast", out extra) && (!int.TryParse(extra, NumberStyles.None, CultureInfo.InvariantCulture, out d.Coast) || d.Coast > Deed.MaxCoast)) return null;
        } else if (Word(v, "steps")) d.Type = DeedType.Steps;
        else if (Word(v, "toggle")) d.Type = DeedType.Toggle;
        else if (Word(v, "popup")) d.Type = DeedType.Popup;
        else {
            try { if (KeySender.Parse(v).Count == 0) return null; } catch (Exception) { return null; }
            d.Value = v;
        }
        if (!Deed.Allowed(place, d.Type)) return null;
        if (lines.Value.TryGetValue(path + ".name", out extra)) d.Name = Unescape(extra);
        if (d.Type != DeedType.Steps && d.Type != DeedType.Toggle && d.Type != DeedType.Popup) return d;
        int max = d.Type == DeedType.Steps ? Deed.MaxSteps : d.Type == DeedType.Popup ? Deed.MaxChoices : 2;
        SortedDictionary<int, string> kids;
        if (lines.Under.TryGetValue(path, out kids)) foreach (string k in kids.Values) {
            Deed kid = d.Kids.Count < max ? Read(lines, k, d.Type == DeedType.Steps ? Place.Step : Place.Choice) : null;
            if (kid != null) d.Kids.Add(kid);
        }
        return d.Kids.Count < (d.Type == DeedType.Toggle ? 2 : 1) ? null : d;
    }
    // For text and names: one line, and no spaces at the ends for reading to trim away.
    static string Escape(string s) {
        s = s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\\", "\\\\").Replace("\n", "\\n");
        int a = 0, b = s.Length;
        while (a < b && s[a] == ' ') a++;
        while (b > a && s[b - 1] == ' ') b--;
        StringBuilder r = new StringBuilder();
        for (int i = 0; i < a; i++) r.Append("\\s");
        r.Append(s, a, b - a);
        for (int i = b; i < s.Length; i++) r.Append("\\s");
        return r.ToString();
    }
    static string Unescape(string s) {
        StringBuilder r = new StringBuilder();
        for (int i = 0; i < s.Length; i++) {
            char c = s[i], next = i + 1 < s.Length ? s[i + 1] : '\0';
            if (c == '\\' && (next == 'n' || next == 's' || next == '\\')) { r.Append(next == 'n' ? '\n' : next == 's' ? ' ' : '\\'); i++; }
            else r.Append(c);
        }
        return r.ToString();
    }
    // Open targets and arguments are stored as they are, but a line break would end the line.
    static string OneLine(string s) { return s.Replace('\r', ' ').Replace('\n', ' '); }
    static void Write(StringBuilder s, string path, Deed d) {
        string v = d.Type == DeedType.Open ? "open:" + OneLine(d.Value) : d.Type == DeedType.Text ? "text:" + Escape(d.Value)
            : d.Type == DeedType.Scroll ? "scroll: " + d.Speed : d.Type == DeedType.Pause ? "wait:" + d.Wait :d.Type == DeedType.HoldButton ? "hold: " + d.Value : d.Type == DeedType.Key ? d.Value : d.Type.ToString().ToLowerInvariant();
        s.Append(path + "=" + v + "\r\n");
        if (d.Type == DeedType.Open && d.Args.Length > 0) s.Append(path + ".args=" + OneLine(d.Args) + "\r\n");
        if (d.Name.Length > 0) s.Append(path + ".name=" + Escape(d.Name) + "\r\n");
        if (d.Type == DeedType.Text && d.Enter) s.Append(path + ".enter=1\r\n");
        if (d.Type == DeedType.Scroll) s.Append(path + ".coast=" + d.Coast + "\r\n");
        for (int i = 0; i < d.Kids.Count; i++) Write(s, path + "." + (i + 1), d.Kids[i]);
    }
    static Config Starter() {
        Config c = new Config(); Profile p = new Profile(); p.Name = p.Title = "YouTube"; c.Profiles.Add(p);
        Zone a = new Zone(), b = new Zone(), m = new Zone(); a.Name = "Bottom left"; b.Name = "Bottom right"; m.Name = "Bottom center";
        a.R = .25f; a.T = b.T = m.T = .75f; a.B = b.B = m.B = 1; b.L = .75f; b.R = 1; m.L = .25f; m.R = .75f;
        a.Act["1-tap"] = Deed.Key("<"); b.Act["1-tap"] = Deed.Key(">"); m.Act["1-left"] = Deed.Key("j"); m.Act["1-right"] = Deed.Key("l");
        p.Zones.AddRange(new Zone[] { a, b, m }); c.Profiles.Add(NewDefault()); return c;
    }
    static Profile NewDefault() { Profile p = new Profile(); p.Name = "Default"; p.IsDefault = true; return p; }
    // A file from before version 8: the old order becomes the list order, and one everywhere profile the Default.
    void Upgrade() {
        List<Profile> sorted = new List<Profile>(); // by hand, as List.Sort is not stable
        for (int score = 3; score >= 0; score--) foreach (Profile p in Profiles) if (p.Score == score) sorted.Add(p);
        Profiles = sorted;
        foreach (Profile p in Profiles) p.IsDefault = false;
        Profile d = Profiles.Find(delegate(Profile p) { return p.Score == 0 && Word(p.Name, "Default"); })
            ?? Profiles.Find(delegate(Profile p) { return p.Score == 0; });
        if (d != null) d.IsDefault = true;
    }
    // Exactly one Default: the first marked one, or an empty one at the bottom. It fits everywhere.
    void OneDefault() {
        Profile d = null;
        foreach (Profile p in Profiles) if (p.IsDefault) { if (d == null) d = p; else p.IsDefault = false; }
        if (d == null) Profiles.Add(NewDefault()); else { d.Name = "Default"; d.InApps = false; d.Apps = d.Title = ""; }
    }
    public static Config Load(string path) {
        if (!File.Exists(path)) return Starter();
        Config c = new Config(); Profile prof = null; Zone cur = null; List<Zone> loose = new List<Zone>();
        Dictionary<Zone, Lines> acts = new Dictionary<Zone, Lines>(); // read once all lines are in, as their order is free
        Dictionary<string, string> global = new Dictionary<string, string>(); // likewise: a numbered key beats the old one
        foreach (string raw in File.ReadAllLines(path)) {
            string s = raw.Trim(); if (s.Length == 0 || s[0] == '#') continue;
            if (s == "[profile]") { prof = new Profile(); c.Profiles.Add(prof); cur = null; continue; }
            if (s == "[zone]") { cur = new Zone(); if (prof != null) prof.Zones.Add(cur); else loose.Add(cur); continue; }
            int e = s.IndexOf('='); if (e < 0) continue;
            string k = s.Substring(0, e).Trim().ToLowerInvariant(), v = s.Substring(e + 1).Trim();
            try {
                if (cur != null) {
                    if (k == "name") cur.Name = v; else if (k == "rect") SetRect(cur, v.Split(','), 0); else if (k == "when") cur.When = v;
                    else if (k == "override") { foreach (string id in v.Split(',')) if (GestureDef.Valid(id.Trim())) cur.Override.Add(id.Trim()); }
                    else if (ActLine(k)) {
                        Lines lines; if (!acts.TryGetValue(cur, out lines)) acts[cur] = lines = new Lines();
                        lines.Add(k, v);
                    }
                } else if (prof != null) {
                    if (k == "name") prof.Name = v; else if (k == "title") prof.Title = v;
                    else if (k == "apps") { prof.Apps = v; prof.InApps = !Profile.Blank(v); }
                    else if (k == "default") prof.IsDefault = v == "1";
                } else global[k] = v;
            } catch (Exception) { }
        }
        c.SetLimits(global);
        foreach (KeyValuePair<Zone, Lines> a in acts) foreach (string id in a.Value.Value.Keys) {
            if (!GestureDef.Valid(id)) continue;
            Deed d = Read(a.Value, id, Place.Gesture); if (d != null && Deed.Fits(d.Type, id)) a.Key.Act[id] = d;
        }
        // Version 2 kept the app or title on each zone: group those into profiles.
        Dictionary<string, Profile> by = new Dictionary<string, Profile>();
        foreach (Zone z in loose) {
            Profile p;
            if (!by.TryGetValue(z.When, out p)) {
                p = new Profile(); by[z.When] = p; c.Profiles.Add(p); p.Name = "Everywhere";
                if (z.When.StartsWith("title:")) p.Name = p.Title = z.When.Substring(6);
                else if (z.When.StartsWith("app:")) { p.Name = p.Apps = z.When.Substring(4); p.InApps = true; }
            }
            z.When = ""; p.Zones.Add(z);
        }
        string ver; int n;
        if (!global.TryGetValue("version", out ver) || !int.TryParse(ver, out n) || n < 8) c.Upgrade();
        c.OneDefault();
        return c;
    }
    // A value that is missing or unreadable keeps the default; one out of range is clamped.
    static void Whole(Dictionary<string, string> global, string k, int min, int max, ref int to) {
        string v; int n;
        if (global.TryGetValue(k, out v) && int.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) to = Math.Max(min, Math.Min(max, n));
    }
    static void Percent(Dictionary<string, string> global, string k, float min, float max, ref float to) {
        string v; float n;
        if (global.TryGetValue(k, out v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out n) && !float.IsNaN(n)) to = Math.Max(min, Math.Min(max, n / 100f));
    }
    void SetLimits(Dictionary<string, string> global) {
        for (int f = 1; f <= 4; f++) {
            Limits r = Of(f);
            Whole(global, "tapms", 150, 600, ref r.Tap); Whole(global, "tapms" + f, 150, 600, ref r.Tap);
            Percent(global, "swipemin", .05f, .25f, ref r.Swipe); Percent(global, "swipemin" + f, .05f, .25f, ref r.Swipe);
            Whole(global, "holdms" + f, 200, 1500, ref r.Hold);
            if (f == 1) continue;
            Whole(global, "rollms" + f, 10, 200, ref r.Roll); Percent(global, "spacing" + f, 0, .4f, ref r.Spacing);
        }
        string log; if (global.TryGetValue("log", out log) && (log == "0" || log == "1")) Log = log == "1";
        Whole(global, "logdays", 1, 90, ref LogDays);
    }
    public string Text() {
        StringBuilder s = new StringBuilder("# CornerTap settings. Easiest to change from the Settings window.\r\nversion=9\r\n");
        for (int f = 1; f <= 4; f++) s.Append("tapms" + f + "=" + Of(f).Tap + "\r\n");
        for (int f = 1; f <= 4; f++) s.Append("swipemin" + f + "=" + P(Of(f).Swipe) + "\r\n");
        for (int f = 2; f <= 4; f++) s.Append("rollms" + f + "=" + Of(f).Roll + "\r\n");
        for (int f = 2; f <= 4; f++) s.Append("spacing" + f + "=" + P(Of(f).Spacing) + "\r\n");
        for (int f = 1; f <= 4; f++) s.Append("holdms" + f + "=" + Of(f).Hold + "\r\n");
        s.Append("log=" + (Log ? "1" : "0") + "\r\nlogdays=" + LogDays + "\r\n");
        foreach (Profile p in Profiles) {
            s.Append("\r\n[profile]\r\nname=" + p.Name + "\r\napps=" + (p.InApps ? p.Apps : "") + "\r\ntitle=" + p.Title + "\r\n" + (p.IsDefault ? "default=1\r\n" : ""));
            foreach (Zone z in p.Zones) {
                s.Append("\r\n[zone]\r\nname=" + z.Name + "\r\nrect=" + P(z.L) + "," + P(z.T) + "," + P(z.R) + "," + P(z.B) + "\r\n");
                if (z.Override.Count > 0) { List<string> o = new List<string>(z.Override); o.Sort(StringComparer.Ordinal); s.Append("override=" + string.Join(",", o.ToArray()) + "\r\n"); }
                foreach (KeyValuePair<string, Deed> a in z.Act) Write(s, a.Key, a.Value);
            }
        }
        return s.ToString();
    }
    public void Save(string path) { AsUser.Do(delegate { Write(path); }); }
    void Write(string path) {
        // Keep a copy of a file from an older version before writing over it.
        if (File.Exists(path)) {
            string v = "";
            foreach (string l in File.ReadAllLines(path)) if (l.Trim().StartsWith("version=")) { v = l.Trim().Substring(8).Trim(); break; }
            int n;
            if (!int.TryParse(v, out n) || n < 9) File.Copy(path, Path.ChangeExtension(path, v == "8" ? ".v8.ini" : v == "7" ?".v7.ini" : v == "6" ? ".v6.ini" : v == "5" ? ".v5.ini" : v == "4" ? ".v4.ini" : v == "3" ? ".v3.ini" : ".v2.ini"), true);
        }
        // Swapped in whole: a crash on the way leaves the old file, not half a new one.
        string tmp = path + ".tmp"; File.WriteAllText(tmp, Text()); if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
    }
}

static class KeySender {
    [StructLayout(LayoutKind.Sequential)] struct MI { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KI { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MI mi; [FieldOffset(0)] public KI ki; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short VkKeyScan(char c);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicode(uint vk, uint scan, byte[] state, StringBuilder buf, int n, uint flags);

    public static readonly IntPtr Tag = new IntPtr(0x43544150); // marks our own input so our mouse hook lets it through
    public static readonly string[,] Presets = {
        { "Left click", "LButton" }, { "Right click", "RButton" }, { "Middle click", "MButton" },
        { "Play / pause", "MediaPlayPause" }, { "Next track", "MediaNextTrack" }, { "Previous track", "MediaPreviousTrack" },
        { "Volume up", "VolumeUp" }, { "Volume down", "VolumeDown" }, { "Mute", "VolumeMute" },
        { "Back", "BrowserBack" }, { "Forward", "BrowserForward" }, { "Next tab", "Ctrl+Tab" }, { "Previous tab", "Ctrl+Shift+Tab" },
        { "Close tab", "Ctrl+w" }, { "Reopen tab", "Ctrl+Shift+t" }, { "Copy", "Ctrl+c" }, { "Paste", "Ctrl+v" }, { "Undo", "Ctrl+z" },
        { "Show desktop", "Win+d" }, { "Task view", "Win+Tab" }, { "Next desktop", "Ctrl+Win+Right" }, { "Previous desktop", "Ctrl+Win+Left" },
        { "Screenshot", "Win+Shift+s" },
        { "F13", "F13" }, { "F14", "F14" }, { "F15", "F15" }, { "F16", "F16" }, { "F17", "F17" }, { "F18", "F18" },
        { "F19", "F19" }, { "F20", "F20" }, { "F21", "F21" }, { "F22", "F22" }, { "F23", "F23" }, { "F24", "F24" } };

    public static List<ushort> Parse(string keys) {
        List<ushort> r = new List<ushort>();
        string[] parts = keys.Length == 1 ? new string[] { keys } : keys.Split('+');
        foreach (string p0 in parts) {
            string p = p0.Trim();
            if (p.Length == 1) {
                short v = VkKeyScan(p[0]); if (v == -1) throw new Exception("Cannot type key: " + p);
                int m = (v >> 8) & 0xff;
                if ((m & 1) != 0) Add(r, 0x10);
                if ((m & 2) != 0) Add(r, 0x11);
                if ((m & 4) != 0) Add(r, 0x12);
                Add(r, (ushort)(v & 0xff));
            } else {
                string n = p.ToLowerInvariant();
                if (n == "ctrl") Add(r, 0x11); else if (n == "shift") Add(r, 0x10); else if (n == "alt") Add(r, 0x12); else if (n == "win") Add(r, 0x5B);
                else Add(r, (ushort)(int)(Keys)Enum.Parse(typeof(Keys), p, true));
            }
        }
        return r;
    }
    static void Add(List<ushort> r, ushort v) { if (!r.Contains(v)) r.Add(v); }
    static INPUT Make(ushort vk, bool up) {
        INPUT i = new INPUT();
        if (vk == 1 || vk == 2 || vk == 4) { // LButton, RButton, MButton are mouse input, not keys
            uint down = vk == 1 ? 0x02u : vk == 2 ? 0x08u : 0x20u;
            i.u.mi.flags = up ? down << 1 : down; i.u.mi.extra = Tag; return i;
        }
        i.type = 1; i.u.ki.vk = vk; i.u.ki.scan = (ushort)MapVirtualKey(vk, 0);
        bool ext = (vk >= 0x21 && vk <= 0x28) || vk == 0x2D || vk == 0x2E || vk == 0x5B || (vk >= 0xA6 && vk <= 0xB7);
        i.u.ki.flags = (up ? 2u : 0u) | (ext ? 1u : 0u); return i;
    }
    static List<INPUT> Build(string keys) {
        List<ushort> k = Parse(keys); List<INPUT> a = new List<INPUT>();
        for (int i = 0; i < k.Count; i++) a.Add(Make(k[i], false));
        for (int i = k.Count - 1; i >= 0; i--) a.Add(Make(k[i], true));
        return a;
    }
    // For the self-check: m = mouse flags, k = key code.
    public static string Describe(string keys) {
        List<string> r = new List<string>();
        foreach (INPUT i in Build(keys)) r.Add(i.type == 0 ? "m" + i.u.mi.flags : "k" + i.u.ki.vk);
        return string.Join(" ", r.ToArray());
    }
    public static bool Clicks(string keys) { return Parse(keys).Exists(delegate(ushort v) { return v == 1 || v == 2 || v == 4; }); }
    public static void Send(string keys) { Put(Build(keys)); }
    // Only the presses, or only the releases: for a held click that turns into a drag.
    public static void Press(string keys) { List<INPUT> a = Build(keys); Put(a.GetRange(0, a.Count / 2)); }
    public static void LetGo(string keys) { List<INPUT> a = Build(keys); Put(a.GetRange(a.Count / 2, a.Count / 2)); }
    static void Put(List<INPUT> a) { INPUT[] all = a.ToArray(); Post(delegate { SendInput((uint)all.Length, all, Marshal.SizeOf(typeof(INPUT))); }); }
    // Input goes out in order from a thread of its own. Sent from the thread that owns the mouse hook, it
    // waits for that hook while Windows' own tap click is waiting for it too: after 300 ms that click gets through.
    static readonly Queue<Action> outbox = new Queue<Action>();
    static Thread sender; static bool sending;
    public static void Post(Action act) {
        if (Thread.CurrentThread == sender) { act(); return; } // already in turn
        lock (outbox) {
            outbox.Enqueue(act);
            if (sender == null) { sender = new Thread(Sending); sender.IsBackground = true; sender.Start(); }
            Monitor.PulseAll(outbox);
        }
    }
    static void Sending() {
        for (;;) {
            Action act;
            lock (outbox) {
                sending = false; Monitor.PulseAll(outbox);
                while (outbox.Count == 0) Monitor.Wait(outbox);
                act = outbox.Dequeue(); sending = true;
            }
            try { act(); } catch (Exception) { } // one failed send must not stop the later ones
        }
    }
    // Waits, at most ms, until everything posted has gone out: before the program ends, or a release would be lost.
    public static bool Flush(int ms) {
        long until = DateTime.UtcNow.Ticks + ms * TimeSpan.TicksPerMillisecond;
        lock (outbox) {
            while (outbox.Count > 0 || sending) {
                int left = (int)((until - DateTime.UtcNow.Ticks) / TimeSpan.TicksPerMillisecond);
                if (left <= 0 || !Monitor.Wait(outbox, left)) return false;
            }
        }
        return true;
    }
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    // Runs this in real screen pixels, also with monitors at different scales.
    static void Physical(Action act) {
        IntPtr old = IntPtr.Zero;
        try { old = SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch (EntryPointNotFoundException) { } // -4: per monitor, from Windows 10 1703
        try { act(); } finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
    }
    // The pixels a move across the whole trackpad is worth: the main screen's width at Windows' middle pointer speed, 10.
    public static float DragWidth() {
        float width = 0; Physical(delegate { width = GetSystemMetrics(0) * SystemInformation.MouseSpeed / 10f; }); return width;
    }
    // Moves the pointer by real mouse input, so that drags follow. An absolute position, as Windows
    // would scale and speed up a relative one.
    public static void Move(Point by) {
        Post(delegate { Physical(delegate { // the position is read in turn, after the moves before this one
            Point at; if (!GetCursorPos(out at)) return;
            Rectangle all = new Rectangle(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79)); // the virtual screen
            if (all.Width > 0 && all.Height > 0) Put(new List<INPUT> { MoveTo(new Point(at.X + by.X, at.Y + by.Y), all) });
        }); });
    }
    // Windows reads a position as 65536ths of all screens together, rounding down.
    static INPUT MoveTo(Point to, Rectangle all) {
        INPUT i = new INPUT(); i.u.mi.flags = 0xC001; i.u.mi.extra = Tag; // move, absolute, virtual desktop
        long x = Math.Max(0, Math.Min(all.Width - 1, to.X - all.X)), y = Math.Max(0, Math.Min(all.Height - 1, to.Y - all.Y));
        i.u.mi.dx = (int)((x * 65536 + all.Width - 1) / all.Width); i.u.mi.dy = (int)((y * 65536 + all.Height - 1) / all.Height);
        return i;
    }
    public static string DescribeMove(Point to, Rectangle all) {
        INPUT i = MoveTo(to, all); return "m" + i.u.mi.flags + " " + i.u.mi.dx + " " + i.u.mi.dy + (i.u.mi.extra == Tag ? "" : "?");
    }
    public const int ChunkSize = 32;
    // Long text in pieces that can each be sent as one unit, never splitting an emoji.
    public static List<string> Chunks(string text) {
        List<string> r = new List<string>(); text = text.Replace("\r", "");
        for (int i = 0, n; i < text.Length; i += n) {
            n = Math.Min(ChunkSize, text.Length - i);
            if (i + n < text.Length && char.IsHighSurrogate(text[i + n - 1])) n--;
            r.Add(text.Substring(i, n));
        }
        return r;
    }
    // Characters go as Unicode, whatever the layout. A new line is Shift+Enter, which doesn't send in most chat apps.
    static List<INPUT> BuildText(string chunk) {
        List<INPUT> a = new List<INPUT>();
        foreach (char c in chunk) {
            if (c == '\n') { a.Add(Make(0x10, false)); a.Add(Make(13, false)); a.Add(Make(13, true)); a.Add(Make(0x10, true)); }
            else for (int up = 0; up < 2; up++) { INPUT i = new INPUT(); i.type = 1; i.u.ki.scan = c; i.u.ki.flags = 4u | (up == 1 ? 2u : 0u); a.Add(i); } // 4: KEYEVENTF_UNICODE
        }
        for (int n = 0; n < a.Count; n++) { INPUT i = a[n]; i.u.ki.extra = Tag; a[n] = i; }
        return a;
    }
    // For the self-check: u = character, k = key code, ^ = release, ? = not marked as ours.
    public static string DescribeText(string chunk) {
        List<string> r = new List<string>();
        foreach (INPUT i in BuildText(chunk)) r.Add(((i.u.ki.flags & 4) != 0 && i.u.ki.vk == 0 ? "u" + i.u.ki.scan : "k" + i.u.ki.vk) + ((i.u.ki.flags & 2) != 0 ? "^" : "") + (i.u.ki.extra == Tag ? "" : "?"));
        return string.Join(" ", r.ToArray());
    }
    public static void Type(string chunk) { Put(BuildText(chunk)); }
    static INPUT BuildWheel(int units, bool sideways) {
        INPUT i = new INPUT(); i.u.mi.data = unchecked((uint)units); i.u.mi.flags = sideways ? 0x1000u : 0x0800u; i.u.mi.extra = Tag; return i;
    }
    // For the self-check: m = mouse flags, the units, ? = not marked as ours.
    public static string DescribeWheel(int units, bool sideways) {
        INPUT i = BuildWheel(units, sideways);
        return (i.type == 0 ? "m" : "k") + i.u.mi.flags + " " + unchecked((int)i.u.mi.data) + (i.u.mi.extra == Tag ? "" : "?");
    }
    public static void Wheel(int units, bool sideways) { List<INPUT> a = new List<INPUT>(); a.Add(BuildWheel(units, sideways)); Put(a); }
    // Turns a key press into the text stored in the settings, or null for a modifier on its own.
    public static string FromPress(Keys data) {
        Keys k = data & Keys.KeyCode; bool ctrl = (data & Keys.Control) != 0, alt = (data & Keys.Alt) != 0, shift = (data & Keys.Shift) != 0;
        if (k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin || k == Keys.None) return null;
        if (!ctrl && !alt && !(k >= Keys.NumPad0 && k <= Keys.Divide)) {
            byte[] st = new byte[256]; if (shift) st[0x10] = 0x80;
            StringBuilder b = new StringBuilder(8);
            if (ToUnicode((uint)k, MapVirtualKey((uint)k, 0), st, b, 8, 0) == 1 && b[0] > 32 && b[0] != 127) return b[0].ToString();
        }
        string n = k >= Keys.A && k <= Keys.Z ? k.ToString().ToLowerInvariant() : k.ToString();
        return (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + n;
    }
    public static string Show(string keys) {
        for (int i = 0; i < Presets.GetLength(0); i++) if (Presets[i, 1] == keys) return Presets[i, 0];
        if (keys.Length <= 1) return keys;
        string[] p = keys.Split('+');
        for (int i = 0; i < p.Length; i++) {
            string s = p[i];
            if (s.Length == 1) s = s.ToUpperInvariant();
            else if (s.Length == 2 && s[0] == 'D' && char.IsDigit(s[1])) s = s.Substring(1);
            else if (s == "Oemcomma") s = ","; else if (s == "OemPeriod") s = "."; else if (s == "Oemplus") s = "="; else if (s == "OemMinus") s = "-";
            else if (s == "Next") s = "Page Down"; else if (s == "Prior" || s == "PageUp") s = "Page Up"; else if (s == "Return") s = "Enter"; else if (s == "Back") s = "Backspace";
            p[i] = s;
        }
        return string.Join("+", p);
    }
}

// Which window is in front, and whether a profile applies there.
static class Front {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    static IntPtr lastH; static uint lastPid; static string lastName = "";
    static readonly uint Me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
    public static IntPtr Window { get { return GetForegroundWindow(); } }
    public static bool Mine { get { uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid == Me; } } // CornerTap is in front
    public static bool Active(Profile p) {
        IntPtr h = GetForegroundWindow(); uint pid; GetWindowThreadProcessId(h, out pid);
        if (pid == Me) return false; // never act while our own settings window is in front
        if (h != lastH || pid != lastPid) {
            lastH = h; lastPid = pid; lastName = "";
            try { using (System.Diagnostics.Process q = System.Diagnostics.Process.GetProcessById((int)pid)) lastName = q.ProcessName; } catch (Exception) { }
        }
        StringBuilder s = new StringBuilder(512); GetWindowText(h, s, 512);
        return p.Matches(s.ToString(), lastName);
    }
}

// The gesture log: what was measured of each touch and what came of it. One background thread does
// all the file work, so Add never waits for the disk. No window code, so it can be self-tested.
class GestureLog {
    const string Stamp = "yyyy-MM-dd HH:mm:ss.fff";
    public volatile bool On = true; // off writes no new lines; the old ones still age out
    public long MaxBytes = 10 * 1024 * 1024; public Func<DateTime> Now = delegate { return DateTime.Now; }; // tests change these
    readonly string path; volatile int days; DateTime day; bool busy; Thread worker; // days 0: not said yet, so nothing is too old
    readonly Queue<string> queue = new Queue<string>(); // lines to write; null asks for a trim
    public GestureLog(string path) { this.path = path; }
    public int Days { get { return days; } set { if (value == days) return; days = value; Trim(); } }
    public void Add(string text) {
        try {
            DateTime now = Now();
            if (now.Date != day) { day = now.Date; Trim(); }
            if (On) Put(now.ToString(Stamp, CultureInfo.InvariantCulture) + "  " + text);
        } catch (Exception) { }
    }
    public void Trim() { Put(null); }
    // Gives up after about a second, so a stalled disk cannot hang Exit or Open log.
    public void Flush() {
        System.Diagnostics.Stopwatch t = System.Diagnostics.Stopwatch.StartNew();
        lock (queue) while (busy || queue.Count > 0) {
            int left = 1000 - (int)t.ElapsedMilliseconds;
            if (left <= 0) return;
            Monitor.Wait(queue, left);
        }
    }
    void Put(string line) {
        lock (queue) {
            if (worker == null) { worker = new Thread(Work); worker.IsBackground = true; worker.Start(); }
            queue.Enqueue(line); Monitor.PulseAll(queue);
        }
    }
    void Work() {
        for (;;) {
            string[] items;
            lock (queue) {
                busy = false; Monitor.PulseAll(queue);
                while (queue.Count == 0) Monitor.Wait(queue);
                items = queue.ToArray(); queue.Clear(); busy = true;
            }
            try { AsUser.Do(delegate { Keep(items); }); } catch (Exception) { } // the lines are dropped; gestures carry on
        }
    }
    void Keep(string[] items) {
        StringBuilder add = new StringBuilder(); bool trim = false;
        foreach (string line in items) if (line == null) trim = true; else add.Append(line).Append("\r\n");
        if (add.Length > 0) File.AppendAllText(path, add.ToString());
        if (!File.Exists(path)) return;
        if (trim && days > 0) Prune();
        if (new FileInfo(path).Length > MaxBytes) Halve();
    }
    void Prune() {
        DateTime oldest = Now().AddHours(-24 * days), at;
        string[] all = File.ReadAllLines(path);
        string[] kept = Array.FindAll(all, delegate(string l) {
            return l.Length < Stamp.Length || !DateTime.TryParseExact(l.Substring(0, Stamp.Length), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out at) || at >= oldest;
        });
        if (kept.Length < all.Length) File.WriteAllLines(path, kept);
    }
    // Drops the oldest half, up to a line end.
    void Halve() {
        byte[] all = File.ReadAllBytes(path); int from = all.Length / 2;
        while (from > 0 && from < all.Length && all[from - 1] != '\n') from++;
        byte[] rest = new byte[all.Length - from]; Buffer.BlockCopy(all, from, rest, 0, rest.Length);
        File.WriteAllBytes(path, rest);
    }
    static string At(float f) { return f.ToString(".00", CultureInfo.InvariantCulture); }
    // A gesture's own line, after its touch's. id is null where nothing is set for it, so g names it.
    public static string Later(string g, string id, string did, string why) { return "-> " + (did ?? (id ?? g) + ", " + why); }
    // The line of one touch. end: what ran, or why nothing did.
    public static string Line(Recognizer q, string end) {
        StringBuilder s = new StringBuilder();
        s.Append(q.Fingers + (q.Fingers == 1 ? " finger  " : " fingers  ") + q.Duration + " ms");
        if (q.RollTime != null) s.Append("  first-to-last " + q.RollTime.Value + " ms");
        if (q.Spacing != null) s.Append("  gap " + Recognizer.Share(q.Spacing.Value));
        s.Append("  moved " + Recognizer.Share(q.Travel) + "  landed");
        foreach (Recognizer.Landing l in q.Landings) s.Append(" " + l.Ms + "@" + At(l.X) + "," + At(l.Y));
        return s.Append("  -> " + end).ToString();
    }
}

// Runs everything but a gesture's plain key, one action at a time on its own thread. It stops if the
// front window changes. No Windows calls of its own, so it can be self-tested.
class Runner {
    public const int BetweenMs = 30; const int SliceMs = 50; // a long pause is slept in slices, so Stop is quick
    public Func<IntPtr> Window; public Action<string, Point> Keys; public Action<string> Chunk;
    public Func<string, string, bool> Open; public Action<int> Sleep; // Open gets target and arguments; false if it failed
    Dictionary<Deed, int> sides = new Dictionary<Deed, int>(); // the next side of each toggle, by object
    volatile bool busy, stop;
    IntPtr win; Point at; bool adopt; // adopt: something was opened, so the next key or text takes the window then in front

    // False if ignored.
    public bool Start(Deed d, IntPtr window, Point point) {
        ThreadStart job = Accept(d, window, point); if (job == null) return false;
        Thread t = new Thread(job); t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
        return true;
    }
    // Takes the action on and returns the work, or null while another one is running.
    public ThreadStart Accept(Deed d, IntPtr window, Point point) {
        if (busy) return null;
        if (d.Type == DeedType.Popup) return null; // a popup is a menu, not something to run: the app opens it
        if (d.Type == DeedType.Toggle) { int side; sides.TryGetValue(d, out side); sides[d] = 1 - side; d = d.Kids[side]; }
        busy = true; stop = false; win = window; at = point; adopt = false;
        // An error on this thread would end the program, so it only ends the action.
        return delegate { try { Do(d); } catch (Exception) { } finally { busy = false; } };
    }
    public bool Busy { get { return busy; } }
    public void Stop() { stop = true; }
    public void Forget() { sides.Clear(); } // toggles start at First again
    // False if the rest is to be left out.
    bool Do(Deed d) {
        if (d.Type == DeedType.Steps) {
            for (int i = 0; i < d.Kids.Count; i++) {
                if (i > 0) Wait(BetweenMs);
                if (!Do(d.Kids[i])) return false;
            }
            return true;
        }
        if (stop) return false;
        if (adopt && (d.Type == DeedType.Key || d.Type == DeedType.Text)) { win = Window(); adopt = false; }
        if (!adopt && Window() != win) return false;
        switch (d.Type) {
            case DeedType.Key: Keys(d.Value, at); return true;
            case DeedType.Pause: Wait(d.Wait); return !stop;
            case DeedType.Open:
                if (!Open(Environment.ExpandEnvironmentVariables(d.Value), Environment.ExpandEnvironmentVariables(d.Args))) return false;
                adopt = true; return true;
            case DeedType.Text:
                List<string> parts = KeySender.Chunks(d.Value);
                for (int i = 0; i < parts.Count; i++) {
                    if (i > 0 && (stop || Window() != win)) return false;
                    Chunk(parts[i]);
                }
                if (!d.Enter) return true;
                if (stop || Window() != win) return false;
                Keys("Enter", at); return true;
            default: return false;
        }
    }
    void Wait(int ms) { for (int left = ms; left > 0 && !stop; left -= SliceMs) Sleep(Math.Min(left, SliceMs)); }
}

// Turns finger positions (0..1) into gestures. No Windows calls, so it can be self-tested.
class Recognizer {
    public const int SwipeMs = 500; public const float Tall = 1.4f; // the pad is wider than tall
    public Dictionary<int, Pt> Active = new Dictionary<int, Pt>();
    public Point Cursor0; public int MaxFingers; public long Start; public float SX, SY, LX, LY; bool moved;
    public const int QuietMs = 500, StaleMs = 2000; long seen, heldAt; // the last report, and when the hold fired
    public bool Moved { get { return moved; } }
    long landed; bool lifted, palm, canceled, fired;
    public const int RollMs = 700; // the whole touch at most
    List<float> landX = new List<float>(), landY = new List<float>(); long firstLanded, ended; // where each finger of this touch landed, in order
    List<long> landT = new List<long>(); // and when; fingers of one report have the same time and no order
    long movedAt; // when it first counted as moved
    // What was measured of the touch, from its lift until the next one starts.
    public class Landing { public long Ms; public float X, Y; } // ms after the first
    public int Fingers { get { return MaxFingers; } }
    public long Duration { get { return ended - Start; } }
    public long? RollTime { get { return landX.Count < 2 ? (long?)null : landed - firstLanded; } }
    // The two landings with the smallest gap across the pad, as indexes into Landings, left one first. Null for one finger.
    public int[] Narrowest {
        get {
            if (landX.Count < 2) return null;
            float[] x = landX.ToArray(); int[] at = new int[x.Length]; for (int i = 0; i < at.Length; i++) at[i] = i;
            Array.Sort(x, at); int best = 1;
            for (int i = 2; i < x.Length; i++) if (x[i] - x[i - 1] < x[best] - x[best - 1]) best = i;
            return new int[] { at[best - 1], at[best] };
        }
    }
    public float? Spacing { // the smallest gap across the pad between neighbouring landings
        get { int[] p = Narrowest; return p == null ? (float?)null : landX[p[1]] - landX[p[0]]; }
    }
    public float Travel { get { float dx = LX - SX, dy = (LY - SY) / Tall; return (float)Math.Sqrt(dx * dx + dy * dy); } }
    bool Diagonal { get { float ax = Math.Abs(LX - SX), ay = Math.Abs((LY - SY) / Tall); return Math.Min(ax, ay) >= Math.Max(ax, ay) * 0.41421356f; } } // within 22.5 degrees of 45
    // How far the touch moved, as Swipe length is measured: along the pad, or straight line when diagonal.
    public float Distance { get { return Diagonal ? Travel : Math.Max(Math.Abs(LX - SX), Math.Abs((LY - SY) / Tall)); } }
    // How long the fingers rested after the last one landed, before they moved or lifted.
    public long Rest { get { return Math.Max(0, (moved ? movedAt : ended) - landed); } }
    // The tests a touch is judged by. The settings window marks its measurements with the same ones.
    static bool TooLong(long ms, Limits l) { return ms > l.Tap; }
    static bool TooSlow(long ms) { return ms > SwipeMs; }
    static bool Rested(long ms, Limits l) { return ms >= l.Hold; }
    static bool Far(float distance, Limits l) { return distance >= l.Swipe; }
    bool TooQuick(Limits l) { return landed - firstLanded < l.Roll; }
    bool TooClose(Limits l) { return l.Spacing > 0 && Spacing < l.Spacing - .0005f; }
    // A copy of what was measured, which the next touch does not change.
    public Recognizer Snapshot() {
        Recognizer r = (Recognizer)MemberwiseClone();
        r.Active = new Dictionary<int, Pt>(); r.gone = null; r.landX = new List<float>(landX); r.landY = new List<float>(landY); r.landT = new List<long>(landT);
        return r;
    }
    // The gesture a finished touch counts as when every one has an action, or null.
    public string Counts(long now, Config c) {
        if (Held) return MaxFingers + "-hold";
        if (Took != null) return Took;
        string[] g = Finish(now, c, false, delegate { return true; });
        return g == null ? null : g[0];
    }
    // For each measurement of a finished touch, its value, the limit and the verdict: touch length, time
    // from first to last finger, narrowest gap, distance moved and rest. "-" where it does not apply.
    public string[][] Report(long now, Config c) {
        const string yes = "\u2713 ", no = "\u2717 ", none = "\u2013 ";
        string[][] r = new string[5][]; for (int i = 0; i < r.Length; i++) r[i] = new string[] { "-", "-", "-" };
        long d = now - Start; r[0][0] = d + " ms";
        if (MaxFingers < 1 || MaxFingers > 4) return r;
        Limits l = c.Of(MaxFingers); string id = Counts(now, c);
        bool held = Held || (Took != null && Took.EndsWith("-hold")), scroll = Took != null && !held;
        string off = held ? none + "held" : Used && !scroll ? none + "not judged" : null;
        bool side = id != null && GestureDef.KindOf(id) == GKind.Roll;
        r[0][1] = "at most " + (moved ? SwipeMs : side ? RollMs : l.Tap) + " ms";
        r[0][2] = off ?? (moved ? (TooSlow(d) ? no + "too slow to swipe" : yes + "quick enough") : side ? yes + "side-to-side tap" : TooLong(d, l) ? no + "too long" : yes + "tap");
        if (RollTime != null) {
            r[1][0] = RollTime.Value + " ms"; r[1][1] = "at least " + l.Roll + " ms";
            r[1][2] = off ?? (moved ? none + "it moved" : TooQuick(l) ? no + "too quick" : yes + "long enough");
            r[2][0] = Share(Spacing.Value); r[2][1] = l.Spacing > 0 ? "at least " + Share(l.Spacing) : "off";
            r[2][2] = off ?? (moved ? none + "it moved" : l.Spacing <= 0 ? none + "off" : TooClose(l) ? no + "too close" : yes + "wide enough");
        }
        r[3][0] = Share(Distance); r[3][1] = "at least " + Share(l.Swipe);
        r[3][2] = off ?? (!moved ? none + "not a swipe" : Far(Distance, l) ? yes + "far enough" : no + "too short");
        r[4][0] = Rest + " ms"; r[4][1] = l.Hold + " ms to hold";
        r[4][2] = held ? yes + "hold" : off ?? (!scroll && Rested(Rest, l) ? yes + "long enough to hold" : none + "not a hold");
        if (scroll) { // it followed the fingers: no length or distance to pass
            r[0][1] = r[3][1] = "none for a scroll"; r[0][2] = r[3][2] = yes + "scrolled";
            if (RollTime != null) r[1][2] = r[2][2] = none + "it scrolled";
        }
        return r;
    }
    public Landing[] Landings {
        get {
            Landing[] r = new Landing[landX.Count];
            for (int i = 0; i < r.Length; i++) r[i] = new Landing { Ms = landT[i] - firstLanded, X = landX[i], Y = landY[i] };
            return r;
        }
    }
    // The id of the tap in a direction this touch can still count as, or null: the fingers landed one
    // after another across the pad and are all down together.
    public string Roll(long now, Config c) {
        int n = landX.Count;
        if (Used || Held || moved || n < 2 || n > 4 || n != MaxFingers || now - Start > RollMs || TooQuick(c.Of(n))) return null;
        if (TooClose(c.Of(n))) return null;
        bool right = true, left = true;
        for (int i = 1; i < n; i++) for (int j = 0; j < i; j++) if (landT[i] > landT[j]) { right &= landX[i] > landX[j]; left &= landX[i] < landX[j]; }
        return right ? n + "-rollright" : left ? n + "-rollleft" : null;
    }
    public bool Held { get; private set; }
    // Whether to block the mouse for a hold. A lost lift report must not leave it blocked.
    public bool Holding(long now) { return Held && Active.Count > 0 && now - Math.Max(seen, heldAt) <= QuietMs; }
    // A popup takes the touch: it triggers nothing more, even after the popup has closed. The block
    // of a hold that opened it stays until the lift.
    public bool Used { get; private set; }
    public void UseUp() { Used = true; scrolled = false; }
    // A scroll takes the touch too, but only until another finger lands: then it is judged again.
    bool scrolled;
    // ran: the gesture whose scroll started, and ids what was looked for; null when it was refused.
    public void Scroll(string ran = null, string[] ids = null) { Used = scrolled = true; Took = ran; TookIds = ids; }
    // The gesture that used the touch up and did run something, or null.
    public string Took { get; private set; }
    public string[] TookIds { get; private set; }
    public bool Lifted { get { return lifted; } }
    public bool Palm { get { return palm; } }
    public long Seen { get { return seen; } } // the last report
    // Before a report: forgets fingers whose lift report never came. True if there were any.
    // A pad can also stop reporting a finger that rests still, so they are remembered: a report
    // from the same contact near the same place carries on the old touch, used up as it was.
    public bool Expire(long now) {
        if (Active.Count == 0 || now - seen <= StaleMs) return false;
        gone = new Dictionary<int, Pt>(Active); goneHeld = Held;
        Active.Clear(); Held = false; ended = seen; return true; // it lasted until its last report, not through the silence
    }
    Dictionary<int, Pt> gone; bool goneHeld;
    public void Update(int id, bool down, float x, float y, long now, bool isPalm = false) {
        seen = now;
        if (!down) { if (gone != null && gone.Remove(id)) lifted = true; if (Active.Remove(id)) { lifted = true; if (Active.Count == 0) { gone = null; ended = now; } } return; }
        Pt old; bool back = gone != null && gone.TryGetValue(id, out old) && Math.Abs(x - old.X) <= 0.04f && Math.Abs(y - old.Y) <= 0.05f;
        if (back) { gone.Remove(id); if (Active.Count == 0) Held = goneHeld; }
        else if (Active.Count == 0) { MaxFingers = 0; landX.Clear(); landY.Clear(); landT.Clear(); Start = now; gone = null; lifted = palm = canceled = fired = Held = Used = scrolled = false; Took = null; TookIds = null; }
        if (isPalm) palm = true;
        Pt p; if (!Active.TryGetValue(id, out p)) { p = new Pt(); Active[id] = p; if (!back) { landed = now; if (landX.Count == 0) firstLanded = now; landX.Add(x); landY.Add(y); landT.Add(now); } }
        p.X = x; p.Y = y;
        if (Active.Count < MaxFingers) return;
        float cx = 0, cy = 0; foreach (Pt q in Active.Values) { cx += q.X; cy += q.Y; }
        LX = cx / Active.Count; LY = cy / Active.Count;
        if (Active.Count > MaxFingers) { MaxFingers = Active.Count; SX = LX; SY = LY; moved = false; if (scrolled) { Used = scrolled = false; Took = null; TookIds = null; } }
        if (!moved && (Math.Abs(LX - SX) > 0.04f || Math.Abs(LY - SY) > 0.05f)) { moved = true; movedAt = now; }
    }
    // True while this touch could still become a swipe with this many fingers.
    public bool MaybeSwipe(Config c, int fingers, long now, Func<Profile, bool> ok) {
        return !Used && Active.Count > 0 && Active.Count <= fingers && MaxFingers == fingers && now - Start <= SwipeMs && c.HasSwipe(fingers, SX, SY, ok);
    }
    // True once, when all fingers have rested still long enough to be a hold.
    public bool HoldDue(long now, Config c = null) { // no settings: the default wait
        if (Used || fired || canceled || lifted || palm || moved || Active.Count == 0 || MaxFingers > 4 || now - landed < (c == null ? new Limits() : c.Of(MaxFingers)).Hold) return false;
        heldAt = now; return fired = Held = true;
    }
    public void CancelHold() { canceled = true; }
    public void Unhold() { Held = false; } // the hold does nothing here, so the touch counts as usual
    // A held touch that is given up: it blocks the mouse no longer and triggers nothing more.
    public void Free() { if (Held) { Took = MaxFingers + "-hold"; TookIds = new string[] { Took }; } UseUp(); Held = goneHeld = false; }
    // The gesture ids this touch can count as, preferred first, or null. holdSet: a hold is set
    // where it started, so a touch that lasted that long is no tap. rollSet: an action is set there
    // for this tap in a direction; without one the touch counts as if it had no direction.
    public string[] Finish(long now, Config c, bool holdSet = false, Func<string, bool> rollSet = null) {
        string why; return Judge(now, c, holdSet, rollSet, out why);
    }
    // Why Finish gives nothing for this lift, or null when it gives a gesture.
    public string Why(long now, Config c, bool holdSet = false) {
        string why; Judge(now, c, holdSet, null, out why); return why;
    }
    public static string Share(float f) { return (f * 100).ToString("0.#", CultureInfo.InvariantCulture) + "%"; }
    // Changes nothing: it is asked more than once for one lift.
    string[] Judge(long now, Config c, bool holdSet, Func<string, bool> rollSet, out string why) {
        why = Held ? "held" : Used ? "touch already used" : MaxFingers < 1 ? "no fingers" : MaxFingers > 4 ? "more than 4 fingers" : null;
        if (why != null) return null;
        string roll = Roll(now, c); if (roll != null && rollSet != null && rollSet(roll)) return new string[] { roll };
        long d = now - Start; string n = MaxFingers + "-";
        Limits l = c.Of(MaxFingers); float swipeMin = l.Swipe;
        if (!moved) {
            if (TooLong(d, l)) why = d + " ms is over Longest tap " + l.Tap;
            else if (holdSet && Rested(now - landed, l)) why = palm ? "palm" : "hold time passed"; // a palm never becomes a hold
            return why == null ? new string[] { n + "tap" } : null;
        }
        if (TooSlow(d)) { why = "swipe took " + d + " ms, over " + SwipeMs; return null; }
        float dx = LX - SX, dy = (LY - SY) / Tall, ax = Math.Abs(dx), ay = Math.Abs(dy), big = Math.Max(ax, ay);
        List<string> r = new List<string>();
        if (MaxFingers == 1 && Far(big, l)) { // from an edge, moving inward
            string edge = ax > ay ? (dx > 0 ? "edgeleft" : "edgeright") : (dy > 0 ? "edgetop" : "edgebottom");
            if (Zone.InStrip(edge, SX, SY)) r.Add(n + edge);
        }
        if (Diagonal && Far(Travel, l))
            r.Add(n + (dy > 0 ? "down" : "up") + (dx > 0 ? "right" : "left"));
        if (Far(big, l)) r.Add(n + (ax > ay ? (dx > 0 ? "right" : "left") : (dy > 0 ? "down" : "up")));
        if (r.Count > 0) return r.ToArray();
        why = "moved " + Share(Distance) + " is under Swipe length " + Share(swipeMin); return null;
    }
}

// Moves the pointer for a drag with two or more fingers, as Windows moves it for one finger only.
// No Windows calls, so it can be self-tested.
class DragMover {
    Dictionary<int, PointF> last = new Dictionary<int, PointF>(); float restX, restY; // the part of a pixel not yet moved
    public void Start(Dictionary<int, Pt> fingers) { restX = restY = 0; Keep(fingers); }
    void Keep(Dictionary<int, Pt> fingers) {
        last.Clear(); foreach (KeyValuePair<int, Pt> f in fingers) last[f.Key] = new PointF(f.Value.X, f.Value.Y);
    }
    // The pixels to move after a report. width: the pixels a move across the whole pad is worth.
    // Only fingers in this report and the last one count, so one landing or lifting never jumps.
    public Point Step(Dictionary<int, Pt> fingers, float width) {
        float x = 0, y = 0; int n = 0; PointF was;
        foreach (KeyValuePair<int, Pt> f in fingers) if (last.TryGetValue(f.Key, out was)) { x += f.Value.X - was.X; y += f.Value.Y - was.Y; n++; }
        Keep(fingers);
        if (fingers.Count < 2 || n == 0) return Point.Empty;
        restX += x / n * width; restY += y / n * width / Recognizer.Tall;
        Point by = new Point((int)restX, (int)restY); restX -= by.X; restY -= by.Y;
        return by;
    }
}

// The mouse button a hold keeps down. It must never stay down. No Windows calls, so it can be self-tested.
class ButtonHold {
    readonly DragMover drag = new DragMover();
    const int SilenceMs = 10000; // no report for this long, as from a removed trackpad
    readonly Action<string, bool> send; readonly Func<string, bool?> isDown; readonly Action<string> released; // isDown: null while it cannot be told
    Recognizer owner; string button; long start, last; bool pending; // pending: the up is sent but not yet confirmed
    public bool Down { get; private set; }
    public bool Busy { get { return Down || pending; } } // Tick has work to do
    public string Button { get { return button; } } // the one held last
    public string Pending { get { return pending ? button : null; } }
    public Recognizer Owner { get { return owner; } }
    public ButtonHold(Action<string, bool> send, Func<string, bool?> isDown, Action<string> released) {
        this.send = send; this.isDown = isDown; this.released = released;
    }
    public bool Begin(Recognizer owner, string button, long now) {
        if (Down || pending) return false;
        this.owner = owner; this.button = button; start = owner.Start; last = now; Down = true; drag.Start(owner.Active); send(button, true);
        return true;
    }
    // After each report has been applied. Gives the pixels to move the pointer while the button is
    // down; width: see DragMover.Step.
    public Point After(Recognizer q, long now, float width = 0) {
        if (!Down || q != owner) return Point.Empty;
        last = now;
        if (q.Start != start) Let("lift report lost");
        else if (q.Active.Count == 0) Let("fingers lifted");
        else return drag.Step(q.Active, width);
        return Point.Empty;
    }
    // A release can fail, as on the lock or UAC screen, so it stays pending until the button reports
    // up. Nothing is sent while that cannot be told; once it can, a button still down gets another up.
    public void Tick(long now) {
        if (Down) { if (now - last >= SilenceMs) Release("no reports for 10 s"); return; }
        if (!pending) return;
        bool? down = isDown(button);
        if (down == true) send(button, false); else if (down == false) pending = false;
    }
    // On exit there is no later chance, so an unconfirmed up is sent even if the button cannot be read.
    public void LastTry() { if (pending && isDown(button) != false) send(button, false); }
    // Releases without a lift: a finger that stayed down blocks nothing more and triggers nothing.
    public void Release(string cause) {
        if (Down && owner.Start == start) owner.Free();
        Let(cause);
    }
    void Let(string cause) {
        if (!Down) return;
        Down = false; pending = true; send(button, false); released(cause);
    }
    // The user pressed a real button, which releases ours and gives the pointer back to that touch. If
    // the press was let through and is the held button, what it does now is theirs. A swallowed press,
    // or another button, says nothing about ours, so that up is still repeated until it is confirmed.
    public void RealPress(string pressed, bool passed) {
        Release("real button press");
        if (passed && pressed == button) pending = false;
    }
}

// The wheel follows the fingers of a straight swipe set to Scroll, and coasts after the lift.
// No Windows calls, so it can be self-tested.
class Scroller {
    const int SilenceMs = 10000, SampleMs = 80, RestMs = 50;
    const float Aspect = 1.6f, Start = 0.012f, Beside = 0.03f; // distances in pad heights
    const double CoastFrom = 200, CoastTo = 40; // wheel units a second
    struct Sample { public long At; public double Units; }
    public event Action<int, bool> Wheel; // units, sideways
    public bool Active { get; private set; } // following the fingers
    public bool Coasting { get; private set; }
    public Recognizer Owner { get { return owner; } }
    Recognizer owner; long start; int fingers; string said; // fingers: the count already decided for, or 0
    bool sideways; int speed, coast; float x, y; double carry, velocity; long moved, stepped;
    readonly Queue<Sample> recent = new Queue<Sample>();

    // After each report has been applied. refuse gives why nothing may start now, or null.
    public void Update(Recognizer q, long now, Config cfg, Func<Profile, bool> ok, Func<string> refuse) {
        if (q != owner || q.Start != start) {
            if (Active && q != owner) return; // another pad does not end a scroll
            Stop(); owner = q; start = q.Start; fingers = 0; said = null;
        }
        if (fingers > 0 && q.MaxFingers > fingers) { Stop(); fingers = 0; said = null; }
        if (Active) { if (q.Lifted) Lift(now); else Follow(now); }
        else if (fingers < q.MaxFingers) Decide(q, now, cfg, ok, refuse);
    }
    void Decide(Recognizer q, long now, Config cfg, Func<Profile, bool> ok, Func<string> refuse) {
        int n = q.MaxFingers;
        if (q.Used || q.Held || q.Lifted || q.Palm || n < 2 || n > 4 || q.Active.Count != n) return;
        // Direction and angle as the swipe judged at lift has them; distance in pad heights.
        float dx = q.LX - q.SX, dy = (q.LY - q.SY) / Recognizer.Tall, ax = Math.Abs(dx), ay = Math.Abs(dy);
        float far = Math.Max(ax * Aspect, Math.Abs(q.LY - q.SY));
        if (far < Start) return;
        bool across = ax > ay;
        string up = dy > 0 ? "down" : "up", left = dx > 0 ? "right" : "left";
        string straight = n + "-" + (across ? left : up), diagonal = n + "-" + up + left;
        string id; bool beside = cfg.Resolve(new string[] { n + "-" + (across ? "up" + left : up + "left") }, q.SX, q.SY, ok, out id) != null
            || cfg.Resolve(new string[] { n + "-" + (across ? "down" + left : up + "right") }, q.SX, q.SY, ok, out id) != null;
        if (beside && far < Beside) return;
        fingers = n;
        bool slanted = Math.Min(ax, ay) >= Math.Max(ax, ay) * 0.41421356f;
        if (beside && slanted && cfg.Resolve(new string[] { diagonal }, q.SX, q.SY, ok, out id) != null) return;
        string[] wanted = slanted ? new string[] { diagonal, straight } : new string[] { straight };
        Zone z = cfg.Resolve(wanted, q.SX, q.SY, ok, out id);
        if (z == null || z.Act[id].Type != DeedType.Scroll) return;
        string no = refuse == null ? null : refuse();
        if (no != null) { q.Scroll(); said = id + ", " + no; return; }
        q.Scroll(id, wanted);
        Profile p = cfg.Profiles.Find(delegate(Profile a) { return a.Zones.Contains(z); });
        said = id + ", profile " + (p == null ? "?" : p.Name) + ", ran " + DeedType.Scroll;
        Active = true; sideways = across; speed = z.Act[id].Speed; coast = z.Act[id].Coast;
        x = q.SX; y = q.SY; carry = 0; moved = now; recent.Clear();
        Follow(now);
        // The movement caught up here took longer than this report, so it says nothing about the speed.
        recent.Clear(); recent.Enqueue(new Sample { At = now });
    }
    // Content follows the fingers: down is a positive wheel, right is a negative horizontal wheel.
    void Follow(long now) {
        double units = (sideways ? -(owner.LX - x) * Aspect : owner.LY - y) * (double)speed;
        x = owner.LX; y = owner.LY;
        recent.Enqueue(new Sample { At = now, Units = units }); Trim(now);
        if (units == 0) return;
        moved = now; Emit(units);
    }
    void Trim(long now) { while (recent.Count > 0 && now - recent.Peek().At > SampleMs) recent.Dequeue(); }
    void Lift(long now) {
        Active = false; Trim(now);
        // One sample alone gives no speed.
        if (coast <= 0 || recent.Count < 2 || now - moved >= RestMs) return;
        double total = 0; foreach (Sample a in recent) total += a.Units;
        velocity = total * 1000 / Math.Max(16, now - recent.Peek().At);
        stepped = now; Coasting = Math.Abs(velocity) > CoastFrom;
    }
    // The next coasting step. False when the coast is over.
    public bool Coast(long now) {
        if (!Coasting) return false;
        long dt = now - stepped; stepped = now;
        velocity *= Math.Exp(-(double)dt / coast);
        if (Math.Abs(velocity) < CoastTo) Coasting = false;
        else Emit(velocity * dt / 1000);
        return Coasting;
    }
    void Emit(double units) {
        carry += units; int whole = (int)carry; if (whole == 0) return;
        carry -= whole; if (Wheel != null) Wheel(whole, sideways);
    }
    public void Tick(long now) { if ((Active || Coasting) && now - owner.Seen >= SilenceMs) Stop(); }
    public void Stop() { Active = Coasting = false; }
    // A button press: it ends a scroll for this touch, but a touch not yet scrolling may still start.
    public void Pressed() { if (Active) fingers = 5; Stop(); }
    // Stops, and this touch starts no scroll. It is not used up, so its tap or swipe still counts.
    public void Bar(Recognizer q) {
        if (q != owner || q.Start != start) { owner = q; start = q.Start; said = null; }
        Stop(); fingers = 5; // more than can be decided for
    }
    // How the log line of this touch ends, or null if it did not try to scroll.
    public string Said(Recognizer q) { return q == owner && q.Start == start ? said : null; }
}

// The Scroller of the live app: its lock, the thread it coasts on and the wheel it sends.
class ScrollHost {
    [StructLayout(LayoutKind.Sequential)] struct NativeMsg { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public int x, y; }
    [DllImport("user32.dll")] static extern bool PeekMessage(out NativeMsg m, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    readonly Scroller scroller = new Scroller();
    readonly object gate = new object();
    readonly AutoResetEvent wake = new AutoResetEvent(false);
    // The mouse hook takes no lock, so it only reads and sets these.
    public volatile bool Following; // a scroll follows the fingers
    public volatile bool Halted; // stop before anything else, and send nothing until then
    public IntPtr Window; // the one in front when the scroll started
    public Action<Scroller> Bar; // bars the touches going on from starting a scroll
    public Recognizer Owner { get { return scroller.Owner; } } // set on the window thread only

    public ScrollHost() {
        scroller.Wheel += delegate(int units, bool sideways) {
            if (Halted) return;
            if (Front.Window != Window) scroller.Stop(); else KeySender.Wheel(units, sideways);
        };
        Thread t = new Thread(Coast); t.IsBackground = true; t.Start();
    }
    // Every other call to the Scroller. The wheel is sent under the lock, so nothing is sent after a
    // stop. Windows does not finish sending it before the mouse hook has run on the window thread,
    // so that thread must go on running the hook while it waits for the lock.
    public void Do(Action<Scroller> a) {
        while (!Monitor.TryEnter(gate, 1)) { NativeMsg m; PeekMessage(out m, IntPtr.Zero, 0, 0, 0x00400000); } // sent messages only
        try {
            if (Halted) { Halted = false; scroller.Pressed(); }
            if (a != null) a(scroller);
        } finally {
            Following = scroller.Active; if (scroller.Coasting) wake.Set();
            Monitor.Exit(gate);
        }
    }
    // Ends everything, and no touch going on may start a scroll.
    public void Stop() { Halted = true; Do(delegate(Scroller s) { s.Stop(); if (Bar != null) Bar(s); }); }
    void Coast() {
        for (;;) {
            wake.WaitOne();
            timeBeginPeriod(1);
            try {
                for (bool more = true; more; ) {
                    Thread.Sleep(8);
                    lock (gate) more = !Halted && scroller.Coast(App.Now);
                }
            } catch (Exception) { lock (gate) scroller.Stop(); }
            finally { timeEndPeriod(1); }
        }
    }
}

// Decides which mouse clicks to block. After a zone tap, every click start is blocked until the
// window ends, so quick repeated taps are covered even if Windows delays the earlier click.
class ClickGate {
    public const int WindowMs = 500;
    long until; HashSet<int> ups = new HashSet<int>(); // button ups still to block
    public void Arm(long now) { until = now + WindowMs; }
    // A press that is let through without asking Down: nothing older may swallow its up.
    public void Let(int msg) { Released(msg + 1); ups.Remove(msg + 1); }
    Dictionary<int, Click> held = new Dictionary<int, Click>(); // kept clicks whose button is still down, by up message
    HashSet<int> passed = new HashSet<int>(), overtaken = new HashSet<int>();
    public bool Down(int msg, long now, bool touching) {
        Released(msg + 1);
        if (touching || now < until) { ups.Add(msg + 1); return true; }
        ups.Remove(msg + 1);
        return false;
    }
    public bool Up(int msg) {
        Released(msg);
        if (ups.Remove(msg)) return true;
        if (passed.Contains(msg)) overtaken.Add(msg);
        return false;
    }
    void Released(int up) { Click c; if (held.TryGetValue(up, out c)) { c.Released = true; held.Remove(up); } }
    // Blocks a click that may have to be sent later. Its up is blocked however late it comes.
    public Click Keep(int msg, Point at) {
        Released(msg + 1);
        ups.Add(msg + 1); Click c = new Click(); c.At = at; c.Keys = msg == 0x201 ? "LButton" : msg == 0x204 ? "RButton" : "MButton";
        c.UpMsg = msg + 1; held[c.UpMsg] = c;
        return c;
    }
    // A kept click is being sent. True if its button is still down: then only the press is to be
    // sent, and the real up is no longer blocked.
    public bool Pass(Click c) {
        if (c.Released) return false;
        ups.Remove(c.UpMsg); held.Remove(c.UpMsg); overtaken.Remove(c.UpMsg); passed.Add(c.UpMsg);
        return true;
    }
    // The press sent for it has arrived. True if the real up got there first, so it must be released.
    public bool Overtaken(int msg) { passed.Remove(msg + 1); return overtaken.Remove(msg + 1); }
}

class Click { public string Keys; public Point At; public int UpMsg; public bool Released; }
// A gesture that happened: g as made, id as used, z null if nothing is set for it there.
delegate void Ran(string g, string id, Zone z, Point cursor);
// What became of a touch at its lift: nothing, its gesture ran, or its tap waits for a second one.
enum Outcome { Nothing, Ran, Waiting }

// Decides when a gesture runs: a tap where a double tap is set waits to see if a second one follows.
// No Windows calls, so it can be self-tested.
class Sequencer {
    public const int WaitMs = 300;
    public Config Cfg; public Func<Profile, bool> Ok; public Ran Run; public Action<Click> Send;
    bool waiting, second; long since; IntPtr win; string tap, id; Zone zone, twice; Point cur;
    List<Click> kept = new List<Click>(), touch = new List<Click>(); // held back for the waiting tap and for the touch going on
    public bool Late { get; private set; } // a waiting tap is running, after the pointer may have moved on
    public bool Waiting { get { return waiting; } }
    // True if the next click belongs to a waiting tap that has no action of its own.
    public bool KeepsNext { get { return waiting && !second && zone == null; } }
    public void Keep(Click c, bool touching) { (touching ? touch : kept).Add(c); }
    public void Start(long now, IntPtr window) { Tick(now, window); second = waiting; Release(); }
    public void Tick(long now, IntPtr window) {
        if (!waiting) return;
        if (window != win) Drop(); else if (!second && now - since > WaitMs) Flush();
    }
    // While a touch goes on: the waiting tap runs as soon as this one can't make it a double, and
    // clicks held during it are sent as soon as it can't be a tap, so that a press can drag.
    public void Watch(Recognizer q, long now, IntPtr window) {
        if (q.Active.Count == 0) return;
        bool noTap = q.Moved || now - q.Start > Cfg.Of(q.MaxFingers).Tap;
        if (waiting && second) {
            int n = tap[0] - '0';
            if (window != win) Drop();
            else if (noTap || q.MaxFingers > n || (q.MaxFingers == n && !twice.Contains(q.SX, q.SY))) Flush();
        }
        if (noTap) Release();
    }
    // A scroll is starting, so this touch is no tap, however little it has moved.
    public void Scrolling(IntPtr window) {
        if (waiting && second) { if (window != win) Drop(); else Flush(); }
        Release();
    }
    // A touch ended; g is what it can count as, or null.
    public Outcome Result(string[] g, float x, float y, Point cursor, long now, IntPtr window) {
        if (waiting) {
            if (window != win) Drop();
            else if (second && g != null && g[0] == tap && twice.Contains(x, y)) {
                string d = tap.Substring(0, 2) + "double"; Zone z = twice; Drop(); touch.Clear(); Give(d, d, z, cursor); return Outcome.Ran;
            } else Flush();
        }
        if (g == null) { Release(); return Outcome.Nothing; }
        string got; Zone hit = Cfg.Resolve(g, x, y, Ok, out got);
        if (g[0].EndsWith("-tap")) {
            string u; Zone two = Cfg.Resolve(new string[] { g[0].Substring(0, 2) + "double" }, x, y, Ok, out u);
            if (two != null) {
                waiting = true; second = false; since = now; win = window; tap = g[0]; id = got; zone = hit; twice = two; cur = cursor; kept.AddRange(touch); touch.Clear(); return Outcome.Waiting;
            }
        }
        Release(); Give(g[0], got, hit, cursor);
        return hit == null ? Outcome.Nothing : Outcome.Ran;
    }
    public void Hold(string g, float x, float y, Point cursor, IntPtr window) {
        string got; Zone hit = Cfg.Resolve(new string[] { g }, x, y, Ok, out got);
        if (hit != null) {
            if (waiting) { if (window != win) Drop(); else Flush(); }
            Release();
        }
        Give(g, got, hit, cursor);
    }
    public void Cancel() {
        List<Click> c = Take(kept); Drop(); SendAll(c);
        Release();
    }
    void Flush() { List<Click> c = Take(kept); Drop(); SendAll(c); Late = true; try { Give(tap, id, zone, cur); } finally { Late = false; } }
    // A popup must not open with a click still held: the click would close it or land in it.
    void Give(string g, string used, Zone z, Point at) {
        Deed d; if (z != null && z.Act.TryGetValue(used, out d) && d.Type == DeedType.Popup) Release();
        Run(g, used, z, at);
    }
    void Drop() { waiting = second = false; kept.Clear(); }
    void Release() { SendAll(Take(touch)); }
    static List<Click> Take(List<Click> l) { List<Click> r = new List<Click>(l); l.Clear(); return r; }
    void SendAll(List<Click> l) { foreach (Click c in l) Send(c); }
}

class Pad {
    [DllImport("user32.dll", SetLastError = true)] static extern uint GetRawInputDeviceInfo(IntPtr h, uint cmd, IntPtr data, ref uint size);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp, byte[] caps);
    [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, byte[] caps, ref ushort len, IntPtr pp);
    [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint val, IntPtr pp, byte[] rep, uint len);
    [DllImport("hid.dll")] static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] list, ref uint len, IntPtr pp, byte[] rep, uint rlen);
    const int OK = 0x00110000;
    class Finger { public ushort Link; public bool HasX, HasY, HasId; public int X0, X1, Y0, Y1; }
    IntPtr pp; List<Finger> fingers = new List<Finger>(); int remaining; bool confidence; // the pad reports it
    public Recognizer Rec = new Recognizer(); public string Info = "";
    public static int MaxContacts; // the most fingers any pad says it can report, 0 if none has said
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetFeature(IntPtr h, byte[] rep, int len);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    // Feature value 0x0D/0x55, contact count maximum. Silent if the pad won't tell.
    void ReadMax(IntPtr dev, byte[] caps) {
        ushort len = BitConverter.ToUInt16(caps, 8), cnt = BitConverter.ToUInt16(caps, 60); if (len == 0 || cnt == 0) return;
        byte[] vc = new byte[72 * cnt]; if (HidP_GetValueCaps(2, vc, ref cnt, pp) != OK) return;
        uint n = 0; GetRawInputDeviceInfo(dev, 0x20000007, IntPtr.Zero, ref n); if (n == 0) return;
        IntPtr s = Marshal.AllocHGlobal((int)n); uint got = GetRawInputDeviceInfo(dev, 0x20000007, s, ref n);
        string path = got == uint.MaxValue ? null : Marshal.PtrToStringAnsi(s); Marshal.FreeHGlobal(s); // the ANSI call, like the others here
        if (path == null) return;
        IntPtr h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) return;
        for (int i = 0; i < cnt; i++) {
            int o = i * 72; if (BitConverter.ToUInt16(vc, o) != 0x0D || BitConverter.ToUInt16(vc, o + 56) != 0x55) continue;
            byte[] rep = new byte[len]; rep[0] = vc[o + 2]; uint v;
            if (HidD_GetFeature(h, rep, len) && HidP_GetUsageValue(2, 0x0D, 0, 0x55, out v, pp, rep, len) == OK) MaxContacts = Math.Max(MaxContacts, (int)v);
        }
        CloseHandle(h);
    }
    public bool Valid { get { return fingers.Count > 0; } }
    public Pad(IntPtr dev) {
        uint n = 0; GetRawInputDeviceInfo(dev, 0x20000005, IntPtr.Zero, ref n); if (n == 0) return;
        pp = Marshal.AllocHGlobal((int)n); GetRawInputDeviceInfo(dev, 0x20000005, pp, ref n);
        byte[] caps = new byte[64]; if (HidP_GetCaps(pp, caps) != OK) return;
        ushort cnt = BitConverter.ToUInt16(caps, 48); if (cnt == 0) return;
        byte[] vc = new byte[72 * cnt]; if (HidP_GetValueCaps(0, vc, ref cnt, pp) != OK) return;
        SortedDictionary<ushort, Finger> map = new SortedDictionary<ushort, Finger>();
        for (int i = 0; i < cnt; i++) {
            int o = i * 72; ushort page = BitConverter.ToUInt16(vc, o), link = BitConverter.ToUInt16(vc, o + 6), us = BitConverter.ToUInt16(vc, o + 56);
            int lo = BitConverter.ToInt32(vc, o + 40), hi = BitConverter.ToInt32(vc, o + 44);
            Finger f; if (!map.TryGetValue(link, out f)) { f = new Finger(); f.Link = link; map[link] = f; }
            if (page == 1 && us == 0x30) { f.HasX = true; f.X0 = lo; f.X1 = hi; }
            else if (page == 1 && us == 0x31) { f.HasY = true; f.Y0 = lo; f.Y1 = hi; }
            else if (page == 0x0D && us == 0x51) f.HasId = true;
        }
        foreach (Finger f in map.Values) if (f.HasX && f.HasY && f.HasId && f.X1 > f.X0 && f.Y1 > f.Y0) fingers.Add(f);
        if (Valid) ReadMax(dev, caps);
        if (Valid) Info = fingers.Count + " finger slots per report, X " + fingers[0].X0 + ".." + fingers[0].X1 + ", Y " + fingers[0].Y0 + ".." + fingers[0].Y1;
    }
    public void Report(byte[] r, long now) {
        uint v; uint len = (uint)r.Length;
        if (HidP_GetUsageValue(0, 0x0D, 0, 0x54, out v, pp, r, len) != OK) return;
        if (v > 0) remaining = (int)v;
        int use = Math.Min(remaining, fingers.Count);
        for (int i = 0; i < use; i++) {
            Finger f = fingers[i]; uint id, x, y;
            if (HidP_GetUsageValue(0, 0x0D, f.Link, 0x51, out id, pp, r, len) != OK) continue;
            if (HidP_GetUsageValue(0, 1, f.Link, 0x30, out x, pp, r, len) != OK) continue;
            if (HidP_GetUsageValue(0, 1, f.Link, 0x31, out y, pp, r, len) != OK) continue;
            ushort[] us = new ushort[16]; uint n = 16; bool tip = false, sure = false;
            if (HidP_GetUsages(0, 0x0D, f.Link, us, ref n, pp, r, len) == OK) for (int k = 0; k < n; k++) { if (us[k] == 0x42) tip = true; if (us[k] == 0x47) sure = true; }
            if (sure) confidence = true;
            Rec.Update((int)id, tip, ((int)x - f.X0) / (float)(f.X1 - f.X0), ((int)y - f.Y0) / (float)(f.Y1 - f.Y0), now, confidence && !sure);
        }
        remaining -= use;
    }
}

// The picture of the trackpad: drag zones to move them, drag edges to resize.
class PadView : Control {
    public List<Zone> Zones; public int Sel = -1; public Dictionary<IntPtr, Pad> Pads; public ToolTip Tip;
    List<Zone> cut = new List<Zone>(); string hint = ""; // the zones whose name did not fit, and the tooltip's text
    public event EventHandler Picked, Edited;
    const int EL = 1, ET = 2, ER = 4, EB = 8, MOVE = 16; const float MinSize = .08f;
    int drag; Point from; Zone orig; bool again, moved; Point pressed; // again: the press was on the zone already chosen
    string gesture;
    // The gesture id drawn in the chosen zone, or null.
    public string Gesture { get { return gesture; } set { gesture = value; Invalidate(); } }
    public PadView() {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true; AccessibleDescription = "Page Up and Page Down pick a zone. Arrows move it, Shift and arrows move its right or bottom edge."; Describe();
    }
    internal RectangleF Box(Zone z) { return new RectangleF(z.L * (Width - 1), z.T * (Height - 1), (z.R - z.L) * (Width - 1), (z.B - z.T) * (Height - 1)); }
    int Hit(Zone z, Point p) {
        RectangleF r = Box(z); int e = Math.Max(6, Width / 80);
        if (p.X < r.Left - e || p.X > r.Right + e || p.Y < r.Top - e || p.Y > r.Bottom + e) return 0;
        int h = 0;
        if (Math.Abs(p.X - r.Left) <= e) h |= EL; else if (Math.Abs(p.X - r.Right) <= e) h |= ER;
        if (Math.Abs(p.Y - r.Top) <= e) h |= ET; else if (Math.Abs(p.Y - r.Bottom) <= e) h |= EB;
        return h != 0 ? h : r.Contains(p) ? MOVE : 0;
    }
    int Find(Point p, out int hit) {
        hit = 0; if (Zones == null) return -1;
        if (Sel >= 0 && Sel < Zones.Count && (hit = Hit(Zones[Sel], p)) != 0) return Sel;
        for (int i = 0; i < Zones.Count; i++) if (Box(Zones[i]).Contains(p)) { hit = Hit(Zones[i], p); return i; }
        return -1;
    }
    bool Chosen { get { return Zones != null && Sel >= 0 && Sel < Zones.Count; } }
    // What a screen reader is told: the chosen zone and where it is.
    internal void Describe() {
        string text = "Trackpad, no zone";
        if (Chosen) {
            Zone z = Zones[Sel];
            text = "Trackpad, zone " + SettingsForm.Nm(z.Name) + ", left " + Percent(z.L) + ", top " + Percent(z.T) + ", width " + Percent(z.R - z.L) + ", height " + Percent(z.B - z.T);
        }
        if (text == AccessibleName) return;
        AccessibleName = text; if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }
    static string Percent(float v) { return (int)Math.Round(v * 100) + "%"; }
    void Pick(int i) { Sel = i; if (Picked != null) Picked(this, EventArgs.Empty); Describe(); Invalidate(); }
    void Changed() { Describe(); if (Edited != null) Edited(this, EventArgs.Empty); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); ClickAt(e.Location, e.Button == MouseButtons.Left, delegate { Focus(); }); }
    // Taking the focus can scroll the parent, which moves the pad under the pointer: the drag is measured from where the pointer then is.
    internal void ClickAt(Point p, bool left, MethodInvoker focus) {
        Point screen = PointToScreen(p); focus(); Down(p, left); from = PointToClient(screen);
    }
    internal void Down(Point p, bool left) {
        int h, i = Find(p, out h); if (i < 0) return;
        again = left && i == Sel; moved = false;
        if (i != Sel) Pick(i);
        drag = left ? h : 0; from = pressed = p; orig = Zones[i].Clone(); Invalidate(); // other buttons only pick
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Up(); }
    // Another window can take the mouse mid-drag, and then no button-up comes.
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); drag = 0; }
    // A click without a drag on the chosen zone goes on to the next zone under the pointer, or picks it again.
    internal void Up() {
        bool next = drag != 0 && again && !moved; drag = 0;
        if (!next || !Chosen) return;
        for (int n = 1; n <= Zones.Count; n++) { int i = (Sel + n) % Zones.Count; if (Box(Zones[i]).Contains(pressed)) { Pick(i); return; } }
    }
    static float Snap(float v) { return (float)Math.Round(v * 100) / 100f; }
    static float Lim(float v, float a, float b) { return Math.Max(a, Math.Min(b, v)); }
    // The limits for dragging and for the keys: a zone stays on the pad and keeps the minimum size.
    static void Shift(Zone z, Zone o, int side, float dx, float dy) {
        if (side == MOVE) {
            float w = o.R - o.L, h = o.B - o.T;
            z.L = Snap(Lim(o.L + dx, 0, 1 - w)); z.R = Math.Min(1, z.L + w); z.T = Snap(Lim(o.T + dy, 0, 1 - h)); z.B = Math.Min(1, z.T + h);
        } else {
            if ((side & EL) != 0) z.L = Snap(Lim(o.L + dx, 0, o.R - MinSize));
            if ((side & ER) != 0) z.R = Snap(Lim(o.R + dx, o.L + MinSize, 1));
            if ((side & ET) != 0) z.T = Snap(Lim(o.T + dy, 0, o.B - MinSize));
            if ((side & EB) != 0) z.B = Snap(Lim(o.B + dy, o.T + MinSize, 1));
        }
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); MoveTo(e.Location); }
    internal void MoveTo(Point p) {
        if (Zones == null) return;
        if (drag == 0) {
            int h, i = Find(p, out h); Hint(i >= 0 && cut.Contains(Zones[i]) ? Zones[i] : null);
            Cursor = h == MOVE ? Cursors.SizeAll : h == (EL | ET) || h == (ER | EB) ? Cursors.SizeNWSE : h == (ER | ET) || h == (EL | EB) ? Cursors.SizeNESW
                : (h & (EL | ER)) != 0 ? Cursors.SizeWE : h != 0 ? Cursors.SizeNS : Cursors.Default;
            return;
        }
        // A shaking click is not a drag.
        if (!moved && Math.Abs(p.X - from.X) <= SystemInformation.DragSize.Width / 2 && Math.Abs(p.Y - from.Y) <= SystemInformation.DragSize.Height / 2) return;
        moved = true;
        Shift(Zones[Sel], orig, drag, (p.X - from.X) / (float)Width, (p.Y - from.Y) / (float)Height);
        Changed();
    }
    static bool Ours(Keys data) {
        Keys key = data & Keys.KeyCode;
        return (data & (Keys.Control | Keys.Alt)) == 0 && (key == Keys.PageUp || key == Keys.PageDown || key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down);
    }
    protected override bool IsInputKey(Keys data) { return Ours(data) || base.IsInputKey(data); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (Press(e.KeyData)) e.Handled = true; }
    // PageUp and PageDown pick a zone; arrows move it 1%, with Shift its right or bottom edge.
    internal bool Press(Keys data) {
        if (!Ours(data) || !Chosen) return false;
        Keys key = data & Keys.KeyCode; drag = 0;
        if (key == Keys.PageUp || key == Keys.PageDown) { Pick((Sel + (key == Keys.PageDown ? 1 : Zones.Count - 1)) % Zones.Count); return true; }
        float dx = key == Keys.Left ? -.01f : key == Keys.Right ? .01f : 0, dy = key == Keys.Up ? -.01f : key == Keys.Down ? .01f : 0;
        Zone z = Zones[Sel], now = z.Clone();
        if ((data & Keys.Shift) != 0) Shift(now, z, dx != 0 ? ER : EB, dx, dy); else Shift(now, z, MOVE, dx, dy);
        // Only the axis of the arrow: the other one is not snapped on the way.
        bool across = dx != 0;
        if (across ? now.L == z.L && now.R == z.R : now.T == z.T && now.B == z.B) return true;
        if (across) { z.L = now.L; z.R = now.R; } else { z.T = now.T; z.B = now.B; }
        Changed(); return true;
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    // What a zone says in the picture: its name, then a line for each gesture.
    static List<string> Lines(Zone z) {
        List<string> t = new List<string>(); t.Add(z.Name);
        foreach (string id in z.Ids()) {
            Deed d = z.Act[id]; string does = d.Type == DeedType.Key ? d.Label() : Deed.Cut(d.Label(), 120); // a long text has no end
            t.Add(id.Substring(0, 1) + "\u00d7 " + GestureDef.All[GestureDef.Index(id)].Label.ToLowerInvariant() + "  " + does);
        }
        return t;
    }
    internal void Hint(Zone z) {
        string text = z == null ? "" : string.Join("\n", Lines(z).ToArray()); // by text: a zone can be edited
        if (Tip == null || text == hint) return;
        hint = text; Tip.SetToolTip(this, text);
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Hint(null); }
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Window); g.SmoothingMode = SmoothingMode.AntiAlias;
        float u = g.DpiX / 96;
        using (GraphicsPath surface = Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 10 * u)) {
            using (Brush b = new SolidBrush(Theme.Panel)) g.FillPath(b, surface);
            using (Pen p = new Pen(Focused ? Theme.Accent : Theme.Border, Focused ? 2 : 1)) g.DrawPath(p, surface); // focus always shows
        }
        if (Zones == null) return;
        bool touching = false;
        if (Pads != null) foreach (Pad p in Pads.Values) touching |= p.Rec.Active.Count > 0;
        cut.Clear();
        // The list's order is the layers: the first zone is on top and wins.
        for (int i = Zones.Count - 1; i >= 0; i--) {
            bool s = i == Sel; Zone z = Zones[i]; RectangleF r = Box(z);
            using (Brush b = new SolidBrush(s ? Color.FromArgb(45, Theme.Accent) : Color.FromArgb(150, Theme.Field))) g.FillRectangle(b, r);
            using (Pen p = new Pen(Theme.Border, 1)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            RectangleF q = RectangleF.Inflate(r, -6, -4); float line = Font.GetHeight(g);
            // The name keeps clear of an arrow from the top edge.
            bool low = s && gesture != null && gesture.EndsWith("edgetop");
            using (StringFormat f = new StringFormat(StringFormatFlags.NoWrap))
            using (Brush ink = new SolidBrush(Theme.Text)) {
                f.Trimming = StringTrimming.EllipsisCharacter;
                if (g.MeasureString(z.Name, Font, PointF.Empty, f).Width > q.Width) cut.Add(z);
                g.DrawString(z.Name, Font, ink, new RectangleF(q.X, low ? q.Bottom - line : q.Y, q.Width, line + 1), f);
            }
        }
        // The chosen zone's marks go over everything, so that it can be seen and dragged from below another.
        if (Chosen) {
            RectangleF r = Box(Zones[Sel]); float line = Font.GetHeight(g);
            using (Pen p = new Pen(Theme.Accent, 2)) g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            if (gesture != null && !touching) {
                RectangleF m = r; // an edge arrow starts at the zone's own rim
                if (GestureDef.KindOf(gesture) != GKind.Edge) { m = RectangleF.Inflate(r, -4, -4); if (m.Height > 3 * line) { m.Y += line; m.Height -= line; } }
                DrawMark(g, m, gesture, Theme.Accent);
            }
            foreach (PointF c in new PointF[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Left, r.Bottom), new PointF(r.Right, r.Bottom) })
                using (Brush b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, c.X - 4, c.Y - 4, 8, 8);
        }
        int d = Width / 24;
        if (Pads != null) using (Brush b = new SolidBrush(Theme.Accent)) foreach (Pad p in Pads.Values) foreach (Pt t in p.Rec.Active.Values) g.FillEllipse(b, t.X * Width - d / 2, t.Y * Height - d / 2, d, d);
    }
    internal static GraphicsPath Rounded(RectangleF r, float radius) {
        GraphicsPath p = new GraphicsPath(); float d = Math.Max(1, Math.Min(2 * radius, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    // A gesture's picture inside r: the zone here, a small diagram in a row.
    internal static void DrawMark(Graphics g, RectangleF r, string id, Color color) {
        if (!GestureDef.Valid(id) || r.Width < 4 || r.Height < 4) return;
        int n = id[0] - '0'; string name = id.Substring(2); GKind kind = GestureDef.KindOf(id);
        float side = Math.Min(r.Width, r.Height), cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        GraphicsState was = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (SolidBrush fill = new SolidBrush(color)) {
            if (kind <= GKind.Roll) {
                float step = Math.Min(r.Width / n, side * .7f), d = Math.Max(3, Math.Min(step * .75f, Math.Min(side * .6f, 40)));
                using (Pen ring = new Pen(color, Math.Max(1, d / 10)))
                for (int i = 0; i < n; i++) {
                    float x = cx + (i - (n - 1) / 2f) * step;
                    if (kind == GKind.Tap) Disc(g, fill, x, cy, d * .7f);
                    else if (kind == GKind.Double) { Circle(g, ring, x, cy, d); Circle(g, ring, x, cy, d * .5f); }
                    else if (kind == GKind.Hold) { Circle(g, ring, x, cy, d); Disc(g, fill, x, cy, d * .6f); }
                    else {
                        int order = name == "rollright" ? i + 1 : n - i;
                        if (d < 9) { Disc(g, fill, x, cy, d * (1 - .15f * (order - 1))); continue; } // too small for figures: the first is the largest
                        Disc(g, fill, x, cy, d);
                        using (Font f = new Font("Segoe UI", d * .6f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (SolidBrush ink = new SolidBrush(color.ToArgb() == Theme.Accent.ToArgb() ? Theme.OnAccent : Theme.Window))
                        using (StringFormat mid = new StringFormat()) {
                            mid.Alignment = mid.LineAlignment = StringAlignment.Center;
                            g.DrawString(order.ToString(), f, ink, new RectangleF(x - d, cy - d, 2 * d, 2 * d), mid);
                        }
                    }
                }
            } else {
                float wide = Math.Max(1.2f, Math.Min(side / 14, 4));
                using (Pen p = new Pen(color, wide)) {
                    p.StartCap = p.EndCap = LineCap.Round;
                    if (kind == GKind.Edge) {
                        bool across = name == "edgeleft" || name == "edgeright";
                        float sx = name == "edgeleft" ? r.X : name == "edgeright" ? r.Right : cx, sy = name == "edgetop" ? r.Y : name == "edgebottom" ? r.Bottom : cy;
                        float dx = name == "edgeleft" ? 1 : name == "edgeright" ? -1 : 0, dy = name == "edgetop" ? 1 : name == "edgebottom" ? -1 : 0;
                        float length = (across ? r.Width : r.Height) * .6f, rim = side * .25f;
                        g.DrawLine(p, sx - dy * rim, sy - dx * rim, sx + dy * rim, sy + dx * rim);
                        Arrow(g, p, sx, sy, sx + dx * length, sy + dy * length, Math.Min(length * .5f, side * .2f));
                    } else {
                        float dx = name.EndsWith("left") ? -1 : name.EndsWith("right") ? 1 : 0, dy = name.StartsWith("up") ? -1 : name.StartsWith("down") ? 1 : 0;
                        float length = side * (dx != 0 && dy != 0 ? .55f : .7f), gap = Math.Min(side * .8f / n, side * .25f);
                        float norm = (float)Math.Sqrt(dx * dx + dy * dy); float ux = dx / norm, uy = dy / norm;
                        for (int i = 0; i < n; i++) {
                            float off = (i - (n - 1) / 2f) * gap, x = cx - uy * off, y = cy + ux * off;
                            Arrow(g, p, x - ux * length / 2, y - uy * length / 2, x + ux * length / 2, y + uy * length / 2, Math.Min(gap * .7f, length * .3f));
                        }
                    }
                }
            }
        }
        g.Restore(was);
    }
    static void Disc(Graphics g, Brush b, float x, float y, float d) { g.FillEllipse(b, x - d / 2, y - d / 2, d, d); }
    static void Circle(Graphics g, Pen p, float x, float y, float d) { g.DrawEllipse(p, x - d / 2, y - d / 2, d, d); }
    internal static void Arrow(Graphics g, Pen p, float x0, float y0, float x1, float y1, float head) {
        float dx = x1 - x0, dy = y1 - y0, len = (float)Math.Sqrt(dx * dx + dy * dy); if (len <= 0) return;
        float ux = dx / len, uy = dy / len;
        g.DrawLine(p, x0, y0, x1, y1);
        g.DrawLines(p, new PointF[] { new PointF(x1 - (ux - uy) * head, y1 - (uy + ux) * head), new PointF(x1, y1), new PointF(x1 - (ux + uy) * head, y1 - (uy - ux) * head) });
    }
}

// The last touch on a small trackpad: a numbered dot where each finger landed, an arrow where they went,
// and the narrowest sideways gap between two of them.
class TouchView : Control {
    Recognizer q;
    public TouchView() {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false); TabStop = false; Size = new Size(280, 164); AccessibleName = "Last touch: none yet";
    }
    internal void Set(Recognizer touch) { q = touch; Invalidate(); }
    // The number on each dot: the order of landing. Fingers of one report have no order and share a number.
    internal static int[] Order(Recognizer.Landing[] f) {
        int[] n = new int[f.Length];
        for (int i = 0; i < f.Length; i++) n[i] = i == 0 ? 1 : f[i].Ms == f[i - 1].Ms ? n[i - 1] : i + 1;
        return n;
    }
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics; g.Clear(Parent != null ? Parent.BackColor : Theme.Window); g.SmoothingMode = SmoothingMode.AntiAlias;
        float u = g.DpiX / 96;
        using (GraphicsPath surface = PadView.Rounded(new RectangleF(1, 1, Width - 3, Height - 3), 10 * u)) {
            using (Brush b = new SolidBrush(Theme.Panel)) g.FillPath(b, surface);
            using (Pen p = new Pen(Theme.Border, 1)) g.DrawPath(p, surface);
        }
        if (q == null) return;
        Recognizer.Landing[] f = q.Landings; if (f.Length == 0) return;
        float line = Font.GetHeight(g), d = Math.Max(Width / 13f, line + 2);
        Func<float, float> x = delegate(float v) { return Math.Max(d / 2 + 2, Math.Min(Width - d / 2 - 3, v * Width)); };
        Func<float, float> y = delegate(float v) { return Math.Max(d / 2 + 2, Math.Min(Height - d / 2 - 3, v * Height)); };
        int[] pair = q.Narrowest;
        if (pair != null) { // a measure across, clear of both dots
            float ax = x(f[pair[0]].X), bx = x(f[pair[1]].X), ay = y(f[pair[0]].Y), by = y(f[pair[1]].Y);
            float at = Math.Max(ay, by) + d * .8f; bool above = at + line + 4 > Height;
            if (above) at = Math.Max(line + 4, Math.Min(ay, by) - d * .8f);
            using (Pen p = new Pen(Theme.Text, Math.Max(1, u))) {
                g.DrawLine(p, ax, at, bx, at); g.DrawLine(p, ax, at - 4 * u, ax, at + 4 * u); g.DrawLine(p, bx, at - 4 * u, bx, at + 4 * u);
                p.DashStyle = DashStyle.Dot; g.DrawLine(p, ax, ay, ax, at); g.DrawLine(p, bx, by, bx, at);
            }
            string text = Recognizer.Share(q.Spacing.Value); float wide = g.MeasureString(text, Font).Width;
            using (Brush ink = new SolidBrush(Theme.Text))
                g.DrawString(text, Font, ink, Math.Max(2, Math.Min(Width - wide - 2, (ax + bx - wide) / 2)), above ? at - line - 2 : at + 2);
        }
        int[] order = Order(f);
        using (Brush dot = new SolidBrush(Theme.Accent))
        using (Brush ink = new SolidBrush(Theme.OnAccent))
        using (Pen rim = new Pen(Theme.Panel, Math.Max(1, u)))
        using (StringFormat mid = new StringFormat()) {
            mid.Alignment = mid.LineAlignment = StringAlignment.Center;
            for (int i = 0; i < f.Length; i++) {
                RectangleF r = new RectangleF(x(f[i].X) - d / 2, y(f[i].Y) - d / 2, d, d);
                g.FillEllipse(dot, r); g.DrawEllipse(rim, r);
                g.DrawString(order[i].ToString(), Font, ink, RectangleF.Inflate(r, d / 2, d / 2), mid);
            }
        }
        if (q.Moved) using (Pen p = new Pen(Theme.Text, 3 * u)) { // the middle of the fingers, from where to where
            p.StartCap = p.EndCap = LineCap.Round;
            PadView.Arrow(g, p, q.SX * Width, q.SY * Height, q.LX * Width, q.LY * Height, 9 * u);
        }
    }
}

// Buttons and tabs: the shared height, and as wide as their text.
class Push : Button {
    public override Size GetPreferredSize(Size proposed) { return new Size(base.GetPreferredSize(proposed).Width, Theme.High(this)); }
}
class Tab : RadioButton {
    public override Size GetPreferredSize(Size proposed) { return new Size(base.GetPreferredSize(proposed).Width, Theme.High(this)); }
}
// A text or number box sizes itself to the font, so it lies centred and borderless in a bordered panel of the shared height.
class Frame : Panel {
    public readonly Control Inner;
    public Frame(Control inner) {
        Inner = inner; Name = inner.Name + "frame"; Anchor = inner.Anchor; Dock = inner.Dock; Margin = inner.Margin;
        TextBox text = inner as TextBox; if (text != null) text.BorderStyle = BorderStyle.None; else ((UpDownBase)inner).BorderStyle = BorderStyle.None;
        Width = inner.Width + 8; DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.IBeam;
        if (text == null) { // the arrow buttons would inherit the text cursor, which makes them hard to aim at
            inner.Cursor = Cursors.Default;
            foreach (Control part in inner.Controls) part.Cursor = part is TextBoxBase ? Cursors.IBeam : Cursors.Default;
        }
        inner.Dock = DockStyle.None; inner.Anchor = AnchorStyles.Top | AnchorStyles.Left; inner.Margin = Padding.Empty; Controls.Add(inner);
        EventHandler look = delegate { Invalidate(); };
        inner.Enter += look; inner.Leave += look; inner.EnabledChanged += look; inner.BackColorChanged += look;
        inner.SizeChanged += delegate { if (Height != Tall()) Height = Tall(); else Place(); };
        Height = Tall();
    }
    int Tall() { return Math.Max(Theme.High(this), Inner.Height + 4); }
    void Place() {
        int pad = Math.Max(2, Theme.High(this) / 7);
        Inner.SetBounds(pad, (ClientSize.Height - Inner.Height) / 2, ClientSize.Width - 2 * pad, Inner.Height);
    }
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified) {
        base.SetBoundsCore(x, y, width, Inner == null ? height : Tall(), specified | BoundsSpecified.Height);
    }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Height = Tall(); }
    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); if (Height != Tall()) Height = Tall(); Place(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Inner.Focus(); }
    protected override void OnPaint(PaintEventArgs e) {
        using (SolidBrush fill = new SolidBrush(Inner.BackColor)) e.Graphics.FillRectangle(fill, ClientRectangle);
        using (Pen line = new Pen(Inner.ContainsFocus ? Theme.Accent : Theme.Border)) e.Graphics.DrawRectangle(line, 0, 0, Width - 1, Height - 1);
    }
}

class KeyBox : TextBox {
    public string Keys0 = ""; public event EventHandler Captured;
    public KeyBox() { ReadOnly = true; BackColor = Theme.Field; ForeColor = Theme.Text; TextAlign = HorizontalAlignment.Center; Multiline = true; AutoSize = false; }
    // Grows to show all of a long key text.
    void Fit() {
        int w = ClientSize.Width - 6; if (w < 1) return; // the box keeps a margin inside
        int h = TextRenderer.MeasureText(Text.Length == 0 ? "A" : Text, Font, new Size(w, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height + Height - ClientSize.Height + 3;
        if (Height != h) Height = h;
    }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Fit(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); }
    protected override bool ProcessCmdKey(ref Message m, Keys data) {
        // Tab and Esc are captured too, so Alt+N is the keyboard's way out.
        if (data == (Keys.Alt | Keys.N)) { Form f = FindForm(); if (f != null) f.SelectNextControl(this, true, true, true, true); return true; }
        string s = KeySender.FromPress(data);
        if (s != null) { Keys0 = s; Text = KeySender.Show(s); if (Captured != null) Captured(this, EventArgs.Empty); }
        return true;
    }
}

// The steps or the popup choices: a list with Add, Edit, Remove, Up and Down.
class DeedList {
    public readonly TableLayoutPanel Panel; public readonly ListBox Box = new ListBox(); public readonly List<Deed> Items = new List<Deed>();
    Button add = new Push(), edit = new Push(), remove = new Push(), up = new Push(), down = new Push();
    DeedType type; ToolTip tip; int hovered = -1;
    public DeedList(DeedType t, IEnumerable<Deed> start, ToolTip tips, Action changed) {
        type = t; tip = tips; foreach (Deed d in start) Items.Add(d.Clone());
        string id = t == DeedType.Steps ? "steps" : "popup";
        Panel = SettingsForm.Grid(id + "panel", 100);
        SettingsForm.Wide(Box, id); Box.IntegralHeight = false; Box.HorizontalScrollbar = true; Box.Height = 90;
        Box.DrawMode = DrawMode.OwnerDrawFixed; Box.DrawItem += DrawRow;
        EventHandler tall = delegate { Box.ItemHeight = Theme.High(Box); Extent(); }; Box.FontChanged += tall; Box.HandleCreated += tall;
        FlowLayoutPanel buttons = new FlowLayoutPanel(); buttons.Name = id + "buttons"; buttons.WrapContents = false; /* else it is measured as several lines */ buttons.AutoSize = true; buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink; buttons.Margin = Padding.Empty; buttons.Anchor = AnchorStyles.Left;
        buttons.Controls.AddRange(new Control[] { SettingsForm.Btn(add, id + "-add", "Add"), SettingsForm.Btn(edit, id + "-edit", "Edit"), SettingsForm.Btn(remove, id + "-remove", "Remove"), SettingsForm.Btn(up, id + "-up", "Up"), SettingsForm.Btn(down, id + "-down", "Down") });
        SettingsForm.Across(Panel, 0, Box); SettingsForm.Across(Panel, 1, buttons);
        add.Click += delegate { Open(-1); changed(); };
        edit.Click += delegate { Open(Box.SelectedIndex); changed(); };
        Box.DoubleClick += delegate { if (Box.SelectedIndex >= 0) { Open(Box.SelectedIndex); changed(); } };
        remove.Click += delegate { int i = Box.SelectedIndex; Items.RemoveAt(i); Fill(Math.Min(i, Items.Count - 1)); changed(); };
        up.Click += delegate { Move(-1); changed(); };
        down.Click += delegate { Move(1); changed(); };
        Box.SelectedIndexChanged += delegate { Enable(); };
        Box.MouseMove += delegate(object o, MouseEventArgs e) {
            int i = Box.IndexFromPoint(e.Location); if (i == hovered) return;
            hovered = i; tip.SetToolTip(Box, i >= 0 && i < Items.Count ? Items[i].Details() : "");
        };
        Fill(Items.Count > 0 ? 0 : -1);
    }
    // Adds one, at i = -1, or edits the one at i, in a dialog of its own.
    void Open(int i) {
        bool steps = type == DeedType.Steps; int n = i < 0 ? Items.Count + 1 : i + 1;
        using (ActionDialog d = new ActionDialog(i < 0 ? null : Items[i], steps ? Place.Step : Place.Choice, (steps ? "Step " : "Popup choice ") + n, !steps)) {
            if (d.ShowDialog(Box.FindForm()) != DialogResult.OK) return;
            if (i < 0) Items.Add(d.Result); else Items[i] = d.Result;
        }
        Fill(n - 1);
    }
    void Move(int by) { int i = Box.SelectedIndex; Deed d = Items[i]; Items.RemoveAt(i); Items.Insert(i + by, d); Fill(i + by); }
    void Fill(int select) {
        Box.BeginUpdate(); Box.Items.Clear(); hovered = -1;
        for (int i = 0; i < Items.Count; i++) {
            Deed d = Items[i]; string s = Deed.Cut(d.Label(), 120);
            Box.Items.Add(type == DeedType.Steps ? (i + 1) + ". " + s : d.Name.Length > 0 ? d.Name + " - " + s : s);
        }
        Box.SelectedIndex = select; Box.EndUpdate(); Extent(); Enable();
    }
    const TextFormatFlags RowText = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
    void Extent() {
        int w = 0; foreach (object item in Box.Items) w = Math.Max(w, TextRenderer.MeasureText((string)item, Box.Font, Size.Empty, RowText).Width);
        Box.HorizontalExtent = w;
    }
    void DrawRow(object sender, DrawItemEventArgs e) {
        e.DrawBackground();
        if (e.Index >= 0) TextRenderer.DrawText(e.Graphics, (string)Box.Items[e.Index], e.Font, new Rectangle(e.Bounds.X, e.Bounds.Y, Math.Max(e.Bounds.Width, Box.HorizontalExtent), e.Bounds.Height), e.ForeColor, RowText);
        e.DrawFocusRectangle();
    }
    void Enable() {
        int i = Box.SelectedIndex;
        add.Enabled = Items.Count < (type == DeedType.Steps ? Deed.MaxSteps : Deed.MaxChoices);
        edit.Enabled = remove.Enabled = i >= 0; up.Enabled = i > 0; down.Enabled = i >= 0 && i < Items.Count - 1;
    }
}

// The gesture list: entries Windows uses are greyed.
class GestureCombo : DarkCombo {
    public Predicate<int> Grey;
    protected override void DrawEntry(DrawItemEventArgs e, Color fore) {
        if (Grey != null && Grey(e.Index)) { using (SolidBrush fill = new SolidBrush(Theme.Field)) e.Graphics.FillRectangle(fill, e.Bounds); fore = Theme.Greyed; }
        base.DrawEntry(e, fore);
    }
}

// Edits one action: a gesture's, or a step, toggle side or popup choice inside another. It works on copies, so Cancel drops everything.
class ActionDialog : Form {
    static readonly string[] TypeNames = { "Key", "Open", "Type text", "Steps", "Toggle", "Popup", "Pause", "Hold mouse button", "Scroll" }; // in DeedType order
    static readonly string[] Buttons = { "left", "right", "middle" };
    public Deed Result; public string Id;
    ComboBox count, kind, types = new DarkCombo(), list = new DarkCombo(), button = new DarkCombo(); KeyBox box = new KeyBox(); WrapLabel holdNote;
    TextBox target = new TextBox(), args = new TextBox(), typed = new TextBox(), name = new TextBox(); CheckBox enter = new CheckBox(); NumericUpDown seconds = new NumericUpDown(), speed = new NumericUpDown(), coast = new NumericUpDown(); WrapLabel scrollNote;
    DeedList steps, choices; Deed[] sides = new Deed[2]; WrapLabel[] shown = new WrapLabel[2]; WrapLabel note, hint; Zone zone; string old, keptName = ""; bool named, busy, ready;
    List<GestureDef> offered; List<DeedType> allowed = new List<DeedType>(); Control[] panels = new Control[TypeNames.Length];
    Button ok = new Push(); ToolTip tip = new ToolTip();
    Panel body = new Panel(); TableLayoutPanel middle, bar; // the middle scrolls, the bar stays
    float k = 1; internal Rectangle Room; // the working area to stay in; --check sets it, else it is the dialog's screen's
    Func<string, object> read; WrapLabel why; TableLayoutPanel blockedRow; int step; // step: which way an arrow or the wheel is going

    // The lines under the common actions. old is the id being edited, or null when adding.
    public static string Notes(Zone z, string old, string id, int maxContacts) {
        List<string> r = new List<string>(); Deed had;
        if (id != old && z.Act.TryGetValue(id, out had)) r.Add("Already set: " + Deed.Cut(had.Label(), 120) + ". OK replaces it.");
        GKind k = GestureDef.KindOf(id);
        if (k == GKind.Double) r.Add("Single taps here will wait 0.3 s. Tap-and-drag will not work here.");
        if (k == GKind.Hold) r.Add("A finger resting here can trigger this.");
        if (id[0] == '4' && maxContacts > 0 && maxContacts < 4) r.Add("This trackpad reports up to " + maxContacts + " fingers.");
        return string.Join("\n", r.ToArray());
    }
    // An Open target as it is kept: no quotes around it, and www. gets its https://.
    public static string Tidy(string s) {
        s = s.Trim(); if (s.Length > 1 && s[0] == '"' && s[s.Length - 1] == '"') s = s.Substring(1, s.Length - 2).Trim();
        return s.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + s : s;
    }
    // Typed tabs would change fields.
    public static string Untab(string s) { return s.Replace('\t', ' '); }
    public static bool Complete(Deed d) {
        switch (d.Type) {
            case DeedType.Key: case DeedType.Open: case DeedType.Text: return d.Value.Length > 0;
            case DeedType.Pause: return d.Wait >= Deed.MinWait && d.Wait <= Deed.MaxWait;
            case DeedType.HoldButton: return Array.IndexOf(Buttons, d.Value) >= 0;
            case DeedType.Scroll: return d.Speed >= Deed.MinSpeed && d.Speed <= Deed.MaxSpeed && d.Coast >= 0 && d.Coast <= Deed.MaxCoast;
            default:
                int least = d.Type == DeedType.Toggle ? 2 : 1, most = d.Type == DeedType.Steps ? Deed.MaxSteps : d.Type == DeedType.Popup ? Deed.MaxChoices : 2;
                return d.Kids.Count >= least && d.Kids.Count <= most && d.Kids.TrueForAll(Complete);
        }
    }
    // The first key or text step directly after an Open, which may come before the program is ready; or -1.
    public static int Unpaused(List<Deed> steps) {
        for (int i = 1; i < steps.Count; i++) if (steps[i - 1].Type == DeedType.Open && (steps[i].Type == DeedType.Key || steps[i].Type == DeedType.Text)) return i;
        return -1;
    }

    // A gesture's action. id is the gesture being edited, or null to add one.
    public ActionDialog(Zone z, string id) : this(z, id, Conflicts.Read) { }
    // windows reads the touchpad settings; --check gives its own.
    internal ActionDialog(Zone z, string id, Func<string, object> windows) {
        zone = z; old = id; read = windows;
        string start = id;
        if (start == null) { GestureDef free = z.Offers(1, null).Find(delegate(GestureDef g) { return !z.Act.ContainsKey("1-" + g.Name) && !Taken("1-" + g.Name); }); start = "1-" + (free == null ? "tap" : free.Name); }
        Deed had = null; if (id != null) z.Act.TryGetValue(id, out had); // id may have no action yet
        Build(had, Place.Gesture, had == null ? "Add gesture" : "Edit gesture", start);
    }
    // Opens on this type. No effect if the action is of that type already.
    internal void StartAt(DeedType t) {
        int i = allowed.IndexOf(t); if (i < 0 || i == types.SelectedIndex) return;
        types.SelectedIndex = i; ActiveControl = First(t);
    }
    // Where the focus goes for a type.
    Control First(DeedType t) { return t == DeedType.Key ? box : t == DeedType.Open ? target : t == DeedType.Text ? typed : t == DeedType.Scroll ? speed : (Control)types; }
    // An action inside another. named: a popup choice, which has a name in the menu.
    public ActionDialog(Deed start, Place place, string title, bool named) { this.named = named; Build(start, place, title, null); }

    void Build(Deed had, Place place, string title, string gesture) {
        Deed d = had == null ? new Deed() : had.Clone(); keptName = d.Name;
        SuspendLayout(); Font = SettingsForm.UiFont; AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = title; Icon = AppIcon.Window; ClientSize = new Size(464, 341); FormBorderStyle = FormBorderStyle.Sizable; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        middle = SettingsForm.Grid("middle", 100); middle.Dock = DockStyle.Top; middle.Padding = new Padding(6, 8, 6, 4);
        List<Control> parts = new List<Control>(), use = new List<Control>(); // use: which gesture it is for, at the bottom
        if (gesture != null) {
            count = new DarkCombo();
            GestureCombo gestures = new GestureCombo(); gestures.Grey = delegate(int i) { return offered != null && i < offered.Count && Blocked(i); }; kind = gestures;
            SettingsForm.Wide(count, "fingers"); count.DropDownStyle = ComboBoxStyle.DropDownList; count.Items.AddRange(GestureDef.FN);
            SettingsForm.Wide(kind, "gesture"); kind.DropDownStyle = ComboBoxStyle.DropDownList; kind.MaxDropDownItems = 15;
            TableLayoutPanel top = SettingsForm.Grid("toprow", 0, 37, 0, 63); // gesture names are the longer ones
            SettingsForm.Line(top, 0, SettingsForm.Caption("fingerscaption", "Fingers"), count, SettingsForm.Caption("gesturecaption", "Gesture"), kind);
            note = SettingsForm.Wrap("note", ""); note.Margin = new Padding(3, 6, 3, 6);
            Label useFor = SettingsForm.Caption("usefor", "Use for"); useFor.Margin = new Padding(3, 12, 3, 3);
            use.Add(useFor); use.Add(top); use.Add(note);
            // Arrows and the wheel step over greyed gestures; a click on one is just undone.
            kind.KeyDown += delegate(object o, KeyEventArgs e) { step = e.KeyCode == Keys.Down || e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up || e.KeyCode == Keys.Left ? -1 : 0; };
            kind.KeyUp += delegate { step = 0; }; kind.DropDown += delegate { step = 0; };
            kind.MouseWheel += delegate(object o, MouseEventArgs e) { step = e.Delta < 0 ? 1 : -1; };
            blockedRow = SettingsForm.Grid("blockedrow", 0, 100); Button settings = new Push();
            why = SettingsForm.Wrap("blocked", ""); why.Margin = new Padding(3, 0, 3, 3);
            Panel sign = new Panel(); sign.Name = "blockedicon"; sign.Size = new Size(16, 16); sign.Margin = new Padding(3, 0, 0, 3); sign.Paint += delegate(object o, PaintEventArgs e) { SettingsForm.Triangle(e.Graphics, sign.ClientSize); };
            SettingsForm.Btn(settings, "touchpad", "Open touchpad settings"); settings.Click += delegate { SettingsForm.OpenTouchpad(); };
            SettingsForm.Line(blockedRow, 0, sign, why); blockedRow.Controls.Add(settings, 1, 1); blockedRow.Visible = false;
            use.Add(blockedRow);
        }
        if (named) {
            TableLayoutPanel row = SettingsForm.Grid("namerow", 0, 100); SettingsForm.Wide(name, "name"); name.Text = d.Name;
            SettingsForm.Line(row, 0, SettingsForm.Caption("namecaption", "Name in menu"), new Frame(name));
            parts.Add(row);
        }
        SettingsForm.Wide(types, "type"); types.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (DeedType t in Enum.GetValues(typeof(DeedType))) if (Deed.Allowed(place, t)) { allowed.Add(t); types.Items.Add(TypeNames[(int)t]); }
        TableLayoutPanel typerow = SettingsForm.Grid("typerow", 0, 100);
        SettingsForm.Line(typerow, 0, SettingsForm.Caption("typecaption", "Action"), types);
        parts.Add(typerow);
        foreach (DeedType t in allowed) { Control p = PanelFor(t, d); panels[(int)t] = p; p.Visible = false; parts.Add(p); }
        parts.AddRange(use);
        for (int i = 0; i < parts.Count; i++) SettingsForm.Across(middle, i, parts[i]);

        body.Name = "body"; body.Dock = DockStyle.Fill; body.AutoScroll = true; body.Controls.Add(middle);
        Button no = new Push();
        SettingsForm.Btn(ok, "ok", "OK"); ok.Click += delegate { Accept(); };
        SettingsForm.Btn(no, "cancel", "Cancel"); no.DialogResult = DialogResult.Cancel;
        ok.Padding = no.Padding = new Padding(22, 1, 22, 1); ok.Tag = "accent";
        bar = SettingsForm.Grid("dialogbar", 100, 0, 0); bar.Dock = DockStyle.Bottom; bar.Padding = new Padding(10, 4, 10, 8); Theme.EdgeAbove(bar);
        bar.Controls.Add(ok, 1, 0); bar.Controls.Add(no, 2, 0);

        types.SelectedIndex = Math.Max(0, allowed.IndexOf(d.Type)); panels[(int)Type].Visible = true;
        types.SelectedIndexChanged += delegate { SwitchType(); };
        if (gesture != null) {
            count.SelectedIndex = gesture[0] - '1'; Offer(gesture.Substring(2));
            count.SelectedIndexChanged += delegate { Offer(Id.Substring(2)); };
            kind.SelectedIndexChanged += delegate { if (!busy) Choose(); };
        }
        Controls.Add(body); Controls.Add(bar); // the bar is docked first, so it stays in view
        Colour(); // every type's fields are made by now
        ActiveControl = First(Type);
        ResumeLayout(false); PerformLayout();

        // Sizes from here on are in real pixels.
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96;
        Size = Scaled(480, 380); body.SizeChanged += delegate { Stretch(); };
        ready = true; Check();
    }
    void Colour() {
        Theme.Apply(this); Theme.DarkTitle(this);
    }
    protected override void OnSystemColorsChanged(EventArgs e) { base.OnSystemColorsChanged(e); if (!ready) return; Colour(); Invalidate(true); }
    // The fields for one type, filled from d if that is its type.
    Control PanelFor(DeedType t, Deed d) {
        bool mine = d.Type == t;
        if (t == DeedType.Key) {
            TableLayoutPanel p = SettingsForm.Grid("keypanel", 100);
            SettingsForm.Wide(box, "key"); SettingsForm.Wide(list, "presets"); list.DropDownStyle = ComboBoxStyle.DropDownList; list.MaxDropDownItems = 12;
            for (int i = 0; i < KeySender.Presets.GetLength(0); i++) list.Items.Add(KeySender.Presets[i, 0]);
            string current = mine ? d.Value : "";
            box.Keys0 = current; box.Text = KeySender.Show(current);
            for (int i = 0; i < list.Items.Count; i++) if (KeySender.Presets[i, 1] == current) list.SelectedIndex = i;
            list.SelectedIndexChanged += delegate { if (busy || list.SelectedIndex < 0) return; box.Keys0 = KeySender.Presets[list.SelectedIndex, 1]; box.Text = KeySender.Show(box.Keys0); Changed(); };
            box.Captured += delegate { busy = true; list.SelectedIndex = -1; busy = false; Changed(); };
            Control[] c = { SettingsForm.Wrap("keycaption", "Click the box, then press the key or shortcut. Alt+N leaves the box."), new Frame(box), SettingsForm.Wrap("presetscaption", "Or choose a common action:"), list };
            for (int i = 0; i < c.Length; i++) SettingsForm.Across(p, i, c[i]);
            return p;
        }
        if (t == DeedType.Open) {
            TableLayoutPanel p = SettingsForm.Grid("openpanel", 100);
            SettingsForm.Wide(target, "target"); SettingsForm.Wide(args, "args"); target.Text = mine ? d.Value : ""; args.Text = mine ? d.Args : "";
            target.TextChanged += delegate { Check(); };
            Button file = new Push(), folder = new Push();
            FlowLayoutPanel browse = new FlowLayoutPanel(); browse.Name = "browse"; browse.WrapContents = false; browse.AutoSize = true; browse.AutoSizeMode = AutoSizeMode.GrowAndShrink; browse.Margin = Padding.Empty; browse.Anchor = AnchorStyles.Left;
            browse.Controls.AddRange(new Control[] { SettingsForm.Btn(file, "file", "File..."), SettingsForm.Btn(folder, "folder", "Folder...") });
            file.Click += delegate { using (OpenFileDialog o = new OpenFileDialog()) if (o.ShowDialog(this) == DialogResult.OK) target.Text = o.FileName; };
            folder.Click += delegate { using (FolderBrowserDialog o = new FolderBrowserDialog()) if (o.ShowDialog(this) == DialogResult.OK) target.Text = o.SelectedPath; };
            Control[] c = { SettingsForm.Wrap("targetcaption", "Program, folder, file or web address:"), new Frame(target), browse, SettingsForm.Wrap("argscaption", "Program arguments (optional)"), new Frame(args) };
            for (int i = 0; i < c.Length; i++) SettingsForm.Across(p, i, c[i]);
            return p;
        }
        if (t == DeedType.Text) {
            TableLayoutPanel p = SettingsForm.Grid("textpanel", 100);
            SettingsForm.Wide(typed, "typed"); typed.Multiline = typed.AcceptsReturn = true; typed.ScrollBars = ScrollBars.Vertical; typed.Height = 90; typed.MaxLength = int.MaxValue;
            typed.Text = mine ? d.Value.Replace("\n", "\r\n") : "";
            typed.TextChanged += delegate {
                if (typed.Text.IndexOf('\t') >= 0) { int at = typed.SelectionStart; typed.Text = Untab(typed.Text); typed.SelectionStart = at; typed.ScrollToCaret(); } // pasted
                Check();
            };
            enter.Name = "pressenter"; enter.Text = "Press Enter at the end"; enter.AutoSize = true; enter.Anchor = AnchorStyles.Left; enter.Checked = mine && d.Enter;
            Control[] c = { SettingsForm.Wrap("typedcaption", "Text to type:"), typed, enter, SettingsForm.Wrap("textnote", "Saved as plain text. Don't store passwords here.") };
            for (int i = 0; i < c.Length; i++) SettingsForm.Across(p, i, c[i]);
            return p;
        }
        if (t == DeedType.Steps) {
            steps = new DeedList(t, mine ? d.Kids : new List<Deed>(), tip, Changed);
            hint = SettingsForm.Wrap("pausehint", ""); SettingsForm.Across(steps.Panel, 2, hint); Hint();
            return steps.Panel;
        }
        if (t == DeedType.Popup) { choices = new DeedList(t, mine ? d.Kids : new List<Deed>(), tip, Changed); return choices.Panel; }
        if (t == DeedType.Toggle) {
            TableLayoutPanel p = SettingsForm.Grid("togglepanel", 0, 100, 0);
            for (int i = 0; i < 2; i++) {
                int n = i; string word = i == 0 ? "First" : "Then", id = word.ToLowerInvariant();
                if (mine && i < d.Kids.Count) sides[i] = d.Kids[i];
                shown[i] = SettingsForm.Wrap(id, ""); Button edit = new Push();
                edit.Click += delegate {
                    using (ActionDialog x = new ActionDialog(sides[n], Place.Choice, "Toggle: " + word, false)) { if (x.ShowDialog(this) != DialogResult.OK) return; sides[n] = x.Result; }
                    Side(n); Changed();
                };
                SettingsForm.Line(p, i, SettingsForm.Caption(id + "caption", word), shown[i], SettingsForm.Btn(edit, "edit-" + id, "Edit"));
                Side(i);
            }
            return p;
        }
        if (t == DeedType.HoldButton) {
            TableLayoutPanel p = SettingsForm.Grid("holdpanel", 100);
            SettingsForm.Wide(button, "button"); button.DropDownStyle = ComboBoxStyle.DropDownList; button.Items.AddRange(new string[] { "Left", "Right", "Middle" });
            button.SelectedIndex = Math.Max(0, mine ? Array.IndexOf(Buttons, d.Value) : 0);
            holdNote = SettingsForm.Wrap("holdnote", HoldHelp(true));
            Control[] c = { SettingsForm.Wrap("buttoncaption", "Mouse button:"), button, holdNote };
            for (int i = 0; i < c.Length; i++) SettingsForm.Across(p, i, c[i]);
            return p;
        }
        if (t == DeedType.Scroll) {
            TableLayoutPanel p = SettingsForm.Grid("scrollpanel", 0, 0, 100);
            speed.Name = "speed"; coast.Name = "coast"; speed.Anchor = coast.Anchor = AnchorStyles.Left; speed.Width = coast.Width = 90;
            speed.Minimum = Deed.MinSpeed; speed.Maximum = Deed.MaxSpeed; speed.Increment = 100; speed.Value = mine ? d.Speed : new Deed().Speed;
            coast.Maximum = Deed.MaxCoast; coast.Increment = 25; coast.Value = mine ? d.Coast : new Deed().Coast;
            SettingsForm.Line(p, 0, SettingsForm.Caption("speedcaption", "Speed"), new Frame(speed));
            SettingsForm.Line(p, 1, SettingsForm.Caption("coastcaption", "Coasting"), new Frame(coast), SettingsForm.Caption("coastunit", "ms"));
            scrollNote = SettingsForm.Wrap("scrollnote", ScrollHelp(true)); SettingsForm.Across(p, 2, scrollNote);
            return p;
        }
        TableLayoutPanel pause = SettingsForm.Grid("pausepanel", 0, 100);
        seconds.Name = "seconds"; seconds.Anchor = AnchorStyles.Left; seconds.Width = 90; seconds.DecimalPlaces = mine && d.Wait % 10 != 0 ? 3 : 2;
        seconds.Minimum = Deed.MinWait / 1000m; seconds.Maximum = Deed.MaxWait / 1000m; seconds.Increment = 0.1m; seconds.Value = mine ? d.Wait / 1000m : 1;
        SettingsForm.Line(pause, 0, SettingsForm.Caption("secondscaption", "Seconds"), new Frame(seconds));
        return pause;
    }
    void Side(int i) {
        shown[i].Text = sides[i] == null ? "(not set)" : Deed.Cut(sides[i].Label(), 120);
        tip.SetToolTip(shown[i], sides[i] == null ? "" : sides[i].Details());
    }
    void Hint() {
        int i = Unpaused(steps.Items);
        hint.Text = i < 0 ? "" : "Step " + (i + 1) + " follows Open. A slow program may miss it, so add a pause between them.";
    }
    DeedType Type { get { return allowed[types.SelectedIndex]; } }
    // The action as entered so far.
    internal Deed Entered() {
        Deed d = new Deed(); d.Type = Type; d.Name = named ? name.Text.Trim() : keptName;
        switch (d.Type) {
            case DeedType.Key: d.Value = box.Keys0; break;
            case DeedType.Open: d.Value = Tidy(target.Text); d.Args = args.Text.Trim(); break;
            case DeedType.Text: d.Value = Untab(typed.Text.Replace("\r\n", "\n").Replace('\r', '\n')); d.Enter = enter.Checked; break;
            case DeedType.Pause: d.Wait = (int)Math.Round(seconds.Value * 1000); break;
            case DeedType.HoldButton: d.Value = Buttons[button.SelectedIndex]; break;
            case DeedType.Scroll: d.Speed = (int)Math.Round(speed.Value); d.Coast = (int)Math.Round(coast.Value); break;
            case DeedType.Toggle: foreach (Deed s in sides) if (s != null) d.Kids.Add(s.Clone()); break;
            default: foreach (Deed s in (d.Type == DeedType.Steps ? steps : choices).Items) d.Kids.Add(s.Clone()); break;
        }
        return d;
    }
    void Accept() {
        Deed d = Entered();
        if (d.Type == DeedType.Key) try { KeySender.Parse(d.Value); } catch (Exception) { Msg.Show(this, "That key can't be used.", "CornerTap", MessageBoxButtons.OK); return; }
        Result = d; DialogResult = DialogResult.OK;
    }
    void Check() {
        if (!ready) return;
        Deed d = Entered(); ok.Enabled = Complete(d) && Deed.Fits(d.Type, Id);
    }
    static string ScrollHelp(bool fits) { return fits ? "Follows your fingers until you lift them. Coasting 0 stops at once." : "Only works on a straight swipe with 2, 3 or 4 fingers."; }
    static string HoldHelp(bool hold) { return hold ? "Rest until the button goes down, drag, then lift to release the button." : "Only works on a Hold gesture."; }
    // After something that can change how tall the content is.
    void Changed() { if (hint != null) Hint(); Check(); Grow(); }
    void SwitchType() {
        SuspendLayout(); middle.SuspendLayout();
        foreach (DeedType t in allowed) panels[(int)t].Visible = t == Type;
        middle.ResumeLayout(true); ResumeLayout(true);
        Changed();
    }
    Size Scaled(int w, int h) { return new Size((int)(w * k), (int)(h * k)); }
    Rectangle Area { get { return Room.IsEmpty ? Screen.FromControl(this).WorkingArea : Room; } }
    void Limit(Rectangle area) {
        MinimumSize = Size.Empty; MaximumSize = area.Size; MinimumSize = SettingsForm.Within(Scaled(420, 380), area.Size);
    }
    // The text box or list, which takes the spare height.
    Control Stretching { get { return Type == DeedType.Text ? typed : Type == DeedType.Steps ? steps.Box : Type == DeedType.Popup ? (Control)choices.Box : null; } }
    int Least { get { return (int)(90 * k); } }
    void Stretch() {
        if (!ready || Stretching == null) return;
        Control c = Stretching; int h = Math.Max(Least, c.Height + body.ClientSize.Height - middle.Height);
        if (h != c.Height) c.Height = h;
    }
    // Taller when the content needs it, never shorter: that is the user's choice. It stays wholly on its screen,
    // and only a screen too small for it makes the middle scroll.
    internal void Grow() {
        if (!ready) return;
        Rectangle area = Area; Limit(area);
        if (Stretching != null) Stretching.Height = Least;
        PerformLayout(); body.PerformLayout(); middle.PerformLayout();
        int need = middle.Height + bar.Height + Height - ClientSize.Height;
        Size = SettingsForm.Within(new Size(Width, Math.Max(need, Height)), area.Size);
        if (Bounds.IntersectsWith(area)) // not when it is parked off-screen for a picture
            Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)), Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
        PerformLayout(); Stretch();
    }
    protected override void OnLoad(EventArgs e) { base.OnLoad(e); Grow(); } // it has its place, so its screen, by now
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); Limit(Area); } // also after a move
    protected override void Dispose(bool disposing) { if (disposing) tip.Dispose(); base.Dispose(disposing); }
    // For --check: the dialog as it would be at z times this display's scale.
    internal void Zoom(float z) { k *= z; Font = new Font(SettingsForm.UiFont.FontFamily, SettingsForm.UiFont.Size * z); Scale(new SizeF(z, z)); }
    void Offer(string name) {
        busy = true; offered = zone.Offers(count.SelectedIndex + 1, old); kind.Items.Clear();
        foreach (GestureDef g in offered) kind.Items.Add(g.Label);
        int at = offered.FindIndex(delegate(GestureDef g) { return g.Name == name; });
        if (at < 0 || Blocked(at)) at = Math.Max(0, offered.FindIndex(delegate(GestureDef g) { return !Blocked(offered.IndexOf(g)); }));
        kind.SelectedIndex = at;
        busy = false; Explain(); Pick();
    }
    // The gesture being edited is never greyed for its own entry.
    bool Blocked(int i) { string id = (count.SelectedIndex + 1) + "-" + offered[i].Name; return id != old && Taken(id); }
    // Windows has it and this zone does not override that.
    bool Taken(string id) { return !zone.Override.Contains(id) && Conflicts.Blocker(id, read) != null; }
    void Choose() {
        int i = kind.SelectedIndex, last = offered.FindIndex(delegate(GestureDef g) { return Id.Substring(2) == g.Name; });
        if (Blocked(i)) {
            int to = i; if (step != 0) do to += step; while (to >= 0 && to < offered.Count && Blocked(to));
            busy = true; kind.SelectedIndex = step != 0 && to >= 0 && to < offered.Count ? to : last; busy = false;
        }
        Explain(); Pick();
    }
    // Which Windows settings grey out gestures with this many fingers.
    void Explain() {
        List<string> fixes = new List<string>();
        foreach (GestureDef g in offered) {
            string id = (count.SelectedIndex + 1) + "-" + g.Name, fix = Conflicts.Fix(id, read); if (fix == null || zone.Override.Contains(id)) continue;
            foreach (string one in fix.Split(new string[] { " and " }, StringSplitOptions.None)) if (!fixes.Contains(one)) fixes.Add(one);
        }
        why.Text = fixes.Count == 0 ? "" : "Windows uses some of these gestures. To choose them, go to Windows' touchpad settings and " + string.Join(", ", fixes.ToArray()) + ".";
        blockedRow.Visible = fixes.Count > 0; kind.Invalidate();
    }
    // Read again on the way back from Windows settings.
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); if (kind != null) Offer(Id.Substring(2)); }
    void Pick() { Id = (count.SelectedIndex + 1) + "-" + offered[kind.SelectedIndex].Name; note.Text = Notes(zone, old, Id, Pad.MaxContacts); if (holdNote != null) holdNote.Text = HoldHelp(Deed.Fits(DeedType.HoldButton, Id)); if (scrollNote != null) scrollNote.Text = ScrollHelp(Deed.Fits(DeedType.Scroll, Id)); if (ready) { Check(); Grow(); } }
}

// Windows touchpad gestures that would fire along with ours. Only ever reads the Windows settings.
static class Conflicts {
    class Rule {
        public int Fingers; public bool Swipe; public string Value, Also, Setting; // Fingers 0: roll taps with any count
        public Rule(int fingers, bool swipe, string value, string setting) { Fingers = fingers; Swipe = swipe; Value = value; Setting = setting; }
    }
    static readonly Rule[] Rules = {
        new Rule(1, false, "TapsEnabled", "Tap with a single finger to single-click"),
        new Rule(2, false, "TwoFingerTapEnabled", "Tap with two fingers to right-click") { Also = "TapsEnabled" },
        new Rule(3, false, "ThreeFingerTapEnabled", "Three-finger gestures: Taps"),
        new Rule(3, true, "ThreeFingerSlideEnabled", "Three-finger gestures: Swipes"),
        new Rule(4, false, "FourFingerTapEnabled", "Four-finger gestures: Taps"),
        new Rule(4, true, "FourFingerSlideEnabled", "Four-finger gestures: Swipes"),
        new Rule(0, false, "ZoomEnabled", "Pinch to zoom"),
        new Rule(2, true, "PanEnabled", "Drag two fingers to scroll")
    };
    public const string Unknown = "Can't tell if Windows also uses this. Check its touchpad settings.";

    public static object Read(string name) {
        try {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad")) return k == null ? null : k.GetValue(name);
        } catch (Exception) { return null; }
    }

    static bool Covers(Rule r, string id) {
        int f = id[0] - '0'; GKind k = GestureDef.KindOf(id);
        if (r.Fingers == 0) return f >= 2 && k == GKind.Roll;
        return f == r.Fingers && (r.Swipe ? k >= GKind.Swipe : k == GKind.Tap || k == GKind.Double || k == GKind.Roll);
    }
    // Null when Windows' value can't be told.
    static bool? On(Rule r, Func<string, object> read) {
        object v = read(r.Value), also = r.Also == null ? 1 : read(r.Also);
        if (!(v is int) || !(also is int)) return null;
        return (int)v != 0 && (int)also != 0;
    }
    // Every gesture Windows has taken, for Config.Locked. Each setting is read once.
    public static HashSet<string> Taken(Func<string, object> read) {
        Dictionary<string, object> known = new Dictionary<string, object>();
        Func<string, object> once = delegate(string name) { object v; if (!known.TryGetValue(name, out v)) known[name] = v = read(name); return v; };
        HashSet<string> r = new HashSet<string>();
        for (int f = 1; f <= 4; f++) foreach (GestureDef g in GestureDef.All) { string id = f + "-" + g.Name; if (GestureDef.Valid(id) && Blocker(id, once) != null) r.Add(id); }
        return r;
    }
    // The Windows settings that have to be off before this gesture can be chosen, or null.
    public static string Blocker(string id, Func<string, object> read) {
        List<string> r = new List<string>();
        foreach (Rule rule in Rules) if (Covers(rule, id) && On(rule, read) == true) r.Add(rule.Setting);
        return r.Count == 0 ? null : string.Join(" and ", r.ToArray());
    }
    // What to do in Windows about a blocked gesture, worded as the banner does.
    public static string Fix(string id, Func<string, object> read) {
        List<string> r = new List<string>();
        foreach (Rule rule in Rules) if (Covers(rule, id) && On(rule, read) == true)
            r.Add(Stop(rule));
        return r.Count == 0 ? null : string.Join(" and ", r.ToArray());
    }
    // What to do in Windows to end one rule.
    static string Stop(Rule rule) {
        return rule.Fingers == 3 || rule.Fingers == 4 ? "set " + (rule.Fingers == 3 ? "three" : "four") + "-finger " + (rule.Swipe ? "swipes" : "taps") + " to \"Nothing\"" : "turn off \"" + rule.Setting + "\"";
    }
    public const string Custom = "Windows custom action";
    // What Windows' values 1 to 4 for a three- or four-finger tap do, and 1 to 3 for their swipes: up, down, left, right.
    static readonly string[] TapDoes = { "Search", "Action center", "Play/pause", "Middle-click" };
    static readonly string[][] SwipeDoes = {
        new string[] { "Task view", "Show desktop", "Switch apps", "Switch apps" },
        new string[] { "Task view", "Show desktop", "Switch desktops", "Switch desktops" },
        new string[] { "Volume up", "Volume down", "Previous track", "Next track" }
    };
    // What Windows does with a gesture it has taken, or null when it has not.
    public static string Does(string id, Func<string, object> read) {
        foreach (Rule rule in Rules) {
            if (!Covers(rule, id) || On(rule, read) != true) continue;
            if (rule.Fingers == 0) return "Pinch to zoom";
            if (rule.Fingers == 1) return GestureDef.KindOf(id) == GKind.Double ? "Double-click" : "Left-click";
            if (rule.Fingers == 2) return rule.Swipe ? "Scroll" : "Right-click";
            object set = read(rule.Value); int v = set is int ? (int)set : 0;
            if (!rule.Swipe) return v >= 1 && v <= TapDoes.Length ? TapDoes[v - 1] : Custom;
            if (v < 1 || v > SwipeDoes.Length) return Custom; // 65535: chosen for each direction
            string way = id.Substring(2); string[] does = SwipeDoes[v - 1];
            int up = way.StartsWith("up") ? 0 : way.StartsWith("down") ? 1 : -1, side = way.EndsWith("left") ? 2 : way.EndsWith("right") ? 3 : -1;
            if (up < 0) return does[side];
            return side < 0 ? does[up] : does[up] + " or " + does[side].ToLowerInvariant(); // Windows has no diagonals: it takes one of the two
        }
        return null;
    }
    // The zones and gestures that clash with a one- or two-finger setting or pinch to zoom.
    class Clash {
        public List<string> Gestures = new List<string>(), Where = new List<string>(); public int More;
        public void Add(string id, string place) {
            string g = GestureDef.FN[id[0] - '1'].Split(' ')[0].ToLowerInvariant() + "-finger " + GestureDef.All[GestureDef.Index(id)].Label.ToLowerInvariant();
            if (!Gestures.Contains(g)) Gestures.Add(g);
            if (Where.Contains(place)) return;
            if (Where.Count < 2) Where.Add(place); else More++;
        }
        public string Named() { return string.Join(", ", Gestures.ToArray()) + " in: " + Places(Where, More); }
    }
    static string Places(List<string> where, int more) { return string.Join(", ", where.ToArray()) + (more > 0 ? ", and " + more + " more" : ""); }
    static string Kinds(bool taps, bool swipes) { return taps && swipes ? "taps and swipes" : taps ? "taps" : swipes ? "swipes" : ""; }
    static string Short(string s, bool full) { s = SettingsForm.Nm(s); return !full && s.Length > 20 ? s.Substring(0, 18) + "..." : s; }

    // Empty text means there is nothing to say, and then warn is false.
    public static string Evaluate(Config c, Func<string, object> read, out bool warn) { return Evaluate(c, read, false, out warn); }
    // full keeps the profile and zone names whole. fingers 1 to 4 looks only at gestures with that many; 0 at all.
    public static string Evaluate(Config c, Func<string, object> read, bool full, out bool warn, int fingers = 0) {
        bool taps3 = false, swipes3 = false, taps4 = false, swipes4 = false, unknown = false; int more = 0;
        List<string> where = new List<string>(); Clash[] off = new Clash[Rules.Length], both = new Clash[Rules.Length]; // both: overridden
        foreach (Profile p in c.Profiles) foreach (Zone z in p.Zones) {
            bool clash = false; string place = Short(p.Name, full) + " > " + Short(z.Name, full);
            for (int i = 0; i < Rules.Length; i++) {
                Rule r = Rules[i];
                List<string> used = z.Ids().FindAll(delegate(string id) { return (fingers == 0 || id[0] - '0' == fingers) && Covers(r, id); });
                if (used.Count == 0) continue;
                bool? on = On(r, read);
                bool own = r.Fingers == 3 || r.Fingers == 4; // these are set to "Nothing", and warn when unreadable
                if (own && on == null) unknown = true;
                else if (on != true) continue;
                else foreach (string id in used) {
                    bool over = z.Override.Contains(id);
                    if (own && !over) {
                        clash = true;
                        if (r.Fingers == 3) { if (r.Swipe) swipes3 = true; else taps3 = true; }
                        else { if (r.Swipe) swipes4 = true; else taps4 = true; }
                        continue;
                    }
                    Clash[] to = over ? both : off;
                    (to[i] ?? (to[i] = new Clash())).Add(id, place);
                }
            }
            if (!clash) continue;
            if (where.Count < 2) where.Add(place); else more++;
        }
        List<string> lines = new List<string>();
        string three = Kinds(taps3, swipes3), four = Kinds(taps4, swipes4);
        bool clashes = three.Length > 0 || four.Length > 0;
        if (clashes) {
            string what = four.Length == 0 ? "three-finger " + three : three.Length == 0 ? "four-finger " + four
                : three == four ? "three- and four-finger " + three : "three-finger " + three + ", and four-finger " + four;
            lines.Add("Turned off, because Windows uses " + what + ".");
            lines.Add("In: " + Places(where, more));
            lines.Add("To use them here, set " + what + " to \"Nothing\" in Windows." + (swipes3 || swipes4 ? " This affects all directions." : ""));
        }
        for (int i = 0; i < Rules.Length; i++) if (off[i] != null) {
            lines.Add("Turned off here: " + off[i].Named() + ". To use them, turn off \"" + Rules[i].Setting + "\" in Windows.");
            clashes = true;
        }
        for (int i = 0; i < Rules.Length; i++) if (both[i] != null) {
            lines.Add("In Windows, " + Stop(Rules[i]) + ". It clashes with " + both[i].Named());
            clashes = true;
        }
        if (unknown) lines.Add(Unknown);
        warn = clashes || unknown;
        return string.Join("\n", lines.ToArray());
    }
}

// The dark colours. In high contrast each is the system's colour and windows keep their own look.
static class Theme {
    static float dpi;
    // The one control height: 28 at 100%. The font carries the zoom.
    internal static int High(Control c) {
        if (dpi == 0) using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX;
        return (int)Math.Round(28 * (dpi / 96) * (c.Font.SizeInPoints / SettingsForm.UiFont.SizeInPoints));
    }
    static Color Pick(int rgb, Color system) { return SystemInformation.HighContrast ? system : Color.FromArgb(255, Color.FromArgb(rgb)); }
    public static Color Window { get { return Pick(0x17181A, SystemColors.Window); } }
    public static Color Side { get { return Pick(0x111214, SystemColors.Control); } }
    public static Color Panel { get { return Pick(0x1F2123, SystemColors.Control); } }
    public static Color Field { get { return Pick(0x2A2D30, SystemColors.Window); } }
    public static Color Border { get { return Pick(0x757C83, SystemColors.WindowFrame); } }
    public static Color Text { get { return Pick(0xECEDEE, SystemColors.WindowText); } }
    public static Color Secondary { get { return Pick(0xA9AFB5, SystemColors.WindowText); } }
    public static Color Greyed { get { return Pick(0x8F959C, SystemColors.GrayText); } }
    public static Color Accent { get { return Pick(0xFF9F45, SystemColors.Highlight); } }
    public static Color OnAccent { get { return Pick(0x17181A, SystemColors.HighlightText); } }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);

    // Containers keep the colour they have or inherit, so a side bar or a panel can have its own.
    public static void Apply(Control root) {
        if (root is Form) { root.BackColor = Window; root.ForeColor = Text; }
        Button b = root as Button; LinkLabel link = root as LinkLabel;
        if (b != null && !SystemInformation.HighContrast) {
            bool main = b.Tag as string == "accent";
            b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = main ? Accent : Border;
            b.BackColor = main ? Accent : Field; b.ForeColor = main ? OnAccent : Text;
            b.Paint -= Disabled; b.Paint += Disabled; // once, however often the colours are set
        } else if (b != null) { b.FlatStyle = FlatStyle.Standard; b.BackColor = b.ForeColor = Color.Empty; b.UseVisualStyleBackColor = true; } // high contrast switched on while open
        else if (link != null) { link.LinkColor = link.ActiveLinkColor = link.VisitedLinkColor = Accent; }
        else if (root is TextBoxBase || root is UpDownBase || root is ListBox || root is ComboBox) {
            root.BackColor = Field; root.ForeColor = Text;
            TextBox box = root as TextBox; UpDownBase number = root as UpDownBase;
            if (box != null && !(box.Parent is Frame) && !SystemInformation.HighContrast) box.BorderStyle = BorderStyle.FixedSingle;
            if (number != null) { if (!(number.Parent is Frame) && !SystemInformation.HighContrast) number.BorderStyle = BorderStyle.FixedSingle; return; } // its parts follow it
        }
        foreach (Control c in root.Controls) Apply(c);
    }
    // A flat button's own disabled text cannot be read on a dark fill, and the accent one looks ready to press.
    static void Disabled(object sender, PaintEventArgs e) {
        Button b = (Button)sender; if (b.Enabled || SystemInformation.HighContrast) return;
        Rectangle r = new Rectangle(0, 0, b.Width - 1, b.Height - 1);
        using (SolidBrush fill = new SolidBrush(Field)) e.Graphics.FillRectangle(fill, b.ClientRectangle);
        using (Pen edge = new Pen(Border)) e.Graphics.DrawRectangle(edge, r);
        TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle, Greyed, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
    // In high contrast both put the system's own look back, as it can be switched on while a window is open.
    public static void DarkTitle(Form f) { WhenMade(f, Title); }
    static void Title(object sender, EventArgs e) {
        IntPtr h = ((Control)sender).Handle;
        try { int on = SystemInformation.HighContrast ? 0 : 1; if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4); }
        catch (Exception) { } // the title bar stays as it is
    }
    // Scroll bars keep Windows' own light look on purpose: its dark one cannot be told from these backgrounds.
    // A line along the top of the bar under a scrolling area, to show where that ends.
    public static void EdgeAbove(Control bar) {
        bar.Paint += delegate(object s, PaintEventArgs e) { using (Pen p = new Pen(Border)) e.Graphics.DrawLine(p, 0, 0, bar.Width, 0); };
        bar.SizeChanged += delegate { bar.Invalidate(); };
    }
    // And a frame round a scrolling area, in its parent's margin.
    public static void EdgeAround(Control area) {
        Control parent = area.Parent; EventHandler moved = delegate { parent.Invalidate(); };
        parent.Paint += delegate(object s, PaintEventArgs e) { using (Pen p = new Pen(Border)) e.Graphics.DrawRectangle(p, area.Left - 1, area.Top - 1, area.Width + 1, area.Height + 1); };
        area.SizeChanged += moved; area.LocationChanged += moved;
    }
    // Now if there is a window already, and again for every new one. Subscribed once, however often the colours are set.
    static void WhenMade(Control c, EventHandler act) {
        c.HandleCreated -= act; c.HandleCreated += act;
        if (c.IsHandleCreated) act(c, EventArgs.Empty);
    }
    public static void Menu(ContextMenuStrip m) { if (!SystemInformation.HighContrast) m.Renderer = new DarkMenu(); }

    class DarkMenu : ToolStripProfessionalRenderer {
        public DarkMenu() : base(new MenuColors()) { RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Greyed; base.OnRenderItemText(e); }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = e.Item.Enabled ? Theme.Text : Theme.Greyed; base.OnRenderArrow(e); }
    }
    class MenuColors : ProfessionalColorTable {
        public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Accent; } }
        public override Color MenuItemSelected { get { return Theme.Field; } }
        public override Color MenuItemSelectedGradientBegin { get { return Theme.Field; } }
        public override Color MenuItemSelectedGradientEnd { get { return Theme.Field; } }
        public override Color MenuItemPressedGradientBegin { get { return Theme.Field; } }
        public override Color MenuItemPressedGradientEnd { get { return Theme.Field; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
        public override Color SeparatorLight { get { return Theme.Panel; } }
        public override Color CheckBackground { get { return Theme.Field; } }
        public override Color CheckSelectedBackground { get { return Theme.Field; } }
        public override Color CheckPressedBackground { get { return Theme.Field; } }
    }
}

// A dark drop-down list. With ConfirmOnly, nothing changes the choice but a pick in the open list, told by Chosen.
class DarkCombo : ComboBox {
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

    public bool ConfirmOnly { get; set; }
    public event EventHandler Chosen;
    int before; bool confirmed;

    // later: setting ItemHeight makes the window at once, which is slow when there are many (the gesture rows, most of them
    // on hidden tabs). Such a box is measured when its window is made; until then Tall says how high it will be.
    readonly bool later;
    public DarkCombo(bool later = false) {
        this.later = later;
        DropDownStyle = ComboBoxStyle.DropDownList; DrawMode = DrawMode.OwnerDrawFixed; FlatStyle = FlatStyle.Flat;
        IntegralHeight = false; // or the first DropDownHeight turns it off itself and makes the window again
        BackColor = Theme.Field; ForeColor = Theme.Text;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); // DrawToBitmap shows it too
        if (!later) Measure();
    }
    int Entry { get { return Math.Max(Font.Height + 2, Theme.High(this) - 6); } }
    internal int Tall { get { return IsHandleCreated || !later ? Height : Entry + 6; } }
    // As tall as its entries. A long list scrolls after 16 of them instead of running down the screen.
    void Measure() { ItemHeight = Entry; /* the closed box is this and its edges */ DropDownHeight = ItemHeight * Math.Max(1, Math.Min(16, Items.Count)) + 2; }
    protected override void OnDropDown(EventArgs e) { Measure(); base.OnDropDown(e); }
    string shows; // the closed box's text, when it is not just the chosen entry's
    internal string Shows { get { return shows; } set { if (shows == value) return; shows = value; Invalidate(); } }
    // What a confirmed pick does.
    internal void Confirm(int index) { SelectedIndex = index; Picked(); }
    void Picked() { if (Chosen != null) Chosen(this, EventArgs.Empty); }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (later) Measure(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (!later || IsHandleCreated) Measure(); }
    protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override bool IsInputKey(Keys key) { return (ConfirmOnly && key == Keys.Enter) || base.IsInputKey(key); } // Enter opens, not the dialog's OK

    protected override void WndProc(ref Message m) {
        // The message is looked at first: asking DroppedDown sends a message of its own, which comes back here.
        if (ConfirmOnly && (m.Msg == 0x100 || m.Msg == 0x102 || m.Msg == 0x20A) && !DroppedDown) {
            if (m.Msg == 0x100) { // WM_KEYDOWN
                Keys key = (Keys)(int)(long)m.WParam;
                if (key == Keys.Enter || key == Keys.Space) { DroppedDown = true; return; }
                if (key >= Keys.PageUp && key <= Keys.Down) return; // PageUp, PageDown, End, Home and the arrows
            }
            if (m.Msg == 0x102) return; // WM_CHAR
            if (m.Msg == 0x20A) { // the wheel scrolls what is behind
                try { if (Parent != null) SendMessage(Parent.Handle, m.Msg, m.WParam, m.LParam); } catch (Exception) { } // nothing scrolls then
                return;
            }
        }
        int note = m.Msg == 0x2111 ? (int)((long)m.WParam >> 16) & 0xFFFF : 0; // the list's notifications, sent back to us
        if (note == 7) { before = SelectedIndex; confirmed = false; } // CBN_DROPDOWN
        if (note == 9) confirmed = true; // CBN_SELENDOK
        base.WndProc(ref m);
        if (note == 8 && IsHandleCreated) BeginInvoke((MethodInvoker)Closed); // CBN_CLOSEUP; the rest of the news may still be coming
    }
    void Closed() {
        if (confirmed) { if (SelectedIndex >= 0) Picked(); }
        else if (ConfirmOnly && SelectedIndex != before && before < Items.Count) SelectedIndex = before;
        confirmed = false; Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e) {
        if ((e.State & DrawItemState.ComboBoxEdit) != 0) { Invalidate(); return; } // OnPaint draws the closed box
        bool on = (e.State & DrawItemState.Selected) != 0;
        using (SolidBrush fill = new SolidBrush(on ? Theme.Accent : Theme.Field)) e.Graphics.FillRectangle(fill, e.Bounds);
        if (e.Index >= 0) DrawEntry(e, on ? Theme.OnAccent : Theme.Text);
    }
    // The entry's content; the background is drawn already.
    protected virtual void DrawEntry(DrawItemEventArgs e, Color fore) { Write(e.Graphics, GetItemText(Items[e.Index]), new Rectangle(e.Bounds.X + 3, e.Bounds.Y, e.Bounds.Width - 3, e.Bounds.Height), fore); }
    protected void Write(Graphics g, string text, Rectangle r, Color fore) {
        TextRenderer.DrawText(g, text, Font, r, fore, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
    protected override void OnPaint(PaintEventArgs e) {
        Graphics g = e.Graphics; Color fore = Enabled ? Theme.Text : Theme.Greyed;
        g.Clear(Theme.Field);
        int arrow = SystemInformation.VerticalScrollBarWidth, x = Width - arrow / 2 - 3, y = Height / 2, s = Math.Max(3, arrow / 5);
        Write(g, shows ?? (SelectedIndex >= 0 ? GetItemText(SelectedItem) : ""), new Rectangle(4, 0, Math.Max(0, Width - arrow - 8), Height), fore);
        using (Pen p = new Pen(fore, Math.Max(1f, arrow / 11f))) g.DrawLines(p, new Point[] { new Point(x - s, y - s / 2), new Point(x, y + s / 2), new Point(x + s, y - s / 2) });
        int ring = Focused ? 2 : 1;
        ControlPaint.DrawBorder(g, ClientRectangle, Focused ? Theme.Accent : Theme.Border, ring, ButtonBorderStyle.Solid, Focused ? Theme.Accent : Theme.Border, ring, ButtonBorderStyle.Solid,
            Focused ? Theme.Accent : Theme.Border, ring, ButtonBorderStyle.Solid, Focused ? Theme.Accent : Theme.Border, ring, ButtonBorderStyle.Solid);
    }
}

// A label that wraps to its width and asks for the height that needs. A word wider than the line (a path) breaks anywhere.
class WrapLabel : Label {
    const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
    public WrapLabel() { UseMnemonic = false; AutoSize = true; SetStyle(ControlStyles.ResizeRedraw, true); }
    public override Size GetPreferredSize(Size proposed) {
        int w = proposed.Width, max = MaximumSize.Width; if (w <= 1) w = max > 0 ? max : Width; // 0 or 1: not told
        if (max > 0 && w > max) w = max;
        bool free = w >= short.MaxValue; // unbounded: int.MaxValue and the like
        Size t = TextRenderer.MeasureText(Text, Font, new Size(!free && w > Padding.Horizontal ? w - Padding.Horizontal : int.MaxValue, int.MaxValue), Flags);
        bool fills = Dock == DockStyle.Top || Dock == DockStyle.Bottom || (Anchor & (AnchorStyles.Left | AnchorStyles.Right)) == (AnchorStyles.Left | AnchorStyles.Right);
        return new Size(fills && !free && w > 1 ? w : t.Width + Padding.Horizontal, t.Height + Padding.Vertical);
    }
    protected override void OnPaint(PaintEventArgs e) {
        Rectangle r = new Rectangle(Padding.Left, Padding.Top, Width - Padding.Horizontal, Height - Padding.Vertical);
        TextRenderer.DrawText(e.Graphics, Text, Font, r, Enabled ? ForeColor : SystemColors.GrayText, Flags);
    }
}

// A message box in the app's colours. Windows' own is shown if ours cannot be made.
static class Msg {
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) {
        try { using (MsgBox f = new MsgBox(owner as Form, text, caption, buttons)) return f.ShowDialog(owner); }
        catch (Exception) { return MessageBox.Show(owner, text, caption, buttons); }
    }
}

// The form behind Msg, with MessageBox's default, Esc and close box: OK alone closes as OK, Yes and No have no way out
// but an answer. Ctrl+C copies the caption and text. Text too tall for the screen scrolls.
class MsgBox : Form {
    readonly MessageBoxButtons buttons; readonly Form over;
    readonly Panel body = new Panel(), bar = new Panel(); readonly WrapLabel say = new WrapLabel(); readonly List<Button> row = new List<Button>();
    float k = 1; internal Rectangle Room; // the working area to stay in; --check sets it

    // own: buttons of the caller's own, in place of set's. The first is the default and what Esc and the close box answer.
    public MsgBox(Form owner, string text, string caption, MessageBoxButtons set, params Button[] own) {
        buttons = set; over = owner;
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96;
        SuspendLayout(); Font = SettingsForm.UiFont; AutoScaleMode = AutoScaleMode.None; Text = caption;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowIcon = false; ShowInTaskbar = owner == null; StartPosition = FormStartPosition.Manual;
        body.Name = "body"; bar.Name = "bar"; say.Name = "say"; say.AutoSize = false; say.Text = text;
        body.Controls.Add(say); Controls.Add(bar); Controls.Add(body);
        if (own.Length > 0) foreach (Button b in own) { row.Add(b); bar.Controls.Add(b); }
        else {
            if (set == MessageBoxButtons.YesNo || set == MessageBoxButtons.YesNoCancel) { Add("yes", "&Yes", DialogResult.Yes); Add("no", "&No", DialogResult.No); }
            else Add("ok", "OK", DialogResult.OK);
            if (set == MessageBoxButtons.OKCancel || set == MessageBoxButtons.YesNoCancel) Add("cancel", "Cancel", DialogResult.Cancel);
        }
        row[0].Tag = "accent"; AcceptButton = row[0];
        if (set != MessageBoxButtons.YesNo) CancelButton = row[own.Length > 0 ? 0 : row.Count - 1];
        Theme.Apply(this); bar.BackColor = Theme.Panel; Theme.DarkTitle(this);
        ResumeLayout(false); Lay();
    }
    internal static Button Answer(string name, string text, DialogResult result) {
        Button b = new Push(); b.Name = name; b.Text = text; b.DialogResult = result; return b;
    }
    void Add(string name, string text, DialogResult result) {
        Button b = Answer(name, text, result); row.Add(b); bar.Controls.Add(b);
    }
    bool Seen { get { return over != null && over.Visible && over.WindowState != FormWindowState.Minimized; } }
    Rectangle Area { get { return !Room.IsEmpty ? Room : (Seen ? Screen.FromControl(over) : Screen.FromPoint(Cursor.Position)).WorkingArea; } }
    int Px(int v) { return (int)Math.Round(v * k); }
    Size Measured(int width) { return say.GetPreferredSize(new Size(width, 0)); }
    void Lay() {
        Rectangle area = Area; Size frame = SizeFromClientSize(Size.Empty);
        int pad = Px(16), gap = Px(8), bh = Theme.High(this), barH = bh + 2 * Px(12);
        List<int> bw = row.ConvertAll(delegate(Button b) { return Math.Max(Px(88), TextRenderer.MeasureText(b.Text, Font).Width + Px(24)); });
        int most = area.Width - frame.Width - 2 * pad, buttonsW = (row.Count - 1) * gap; foreach (int w in bw) buttonsW += w;
        int wide = Math.Min(most, Math.Max(Math.Max(Measured(Math.Min(most, Px(420))).Width, buttonsW), Px(260) - 2 * pad));
        int tall = Measured(wide).Height, high = Math.Min(tall, area.Height - frame.Height - barH - 2 * pad), text = wide;
        if (tall > high) { text = wide - SystemInformation.VerticalScrollBarWidth; tall = Measured(text).Height; }
        body.AutoScroll = false; body.SetBounds(pad, pad, wide, high); say.SetBounds(0, 0, text, tall); body.AutoScroll = tall > high;
        ClientSize = new Size(wide + 2 * pad, high + 2 * pad + barH); bar.SetBounds(0, high + 2 * pad, ClientSize.Width, barH);
        int x = ClientSize.Width - pad - buttonsW;
        for (int i = 0; i < row.Count; i++) { row[i].SetBounds(x, Px(12), bw[i], bh); x += bw[i] + gap; }
    }
    // For --check: the box as it would be at z times this display's scale.
    internal void Zoom(float z) { k *= z; Font = new Font(SettingsForm.UiFont.FontFamily, SettingsForm.UiFont.Size * z); Lay(); }
    protected override CreateParams CreateParams {
        get { CreateParams p = base.CreateParams; if (buttons == MessageBoxButtons.YesNo) p.ClassStyle |= 0x200; return p; } // CS_NOCLOSE
    }
    protected override void OnLoad(EventArgs e) {
        base.OnLoad(e);
        Rectangle area = Area, on = Seen ? over.Bounds : area;
        Location = new Point(Math.Max(area.Left, Math.Min(on.Left + (on.Width - Width) / 2, area.Right - Width)), Math.Max(area.Top, Math.Min(on.Top + (on.Height - Height) / 2, area.Bottom - Height)));
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); row[0].Focus(); }
    protected override void OnFormClosing(FormClosingEventArgs e) {
        if (buttons == MessageBoxButtons.OK) DialogResult = DialogResult.OK;
        base.OnFormClosing(e);
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
        if (keyData != (Keys.Control | Keys.C) && keyData != (Keys.Control | Keys.Insert)) return base.ProcessCmdKey(ref msg, keyData);
        try { Clipboard.SetText(Text + "\r\n\r\n" + say.Text); } catch (Exception) { } // another program holds the clipboard
        return true;
    }
}

// The apps of a profile: the known ones on the left, the profile's own on the right. Nothing changes until OK is read.
class AppPicker : Form {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
    class Row {
        public string App, Title; // Title: of its open window, or null
        public override string ToString() { return Title == null ? App : App + "  (" + (Title.Length > 50 ? Title.Substring(0, 50) + "..." : Title) + ")"; }
    }
    readonly SortedDictionary<string, Row> known = new SortedDictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
    readonly List<string> chosen = new List<string>(); readonly string had, first; // the saved text, and its names as a list
    readonly Label knowncap, selectedcap; readonly TextBox filter = new TextBox(); readonly ListBox left = new ListBox(), right = new ListBox();
    readonly Button add = new Push(), remove = new Push(), browse = new Push(), ok = new Push(), cancel = new Push();
    float k = 1;

    public AppPicker(string apps, IEnumerable<KeyValuePair<string, string>> running, Config cfg) {
        had = apps;
        foreach (string a in apps.Split(';')) Take(a);
        first = string.Join("; ", chosen.ToArray());
        foreach (KeyValuePair<string, string> p in running) if (!string.Equals(Profile.Bare(p.Key), "CornerTap", StringComparison.OrdinalIgnoreCase)) Know(p.Key, p.Value);
        foreach (Profile p in cfg.Profiles) foreach (string a in p.Apps.Split(';')) Know(a, null);
        foreach (string a in chosen) Know(a, null);

        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96;
        SuspendLayout(); Font = SettingsForm.UiFont; AutoScaleMode = AutoScaleMode.None; Text = "Selected Applications";
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowIcon = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
        knowncap = SettingsForm.Caption("knowncaption", "Known apps"); selectedcap = SettingsForm.Caption("selectedcaption", "Selected");
        knowncap.AutoSize = selectedcap.AutoSize = false; knowncap.Anchor = selectedcap.Anchor = AnchorStyles.Top | AnchorStyles.Left; // Lay places them
        filter.Name = "filter"; filter.AccessibleName = "Filter known apps"; left.Name = "known"; left.AccessibleName = "Known apps"; right.Name = "selected"; right.AccessibleName = "Selected";
        foreach (ListBox l in new ListBox[] { left, right }) {
            l.SelectionMode = SelectionMode.MultiExtended; l.IntegralHeight = false; l.DrawMode = DrawMode.OwnerDrawFixed; l.DrawItem += Draw;
        }
        add.Name = "add"; add.Text = ">"; add.AccessibleName = "Add"; remove.Name = "remove"; remove.Text = "<"; remove.AccessibleName = "Remove";
        browse.Name = "browse"; browse.Text = "Browse..."; ok.Name = "ok"; ok.Text = "OK"; ok.Tag = "accent"; ok.DialogResult = DialogResult.OK;
        cancel.Name = "cancel"; cancel.Text = "Cancel"; cancel.DialogResult = DialogResult.Cancel; AcceptButton = ok; CancelButton = cancel;
        Controls.AddRange(new Control[] { knowncap, new Frame(filter), left, add, remove, selectedcap, right, browse, ok, cancel });
        filter.HandleCreated += delegate { SendMessage(filter.Handle, 0x1501, (IntPtr)1, "Filter"); }; // the hint in the empty box
        filter.TextChanged += delegate { Fill(); };
        add.Click += delegate { Add(); }; left.DoubleClick += delegate { Add(); };
        remove.Click += delegate { Remove(); }; right.DoubleClick += delegate { Remove(); };
        browse.Click += delegate {
            using (OpenFileDialog o = new OpenFileDialog()) { o.Filter = "Programs (*.exe)|*.exe"; if (o.ShowDialog(this) == DialogResult.OK) Browsed(o.FileName); }
        };
        Theme.Apply(this); Theme.DarkTitle(this);
        ResumeLayout(false); Lay(); Fill();
    }
    // Every program with an open window, by process name.
    public static List<KeyValuePair<string, string>> Running() {
        List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
        foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcesses()) {
            try { if (p.MainWindowTitle.Length > 0) r.Add(new KeyValuePair<string, string>(p.ProcessName, p.MainWindowTitle)); }
            catch (Exception) { } // gone, or not ours to look at
            p.Dispose();
        }
        return r;
    }
    // The saved text as it was unless the names changed, so OK alone is not an edit.
    public string Result { get { string now = string.Join("; ", chosen.ToArray()); return now == first ? had : now; } }
    public string First { get { return chosen.Count > 0 ? Profile.Bare(chosen[0]) : null; } }
    int Find(string app) {
        for (int i = 0; i < chosen.Count; i++) if (string.Equals(Profile.Bare(chosen[i]), Profile.Bare(app), StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
    void Take(string app) { if (Profile.Bare(app).Length > 0 && Find(app) < 0) chosen.Add(app.Trim()); }
    void Know(string app, string title) {
        string key = Profile.Bare(app); if (key.Length == 0 || known.ContainsKey(key)) return;
        Row r = new Row(); r.App = key; r.Title = title; known[key] = r;
    }
    void Fill() {
        string find = filter.Text.Trim();
        left.BeginUpdate(); left.Items.Clear();
        foreach (Row r in known.Values)
            if (Find(r.App) < 0 && (r.App.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0 || (r.Title != null && r.Title.IndexOf(find, StringComparison.OrdinalIgnoreCase) >= 0))) left.Items.Add(r);
        left.EndUpdate();
        right.BeginUpdate(); right.Items.Clear();
        foreach (string a in chosen) right.Items.Add(known[Profile.Bare(a)]);
        right.EndUpdate();
    }
    void Add() {
        if (left.SelectedItems.Count == 0) return;
        foreach (Row r in left.SelectedItems) Take(r.App);
        Fill();
    }
    void Remove() {
        if (right.SelectedIndices.Count == 0) return;
        for (int i = right.SelectedIndices.Count - 1; i >= 0; i--) chosen.RemoveAt(right.SelectedIndices[i]);
        Fill();
    }
    // A program picked in the file dialog. Only its name is matched.
    internal void Browsed(string path) {
        string app = Path.GetFileNameWithoutExtension(path);
        Take(app); Know(app, null); Fill();
        int i = Find(app); if (i >= 0) { right.ClearSelected(); right.SetSelected(i, true); }
    }
    // Enter on a list or in the filter moves rows and never presses OK; Delete removes on the right.
    internal bool Key(Keys key) {
        Control at = ActiveControl;
        if (key == Keys.Delete && at == right) { Remove(); return true; }
        if (key != Keys.Enter || (at != left && at != right && at != filter)) return false;
        if (at == right) Remove();
        else {
            if (at == filter && left.SelectedItems.Count == 0 && left.Items.Count == 1) left.SetSelected(0, true);
            Add();
        }
        return true;
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) { return Key(keyData) || base.ProcessCmdKey(ref msg, keyData); }
    static void Draw(object sender, DrawItemEventArgs e) {
        e.DrawBackground(); if (e.Index < 0) return;
        TextRenderer.DrawText(e.Graphics, ((ListBox)sender).Items[e.Index].ToString(), e.Font, e.Bounds, e.ForeColor,
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
    int Px(int v) { return (int)Math.Round(v * k); }
    void Lay() {
        int pad = Px(12), gap = Px(8), wide = Px(270), mid = Px(40), bw = Px(88), bh = Theme.High(this), cap = Font.Height + Px(4);
        foreach (Button b in new Button[] { browse, ok, cancel }) bw = Math.Max(bw, TextRenderer.MeasureText(b.Text, Font).Width + Px(24));
        int top = pad + cap, x = pad + wide + gap + mid + gap;
        knowncap.SetBounds(pad, pad, wide, cap); selectedcap.SetBounds(x, pad, wide, cap);
        filter.Parent.SetBounds(pad, top, wide, Theme.High(this));
        left.ItemHeight = right.ItemHeight = Theme.High(this);
        int under = top + filter.Parent.Height + gap, bottom = under + Px(260);
        left.SetBounds(pad, under, wide, bottom - under); right.SetBounds(x, top, wide, bottom - top);
        add.SetBounds(pad + wide + gap, (under + bottom - gap) / 2 - bh, mid, bh); remove.SetBounds(add.Left, add.Bottom + gap, mid, bh);
        ClientSize = new Size(x + wide + pad, bottom + pad + bh + pad);
        browse.SetBounds(pad, bottom + pad, bw, bh);
        cancel.SetBounds(ClientSize.Width - pad - bw, bottom + pad, bw, bh); ok.SetBounds(cancel.Left - gap - bw, bottom + pad, bw, bh);
    }
    // For --check: the dialog as it would be at z times this display's scale.
    internal void Zoom(float z) { k *= z; Font = new Font(SettingsForm.UiFont.FontFamily, SettingsForm.UiFont.Size * z); Lay(); }
}

// A small list of choices that never takes focus, so the text cursor stays put. It closes on a pick,
// Esc or a front window change; the owner closes it for a click outside, which only its mouse hook sees.
class ActionPopup : Form {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    public readonly IntPtr Under; // the window that was in front at opening
    Deed menu; Action<Deed> picked;
    System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer();
    Panel scroll = new Panel(); TableLayoutPanel list = new TableLayoutPanel();

    public ActionPopup(Deed popup, IntPtr under, Action<Deed> pick) {
        menu = popup; Under = under; picked = pick;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        Text = "CornerTap"; Font = SystemFonts.MessageBoxFont; BackColor = Theme.Border;
        float k; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
        list.AutoSize = true; list.AutoSizeMode = AutoSizeMode.GrowAndShrink; list.ColumnCount = 1;
        list.Margin = Padding.Empty; list.BackColor = Theme.Panel;
        for (int i = 0; i < menu.Kids.Count; i++) {
            int n = i; WrapLabel c = new WrapLabel(); // a label can't take the focus, a button would try to
            c.Text = menu.Kids[i].Name.Length > 0 ? menu.Kids[i].Name : Deed.Cut(menu.Kids[i].Label(), 120);
            c.Margin = Padding.Empty; c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            c.MaximumSize = new Size((int)(240 * k), 0); c.Padding = new Padding((int)(14 * k), (int)(11 * k), (int)(14 * k), (int)(11 * k));
            c.ForeColor = Theme.Text; c.BackColor = Theme.Panel;
            c.MouseEnter += delegate { c.BackColor = Theme.Accent; c.ForeColor = Theme.OnAccent; };
            c.MouseLeave += delegate { c.BackColor = Theme.Panel; c.ForeColor = Theme.Text; };
            c.MouseClick += delegate(object o, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Choose(n); };
            list.Controls.Add(c, 0, i);
        }
        scroll.Location = new Point(1, 1); scroll.Margin = Padding.Empty; scroll.AutoScroll = true; scroll.BackColor = Theme.Panel;
        scroll.Controls.Add(list); Controls.Add(scroll);
        watch.Interval = 30; watch.Tick += delegate { if (Front.Window != Under) Close(); };
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams {
        get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8; return p; } // NOACTIVATE, TOOLWINDOW, TOPMOST
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE: MA_NOACTIVATE
        if (m.Msg == 0x312) { Close(); return; } // WM_HOTKEY: Esc
        base.WndProc(ref m);
    }
    // Closes first, so the choice runs with the popup gone.
    public void Choose(int i) { Close(); picked(menu.Kids[i]); }
    // Just beside this point, all of it inside the area.
    public static Point Beside(Point at, Size size, Rectangle area) {
        return new Point(Math.Max(area.Left, Math.Min(at.X + 8, area.Right - size.Width)), Math.Max(area.Top, Math.Min(at.Y + 8, area.Bottom - size.Height)));
    }
    // Sizes and places it on a screen with this working area. A list too tall for it scrolls.
    public void Fit(Point at, Rectangle area) {
        Size s = list.GetPreferredSize(Size.Empty);
        int h = Math.Min(s.Height, area.Height - 2);
        int w = Math.Min(s.Width + (s.Height > h ? SystemInformation.VerticalScrollBarWidth : 0), area.Width - 2);
        scroll.Size = new Size(w, h); list.Size = s; list.PerformLayout();
        ClientSize = new Size(w + 2, h + 2); Location = Beside(at, Size, area);
    }
    public void ShowAt(Point at) {
        Fit(at, Screen.FromPoint(at).WorkingArea);
        Show(); RegisterHotKey(Handle, 1, 0x4000, 0x1B); watch.Start(); // Esc is taken only while it is open
    }
    public bool Outside(Point p) { return !Bounds.Contains(p); }
    protected override void OnFormClosed(FormClosedEventArgs e) {
        watch.Dispose(); UnregisterHotKey(Handle, 1); base.OnFormClosed(e);
    }
}

// Layout faults under a control, one line each: cut-off text, sticking out of the parent, siblings overlapping.
static class Clipped {
    // The control's own flag: Visible is false for everything on a form that was never shown.
    static readonly System.Reflection.MethodInfo State = typeof(Control).GetMethod("GetState", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    internal static bool Shown(Control c) { return (bool)State.Invoke(c, new object[] { 2 }); } // 2 = STATE_VISIBLE
    public static List<string> Find(Control root) { List<string> r = new List<string>(); Walk(root, r); return r; }
    static void Walk(Control p, List<string> r) {
        ScrollableControl sc = p as ScrollableControl; bool scrolls = sc != null && sc.AutoScroll;
        List<Control> seen = new List<Control>();
        foreach (Control c in p.Controls) {
            if (!Shown(c) || c is ScrollBar) continue;
            string cut = Cut(c); if (cut != null) r.Add(Who(c) + ": cut text (" + cut + ")");
            if (!scrolls && !new Rectangle(Point.Empty, p.ClientSize).Contains(c.Bounds)) r.Add(Who(c) + ": outside parent (" + c.Bounds + " in " + p.ClientSize + ")");
            foreach (Control o in seen) if (o.Bounds.IntersectsWith(c.Bounds)) r.Add(Who(c) + ": overlaps " + Who(o));
            seen.Add(c);
            if (!(c is UpDownBase || c is DataGridView || c is ComboBox || c is TextBoxBase)) Walk(c, r); // their children are their own business
        }
    }
    static string Who(Control c) { return c.Name.Length > 0 ? c.Name : c.GetType().Name + " \"" + c.Text + "\""; }
    // The preferred size at the control's width. MaximumSize would cap the answer, so it is lifted while asking.
    static Size Unclamped(Control c) {
        Size max = c.MaximumSize, at = new Size(Math.Max(2, c.Width), 0);
        if (max.IsEmpty) return c.GetPreferredSize(at);
        Control p = c.Parent; Rectangle was = c.Bounds; p.SuspendLayout(); c.MaximumSize = Size.Empty;
        Size need = c.GetPreferredSize(at);
        c.MaximumSize = max; c.Bounds = was; p.ResumeLayout(false);
        return need;
    }
    // "needs WxH, has WxH" when the text does not fit, else null.
    static string Cut(Control c) {
        Label l = c as Label; ButtonBase b = c as ButtonBase; ComboBox list = c as ComboBox; TextBox box = c as TextBox;
        SideList side = c as SideList; Frame frame = c as Frame;
        if (frame != null) { // the box lies within the border
            Rectangle inner = frame.Inner.Bounds;
            return inner.X < 1 || inner.Y < 1 || inner.Right > frame.Width - 1 || inner.Bottom > frame.Height - 1 ? "needs the box at " + inner + " inside " + frame.Size : null;
        }
        if (side != null) { // drawn by hand: a row holds one line; names end in dots, with a tooltip
            for (int i = 0; i < side.Items.Count; i++) {
                Rectangle row = side.GetItemRectangle(i);
                if (side.Font.Height > row.Height) return "row " + i + " needs height " + side.Font.Height + ", has " + row.Height;
            }
            return null;
        }
        bool dots = (l != null && l.AutoEllipsis) || (b != null && b.AutoEllipsis) || list != null;
        if (dots && c.Tag as string == "ellipsis") return null;
        Size need = Size.Empty, has = c.Size;
        if (l != null || c is CheckBox) { if (c.Text.Length > 0) need = Unclamped(c); }
        else if (c is Button) { // the text and the button's own border; its preferred size is roomier than it needs
            has = new Size(c.Width - 8, c.Height - 6);
            if (c.Text.Length > 0) need = TextRenderer.MeasureText(c.Text, c.Font, new Size(Math.Max(1, has.Width), int.MaxValue), TextFormatFlags.WordBreak);
        } else if (list != null && list.DropDownStyle == ComboBoxStyle.DropDownList) {
            foreach (object item in list.Items) need.Width = Math.Max(need.Width, TextRenderer.MeasureText(list.GetItemText(item), c.Font).Width);
            if (need.Width > 0) need.Width += SystemInformation.VerticalScrollBarWidth; // the arrow button
        } else if (box != null && box.ReadOnly) {
            has = box.ClientSize;
            if (!box.Multiline) need.Width = TextRenderer.MeasureText(box.Text, box.Font).Width;
            else need.Height = TextRenderer.MeasureText(box.Text, box.Font, new Size(Math.Max(1, has.Width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height;
        }
        return need.Width > has.Width || need.Height > has.Height ? "needs " + need.Width + "x" + need.Height + ", has " + has.Width + "x" + has.Height : null;
    }
}

// A list whose rows can be dragged to a new place. A drag does not change the selection: only Moved changes anything.
class SideList : ListBox {
    internal Action<int, int> Moved; // from, to: the row's index once it has moved
    internal Action<int> Clicked; // the left button let go on the row it went down on, without a drag
    internal Action Scrolled; // the rows are about to move under anything placed over them
    internal Action<Point> Menu; // a right click or the menu key, on the row then selected
    internal int DropAt = -1; // the gap the dragged row would go into, 0..Count; -1: none
    int from = -1; Point start, pointer;
    System.Windows.Forms.Timer scroll = new System.Windows.Forms.Timer();
    public SideList() { scroll.Interval = 80; scroll.Tick += delegate { Scroll(); }; }
    protected override void Dispose(bool disposing) { if (disposing) scroll.Dispose(); base.Dispose(disposing); }
    static Point At(IntPtr l) { long at = (long)l; return new Point((short)(at & 0xFFFF), (short)((at >> 16) & 0xFFFF)); }
    int RowAt(Point at) { int row = IndexFromPoint(at); return row >= 0 && row < Items.Count && GetItemRectangle(row).Contains(at) ? row : -1; }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x200 && ((long)m.WParam & 1) != 0) { Drag(At(m.LParam)); return; } // a move with the left button down
        if (m.Msg == 0x201 || m.Msg == 0x203) { // the left button going down
            Point at = At(m.LParam); Stop(); int row = RowAt(at);
            base.WndProc(ref m); from = row; start = at; return;
        }
        if (m.Msg == 0x202) { // and up. Stopped first, as letting go of the mouse would cancel
            int was = from, gap = DropAt; Stop();
            base.WndProc(ref m);
            int to = gap > was ? gap - 1 : gap;
            if (was >= 0 && gap >= 0 && to != was && Moved != null) Moved(was, to);
            else if (was >= 0 && gap < 0 && was == RowAt(At(m.LParam)) && Clicked != null) Clicked(was);
            return;
        }
        if ((m.Msg == 0x115 || m.Msg == 0x20A) && Scrolled != null) Scrolled();
        if (m.Msg == 0x215 && m.LParam != Handle) Stop(); // the mouse was taken away
        if (m.Msg == 0x7B && Menu != null) { // the context menu
            int row = SelectedIndex; Point at;
            if ((int)(long)m.LParam == -1) { // from the keyboard
                if (row < 0) return;
                Rectangle r = GetItemRectangle(row); at = new Point(r.X + r.Height, r.Bottom);
            } else { at = PointToClient(At(m.LParam)); row = RowAt(at); }
            if (row < 0) return;
            Stop(); Focus(); SelectedIndex = row; Menu(at); return;
        }
        base.WndProc(ref m);
    }
    void Drag(Point at) {
        if (from < 0) return;
        pointer = at;
        if (DropAt < 0) {
            Size least = SystemInformation.DragSize;
            if (Math.Abs(at.X - start.X) <= least.Width / 2 && Math.Abs(at.Y - start.Y) <= least.Height / 2) return;
            Capture = true; scroll.Start();
        }
        Aim();
    }
    // The gap nearest the pointer, among the rows in view.
    void Aim() {
        int y = Math.Max(0, Math.Min(ClientSize.Height, pointer.Y)), gap = TopIndex;
        while (gap < Items.Count) { Rectangle r = GetItemRectangle(gap); if (y < r.Top + r.Height / 2) break; gap++; }
        if (gap != DropAt) { DropAt = gap; Invalidate(); }
    }
    // While the pointer is near or past an end, the rows come to it.
    void Scroll() {
        if (DropAt < 0 || Items.Count == 0) return;
        int near = GetItemHeight(0), top = TopIndex;
        if (pointer.Y < near && top > 0) TopIndex = top - 1;
        else if (pointer.Y > ClientSize.Height - near && GetItemRectangle(Items.Count - 1).Bottom > ClientSize.Height) TopIndex = top + 1;
        Aim();
    }
    void Stop() {
        scroll.Stop(); from = -1;
        if (DropAt >= 0) { DropAt = -1; Invalidate(); }
    }
    // For the owner's draw handler, after the row: the line where the dragged row would land.
    internal void DrawDrop(DrawItemEventArgs e, int thick) {
        int y;
        if (DropAt == e.Index) y = e.Bounds.Top;
        else if (DropAt == Items.Count && e.Index == Items.Count - 1) y = e.Bounds.Bottom - thick;
        else return;
        using (SolidBrush line = new SolidBrush(SystemInformation.HighContrast ? SystemColors.Highlight : Theme.Accent)) e.Graphics.FillRectangle(line, e.Bounds.X, y, e.Bounds.Width, thick);
    }
    // Esc ends a drag and goes no further. Alt+Up and Alt+Down move the row, and the list does not see them.
    protected override bool ProcessCmdKey(ref Message m, Keys data) {
        if (data == Keys.Escape && DropAt >= 0) { Stop(); return true; }
        if (data == (Keys.Alt | Keys.Up) || data == (Keys.Alt | Keys.Down)) {
            int row = SelectedIndex, to = row + (data == (Keys.Alt | Keys.Up) ? -1 : 1);
            if (row >= 0 && to >= 0 && to < Items.Count && Moved != null) Moved(row, to);
            return true;
        }
        return base.ProcessCmdKey(ref m, data);
    }
    // For --check: the message as the mouse would bring it, and a key.
    internal void Mouse(int msg, Point at) { Message m = Message.Create(Handle, msg, (IntPtr)(msg == 0x202 ? 0 : 1), (IntPtr)((at.Y << 16) | (at.X & 0xFFFF))); WndProc(ref m); }
    internal bool Key(Keys data) { Message m = Message.Create(Handle, 0x100, IntPtr.Zero, IntPtr.Zero); return ProcessCmdKey(ref m, data); }
}

// The gesture rows lay themselves out. Tables inside tables take seconds to lay out this many controls.
// Its children one under the other, or side by side in equal shares. As high as they need.
class Stack : Panel {
    public bool Across;
    public Stack(string name) { Name = name; Margin = Padding.Empty; Anchor = AnchorStyles.Left | AnchorStyles.Right; }
    int Arrange(int width, bool place) {
        int y = 0, i = 0, high = 0;
        foreach (Control c in Controls) {
            if (!Clipped.Shown(c)) continue;
            int x = Across ? width * i / Controls.Count : 0, w = Math.Max(0, (Across ? width * (i + 1) / Controls.Count - x : width) - c.Margin.Horizontal); i++;
            Size want = c.GetPreferredSize(new Size(Math.Max(1, w), 0));
            if (place) c.SetBounds(x + c.Margin.Left, y + c.Margin.Top, (c.Anchor & AnchorStyles.Right) != 0 ? w : Math.Min(w, want.Width), want.Height);
            if (Across) high = Math.Max(high, want.Height + c.Margin.Vertical); else y += want.Height + c.Margin.Vertical;
        }
        return Across ? high : y;
    }
    public override Size GetPreferredSize(Size proposed) {
        int w = proposed.Width <= 1 || proposed.Width >= short.MaxValue ? Width : proposed.Width;
        return new Size(w, Arrange(w, false));
    }
    protected override void OnLayout(LayoutEventArgs e) { int h = Arrange(ClientSize.Width, true); if (Height != h) Height = h; }
}

// What the last touch would run in one profile: who, the gesture's symbol and its name, on two lines where one is too
// narrow. Without a gesture, just the words.
class ActionLine : Control {
    const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;
    readonly string who, id, what;
    public ActionLine(string who, string id = null, string what = "") {
        this.who = who; this.id = id; this.what = what;
        SetStyle(ControlStyles.ResizeRedraw, true); TabStop = false;
        Margin = new Padding(3, 2, 3, 2); Anchor = AnchorStyles.Left | AnchorStyles.Right;
        AccessibleRole = AccessibleRole.StaticText; AccessibleName = id == null ? who : who + " " + what;
    }
    Size Measure(string text, int width) { return TextRenderer.MeasureText(text, Font, new Size(Math.Max(1, width), int.MaxValue), Flags); }
    // Where the three parts go in this width, and the height they take.
    int Arrange(int width, out Rectangle first, out Rectangle mark, out Rectangle second) {
        mark = second = Rectangle.Empty;
        if (id == null) { first = new Rectangle(0, 0, width, Measure(who, width).Height); return first.Height; }
        int h = Font.Height, w = h * 2, tall = h * 3 / 2, gap = h / 3;
        Size a = Measure(who, int.MaxValue), b = Measure(what, int.MaxValue);
        if (a.Width + w + b.Width + 2 * gap <= width) {
            int high = Math.Max(tall, a.Height);
            first = new Rectangle(0, (high - a.Height) / 2, a.Width, a.Height);
            mark = new Rectangle(a.Width + gap, (high - tall) / 2, w, tall);
            second = new Rectangle(mark.Right + gap, (high - b.Height) / 2, b.Width, b.Height);
            return high;
        }
        a = Measure(who, width); b = Measure(what, width - w - gap); int line = Math.Max(tall, b.Height);
        first = new Rectangle(0, 0, width, a.Height);
        mark = new Rectangle(0, a.Height + (line - tall) / 2, w, tall);
        second = new Rectangle(w + gap, a.Height + (line - b.Height) / 2, Math.Max(1, width - w - gap), b.Height);
        return a.Height + line;
    }
    public override Size GetPreferredSize(Size proposed) {
        int w = proposed.Width <= 1 || proposed.Width >= short.MaxValue ? Width : proposed.Width;
        Rectangle a, m, b; return new Size(w, Arrange(w, out a, out m, out b));
    }
    protected override void OnPaint(PaintEventArgs e) {
        Rectangle a, m, b; Arrange(Width, out a, out m, out b);
        TextRenderer.DrawText(e.Graphics, who, Font, a, ForeColor, Flags);
        if (id == null) return;
        PadView.DrawMark(e.Graphics, m, id, Theme.Accent);
        TextRenderer.DrawText(e.Graphics, what, Font, b, ForeColor, Flags);
    }
}

// One gesture's line in the settings window: diagram, name, drop-down and Edit, and under them why it is restricted.
// Made once, and stays in its column.
class GestureRow : Panel {
    public string Id;
    public LinkLabel Link = new LinkLabel(), Over = new LinkLabel(), Undo = new LinkLabel(); // on a line under the row when Windows has the gesture
    public string State; // what the row was last drawn for; null: draw it again
    public string Reason; // why a set gesture is warned about, else null
    public Panel Mark = new Panel(), Warn = new Panel(); public WrapLabel Title, Why;
    public DarkCombo Choice = new DarkCombo(true); public Button Edit = new Push(); public Color Ink;
    public Label Fixed = new Label(); // in the drop-down's place when Windows has the gesture: what Windows does
    public int MarkRoom = 40, EditRoom = 50; // the first and last column
    int Arrange(int width, bool place) {
        int rest = Math.Max(0, width - MarkRoom - EditRoom), named = rest * 45 / 100, inner = Math.Max(1, named - Title.Margin.Horizontal);
        Size title = new Size(inner, Title.GetPreferredSize(new Size(inner, 0)).Height), edit = Edit.GetPreferredSize(Size.Empty);
        int chosen = Choice.Tall;
        int high = Math.Max(Math.Max(Mark.Height + Mark.Margin.Vertical, title.Height + Title.Margin.Vertical), Math.Max(chosen + Choice.Margin.Vertical, edit.Height + Edit.Margin.Vertical));
        if (place) {
            Mark.Location = new Point(0, (high - Mark.Height) / 2);
            Title.SetBounds(MarkRoom + Title.Margin.Left, (high - title.Height) / 2, title.Width, title.Height);
            Choice.SetBounds(MarkRoom + named + Choice.Margin.Left, (high - chosen) / 2, Math.Max(0, rest - named - Choice.Margin.Horizontal), chosen);
            Fixed.SetBounds(Choice.Left, Choice.Top, Choice.Width, chosen);
            Edit.SetBounds(MarkRoom + rest + Edit.Margin.Left, (high - edit.Height) / 2, edit.Width, edit.Height);
        }
        bool said = Clipped.Shown(Why), undo = Clipped.Shown(Undo), linked = undo || Clipped.Shown(Link);
        if (!said && !linked) return high;
        int below = 0, left = MarkRoom + Why.Margin.Left;
        if (said) {
            int wide = Math.Max(1, width - MarkRoom - Why.Margin.Horizontal), why = Why.GetPreferredSize(new Size(wide, 0)).Height;
            if (place) Why.SetBounds(left, high, wide, why);
            below = why + Why.Margin.Vertical;
        }
        if (linked) {
            Size one = (undo ? Undo : Link).GetPreferredSize(Size.Empty), two = Over.GetPreferredSize(Size.Empty);
            if (place && undo) Undo.SetBounds(left, high + below, one.Width, one.Height);
            else if (place) { Link.SetBounds(left, high + below, one.Width, one.Height); Over.SetBounds(left + one.Width + Why.Margin.Horizontal * 2, high + below, two.Width, two.Height); }
            below += one.Height + Why.Margin.Vertical;
        }
        if (place) Warn.Location = new Point(Math.Max(0, MarkRoom - Warn.Width - Mark.Margin.Right), high);
        return high + Math.Max(below, Clipped.Shown(Warn) ? Warn.Height + Why.Margin.Vertical : 0);
    }
    public override Size GetPreferredSize(Size proposed) {
        int w = proposed.Width <= 1 || proposed.Width >= short.MaxValue ? Width : proposed.Width;
        return new Size(w, Arrange(w, false));
    }
    protected override void OnLayout(LayoutEventArgs e) { int h = Arrange(ClientSize.Width, true); if (Height != h) Height = h; }
}

// The app's icon, built in from CornerTap.ico (tools\make-icon.ps1 draws it), at the sizes this screen asks for.
static class AppIcon {
    public static readonly Icon Window = Load(SystemInformation.IconSize), Tray = Load(SystemInformation.SmallIconSize);
    internal static Icon Load(Size size) { using (Stream s = typeof(AppIcon).Assembly.GetManifestResourceStream("CornerTap.ico")) return new Icon(s, size); }
}

// "Opening settings..." while that window is made, which takes about a second. It never takes the focus.
class Opening : Form {
    static bool busy;
    Opening() {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        Text = "CornerTap"; Font = SettingsForm.UiFont; BackColor = Theme.Border;
        float k; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
        Label text = new Label(); text.Text = "Opening settings\u2026"; text.TextAlign = ContentAlignment.MiddleCenter; text.BackColor = Theme.Panel; text.ForeColor = Theme.Text;
        text.SetBounds(1, 1, (int)(240 * k), (int)(64 * k)); Controls.Add(text); ClientSize = new Size(text.Width + 2, text.Height + 2);
        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea; Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } } // NOACTIVATE, TOOLWINDOW
    // Painted before the work starts, and gone when it ends, however it ends. A call made meanwhile does nothing.
    internal static void While(Action open) {
        if (busy) return;
        busy = true;
        try { using (Opening note = new Opening()) { note.Show(); note.Refresh(); open(); } } finally { busy = false; }
    }
}
// Files in the user's own folders are written with the user's rights only, so a link planted there cannot
// lead an elevated CornerTap to a protected file. Without elevation it just does the work.
static class AsUser {
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CreateRestrictedToken(IntPtr token, uint flags, uint offCount, IntPtr off, uint privCount, IntPtr privs, uint sidCount, IntPtr sids, out IntPtr made);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool SetTokenInformation(IntPtr token, int what, ref IntPtr value, int size);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool ImpersonateLoggedOnUser(IntPtr token);
    [DllImport("advapi32.dll")] static extern bool RevertToSelf();

    public static void Do(Action act) { Do(Launch.Raised, act); }
    internal static void Do(bool restrict, Action act) {
        if (!restrict) { act(); return; }
        IntPtr own, limited;
        if (!OpenProcessToken(GetCurrentProcess(), 0x008F, out own)) throw new System.ComponentModel.Win32Exception(); // duplicate, impersonate, query, assign, adjust default
        try {
            if (!CreateRestrictedToken(own, 4, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, out limited)) throw new System.ComponentModel.Win32Exception(); // 4: LUA_TOKEN
            try {
                // New files belong to the user, not to Administrators, which this token may not name.
                using (System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent()) {
                    byte[] sid = new byte[me.User.BinaryLength]; me.User.GetBinaryForm(sid, 0);
                    GCHandle pin = GCHandle.Alloc(sid, GCHandleType.Pinned);
                    try { IntPtr p = pin.AddrOfPinnedObject(); if (!SetTokenInformation(limited, 4, ref p, IntPtr.Size)) throw new System.ComponentModel.Win32Exception(); } // 4: TokenOwner
                    finally { pin.Free(); }
                }
                if (!ImpersonateLoggedOnUser(limited)) throw new System.ComponentModel.Win32Exception();
                try { act(); } finally { if (!RevertToSelf()) Environment.FailFast("CornerTap could not return to its own rights."); }
            } finally { CloseHandle(limited); }
        } finally { CloseHandle(own); }
    }
}

// The one place anything is opened. An elevated CornerTap asks the desktop's own shell to open it, so it
// runs as the user. It never falls back to opening it elevated.
static class Launch {
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    internal static bool Raised = App.Elevated((uint)System.Diagnostics.Process.GetCurrentProcess().Id) == true;
    internal static string Folder; // the working folder of what an elevated CornerTap opens
    internal static Action<System.Diagnostics.ProcessStartInfo> Direct = delegate(System.Diagnostics.ProcessStartInfo i) { using (System.Diagnostics.Process.Start(i)) { } };
    internal static Action<string, string, string> Shell = delegate(string target, string args, string folder) { Desktop(target, args, folder, 1); };

    // Throws if it cannot be opened.
    public static void Open(string target, string args) {
        if (Raised) { Shell(target, args, Folder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); return; }
        System.Diagnostics.ProcessStartInfo i = new System.Diagnostics.ProcessStartInfo(target, args); i.UseShellExecute = true;
        Direct(i);
    }
    // IShellDispatch2.ShellExecute on the desktop's folder view, which lives in Explorer.
    internal static void Desktop(string target, string args, string folder, int show) {
        const System.Reflection.BindingFlags get = System.Reflection.BindingFlags.GetProperty, call = System.Reflection.BindingFlags.InvokeMethod;
        object windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))); // ShellWindows
        System.Reflection.ParameterModifier byRef = new System.Reflection.ParameterModifier(5); byRef[3] = true; // the window handle comes back
        object desktop = windows.GetType().InvokeMember("FindWindowSW", call, null, windows, new object[] { 0, null, 8, 0, 1 }, new System.Reflection.ParameterModifier[] { byRef }, null, null); // 8: the desktop, 1: its dispatch
        if (desktop == null) throw new Exception("Windows has no desktop to open it from.");
        object view = desktop.GetType().InvokeMember("Document", get, null, desktop, null);
        object shell = view.GetType().InvokeMember("Application", get, null, view, null);
        AllowSetForegroundWindow(-1);
        shell.GetType().InvokeMember("ShellExecute", call, null, shell, new object[] { target, args ?? "", folder, "", show });
    }
}

// Running as administrator. An elevated start only ever runs the copy under Program Files, through a
// scheduled task; both need an administrator to change. The state file beside the copy says it is on.
class AdminMode {
    const string Exe = "CornerTap.exe", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const int Cancelled = -1, BadArguments = 2, OtherUser = 3, CopyFailed = 4, TaskFailed = 5, NotElevated = 6, OffFailed = 7;
    public enum Begin { Run, HandOff, Update, Stale }
    internal string Dir, Sid, Self, Was; // Was: the user's exe, as Disable found it
    // What reaches Windows; --check gives its own.
    internal Func<string, int> Tasks = Schtasks;
    internal Func<string> RunEntry;
    internal Action<string> SetRunEntry;
    internal Func<string, int> Elevate;
    internal Action<string, string> Later = DeleteLater;

    static AdminMode current;
    internal static AdminMode Current {
        get {
            if (current != null) return current;
            AdminMode m = new AdminMode();
            m.Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "CornerTap");
            using (System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent()) m.Sid = me.User.Value;
            m.Self = Application.ExecutablePath;
            m.RunEntry = delegate { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k == null ? null : k.GetValue("CornerTap") as string; };
            m.SetRunEntry = delegate(string v) {
                AsUser.Do(delegate { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) if (v != null) k.SetValue("CornerTap", v); else k.DeleteValue("CornerTap", false); });
            };
            m.Elevate = m.RunAs;
            return current = m;
        }
        set { current = value; }
    }

    internal string Copy { get { return Path.Combine(Dir, Exe); } }
    internal string StatePath { get { return Path.Combine(Dir, "admin-" + Sid + ".txt"); } }
    string TaskName { get { return "CornerTap " + Sid; } }
    public bool On { get { return File.Exists(StatePath) && File.Exists(Copy); } }
    string State(string key) {
        try {
            foreach (string l in File.ReadAllLines(StatePath)) if (l.StartsWith(key + "=", StringComparison.Ordinal)) return l.Substring(key.Length + 1);
        } catch (Exception) { }
        return null;
    }
    public bool Signin { get { return State("signin") == "1"; } }
    public string Origin { get { return State("origin"); } } // the user's exe it was copied from; only ever run as the user
    bool Inside(string path) { return string.Equals(Path.GetFullPath(path), Path.GetFullPath(Copy), StringComparison.OrdinalIgnoreCase); }
    // False when either cannot be read.
    static bool Differs(string a, string b) {
        try {
            byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b); if (x.Length != y.Length) return true;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return true;
        } catch (Exception) { }
        return false;
    }
    // What a start of this exe has to do.
    public Begin Plan(bool raised) {
        if (!On) return Begin.Run;
        if (raised) { string o = Origin; return Inside(Self) && o != null && File.Exists(o) && Differs(o, Copy) ? Begin.Stale : Begin.Run; }
        return Inside(Self) || !Differs(Self, Copy) ? Begin.HandOff : Begin.Update;
    }
    public bool Start() { try { return Tasks("/run /tn \"" + TaskName + "\"") == 0; } catch (Exception) { return false; } }

    internal string TaskXml(bool signin) {
        string sid = System.Security.SecurityElement.Escape(Sid);
        return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n"
            // the user may see and start it, not change it
            + "<RegistrationInfo><Description>Runs CornerTap as administrator.</Description><SecurityDescriptor>D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;" + sid + ")</SecurityDescriptor></RegistrationInfo>\r\n"
            + (signin ? "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + sid + "</UserId></LogonTrigger></Triggers>\r\n" : "<Triggers />\r\n")
            + "<Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n"
            + "<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"
            + "<AllowHardTerminate>true</AllowHardTerminate><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority></Settings>\r\n"
            + "<Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(Copy) + "</Command><WorkingDirectory>" + System.Security.SecurityElement.Escape(Dir) + "</WorkingDirectory></Exec></Actions>\r\n</Task>\r\n";
    }
    // Needs elevation. Copies this exe, registers the task and takes the sign-in entry away. Returns 0 or why not.
    internal int Enable(bool signin) {
        bool was = On; string next = Copy + ".new", xml = Path.Combine(Dir, "task.xml");
        string origin = Inside(Self) ? Origin : Self;
        try {
            Directory.CreateDirectory(Dir);
            if ((File.GetAttributes(Dir) & FileAttributes.ReparsePoint) != 0) return CopyFailed;
            if (!Inside(Self)) File.Copy(Self, next, true);
        } catch (Exception) { Tidy(); return CopyFailed; }
        try {
            File.WriteAllText(xml, TaskXml(signin), Encoding.Unicode); // here, where only an administrator can change it
            if (Tasks("/create /tn \"" + TaskName + "\" /xml \"" + xml + "\" /f") != 0) { Tidy(); return TaskFailed; }
        } catch (Exception) { Tidy(); return TaskFailed; }
        try {
            if (File.Exists(next))
                for (int i = 0; ; i++) // a copy that is just exiting is still locked
                    try { if (File.Exists(Copy)) File.Delete(Copy); File.Move(next, Copy); break; }
                    catch (Exception) { if (i >= 20) throw; Thread.Sleep(250); }
            File.WriteAllText(StatePath, "signin=" + (signin ? "1" : "0") + "\r\norigin=" + origin + "\r\n");
        } catch (Exception) {
            if (!was) try { Tasks("/delete /tn \"" + TaskName + "\" /f"); } catch (Exception) { }
            Tidy(); return CopyFailed;
        }
        try { File.Delete(xml); if (RunEntry() != null) SetRunEntry(null); } catch (Exception) { } // a second start only finds it running
        return 0;
    }
    bool Shared() { return Directory.Exists(Dir) && Directory.GetFiles(Dir, "admin-*.txt").Length > 0; }
    // Removes what a failed or finished setup leaves, unless someone still uses the folder.
    void Tidy() {
        try {
            File.Delete(Copy + ".new"); File.Delete(Path.Combine(Dir, "task.xml"));
            if (!Shared()) { File.Delete(Copy); Directory.Delete(Dir); }
        } catch (Exception) { }
    }
    // Needs elevation.
    internal int Disable() {
        bool signin = Signin; Was = Origin;
        try {
            if (Tasks("/query /tn \"" + TaskName + "\"") == 0 && Tasks("/delete /tn \"" + TaskName + "\" /f") != 0) return OffFailed;
            File.Delete(StatePath);
        } catch (Exception) { return OffFailed; }
        try { if (signin && Was != null && File.Exists(Was)) SetRunEntry("\"" + Was + "\""); } catch (Exception) { }
        if (Inside(Self) && !Shared()) {
            try { File.Delete(Path.Combine(Dir, "task.xml")); File.Delete(Copy + ".new"); Later(Copy, Dir); } catch (Exception) { }
        } else Tidy();
        return 0;
    }
    // --admin on|off 0|1 sid. It takes no path: the only file it copies is this exe.
    public int Helper(string[] a, bool raised) {
        if (a.Length != 4 || a[0] != "--admin" || (a[1] != "on" && a[1] != "off") || (a[2] != "0" && a[2] != "1")) return BadArguments;
        if (a[3] != Sid) return OtherUser; // another administrator's password was typed
        if (!raised) return NotElevated;
        return a[1] == "on" ? Enable(a[2] == "1") : Disable();
    }
    // Turns it on or off, or changes the sign-in start. Null, or a plain message saying why not.
    public string Change(bool on, bool signin) {
        int code;
        try {
            if (Launch.Raised) code = on ? Enable(signin) : Disable();
            else {
                if (!on) Was = Origin;
                code = Elevate("--admin " + (on ? "on " : "off ") + (signin ? "1 " : "0 ") + Sid);
            }
        } catch (Exception x) { return "Windows could not make the change: " + x.Message; }
        return Why(code);
    }
    internal static string Why(int code) {
        return code == 0 ? null : code == Cancelled ? "Nothing was changed. Windows did not get permission."
            : code == OtherUser || code == NotElevated ? "Nothing was changed. This needs your own Windows account to be an administrator."
            : code == CopyFailed ? "Nothing was changed. The copy in Program Files could not be written. If CornerTap is still running as administrator, exit it first."
            : code == TaskFailed ? "Nothing was changed. Windows did not accept the scheduled task."
            : code == OffFailed ? "Nothing was changed. The scheduled task could not be removed."
            : "Nothing was changed (error " + code + ").";
    }
    // The one elevated start of a file the user can write: this exe, after Windows has asked.
    int RunAs(string args) {
        System.Diagnostics.ProcessStartInfo i = new System.Diagnostics.ProcessStartInfo(Self, args); i.UseShellExecute = true; i.Verb = "runas";
        try {
            using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(i)) {
                while (!p.WaitForExit(15)) Application.DoEvents(); // the mouse hook lives on this thread
                return p.ExitCode;
            }
        } catch (System.ComponentModel.Win32Exception x) { if (x.NativeErrorCode == 1223) return Cancelled; throw; }
    }
    static int Schtasks(string args) {
        System.Diagnostics.ProcessStartInfo i = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
        i.UseShellExecute = false; i.CreateNoWindow = true;
        using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(i)) return p.WaitForExit(30000) ? p.ExitCode : -1;
    }
    // A running exe cannot delete itself: a command prompt does it once we have gone.
    internal static void DeleteLater(string file, string dir) {
        string sys = Environment.SystemDirectory;
        System.Diagnostics.ProcessStartInfo i = new System.Diagnostics.ProcessStartInfo(Path.Combine(sys, "cmd.exe"),
            "/d /c for /l %i in (1,1,30) do @if exist \"" + file + "\" (\"" + Path.Combine(sys, "ping.exe") + "\" -n 2 127.0.0.1 >nul & del /f /q \"" + file + "\" 2>nul) & rmdir \"" + dir + "\" 2>nul");
        i.UseShellExecute = false; i.CreateNoWindow = true; i.WorkingDirectory = sys;
        using (System.Diagnostics.Process.Start(i)) { }
    }
}

class SettingsForm : Form {
    public static readonly Font UiFont = new Font("Segoe UI", 9f);
    const string Fresh = "New profile";
    internal Func<bool, string> Restart = delegate { return null; }; // the app's, after the administrator box; null or why not
    CheckBox runadmin = new CheckBox();
    static Size kept; internal static bool big; // the window as it was last closed, until the app exits
    Size fitted; // the working area MinimumSize was made for
    internal Func<string, object> Read = Conflicts.Read;
    internal int Updated { get; set; } // rows drawn again, for --check
    Config cfg; string ini; Action<Config> saved; bool loading, dirty; int pi = -1; float k = 1; string liveFull;
    ContextMenuStrip zonemenu, profmenu = new ContextMenuStrip(); Label ordernote; SideList profs = new SideList(); DarkCombo mode = new DarkCombo(); SideList zones = new SideList(); TextBox pname = new TextBox(), title = new TextBox(), name = new TextBox();
    Button padd = new Push(), pick = new Push(), pdup = new Push(), pdel = new Push(), add = new Push(), addfirst = new Push(), zmenu = new Push(), save = new Push(), close = new Push();
    Panel content = new Panel(), host = new Panel(), rows = new Panel(); TableLayoutPanel banner; Stack list = new Stack("gesturelist"); LinkLabel win = new LinkLabel(); Button open = new Push(); bool ready; // ready: scaled to this screen
    // The gesture rows. placed: the zone they show. A page for each number of fingers, with two columns: taps, then swipes and edges.
    Dictionary<string, GestureRow> gestures = new Dictionary<string, GestureRow>(); Stack[] pages = new Stack[4], columns = new Stack[8]; WrapLabel reported, fingernote;
    RadioButton[] tabs = new RadioButton[4]; TableLayoutPanel tabstrip; int tab = 1; Zone placed; Bitmap warnmark; // tab: the open one, kept until the window closes
    internal Zone Selected { get { return placed; } } // for --check
    internal Func<ActionDialog, DialogResult> Editor; // opens the action dialog; --check gives its own
    internal Func<AppPicker, DialogResult> Picker; // opens the app dialog; --check gives its own
    internal Func<MsgBox, DialogResult> Asker; // shows the Override warning; --check gives its own
    internal Action Touchpad = OpenTouchpad; // the warning's way to Windows; --check gives its own
    internal const string OverrideWarning = "Adding a custom gesture action to a gesture controlled by Windows could cause this gesture and other similar gesture actions to not function as desired. It is recommended that you disable Windows' control of this gesture in Windows touchpad settings before proceeding.";
    TableLayoutPanel main, zoneside, empty, gesturearea; Label emptytext, apps = new Label(); bool renaming; string oldName; bool dirtyBefore; string zoneTip = "";
    const int PadLeast = 160, PadMost = 340, RowsLeast = 112; // the picture's heights at 100%, and what of the rows stays in view: a column's title and three rows
    PadView view = new PadView(); WrapLabel live, last, lastname; Label warning; CheckBox startup = new CheckBox(), logon = new CheckBox();
    Stack activates = new Stack("activates"); Profile front; // what the last touch would run, and the profile then in front
    internal Func<Profile, bool> InFront = Front.Active;
    TouchView lastpad = new TouchView(); Panel lastmark = new Panel();Label[,] measures = new Label[5, 3]; // measurement, then value, limit and verdict
    Recognizer touched; long touchedAt; string counted; // the last touch, when it ended and the gesture it counts as
    Panel tuning = new Panel(), icon = new Panel(); TableLayoutPanel sidebar, settings; Button details = new Push(); LinkLabel tunelink = new LinkLabel();
    string sideTip = "", fullWarning = "";
    const string DefaultWhy = "Default applies everywhere";
    NumericUpDown[,] boxes = new NumericUpDown[5, 4]; // boxes: limit, fingers
    MethodInvoker take; // brings in what is typed in the number boxes
    internal ToolTip tip = new ToolTip();
    Sequencer seq = new Sequencer(); System.Windows.Forms.Timer wait = new System.Windows.Forms.Timer();

    // A table that sizes to what is in it. A column is as wide as its content (0) or a share of the rest (percent).
    internal static TableLayoutPanel Grid(string name, params int[] cols) {
        TableLayoutPanel t = new TableLayoutPanel(); t.Name = name; t.AutoSize = true; t.AutoSizeMode = AutoSizeMode.GrowAndShrink; t.Margin = Padding.Empty; t.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        t.ColumnCount = cols.Length; foreach (int w in cols) t.ColumnStyles.Add(w == 0 ? new ColumnStyle(SizeType.AutoSize) : new ColumnStyle(SizeType.Percent, w));
        return t;
    }
    // A table that fills its place. One of its rows takes the spare height.
    static TableLayoutPanel Filled(string name, int rowCount, int spare, params int[] cols) {
        TableLayoutPanel t = Grid(name, cols); t.AutoSize = false; t.Dock = DockStyle.Fill; t.RowCount = rowCount;
        for (int i = 0; i < rowCount; i++) t.RowStyles.Add(i == spare ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
        return t;
    }
    internal static void Line(TableLayoutPanel t, int row, params Control[] c) { for (int i = 0; i < c.Length; i++) t.Controls.Add(c[i], i, row); }
    internal static void Across(TableLayoutPanel t, int row, Control c) { t.Controls.Add(c, 0, row); t.SetColumnSpan(c, t.ColumnCount); }
    internal static Label Caption(string id, string text) { Label l = new Label(); l.Name = id; l.UseMnemonic = false; l.Text = text; l.AutoSize = true; l.Anchor = AnchorStyles.Left; return l; }
    internal static WrapLabel Wrap(string id, string text) { WrapLabel l = new WrapLabel(); l.Name = id; l.Text = text; l.Anchor = AnchorStyles.Left | AnchorStyles.Right; return l; }
    internal static void Wide(Control c, string id) { c.Name = id; c.Anchor = AnchorStyles.Left | AnchorStyles.Right; }
    internal static Button Btn(Button b, string id, string text) {
        b.Name = id; b.Text = text; b.AutoSize = true; b.AutoSizeMode = AutoSizeMode.GrowAndShrink; b.Padding = new Padding(6, 1, 6, 1); b.Anchor = AnchorStyles.Left; b.UseVisualStyleBackColor = true; return b;
    }
    // A dropdown cuts a long name: the tooltip has it whole, and the open list is as wide as it needs.
    static void Names(ComboBox c, string id) {
        Wide(c, id); c.DropDownStyle = ComboBoxStyle.DropDownList; c.Tag = "ellipsis";
        c.DropDown += delegate {
            int w = c.Width; foreach (object item in c.Items) w = Math.Max(w, TextRenderer.MeasureText(c.GetItemText(item), c.Font).Width + SystemInformation.VerticalScrollBarWidth);
            c.DropDownWidth = w;
        };
    }

    // A box for a number. Typing counts at once, so that Save is enabled before the box is left.
    NumericUpDown Number(string id, int min, int max, int step, float value, Action<float> set) {
        NumericUpDown n = new NumericUpDown(); n.Name = id; n.Minimum = min; n.Maximum = max; n.Increment = step; n.Width = 64; n.Anchor = AnchorStyles.Left;
        decimal v = Math.Max(min, Math.Min(max, Math.Round((decimal)value, 1))); n.DecimalPlaces = v == Math.Floor(v) ? 0 : 1; n.Value = v;
        Func<float> showing = delegate { return (float)Math.Round(n.Value, n.DecimalPlaces, MidpointRounding.AwayFromZero); }; // reading n.Value takes in the typed text
        n.ValueChanged += delegate { if (loading) return; set(showing()); Dirty(); };
        // Not n.Value here: reading it would tidy the text while it is being typed.
        n.TextChanged += delegate { decimal typed; if (loading || !decimal.TryParse(n.Text, out typed) || typed < min || typed > max) return; set((float)typed); Dirty(); };
        // Once typing is over, what the box shows is what counts, not what was last typed within range.
        MethodInvoker done = delegate {
            float shows = showing(); if (loading) return;
            set(shows);
            decimal typed; if (decimal.TryParse(n.Text, out typed)) return;
            loading = true; n.Text = shows.ToString("F" + n.DecimalPlaces); loading = false; // erased
        };
        n.Leave += delegate { done(); }; take += done;
        return n;
    }
    // What each limit is called and what it says, by its row in boxes; and the order they are shown in.
    static readonly string[] LimitNames = { "Longest tap (ms)", "Side-to-side tap: time (ms)", "Side-to-side tap: finger gap (%)", "Swipe length (%)", "Hold wait (ms)" };
    static readonly string[] LimitHelp = {
        "A longer touch is not a tap. Taps ignored? Raise it.",
        "Least time from first to last finger. Missed? Lower it. Plain taps counted? Raise it.",
        "Smallest sideways gap between neighbouring fingers, % of pad width, 0 = off. Missed? Lower it.",
        "How far to move, as % of pad width. Swipes missed? Lower it.",
        "Rest this long to hold. Holding by accident? Raise it." };
    static readonly int[] LimitOrder = { 0, 4, 3, 1, 2 };
    // The second page: the limits for each number of fingers, what the last touch measured, and the log.
    void Tuning(Action openLog) {
        tuning.Name = "tuning"; tuning.Dock = DockStyle.Fill; tuning.AutoScroll = true;
        TableLayoutPanel page = Grid("tuningrows", 100); page.Dock = DockStyle.Top; page.Padding = new Padding(10, 8, 10, 8);
        TableLayoutPanel limits = Grid("limits", 0, 0, 0, 0, 0, 100);
        tuning.SuspendLayout(); page.SuspendLayout(); limits.SuspendLayout(); // one layout at the end, not one per control
        for (int f = 1; f <= 4; f++) limits.Controls.Add(Caption("fingers" + f, f == 1 ? "1 finger" : f + " fingers"), f, 0);
        for (int f = 1; f <= 4; f++) {
            Limits r = cfg.Of(f);
            boxes[0, f - 1] = Number("tap" + f, 150, 600, 10, r.Tap, delegate(float v) { r.Tap = (int)Math.Round(v); ShowLast(); });
            boxes[3, f - 1] = Number("swipe" + f, 5, 25, 1, r.Swipe * 100, delegate(float v) { r.Swipe = v / 100f; ShowLast(); });
            boxes[4, f - 1] = Number("hold" + f, 200, 1500, 50, r.Hold, delegate(float v) { r.Hold = (int)Math.Round(v); ShowLast(); });
            if (f == 1) continue;
            boxes[1, f - 1] = Number("roll" + f, 10, 200, 5, r.Roll, delegate(float v) { r.Roll = (int)Math.Round(v); ShowLast(); });
            boxes[2, f - 1] = Number("spacing" + f, 0, 40, 1, r.Spacing * 100, delegate(float v) { r.Spacing = v / 100f; ShowLast(); });
        }
        // A limit's boxes, and under them what it is for.
        for (int i = 0; i < 5; i++) {
            int row = LimitOrder[i], line = 2 * i + 1;
            limits.Controls.Add(Caption("limit" + row, LimitNames[row]), 0, line);
            for (int f = 0; f < 4; f++) if (boxes[row, f] != null) limits.Controls.Add(new Frame(boxes[row, f]), f + 1, line);
            WrapLabel help = Wrap("help" + row, LimitHelp[row]); help.Margin = new Padding(3, 0, 3, 8);
            limits.Controls.Add(help, 0, line + 1); limits.SetColumnSpan(help, 6);
        }
        int at = 0; Across(page, at++, Wrap("intro", "How CornerTap reads your fingers. Change one only if a gesture misfires."));
        Across(page, at++, limits);
        Button reset = Btn(new Push(), "resetlimits", "Reset limits"), openlog = Btn(new Push(), "openlog", "Open log");
        reset.Margin = new Padding(3, 8, 3, 8); reset.Click += delegate { ResetLimits(); };
        Across(page, at++, reset);
        // The log comes before the last touch: that changes height with every touch, so nothing to click may be below it.
        TableLayoutPanel logrow = Grid("logrow", 0, 0, 0, 0); logrow.Anchor = AnchorStyles.Left; logrow.Margin = new Padding(0, 4, 0, 0); logrow.SuspendLayout();
        logon.Name = "logon"; logon.Text = "Keep a log for"; logon.AutoSize = true; logon.Anchor = AnchorStyles.Left; logon.Checked = cfg.Log;
        logon.CheckedChanged += delegate { if (loading) return; cfg.Log = logon.Checked; Dirty(); };
        NumericUpDown days = Number("logdays", 1, 90, 1, cfg.LogDays, delegate(float v) { cfg.LogDays = (int)Math.Round(v); });
        openlog.Margin = new Padding(12, 3, 3, 3); openlog.Click += delegate { if (openLog != null) openLog(); };
        Line(logrow, 0, logon, new Frame(days), Caption("dayscaption", "days"), openlog);
        Across(page, at++, logrow);
        WrapLabel loghelp = Wrap("loghelp", "The log notes each touch and what it did. Read it when a gesture misfires.");
        loghelp.Margin = new Padding(3, 3, 3, 12); Across(page, at++, loghelp);
        // The picture of the last touch, and beside it what it counts as.
        TableLayoutPanel head = Grid("lasthead", 0, 100), what = Grid("lastwhat", 100); head.SuspendLayout(); what.SuspendLayout();
        lastpad.Name = "lastpad"; lastpad.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        last = Wrap("last", "Last touch: none yet"); lastname = Wrap("lastname", "Touch the trackpad to see it here.");
        lastmark.Name = "lastmark"; lastmark.Size = new Size(56, 40); lastmark.Visible = false;
        lastmark.Paint += delegate(object s, PaintEventArgs e) { PadView.DrawMark(e.Graphics, lastmark.ClientRectangle, counted, Theme.Accent); };
        Across(what, 0, last); Across(what, 1, lastmark); Across(what, 2, lastname);
        what.Margin = new Padding(9, 0, 0, 0); Line(head, 0, lastpad, what);
        Across(page, at++, head);
        activates.Margin = new Padding(0, 6, 0, 0); Across(page, at++, activates);
        TableLayoutPanel table = Grid("measures", 0, 0, 0, 0); table.Anchor = AnchorStyles.Left; table.Margin = new Padding(0, 8, 0, 0); table.SuspendLayout();
        string[] columns = { "Measured", "Last touch", "Your limit", "Verdict" }, names = { "Touch length", "Time, first to last finger", "Narrowest finger gap", "Distance moved", "Rest before moving (hold wait)" };
        for (int i = 0; i < 4; i++) table.Controls.Add(Caption("measurehead" + i, columns[i]), i, 0);
        for (int row = 0; row < 5; row++) {
            table.Controls.Add(Caption("measure" + row, names[row]), 0, row + 1);
            for (int i = 0; i < 3; i++) { measures[row, i] = Caption("measure" + row + "-" + i, "-"); table.Controls.Add(measures[row, i], i + 1, row + 1); }
        }
        Across(page, at++, table);
        tuning.Controls.Add(page);
        foreach (Control part in new Control[] { limits, head, what, table, logrow, page, tuning }) part.ResumeLayout(true);
    }
    // Puts the defaults in the boxes. Save applies them.
    void ResetLimits() {
        Config d = new Config(); loading = true;
        for (int f = 1; f <= 4; f++) {
            Limits r = cfg.Of(f), to = d.Of(f); r.Tap = to.Tap; r.Roll = to.Roll; r.Spacing = to.Spacing; r.Swipe = to.Swipe; r.Hold = to.Hold;
            float[] values = { to.Tap, to.Roll, to.Spacing * 100, to.Swipe * 100, to.Hold };
            for (int row = 0; row < 5; row++) {
                NumericUpDown n = boxes[row, f - 1]; if (n == null) continue;
                decimal typed = n.Value; // reading it takes in typed text; setting the old value would leave that shown
                n.DecimalPlaces = 0; n.Value = Math.Round((decimal)values[row]);
            }
        }
        loading = false; Dirty(); ShowLast();
    }
    // Keeps the last touch, so that a changed limit can judge it again.
    internal void Last(Recognizer q, long now) {
        touched = q.Snapshot(); touchedAt = now; lastpad.Set(touched);
        // Asked now: CornerTap's own window is usually in front by the time the list is read.
        front = cfg.Profiles.Find(delegate(Profile p) { return !p.IsDefault && InFront(p); }) ?? cfg.Profiles.Find(delegate(Profile p) { return InFront(p); });
        ShowLast();
    }
    // Under the last touch, what each profile would run for it: found as the app finds it at a lift.
    void ShowActivates() {
        activates.SuspendLayout();
        while (activates.Controls.Count > 0) activates.Controls[0].Dispose();
        List<ActionLine> lines = new List<ActionLine>();
        if (counted != null) {
            HashSet<string> taken = Conflicts.Taken(Read); Func<string, bool> was = cfg.Locked; cfg.Locked = taken.Contains;
            float x = touched.SX, y = touched.SY;
            foreach (Profile each in cfg.Profiles) {
                Profile p = each; Func<Profile, bool> ok = delegate(Profile a) { return a == p || a.IsDefault; }; // p in front
                string[] ids = touched.Held ? new string[] { counted } : touched.TookIds ?? touched.Finish(touchedAt, cfg,
                    cfg.Find(touched.MaxFingers + "-hold", x, y, ok) != null, delegate(string r) { return cfg.Find(r, x, y, ok) != null; });
                if (ids == null) continue;
                string id; Zone z = cfg.Resolve(ids, x, y, ok, out id); if (z == null) continue;
                Profile owner = cfg.Profiles.Find(delegate(Profile a) { return a.Zones.Contains(z); });
                string label = GestureDef.All[GestureDef.Index(id)].Label;
                lines.Add(new ActionLine(Nm(p.Name) + " \u2192 " + Nm(z.Name) + (owner == p ? "" : " (from " + Nm(owner.Name) + ")") + " :", id,
                    (id[0] == '1' ? label : id[0] + "-finger " + label.ToLowerInvariant()) + (p == front ? " (in front)" : "")));
            }
            cfg.Locked = was;
            if (lines.Count == 0) lines.Add(new ActionLine(taken.Contains(counted) ? "Set by Windows" : "Nothing is set for it in any profile."));
        }
        for (int i = 0; i < lines.Count; i++) { lines[i].Name = "activate" + i; activates.Controls.Add(lines[i]); }
        activates.ResumeLayout(true);
    }
    // What the last touch measured and, with the values in the boxes, what it counts as.
    void ShowLast() {
        if (touched == null) return;
        // Each text set below would lay the whole window out again, which takes long enough to delay the next click.
        List<Control> held = new List<Control>(); // innermost first
        foreach (Control from in new Control[] { last, measures[0, 0], activates })
            for (Control c = from == activates ? from : from.Parent; c != null; c = c.Parent) if (!held.Contains(c)) { c.SuspendLayout(); held.Add(c); }
        try { Judge(); } finally { foreach (Control c in held) c.ResumeLayout(true); }
    }
    void Judge() {
        counted = touched.Counts(touchedAt, cfg);
        string name;
        if (counted != null) name = GestureDef.All[GestureDef.Index(counted)].Label + (touched.Took != null && !counted.EndsWith("-hold") ? " (scrolled)" : "");
        else {
            string why = touched.Why(touchedAt, cfg);
            name = "No gesture: " + (why == "touch already used" ? "a popup or another action had this touch" : why);
        }
        last.Text = "Last touch: " + touched.Fingers + (touched.Fingers == 1 ? " finger" : " fingers");
        lastname.Text = name; lastmark.Visible = counted != null; lastmark.Invalidate();
        lastpad.AccessibleName = last.Text + ", " + name;
        string[][] r = touched.Report(touchedAt, cfg);
        for (int row = 0; row < 5; row++) for (int i = 0; i < 3; i++) measures[row, i].Text = r[row][i];
        ShowActivates();
    }

    public SettingsForm(Config c, string iniPath, Dictionary<IntPtr, Pad> pads, Action<Config> onSave, Action openLog = null) {
        cfg = c.Clone(); ini = iniPath; saved = onSave; tip.AutoPopDelay = 30000; // time to read a long list
        SuspendLayout(); Font = UiFont; AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = "CornerTap settings"; Icon = AppIcon.Window; ClientSize = new Size(1184, 761); FormBorderStyle = FormBorderStyle.Sizable; StartPosition = FormStartPosition.CenterScreen;

        content.Name = "content"; content.Dock = DockStyle.Fill; content.AutoScroll = true; // only ever downwards
        main = Filled("main", 5, 4, 100); main.Padding = new Padding(10, 8, 10, 4);

        // The chosen profile's settings, always in view.
        settings = Grid("profilesettings", 100); settings.Padding = new Padding(4);
        TableLayoutPanel second = Grid("appsrow", 0, 45, 0, 0, 55, 0);
        Wide(pname, "profilename"); mode.Name = "active"; mode.DropDownStyle = ComboBoxStyle.DropDownList; mode.Items.AddRange(new object[] { "Everywhere", "Selected Applications" }); mode.Width = 180; mode.Anchor = AnchorStyles.Left | AnchorStyles.Top; // centred, it is placed by a lower height than it has
        Wide(apps, "apps"); apps.UseMnemonic = false; apps.AutoSize = false; apps.AutoEllipsis = true; apps.Tag = "ellipsis"; apps.Height = 22; apps.TextAlign = ContentAlignment.MiddleLeft; // changed only by Choose
        Line(second, 0, Caption("namecaption", "Name"), new Frame(pname), Caption("activecaption", "Active"), mode, apps, Btn(pick, "pickapp", "Choose..."));
        TableLayoutPanel third = Grid("titlerow", 0, 100, 0, 0); Wide(title, "title");
        Line(third, 0, Caption("titlecaption", "Only when the window title contains (optional)"), new Frame(title), Btn(pdup, "copyprofile", "Duplicate"), Btn(pdel, "deleteprofile", "Delete profile"));
        Across(settings, 0, second); Across(settings, 1, third);
        foreach (TableLayoutPanel line in new TableLayoutPanel[] { second, third }) {
            TableLayoutPanel box = line; // a greyed control gets no mouse: its row says why
            box.MouseMove += delegate(object s, MouseEventArgs e) { Greyed(box, e.Location); };
        }

        // The picture, with a message in its place while there is nothing to show.
        host.Name = "padhost"; host.Dock = DockStyle.Fill; host.Margin = new Padding(0, 4, 0, 2); view.Name = "pad"; view.Pads = pads; view.Tip = tip;
        Btn(add, "addzone", "Add zone"); Btn(zmenu, "zonemenu", "..."); zmenu.AccessibleName = "Rename, duplicate, delete or move the zone";
        empty = Grid("empty", 100); empty.AutoSize = false; empty.Dock = DockStyle.Fill; empty.RowCount = 4;
        foreach (RowStyle row in new RowStyle[] { new RowStyle(SizeType.Percent, 50), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.Percent, 50) }) empty.RowStyles.Add(row);
        emptytext = Caption("emptytext", ""); emptytext.Anchor = AnchorStyles.None; Btn(addfirst, "addfirstzone", "Add zone"); addfirst.Anchor = AnchorStyles.None;
        empty.Controls.Add(emptytext, 0, 1); empty.Controls.Add(addfirst, 0, 2);
        // The zones beside it, the top layer first.
        zones.Name = "zonelist"; zones.AccessibleName = "Zones"; zones.Dock = DockStyle.Fill; zones.BorderStyle = BorderStyle.None; zones.IntegralHeight = false;
        zones.DrawMode = DrawMode.OwnerDrawVariable; zones.Margin = new Padding(0, 0, 0, 4);
        zones.MeasureItem += delegate(object s, MeasureItemEventArgs e) { e.ItemHeight = Math.Min(255, Theme.High(zones)); };
        zones.DrawItem += DrawZone;
        name.Name = "zonename"; name.AccessibleName = "Zone name"; zones.Controls.Add(new Frame(name)); name.Parent.Visible = false;
        zoneside = Filled("zoneside", 2, 0, 100); zoneside.Dock = DockStyle.None;
        TableLayoutPanel zonebuttons = Grid("zonebuttons", 0, 0); zonebuttons.Anchor = AnchorStyles.Left;
        add.Margin = new Padding(0, 0, 3, 0); zmenu.Margin = Padding.Empty; Line(zonebuttons, 0, add, zmenu);
        Across(zoneside, 0, zones); Across(zoneside, 1, zonebuttons);
        host.Controls.Add(view); host.Controls.Add(zoneside); host.Controls.Add(empty);
        host.SizeChanged += delegate { PlacePad(); };
        live = Wrap("live", ""); live.AutoSize = false;

        gesturearea = Filled("gesturearea", 3, 2, 100);
        Across(gesturearea, 0, Caption("gesturescaption", "Gestures in this zone"));
        rows.Name = "gestures"; rows.Dock = DockStyle.Fill; rows.AutoScroll = true; // what is above the rows stays put
        list.Dock = DockStyle.Top; rows.Controls.Add(list);
        MakeRows(); Editor = delegate(ActionDialog d) { return d.ShowDialog(this); }; Asker = delegate(MsgBox b) { return b.ShowDialog(this); };
        Picker = delegate(AppPicker d) { return d.ShowDialog(this); };
        Across(gesturearea, 1, tabstrip); Across(gesturearea, 2, rows); Theme.EdgeAround(rows); tabstrip.TabIndex = 1; rows.TabIndex = 2;

        banner = Grid("banner", 0, 100, 0, 0); banner.Padding = new Padding(8, 2, 8, 2); banner.Margin = new Padding(3, 6, 3, 0);
        icon.Name = "warnicon"; icon.Size = new Size(16, 16); icon.Anchor = AnchorStyles.Left; icon.Paint += delegate(object s, PaintEventArgs e) { Triangle(e.Graphics, icon.ClientSize); };
        warning = Wrap("warning", ""); // as many lines as it needs, between the icon and the buttons
        Line(banner, 0, icon, warning, Btn(details, "details", "Details"), Btn(open, "touchpad", "Open touchpad settings"));
        details.Click += delegate { Msg.Show(this, fullWarning, "CornerTap", MessageBoxButtons.OK); };
        open.Click += delegate { OpenTouchpad(); };

        Across(main, 0, settings); Across(main, 1, banner); Across(main, 2, host); Across(main, 3, live); Across(main, 4, gesturearea);
        main.RowStyles[2] = new RowStyle(SizeType.Absolute, PadLeast);
        foreach (Control part in new Control[] { settings, banner, live, tabstrip }) part.SizeChanged += delegate { MinContent(); };
        main.Layout += delegate { FitPad(); }; // before the rows are placed
        content.SizeChanged += delegate { if (ready) Columns(); };
        content.Controls.Add(main);

        TableLayoutPanel bar = Grid("bottombar", 100, 0, 0); bar.Dock = DockStyle.Bottom; bar.Padding = new Padding(10, 4, 10, 6); Theme.EdgeAbove(bar);
        bar.Controls.Add(Btn(save, "save", "Save"), 1, 0); bar.Controls.Add(Btn(close, "close", "Close"), 2, 0);
        save.Padding = close.Padding = new Padding(22, 1, 22, 1); save.Tag = "accent"; // more above and below clips the text at the shared height

        sidebar = Filled("sidebar", 8, 1, 100); sidebar.Dock = DockStyle.Left; sidebar.Width = 220; sidebar.Padding = new Padding(8, 8, 8, 8);
        profs.Name = "profile"; profs.AccessibleName = "Profiles"; profs.Dock = DockStyle.Fill; profs.BorderStyle = BorderStyle.None; profs.IntegralHeight = false;
        profs.DrawMode = DrawMode.OwnerDrawVariable; profs.Margin = new Padding(0, 0, 0, 6);
        profs.MeasureItem += delegate(object s, MeasureItemEventArgs e) { e.ItemHeight = Math.Min(255, Theme.High(profs)); };
        profs.DrawItem += DrawSide; profs.Moved = MoveProfile; profs.Menu = delegate(Point at) { ProfileMenu().Show(profs, at); };
        ordernote = Wrap("ordernote", ""); ordernote.Margin = new Padding(3, 0, 3, 6);
        profmenu.Items.Add("Move up", null, delegate { MoveProfile(pi, pi - 1); });
        profmenu.Items.Add("Move down", null, delegate { MoveProfile(pi, pi + 1); });
        profmenu.Items.Add("Duplicate", null, delegate { CopyProfile(); });
        profmenu.Items.Add("Delete", null, delegate { DeleteProfile(); });
        Theme.Menu(profmenu);
        Btn(padd, "newprofile", "+ Add");
        tunelink.Name = "tuninglink"; tunelink.Text = "Tuning && log"; tunelink.AutoSize = true; tunelink.Anchor = AnchorStyles.Left; tunelink.Margin = new Padding(3, 10, 3, 6);
        startup.Name = "startup"; startup.Text = "Start CornerTap when I\nsign in to Windows"; startup.AutoSize = true; startup.Anchor = AnchorStyles.Left | AnchorStyles.Right; startup.MaximumSize = new Size(200, 0);
        runadmin.Name = "runadmin"; runadmin.AutoSize = true; runadmin.Anchor = AnchorStyles.Left | AnchorStyles.Right; runadmin.MaximumSize = new Size(200, 0);
        tip.SetToolTip(runadmin, "Lets gestures work over windows that run as administrator, such as Task Manager.");
        win.Name = "windowslink"; win.Text = "Open Windows touchpad settings"; win.AutoSize = true; win.Anchor = AnchorStyles.Left; win.MaximumSize = new Size(200, 0); win.Margin = new Padding(3, 6, 3, 3);
        win.LinkClicked += delegate { OpenTouchpad(); };
        Across(sidebar, 0, Caption("ordercaption", "Top one wins")); Across(sidebar, 1, profs); Across(sidebar, 2, ordernote); Across(sidebar, 3, padd); Across(sidebar, 4, tunelink); Across(sidebar, 5, startup); Across(sidebar, 6, runadmin); Across(sidebar, 7, win);

        Tuning(openLog); tuning.Visible = false;
        Panel pages = new Panel(); pages.Name = "area"; pages.Dock = DockStyle.Fill;
        // Joining the window passes the font down to every control: again, one layout each at the end.
        Control[] parts = { settings, host, gesturearea, main, content, sidebar, pages };
        foreach (Control part in parts) part.SuspendLayout();
        pages.Controls.Add(content); pages.Controls.Add(tuning); pages.Controls.Add(bar); // the bar is docked first, so it stays in view
        sidebar.TabIndex = 0; pages.TabIndex = 1; content.TabIndex = 0; tuning.TabIndex = 1; bar.TabIndex = 2;
        Controls.Add(pages); Controls.Add(sidebar);
        foreach (Control part in parts) part.ResumeLayout(true);

        ShowAdmin();
        loading = true; startup.Checked = StartsUp();
        loading = false; Show(cfg.Profiles.Count > 0 ? 0 : -1);
        Colour();

        profs.SelectedIndexChanged += delegate { if (!loading) PickRow(); };
        profs.MouseClick += delegate(object s, MouseEventArgs e) { SideClick(e.Location); };
        profs.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) Page(false); };
        profs.MouseMove += delegate(object s, MouseEventArgs e) { SideTip(profs.IndexFromPoint(e.Location)); };
        tunelink.LinkClicked += delegate { Page(true); };
        padd.Click += delegate { Profile p = new Profile(); p.InApps = true; cfg.Profiles.Insert(0, p); Show(0); Page(false); Dirty(); };
        pdup.Click += delegate { CopyProfile(); };
        pdel.Click += delegate { DeleteProfile(); };
        pname.TextChanged += delegate { if (loading) return; Pr.Name = pname.Text; FillSide(); Dirty(); };
        mode.SelectedIndexChanged += delegate { if (loading) return; Pr.InApps = mode.SelectedIndex == 1; apps.Enabled = pick.Enabled = Pr.InApps; FillSide(); Dirty(); };
        title.TextChanged += delegate { if (loading) return; Pr.Title = title.Text; FillSide(); Dirty(); };
        pick.Click += delegate { PickApp(); };

        view.Picked += delegate { Fill(view.Sel); }; view.Edited += delegate { Dirty(); };
        zones.SelectedIndexChanged += delegate { if (!loading && zones.SelectedIndex >= 0) Fill(zones.SelectedIndex); };
        zones.Clicked = delegate(int row) { if (row == view.Sel) Fill(row); }; // the same zone picked again
        zones.Moved = MoveZone; zones.Menu = delegate(Point at) { ZoneMenu().Show(zones, at); };
        zones.Scrolled = delegate { EndRename(false); };
        zones.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyData == Keys.F2) { e.Handled = true; RenameZone(); } };
        zones.MouseMove += delegate(object s, MouseEventArgs e) { ZoneTip(zones.IndexFromPoint(e.Location)); };
        name.TextChanged += delegate { if (loading) return; Cur.Name = name.Text; loading = true; zones.Items[view.Sel] = Nm(Cur.Name); zones.SelectedIndex = view.Sel; loading = false; Dirty(); };
        EventHandler newZone = delegate { Zone z = new Zone(); z.Name = "Zone " + (Pr.Zones.Count + 1); z.L = .35f; z.R = .65f; z.T = .3f; z.B = .6f; Pr.Zones.Insert(0, z); Fill(0); Dirty(); };
        add.Click += newZone; addfirst.Click += newZone;
        zonemenu = new ContextMenuStrip();
        // Later, so that the menu has given the focus back before the name box takes it.
        zonemenu.Items.Add("Rename", null, delegate { BeginInvoke(new MethodInvoker(RenameZone)); });
        zonemenu.Items.Add("Duplicate", null, delegate { CopyZone(); });
        zonemenu.Items.Add("Delete", null, delegate { DeleteZone(); });
        zonemenu.Items.Add("Move up", null, delegate { MoveZone(view.Sel, view.Sel - 1); });
        zonemenu.Items.Add("Move down", null, delegate { MoveZone(view.Sel, view.Sel + 1); });
        Theme.Menu(zonemenu);
        zmenu.Click += delegate { ZoneMenu().Show(zmenu, new Point(0, zmenu.Height)); };
        name.LostFocus += delegate { EndRename(false); };
        name.KeyDown += delegate(object s, KeyEventArgs e) {
            if (e.KeyCode != Keys.Enter && e.KeyCode != Keys.Escape) return;
            e.Handled = e.SuppressKeyPress = true; EndRename(e.KeyCode == Keys.Escape); zones.Focus();
        };
        startup.CheckedChanged += delegate { Dirty(); };
        runadmin.CheckedChanged += delegate { if (!loading) AdminClicked(runadmin.Checked); };
        save.Click += delegate { Save(); }; close.Click += delegate { Close(); };
        FormClosing += delegate(object s, FormClosingEventArgs e) {
            if (e.CloseReason != CloseReason.UserClosing) return;
            take(); // text still being typed may be a change
            if (!dirty) return;
            DialogResult r = Msg.Show(this, "Save your changes?", "CornerTap", MessageBoxButtons.YesNoCancel);
            if (r == DialogResult.Cancel || (r == DialogResult.Yes && !Save())) e.Cancel = true;
        };
        // Followed as it changes: a window closed while minimized still comes back maximized if it was.
        Resize += delegate { if (ready && WindowState != FormWindowState.Minimized) big = WindowState == FormWindowState.Maximized; };
        FormClosed += delegate { kept = WindowState == FormWindowState.Normal ? Size : RestoreBounds.Size; tip.Dispose(); zonemenu.Dispose(); profmenu.Dispose(); };
        Disposed += delegate { if (warnmark != null) warnmark.Dispose(); };
        save.Enabled = false; Listen(); ResumeLayout(false); PerformLayout();

        // Sizes from here on are in real pixels.
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96;
        Size area = Screen.FromPoint(Cursor.Position).WorkingArea.Size;
        Fit(area);
        Size = Within(kept.IsEmpty ? Scaled(1200, 800) : kept, area);
        if (big) WindowState = FormWindowState.Maximized;
        live.Height = live.GetPreferredSize(new Size(short.MaxValue - 1, 0)).Height; // empty text: one line
        live.Text = "A\nA"; live.Height = live.GetPreferredSize(new Size(live.Width, 0)).Height;
        live.SizeChanged += delegate { TrimLive(); };
        Live("Touch the trackpad to see your fingers here. No actions except scrolling are sent while this window is in front.");
        ready = true; SizeRows(); Lay(true); Columns(); Rows(); Warn(); MinContent();
    }
    // Under 720 wide right of the sidebar, before scaling, the gesture columns go one under the other.
    void Columns() {
        bool side = content.Width >= (int)(720 * k);
        if (side == pages[0].Across) return;
        Lay(false); foreach (Stack page in pages) page.Across = side; Lay(true);
    }
    Size Scaled(int w, int h) { return new Size((int)(w * k), (int)(h * k)); }
    internal static Size Within(Size s, Size most) { return new Size(Math.Min(s.Width, most.Width), Math.Min(s.Height, most.Height)); }
    // The smallest size suits the screen the window is on, so Save and Close stay on it.
    internal void Fit(Size area) {
        if (area == fitted) return;
        fitted = area; MinimumSize = Within(Scaled(960, 660), area);
        if (WindowState == FormWindowState.Normal) Size = Within(Size, area);
    }
    protected override void OnResizeEnd(EventArgs e) { base.OnResizeEnd(e); Fit(Screen.FromControl(this).WorkingArea.Size); } // also after a move
    // Back from minimized, as it was before.
    internal void Restore() { if (WindowState == FormWindowState.Minimized) WindowState = big ? FormWindowState.Maximized : FormWindowState.Normal; }
    static int Tall(Control c) { return c.Height + c.Margin.Vertical; }
    // The height of everything but the picture and the rows.
    int Around() {
        return main.Padding.Vertical + host.Margin.Vertical + Tall(settings) + (warning.Text.Length > 0 ? Tall(banner) : 0) + Tall(live);
    }
    // What the gestures need: their caption and tabs, and the least of the rows, which scroll.
    int RowsHigh() {
        return Clipped.Shown(gesturearea) ? gesturearea.Margin.Vertical + Tall(gesturearea.Controls["gesturescaption"]) + Tall(tabstrip) + rows.Margin.Vertical + (int)(RowsLeast * k) : 0;
    }
    // The picture is as high as its shape allows. It gives up height for the least of the rows, but not under its own least.
    void FitPad() {
        int h = Math.Min(main.ClientSize.Height - Around() - RowsHigh(),Math.Min((int)(PadMost * k), (main.ClientSize.Width - main.Padding.Horizontal - ListWide() - ListGap()) * 328 / 560));
        float high = Math.Max((int)(PadLeast * k), h) + host.Margin.Vertical;
        if (main.RowStyles[2].Height != high) main.RowStyles[2].Height = high;
    }
    // The zone list is narrower where the gesture columns go one under the other.
    int ListWide() { return (int)((content.Width >= (int)(720 * k) ? 180 : 140) * k); }
    int ListGap() { return (int)(8 * k); }
    // The pad keeps its shape, with the list beside it and as high, the two in the middle.
    void PlacePad() {
        Size s = host.ClientSize; int side = ListWide(), gap = ListGap(), w = Math.Max(0, Math.Min(s.Width - side - gap, s.Height * 560 / 328)), h = w * 328 / 560;
        int x = Math.Max(0, (s.Width - w - gap - side) / 2), y = (s.Height - h) / 2;
        view.SetBounds(x, y, w, h); zoneside.SetBounds(x + w + gap, y, side, h); PlaceName();
    }
    // Below this height the content scrolls. Never sideways.
    void MinContent() { content.AutoScrollMinSize = new Size(0, Around() + (int)(PadLeast * k) + RowsHigh()); FitPad(); }
    void Colour() {
        Theme.Apply(this); Theme.DarkTitle(this); TabColours();
        sidebar.BackColor = profs.BackColor = Theme.Side; settings.BackColor = banner.BackColor = empty.BackColor = zones.BackColor = Theme.Panel;
        sidebar.Controls["ordercaption"].ForeColor = ordernote.ForeColor = Theme.Secondary;
    }
    protected override void OnSystemColorsChanged(EventArgs e) {
        base.OnSystemColorsChanged(e); if (sidebar == null) return;
        Colour(); WarnMark(); foreach (GestureRow r in gestures.Values) r.State = null; Sync(); Invalidate(true);
    }
    internal static void Triangle(Graphics g, Size s) {
        float w = s.Width - 1, h = s.Height - 1; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Pen p = new Pen(Theme.Text, Math.Max(1f, w / 11))) {
            g.DrawPolygon(p, new PointF[] { new PointF(w / 2, 1), new PointF(w - 1, h - 1), new PointF(1, h - 1) });
            g.DrawLine(p, w / 2, h * .4f, w / 2, h * .62f); g.DrawLine(p, w / 2, h * .72f, w / 2, h * .8f);
        }
    }
    // The second page takes the place of the profile's; Save and Close stay.
    internal void Page(bool tuning) { content.Visible = !tuning; this.tuning.Visible = tuning; }
    // Says why the control under the pointer is greyed, when it is because this is Default.
    void Greyed(Control box, Point at) {
        Control c = box.GetChildAtPoint(at);
        string text = c != null && !c.Enabled && pi >= 0 && Pr.IsDefault ? DefaultWhy : "";
        if (tip.GetToolTip(box) != text) tip.SetToolTip(box, text);
    }
    void ShowApps(string text) { apps.Text = text; tip.SetToolTip(apps, text); }
    static string Under(Profile p) {
        string t = Profile.Blank(p.Title) ? "" : p.Title.Trim(' ', ';');
        if (!p.InApps) return t.Length == 0 ? "Everywhere" : "Title: " + t;
        return (Profile.Blank(p.Apps) ? "No app yet" : p.Apps.Trim(' ', ';')) + (t.Length == 0 ? "" : " \u00b7 " + t);
    }
    // The profiles as they are saved: the list's order is their priority.
    void FillSide() {
        bool was = loading; loading = true; int top = profs.TopIndex;
        profs.BeginUpdate(); profs.Items.Clear();
        foreach (Profile p in cfg.Profiles) profs.Items.Add(Nm(p.Name));
        if (top < profs.Items.Count) profs.TopIndex = top; // first, so that choosing the row can still bring it into view
        profs.SelectedIndex = pi;
        profs.EndUpdate(); loading = was;
        int at = cfg.Profiles.FindIndex(delegate(Profile p) { return p.IsDefault; }), below = at < 0 ? 0 : cfg.Profiles.Count - 1 - at;
        ordernote.Text = below == 0 ? "" : "Default is above " + below + (below == 1 ? " profile. Its gestures win over that profile's in the same spot." : " profiles. Its gestures win over theirs in the same spot.");
        ordernote.Visible = below > 0;
    }
    // A click on a profile shows its page, also on the one already chosen.
    internal void SideClick(Point at) {
        int row = profs.IndexFromPoint(at);
        if (row >= 0 && row < profs.Items.Count && profs.GetItemRectangle(row).Contains(at)) Page(false);
    }
    void PickRow() {
        int row = profs.SelectedIndex; if (row < 0) return;
        if (row != pi) Show(row);
        Page(false);
    }
    // The one place a profile changes its place. The moved one is the chosen one afterwards.
    internal void MoveProfile(int from, int to) {
        if (from == to || from < 0 || to < 0 || from >= cfg.Profiles.Count || to >= cfg.Profiles.Count) return;
        Profile p = cfg.Profiles[from]; cfg.Profiles.RemoveAt(from); cfg.Profiles.Insert(to, p);
        if (pi == from) { pi = to; FillSide(); } else Show(to); // its zone stays chosen
        Dirty();
    }
    // The row's menu, with what cannot be done greyed.
    internal ContextMenuStrip ProfileMenu() {
        bool on = pi >= 0, fixedOne = on && Pr.IsDefault;
        profmenu.Items[0].Enabled = pi > 0; profmenu.Items[1].Enabled = on && pi < cfg.Profiles.Count - 1;
        profmenu.Items[2].Enabled = on; profmenu.Items[3].Enabled = on && !fixedOne;
        profmenu.Items[3].ToolTipText = fixedOne ? "Default cannot be deleted" : "";
        return profmenu;
    }
    void CopyProfile() { Profile p = Pr.Clone(); p.Name += " copy"; p.IsDefault = false; cfg.Profiles.Insert(pi + 1, p); Show(pi + 1); Dirty(); }
    void DeleteProfile() {
        if (pi < 0 || Pr.IsDefault) return;
        if (Pr.Zones.Count > 0 && Msg.Show(this, "Delete the profile \"" + Nm(Pr.Name) + "\" and its zones?", "CornerTap", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        int i = pi; cfg.Profiles.RemoveAt(i); Show(Math.Min(i, cfg.Profiles.Count - 1)); Dirty();
    }
    void SideTip(int row) {
        string text = row >= 0 && row < cfg.Profiles.Count ? Nm(cfg.Profiles[row].Name) + "\n" + Under(cfg.Profiles[row]) : "";
        if (text == sideTip) return;
        sideTip = text; tip.SetToolTip(profs, text);
    }
    void DrawSide(object sender, DrawItemEventArgs e) {
        if (e.Index >= 0 && e.Index < cfg.Profiles.Count) DrawRow(profs, e, Nm(cfg.Profiles[e.Index].Name), Theme.Side);
    }
    void DrawZone(object sender, DrawItemEventArgs e) {
        if (e.Index >= 0 && e.Index < view.Zones.Count) DrawRow(zones, e, Nm(view.Zones[e.Index].Name), Theme.Panel);
    }
    void DrawRow(SideList rowsOf, DrawItemEventArgs e, string text, Color back) {
        int pad = (int)(8 * k); Rectangle r = e.Bounds; bool on = (e.State & DrawItemState.Selected) != 0;
        TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        using (SolidBrush fill = new SolidBrush(on ? Theme.Field : back)) e.Graphics.FillRectangle(fill, r);
        if (on) using (SolidBrush mark = new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(mark, r.X, r.Y, Math.Max(2, pad / 3), r.Height);
        bool system = on && SystemInformation.HighContrast; // Field is the window colour there: show the choice as the system does
        if (system) using (SolidBrush fill = new SolidBrush(SystemColors.Highlight)) e.Graphics.FillRectangle(fill, r);
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(r.X + pad, r.Y, r.Width - pad, r.Height), system ? SystemColors.HighlightText : Theme.Text, flags);
        if ((e.State & DrawItemState.Focus) != 0) ControlPaint.DrawBorder(e.Graphics, r, Theme.Accent, ButtonBorderStyle.Solid);
        rowsOf.DrawDrop(e, Math.Max(2, (int)(2 * k)));
    }
    // For --check: the window as it would be at z times this display's scale.
    internal void Zoom(float z) {
        k *= z; Font = new Font(UiFont.FontFamily, UiFont.Size * z); Scale(new SizeF(z, z));
        live.Text = "A\nA"; live.Height = live.GetPreferredSize(new Size(live.Width, 0)).Height; TrimLive();
        SizeRows(); FillSide(); zones.Items.Clear(); FillZones(); Columns(); MinContent(); PlacePad(); // rows are sized at the new scale, as in the app
    }
    // The live line has room for two lines. Longer text is cut, and the tooltip has all of it.
    internal void Live(string text) { liveFull = text; TrimLive(); }
    void TrimLive() {
        if (liveFull == null) return;
        live.Text = liveFull; int n = liveFull.Length;
        while (n > 0 && live.GetPreferredSize(new Size(live.Width, 0)).Height > live.Height) live.Text = liveFull.Substring(0, --n).TrimEnd() + "...";
        tip.SetToolTip(live, n < liveFull.Length ? liveFull : "");
    }
    internal static void OpenTouchpad() {
        try { Launch.Open("ms-settings:devices-touchpad", ""); }
        catch (Exception x) { if (Launch.Raised) Msg.Show(null, "Could not open the touchpad settings without administrator rights: " + x.Message, "CornerTap", MessageBoxButtons.OK); }
    }
    // Checked only when it is in force: on, and this CornerTap elevated.
    void ShowAdmin() {
        bool was = loading, on = AdminMode.Current.On; loading = true;
        runadmin.Text = on && !Launch.Raised ? "Run as administrator\n(off for now: tick to retry)" : "Run as administrator";
        runadmin.Checked = on && Launch.Raised; loading = was;
    }
    DialogResult Ask(string text, MessageBoxButtons buttons) { using (MsgBox b = new MsgBox(this, text, "CornerTap", buttons)) return Asker(b); }
    // Takes effect at once, not at Save: Windows asks, then CornerTap restarts.
    void AdminClicked(bool want) {
        take();
        if (dirty && (Ask("CornerTap restarts to change this. Save your changes first?", MessageBoxButtons.YesNo) != DialogResult.Yes || !Save())) { ShowAdmin(); return; }
        string why;
        Enabled = false; // Windows may take a moment, and messages go on meanwhile
        try { why = AdminMode.Current.Change(want, StartsUp()) ?? Restart(want); } finally { Enabled = true; }
        if (why != null) Ask(why, MessageBoxButtons.OK);
        ShowAdmin();
    }
    // Runs again on activation, so a change made in Windows settings shows on the way back.
    protected override void OnActivated(EventArgs e) { base.OnActivated(e); Warn(); }
    internal void Warn() {
        HashSet<string> taken = Conflicts.Taken(Read); cfg.Locked = taken.Contains; // for the live line
        // The banner is about the open finger tab only.
        bool amber; string text = Conflicts.Evaluate(cfg, Read, false, out amber, tab), full = Conflicts.Evaluate(cfg, Read, true, out amber, tab);
        string first = text.Split('\n')[0]; // one line here; Details and the tooltip have the rest
        warning.Text = text.Length == 0 || first == Conflicts.Unknown ? first
            : first.StartsWith("Turned off") ? "Some of your gestures are set by Windows. You can disable individual gestures in Windows touchpad settings to control them here without conflict." : "Windows also uses some of your gestures.";
        banner.Visible = text.Length > 0; fullWarning = full;
        tip.SetToolTip(warning, full);
        Sync(); // the rows too: what Windows uses may have changed
        main.SetRow(banner, 1); // while the window is hidden, showing or hiding the banner would leave its row's height as it was
        MinContent();
    }
    Profile Pr { get { return cfg.Profiles[pi]; } }
    Zone Cur { get { return Pr.Zones[view.Sel]; } }
    public static string Nm(string s) { return s.Length == 0 ? "(no name)" : s; }
    void Dirty() { dirty = true; save.Enabled = true; view.Describe(); view.Invalidate(); Warn(); ShowLast(); }
    void Show(int i) {
        loading = true; pi = i; bool on = i >= 0; Profile p = on ? Pr : new Profile();
        FillSide(); bool free = on && !p.IsDefault; // Default can only be copied
        pdup.Enabled = add.Enabled = on; mode.Enabled = title.Enabled = pname.Enabled = pdel.Enabled = free; title.Parent.Enabled = pname.Parent.Enabled = free; /* so that the row hears the mouse over a greyed box */ apps.Enabled = pick.Enabled = free && p.InApps;
        pname.Text = on ? p.Name : ""; mode.SelectedIndex = p.InApps ? 1 : 0; ShowApps(p.Apps); title.Text = p.Title;
        view.Zones = p.Zones; loading = false; Fill(p.Zones.Count > 0 ? 0 : -1);
    }
    void Fill(int i) {
        EndRename(false);
        loading = true; view.Sel = i; FillZones();
        bool on = i >= 0; name.Enabled = zones.Enabled = zmenu.Enabled = on; name.Text = on ? Cur.Name : "";
        bool none = pi < 0, bare = view.Zones.Count == 0; // no profile has no zones either
        emptytext.Text = none ? "Add a profile to start" : "Add a zone to start";
        view.Visible = zoneside.Visible = gesturearea.Visible = !bare; empty.Visible = bare; addfirst.Visible = !none;
        loading = false; view.Describe(); view.Invalidate(); Rows();
        if (ready) MinContent(); // the rows may have appeared or gone
    }
    // The list's rows and its choice. Rows that are already right stay, so the list does not jump.
    void FillZones() {
        if (view.Zones == null) return;
        bool was = loading, same = zones.Items.Count == view.Zones.Count; loading = true;
        for (int n = 0; same && n < view.Zones.Count; n++) same = (string)zones.Items[n] == Nm(view.Zones[n].Name);
        if (!same) {
            int top = zones.TopIndex; zones.BeginUpdate(); zones.Items.Clear();
            foreach (Zone z in view.Zones) zones.Items.Add(Nm(z.Name));
            if (top < zones.Items.Count) zones.TopIndex = top; // first, so that choosing the row can still bring it into view
            zones.EndUpdate();
        }
        zones.SelectedIndex = view.Sel < zones.Items.Count ? view.Sel : -1; zones.Invalidate(); loading = was;
    }
    void ZoneTip(int row) {
        string text = row >= 0 && row < view.Zones.Count ? Nm(view.Zones[row].Name) : "";
        if (text == zoneTip) return;
        zoneTip = text; tip.SetToolTip(zones, text);
    }
    // The one place a zone changes its layer. The moved one is the chosen one afterwards.
    internal void MoveZone(int from, int to) {
        if (pi < 0 || from == to || from < 0 || to < 0 || from >= Pr.Zones.Count || to >= Pr.Zones.Count) return;
        EndRename(false);
        Zone z = Pr.Zones[from]; Pr.Zones.RemoveAt(from); Pr.Zones.Insert(to, z); Fill(to); Dirty();
    }
    // The zone's menu, with what cannot be done greyed.
    internal ContextMenuStrip ZoneMenu() {
        zonemenu.Items[3].Enabled = view.Sel > 0; zonemenu.Items[4].Enabled = view.Sel >= 0 && view.Sel < view.Zones.Count - 1;
        return zonemenu;
    }
    void CopyZone() {
        Zone z = Cur.Clone(); z.Name += " copy"; float w = z.R - z.L, h = z.B - z.T; z.L = Math.Min(1 - w, z.L + .05f); z.R = z.L + w; z.T = Math.Max(0, z.T - .1f); z.B = z.T + h;
        Pr.Zones.Insert(0, z); Fill(0); Dirty();
    }
    void DeleteZone() { int i = view.Sel; Pr.Zones.RemoveAt(i); Fill(Math.Min(i, Pr.Zones.Count - 1)); Dirty(); }
    // The name box lies over the zone's row until Enter or until the focus leaves; Esc brings the old name back.
    internal void RenameZone() {
        if (renaming || view.Sel < 0) return;
        renaming = true; oldName = Cur.Name; dirtyBefore = dirty; zones.SelectedIndex = view.Sel; // brought into view
        PlaceName(); name.Parent.Visible = true; name.Focus(); name.SelectAll();
    }
    void PlaceName() {
        if (!renaming) return;
        Rectangle r = zones.GetItemRectangle(view.Sel);
        name.Parent.SetBounds(r.X, r.Y + Math.Max(0, (r.Height - name.Parent.Height) / 2), r.Width, name.Parent.Height);
    }
    void EndRename(bool restore) {
        if (!renaming) return;
        renaming = false;
        // The box writes the old name back, which is not a change.
        if (restore && name.Text != oldName) { name.Text = oldName; dirty = dirtyBefore; save.Enabled = dirty; }
        name.Parent.Visible = false;
    }
    // The gesture rows. Every valid gesture has one, made once, on the tab of its number of fingers.
    static readonly DeedType[] Kinds = { DeedType.Key, DeedType.Text, DeedType.Open, DeedType.Steps, DeedType.Toggle, DeedType.Popup, DeedType.Scroll };
    static readonly string[] KindNames = { "Key or shortcut...", "Type text...", "Open...", "Steps...", "Toggle...", "Popup...", "Scroll..." };
    static readonly string[] HoldNames = { "Hold left button", "Hold right button", "Hold middle button" };
    static readonly string[] HoldValues = { "left", "right", "middle" };
    const string DragHint = "Drag with the fingers you're holding, or lift all but one for normal pointer speed.";
    // Taps go in the first column; swipes and edges in the second.
    internal static int Column(string id) { return GestureDef.KindOf(id) <= GKind.Roll ? 0 : 1; }
    // A tab for each number of fingers, and on it all of that number's gestures: taps, then swipes and edges. No row ever moves.
    void MakeRows() {
        tabstrip = Grid("tabs", 0, 0, 0, 0, 100);
        // Everything made here stays suspended until Lay(true): laying out at each row added takes seconds.
        list.SuspendLayout(); tabstrip.SuspendLayout();
        for (int i = 0; i < 4; i++) {
            int n = i + 1; RadioButton t = tabs[i] = new Tab(); t.Name = "fingers" + n; t.Text = FingerTab(n); t.Appearance = Appearance.Button;
            t.AutoSize = true; t.Anchor = AnchorStyles.Left; t.Margin = new Padding(3, 0, 0, 3); t.Padding = new Padding(6, 1, 6, 1);
            t.TextAlign = ContentAlignment.MiddleCenter; t.TextImageRelation = TextImageRelation.ImageBeforeText; t.Checked = n == tab;
            t.CheckedChanged += delegate {
                TabColours();
                if (!t.Checked || tab == n) return;
                tab = n; view.Gesture = null; ShowTab(); Warn();
            };
            tabstrip.Controls.Add(t, i, 0);
        }
        reported = Wrap("fingersreported", ""); fingernote = Wrap("help", "Two fingers: a tap replaces right-click in the zone.");
        foreach (WrapLabel note in new WrapLabel[] { reported, fingernote }) { note.AutoSize = false; note.Margin = new Padding(3, 0, 3, 4); list.Controls.Add(note); }
        for (int i = 0; i < 4; i++) {
            pages[i] = new Stack("page" + (i + 1)); pages[i].SuspendLayout(); pages[i].Across = true; pages[i].TabIndex = i + 2; list.Controls.Add(pages[i]);
            for (int side = 0; side < 2; side++) {
                Stack col = columns[i * 2 + side] = new Stack("column" + (i + 1) + "-" + side); col.SuspendLayout(); col.TabIndex = side; pages[i].Controls.Add(col);
                col.Controls.Add(Caption("column-title" + (i + 1) + "-" + side, side == 0 ? "Taps" : "Swipes and edges"));
            }
        }
        for (int f = 1; f <= 4; f++) foreach (GestureDef g in GestureDef.All) if (GestureDef.Fits(g.Kind, f)) {
            string id = f + "-" + g.Name; MakeRow(id);
            Stack to = columns[(f - 1) * 2 + Column(id)]; gestures[id].TabIndex = to.Controls.Count; to.Controls.Add(gestures[id]);
        }
        for (int i = 0; i < 4; i++) pages[i].Visible = i == tab - 1;
        Notes(); tabstrip.ResumeLayout(false);
    }
    void MakeRow(string id) {
        GestureRow r = new GestureRow(); r.SuspendLayout(); r.Id = id; gestures[id] = r;
        r.Name = "gesture-" + id; r.Margin = Padding.Empty; r.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        r.Mark.Name = "mark-" + id;
        r.Mark.Paint += delegate(object s, PaintEventArgs e) { PadView.DrawMark(e.Graphics, r.Mark.ClientRectangle, id, r.Ink); };
        string label = GestureDef.All[GestureDef.Index(id)].Label;
        r.Title = Wrap("gesturename-" + id, id[0] == '1' ? label : id[0] + "-finger " + label.ToLowerInvariant());
        Names(r.Choice, "action-" + id); r.Choice.ConfirmOnly = true; r.Choice.TabIndex = 0;
        r.Choice.Chosen += delegate { Choose(r); };
        Btn(r.Edit, "edit-" + id, "Edit"); r.Edit.TabIndex = 1; r.Edit.AccessibleName = "Edit: " + GestureDef.Full(id);
        r.Edit.Click += delegate { Edit(r.Id, null); };
        r.Warn.Name = "warn-" + id;
        r.Warn.Paint += delegate(object s, PaintEventArgs e) { Triangle(e.Graphics, r.Warn.ClientSize); };
        r.Why = Wrap("why-" + id, ""); r.Title.AutoSize = r.Why.AutoSize = false; // the row gives them their size
        r.Link.Name = "windows-" + id; r.Link.Text = "Set by Windows"; r.Link.AccessibleName = "Set by Windows, touchpad settings: " + GestureDef.Full(id);
        r.Over.Name = "override-" + id; r.Over.Text = "Override"; r.Over.AccessibleName = "Override: " + GestureDef.Full(id);
        r.Undo.Name = "undo-" + id; r.Undo.Text = "Undo override"; r.Undo.AccessibleName = "Undo override: " + GestureDef.Full(id);
        r.Link.TabIndex = 2; r.Over.TabIndex = 3; r.Undo.TabIndex = 4; r.Link.Visible = r.Over.Visible = r.Undo.Visible = false;
        r.Link.LinkClicked += delegate { OpenTouchpad(); };
        r.Over.LinkClicked += delegate { Override(r.Id); };
        r.Undo.LinkClicked += delegate { UndoOverride(r.Id); };
        r.Fixed.Name = "windowsdoes-" + id; r.Fixed.UseMnemonic = false; r.Fixed.AutoSize = false; r.Fixed.AutoEllipsis = true; r.Fixed.Tag = "ellipsis"; r.Fixed.TextAlign = ContentAlignment.MiddleLeft; r.Fixed.Visible = false;
        r.Choice.Items.Add("Nothing");
        for (int i = 0; i < Kinds.Length; i++) if (Deed.Fits(Kinds[i], id)) r.Choice.Items.Add(KindNames[i]);
        if (GestureDef.KindOf(id) == GKind.Hold) r.Choice.Items.AddRange(HoldNames);
        for (int i = 0; i < KeySender.Presets.GetLength(0); i++) { r.Choice.Items.Add(KeySender.Presets[i, 0]); if (KeySender.Presets[i, 0] == "Screenshot") break; }
        r.Controls.AddRange(new Control[] { r.Mark, r.Title, r.Choice, r.Fixed, r.Edit, r.Warn, r.Why, r.Link, r.Over, r.Undo });
        EventHandler picks = delegate { view.Gesture = id; };
        r.Enter += picks; r.Click += picks; r.Mark.Click += picks; r.Title.Click += picks; r.Fixed.Click += picks;
    }
    // Uses a gesture in this zone although Windows has it, once the warning is answered. Kept when the settings are saved.
    void Override(string id) {
        Zone z = placed; if (z == null || z.Override.Contains(id)) return;
        DialogResult answer;
        using (MsgBox box = new MsgBox(this, OverrideWarning, "CornerTap", MessageBoxButtons.YesNoCancel,
                MsgBox.Answer("cancel", "Cancel", DialogResult.Cancel), MsgBox.Answer("proceed", "Proceed Anyway", DialogResult.Yes),
                MsgBox.Answer("open", "Open Windows touchpad settings", DialogResult.No)))
            answer = Asker(box);
        if (answer == DialogResult.No) { Touchpad(); return; }
        if (answer != DialogResult.Yes || placed != z || !z.Override.Add(id)) return;
        Dirty(); gestures[id].Choice.Focus();
    }
    // Gives the gesture back to Windows. The action stays.
    void UndoOverride(string id) {
        if (placed == null || !placed.Override.Remove(id)) return;
        Dirty(); gestures[id].Over.Focus();
    }
    // Sizes that the form's own scaling does not give.
    void SizeRows() {
        Lay(false); WarnMark();
        foreach (GestureRow r in gestures.Values) {
            r.Mark.Size = new Size((int)(34 * k), (int)(24 * k)); r.Mark.Margin = new Padding(0, 0, (int)(6 * k), 0);
            r.Warn.Size = new Size((int)(16 * k), (int)(16 * k));
            r.MarkRoom = (int)(40 * k); r.EditRoom = r.Edit.GetPreferredSize(Size.Empty).Width + r.Edit.Margin.Horizontal;
            r.Margin = new Padding(0, 0, (int)(8 * k), (int)(4 * k));
        }
        Sync(); Lay(true);
    }
    // Holds the rows' layout back while much changes, then lays them out once, from the inside out.
    void Lay(bool on) {
        List<Control> all = new List<Control>(); foreach (GestureRow r in gestures.Values) all.Add(r);
        all.AddRange(columns); all.AddRange(pages); all.Add(list);
        foreach (Control c in all) if (on) c.ResumeLayout(false); else c.SuspendLayout();
        if (on) foreach (Control c in all) c.PerformLayout();
    }
    // The open tab's gestures and notes.
    void ShowTab() {
        Lay(false);
        for (int i = 0; i < 4; i++) pages[i].Visible = i == tab - 1;
        Notes(); Lay(true);
        rows.AutoScrollPosition = Point.Empty;
    }
    void Notes() {
        fingernote.Visible = tab == 2;
        reported.Visible = Pad.MaxContacts > 0 && tab > Pad.MaxContacts;
    }
    // The warning triangle on a tab, at the size of this screen and in the colours of now.
    void WarnMark() {
        Bitmap old = warnmark; int side = (int)(14 * k);
        warnmark = new Bitmap(side, side);
        using (Graphics g = Graphics.FromImage(warnmark)) Triangle(g, warnmark.Size);
        foreach (RadioButton t in tabs) t.Image = null; // Sync puts the new one on
        if (old != null) old.Dispose();
    }
    void TabColours() {
        foreach (RadioButton t in tabs) {
            if (SystemInformation.HighContrast) { t.FlatStyle = FlatStyle.Standard; t.BackColor = t.ForeColor = Color.Empty; t.UseVisualStyleBackColor = true; continue; }
            t.FlatStyle = FlatStyle.Flat; t.FlatAppearance.BorderColor = t.Checked ? Theme.Accent : Theme.Border;
            t.FlatAppearance.CheckedBackColor = Theme.Field; t.BackColor = t.Checked ? Theme.Field : Theme.Window; t.ForeColor = Theme.Text;
        }
    }
    // The rows of the selected zone.
    void Rows() {
        if (!ready) return;
        Zone z = view.Sel >= 0 ? Cur : null;
        Lay(false); // one layout for both
        bool other = z != placed; // another zone's rows are read from the top
        if (other) { placed = z; view.Gesture = null; }
        Sync();
        Lay(true);
        if (other) rows.AutoScrollPosition = Point.Empty;
    }
    // What each row shows. Nothing is made or moved here, so the focus stays where it is.
    void Sync() {
        if (!ready || placed == null) return;
        bool held = false; Dictionary<string, object> known = new Dictionary<string, object>();
        Func<string, object> read = delegate(string name) { object v; if (!known.TryGetValue(name, out v)) known[name] = v = Read(name); return v; };
        reported.Text = "This trackpad reports up to " + Pad.MaxContacts + " fingers."; Notes();
        foreach (GestureRow r in gestures.Values) {
            Deed set; placed.Act.TryGetValue(r.Id, out set);
            string blocker = Conflicts.Blocker(r.Id, read), edge = placed.Warning(r.Id);
            bool over = blocker != null && placed.Override.Contains(r.Id), locked = blocker != null && !over;
            string does = locked ? Conflicts.Does(r.Id, read) : null;
            string state = (set == null ? "" : set.Type + "\n" + set.Value + "\n" + set.Label() + "\n" + set.Details()) + "\n\n" + blocker + "\n" + does + "\n" + edge + "\n" + over;
            if (state == r.State) continue;
            if (!held) { held = true; Lay(false); }
            r.State = r.Choice.DroppedDown ? null : state; Updated++;
            string why = !locked ? edge : edge == null ? "Set by Windows" : edge + ". Set by Windows";
            string said = locked ? "This gesture is controlled by Windows. To use it here, " + Conflicts.Fix(r.Id, read) + " in Windows touchpad settings." : over ? "Windows also uses this gesture." : "";
            if (locked && set != null) said += "\nYour own action, " + set.Label() + ", is kept.";
            bool off = locked || (set == null && edge != null);
            r.Title.ForeColor = off ? Theme.Greyed : Theme.Text;
            r.Choice.Enabled = !locked && (set != null || edge == null);
            r.Choice.Visible = !locked; r.Fixed.Visible = locked;
            r.Fixed.Text = does ?? ""; r.Fixed.ForeColor = Theme.Greyed;
            r.Fixed.AccessibleName = locked ? GestureDef.Full(r.Id) + ": " + does + ", set by Windows" : "";
            int at = -1;
            if (set == null) at = 0;
            else if (set.Type == DeedType.Key) { at = Preset(set.Value); at = at < 0 ? r.Choice.Items.IndexOf(KindNames[0]) : r.Choice.Items.IndexOf(KeySender.Presets[at, 0]); }
            else if (set.Type == DeedType.HoldButton) { int h = Array.IndexOf(HoldValues, set.Value); if (h >= 0) at = r.Choice.Items.IndexOf(HoldNames[h]); }
            else { int t = Array.IndexOf(Kinds, set.Type); if (t >= 0) at = r.Choice.Items.IndexOf(KindNames[t]); }
            if (!r.Choice.DroppedDown) r.Choice.SelectedIndex = at;
            r.Choice.Shows = set == null ? "Nothing" : set.Label();
            // Every part of the row, as a disabled drop-down shows none of its own.
            foreach (Control part in new Control[] { r, r.Mark, r.Title, r.Fixed, r.Edit, r.Warn, r.Why, r.Link, r.Over, r.Undo }) tip.SetToolTip(part, said);
            tip.SetToolTip(r.Choice, locked || set == null ? said : said.Length == 0 ? set.Details() : set.Details() + "\n" + said);
            r.Choice.AccessibleName = GestureDef.Full(r.Id); 
            string painted = r.Choice.Shows; // read out too, when the chosen entry does not say it
            r.Choice.AccessibleDescription = at >= 0 && (string)r.Choice.Items[at] == painted ? why ?? "" : why == null ? painted : painted + ". " + why;
            r.Edit.Visible = !locked && set != null && !Listed(r.Id, set);
            // Under the row: why it cannot run, or how to drag with several fingers.
            string under = edge ?? (!locked && set != null && set.Type == DeedType.HoldButton && r.Id[0] != '1' ? DragHint : null);
            r.Why.Text = under ?? ""; r.Why.Visible = under != null; r.Why.ForeColor = Theme.Secondary;
            r.Link.Visible = r.Over.Visible = locked; r.Undo.Visible = over;
            r.Warn.Visible = set != null && why != null;
            r.Reason = set != null ? why : null;
            r.Ink = off ? Theme.Greyed : set != null ? Theme.Accent : Theme.Secondary; r.Mark.Invalidate(); r.Warn.Invalidate();
        }
        if (held) Lay(true);
        Tabs();
    }
    // Each tab says how many of its gestures the zone has set, and warns if one of those rows does.
    void Tabs() {
        for (int f = 1; f <= 4; f++) {
            int count = 0; List<string> why = new List<string>();
            foreach (GestureDef g in GestureDef.All) {
                string id = f + "-" + g.Name; if (!GestureDef.Fits(g.Kind, f) || !placed.Act.ContainsKey(id)) continue;
                count++; string reason = gestures[id].Reason; if (reason != null) why.Add(GestureDef.Full(id) + ": " + reason);
            }
            RadioButton t = tabs[f - 1]; string text = FingerTab(f) + (count > 0 ? " (" + count + ")" : ""), said = string.Join("\n", why.ToArray());
            Image show = why.Count > 0 ? warnmark : null;
            if (t.Text != text) t.Text = text;
            if (t.Image != show) t.Image = show;
            if (tip.GetToolTip(t) != said) tip.SetToolTip(t, said);
            t.AccessibleDescription = said;
        }
    }
    static string FingerTab(int f) { return f == 1 ? "1 finger" : f + " fingers"; }
    // The preset that sends these keys, or -1. F13 to F24 are not listed.
    static int Preset(string keys) {
        for (int i = 0; i < KeySender.Presets.GetLength(0); i++) { if (KeySender.Presets[i, 1] == keys) return i; if (KeySender.Presets[i, 0] == "Screenshot") break; }
        return -1;
    }
    // True if the drop-down has this very action as an entry, so there is nothing to edit.
    static bool Listed(string id, Deed d) {
        if (d.Type == DeedType.Key) return Preset(d.Value) >= 0;
        return d.Type == DeedType.HoldButton && GestureDef.KindOf(id) == GKind.Hold;
    }
    // A drop-down entry was picked.
    void Choose(GestureRow r) {
        string pick = r.Choice.SelectedItem as string; Zone z = placed; if (pick == null || z == null) return;
        r.State = null; // the drop-down now shows the pick, so the row is drawn again whatever comes of it
        int type = Array.IndexOf(KindNames, pick), hold = Array.IndexOf(HoldNames, pick);
        if (type >= 0) { Edit(r.Id, Kinds[type]); return; }
        Deed had, now = null; z.Act.TryGetValue(r.Id, out had);
        if (hold >= 0) { now = new Deed(); now.Type = DeedType.HoldButton; now.Value = HoldValues[hold]; }
        else for (int i = 0; i < KeySender.Presets.GetLength(0); i++) if (KeySender.Presets[i, 0] == pick) now = Deed.Key(KeySender.Presets[i, 1]);
        if (now == null) { if (z.Act.Remove(r.Id) | z.Override.Remove(r.Id)) Dirty(); } // Nothing also ends an override
        else if (had == null || had.Type != now.Type || had.Value != now.Value) { z.Act[r.Id] = now; Dirty(); }
        Sync();
    }
    // The action dialog for one gesture. Cancel changes nothing.
    void Edit(string id, DeedType? start) {
        Zone z = placed; if (z == null) return;
        string moved = null;
        using (ActionDialog d = new ActionDialog(z, id, Read)) {
            if (start != null) d.StartAt(start.Value);
            if (Editor(d) != DialogResult.OK) { Sync(); return; } // the drop-down goes back
            if (d.Id != id) { z.Act.Remove(id); z.Override.Remove(id); moved = d.Id; }
            z.Act[d.Id] = d.Result;
        }
        Dirty();
        if (moved != null) Reveal(moved);
    }
    // Goes to the row the editor moved the action to, on its tab.
    void Reveal(string id) {
        GestureRow r = gestures[id];
        tabs[id[0] - '1'].Checked = true;
        view.Gesture = id; rows.ScrollControlIntoView(r); content.ScrollControlIntoView(r); r.Choice.Focus();
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) { return Press(keyData) || base.ProcessCmdKey(ref msg, keyData); }
    // Ctrl+Tab and Ctrl+Shift+Tab go round the gesture tabs from anywhere on the profile page. True if the key was that.
    internal bool Press(Keys key) {
        if (key != (Keys.Control | Keys.Tab) && key != (Keys.Control | Keys.Shift | Keys.Tab)) return false;
        if (!Clipped.Shown(content) || !Clipped.Shown(gesturearea)) return false;
        bool inside = list.ContainsFocus || tabstrip.ContainsFocus; // the focus would be left on a hidden row
        RadioButton to = tabs[(tab - 1 + ((key & Keys.Shift) != 0 ? 3 : 1)) % 4]; to.Checked = true;
        if (inside) to.Focus();
        return true;
    }
    void PickApp() {
        using (AppPicker d = new AppPicker(Pr.Apps, AppPicker.Running(), cfg)) {
            if (Picker(d) != DialogResult.OK || d.Result == Pr.Apps) return;
            Pr.Apps = d.Result; ShowApps(Pr.Apps);
            string app = d.First;
            if (pname.Text == Fresh && app != null) pname.Text = char.ToUpperInvariant(app[0]) + app.Substring(1);
            FillSide(); Dirty();
        }
    }
    // In administrator mode the task's sign-in trigger takes the place of the Run entry.
    static bool StartsUp() { AdminMode m = AdminMode.Current; return m.On ? m.Signin : m.RunEntry() != null; }
    // Brings up the first profile that still lacks its app, ready to choose one.
    internal Profile NeedsApp() {
        foreach (Profile p in cfg.Profiles) if (p.InApps && Profile.Blank(p.Apps)) {
            Show(cfg.Profiles.IndexOf(p)); Page(false); ActiveControl = pick; return p;
        }
        return null;
    }
    internal bool Save() {
        take();
        Profile lacks = NeedsApp();
        if (lacks != null) { Msg.Show(this, "\"" + Nm(lacks.Name) + "\" needs an app, or set it to Everywhere.", "CornerTap", MessageBoxButtons.OK); return false; }
        try { cfg.Save(ini); }
        catch (Exception x) { Msg.Show(this, "Could not save: " + x.Message, "CornerTap", MessageBoxButtons.OK); return false; }
        saved(cfg.Clone()); dirty = false; save.Enabled = false; Live("Saved. Your changes are active now.");
        // The settings are saved and in use by now, so a failure here is told on its own.
        try {
            if (startup.Checked != StartsUp()) {
                if (!AdminMode.Current.On) AdminMode.Current.SetRunEntry(startup.Checked ? "\"" + Application.ExecutablePath + "\"" : null);
                else {
                    string why = AdminMode.Current.Change(true, startup.Checked);
                    if (why != null) { loading = true; startup.Checked = StartsUp(); loading = false; Msg.Show(this, "Your settings are saved, but starting at sign-in could not be changed. " + why, "CornerTap", MessageBoxButtons.OK); }
                }
            }
        } catch (Exception x) { Msg.Show(this, "Your settings are saved, but starting at sign-in could not be changed: " + x.Message, "CornerTap", MessageBoxButtons.OK); }
        return true;
    }
    public void Touch() { view.Invalidate(); }
    // The live line has its own sequencer for the profile being edited, so it waits as the app does.
    bool Edited(Profile p) { return pi >= 0 && p == Pr; }
    void Listen() {
        seq.Cfg = cfg; seq.Ok = Edited; seq.Run = Gesture; seq.Send = delegate { };
        wait.Interval = 15; wait.Tick += delegate { seq.Tick(App.Now, IntPtr.Zero); wait.Enabled = seq.Waiting; };
        FormClosed += delegate { wait.Dispose(); };
    }
    public void TouchStart(long now) { seq.Start(now, IntPtr.Zero); }
    public void Watch(Recognizer q, long now) { seq.Watch(q, now, IntPtr.Zero); wait.Enabled = seq.Waiting; }
    public void Held(Recognizer q) { seq.Hold(q.MaxFingers + "-hold", q.SX, q.SY, q.Cursor0, IntPtr.Zero); }
    public void TouchEnd(Recognizer q, long now) {
        Last(q, now);
        bool hold = cfg.Find(q.MaxFingers + "-hold", q.SX, q.SY, Edited) != null;
        string[] g = q.Finish(now, cfg, hold, delegate(string id) { return cfg.Find(id, q.SX, q.SY, Edited) != null; });
        seq.Result(g, q.SX, q.SY, q.Cursor0, now, IntPtr.Zero);
        wait.Enabled = seq.Waiting;
    }
    void Gesture(string g, string id, Zone z, Point cursor) {
        if (pi < 0) return;
        string n = GestureDef.Full(g); Deed d = null; if (z != null) z.Act.TryGetValue(id, out d); // may have been edited while waiting
        if (d != null && id != g) n += ", used as " + GestureDef.All[GestureDef.Index(id)].Label.ToLowerInvariant();
        Live("Last gesture: " + n + (d == null ? " (no action here in this profile)" : "  \u2192  " + (d.Type == DeedType.Key ? d.Label() : Deed.Cut(d.Label(), 120))));
    }
}

class App : Form {
    [StructLayout(LayoutKind.Sequential)] struct RID { public ushort page, usage; public uint flags; public IntPtr hwnd; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RID[] d, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint hdr);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

    Dictionary<IntPtr, Pad> pads = new Dictionary<IntPtr, Pad>();
    Config cfg; string ini; NotifyIcon tray; ToolStripMenuItem on; HookProc proc; IntPtr hook; SettingsForm ui; Func<Profile, bool> active;
    ClickGate gate = new ClickGate(); long wheelUntil;
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll")] static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int needed);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    static App live; // for the handlers that must let go of a held button
    ButtonHold hold; Recognizer holder; // holder: the touch whose hold is running its action
    HashSet<int> holdUps = new HashSet<int>(); // ups of the real presses blocked while a button was held
    Sequencer seq = new Sequencer(); System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Runner runner = new Runner();
    ScrollHost scroll = new ScrollHost();
    HashSet<string> taken; System.Windows.Forms.Timer look = new System.Windows.Forms.Timer(); // what Windows has
    GestureLog gestures; bool lifting; string ran; // lifting: a touch is ending, and ran takes what its own gesture did
    public static long Now { get { return System.Diagnostics.Stopwatch.GetTimestamp() * 1000 / System.Diagnostics.Stopwatch.Frequency; } }

    public App(string iniPath) {
        ini = iniPath; cfg = Config.Load(ini); active = delegate(Profile p) { return Front.Mine ? p.IsDefault : Front.Active(p); }; OwnWindow(cfg);
        // What Windows has is read once a second, so the hook never waits for the registry.
        taken = Conflicts.Taken(Conflicts.Read); cfg.Locked = Taken;
        look.Interval = 1000; look.Tick += delegate { taken = Conflicts.Taken(Conflicts.Read); }; look.Start();
        gestures = new GestureLog(Path.Combine(Path.GetDirectoryName(ini), "CornerTap.log")); ApplyLog();
        hold = new ButtonHold(
            delegate(string b, bool down) { if (down) KeySender.Press(KeyName(b)); else KeySender.LetGo(KeyName(b)); },
            delegate(string b) { return ButtonIsDown(b); },
            delegate(string why) { gestures.Add("-> released " + hold.Button + " button: " + why); });
        live = this;
        scroll.Bar = delegate(Scroller s) { foreach (Pad p in pads.Values) if (p.Rec.Active.Count > 0) s.Bar(p.Rec); };
        ShowInTaskbar = false; FormBorderStyle = FormBorderStyle.FixedToolWindow; Text = "CornerTap"; Icon = AppIcon.Window;
        on = new ToolStripMenuItem("Enabled"); on.Checked = true; on.CheckOnClick = true;
        ContextMenuStrip m = new ContextMenuStrip(); m.Items.Add("Settings", null, delegate { ShowSettings(); }); m.Items.Add(on);
        m.Items.Add("Exit", null, delegate { Application.Exit(); });
        tray = new NotifyIcon(); tray.Icon = AppIcon.Tray; tray.Text = "CornerTap"; tray.ContextMenuStrip = m; tray.Visible = true; tray.DoubleClick += delegate { ShowSettings(); };
        RID r = new RID(); r.page = 0x0D; r.usage = 5; r.flags = 0x100; r.hwnd = Handle;
        if (!RegisterRawInputDevices(new RID[] { r }, 1, (uint)Marshal.SizeOf(typeof(RID)))) throw new Exception("Could not listen to the trackpad.");
        proc = Hook; hook = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0);
        // A held button is let go when the user leaves the desktop or the PC sleeps. These are raised on this thread.
        Microsoft.Win32.SessionSwitchEventHandler left = delegate(object s, Microsoft.Win32.SessionSwitchEventArgs e) { if (Leaves(e.Reason)) LetGoHeld("session left"); };
        Microsoft.Win32.SessionEndingEventHandler ending = delegate { LetGoHeld("session ending"); };
        Microsoft.Win32.PowerModeChangedEventHandler power = delegate(object s, Microsoft.Win32.PowerModeChangedEventArgs e) { if (e.Mode == Microsoft.Win32.PowerModes.Suspend) LetGoHeld("sleep"); };
        Microsoft.Win32.SystemEvents.SessionSwitch += left; Microsoft.Win32.SystemEvents.SessionEnding += ending; Microsoft.Win32.SystemEvents.PowerModeChanged += power;
        Application.ApplicationExit += delegate {
            try { LetGoHeld("exit"); hold.LastTry(); ClosePopup(); runner.Stop(); seq.Cancel(); }
            finally {
                Microsoft.Win32.SystemEvents.SessionSwitch -= left; Microsoft.Win32.SystemEvents.SessionEnding -= ending; Microsoft.Win32.SystemEvents.PowerModeChanged -= power;
                KeySender.Flush(1000); UnhookWindowsHookEx(hook); tray.Visible = false; gestures.Flush();
            }
        };
        seq.Cfg = cfg; seq.Ok = active; seq.Run = Ran; seq.Send = SendClick;
        runner.Window = delegate { return Front.Window; }; runner.Chunk = KeySender.Type; runner.Open = OpenTarget; runner.Sleep = Thread.Sleep;
        runner.Keys = delegate(string keys, Point p) { if (KeySender.Clicks(keys)) SendAt(p, keys); else KeySender.Send(keys); };
        on.CheckedChanged += delegate { if (!on.Checked) { LetGoHeld("switched off"); ClosePopup(); runner.Stop(); seq.Cancel(); } };
        timer.Interval = 15; timer.Tick += delegate { try { Waits(); } catch (Exception) { } };
    }
    bool Taken(string id) { return taken.Contains(id); }
    protected override void SetVisibleCore(bool v) { base.SetVisibleCore(false); }
    void ShowSettings() {
        if (ui != null) { ui.Show(); ui.Restore(); ui.Activate(); return; }
        Opening.While(delegate {
            ui = new SettingsForm(cfg, ini, pads, delegate(Config c) { LetGoHeld("settings saved"); ClosePopup(); runner.Stop(); runner.Forget(); seq.Cancel(); c.Locked = Taken; OwnWindow(c); cfg = seq.Cfg = c; ApplyLog(); }, OpenLog);
            ui.FormClosed += delegate { ui = null; };
            ui.Restart = Restart;
            ui.Show(); ui.Restore(); ui.Activate(); ui.Refresh();
        });
    }
    void OpenLog() {
        try {
            gestures.Flush();
            string path = Path.Combine(Path.GetDirectoryName(ini), "CornerTap.log");
            if (!File.Exists(path)) AsUser.Do(delegate { File.WriteAllText(path, ""); });
            try { Launch.Open(path, ""); } catch (Exception) { Launch.Open("notepad.exe", "\"" + path + "\""); }
        } catch (Exception x) { Msg.Show(ui, "Could not open the log: " + x.Message, "CornerTap", MessageBoxButtons.OK); }
    }

    // ---- one instance, and the restart into or out of administrator mode ----
    const string Instance = "CornerTapSingleInstance";
    static Mutex single;
    // False if another CornerTap has it. An elevated one's cannot be opened from here.
    static bool Claim() {
        try {
            bool first; Mutex m = new Mutex(true, Instance, out first);
            if (!first) { m.Dispose(); return false; }
            single = m; return true;
        } catch (UnauthorizedAccessException) { return false; }
    }
    static void Unclaim() { if (single == null) return; single.ReleaseMutex(); single.Dispose(); single = null; }
    static bool Appears() {
        for (int i = 0; i < 100; i++) {
            try { Mutex.OpenExisting(Instance).Dispose(); return true; }
            catch (UnauthorizedAccessException) { return true; }
            catch (WaitHandleCannotBeOpenedException) { Thread.Sleep(100); }
        }
        return false;
    }
    static string Reopen(string ini) { return Path.Combine(Path.GetDirectoryName(ini), "settings.open"); }
    // Starts the task's elevated copy in our place. False, still holding the mutex, if it did not come up.
    static bool HandOff(AdminMode mode) {
        Unclaim();
        if (mode.Start() && Appears()) return true;
        Claim(); return false;
    }
    // After the administrator box. Null, or why the restart did not happen.
    string Restart(bool on) {
        AdminMode mode = AdminMode.Current;
        if (on) {
            try { AsUser.Do(delegate { File.WriteAllText(Reopen(ini), ""); }); } catch (Exception) { }
            if (!HandOff(mode)) {
                try { AsUser.Do(delegate { File.Delete(Reopen(ini)); }); } catch (Exception) { }
                return "It is set up, but CornerTap could not be restarted as administrator. Exit it and start it again.";
            }
        } else {
            if (!Launch.Raised) return null; // already running as the user
            Unclaim();
            try {
                if (mode.Was == null || !File.Exists(mode.Was)) throw new Exception("the program you installed is no longer there.");
                Launch.Open(mode.Was, "--settings");
            } catch (Exception x) {
                Msg.Show(ui, "Administrator mode is off and CornerTap now closes. Start it again yourself: " + x.Message, "CornerTap", MessageBoxButtons.OK);
            }
        }
        BeginInvoke((MethodInvoker)delegate { Application.Exit(); });
        return null;
    }
    // What a start has to do before there is an app: false if this process is done. note: what to tell the user.
    static bool Arrive(AdminMode mode, out string note) {
        note = null;
        AdminMode.Begin plan = mode.Plan(Launch.Raised);
        if (plan == AdminMode.Begin.Update) { // a newer build: the copy is replaced, or this one runs as the user
            note = mode.Change(true, mode.Signin);
            if (note != null) note = "Running without administrator rights: its administrator copy was not updated. " + note;
            else plan = AdminMode.Begin.HandOff;
        }
        if (plan == AdminMode.Begin.HandOff) {
            if (HandOff(mode)) return false;
            note = "Could not start as administrator, so CornerTap runs without those rights. Untick and tick the box in Settings to set it up again.";
        }
        if (plan == AdminMode.Begin.Stale) { // the user's exe asks to update this copy
            Unclaim();
            for (int i = 0; ; i++)
                try { Launch.Open(mode.Origin, ""); return false; }
                catch (Exception x) {
                    if (i < 20) { Thread.Sleep(500); continue; } // at sign-in the desktop may not be there yet
                    note = "This is an older copy, running as administrator. The newer one could not be started: " + x.Message; break;
                }
            return Claim();
        }
        return single != null;
    }
    void Note(string text) { tray.ShowBalloonTip(10000, "CornerTap", text, ToolTipIcon.Warning); }
    // Ends a scroll and lets go of a button a hold keeps down. Safe to call at any time.
    static void LetGoHeld(string cause) {
        try { if (live != null) live.scroll.Stop(); } catch (Exception) { }
        try { if (live != null) live.hold.Release(cause); } catch (Exception) { }
    }
    static string KeyName(string button) { return button == "right" ? "RButton" : button == "middle" ? "MButton" : "LButton"; }
    // Null when it cannot be told: on the lock and UAC screens, and with an elevated window in
    // front, Windows drops the up and can report the button as up. Not for the mouse hook.
    static bool? ButtonIsDown(string button) {
        IntPtr desktop = OpenInputDesktop(0, false, 1); // 1: DESKTOP_READOBJECTS
        if (desktop != IntPtr.Zero) CloseDesktop(desktop);
        uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); // pid 0 without a window: cannot be queried
        bool canTell = desktop != IntPtr.Zero && !OutOfReach(selfElevated, Elevated(pid));
        return IsDown(canTell, GetAsyncKeyState(button == "right" ? 2 : button == "middle" ? 4 : 1));
    }
    static readonly bool selfElevated = Elevated((uint)System.Diagnostics.Process.GetCurrentProcess().Id) == true;
    // Null if it cannot be queried.
    internal static bool? Elevated(uint pid) {
        IntPtr process = OpenProcess(0x1000, false, pid), token; // 0x1000: PROCESS_QUERY_LIMITED_INFORMATION
        if (process == IntPtr.Zero) return null;
        try {
            if (!OpenProcessToken(process, 8, out token)) return null; // 8: TOKEN_QUERY
            try { int value, size; return GetTokenInformation(token, 20, out value, 4, out size) ? value != 0 : (bool?)null; } // 20: TokenElevation
            finally { CloseHandle(token); }
        } finally { CloseHandle(process); }
    }
    // Whether our input may not reach a window of a process this elevated.
    static bool OutOfReach(bool self, bool? other) { return !self && other != false; }
    static bool? IsDown(bool canTell, short state) { return canTell ? state < 0 : (bool?)null; }
    static bool Leaves(Microsoft.Win32.SessionSwitchReason r) {
        return r == Microsoft.Win32.SessionSwitchReason.SessionLock || r == Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect
            || r == Microsoft.Win32.SessionSwitchReason.RemoteDisconnect || r == Microsoft.Win32.SessionSwitchReason.SessionLogoff;
    }
    // Null once the button is down, or why the hold was not started.
    static string StartHold(bool running, Func<bool> begin) {
        return running ? "another action still running" : begin() ? null : "mouse button not released yet";
    }
    // The physical button, as we send and read it. The hook's messages come with swapped buttons applied.
    static string Pressed(int msg, bool swapped) {
        return msg == 0x201 ? (swapped ? "right" : "left") : msg == 0x204 ? (swapped ? "left" : "right") : msg == 0x207 ? "middle" : msg == 0x20B ? "side" : null;
    }
    // What the hook does with a real mouse event because of a hold. Block and Take swallow it, Pass and
    // Yield let it through; Take and Yield also report the press. pending: the button not yet confirmed up.
    enum OnHeld { Usual, Pass, Block, Take, Yield }
    static OnHeld WhileHeld(int msg, bool down, string pending, bool swapped) {
        string pressed = Pressed(msg, swapped);
        if (!down) return pressed != null && pressed == pending ? OnHeld.Yield : OnHeld.Usual;
        if (msg == 0x200) return OnHeld.Pass;
        if (msg == 0x20A || msg == 0x20E) return OnHeld.Block;
        return pressed != null ? OnHeld.Take : OnHeld.Usual;
    }
    // Blocks the click, pointer movement or scrolling Windows would otherwise make from a zone gesture.
    IntPtr Hook(int code, IntPtr w, IntPtr l) {
        // MSLLHOOKSTRUCT.dwExtraInfo follows a point and three 32-bit fields.
        bool ours = code >= 0 && Marshal.ReadIntPtr(l, IntPtr.Size == 8 ? 24 : 20) == KeySender.Tag;
        if (ours) {
            int msg = (int)w;
            if ((msg == 0x201 || msg == 0x204 || msg == 0x207) && gate.Overtaken(msg)) {
                string button = msg == 0x201 ? "LButton" : msg == 0x204 ? "RButton" : "MButton";
                BeginInvoke((MethodInvoker)delegate { KeySender.LetGo(button); });
            }
        } else if (code >= 0) {
            int msg = (int)w; long t = Now;
            if (holdUps.Remove(msg)) return (IntPtr)1;
            if (msg == 0x201 || msg == 0x204 || msg == 0x207 || msg == 0x20B) { // a real button ends a scroll or a coast
                scroll.Halted = true;
                BeginInvoke((MethodInvoker)delegate { scroll.Do(null); });
            }
            bool swapped = GetSystemMetrics(23) != 0; // 23: SM_SWAPBUTTON
            OnHeld held = WhileHeld(msg, hold.Down, hold.Pending, swapped); // even while switched off
            if (held == OnHeld.Pass) return CallNextHookEx(hook, code, w, l);
            if (held == OnHeld.Block) return (IntPtr)1;
            string pressed = Pressed(msg, swapped);
            if (pressed != null) holdUps.Remove(msg + 1); // its last up never came
            if (held == OnHeld.Take || held == OnHeld.Yield) {
                bool passed = held == OnHeld.Yield;
                BeginInvoke((MethodInvoker)delegate { hold.RealPress(pressed, passed); }); // never send from the hook
                foreach (Pad p in pads.Values) p.Rec.CancelHold();
                if (!passed) { holdUps.Add(msg + 1); return (IntPtr)1; }
                gate.Let(msg);
                ClickedAt();
            } else if (!on.Checked) {
            } else if (scroll.Following && !scroll.Halted && (msg == 0x200 || msg == 0x20A || msg == 0x20E)) { return (IntPtr)1;
            } else if (msg == 0x200) { foreach (Pad p in pads.Values) if (p.Rec.Holding(t) || p.Rec.MaybeSwipe(cfg, 1, t, active)) return (IntPtr)1; }
            else if (msg == 0x20A || msg == 0x20E) {
                if (t < wheelUntil) return (IntPtr)1;
                foreach (Pad p in pads.Values) if (p.Rec.Holding(t) || p.Rec.MaybeSwipe(cfg, 2, t, active)) return (IntPtr)1;
            } else if (msg == 0x201 || msg == 0x204 || msg == 0x207) {
                bool eat = false, keep = false;
                foreach (Pad p in pads.Values) {
                    Recognizer q = p.Rec;
                    if (q.Holding(t)) eat = true;
                    if (q.Used || q.Active.Count == 0) continue;
                    string roll = q.Roll(t, cfg); // may last longer than a tap
                    if (roll != null && cfg.Find(roll, q.SX, q.SY, active) != null) { eat = true; continue; }
                    if (t - q.Start > cfg.Of(q.MaxFingers).Tap) continue;
                    if (cfg.Find(q.MaxFingers + "-tap", q.SX, q.SY, active) != null) eat = true;
                    else if (cfg.Find(q.MaxFingers + "-double", q.SX, q.SY, active) != null) keep = true;
                }
                // Where only a double tap is set, the click is kept in case no second tap follows.
                if (!eat && popup == null && (keep || seq.KeepsNext)) {
                    Point at; GetCursorPos(out at); seq.Keep(gate.Keep(msg, at), keep);
                    foreach (Pad p in pads.Values) p.Rec.CancelHold();
                    return (IntPtr)1;
                }
                if (gate.Down(msg, t, eat)) return (IntPtr)1;
                foreach (Pad p in pads.Values) p.Rec.CancelHold();
                ClickedAt();
            } else if ((msg == 0x202 || msg == 0x205 || msg == 0x208) && gate.Up(msg)) return (IntPtr)1;
            else if (msg == 0x20B) ClickedAt(); // the side buttons
        }
        return CallNextHookEx(hook, code, w, l);
    }
    // A button went down and is not blocked. Outside the popup it closes it, and goes on to its target.
    void ClickedAt() {
        ActionPopup open = popup; if (open == null) return;
        Point at; // not the hook's point: that is per monitor, the popup's bounds are not
        if (GetCursorPos(out at) && open.Outside(at))
            BeginInvoke((MethodInvoker)delegate { if (open == popup) ClosePopup(); }); // never delay the hook
    }
    ActionPopup popup;
    void ClosePopup() { if (popup != null) popup.Close(); }
    void OpenPopup(Deed d, Point at) {
        if (d.Kids.Count == 0 || runner.Busy) return;
        scroll.Stop();
        ActionPopup p = null;
        p = new ActionPopup(d, Front.Window, delegate(Deed choice) {
            Picked(choice, p.Under, at, delegate(Point to) { SetCursorPos(to.X, to.Y); }, delegate(Deed c, IntPtr w, Point point) { runner.Start(c, w, point); });
        });
        p.FormClosed += delegate { if (popup == p) popup = null; };
        foreach (Pad pad in pads.Values) pad.Rec.UseUp();
        popup = p;
        try { p.ShowAt(at); }
        catch { popup = null; p.Dispose(); throw; } // or zones would stay paused until a restart
    }
    // A click goes where the gesture was made, not on the popup's row, so the pointer is moved back first.
    static void Picked(Deed choice, IntPtr under, Point at, Action<Point> move, Action<Deed, IntPtr, Point> start) {
        if (choice.Type == DeedType.Key && KeySender.Clicks(choice.Value)) move(at);
        start(choice, under, at);
    }
    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x00FF) { try { Raw(m.LParam); } catch (Exception) { } }
        base.WndProc(ref m);
    }
    void Raw(IntPtr h) {
        uint hdr = (uint)(8 + 2 * IntPtr.Size), n = 0;
        GetRawInputData(h, 0x10000003, null, ref n, hdr); if (n == 0) return;
        byte[] d = new byte[n]; if (GetRawInputData(h, 0x10000003, d, ref n, hdr) != n) return;
        if (BitConverter.ToUInt32(d, 0) != 2) return;
        IntPtr dev = IntPtr.Size == 8 ? (IntPtr)BitConverter.ToInt64(d, 8) : (IntPtr)BitConverter.ToInt32(d, 8);
        Pad p; if (!pads.TryGetValue(dev, out p)) { p = new Pad(dev); pads[dev] = p; }
        if (!p.Valid) return;
        int size = BitConverter.ToInt32(d, (int)hdr), count = BitConverter.ToInt32(d, (int)hdr + 4);
        for (int i = 0; i < count; i++) {
            byte[] r = new byte[size]; Buffer.BlockCopy(d, (int)hdr + 8 + i * size, r, 0, size);
            long t = Now; bool lost = p.Rec.Expire(t); // its lift report never came
            // Fingers resting while a button is held or a scroll goes on may only have gone quiet, so that touch is not ended yet.
            bool keep = lost && ((hold.Down && hold.Owner == p.Rec) || (scroll.Following && scroll.Owner == p.Rec));
            if (lost && !keep) { scroll.Do(delegate(Scroller s) { s.Stop(); }); Done(p.Rec, t); }
            bool was = p.Rec.Active.Count > 0; long start = p.Rec.Start; p.Report(r, t);
            Point by = hold.After(p.Rec, t, hold.Down && hold.Owner == p.Rec ? KeySender.DragWidth() : 0);
            if (by != Point.Empty) KeySender.Move(by); // tagged as ours, so the hook lets it through
            bool same = keep && p.Rec.Start == start; // the report carries that touch on
            if (!was && !same && p.Rec.Active.Count > 0) {
                Point c; if (GetCursorPos(out c)) p.Rec.Cursor0 = c;
                seq.Start(t, Front.Window); if (ui != null) ui.TouchStart(t); timer.Start();
                if (popup != null) p.Rec.UseUp(); // zones pause while it is open
                scroll.Do(delegate(Scroller s) { s.Stop(); }); // any touch ends a coast
            }
            if (on.Checked) scroll.Do(delegate(Scroller s) { s.Update(p.Rec, t, cfg, active, RefuseScroll); });
            Watch(p.Rec, t);
            if ((was || same) && p.Rec.Active.Count == 0) Done(p.Rec, t);
        }
        if (ui != null) ui.Touch();
    }
    // In CornerTap's own window only the Default profile applies, and only to scrolling and to taps that click:
    // with Windows' own tap turned off, there would otherwise be no way to tap anything there.
    static void OwnWindow(Config c) { c.Barred = delegate(Zone z, string id) { return Front.Mine && !InOwnWindow(z, id); }; }
    static bool InOwnWindow(Zone z, string id) {
        Deed d; if (!z.Act.TryGetValue(id, out d)) return false;
        GKind k = GestureDef.KindOf(id);
        return d.Type == DeedType.Scroll || (k == GKind.Tap || k == GKind.Double) && d.Type == DeedType.Key && KeySender.Clicks(d.Value);
    }
    // Asked when a scroll is about to start: why it may not, or null.
    string RefuseScroll() {
        seq.Scrolling(Front.Window); // first, as the waiting tap may open a popup or start an action
        scroll.Window = Front.Window;
        bool held = hold.Down || AnyDown(delegate(int vk) { return GetAsyncKeyState(vk); });
        return popup != null ? "popup open" : held ? "mouse button held" : runner.Busy ? "another action still running" : null;
    }
    // Whether a mouse button is down. A click the hook swallowed or kept never counts as down.
    public static bool AnyDown(Func<int, short> state) {
        foreach (int vk in new int[] { 1, 2, 4, 5, 6 }) if (state(vk) < 0) return true; // left, right, middle, X1, X2
        return false;
    }
    void ApplyLog() { gestures.On = cfg.Log; gestures.Days = cfg.LogDays; }
    void Done(Recognizer q, long t) {
        if (ui != null) ui.TouchEnd(q, t);
        // One finger moving the pointer is not logged, only one that starts where it could do something.
        bool note = q.MaxFingers > 1 || cfg.HasOne(q.SX, q.SY, active);
        if (!on.Checked) { if (note) gestures.Add(GestureLog.Line(q, "switched off")); return; }
        if (q.Held) gate.Arm(t);
        bool hold = cfg.Find(q.MaxFingers + "-hold", q.SX, q.SY, active) != null;
        string[] g = q.Finish(t, cfg, hold, delegate(string roll) { return cfg.Find(roll, q.SX, q.SY, active) != null; });
        string id; if (g != null && (g[0].EndsWith("-tap") || GestureDef.KindOf(g[0]) == GKind.Roll) && cfg.Resolve(g, q.SX, q.SY, active, out id) != null) gate.Arm(t);
        // Asked before the gesture runs: it may open the popup or change the window in front.
        string blocked = popup != null && !q.Held ? "popup open" : Front.Mine ? "CornerTap in front" : null;
        Outcome o; ran = null; lifting = true;
        try { o = seq.Result(g, q.SX, q.SY, q.Cursor0, t, Front.Window); } finally { lifting = false; }
        string scrolled = null; scroll.Do(delegate(Scroller s) { scrolled = s.Said(q); });
        if (note) gestures.Add(GestureLog.Line(q, scrolled ?? (o == Outcome.Ran ? ran :o == Outcome.Waiting ? g[0] + ", waiting for a second tap" : blocked ?? (g == null ? q.Why(t, cfg, hold) : "no action set here"))));
    }
    // A gesture happened. What it did ends the line of the touch going up now; a hold, or a tap that
    // waited for a second one, gets a line of its own.
    void Ran(string g, string id, Zone z, Point cursor) {
        bool own = lifting && !seq.Late;
        string why = Act(id, z, cursor), did = null;
        if (why == null) { Profile p = cfg.Profiles.Find(delegate(Profile x) { return x.Zones.Contains(z); }); did = id + ", profile " + (p == null ? "?" : p.Name) + ", ran " + z.Act[id].Type; }
        if (own) ran = did ?? why; else gestures.Add(GestureLog.Later(g, id, did, why));
    }
    void Watch(Recognizer q, long t) {
        seq.Watch(q, t, Front.Window); if (ui != null) ui.Watch(q, t);
    }
    // While a finger is down or a tap waits.
    void Waits() {
        long t = Now; bool down = false;
        hold.Tick(t);
        foreach (Pad p in new List<Pad>(pads.Values)) {
            Recognizer q = p.Rec; if (q.Active.Count > 0) down = true;
            Watch(q, t);
            if (!q.HoldDue(t, cfg)) continue;
            if (ui != null) ui.Held(q);
            string g = q.MaxFingers + "-hold";
            if (on.Checked && !hold.Down && cfg.Find(g, q.SX, q.SY, active) != null) {
                holder = q; try { seq.Hold(g, q.SX, q.SY, q.Cursor0, Front.Window); } finally { holder = null; }
            } else q.Unhold();
        }
        seq.Tick(t, Front.Window);
        scroll.Do(delegate(Scroller s) { s.Tick(t); });
        if (!down && !seq.Waiting && !hold.Busy && !scroll.Following) timer.Stop();
    }
    // Does the action of this gesture. Null, or why it did not.
    string Act(string id, Zone z, Point cursor) {
        if (z == null) return "no action set here";
        if (popup != null) return "popup open";
        if (hold.Down) return "mouse button held";
        // A scroll follows the fingers, so one judged at the lift never runs.
        if (z.Act[id].Type == DeedType.Scroll) return "scroll did not start";
        GKind kind = GestureDef.KindOf(id);
        if (kind == GKind.Double) gate.Arm(Now); // single taps arm it at their lift, in Done
        else if (kind == GKind.Hold) { if (id[0] == '1') SetCursorPos(cursor.X, cursor.Y); }
        else if (kind >= GKind.Swipe) {
            if (id[0] == '1') SetCursorPos(cursor.X, cursor.Y); else if (id[0] == '2') wheelUntil = Now + 700;
        }
        Deed d = z.Act[id];
        // The runner never gets this one.
        if (d.Type == DeedType.HoldButton) return StartHold(runner.Busy, delegate { return holder != null && hold.Begin(holder, d.Value, Now); });
        if (d.Type == DeedType.Popup) {
            string why = runner.Busy ? "another action still running" : d.Kids.Count == 0 ? "no action set here" : null;
            OpenPopup(d, cursor); return why;
        }
        if (d.Type != DeedType.Key) return runner.Start(d, Front.Window, cursor) ? null : "another action still running";
        // A click that had to wait goes where the tap was made.
        if (kind == GKind.Tap && seq.Late && KeySender.Clicks(d.Value)) SendAt(cursor, d.Value); else KeySender.Send(d.Value);
        return null;
    }
    void SendClick(Click c) {
        if (!gate.Pass(c)) SendAt(c.At, c.Keys);
        else KeySender.Post(delegate { SetCursorPos(c.At.X, c.At.Y); KeySender.Press(c.Keys); }); // still held: drag from where it was pressed
    }
    // Opens it as a double click would. Called on the Runner's thread.
    bool OpenTarget(string target, string args) {
        try {
            Launch.Open(target, args);
            return true;
        } catch (Exception x) {
            BeginInvoke((MethodInvoker)delegate { tray.ShowBalloonTip(5000, "CornerTap", "Could not open " + target + ": " + x.Message, ToolTipIcon.Warning); });
            return false;
        }
    }
    static void SendAt(Point at, string keys) {
        KeySender.Post(delegate { // the pointer stays there until the click has gone
            Point back; GetCursorPos(out back); SetCursorPos(at.X, at.Y); KeySender.Send(keys); SetCursorPos(back.X, back.Y);
        });
    }

    // ---- self-checks ----
    [StructLayout(LayoutKind.Sequential)] struct RDL { public IntPtr h; public uint type; }
    [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] RDL[] l, ref uint n, uint size);
    static Recognizer Sim(float x, float y, float x2, float y2, int ms, int fingers) {
        Recognizer q = new Recognizer();
        for (int i = 0; i < fingers; i++) q.Update(i, true, x + (i - (fingers - 1) / 2f) * .06f, y, i * 10);
        for (int s = 1; s <= 5; s++) for (int i = 0; i < fingers; i++) q.Update(i, true, x + (x2 - x) * s / 5 + (i - (fingers - 1) / 2f) * .06f, y + (y2 - y) * s / 5, ms * s / 6);
        for (int i = 0; i < fingers; i++) q.Update(i, false, 0, 0, ms);
        return q;
    }
    static int fails;
    static void Expect(StringBuilder s, string what, string got, string want) { bool ok = got == want; if (!ok) fails++; s.AppendLine((ok ? "ok    " : "FAIL  ") + what + ": " + got + (ok ? "" : " (wanted " + want + ")")); }
    static string Run(Config c, float x, float y, float x2, float y2, int ms, int fingers) {
        Recognizer q = Sim(x, y, x2, y2, ms, fingers); string[] g = q.Finish(ms, c); if (g == null) return "none";
        string id; Zone z = c.Resolve(g, q.SX, q.SY, delegate { return true; }, out id); return z == null ? g[0] : id + " " + z.Act[id].Value;
    }
    // One zone over l..1 of the pad width with these actions, each written "id" or "id=keys".
    static Profile Full(float l, params string[] acts) {
        Profile p = new Profile(); Zone z = new Zone(); z.L = l; z.R = z.B = 1; p.Zones.Add(z);
        foreach (string a in acts) { string[] v = a.Split('='); z.Act[v[0]] = Deed.Key(v.Length > 1 ? v[1] : "x"); }
        return p;
    }
    static Config Of(params Profile[] p) { Config c = new Config(); c.Profiles.AddRange(p); return c; }
    static Config Taps(int ms) { Config c = new Config(); for (int f = 1; f <= 4; f++) c.Of(f).Tap = ms; return c; }
    static void CheckGestures(StringBuilder s) {
        List<string> ids = new List<string>();
        for (int f = 1; f <= 4; f++) foreach (GestureDef d in GestureDef.All) if (GestureDef.Valid(f + "-" + d.Name)) ids.Add(f + "-" + d.Name);
        Expect(s, "gesture ids", ids.Count.ToString(), "54");
        Expect(s, "full label", GestureDef.Full("4-up") + " / " + GestureDef.Full("1-edgeleft") + " / " + GestureDef.Full("2-downright"),
            "Four fingers, swipe up / One finger, swipe from left edge / Two fingers, swipe down-right");
        Config k = Of(Full(0, ids.ToArray()));
        for (int f = 1; f <= 4; f++) {
            Expect(s, f + " finger up-left", Run(k, .5f, .6f, .4f, .46f, 200, f), f + "-upleft x");
            Expect(s, f + " finger up-right", Run(k, .5f, .6f, .6f, .46f, 200, f), f + "-upright x");
            Expect(s, f + " finger down-left", Run(k, .5f, .5f, .4f, .64f, 200, f), f + "-downleft x");
            Expect(s, f + " finger down-right", Run(k, .5f, .5f, .6f, .64f, 200, f), f + "-downright x");
        }
        Expect(s, "4 finger tap", Run(k, .5f, .5f, .5f, .5f, 120, 4), "4-tap x");
        Expect(s, "4 finger left", Run(k, .5f, .5f, .4f, .5f, 200, 4), "4-left x");
        Expect(s, "4 finger right", Run(k, .5f, .5f, .6f, .5f, 200, 4), "4-right x");
        Expect(s, "4 finger up", Run(k, .5f, .6f, .5f, .4f, 200, 4), "4-up x");
        Expect(s, "4 finger down", Run(k, .5f, .4f, .5f, .6f, 200, 4), "4-down x");
        Expect(s, "5 finger tap", Run(k, .5f, .5f, .5f, .5f, 120, 5), "none");
        Expect(s, "5 finger swipe", Run(k, .5f, .5f, .7f, .5f, 200, 5), "none");

        // Angles are measured with the pad's height divided by 1.4.
        Expect(s, "24 degrees is diagonal", Run(k, .4f, .6f, .6f, .6f - .1247f, 200, 1), "1-upright x");
        Expect(s, "21 degrees is straight", Run(k, .4f, .6f, .6f, .6f - .1075f, 200, 1), "1-right x");
        Expect(s, "66 degrees is diagonal", Run(k, .4f, .7f, .5f, .7f - .3144f, 200, 1), "1-upright x");
        Expect(s, "69 degrees is straight", Run(k, .4f, .7f, .5f, .7f - .3647f, 200, 1), "1-up x");
        Config st = Of(Full(0, "1-right", "1-up"));
        Expect(s, "unset diagonal falls back to right", Run(st, .4f, .6f, .6f, .4f, 200, 1), "1-right x");
        Expect(s, "unset diagonal falls back to up", Run(st, .4f, .6f, .5f, .36f, 200, 1), "1-up x");
        Expect(s, "diagonal long enough on length only", Run(k, .4f, .6f, .455f, .523f, 200, 1), "1-upright x");
        Expect(s, "too short for a straight fallback", Run(st, .4f, .6f, .455f, .523f, 200, 1), "1-upright"); // no zone takes it

        Expect(s, "left edge", Run(k, .03f, .5f, .25f, .5f, 200, 1), "1-edgeleft x");
        Expect(s, "inside the left strip", Run(k, .07f, .5f, .29f, .5f, 200, 1), "1-right x");
        Expect(s, "right edge", Run(k, .97f, .5f, .75f, .5f, 200, 1), "1-edgeright x");
        Expect(s, "inside the right strip", Run(k, .93f, .5f, .71f, .5f, 200, 1), "1-left x");
        Expect(s, "top edge", Run(k, .5f, .05f, .5f, .3f, 200, 1), "1-edgetop x");
        Expect(s, "below the top strip", Run(k, .5f, .09f, .5f, .34f, 200, 1), "1-down x");
        Expect(s, "bottom edge", Run(k, .5f, .92f, .5f, .67f, 200, 1), "1-edgebottom x");
        Expect(s, "above the bottom strip", Run(k, .5f, .88f, .5f, .63f, 200, 1), "1-up x");
        Expect(s, "outward from an edge", Run(k, .04f, .5f, -.2f, .5f, 200, 1), "1-left x");
        Expect(s, "top left corner", Run(k, .02f, .03f, .25f, .03f, 200, 1) + ", " + Run(k, .02f, .03f, .02f, .3f, 200, 1), "1-edgeleft x, 1-edgetop x");
        Expect(s, "top right corner", Run(k, .98f, .03f, .75f, .03f, 200, 1) + ", " + Run(k, .98f, .03f, .98f, .3f, 200, 1), "1-edgeright x, 1-edgetop x");
        Expect(s, "bottom left corner", Run(k, .02f, .97f, .25f, .97f, 200, 1) + ", " + Run(k, .02f, .97f, .02f, .7f, 200, 1), "1-edgeleft x, 1-edgebottom x");
        Expect(s, "bottom right corner", Run(k, .98f, .97f, .75f, .97f, 200, 1) + ", " + Run(k, .98f, .97f, .98f, .7f, 200, 1), "1-edgeright x, 1-edgebottom x");
        Expect(s, "two fingers have no edges", Run(k, .03f, .5f, .25f, .5f, 200, 2), "2-right x");
        Config off = Of(Full(.1f, "1-edgeleft", "1-right"));
        Expect(s, "edge zone away from the rim", Run(off, .03f, .5f, .3f, .5f, 200, 1), "1-edgeleft");
        Expect(s, "straight swipe in that zone", Run(off, .15f, .5f, .4f, .5f, 200, 1), "1-right x");
        Expect(s, "unset edge falls back", Run(st, .03f, .5f, .25f, .5f, 200, 1), "1-right x");
        Config eo = Of(Full(0, "1-edgeleft"));
        Func<Profile, bool> any = delegate { return true; };
        Expect(s, "edge zone holds the pointer only in its strip", eo.HasSwipe(1, .03f, .5f, any) + " " + eo.HasSwipe(1, .5f, .5f, any) + " " + eo.HasSwipe(1, .97f, .5f, any) + " " + eo.HasSwipe(2, .03f, .5f, any), "True False False False");
        Expect(s, "diagonal zone holds the pointer", Of(Full(0, "1-upleft")).HasSwipe(1, .5f, .5f, any).ToString(), "True");

        Profile wide = Full(0, "1-upright=d"), narrow = Full(0, "1-right=s"); narrow.Title = "t";
        Expect(s, "higher straight beats lower diagonal", Run(Of(narrow, wide), .4f, .6f, .6f, .42f, 200, 1), "1-right s");
        wide = Full(0, "1-right=s"); narrow = Full(0, "1-upright=d"); narrow.Title = "t";
        Expect(s, "higher diagonal beats lower straight", Run(Of(narrow, wide), .4f, .6f, .6f, .42f, 200, 1), "1-upright d");
        string id; Of(narrow, wide).Resolve(new string[] { "1-upright", "1-right" }, .5f, .5f, delegate(Profile p) { return p != narrow; }, out id);
        Expect(s, "inactive profile is skipped", id, "1-right");

        Config dh = Of(Full(0, "1-double", "1-hold"));
        Expect(s, "double and hold are not swipes", dh.Profiles[0].Zones[0].HasSwipe(1) + " " + dh.HasSwipe(1, .5f, .5f, any), "False False");
    }
    static Recognizer Down(int fingers) {
        Recognizer q = new Recognizer(); for (int i = 0; i < fingers; i++) q.Update(i, true, .4f + i * .06f, .5f, i * 100);
        return q;
    }
    static void CheckHolds(StringBuilder s) {
        Recognizer q = Down(1); string got = q.HoldDue(499) + " " + q.HoldDue(500) + " " + q.HoldDue(600) + " " + q.Held;
        q.Update(0, false, 0, 0, 520); Expect(s, "hold fires once", got + " " + (q.Finish(520, Taps(600)) == null ? "no tap" : "tap"), "False True False True no tap");
        q = Down(2); Expect(s, "hold counts from the last landing", q.HoldDue(599) + " " + q.HoldDue(600), "False True");
        q = Down(1); q.Update(0, true, .5f, .5f, 100); Expect(s, "movement cancels the hold", q.HoldDue(600).ToString(), "False");
        q = Down(2); q.Update(1, false, 0, 0, 200); Expect(s, "early lift cancels the hold", q.HoldDue(700).ToString(), "False");
        q = Down(1); q.CancelHold(); Expect(s, "click cancels the hold", q.HoldDue(500).ToString(), "False");
        q = new Recognizer(); q.Update(0, true, .4f, .5f, 0, true); got = q.HoldDue(500).ToString(); q.Update(0, false, 0, 0, 100);
        Expect(s, "palm blocks hold, not tap", got + " " + string.Join(" ", q.Finish(100, Taps(350))), "False 1-tap");
        q = Down(1); q.Update(0, false, 0, 0, 550);
        Expect(s, "550 ms tap without a hold set", q.Finish(550, Taps(600)) == null ? "none" : "tap", "tap");
        Expect(s, "550 ms touch with a hold set", q.Finish(550, Taps(600), true) == null ? "none" : "tap", "none");
    }
    // Fingers landing this far apart in time, at these places across the pad, lifted together at lift.
    static Recognizer Rolled(int gap, int lift, params float[] x) {
        Recognizer q = new Recognizer(); for (int i = 0; i < x.Length; i++) q.Update(i, true, x[i], .5f, i * gap);
        for (int i = 0; i < x.Length; i++) q.Update(i, false, 0, 0, lift);
        return q;
    }
    // What the touch counts as with these actions set.
    static string Judged(Config c, Recognizer q, long now) {
        Func<Profile, bool> any = delegate { return true; };
        string[] g = q.Finish(now, c, false, delegate(string id) { return c.Find(id, q.SX, q.SY, any) != null; });
        return g == null ? "none" : string.Join(" ", g);
    }
    static void CheckRolls(StringBuilder s) {
        List<string> ids = new List<string>(); for (int f = 2; f <= 4; f++) { ids.Add(f + "-tap"); ids.Add(f + "-rollright"); ids.Add(f + "-rollleft"); }
        Config c = Of(Full(0, ids.ToArray())), none = Of(Full(0, "3-tap"));
        for (int f = 2; f <= 4; f++) {
            float[] x = new float[f], back = new float[f]; for (int i = 0; i < f; i++) { x[i] = .3f + i * .1f; back[f - 1 - i] = x[i]; }
            Expect(s, f + " fingers left to right", Judged(c, Rolled(100, 400, x), 400), f + "-rollright");
            Expect(s, f + " fingers right to left", Judged(c, Rolled(100, 400, back), 400), f + "-rollleft");
        }
        Expect(s, "mixed order is a tap", Judged(c, Rolled(100, 300, .4f, .3f, .5f), 300), "3-tap");
        Expect(s, "two fingers 25 ms apart roll", Judged(c, Rolled(25, 200, .3f, .4f), 200), "2-rollright");
        Expect(s, "two fingers 24 ms apart tap", Judged(c, Rolled(24, 200, .3f, .4f), 200), "2-tap");
        Expect(s, "three fingers 40 ms apart roll", Judged(c, Rolled(20, 200, .3f, .4f, .5f), 200), "3-rollright");
        Expect(s, "three fingers 38 ms apart tap", Judged(c, Rolled(19, 200, .3f, .4f, .5f), 200), "3-tap");
        Expect(s, "four fingers 72 ms apart roll", Judged(c, Rolled(24, 200, .3f, .4f, .5f, .6f), 200), "4-rollright");
        Expect(s, "four fingers 69 ms apart tap", Judged(c, Rolled(23, 200, .3f, .4f, .5f, .6f), 200), "4-tap");
        Expect(s, "700 ms roll", Judged(c, Rolled(100, 700, .3f, .4f, .5f), 700), "3-rollright");
        Expect(s, "701 ms roll is nothing", Judged(c, Rolled(100, 701, .3f, .4f, .5f), 701), "none");
        Expect(s, "unset roll within the tap time is a tap", Judged(none, Rolled(100, 350, .3f, .4f, .5f), 350), "3-tap");
        Expect(s, "unset roll past the tap time is nothing", Judged(none, Rolled(100, 400, .3f, .4f, .5f), 400), "none");
        Expect(s, "roll set outside the zone is a tap", Judged(Of(Full(.5f, "3-rollright")), Rolled(100, 300, .3f, .4f, .5f), 300), "3-tap");
        Recognizer q = new Recognizer(); // two fingers in one report come in any order
        q.Update(0, true, .59f, .5f, 0); q.Update(1, true, .73f, .5f, 0); q.Update(2, true, .47f, .5f, 100);
        Expect(s, "two landing together, right to left", q.Roll(150, c) ?? "none", "3-rollleft");
        q = new Recognizer(); q.Update(0, true, .3f, .5f, 0); q.Update(1, true, .55f, .5f, 100); q.Update(2, true, .42f, .5f, 100);
        Expect(s, "two landing together, left to right", q.Roll(150, c) ?? "none", "3-rollright");
        q = new Recognizer();
        q.Update(0, true, .3f, .5f, 0); q.Update(1, true, .4f, .5f, 100); string got = q.Roll(150, c);
        q.Update(0, true, .45f, .5f, 200); q.Update(1, true, .55f, .5f, 200);
        Expect(s, "a moved touch is no roll", got + " " + (q.Roll(250, c) ?? "none"), "2-rollright none");
        q = new Recognizer(); q.Update(0, true, .3f, .5f, 0); q.Update(1, true, .32f, .5f, 100); q.Update(0, false, 0, 0, 200); q.Update(2, true, .34f, .5f, 250);
        q.Update(1, false, 0, 0, 300); q.Update(2, false, 0, 0, 300);
        Expect(s, "fingers not all down together", Judged(c, q, 300), "2-tap");
        q = new Recognizer(); q.Update(0, true, .3f, .5f, 0); q.Update(1, true, .4f, .5f, 100);
        got = q.HoldDue(600) + " " + Judged(c, q, 650);
        Expect(s, "a hold is no roll", got, "True none");
        q = Rolled(100, 400, .3f, .4f); q.UseUp(); Expect(s, "a used up touch is no roll", Judged(c, q, 400), "none");
        q = Rolled(100, 300, .5f, .4f); Judged(c, q, 300); q.Update(0, true, .3f, .5f, 1000); q.Update(1, true, .4f, .5f, 1100);
        Expect(s, "the landing order starts over", q.Roll(1150, c), "2-rollright");

        Sequencer seq = Seq(Of(Full(0, "2-tap=a", "2-double=b", "2-rollright=r"))); Touched(seq, "2-tap", .7f, 0); Touched(seq, "2-rollright", .7f, 150);
        Expect(s, "a waiting tap runs before the roll", log.ToString(), "2-tap a;2-rollright r;");
        Touched(seq, "2-tap", .7f, 300); seq.Tick(2000, IntPtr.Zero);
        Expect(s, "a roll is no half of a double tap", log.ToString(), "2-tap a;2-rollright r;2-tap a;");
        Expect(s, "rolls need two fingers", GestureDef.Valid("1-rollright") + " " + GestureDef.Valid("2-rollleft"), "False True");
        Zone z = new Zone();
        Func<int, string> offered = delegate(int f) { return z.Offers(f, null).FindAll(delegate(GestureDef g) { return g.Kind == GKind.Roll; }).Count.ToString(); };
        Expect(s, "rolls offered", offered(1) + offered(2) + offered(4), "022");
        z.Act["2-rollright"] = Deed.Key("x");
        Expect(s, "a roll holds no pointer", z.HasSwipe(2) + " " + z.HoldsPointer(2, .5f, .5f), "False False");
    }
    // n fingers this far apart across the pad.
    static float[] Across(int n, float apart) { float[] x = new float[n]; for (int i = 0; i < n; i++) x[i] = .3f + i * apart; return x; }
    static void CheckLimits(StringBuilder s) {
        List<string> ids = new List<string>(); for (int f = 1; f <= 4; f++) { ids.Add(f + "-tap"); if (f > 1) ids.Add(f + "-rollright"); }
        Config c = Of(Full(0, ids.ToArray()));
        int[] tap = { 200, 300, 400, 500 }, roll = { 0, 50, 60, 90 }; float[] swipe = { .06f, .10f, .14f, .18f };
        for (int f = 1; f <= 4; f++) { c.Of(f).Tap = tap[f - 1]; c.Of(f).Roll = roll[f - 1]; c.Of(f).Swipe = swipe[f - 1]; }
        for (int f = 1; f <= 4; f++) {
            float[] x = Across(f, .1f); int t = tap[f - 1]; float min = swipe[f - 1];
            Expect(s, f + " finger Tap", Judged(c, Rolled(0, t, x), t) + " " + Judged(c, Rolled(0, t + 1, x), t + 1), f + "-tap none");
            string[] far = Sim(.4f, .5f, .4f + min + .005f, .5f, 150, f).Finish(150, c), near = Sim(.4f, .5f, .4f + min - .005f, .5f, 150, f).Finish(150, c);
            Expect(s, f + " finger Swipe", (far == null ? "none" : far[0]) + " " + (near == null ? "none" : near[0]), f + "-right none");
            if (f == 1) continue;
            int gap = roll[f - 1] / (f - 1);
            Expect(s, f + " finger Roll", Judged(c, Rolled(gap, 200, x), 200) + " " + Judged(c, Rolled(gap - 1, 200, x), 200), f + "-rollright " + f + "-tap");
        }
        c.Of(2).Spacing = .15f; c.Of(3).Spacing = .15f;
        Expect(s, "20% apart passes Spacing 15%", Judged(c, Rolled(100, 200, .3f, .5f), 200), "2-rollright");
        Expect(s, "exactly Spacing apart passes", Judged(c, Rolled(100, 200, .3f, .45f), 200), "2-rollright");
        Expect(s, "12% apart is a tap", Judged(c, Rolled(100, 200, .3f, .42f), 200), "2-tap");
        Expect(s, "one close pair of three fails", Judged(c, Rolled(50, 200, .3f, .5f, .62f), 200) + " " + Judged(c, Rolled(50, 200, .3f, .5f, .7f), 200), "3-tap 3-rollright");
        c.Of(2).Spacing = 0;
        Expect(s, "Spacing 0 changes nothing", Judged(c, Rolled(100, 200, .3f, .31f), 200), "2-rollright");

        Config d = new Config(); Recognizer q = Rolled(0, 410, .4f);
        Expect(s, "why an over-long tap", q.Why(410, d), "410 ms is over Longest tap 350");
        Expect(s, "why nothing for a tap", Rolled(0, 100, .4f).Why(100, d) ?? "none", "none");
        Expect(s, "why a short swipe", Sim(.4f, .5f, .45f, .5f, 150, 1).Why(150, d), "moved 5% is under Swipe length 7%");
        Expect(s, "why a slow swipe", Sim(.4f, .5f, .6f, .5f, 620, 1).Why(620, d), "swipe took 620 ms, over 500");
        Expect(s, "why after the hold time", Rolled(0, 550, .4f).Why(550, Taps(600), true), "hold time passed");
        q = new Recognizer(); q.Update(0, true, .4f, .5f, 0, true); q.Update(0, false, 0, 0, 550);
        Expect(s, "why a palm that rested", q.Why(550, Taps(600), true), "palm");
        q = Down(1); q.HoldDue(500); Expect(s, "why a hold", q.Why(600, d), "held");
        q = Down(1); q.UseUp(); Expect(s, "why a used up touch", q.Why(100, d), "touch already used");
        Expect(s, "why five fingers", Rolled(0, 100, Across(5, .1f)).Why(100, d), "more than 4 fingers");

        q = Rolled(100, 300, .3f, .45f, .65f); Recognizer.Landing[] l = q.Landings;
        Expect(s, "measured", q.Fingers + " " + q.Duration + " " + q.RollTime + " " + Math.Round(q.Spacing.Value * 100) + " " + q.Travel + " " + l.Length + " " + l[2].Ms + " " + l[2].X.Equals(.65f) + " " + l[2].Y.Equals(.5f), "3 300 200 15 0 3 200 True True");
        q = Rolled(0, 100, .4f); Expect(s, "one finger has no roll time or spacing", q.RollTime.HasValue + " " + q.Spacing.HasValue, "False False");
        q = Sim(.4f, .5f, .4f, .64f, 200, 1); Expect(s, "movement down counts less", Math.Round(q.Travel * 100).ToString(), "10");

        Config copy = c.Clone(); copy.Of(2).Tap = 600;
        Expect(s, "a clone has its own limits", c.Of(2).Tap + " " + copy.Of(3).Tap, "300 400");
    }
    static void CheckQuiet(StringBuilder s) {
        Recognizer q = Down(1); q.HoldDue(500);
        Expect(s, "hold blocks the mouse for a while without reports", q.Holding(500) + " " + q.Holding(1000) + " " + q.Holding(1001), "True True False");
        q.Update(0, true, .4f, .5f, 1200); Expect(s, "a report blocks it again", q.Holding(1700) + " " + q.Holding(1701), "True False");
        Expect(s, "lost lift report is forgotten", q.Expire(3200) + " " + q.Expire(3201) + " " + q.Active.Count + " " + q.Held, "False True 0 False");
        q.Update(0, true, .8f, .5f, 3201); Expect(s, "touch elsewhere after a lost lift is new", q.Start + " " + q.HoldDue(3701), "3201 True");

        q = Down(1); q.HoldDue(500); q.Expire(3000); q.Update(0, true, .41f, .5f, 3000);
        Expect(s, "resting finger carries on after a silence", q.Start + " " + q.Held + " " + q.HoldDue(3600), "0 True False");
        q.Update(0, false, 0, 0, 3700); Expect(s, "its lift is no tap", q.Finish(3700, Taps(350)) == null ? "none" : "tap", "none");
        q.Update(0, true, .41f, .5f, 4000); Expect(s, "touch after its lift is new", q.Start.ToString(), "4000");
        q = Down(2); q.HoldDue(600); q.Expire(3000); q.Update(0, true, .4f, .5f, 3000); q.Update(1, true, .46f, .5f, 3000);
        Expect(s, "two resting fingers carry on", q.Start + " " + q.MaxFingers + " " + q.Held + " " + q.HoldDue(3600), "0 2 True False");
        q = Down(1); q.Expire(3000); q.Update(1, true, .4f, .5f, 3000); Expect(s, "another contact is a new touch", q.Start.ToString(), "3000");
        q = Down(1); q.HoldDue(500); q.Expire(3000); q.Update(0, false, 0, 0, 3000); q.Update(0, true, .4f, .5f, 9000);
        Expect(s, "touch after a silence that ended in a lift is new", q.Start + " " + q.Held, "9000 False");
    }
    static void CheckButtonHold(StringBuilder s) {
        StringBuilder sent = new StringBuilder(), causes = new StringBuilder(); bool? stuck = false; ButtonHold h = null; Recognizer q = null; // stuck: what the button reads
        Action<int> begin = delegate(int fingers) {
            sent.Length = 0; causes.Length = 0; stuck = false;
            h = new ButtonHold(delegate(string b, bool down) { sent.Append(b + (down ? " down;" : " up;")); },
                delegate(string b) { return stuck; }, delegate(string why) { causes.Append(why + ";"); });
            q = Down(fingers); q.HoldDue(600); h.Begin(q, "left", 600);
        };
        // One report, applied as the app does it.
        Action<int, bool, float, long> report = delegate(int id, bool down, float x, long at) {
            q.Expire(at); q.Update(id, down, x, .5f, at); h.After(q, at);
        };

        begin(2); bool again = h.Begin(q, "right", 600);
        Expect(s, "button goes down once", h.Down + " " + again + " " + sent, "True False left down;");
        report(1, false, 0, 700);
        Expect(s, "two fingers to one keeps it down", h.Down + " " + sent, "True left down;");
        report(0, false, 0, 800); h.After(q, 801);
        Expect(s, "last lift releases once", h.Down + " " + sent + " " + causes, "False left down;left up; fingers lifted;");

        begin(3); report(1, false, 0, 700); report(2, false, 0, 700); report(0, true, .7f, 800); report(0, true, .7f, 4000);
        Expect(s, "three fingers to one, dragged, then silent, stays down", h.Down + " " + q.Start + " " + sent, "True 0 left down;");

        begin(1); report(0, true, .41f, 3600);
        Expect(s, "same finger after 3 s of silence keeps it down", h.Down + " " + sent, "True left down;");
        begin(2); report(0, true, .4f, 3600); report(1, true, .46f, 3600);
        Expect(s, "two resting fingers after a silence keep it down", h.Down + " " + sent, "True left down;");

        begin(1); report(0, true, .8f, 3600);
        Expect(s, "lost lift then a touch elsewhere releases", h.Down + " " + sent + " " + causes, "False left down;left up; lift report lost;");
        report(0, false, 0, 3680); string[] g = q.Finish(3680, Taps(350));
        Expect(s, "that touch is still a tap", g == null ? "none" : g[0], "1-tap");

        begin(1); report(0, false, 0, 5000);
        Expect(s, "late lift-only report releases", h.Down + " " + causes, "False fingers lifted;");

        begin(1); h.Tick(9600); bool held = h.Down; h.Tick(10600);
        Expect(s, "10 s without reports releases, 9 s does not", held + " " + h.Down + " " + causes, "True False no reports for 10 s;");
        begin(1); report(0, true, .4f, 5000); h.Tick(14999); held = h.Down; h.Tick(15000);
        Expect(s, "a report starts the 10 s again", held + " " + h.Down, "True False");

        begin(1); Recognizer other = new Recognizer(); h.After(other, 700); other.Update(0, true, .5f, .5f, 700); h.After(other, 700);
        Expect(s, "another trackpad's reports are ignored", h.Down + " " + sent, "True left down;");
        h.Tick(10600);
        Expect(s, "and do not count as reports", h.Down.ToString(), "False");

        begin(1); h.Release("a"); h.Release("b"); h.Tick(700); h.Tick(800);
        Expect(s, "releasing twice sends one up", sent + " " + causes, "left down;left up; a;");
        Expect(s, "it can be held again after the up", h.Begin(q, "left", 900).ToString(), "True");

        begin(1); stuck = true; h.Release("a"); h.Tick(700); h.Tick(800); again = h.Begin(q, "left", 800); stuck = false; h.Tick(900); h.Tick(1000);
        Expect(s, "up is sent again until the button reports up", again + " " + sent + " " + causes, "False left down;left up;left up;left up; a;");

        begin(1); stuck = true; h.Release("a"); h.RealPress("left", true); h.Tick(700);
        Expect(s, "a real press that goes through stops the retries", sent.ToString(), "left down;left up;");
        begin(1); stuck = true; h.RealPress("left", false); h.Tick(700);
        Expect(s, "a swallowed press releases but keeps the retries", h.Down + " " + sent + " " + causes, "False left down;left up;left up; real button press;");
        begin(1); stuck = true; h.Release("a"); h.RealPress("right", true); h.Tick(700);
        Expect(s, "another button's press keeps the retries", h.Pending + " " + sent, "left left down;left up;left up;");

        begin(1); held = q.Holding(600); h.RealPress("left", false);
        Expect(s, "after a real press the resting touch blocks nothing", held + " " + q.Holding(600) + " " + q.Held + " " + q.Used + " " + (q.Finish(700, Taps(350)) == null), "True False False True True");
        begin(1); q.Expire(3000); h.RealPress("left", false); q.Update(0, true, .4f, .5f, 3000);
        Expect(s, "nor when it went quiet and carries on", q.Held + " " + q.Used, "False True");

        begin(1); h.Tick(10600);
        Expect(s, "the 10 s release frees the resting touch", q.Holding(600) + " " + q.Held + " " + q.Used + " " + q.HoldDue(10700) + " " + (q.Finish(10700, Taps(350)) == null), "False False True False True");
        begin(1); q.Expire(3000); h.Release("settings saved"); q.Update(0, true, .4f, .5f, 3000);
        Expect(s, "so does another release, also of a quiet touch", q.Held + " " + q.Used + " " + q.Holding(3000) + " " + q.HoldDue(4000), "False True False False");
        begin(1); report(0, false, 0, 700);
        Expect(s, "a normal lift leaves the touch held", q.Held.ToString(), "True");

        begin(1); stuck = null; h.Release("a"); h.Tick(700); h.Tick(800); again = h.Begin(q, "left", 800);
        Expect(s, "nothing is sent while the button cannot be read", again + " " + h.Busy + " " + sent, "False True left down;left up;");
        stuck = true; h.Tick(900); stuck = false; h.Tick(1000);
        Expect(s, "once it can, a button still down gets another up", h.Busy + " " + sent, "False left down;left up;left up;");
        begin(1); stuck = null; h.Release("a"); h.Tick(700); stuck = false; h.Tick(800);
        Expect(s, "once it can, a button that is up gets none", h.Busy + " " + sent, "False left down;left up;");
        begin(1); stuck = null; h.Release("a"); h.LastTry();
        Expect(s, "exit sends an unconfirmed up once more", sent.ToString(), "left down;left up;left up;");

        ClickGate late = new ClickGate(); late.Arm(100); late.Down(0x201, 110, false); late.Let(0x201);
        Expect(s, "an old blocked press does not swallow a later up", late.Up(0x202).ToString(), "False");

        begin(1); again = h.Busy; h.Release("a"); held = h.Busy; h.Tick(700);
        Expect(s, "busy until the up is confirmed", again + " " + held + " " + h.Busy, "True True False");
        sent.Length = 0; causes.Length = 0;
        foreach (string why in new string[] { "switched off", "settings saved", "exit", "error", "crash", "process exit", "session left", "session ending", "sleep" }) h.Release(why);
        Expect(s, "app causes do nothing when nothing is down", h.Down + " [" + sent + causes + "]", "False []");

        Func<int, bool, string, string> hook = delegate(int msg, bool down, string pending) { return WhileHeld(msg, down, pending, false).ToString(); };
        Expect(s, "while held, movement passes and wheels are blocked", hook(0x200, true, null) + " " + hook(0x20A, true, null) + " " + hook(0x20E, true, null), "Pass Block Block");
        Expect(s, "while held, a real press is taken", hook(0x201, true, null) + " " + hook(0x204, true, null) + " " + hook(0x207, true, null) + " " + hook(0x20B, true, null) + " " + hook(0x202, true, null), "Take Take Take Take Usual");
        Expect(s, "a press of the unconfirmed button goes through", hook(0x204, false, "right") + " " + hook(0x201, false, "right") + " " + hook(0x200, false, "right") + " " + hook(0x201, false, null), "Yield Usual Usual Usual");
        Expect(s, "a button that cannot be read is unknown", (IsDown(false, 0) == null) + " " + IsDown(true, 0) + " " + IsDown(true, -32768), "True False True");
        Expect(s, "swapped buttons are matched physically", Pressed(0x201, true) + " " + Pressed(0x204, true) + " " + Pressed(0x207, true) + " " + WhileHeld(0x201, false, "right", true) + " " + WhileHeld(0x204, false, "right", true), "right left middle Yield Usual");
        Expect(s, "an elevated or unknown window in front is out of reach", OutOfReach(false, true) + " " + OutOfReach(false, null) + " " + OutOfReach(false, false) + " " + OutOfReach(true, true) + " " + OutOfReach(true, null), "True True False False False");
        Expect(s, "our own elevation can be queried", Elevated((uint)System.Diagnostics.Process.GetCurrentProcess().Id).HasValue + " " + Elevated(0).HasValue, "True False");
        int begins = 0; Func<bool> yes = delegate { begins++; return true; };
        Expect(s, "a refused hold says why", StartHold(true, yes) + " / " + begins + " / " + StartHold(false, delegate { return false; }) + " / " + (StartHold(false, yes) ?? "started"),
            "another action still running / 0 / mouse button not released yet / started");
        Expect(s, "leaving the desktop lets go, coming back does not", Leaves(Microsoft.Win32.SessionSwitchReason.SessionLock) + " " + Leaves(Microsoft.Win32.SessionSwitchReason.SessionUnlock), "True False");
    }
    static void CheckDragMove(StringBuilder s) {
        Dictionary<int, Pt> on = new Dictionary<int, Pt>(); DragMover m = new DragMover();
        Action<int, float, float> at = delegate(int id, float x, float y) { Pt p; if (!on.TryGetValue(id, out p)) { p = new Pt(); on[id] = p; } p.X = x; p.Y = y; };
        Func<string> step = delegate { Point p = m.Step(on, 1024); return p.X + "," + p.Y; };
        const float Part = 201 / 2048f; // 100.5 pixels, exact in a float
        at(0, .125f, .125f); m.Start(on); at(0, .25f, .25f);
        Expect(s, "one finger moves nothing: Windows does it", step(), "0,0");
        at(1, .5f, .25f);
        Expect(s, "a finger landing does not jump", step(), "0,0");
        at(0, .25f + Part, .25f); at(1, .5f + Part, .25f);
        Expect(s, "two fingers move their average, part pixels kept", step(), "100,0");
        at(0, .25f + 2 * Part, .25f); at(1, .5f + 2 * Part, .25f);
        Expect(s, "and carried to the next move", step(), "101,0");
        at(1, .5f + 2 * Part, .5f);
        Expect(s, "one finger of two moving counts half, y by the pad's shape", step(), "0,91");
        at(2, .125f, .125f); step(); on.Remove(0);
        Expect(s, "a finger lifting does not jump", step(), "0,0");
        at(1, .5f + Part, .5f); at(2, .125f - Part, .125f);
        Expect(s, "moving back goes back", step(), "-100,0");

        Recognizer q = Down(2); StringBuilder sent = new StringBuilder(); bool? up = false;
        ButtonHold h = new ButtonHold(delegate(string b, bool down) { sent.Append(down); }, delegate(string b) { return up; }, delegate(string why) { });
        Func<long, string> report = delegate(long t) {
            q.Update(0, true, .5005f, .5f, t); q.Update(1, true, .5605f, .5f, t); Point p = h.After(q, t, 1000); return p.X + "," + p.Y;
        };
        q.HoldDue(600); h.Begin(q, "right", 600);
        Expect(s, "a two finger hold drags", report(700), "100,0");
        h.Release("switched off"); q.Update(0, true, .6f, .5f, 800); Point after = h.After(q, 800, 1000);
        Expect(s, "a released button moves nothing", after.IsEmpty.ToString(), "True");

        Config c = new Config(); c.Of(2).Hold = 800; Recognizer two = Down(2), single = Down(1);
        Expect(s, "each finger count has its own hold wait", two.HoldDue(899, c) + " " + two.HoldDue(900, c) + " " + single.HoldDue(499, c) + " " + single.HoldDue(500, c), "False True False True");
        Rectangle all = new Rectangle(-1920, 0, 3840, 1080);
        Expect(s, "the drag move is absolute, over all screens and marked as ours", KeySender.DescribeMove(new Point(0, 0), all) + " / " + KeySender.DescribeMove(new Point(9999, -5), all), "m49153 32768 0 / m49153 65519 0");
    }
    static void CheckDrag(StringBuilder s) {
        Config only = Of(Full(0, "1-double=b")); IntPtr w = IntPtr.Zero; ClickGate gate = null; Sequencer q = null; Recognizer r = null;
        Action<int> pressed = delegate(int msg) {
            gate = new ClickGate(); q = Seq(only); q.Send = delegate(Click k) { log.Append((gate.Pass(k) ? "press " : "click ") + k.Keys + ";"); };
            r = Down(1); q.Start(0, w); q.Keep(gate.Keep(msg, Point.Empty), true);
        };
        pressed(0x201); q.Watch(r, 350, w); string got = log.ToString(); q.Watch(r, 351, w); q.Watch(r, 366, w);
        Expect(s, "held press is sent after the tap time", got + "|" + log, "|press LButton;");
        Expect(s, "its real up then passes", gate.Up(0x202).ToString(), "False");
        pressed(0x204); r.Update(0, true, .6f, .5f, 50); q.Watch(r, 50, w);
        Expect(s, "moving sends the held press", log + " " + gate.Up(0x205), "press RButton; False");
        pressed(0x201); got = gate.Up(0x202).ToString(); q.Watch(r, 351, w);
        Expect(s, "button already up gets a full click", got + " " + log, "True click LButton;");
        pressed(0x201); q.Keep(gate.Keep(0x204, Point.Empty), true); gate.Up(0x202); q.Watch(r, 351, w);
        Expect(s, "two buttons, one still down", log + " " + gate.Up(0x205), "click LButton;press RButton; False");
        pressed(0x201); q.Keep(gate.Keep(0x201, Point.Empty), true); q.Watch(r, 351, w);
        Expect(s, "lost up is made good by the next press", log.ToString(), "click LButton;press LButton;");
        pressed(0x201); q.Cancel(); Expect(s, "exit with the button down presses it", log + " " + gate.Up(0x202), "press LButton; False");
        pressed(0x201); q.Watch(r, 351, w); gate.Up(0x202);
        Expect(s, "up that beat the press is noticed", gate.Overtaken(0x201) + " " + gate.Overtaken(0x201), "True False");
        pressed(0x201); q.Watch(r, 351, w); got = gate.Overtaken(0x201).ToString(); gate.Up(0x202);
        Expect(s, "up after the press is normal", got + " " + gate.Overtaken(0x201), "False False");
        q = Seq(Of(Full(0, "1-tap=a", "1-double=b"))); q.Run = delegate { throw new Exception("x"); }; Touched(q, "1-tap", .7f, 0);
        try { q.Tick(381, w); got = "no error"; } catch (Exception) { got = "error"; }
        Expect(s, "failed late tap is not left late", got + " " + q.Late, "error False");
    }
    // A finger on the pad, landed at this time and at x, for the second touch of a sequence.
    static Recognizer Second(Sequencer q, int fingers, float x, long at) {
        Recognizer r = new Recognizer(); q.Start(at, IntPtr.Zero);
        for (int i = 0; i < fingers; i++) r.Update(i, true, x + i * .06f, .5f, at);
        return r;
    }
    static void CheckWatch(StringBuilder s) {
        Config c = Of(Full(.5f, "1-tap=LButton", "1-double=b")); IntPtr w = IntPtr.Zero;
        Sequencer q = null; string at = "";
        Func<Sequencer> tapped = delegate {
            q = Seq(c); Ran write = q.Run; q.Run = delegate(string g, string id, Zone z, Point p) { write(g, id, z, p); at = p.X + "," + p.Y + " " + q.Late; };
            q.Start(0, w); q.Result(new string[] { "1-tap" }, .7f, .5f, new Point(11, 12), 80, w); return q;
        };
        Recognizer r = Second(tapped(), 1, .7f, 200); q.Watch(r, 550, w); string got = log.ToString(); q.Watch(r, 551, w);
        Expect(s, "resting finger runs the waiting tap after the tap time", got + "|" + log, "|1-tap LButton;");
        Expect(s, "waiting tap keeps its own position", at, "11,12 True");
        r = Second(tapped(), 1, .7f, 200); r.Update(0, true, .8f, .5f, 220); q.Watch(r, 220, w);
        Expect(s, "moving finger runs the waiting tap", log.ToString(), "1-tap LButton;");
        r = Second(tapped(), 2, .7f, 200); q.Watch(r, 210, w);
        Expect(s, "extra finger runs the waiting tap", log.ToString(), "1-tap LButton;");
        r = Second(tapped(), 1, .2f, 200); q.Watch(r, 210, w);
        Expect(s, "touch outside the zone runs the waiting tap", log.ToString(), "1-tap LButton;");
        r = Second(tapped(), 1, .7f, 200); q.Watch(r, 300, new IntPtr(2)); q.Tick(2000, w);
        Expect(s, "window change during the second touch", log.ToString(), "");
        tapped(); q.Start(200, w); q.Result(new string[] { "1-tap" }, .7f, .5f, Point.Empty, 280, w);
        Expect(s, "double is not late", log + " " + q.Late, "1-double b; False");
        Expect(s, "click actions", KeySender.Clicks("LButton") + " " + KeySender.Clicks("Ctrl+RButton") + " " + KeySender.Clicks("a"), "True True False");

        int caller = Thread.CurrentThread.ManagedThreadId; bool away = true; string sent = "";
        KeySender.Post(delegate { Thread.Sleep(20); away &= Thread.CurrentThread.ManagedThreadId != caller; sent += "a"; KeySender.Post(delegate { sent += "b"; }); sent += "c"; });
        KeySender.Post(delegate { throw new InvalidOperationException(); });
        KeySender.Post(delegate { sent += "d"; });
        bool drained = KeySender.Flush(2000);
        Expect(s, "input is sent from its own thread, in order", drained + " " + away + " " + sent, "True True abcd");

        Config only = Of(Full(0, "1-double=b")); ClickGate gate = new ClickGate();
        q = Seq(only); q.Start(0, w); q.Keep(gate.Keep(0x201, Point.Empty), true); q.Keep(gate.Keep(0x204, Point.Empty), true);
        q.Result(new string[] { "1-tap" }, .7f, .5f, Point.Empty, 80, w); got = q.KeepsNext.ToString(); q.Keep(gate.Keep(0x207, Point.Empty), false); q.Tick(381, w);
        Expect(s, "every held click is sent in order", got + " " + log, "True click LButton;click RButton;click MButton;1-tap -;");
        Expect(s, "every button's up is blocked", gate.Up(0x202) + " " + gate.Up(0x205) + " " + gate.Up(0x208) + " " + gate.Up(0x202), "True True True False");
        q = Seq(only); q.Start(0, w); q.Keep(gate.Keep(0x201, Point.Empty), true); q.Start(3000, w);
        Expect(s, "click of a lost touch is still sent", log.ToString(), "click LButton;");
    }
    static StringBuilder log;
    static Sequencer Seq(Config c) {
        log = new StringBuilder(); Sequencer q = new Sequencer(); q.Cfg = c; q.Ok = delegate { return true; };
        q.Run = delegate(string g, string id, Zone z, Point p) { log.Append(z == null ? g + " -;" : id + " " + z.Act[id].Value + ";"); };
        q.Send = delegate(Click k) { log.Append("click " + k.Keys + ";"); };
        return q;
    }
    // One 80 ms touch starting at this time.
    static void Touched(Sequencer q, string g, float x, long at) {
        q.Start(at, IntPtr.Zero); q.Result(new string[] { g }, x, .5f, Point.Empty, at + 80, IntPtr.Zero);
    }
    // The same, with a left click held back during it.
    static void Clicked(Sequencer q, string g, long at) {
        q.Start(at, IntPtr.Zero); q.Keep(new ClickGate().Keep(0x201, Point.Empty), true); q.Result(new string[] { g }, .7f, .5f, Point.Empty, at + 80, IntPtr.Zero);
    }
    static void CheckSequencer(StringBuilder s) {
        Config c = Of(Full(0, "1-tap=a", "1-double=b", "1-left=c", "2-tap=d", "1-hold=h")); IntPtr w = IntPtr.Zero, other = new IntPtr(2);
        Sequencer q = Seq(c); Touched(q, "1-tap", .7f, 0); q.Tick(380, w); string got = log.ToString(); q.Tick(381, w);
        Expect(s, "single tap waits for a double", got + "|" + log, "|1-tap a;");
        q = Seq(c); Touched(q, "1-tap", .7f, 0); q.Start(380, w); q.Tick(500, w); q.Result(new string[] { "1-tap" }, .7f, .5f, Point.Empty, 520, w); q.Tick(2000, w);
        Expect(s, "double tap in time", log.ToString(), "1-double b;");
        q = Seq(c); Touched(q, "1-tap", .7f, 0); Touched(q, "1-tap", .7f, 500); q.Tick(2000, w);
        Expect(s, "second tap too late", log.ToString(), "1-tap a;1-tap a;");
        q = Seq(c); Touched(q, "1-tap", .7f, 0); Touched(q, "2-tap", .7f, 200); q.Tick(2000, w);
        Expect(s, "second tap with another finger count", log.ToString(), "1-tap a;2-tap d;");
        q = Seq(c); Touched(q, "1-tap", .7f, 0); Touched(q, "1-left", .7f, 200);
        Expect(s, "tap then swipe", log.ToString(), "1-tap a;1-left c;");
        q = Seq(c); Touched(q, "1-tap", .7f, 0); q.Start(200, w); q.Hold("1-hold", .7f, .5f, Point.Empty, w);
        Expect(s, "tap then hold", log.ToString(), "1-tap a;1-hold h;");
        q = Seq(Of(Full(.5f, "1-tap=a", "1-double=b"))); Touched(q, "1-tap", .7f, 0); Touched(q, "1-tap", .2f, 200);
        Expect(s, "second tap outside the zone", log.ToString(), "1-tap a;1-tap -;");
        q = Seq(Of(Full(0, "1-tap=a"))); Touched(q, "1-tap", .7f, 0);
        Expect(s, "no wait without a double tap", log.ToString(), "1-tap a;");

        Config only = Of(Full(0, "1-double=b"));
        q = Seq(only); Clicked(q, "1-tap", 0); got = log.ToString(); q.Tick(381, w);
        Expect(s, "click held, then sent", got + "|" + log, "|click LButton;1-tap -;");
        q = Seq(only); Touched(q, "1-tap", .7f, 0); got = q.KeepsNext.ToString(); q.Keep(new ClickGate().Keep(0x204, Point.Empty), false); got += " " + q.KeepsNext; q.Tick(381, w);
        Expect(s, "click after the lift is held", got + " " + log, "True True click RButton;1-tap -;");
        q = Seq(only); Clicked(q, "1-tap", 0); Clicked(q, "1-tap", 200); q.Tick(2000, w);
        Expect(s, "double drops the click", log.ToString(), "1-double b;");
        q = Seq(only); Clicked(q, "1-tap", 0); q.Tick(200, other); q.Tick(2000, other);
        Expect(s, "window change drops the tap and click", log.ToString(), "");
        q = Seq(only); Clicked(q, "1-tap", 0); q.Cancel(); q.Tick(2000, w);
        Expect(s, "cancel sends the click", log.ToString(), "click LButton;");
        q = Seq(only); Clicked(q, "1-left", 0);
        Expect(s, "not a tap releases the click", log.ToString(), "click LButton;1-left -;");

        ClickGate gate = new ClickGate(); string keys = gate.Keep(0x201, Point.Empty).Keys;
        Expect(s, "late up of a kept click", keys + " " + gate.Up(0x202) + " " + gate.Up(0x202), "LButton True False");

        string[] tap = { "1-tap" };
        q = Seq(c); got = q.Result(tap, .7f, .5f, Point.Empty, 80, w).ToString(); q.Start(200, w); got += " " + q.Result(tap, .7f, .5f, Point.Empty, 250, w);
        Expect(s, "a tap waits, the second one runs the double", got, "Waiting Ran");
        q = Seq(c); got = q.Result(new string[] { "1-left" }, .7f, .5f, Point.Empty, 80, w) + " " + q.Result(new string[] { "1-up" }, .7f, .5f, Point.Empty, 500, w) + " " + q.Result(null, .7f, .5f, Point.Empty, 900, w);
        Expect(s, "a set swipe runs, an unset one and no gesture do nothing", got, "Ran Nothing Nothing");
        q = Seq(c); q.Result(tap, .7f, .5f, Point.Empty, 80, w); got = q.Result(null, .7f, .5f, Point.Empty, 200, w) + " " + log;
        Expect(s, "a waiting tap that runs is not the next touch's outcome", got, "Nothing 1-tap a;");
        q = Seq(Of(Full(0, "1-double=b"))); q.Run = delegate(string g, string id, Zone z, Point p) { got = GestureLog.Later(g, id, null, "no action set here"); };
        Touched(q, "1-tap", .7f, 0); q.Tick(381, w);
        Expect(s, "a delayed tap with no action of its own is still named", got, "-> 1-tap, no action set here");
        q = Seq(c); Touched(q, "1-tap", .7f, 0); q.Start(100, w); got = log.ToString(); q.Scrolling(w); got += "|" + log; q.Scrolling(w); q.Tick(2000, w);
        Expect(s, "a scroll starting runs a waiting tap once, at once", got + "|" + log, "|1-tap a;|1-tap a;");
        q = Seq(only); Clicked(q, "1-tap", 0); q.Start(100, w); q.Keep(new ClickGate().Keep(0x204, Point.Empty), true); q.Scrolling(w); q.Tick(2000, w);
        Expect(s, "a scroll starting releases kept clicks", log.ToString(), "click LButton;1-tap -;click RButton;");
    }
    static void CheckLog(StringBuilder s, string outPath) {
        Recognizer q = new Recognizer(); q.Update(0, true, .41f, .60f, 0); q.Update(1, true, .61f, .58f, 31);
        q.Update(0, true, .43f, .60f, 60); q.Update(0, false, 0, 0, 120); q.Update(1, false, 0, 0, 120);
        Expect(s, "log line of a match", GestureLog.Line(q, "2-rollright, profile Default, ran Key"),
            "2 fingers  120 ms  first-to-last 31 ms  gap 20%  moved 1%  landed 0@.41,.60 31@.61,.58  -> 2-rollright, profile Default, ran Key");
        q = new Recognizer(); q.Update(0, true, .7f, .5f, 0); q.Update(0, false, 0, 0, 900);
        Expect(s, "log line of one finger with a reason", GestureLog.Line(q, q.Why(900, new Config())),
            "1 finger  900 ms  moved 0%  landed 0@.70,.50  -> 900 ms is over Longest tap 350");
        q = Down(1); q.Update(0, true, .4f, .5f, 90); q.Expire(5000);
        Expect(s, "a lost lift does not count the silence", q.Duration.ToString(), "90");
        Config one = Of(Full(.5f, "1-tap", "2-tap")); Func<Profile, bool> any = delegate { return true; };
        Expect(s, "one finger is logged where it has a gesture", one.HasOne(.7f, .5f, any) + " " + one.HasOne(.2f, .5f, any) + " " + Of(Full(0, "2-tap")).HasOne(.5f, .5f, any), "True False False");

        string path = outPath + ".log.tmp"; File.Delete(path);
        DateTime now = new DateTime(2026, 1, 1, 12, 0, 0);
        Func<string> text = delegate {
            List<string> r = new List<string>(); foreach (string l in File.ReadAllLines(path)) r.Add(l.Substring(25));
            return string.Join(" ", r.ToArray());
        };
        GestureLog g = new GestureLog(path); g.Now = delegate { return now; }; g.Days = 7;
        g.Add("old"); now = now.AddDays(3); g.Add("newer"); g.Flush();
        Expect(s, "log lines are stamped", File.ReadAllLines(path)[0], "2026-01-01 12:00:00.000  old");
        now = now.AddDays(5); g.On = false; g.Add("unwritten"); g.Flush();
        Expect(s, "a new day ages out old lines, also while off", text(), "newer");
        g.Days = 4; g.Flush();
        Expect(s, "fewer days prune at once", text(), "");
        g.On = true; g.MaxBytes = 100; foreach (string l in new string[] { "a", "b", "c", "d" }) { g.Add(l); g.Flush(); }
        Expect(s, "a full log drops its oldest half", text(), "c d");
        File.Delete(path);
        g = new GestureLog(Path.GetDirectoryName(Path.GetFullPath(path))); g.Days = 7;
        string got = "returned"; try { g.Add("x"); g.Flush(); } catch (Exception) { got = "threw"; }
        Expect(s, "an unwritable log is ignored", got, "returned");
    }
    static Deed Made(DeedType t, string value, params Deed[] kids) { Deed d = new Deed(); d.Type = t; d.Value = value; d.Kids.AddRange(kids); return d; }
    static Deed Waits(int ms) { Deed d = Made(DeedType.Pause, ""); d.Wait = ms; return d; }
    static string Flat(Deed d) { return d.Details().Replace("\n", "|"); }
    static string Sent(Zone z) {
        List<string> r = new List<string>(); foreach (KeyValuePair<string, Deed> a in z.Act) r.Add(a.Key + ": " + KeySender.Describe(a.Value.Value));
        return string.Join(", ", r.ToArray());
    }
    // A Runner that only writes down what it would do. front is the window; then runs after each thing it does.
    class Fake {
        public Runner R = new Runner(); public IntPtr Front = new IntPtr(1); public StringBuilder Log = new StringBuilder();
        public bool Opens = true; public int Slept; public Action<string> Then = delegate { };
        public Fake() {
            R.Window = delegate { return Front; };
            R.Keys = delegate(string k, Point p) { Note("key " + k + "@" + p.X + "," + p.Y); };
            R.Chunk = delegate(string t) { Note("text " + t); };
            R.Open = delegate(string t, string a) { Note("open " + t + (a.Length > 0 ? " [" + a + "]" : "")); return Opens; };
            R.Sleep = delegate(int ms) { Slept += ms; Then("sleep"); };
        }
        void Note(string what) { Log.Append(what + ";"); Then(what); }
        public string Do(Deed d) {
            Log.Length = 0; Slept = 0;
            ThreadStart job = R.Accept(d, Front, new Point(3, 4)); if (job == null) return "ignored";
            job(); return Log.ToString();
        }
    }
    static void CheckRunner(StringBuilder s) {
        Expect(s, "accented text", KeySender.DescribeText("\u00e9a"), "u233 u233^ u97 u97^");
        Expect(s, "emoji as two units", KeySender.DescribeText("\uD83D\uDE00"), "u55357 u55357^ u56832 u56832^");
        Expect(s, "new line is Shift+Enter", KeySender.DescribeText("a\nb"), "u97 u97^ k16 k13 k13^ k16^ u98 u98^");
        string a31 = new string('a', 31), long1 = a31 + "\uD83D\uDE00" + new string('b', 40);
        List<string> parts = KeySender.Chunks(long1);
        Expect(s, "chunks keep an emoji whole", string.Join(",", parts.ConvertAll<string>(delegate(string p) { return p.Length.ToString(); }).ToArray()) + " " + (string.Join("", parts.ToArray()) == long1), "31,32,10 True");

        Fake f = new Fake();
        Deed hi = Made(DeedType.Text, "Hi\r\nyou"); hi.Enter = true;
        Expect(s, "text then the final Enter", f.Do(hi), "text Hi\nyou;key Enter@3,4;");
        Deed steps = Made(DeedType.Steps, "", Deed.Key("a"), Waits(120), Made(DeedType.Text, "t"), Deed.Key("LButton"));
        Expect(s, "steps run in order", f.Do(steps) + " " + f.Slept, "key a@3,4;text t;key LButton@3,4; 210");
        f.Then = delegate(string w) { if (w == "key a@3,4") f.Front = new IntPtr(2); };
        Expect(s, "a window switch stops the rest", f.Do(steps), "key a@3,4;");
        f.Front = new IntPtr(1); f.Then = delegate(string w) { f.Front = new IntPtr(2); };
        Expect(s, "a window switch stops long text", f.Do(Made(DeedType.Text, long1)), "text " + a31 + ";");
        Deed entered = Made(DeedType.Text, "t"); entered.Enter = true; f.Front = new IntPtr(1);
        Expect(s, "a window switch stops the final Enter", f.Do(entered), "text t;");

        Deed open = Made(DeedType.Open, "%SystemRoot%\\x.exe"); open.Args = "%SystemRoot%";
        string root = Environment.GetEnvironmentVariable("SystemRoot");
        Deed launch = Made(DeedType.Steps, "", open, Waits(100), Deed.Key("a"), Deed.Key("b"));
        f.Front = new IntPtr(1); f.Then = delegate(string w) { if (w.StartsWith("open")) f.Front = new IntPtr(5); };
        Expect(s, "after Open the new window is used", f.Do(launch), "open " + root + "\\x.exe [" + root + "];key a@3,4;key b@3,4;");
        f.Front = new IntPtr(1); f.Then = delegate(string w) { if (w == "key a@3,4") f.Front = new IntPtr(6); };
        Expect(s, "and checked from then on", f.Do(launch), "open " + root + "\\x.exe [" + root + "];key a@3,4;");
        f.Then = delegate { }; f.Opens = false;
        Expect(s, "a failed Open stops", f.Do(launch), "open " + root + "\\x.exe [" + root + "];");
        f.Opens = true;

        ThreadStart first = f.R.Accept(Deed.Key("a"), f.Front, Point.Empty);
        Deed flip = Made(DeedType.Toggle, "", Deed.Key("x"), Deed.Key("y"));
        Expect(s, "a second start while busy does nothing", f.Do(Deed.Key("b")) + " " + f.Do(flip), "ignored ignored");
        first();
        Expect(s, "toggle alternates, ignored starts don't count", f.Do(flip) + f.Do(flip) + f.Do(flip), "key x@3,4;key y@3,4;key x@3,4;");
        Deed flip2 = Made(DeedType.Toggle, "", Deed.Key("x"), Made(DeedType.Steps, "", Deed.Key("y"), Deed.Key("z")));
        Expect(s, "two toggles stay separate", f.Do(flip2) + f.Do(flip) + f.Do(flip2), "key x@3,4;key y@3,4;key y@3,4;key z@3,4;");
        Expect(s, "a cloned toggle starts at First", f.Do(flip.Clone()), "key x@3,4;");
        f.Do(flip); f.R.Forget();
        Expect(s, "after saving a toggle starts at First", f.Do(flip), "key x@3,4;");

        f.Then = delegate(string w) { if (w == "sleep") f.R.Stop(); };
        Expect(s, "Stop ends a pause and the rest", f.Do(Made(DeedType.Steps, "", Waits(60000), Deed.Key("a"))) + f.Slept, "50");
        f.Then = delegate(string w) { f.R.Stop(); };
        Expect(s, "Stop ends long text", f.Do(Made(DeedType.Text, long1)), "text " + a31 + ";");
        f.Then = delegate { };
        Expect(s, "the next one runs after Stop", f.Do(Deed.Key("a")), "key a@3,4;");
        Expect(s, "the runner does not run a popup itself",f.Do(Made(DeedType.Popup, "", Deed.Key("a"))) + " " + f.Do(Deed.Key("a")), "ignored key a@3,4;");

        // A tap that waited for a second one.
        Config c = Of(Full(0, "1-tap=a", "1-double=b")); c.Profiles[0].Zones[0].Act["1-tap"] = flip.Clone();
        Sequencer q = Seq(c); q.Run = delegate(string g, string id, Zone z, Point p) { log.Append(f.Do(z.Act[id])); };
        Touched(q, "1-tap", .7f, 0); q.Tick(200, IntPtr.Zero); string before = log.ToString(); q.Tick(381, IntPtr.Zero); q.Tick(2000, IntPtr.Zero);
        Expect(s, "a delayed tap runs a toggle once", before + "|" + log, "|key x@3,4;");
        Touched(q, "1-tap", .7f, 3000); q.Tick(4000, IntPtr.Zero);
        Expect(s, "and it has changed sides", log.ToString(), "key x@3,4;key y@3,4;");
    }
    static void CheckDeeds(StringBuilder s, string outPath) {
        string tmp = outPath + ".deeds.ini", v4 = Path.ChangeExtension(tmp, ".v4.ini"); File.Delete(v4);
        const string head = "version=4\r\n[profile]\r\n[zone]\r\nrect=0,0,100,100\r\n";
        string old = head + "1-tap=<\r\n2-tap=Ctrl+Shift+Tab\r\n1-hold=MediaPlayPause\r\n3-down=LButton\r\n";
        string want = "1-hold: " + KeySender.Describe("MediaPlayPause") + ", 1-tap: " + KeySender.Describe("<") + ", 2-tap: " + KeySender.Describe("Ctrl+Shift+Tab") + ", 3-down: " + KeySender.Describe("LButton");
        File.WriteAllText(tmp, old); Config c = Config.Load(tmp);
        Expect(s, "version 4 keys", Sent(c.Profiles[0].Zones[0]), want);
        c.Save(tmp);
        Expect(s, "version 4 keys after saving", Sent(Config.Load(tmp).Profiles[0].Zones[0]), want);
        Expect(s, "version 4 file is copied first", File.Exists(v4) && File.ReadAllText(v4) == old ? "v4" : "wrong", "v4");
        File.Delete(v4); c.Save(tmp);
        Expect(s, "version 9 file is not copied", File.Exists(v4) ? "copied" : "not copied", "not copied");
        string v5 = Path.ChangeExtension(tmp, ".v5.ini"), older = head.Replace("version=4", "version=5") + "2-tap=a\r\n";
        File.WriteAllText(tmp, older); c.Save(tmp);
        Expect(s, "version 5 file is copied first", File.Exists(v5) && File.ReadAllText(v5) == older ? "v5" : "wrong", "v5");
        File.Delete(v5);
        File.WriteAllText(tmp, head + "2-rollright=a\r\n4-rollleft=popup\r\n4-rollleft.1=b\r\n1-rollright=c\r\n");
        Expect(s, "directional taps load", string.Join(" ", Config.Load(tmp).Profiles[0].Zones[0].Ids().ToArray()), "2-rollright 4-rollleft");

        // Nested actions out and back in.
        Deed open = Made(DeedType.Open, @"C:\Tools\notepad.exe"); open.Args = "--new \"My file\" \\n";
        Deed thanks = Made(DeedType.Text, "Thanks!\nPat"); thanks.Name = "Thanks"; thanks.Enter = true;
        Deed hard = Made(DeedType.Text, "  a\\b \\n \\s \uD83D\uDE00\n version=4 \n\n  "); hard.Name = " edge \\ name\nversion=4 ";
        Deed three = Made(DeedType.Steps, "", Deed.Key(">"), Waits(500), Deed.Key(">"));
        Deed popup = Made(DeedType.Popup, "", thanks, hard, open, three, Made(DeedType.Text, "version=4"), Made(DeedType.Text, " "), Deed.Key("a"), Deed.Key("b"), Deed.Key("c"), Deed.Key("d"), Deed.Key("="));
        Zone z = c.Profiles[0].Zones[0]; z.Act.Clear();
        z.Act["4-tap"] = Made(DeedType.Toggle, "", three, Deed.Key("<")); z.Act["1-hold"] = popup; z.Act["1-double"] = open;
        c.Save(tmp); string file = File.ReadAllText(tmp); Config back = Config.Load(tmp); Zone b = back.Profiles[0].Zones[0];
        Expect(s, "nested settings reload the same", back.Text() == c.Text() ? "same" : "different", "same");
        foreach (string id in z.Ids()) Expect(s, "reloaded " + id, b.Act.ContainsKey(id) ? Flat(b.Act[id]) : "missing", Flat(z.Act[id]));
        Deed got = b.Act["1-hold"];
        Expect(s, "11 choices in order", got.Kids.Count + " " + got.Kids[9].Value + got.Kids[10].Value, "11 d=");
        Expect(s, "awkward text and name", got.Kids[1].Value + "|" + got.Kids[1].Name + "|" + got.Kids[5].Value + "|", hard.Value + "|" + hard.Name + "| |");
        Expect(s, "enter and arguments", got.Kids[0].Enter + " " + got.Kids[1].Enter + " " + got.Kids[2].Args, "True False " + open.Args);
        foreach (string line in new string[] { "4-tap=toggle", "4-tap.1=steps", "4-tap.1.2=wait:500", "1-hold=popup", "1-hold.1=text:Thanks!\\nPat", "1-hold.1.name=Thanks", "1-hold.1.enter=1", "1-double=open:C:\\Tools\\notepad.exe", "1-double.args=" + open.Args })
            Expect(s, "file has " + line, file.Contains("\r\n" + line + "\r\n") ? "yes" : "no", "yes");

        // A clone shares nothing.
        Zone copy = z.Clone(); copy.Act["4-tap"].Kids[0].Kids[0].Value = "q"; copy.Act["1-hold"].Kids.RemoveAt(0);
        Expect(s, "a clone is deep", z.Act["4-tap"].Kids[0].Kids[0].Value + " " + z.Act["1-hold"].Kids.Count, "> 11");

        // Broken lines are dropped, the rest loads.
        StringBuilder bad = new StringBuilder(head.Replace("version=4", "version=5"));
        foreach (string line in new string[] {
            "1-tap=toggle", "1-tap.1=a",
            "2-tap.4=c", "2-tap.3=b", "2-tap=toggle", "2-tap.1=popup", "2-tap.1.1=z", "2-tap.2=a",
            "1-double=wait:100", "2-double=text:", "3-double=open:", "4-double=Nope+Key", "3-hold=steps", "2-hold=popup",
            "1-hold=steps", "1-hold.1=wait:49", "1-hold.2=wait:60001", "1-hold.3=wait:x", "1-hold.4=text:", "1-hold.5=open:", "1-hold.6=popup", "1-hold.6.1=a", "1-hold.7=steps", "1-hold.7.1=a", "1-hold.10=wait:60000", "1-hold.8=wait:50", "1-hold.9=b",
            "1-left=popup", "1-left.1=popup", "1-left.1.1=a", "1-left.2=wait:100", "1-left.3=toggle", "1-left.3.1=a", "1-left.3.2=b", "1-left.4=c", "1-left.4.1=d",
            "1-right=k", "1-down.1=a", "9-tap=a" }) bad.Append(line + "\r\n");
        bad.Append("1-upleft=steps\r\n"); for (int i = 1; i <= 22; i++) bad.Append("1-upleft." + i + "=a\r\n");
        bad.Append("1-up=popup\r\n"); for (int i = 1; i <= 14; i++) bad.Append("1-up." + i + "=a\r\n");
        File.WriteAllText(tmp, bad.ToString()); c = Config.Load(tmp); b = c.Profiles[0].Zones[0];
        Expect(s, "broken actions are dropped", string.Join(" ", b.Ids().ToArray()), "1-hold 1-left 1-right 1-up 1-upleft 2-tap");
        Expect(s, "toggle takes the first two valid sides", Flat(b.Act["2-tap"]), "Toggle|  First: a|  Then: b");
        Expect(s, "broken steps are dropped", Flat(b.Act["1-hold"]), "3 steps|  1. Pause 0.05 s|  2. b|  3. Pause 60 s");
        Expect(s, "misplaced choices are dropped", Flat(b.Act["1-left"]), "Popup: 1 choice|  1. c");
        Expect(s, "children past the limits", b.Act["1-upleft"].Kids.Count + " " + b.Act["1-up"].Kids.Count, "20 12");
        Expect(s, "gaps close on save", c.Text().Contains("\r\n1-hold=steps\r\n1-hold.1=wait:50\r\n1-hold.2=b\r\n1-hold.3=wait:60000\r\n") ? "closed" : "open", "closed");

        Deed[] five = { Deed.Key("a"), Deed.Key("b"), Deed.Key("c"), Deed.Key("d"), Deed.Key("e") };
        Expect(s, "key label", Deed.Key("MediaPlayPause").Label(), "Play / pause");
        Expect(s, "open labels", string.Join(" / ", Array.ConvertAll(new string[] { @"C:\Windows\notepad.exe", @"C:\My Files\", "notepad", "https://example.com/a.html", "www.example.com", "mailto:a@b.com" },
            delegate(string t) { return Made(DeedType.Open, t).Label(); })), "Open: notepad / Open: My Files / Open: notepad / Open: https://example.com/a.html / Open: www.example.com / Open: mailto:a@b.com");
        Expect(s, "text label", Made(DeedType.Text, "Thanks!\nPat").Label(), "Type: Thanks! Pat");
        Expect(s, "steps, toggle and popup labels", three.Label() + " / " + Made(DeedType.Toggle, "", three, Deed.Key("<")).Label() + " / " + Made(DeedType.Popup, "", five).Label(), "3 steps / Toggle: 3 steps / < / Popup: 5 choices");
        Expect(s, "details of open", Flat(open), "Open: C:\\Tools\\notepad.exe|  Arguments: " + open.Args);
        Expect(s, "details of a popup", Flat(Made(DeedType.Popup, "", thanks, three)), "Popup: 2 choices|  Thanks: Type: Thanks!|    Pat|    Then press Enter|  2. 3 steps|    1. >|    2. Pause 0.5 s|    3. >");
        File.Delete(tmp); File.Delete(v4); File.Delete(Path.ChangeExtension(tmp, ".v2.ini"));
    }
    static void CheckFiles(StringBuilder s, string outPath) {
        string tmp = outPath + ".old.ini", v2 = Path.ChangeExtension(tmp, ".v2.ini"), v3 = Path.ChangeExtension(tmp, ".v3.ini"), v4 = Path.ChangeExtension(tmp, ".v4.ini");
        File.Delete(v2); File.Delete(v3); File.Delete(v4);
        string old = "# x\r\nversion=3\r\ntapms=300\r\nswipemin=9\r\n\r\n[profile]\r\nname=version=2\r\napps=firefox\r\ntitle=\r\n\r\n[zone]\r\nname=Z\r\nrect=0,70,25,100\r\n1-tap=<\r\n3-down=Win+d\r\n";
        File.WriteAllText(tmp, old); Config c = Config.Load(tmp); c.Save(tmp);
        Expect(s, "version 3 file is copied", File.Exists(v3) && File.ReadAllText(v3) == old && !File.Exists(v2) ? "v3" : "wrong", "v3");
        Expect(s, "saved as version 9", Array.IndexOf(File.ReadAllLines(tmp), "version=9") >= 0 ? "9" : "other", "9");
        Expect(s, "version 3 settings reload the same", Config.Load(tmp).Text() == c.Text() && c.Text().Contains("1-tap=<\r\n3-down=Win+d\r\n") ? "same" : "different", "same");
        File.Delete(v3); c.Save(tmp);
        Expect(s, "version 9 file is not copied",File.Exists(v2) || File.Exists(v3) || File.Exists(v4) ? "copied" : "not copied", "not copied");
        File.WriteAllText(tmp, "[zone]\r\nname=version=3\r\nrect=0,0,100,100\r\n1-tap=x\r\n"); c.Save(tmp);
        Expect(s, "file without a version is copied as version 2", File.Exists(v2) && !File.Exists(v3) ? "v2" : "wrong", "v2");
        File.WriteAllText(tmp, "version=4\r\n[profile]\r\n[zone]\r\nrect=0,0,100,100\r\n4-upleft=a\r\n1-edgetop=b\r\n2-edgetop=c\r\n5-tap=d\r\n1-nope=e\r\n2-hold=f\r\n1-double=g\r\n");
        Expect(s, "gestures loaded", string.Join(" ", new List<string>(Config.Load(tmp).Profiles[0].Zones[0].Act.Keys).ToArray()), "1-double 1-edgetop 2-hold 4-upleft");
        File.Delete(tmp); File.Delete(v2); File.Delete(v3); File.Delete(v4);
        CheckLimitFiles(s, tmp);
        CheckPriority(s, tmp);
    }
    // A profile section; its one zone covers the pad and types its name's tag on a one-finger tap.
    static string Section(string name, string apps, string title, string tag) {
        return "[profile]\r\nname=" + name + "\r\napps=" + apps + "\r\ntitle=" + title + "\r\n" + (tag.Length == 0 ? "" : "[zone]\r\nrect=0,0,100,100\r\n1-tap=text:" + tag + "\r\n");
    }
    static string Marked(string section) { return section.Replace("[profile]\r\n", "[profile]\r\ndefault=1\r\n"); }
    static string Names(Config c) {
        List<string> r = new List<string>();
        foreach (Profile p in c.Profiles) r.Add(p.Name + (p.IsDefault ? "*" : ""));
        return string.Join(" ", r.ToArray());
    }
    static string Winner(Config c, string id, string title, string app) {
        Zone z = c.Find(id, .5f, .5f, delegate(Profile p) { return p.Matches(title, app); });
        return z == null ? "none" : z.Act[id].Value;
    }
    static void CheckPriority(StringBuilder s, string tmp) {
        string v7 = Path.ChangeExtension(tmp, ".v7.ini"); File.Delete(v7);
        string old = "version=7\r\n" + Section("all", "", "", "all") + Section("app1", "firefox", "", "app1") + Section("both1", "firefox", "Gmail", "both1")
            + Section("title1", "", "Gmail", "title1") + Section("app2", "firefox;chrome", "", "app2") + Section("title2", "", "News", "title2")
            + Section("both2", "firefox", "Gmail", "both2") + Section("all2", "", "", "all2");
        Config c = Loaded(tmp, old);
        Expect(s, "version 7 order is kept as list order", Names(c), "both1 both2 title1 title2 app1 app2 Default* all2");
        // What the most-specific-first rule of version 7 picked.
        string[,] wins = { { "Gmail", "firefox", "both1" }, { "Gmail", "chrome", "title1" }, { "News", "firefox", "title2" }, { "x", "firefox", "app1" }, { "x", "chrome", "app2" }, { "x", "notepad", "all" } };
        for (int i = 0; i < wins.GetLength(0); i++) Expect(s, "same winner after upgrade: " + wins[i, 0] + " " + wins[i, 1], Winner(c, "1-tap", wins[i, 0], wins[i, 1]), wins[i, 2]);
        c.Save(tmp);
        Expect(s, "version 7 file is copied first", File.Exists(v7) && File.ReadAllText(v7) == old ? "v7" : "wrong", "v7");
        File.Delete(v7); Config back = Config.Load(tmp); back.Save(tmp);
        Expect(s, "loading again changes nothing", back.Text() == c.Text() && File.ReadAllText(tmp) == c.Text() ? "same" : "different", "same");
        Expect(s, "version 7 copy is written once", File.Exists(v7) ? "again" : "once", "once");

        const string v8 = "version=8\r\n";
        c = Loaded(tmp, v8 + Marked(Section("Default", "", "", "def")) + "1-double=text:only\r\n" + Section("app", "firefox", "Gmail", "app"));
        Expect(s, "version 8 is not sorted", Names(c), "Default* app");
        Expect(s, "order wins, Default on top", Winner(c, "1-tap", "Gmail", "firefox"), "def");
        c.Profiles.Reverse();
        Expect(s, "order wins, Default below", Winner(c, "1-tap", "Gmail", "firefox") + " " + Winner(c, "1-tap", "x", "notepad"), "app def");
        Zone top = c.Profiles[0].Zones[0]; string tag = Winner(c, "1-double", "Gmail", "firefox");
        Expect(s, "an unset gesture falls through", top.Act.ContainsKey("1-double") + " " + tag, "False only");

        string[,] cases = {
            { "named Default beats the first everywhere", "version=7\r\n" + Section("A", "", "", "") + Section("dEfAuLt", "", "", "") + Section("B", "x", "", ""), "B A Default*" },
            { "the first everywhere is renamed", "version=7\r\n" + Section("A", "x", "", "") + Section("B", "", "", "") + Section("C", "", "", ""), "A Default* C" },
            { "no everywhere profile", "version=7\r\n" + Section("Default", "x", "", "") + Section("B", "", "t", ""), "B Default Default*" },
            { "an empty file", "", "Default*" },
            { "the first mark wins", v8 + Section("A", "", "", "") + Marked(Section("B", "", "", "")) + Marked(Section("C", "", "", "")), "A Default* C" },
            { "no mark", v8 + Section("Default", "", "", "") + Section("B", "x", "", ""), "Default B Default*" },
            { "apps and title on Default are ignored", v8 + Marked(Section("Mine", "x", "t", "")) + Section("B", "x", "", ""), "Default* B" } };
        for (int i = 0; i < cases.GetLength(0); i++) {
            c = Loaded(tmp, cases[i, 1]);
            Expect(s, cases[i, 0], Names(c), cases[i, 2]);
            Profile d = c.Profiles.Find(delegate(Profile p) { return p.IsDefault; });
            Expect(s, cases[i, 0] + ": Default fits everywhere", d.InApps + "|" + d.Apps + "|" + d.Title, "False||");
            c.Save(tmp);
            Expect(s, cases[i, 0] + ": survives save and load", Names(Config.Load(tmp)), cases[i, 2]);
        }
        File.Delete(tmp);
        Expect(s, "no file: the starter ends with Default", Names(Config.Load(tmp)), "YouTube Default*");
        File.Delete(tmp); File.Delete(v7); File.Delete(Path.ChangeExtension(tmp, ".v2.ini")); File.Delete(Path.ChangeExtension(tmp, ".v8.ini"));
    }
    // Every limit and log setting, rows one to four.
    static string Kept(Config c) {
        List<string> r = new List<string>();
        for (int f = 1; f <= 4; f++) { Limits l = c.Of(f); r.Add(l.Tap + "/" + l.Roll + "/" + Math.Round(l.Spacing * 100) + "/" + Math.Round(l.Swipe * 100)); }
        return string.Join(" ", r.ToArray()) + " log " + c.Log + " " + c.LogDays;
    }
    static Config Loaded(string path, string text) { File.WriteAllText(path, text); return Config.Load(path); }
    // Administrator mode over a temp folder: tasks are recorded and succeed, the Run entry is entry[0].
    static AdminMode FakeAdmin(string root, List<string> tasks, string[] entry) {
        AdminMode m = new AdminMode(); m.Dir = Path.Combine(root, "protected"); m.Sid = "S-1-5-21-1-2-3-1001"; m.Self = Path.Combine(root, "user.exe");
        m.Tasks = delegate(string a) { tasks.Add(a.Substring(0, a.IndexOf(' '))); return 0; };
        m.RunEntry = delegate { return entry[0]; }; m.SetRunEntry = delegate(string v) { entry[0] = v; };
        m.Elevate = delegate { return AdminMode.Cancelled; };
        m.Later = delegate(string f, string d) { tasks.Add("later"); };
        return m;
    }
    static void CheckAdmin(StringBuilder s) {
        string root = Path.Combine(Path.GetTempPath(), "CornerTap-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            List<string> tasks = new List<string>(); string[] entry = { "\"old.exe\"" };
            AdminMode m = FakeAdmin(root, tasks, entry); File.WriteAllText(m.Self, "one");

            System.Xml.XmlDocument x = new System.Xml.XmlDocument(); x.LoadXml(m.TaskXml(true).Substring(m.TaskXml(true).IndexOf("<Task ")));
            Func<string, string> node = delegate(string name) { System.Xml.XmlNodeList n = x.GetElementsByTagName(name); return n.Count == 0 ? "-" : n[0].InnerText; };
            Expect(s, "admin task", node("RunLevel") + " " + node("DisallowStartIfOnBatteries") + " " + node("StopIfGoingOnBatteries") + " " + node("ExecutionTimeLimit") + " " + (node("Command") == m.Copy) + " " + x.GetElementsByTagName("LogonTrigger").Count,
                "HighestAvailable false false PT0S True 1");
            x.LoadXml(m.TaskXml(false).Substring(m.TaskXml(false).IndexOf("<Task ")));
            Expect(s, "admin task without sign-in has no trigger", x.GetElementsByTagName("LogonTrigger").Count.ToString(), "0");

            Expect(s, "admin helper refuses", m.Helper(new string[] { "--admin", "on", "1" }, true) + " " + m.Helper(new string[] { "--admin", "copy", "1", m.Sid }, true) + " " + m.Helper(new string[] { "--admin", "on", "x", m.Sid }, true)
                + " " + m.Helper(new string[] { "--admin", "on", "1", m.Sid, "c:\\evil.exe" }, true) + " " + m.Helper(new string[] { "--admin", "on", "1", "S-1-5-18" }, true) + " " + m.Helper(new string[] { "--admin", "on", "1", m.Sid }, false), "2 2 2 2 3 6");
            Expect(s, "a refused helper leaves nothing", Directory.Exists(m.Dir) + " " + tasks.Count, "False 0");

            m.Tasks = delegate(string a) { return 1; };
            Expect(s, "a task Windows refuses", m.Enable(true) + " " + Directory.Exists(m.Dir) + " " + entry[0], "5 False \"old.exe\"");
            m = FakeAdmin(root, tasks, entry);

            Expect(s, "admin on", m.Helper(new string[] { "--admin", "on", "1", m.Sid }, true) + " " + m.On + " " + m.Signin + " " + File.ReadAllText(m.Copy) + " " + (m.Origin == m.Self) + " " + (entry[0] == null) + " " + string.Join(",", tasks.ToArray()),
                "0 True True one True True /create");
            Expect(s, "same build hands off", m.Plan(false).ToString(), "HandOff");
            File.WriteAllText(m.Self, "two");
            Expect(s, "newer build asks to update", m.Plan(false).ToString(), "Update");
            AdminMode up = FakeAdmin(root, tasks, entry); up.Self = up.Copy;
            Expect(s, "older elevated copy gives way", up.Plan(true).ToString(), "Stale");
            Expect(s, "a cancelled update leaves the copy", m.Change(true, true) + " " + File.ReadAllText(m.Copy), "Nothing was changed. Windows did not get permission. one");
            m.Enable(true);
            Expect(s, "updated copy", File.ReadAllText(m.Copy) + " " + m.Plan(false) + " " + up.Plan(true), "two HandOff Run");
            Expect(s, "sign-in off from the elevated copy", up.Enable(false) + " " + up.Signin + " " + (up.Origin == m.Self) + " " + File.ReadAllText(up.Copy), "0 False True two");
            up.Enable(true);

            up.Tasks = delegate(string a) { return a.StartsWith("/query") ? 0 : 1; };
            Expect(s, "a task that stays keeps admin on", up.Disable() + " " + up.On + " " + (entry[0] == null), "7 True True");
            up = FakeAdmin(root, tasks, entry); up.Self = up.Copy; tasks.Clear();
            Expect(s, "admin off from the elevated copy", up.Disable() + " " + up.On + " " + (entry[0] == "\"" + m.Self + "\"") + " " + string.Join(",", tasks.ToArray()), "0 False True /query,/delete,later");
            m.Enable(false);
            File.WriteAllText(Path.Combine(m.Dir, "admin-S-1-5-21-9.txt"), "");
            m.Disable();
            Expect(s, "another user keeps the copy", File.Exists(m.Copy) + " " + m.On, "True False");
            File.Delete(Path.Combine(m.Dir, "admin-S-1-5-21-9.txt"));
            m.Enable(false); m.Disable();
            Expect(s, "admin off removes everything", Directory.Exists(m.Dir).ToString(), "False");

            // what gets opened
            string opened = ""; Action<System.Diagnostics.ProcessStartInfo> direct = Launch.Direct; Action<string, string, string> shell = Launch.Shell; string folder = Launch.Folder;
            try {
                Launch.Direct = delegate(System.Diagnostics.ProcessStartInfo i) { opened += "direct " + i.FileName + " " + i.Arguments + ";"; };
                Launch.Shell = delegate(string t, string a, string f) { opened += "shell " + t + " " + a + " " + f + ";"; };
                Launch.Folder = "here";
                Launch.Open("a", "b"); Launch.Raised = true; Launch.Open("c", "d \"e f\"");
                Launch.Shell = delegate { throw new Exception("no desktop"); };
                string failed = "opened"; try { Launch.Open("g", ""); } catch (Exception) { failed = "reported"; }
                Expect(s, "elevated opens go through the shell only", opened + failed, "direct a b;shell c d \"e f\" here;reported");
            } finally { Launch.Raised = false; Launch.Direct = direct; Launch.Shell = shell; Launch.Folder = folder; }
            string made = Path.Combine(root, "as-user.txt"); AsUser.Do(true, delegate { File.WriteAllText(made, "x"); });
            Expect(s, "writes with the user's rights", File.ReadAllText(made), "x");
            try {
                string got = Path.Combine(root, "shell.txt");
                Launch.Desktop(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c echo \"a b\">shell.txt", root, 0);
                for (int i = 0; i < 50 && (!File.Exists(got) || new FileInfo(got).Length == 0); i++) Thread.Sleep(100);
                Thread.Sleep(200);
                Expect(s, "the desktop opens it with its arguments and folder", File.Exists(got) ? File.ReadAllText(got).Trim() : "nothing", "\"a b\"");
            } catch (Exception e) { Expect(s, "the desktop opens it with its arguments and folder", e.Message, "\"a b\""); }

            // the command prompt that removes a copy still running
            string left = Path.Combine(root, "later dir"), held = Path.Combine(left, "CornerTap.exe"); Directory.CreateDirectory(left);
            using (FileStream h = new FileStream(held, FileMode.Create, FileAccess.Write, FileShare.None)) { AdminMode.DeleteLater(held, left); Thread.Sleep(1500); }
            for (int i = 0; i < 80 && Directory.Exists(left); i++) Thread.Sleep(100);
            Expect(s, "a held copy is removed once it is let go", Directory.Exists(left).ToString(), "False");

            // the box
            AdminMode was = AdminMode.Current;
            try {
                m = FakeAdmin(root, tasks, entry); entry[0] = null; AdminMode.Current = m;
                using (SettingsForm f = new SettingsForm(new Config(), "", null, delegate { })) {
                    CheckBox box = (CheckBox)f.Controls.Find("runadmin", true)[0], start = (CheckBox)f.Controls.Find("startup", true)[0];
                    TableLayoutPanel side = (TableLayoutPanel)box.Parent; string said = "", restarts = "";
                    f.Asker = delegate(MsgBox b) { said += "told;"; return DialogResult.OK; };
                    f.Restart = delegate(bool on) { restarts += on + ";"; return null; };
                    Expect(s, "administrator box is under the sign-in box", (side.GetRow(box) - side.GetRow(start)) + " " + box.Checked, "1 False");
                    box.Checked = true;
                    Expect(s, "cancelled prompt puts the box back", box.Checked + " " + said + restarts, "False told;");
                    said = ""; Launch.Raised = true; box.Checked = true;
                    Expect(s, "ticking sets up and restarts", box.Checked + " " + m.On + " " + said + restarts, "True True True;");
                    restarts = ""; box.Checked = false;
                    Expect(s, "unticking removes and restarts", box.Checked + " " + m.On + " " + said + restarts, "False False False;");
                }
            } finally { AdminMode.Current = was; Launch.Raised = false; }
        } finally { try { Directory.Delete(root, true); } catch (Exception) { } }
    }
    static void CheckSharedIni(StringBuilder s) {
        string root = Path.Combine(Path.GetTempPath(), "cornertap-shared-" + Guid.NewGuid().ToString("N")), exe = Path.Combine(root, "exe"), shared = Path.Combine(root, "shared");
        string beside = Path.Combine(exe, "CornerTap.ini"); Directory.CreateDirectory(exe);
        string ini = SharedIni(exe, shared);
        Expect(s, "no settings anywhere: the folder is made and no file", ini == Path.Combine(shared, "CornerTap.ini") && Directory.Exists(shared) && !File.Exists(ini) ? "none" : "wrong", "none");
        File.WriteAllText(beside, "beside"); SharedIni(exe, shared);
        Expect(s, "settings beside the exe are copied to a new shared file", File.Exists(ini) ? File.ReadAllText(ini) : "none", "beside");
        File.WriteAllText(ini, "shared"); SharedIni(exe, shared);
        Expect(s, "an existing shared file is kept", File.ReadAllText(ini) + " " + File.ReadAllText(beside), "shared beside");
        Directory.Delete(root, true);
    }
    static void CheckLimitFiles(StringBuilder s, string tmp) {
        string v6 = Path.ChangeExtension(tmp, ".v6.ini"), old = "version=6\r\ntapms=300\r\nswipemin=9\r\n\r\n[profile]\r\nname=P\r\n"; File.Delete(v6);
        Config c = Loaded(tmp, old); byte[] before = File.ReadAllBytes(tmp);
        Expect(s, "version 6 limits fill every row", Kept(c), "300/0/0/9 300/25/0/9 300/40/0/9 300/70/0/9 log True 7");
        c.Save(tmp);
        Expect(s, "version 6 file is copied first", File.Exists(v6) && Convert.ToBase64String(File.ReadAllBytes(v6)) == Convert.ToBase64String(before) ? "v6" : "wrong", "v6");
        Expect(s, "only numbered keys are written", File.ReadAllText(tmp).Contains("\ntapms=") || File.ReadAllText(tmp).Contains("\nswipemin=") ? "old" : "numbered", "numbered");
        Expect(s, "a numbered key beats the old one in either order", Kept(Loaded(tmp, "version=8\r\ntapms2=400\r\ntapms=300\r\nswipemin=9\r\nswipemin3=12\r\n")),
            "300/0/0/9 400/25/0/9 300/40/0/12 300/70/0/9 log True 7");
        c = new Config();
        for (int f = 1; f <= 4; f++) { Limits l = c.Of(f); l.Tap = 200 + f * 10; l.Swipe = (5 + f) / 100f; if (f > 1) { l.Roll = 20 + f; l.Spacing = (10 + f) / 100f; } }
        c.Log = false; c.LogDays = 30; c.Save(tmp);
        Expect(s, "a save over a file leaves no temporary file", File.Exists(tmp + ".tmp") ? "left" : "gone", "gone");
        File.Delete(tmp); c.Save(tmp); Expect(s, "a first save makes the file", File.Exists(tmp) && !File.Exists(tmp + ".tmp") ? "made" : "wrong", "made");
        Expect(s, "limits survive save and load", Kept(Config.Load(tmp)), "210/0/0/6 220/22/12/7 230/23/13/8 240/24/14/9 log False 30");
        Expect(s, "out of range limits are clamped", Kept(Loaded(tmp, "version=7\r\ntapms1=1\r\ntapms2=9999\r\ntapms3=abc\r\nrollms2=1\r\nrollms3=999\r\nrollms4=\r\nspacing2=-5\r\nspacing3=90\r\nspacing4=NaN\r\nswipemin1=1\r\nswipemin2=99\r\nlog=yes\r\nlogdays=0\r\n")),
            "150/0/0/5 600/10/0/25 350/200/40/7 350/70/0/7 log True 1");
        Expect(s, "log days stop at 90", Loaded(tmp, "version=7\r\nlogdays=1000\r\n").LogDays.ToString(), "90");
        Func<Config, string> waits = delegate(Config k) { return k.Of(1).Hold + " " + k.Of(2).Hold + " " + k.Of(3).Hold + " " + k.Of(4).Hold; };
        Expect(s, "an old file gets the default hold wait", waits(Loaded(tmp, old)), "500 500 500 500");
        c = new Config(); for (int f = 1; f <= 4; f++) c.Of(f).Hold = 500 + f * 100; c.Save(tmp);
        Expect(s, "hold waits survive save and load", waits(Config.Load(tmp)), "600 700 800 900");
        Expect(s, "out of range hold waits are clamped", waits(Loaded(tmp, "version=9\r\nholdms1=1\r\nholdms2=9999\r\nholdms3=abc\r\n")), "200 1500 500 500");
        File.Delete(tmp); File.Delete(v6);
    }
    static string Banner(Config c, object value) {
        bool warn; string t = Conflicts.Evaluate(c, delegate(string n) { return value; }, out warn);
        return t.Length == 0 ? "nothing" : (warn ? "warning: " : "note: ") + t.Replace("\n", " / ");
    }
    static Config Acting(params string[] ids) {
        Config c = new Config(); Profile p = new Profile(); p.Name = "P"; c.Profiles.Add(p);
        foreach (string id in ids) { Zone z = new Zone(); z.Name = "Z" + (p.Zones.Count + 1); z.Act[id] = Deed.Key("x"); p.Zones.Add(z); }
        return c;
    }
    static void CheckConflicts(StringBuilder s) {
        string tap = "warning: Turned off, because Windows uses three-finger taps. / In: P > Z1 / To use them here, set three-finger taps to \"Nothing\" in Windows.";
        string swipe = "warning: Turned off, because Windows uses three-finger swipes. / In: P > Z1 / To use them here, set three-finger swipes to \"Nothing\" in Windows. This affects all directions.";
        string unknown = "warning: " + Conflicts.Unknown, scroll = "warning: Turned off here: two-finger swipe left in: P > Z1. To use them, turn off \"Drag two fingers to scroll\" in Windows.";
        object[] values = { 0, -1, 4, null };
        string[] ids = { "3-tap", "3-left", "2-left" };
        string[][] want = { new string[] { "nothing", tap, tap, unknown }, new string[] { "nothing", swipe, swipe, unknown }, new string[] { "nothing", scroll, scroll, "nothing" } };
        for (int i = 0; i < 3; i++) for (int v = 0; v < 4; v++) {
            string what = "conflict " + ids[i] + " value " + (values[v] ?? "missing");
            Expect(s, what, Banner(Acting(ids[i]), values[v]), want[i][v]);
            Expect(s, what + ", not configured", Banner(Acting("1-hold", "2-hold"), values[v]), "nothing");
        }
        Expect(s, "conflict value of wrong type", Banner(Acting("3-tap"), "1"), unknown);
        Expect(s, "conflict three zones", Banner(Acting("3-tap", "3-up", "3-tap"), -1),
            "warning: Turned off, because Windows uses three-finger taps and swipes. / In: P > Z1, P > Z2, and 1 more / To use them here, set three-finger taps and swipes to \"Nothing\" in Windows. This affects all directions.");
        string all = " This affects all directions.";
        Func<string, string, string, string> says = delegate(string what, string where, string more) { return "warning: Turned off, because Windows uses " + what + ". / In: " + where + " / To use them here, set " + what + " to \"Nothing\" in Windows." + more; };
        Expect(s, "conflict four taps", Banner(Acting("4-tap"), -1), says("four-finger taps", "P > Z1", ""));
        Expect(s, "conflict four swipes", Banner(Acting("4-upleft"), -1), says("four-finger swipes", "P > Z1", all));
        Expect(s, "conflict three and four taps", Banner(Acting("3-tap", "4-double"), -1), says("three- and four-finger taps", "P > Z1, P > Z2", ""));
        Expect(s, "conflict three taps, four swipes", Banner(Acting("3-double", "4-left"), -1), says("three-finger taps, and four-finger swipes", "P > Z1, P > Z2", all));
        Expect(s, "conflict holds", Banner(Acting("3-hold", "4-hold", "2-hold"), -1), "nothing");
        List<string> read = new List<string>(); bool warn;
        Conflicts.Evaluate(Acting("4-tap", "4-up"), delegate(string n) { read.Add(n); return 0; }, out warn);
        Expect(s, "four-finger settings read", string.Join(" ", read.ToArray()), "FourFingerTapEnabled FourFingerSlideEnabled");
        CheckBlocked(s);
    }
    // Windows settings with these on and the rest off.
    static Func<string, object> Only(params string[] on) { return delegate(string n) { return Array.IndexOf(on, n) >= 0 ? 1 : 0; }; }
    static string Greyed(Func<string, object> read) {
        List<string> r = new List<string>();
        for (int f = 1; f <= 4; f++) foreach (GestureDef g in GestureDef.All) if (GestureDef.Valid(f + "-" + g.Name) && Conflicts.Blocker(f + "-" + g.Name, read) != null) r.Add(f + "-" + g.Name);
        return string.Join(" ", r.ToArray());
    }
    static void CheckBlocked(StringBuilder s) {
        Expect(s, "two-finger tap greys", Greyed(Only("TwoFingerTapEnabled", "TapsEnabled")), "1-tap 1-double 2-tap 2-double 2-rollright 2-rollleft");
        Func<string, string, object, string> does = delegate(string id, string value, object v) { return Conflicts.Does(id, delegate(string n) { return n == value ? v : n == "TapsEnabled" ? (object)1 : null; }) ?? "-"; };
        Expect(s, "what Windows does with taps", does("1-tap", "", null) + "|" + does("1-double", "", null) + "|" + does("2-tap", "TwoFingerTapEnabled", 1) + "|" + does("2-rollright", "ZoomEnabled", 1) + "|" + does("1-hold", "", null),
            "Left-click|Double-click|Right-click|Pinch to zoom|-");
        Expect(s, "what Windows does with three- and four-finger taps", does("3-tap", "ThreeFingerTapEnabled", 1) + "|" + does("3-double", "ThreeFingerTapEnabled", 2) + "|" + does("4-tap", "FourFingerTapEnabled", 3) + "|" + does("4-rollleft", "FourFingerTapEnabled", 4) + "|" + does("3-tap", "ThreeFingerTapEnabled", 9) + "|" + does("3-tap", "ThreeFingerTapEnabled", 0),
            "Search|Action center|Play/pause|Middle-click|Windows custom action|-");
        Func<string, int, string> swipes = delegate(string fingers, int v) {
            List<string> got = new List<string>(); foreach (string way in new string[] { "up", "down", "left", "right" }) got.Add(does((fingers == "Three" ? "3-" : "4-") + way, fingers + "FingerSlideEnabled", v));
            return string.Join("|", got.ToArray());
        };
        Expect(s, "what Windows does with swipes: apps", swipes("Three", 1), "Task view|Show desktop|Switch apps|Switch apps");
        Expect(s, "what Windows does with swipes: desktops", swipes("Four", 2), "Task view|Show desktop|Switch desktops|Switch desktops");
        Expect(s, "what Windows does with swipes: audio", swipes("Three", 3), "Volume up|Volume down|Previous track|Next track");
        Expect(s, "what Windows does with swipes: custom", swipes("Four", 65535), "Windows custom action|Windows custom action|Windows custom action|Windows custom action");
        Expect(s, "a diagonal is one of its two directions", does("3-upleft", "ThreeFingerSlideEnabled", 1) + "|" + does("4-downright", "FourFingerSlideEnabled", 3), "Task view or switch apps|Volume down or next track");
        Expect(s, "two-finger tap needs tapping on", Greyed(Only("TwoFingerTapEnabled")), "");
        Expect(s, "one-finger tapping takes tap and double tap, not hold", Greyed(Only("TapsEnabled")), "1-tap 1-double");
        List<string> taken = new List<string>(Conflicts.Taken(Only("TapsEnabled"))); taken.Sort(StringComparer.Ordinal);
        Expect(s, "what Windows has taken", string.Join(" ", taken.ToArray()), "1-double 1-tap");
        CheckLocked(s);
        Expect(s, "three-finger tap greys", Greyed(Only("ThreeFingerTapEnabled")), "3-tap 3-double 3-rollright 3-rollleft");
        Expect(s, "four-finger tap greys", Greyed(Only("FourFingerTapEnabled")), "4-tap 4-double 4-rollright 4-rollleft");
        Expect(s, "three-finger swipes grey", Greyed(Only("ThreeFingerSlideEnabled")), "3-left 3-right 3-up 3-down 3-upleft 3-upright 3-downleft 3-downright");
        Expect(s, "four-finger swipes grey", Greyed(Only("FourFingerSlideEnabled")), "4-left 4-right 4-up 4-down 4-upleft 4-upright 4-downleft 4-downright");
        Expect(s, "pinch greys roll taps", Greyed(Only("ZoomEnabled")), "2-rollright 2-rollleft 3-rollright 3-rollleft 4-rollright 4-rollleft");
        Expect(s, "scrolling greys the two-finger swipes", Greyed(Only("PanEnabled")), "2-left 2-right 2-up 2-down 2-upleft 2-upright 2-downleft 2-downright");
        Expect(s, "what scrolling does and how to stop it", Conflicts.Does("2-upleft", Only("PanEnabled")) + "|" + Conflicts.Fix("2-left", Only("PanEnabled")), "Scroll|turn off \"Drag two fingers to scroll\"");
        Expect(s, "missing or unreadable greys nothing", Greyed(delegate(string n) { return null; }) + Greyed(delegate(string n) { return "1"; }), "");
        Func<string, object> both = Only("TwoFingerTapEnabled", "TapsEnabled", "ZoomEnabled");
        Expect(s, "every blocking setting is named", Conflicts.Blocker("2-rollright", both), "Tap with two fingers to right-click and Pinch to zoom");
        Expect(s, "a greyed tap is warned about", Banner(Acting("2-tap"), -1), "warning: Turned off here: two-finger tap in: P > Z1. To use them, turn off \"Tap with two fingers to right-click\" in Windows.");
        bool warn;
        Expect(s, "greyed roll taps are warned about", Conflicts.Evaluate(Acting("2-rollright", "3-rollleft"), Only("ZoomEnabled", "ThreeFingerSlideEnabled"), out warn).Replace("\n", " / ") + " " + warn,
            "Turned off here: two-finger tap left to right, three-finger tap right to left in: P > Z1, P > Z2. To use them, turn off \"Pinch to zoom\" in Windows. True");

        Zone z = new Zone(); bool on = true;
        Func<string, object> read = delegate(string n) { return on && (n == "TwoFingerTapEnabled" || n == "TapsEnabled") ? 1 : 0; };
        using (ActionDialog d = new ActionDialog(z, null, read)) {
            ComboBox fingers = (ComboBox)d.Controls.Find("fingers", true)[0], kind = (ComboBox)d.Controls.Find("gesture", true)[0];
            Control why = d.Controls.Find("blocked", true)[0];
            Expect(s, "add skips the one-finger taps Windows has", d.Id + " " + why.Text.Contains("single finger"), "1-hold True");
            fingers.SelectedIndex = 1;
            Expect(s, "a greyed gesture is not offered first", d.Id, "2-hold");
            kind.SelectedIndex = 0;
            Expect(s, "a greyed gesture cannot be chosen", d.Id + " " + kind.SelectedIndex, "2-hold 2");
            Expect(s, "the dialog says what to turn off", why.Text.Contains("Tap with two fingers to right-click") ? "yes" : why.Text, "yes");
            on = false; kind.SelectedIndex = 0;
            Expect(s, "a setting turned off takes effect at once", d.Id, "2-tap");
        }
        on = true; z.Act["2-tap"] = Deed.Key("x");
        using (ActionDialog d = new ActionDialog(z, "2-tap", read)) {
            ComboBox kind = (ComboBox)d.Controls.Find("gesture", true)[0];
            kind.SelectedIndex = 1;
            Expect(s, "editing a greyed gesture keeps it", d.Id + " " + d.Controls.Find("ok", true)[0].Enabled, "2-tap True");
            kind.SelectedIndex = 2; kind.SelectedIndex = 0;
            Expect(s, "and it can be chosen again", d.Id, "2-tap");
        }
        Zone o = new Zone(); o.Override.Add("1-tap");
        using (ActionDialog d = new ActionDialog(o, null, read))
            Expect(s, "an overridden gesture is not greyed in the editor", d.Id, "1-tap");
    }
    static void CheckLocked(StringBuilder s) {
        Config c = new Config(); Profile p = new Profile(); p.Name = "P"; Zone z = new Zone(); z.Name = "Z1"; z.R = z.B = 1;
        z.Act["1-tap"] = Deed.Key("x"); z.Act["1-double"] = Deed.Key("y"); p.Zones.Add(z); c.Profiles.Add(p);
        c.Locked = Conflicts.Taken(Only("TapsEnabled")).Contains;
        Func<Profile, bool> any = delegate { return true; };
        Func<string> seen = delegate {
            string id; Zone q = c.Resolve(new string[] { "1-tap" }, .5f, .5f, any, out id);
            return (c.Find("1-tap", .5f, .5f, any) != null) + " " + c.HasOne(.5f, .5f, any) + " " + (q != null);
        };
        Expect(s, "a locked gesture is as if it had no action", seen() + " " + Run(c, .5f, .5f, .5f, .5f, 120, 1), "False False False 1-tap");
        z.Override.Add("1-tap");
        Expect(s, "an override unlocks it", seen() + " " + Run(c, .5f, .5f, .5f, .5f, 120, 1) + " " + (c.Find("1-double", .5f, .5f, any) != null), "True True True 1-tap x False");
        z.Override.Clear(); c.Locked = Conflicts.Taken(Only()).Contains;
        Expect(s, "it comes back when Windows lets go", seen(), "True True True");

        Zone swipes = new Zone(); swipes.R = swipes.B = 1; swipes.Act["3-left"] = Deed.Key("x");
        Config w = new Config(); Profile wp = new Profile(); wp.Zones.Add(swipes); w.Profiles.Add(wp);
        bool free = w.HasSwipe(3, .5f, .5f, any); w.Locked = Conflicts.Taken(Only("ThreeFingerSlideEnabled")).Contains;
        Expect(s, "a locked swipe does not hold the pointer", free + " " + w.HasSwipe(3, .5f, .5f, any), "True False");

        swipes.Act.Clear(); swipes.Act["2-left"] = Deed.Key("x"); w.Locked = Conflicts.Taken(Only("PanEnabled")).Contains;
        string kept = Path.GetTempFileName(); Deed saved; w.Save(kept);
        Expect(s, "scrolling locks a swipe and saving keeps its action", w.HasSwipe(2, .5f, .5f, any) + " " + (w.Find("2-left", .5f, .5f, any) != null) + " " + (Config.Load(kept).Profiles[0].Zones[0].Act.TryGetValue("2-left", out saved) ? saved.Value : "lost"), "False False x");
        File.Delete(kept);

        Zone mine = new Zone(); mine.R = mine.B = 1; mine.Act["1-tap"] = Deed.Key("LButton"); mine.Act["2-tap"] = Deed.Key("Ctrl+C"); mine.Act["3-up"] = Deed.Key("LButton");
        Config o = new Config(); Profile op = new Profile(); op.Zones.Add(mine); o.Profiles.Add(op);
        o.Barred = delegate(Zone q, string g) { return !InOwnWindow(q, g); };
        Expect(s, "only a tap that clicks works in CornerTap's own window", (o.Find("1-tap", .5f, .5f, any) != null) + " " + (o.Find("2-tap", .5f, .5f, any) != null) + " " + (o.Find("3-up", .5f, .5f, any) != null), "True False False");

        z.Override.Add("1-tap");
        Expect(s, "an overridden gesture is warned about as a clash", Banner(c, 1).Contains("It clashes with one-finger tap in: P > Z1") + " " + Banner(c, 1).Contains("Turned off here: one-finger double tap"), "True True");
        Zone copy = z.Clone(); copy.Override.Add("1-double");
        Expect(s, "a copied zone has its own overrides", z.Override.Count.ToString(), "1");
        string tmp = Path.Combine(Path.GetTempPath(), "cornertap-override-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".ini");
        z.Override.Add("1-double"); c.Save(tmp);
        Zone back = Config.Load(tmp).Profiles[0].Zones[0];
        Expect(s, "overrides survive save and reload", back.Override.Count + " " + back.Override.Contains("1-tap") + " " + back.Override.Contains("1-double") + " " + File.ReadAllText(tmp).Contains("override=1-double,1-tap"), "2 True True True");
        File.WriteAllText(tmp, File.ReadAllText(tmp).Replace("override=1-double,1-tap", "override=3-upleft,nonsense,4-rollleft,1-rollleft,2-left"));
        List<string> loaded = new List<string>(Config.Load(tmp).Profiles[0].Zones[0].Override); loaded.Sort(StringComparer.Ordinal);
        Expect(s, "any gesture's override loads, and nonsense does not", string.Join(" ", loaded.ToArray()), "2-left 3-upleft 4-rollleft");
        Zone far = z.Clone(); far.Override.Clear(); far.Override.Add("4-rollleft"); far.Override.Add("3-up"); Config fc = new Config(); Profile fp = new Profile(); fp.Zones.Add(far); fc.Profiles.Add(fp); fc.Save(tmp);
        List<string> round = new List<string>(Config.Load(tmp).Profiles[0].Zones[0].Override); round.Sort(StringComparer.Ordinal);
        Expect(s, "other overrides survive save and reload", string.Join(" ", round.ToArray()), "3-up 4-rollleft");
        File.Delete(tmp);

        Config own = Acting("3-tap", "4-left"); own.Profiles[0].Zones[0].Override.Add("3-tap"); own.Profiles[0].Zones[1].Override.Add("4-left");
        Expect(s, "overridden three- and four-finger gestures clash, not turned off", Banner(own, 1), "warning: In Windows, set three-finger taps to \"Nothing\". It clashes with three-finger tap in: P > Z1 / In Windows, set four-finger swipes to \"Nothing\". It clashes with four-finger swipe left in: P > Z2");
        own = Acting("3-rollleft", "2-left"); own.Profiles[0].Zones[0].Override.Add("3-rollleft"); own.Profiles[0].Zones[1].Override.Add("2-left");
        string said = Banner(own, 1);
        Expect(s, "overridden roll taps and scrolling swipes clash too", said.Contains("Turned off") + " " + said.Contains("turn off \"Pinch to zoom\". It clashes with three-finger") + " " + said.Contains("turn off \"Drag two fingers to scroll\". It clashes with two-finger swipe left"), "False True True");
    }
    static void CheckOpening(StringBuilder s) {
        Func<int> notes = delegate { int n = 0; foreach (Form f in Application.OpenForms) if (f is Opening && f.Visible) n++; return n; };
        string seen = "";
        Opening.While(delegate { seen += notes(); Opening.While(delegate { seen += " twice"; }); });
        Expect(s, "opening notice shows once while the window is made", seen + " " + notes(), "1 0");
        try { Opening.While(delegate { throw new InvalidOperationException(); }); } catch (InvalidOperationException) { }
        seen = ""; Opening.While(delegate { seen += notes(); });
        Expect(s, "opening notice goes after an error", seen + " " + notes(), "1 0");
        // A gesture row's drop-down gets its window only when first shown: the row is laid out before that.
        using (DarkCombo now = new DarkCombo())
        using (DarkCombo later = new DarkCombo(true)) {
            int made = 0; later.HandleCreated += delegate { made++; };
            now.Font = later.Font = SettingsForm.UiFont;
            int high = later.Tall; bool early = later.IsHandleCreated;
            IntPtr h = later.Handle; h = now.Handle;
            Expect(s, "drop-down made late", early + " " + made + " " + (high == now.Height) + " " + (later.Height == now.Height) + " " + (later.ItemHeight == now.ItemHeight), "False 1 True True True");
        }
    }
    static void Check(string iniPath, string outPath) {
        StringBuilder s = new StringBuilder(); Config c = Config.Load(iniPath);
        // No test reaches Task Scheduler, Program Files, the Run key or a UAC prompt.
        AdminMode.Current = FakeAdmin(Path.Combine(Path.GetTempPath(), "CornerTap-check-none"), new List<string>(), new string[1]);
        Launch.Raised = false;
        uint n = 0, sz = (uint)Marshal.SizeOf(typeof(RDL)); GetRawInputDeviceList(null, ref n, sz); RDL[] l = new RDL[n]; GetRawInputDeviceList(l, ref n, sz);
        foreach (RDL d in l) if (d.type == 2) { Pad p = new Pad(d.h); if (p.Valid) s.AppendLine("Trackpad: " + p.Info + ", up to " + Pad.MaxContacts + " fingers (0 = not told)"); }
        s.AppendLine("--- settings as loaded ---"); s.Append(c.Text()); s.AppendLine("--- tests ---");
        string tmp = outPath + ".ini"; c.Save(tmp); Expect(s, "settings survive save and reload", Config.Load(tmp).Text() == c.Text() ? "same" : "different", "same"); File.Delete(tmp);
        Config k = new Config(); Zone a = new Zone(); a.T = .7f; a.R = 1; a.B = 1; string[] g = { "tap", "left", "right", "up", "down" };
        for (int f = 1; f <= 3; f++) foreach (string x in g) a.Act[f + "-" + x] = Deed.Key("x"); Profile kp = new Profile(); kp.Zones.Add(a); k.Profiles.Add(kp);
        for (int f = 1; f <= 3; f++) {
            Expect(s, f + " finger tap", Run(k, .5f, .85f, .5f, .85f, 120, f), f + "-tap x");
            Expect(s, f + " finger left", Run(k, .5f, .85f, .4f, .85f, 200, f), f + "-left x");
            Expect(s, f + " finger right", Run(k, .5f, .85f, .6f, .85f, 200, f), f + "-right x");
            Expect(s, f + " finger up", Run(k, .5f, .85f, .5f, .6f, 200, f), f + "-up x");
            Expect(s, f + " finger down", Run(k, .5f, .75f, .5f, .95f, 200, f), f + "-down x");
        }
        Expect(s, "outside every zone", Run(k, .5f, .3f, .5f, .3f, 120, 1), "1-tap"); Expect(s, "slow move", Run(k, .5f, .85f, .7f, .85f, 900, 1), "none"); Expect(s, "long touch", Run(k, .5f, .85f, .5f, .85f, 900, 1), "none");
        Config pc = new Config(); string[,] defs = { { "firefox", "Gmail", "gmail" }, { "firefox", "YouTube", "youtube" }, { "firefox.exe; chrome", "", "firefox" }, { "", "", "everywhere" } };
        for (int i = 0; i < 4; i++) {
            Profile p = new Profile(); p.Apps = defs[i, 0]; p.InApps = p.Apps.Length > 0; p.Title = defs[i, 1]; Zone z = new Zone(); z.R = z.B = 1; z.Act["1-tap"] = Deed.Key(defs[i, 2]); if (i == 3) z.Act["2-tap"] = Deed.Key("fallback"); p.Zones.Add(z); pc.Profiles.Add(p);
        }
        string[,] wins = { { "Inbox - Gmail - Mozilla Firefox", "firefox", "gmail" }, { "Cats - YouTube - Mozilla Firefox", "Firefox", "youtube" }, { "News - Mozilla Firefox", "firefox", "firefox" }, { "Cats - YouTube - Google Chrome", "chrome", "firefox" }, { "Untitled - Notepad", "notepad", "everywhere" } };
        for (int i = 0; i < 5; i++) { string wt = wins[i, 0], wa = wins[i, 1]; Expect(s, "profile for " + wt, pc.Find("1-tap", .5f, .5f, delegate(Profile p) { return p.Matches(wt, wa); }).Act["1-tap"].Value, wins[i, 2]); }
        Expect(s, "undefined gesture falls back", pc.Find("2-tap", .5f, .5f, delegate(Profile p) { return p.Matches("Inbox - Gmail", "firefox"); }).Act["2-tap"].Value, "fallback");
        for (int i = 0; i < KeySender.Presets.GetLength(0); i++) { try { KeySender.Parse(KeySender.Presets[i, 1]); } catch (Exception) { Expect(s, "preset " + KeySender.Presets[i, 0], "bad", "good"); } }
        Expect(s, "captured keys", KeySender.FromPress(Keys.Shift | Keys.Oemcomma) + " " + KeySender.FromPress(Keys.J) + " " + KeySender.FromPress(Keys.Control | Keys.Right) + " " + KeySender.FromPress(Keys.Space), "< j Ctrl+Right Space");
        Expect(s, "click actions use the mouse", KeySender.Describe("LButton") + " " + KeySender.Describe("RButton") + " " + KeySender.Describe("MButton"), "m2 m4 m8 m16 m32 m64");
        Expect(s, "modified click", KeySender.Describe("Ctrl+LButton"), "k17 m2 m4 k17");
        ClickGate q = new ClickGate(); q.Arm(100); bool ok = q.Down(0x201, 110, false); q.Arm(300); ok &= q.Up(0x202); ok &= q.Down(0x201, 310, false); ok &= q.Up(0x202);
        Expect(s, "double tap clicks", ok ? "blocked" : "leaked", "blocked"); Expect(s, "click a second later", q.Down(0x201, 1300, false) ? "blocked" : "allowed", "allowed");
        CheckConflicts(s);
        CheckGestures(s);
        CheckHolds(s);
        CheckRolls(s);
        CheckLimits(s);
        CheckSequencer(s);
        CheckOpening(s);
        CheckLog(s, outPath);
        CheckQuiet(s);
        CheckButtonHold(s);
        CheckDragMove(s);
        CheckWatch(s);
        CheckDrag(s);
        CheckList(s);
        CheckClipped(s);
        CheckFiles(s, outPath);
        CheckSharedIni(s);
        CheckDeeds(s, outPath);
        CheckRunner(s);
        CheckPopup(s);
        CheckEditor(s);
        CheckMouseSettings(s, outPath);
        CheckScrollConfig(s, outPath);
        CheckScroll(s);
        CheckTheme(s);
        CheckPicture(s);
        CheckRows(s);
        CheckMsg(s);
        CheckAdmin(s);
        s.AppendLine(fails == 0 ? "ALL PASSED" : fails + " FAILED"); File.WriteAllText(outPath, s.ToString());
    }
    [DllImport("user32.dll", EntryPoint = "SendMessage")] static extern IntPtr Send(IntPtr h, int msg, IntPtr w, IntPtr l);
    static double Light(Color c) {
        Func<int, double> part = delegate(int v) { double x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
        return 0.2126 * part(c.R) + 0.7152 * part(c.G) + 0.0722 * part(c.B);
    }
    static double Contrast(Color a, Color b) { double x = Light(a), y = Light(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
    // The message boxes: MessageBox's buttons and results, and a long text at each scale. Never shown.
    static void CheckMsg(StringBuilder s) {
        MessageBoxButtons[] sets = { MessageBoxButtons.OK, MessageBoxButtons.OKCancel, MessageBoxButtons.YesNo, MessageBoxButtons.YesNoCancel };
        string[] want = { "ok: OK OK", "ok cancel: OK Cancel", "yes no: Yes none", "yes no cancel: Yes Cancel" };
        StringBuilder b = new StringBuilder("Could not save: C:\\" + new string('a', 120) + " "); while (b.Length < 400) b.Append("is in use by another program. ");
        string text = b.ToString(0, 400), huge = string.Join("\r\n", new string[60]).Replace("\r\n", text + "\r\n");
        float dpi; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96;
        for (int i = 0; i < sets.Length; i++) {
            using (MsgBox f = new MsgBox(null, "Save your changes?", "CornerTap", sets[i])) {
                List<string> names = new List<string>(); foreach (Control c in f.Controls.Find("bar", true)[0].Controls) names.Add(c.Name);
                Expect(s, "message buttons and results " + sets[i], string.Join(" ", names.ToArray()) + ": " + f.AcceptButton.DialogResult + " " + (f.CancelButton == null ? "none" : f.CancelButton.DialogResult.ToString()), want[i]);
            }
            foreach (float t in new float[] { 1f, 1.25f, 1.5f })
                foreach (bool small in new bool[] { false, true }) {
                    Rectangle room = small ? new Rectangle(0, 0, 800, 600) : new Rectangle(0, 0, 4000, 3000);
                    using (MsgBox f = new MsgBox(null, small ? huge : text, "CornerTap", sets[i]))
                    using (Form host = Unshown(f)) {
                        f.Room = room; f.Zoom(t / dpi);
                        string on = (small ? " on a small screen, " : ", ") + sets[i] + " at " + (int)(t * 100) + "%";
                        Expect(s, "long message is laid out" + on, Uneven(f) + string.Join("; ", Clipped.Find(f).ToArray()), "");
                        Expect(s, "long message stays on screen" + on, f.Width <= room.Width && f.Height <= room.Height ? "yes" : f.Size.ToString(), "yes");
                        Expect(s, "only too tall a message scrolls" + on, ((ScrollableControl)f.Controls.Find("body", true)[0]).AutoScroll.ToString(), small.ToString());
                    }
                }
        }
    }
    static void ClickLink(LinkLabel link) {
        typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(link, new object[] { new LinkLabelLinkClickedEventArgs(link.Links[0]) });
    }
    // The gesture rows: one for every gesture, what each drop-down does, and what Windows or the zone's edges take away.
    static void CheckRows(StringBuilder s) {
        Config c = new Config(); Profile pr = new Profile(); pr.Name = "P"; Zone z = new Zone(); z.R = .8f; z.B = 1; // short of the right edge
        z.Act["2-double"] = Deed.Key("A"); z.Act["2-tap"] = Deed.Key("Ctrl+F24"); pr.Zones.Add(z); c.Profiles.Add(pr);
        Func<Control, bool> open = delegate(Control x) { for (; !(x is SettingsForm); x = x.Parent) if (!Clipped.Shown(x)) return false; return true; };
        Action<Action<SettingsForm, Func<string, Control>>> with = delegate(Action<SettingsForm, Func<string, Control>> act) {
            using (SettingsForm f = new SettingsForm(c, "", null, delegate { }))
            using (Form host = Unshown(f)) {
                f.Read = Only(); f.Warn();
                act(f, delegate(string n) { return f.Controls.Find(n, true)[0]; });
            }
        };
        Func<Func<string, Control>, string, DarkCombo> box = delegate(Func<string, Control> get, string id) { return (DarkCombo)get("action-" + id); };
        Action<DarkCombo, string> pick = delegate(DarkCombo d, string item) { d.Confirm(d.Items.IndexOf(item)); };
        Func<SettingsForm, string, string> has = delegate(SettingsForm f, string id) { Deed d; return f.Selected.Act.TryGetValue(id, out d) ? d.Type + " " + d.Value : "none"; };

        with(delegate(SettingsForm f, Func<string, Control> get) {
            int once = 0; for (int n = 1; n <= 4; n++) foreach (GestureDef g in GestureDef.All) if (GestureDef.Fits(g.Kind, n) && f.Controls.Find("action-" + n + "-" + g.Name, true).Length == 1) once++;
            Expect(s, "every gesture has one row", once.ToString(), "54");
            int placed = 0; string counts = "", order = "";
            for (int n = 1; n <= 4; n++) {
                foreach (GestureDef g in GestureDef.All) if (GestureDef.Fits(g.Kind, n)) {
                    Control col = get("gesture-" + n + "-" + g.Name).Parent;
                    if (col.Name == "column" + n + "-" + (g.Kind <= GKind.Roll ? 0 : 1) && col.Parent.Name == "page" + n) placed++;
                }
                for (int side = 0; side < 2; side++) { int rows = 0; foreach (Control r in get("column" + n + "-" + side).Controls) if (r is GestureRow) rows++; counts += rows + " "; }
            }
            foreach (Control r in get("column2-0").Controls) order += r.Name.Replace("gesture-2-", "").Replace("column-title2-0", r.Text) + " ";
            Expect(s, "each gesture is on its tab and in its column", placed.ToString(), "54");
            Expect(s, "rows per tab and column", counts, "3 12 5 8 5 8 5 8 ");
            Expect(s, "the order of the taps", order, "Taps tap double hold rollright rollleft ");
            Expect(s, "the tabs count what the zone sets", get("fingers1").Text + "|" + get("fingers2").Text + "|" + get("fingers3").Text + "|" + get("fingers4").Text, "1 finger|2 fingers (2)|3 fingers|4 fingers");
            Expect(s, "it starts on 1 finger", ((RadioButton)get("fingers1")).Checked + " " + open(get("action-1-tap")) + " " + open(get("action-2-double")) + " " + Clipped.Shown(get("help")), "True True False False");
            ((RadioButton)get("fingers2")).Checked = true;
            Expect(s, "a tab shows its own rows and note", open(get("action-1-tap")) + " " + open(get("action-2-double")) + " " + open(get("action-2-hold")) + " " + Clipped.Shown(get("help")), "False True True True");
            Expect(s, "the closed box names the action", box(get, "2-double").Shows + "|" + box(get, "1-tap").Shows, "A|Nothing");
            Expect(s, "Edit is for what the list does not have", Clipped.Shown(get("edit-2-double")) + " " + Clipped.Shown(get("edit-2-tap")) + " " + Clipped.Shown(get("edit-1-tap")), "True True False");
            DarkCombo hold = box(get, "1-hold");
            Expect(s, "mouse holds are for holds only", hold.Items.Contains("Hold left button") + " " + box(get, "1-tap").Items.Contains("Hold left button") + " " + hold.Items[hold.Items.Count - 1], "True False Screenshot");
            Expect(s, "a row's screen reader name", box(get, "2-double").AccessibleName, "Two fingers, double tap");
            Expect(s, "nothing to save yet", get("save").Enabled.ToString(), "False");
            foreach (string id in new string[] { "1-tap", "2-double" }) {
                DarkCombo d = box(get, id); IntPtr h = d.Handle; int at = d.SelectedIndex; string before = has(f, id);
                Send(h, 0x100, (IntPtr)(int)Keys.Down, IntPtr.Zero); Send(h, 0x20A, (IntPtr)(-120 << 16), IntPtr.Zero);
                Expect(s, "arrows and wheel leave the closed " + id + " alone", (d.SelectedIndex == at) + " " + (has(f, id) == before), "True True");
            }
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            string on = "";
            for (int n = 1; n <= 4; n++) foreach (GestureDef g in GestureDef.All) if (GestureDef.Fits(g.Kind, n) && box(get, n + "-" + g.Name).Items.Contains("Scroll...")) on += n + "-" + g.Name + " ";
            Expect(s, "Scroll is for straight swipes with more than one finger", on, "2-left 2-right 2-up 2-down 3-left 3-right 3-up 3-down 4-left 4-right 4-up 4-down ");
            string started = ""; f.Editor = delegate(ActionDialog d) {
                ComboBox types = (ComboBox)d.Controls.Find("type", true)[0]; started = types.GetItemText(types.SelectedItem) + " " + d.ActiveControl.Name;
                typeof(ActionDialog).GetMethod("Accept", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(d, null); return DialogResult.OK;
            };
            ((RadioButton)get("fingers3")).Checked = true; pick(box(get, "3-up"), "Scroll...");
            Expect(s, "Scroll... opens the editor and sets the gesture", started + " / " + has(f, "3-up").Trim() + " / " + box(get, "3-up").SelectedItem + " " + Clipped.Shown(get("edit-3-up")), "Scroll speed / Scroll / Scroll... True");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            Control row = get("gesture-1-tap").Parent; pick(box(get, "1-tap"), "Left click");
            Expect(s, "a preset sets the gesture", has(f, "1-tap") + " " + get("save").Enabled + " " + (get("gesture-1-tap").Parent == row) + " " + Clipped.Shown(get("edit-1-tap")), "Key LButton True True False");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            ((RadioButton)get("fingers2")).Checked = true; pick(box(get, "2-double"), "Nothing");
            Expect(s, "Nothing removes, and the row stays", has(f, "2-double") + " " + get("save").Enabled + " " + open(get("action-2-double")) + " " + get("fingers2").Text, "none True True 2 fingers (1)");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            pick(box(get, "1-hold"), "Hold right button");
            Expect(s, "a mouse hold sets the gesture", has(f, "1-hold") + " " + get("save").Enabled + " " + Clipped.Shown(get("edit-1-hold")), "HoldButton right True False");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            string started = ""; f.Editor = delegate(ActionDialog d) { ComboBox types = (ComboBox)d.Controls.Find("type", true)[0]; started = types.GetItemText(types.SelectedItem); return DialogResult.Cancel; };
            DarkCombo d1 = box(get, "1-tap"); pick(d1, "Toggle...");
            Expect(s, "the editor opens on the picked type", started.StartsWith("Toggle").ToString(), "True");
            Expect(s, "cancel changes nothing", has(f, "1-tap") + " " + get("save").Enabled + " " + d1.SelectedItem, "none False Nothing");
            f.Editor = delegate(ActionDialog d) { return DialogResult.Cancel; };
            typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(get("edit-2-tap"), new object[] { EventArgs.Empty });
            Expect(s, "cancelling Edit changes nothing", has(f, "2-tap") + " " + get("save").Enabled, "Key Ctrl+F24 False");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            f.Read = Only("TwoFingerTapEnabled", "TapsEnabled"); f.Warn();
            DarkCombo set = box(get, "2-tap"), free = box(get, "3-tap");
            f.Read = Only("TwoFingerTapEnabled", "ThreeFingerTapEnabled", "TapsEnabled"); f.Warn();
            Expect(s, "a locked unset row", free.Enabled + " " + Clipped.Shown(get("windows-3-tap")) + " " + get("windows-3-tap").Text + " " + Clipped.Shown(get("override-3-tap")) + " " + Clipped.Shown(get("warn-3-tap")), "False True Set by Windows True False");
            Expect(s, "a locked set row is greyed, warned about and keeps its action", set.Enabled + " " + set.Shows + " " + Clipped.Shown(get("warn-2-tap")) + " " + Clipped.Shown(get("edit-2-tap")) + " " + has(f, "2-tap") + " " + (get("gesturename-2-tap").ForeColor == Theme.Greyed), "False Ctrl+F24 True False Key Ctrl+F24 True");
            Expect(s, "a locked row is read out", set.AccessibleDescription + "|" + free.AccessibleDescription, "Ctrl+F24. Set by Windows|Set by Windows");
            string said = "This gesture is controlled by Windows. To use it here, set three-finger taps to \"Nothing\" in Windows touchpad settings.";
            foreach (string part in new string[] { "gesture-3-tap", "gesturename-3-tap", "action-3-tap", "windows-3-tap" })
                Expect(s, "the tooltip on " + part, f.tip.GetToolTip(get(part)), said);
            RadioButton two = (RadioButton)get("fingers2"), three = (RadioButton)get("fingers3");
            Expect(s, "a tab warns for a set gesture Windows has, not for an unset one", (two.Image != null) + " " + f.tip.GetToolTip(two) + " " + (three.Image == null) + " " + f.tip.GetToolTip(three).Length, "True Two fingers, tap: Set by Windows\nTwo fingers, double tap: Set by Windows True 0");
            f.Read = Only(); f.Warn();
            Expect(s, "the tab's warning goes with the row's", (two.Image == null) + " " + f.tip.GetToolTip(two).Length, "True 0");
            Expect(s, "a row is usable again once Windows lets go", free.Enabled + " " + free.SelectedItem + " " + Clipped.Shown(get("windows-3-tap")) + " " + f.tip.GetToolTip(free).Length, "True Nothing False 0");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            ((RadioButton)get("fingers2")).Checked = true; f.Read = Only("PanEnabled"); f.Warn();
            Expect(s, "a swipe Windows scrolls with", box(get, "2-left").Enabled + " " + get("windowsdoes-2-left").Text + " " + Clipped.Shown(get("windowsdoes-2-left")) + " " + Clipped.Shown(get("action-2-left")) + " " + Clipped.Shown(get("windows-2-left")) + " " + Clipped.Shown(get("override-2-left")) + " " + box(get, "2-tap").Enabled, "False Scroll True False True True True");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            f.Read = Only("TapsEnabled"); f.Warn();
            DarkCombo one = box(get, "1-tap");
            Expect(s, "a locked one-finger tap offers Override", one.Enabled + " " + Clipped.Shown(get("override-1-tap")) + " " + Clipped.Shown(get("override-1-double")) + " " + box(get, "1-hold").Enabled, "False True True True");
            Resized(f, new Size(960, 660)); Expect(s, "locked rows are laid out", Laid(f, new Size(960, 660)), "");
            LinkLabel over = (LinkLabel)get("override-1-tap");
            f.Asker = delegate { return DialogResult.Yes; };
            ClickLink(over);
            Expect(s, "Override unlocks that gesture only", one.Enabled + " " + Clipped.Shown(over) + " " + Clipped.Shown(get("windows-1-tap")) + " " + box(get, "1-double").Enabled + " " + get("save").Enabled, "True False False False True");
            Expect(s, "an overridden row says Windows also uses it", f.tip.GetToolTip(one), "Windows also uses this gesture.");
            pick(one, "Copy");
            Expect(s, "an overridden row works as normal", has(f, "1-tap").StartsWith("Key") + " " + f.Selected.Override.Contains("1-tap"), "True True");
            pick(one, "Nothing");
            Expect(s, "Nothing removes the override", has(f, "1-tap") + " " + f.Selected.Override.Count + " " + one.Enabled + " " + Clipped.Shown(over), "none 0 False True");
        });
        // The warning's three answers, and Undo.
        with(delegate(SettingsForm f, Func<string, Control> get) {
            ((RadioButton)get("fingers2")).Checked = true; f.Read = Only("TwoFingerTapEnabled", "TapsEnabled"); f.Warn();
            LinkLabel over = (LinkLabel)get("override-2-tap"), undo = (LinkLabel)get("undo-2-tap");
            DialogResult answer = DialogResult.Cancel; int opened = 0; string asked = "";
            f.Touchpad = delegate { opened++; };
            f.Asker = delegate(MsgBox b) {
                asked = (b.Controls.Find("say", true)[0].Text == SettingsForm.OverrideWarning) + " ";
                foreach (Button answerer in b.Controls.Find("bar", true)[0].Controls) asked += answerer.Text + "=" + answerer.DialogResult + ";";
                asked += " " + b.AcceptButton.DialogResult + " " + b.CancelButton.DialogResult;
                return answer;
            };
            Func<string> state = delegate { return f.Selected.Override.Count + " " + opened + " " + box(get, "2-tap").Enabled + " " + Clipped.Shown(over) + " " + Clipped.Shown(undo) + " " + get("save").Enabled + " " + has(f, "2-tap"); };
            ClickLink(over);
            Expect(s, "the warning's words and buttons", asked, "True Cancel=Cancel;Proceed Anyway=Yes;Open Windows touchpad settings=No; Cancel Cancel");
            Expect(s, "Cancel changes nothing", state(), "0 0 False True False False Key Ctrl+F24");
            answer = DialogResult.No; ClickLink(over);
            Expect(s, "Open Windows touchpad settings opens them and overrides nothing", state(), "0 1 False True False False Key Ctrl+F24");
            answer = DialogResult.Yes; ClickLink(over);
            Expect(s, "Proceed Anyway overrides", state(), "1 1 True False True True Key Ctrl+F24");
            f.Read = Only(); f.Warn();
            Expect(s, "no Undo once Windows lets go", Clipped.Shown(undo) + " " + Clipped.Shown(over), "False False");
            f.Read = Only("TwoFingerTapEnabled", "TapsEnabled"); f.Warn(); ClickLink(undo);
            Expect(s, "Undo locks the row and keeps the action", state(), "0 1 False True False True Key Ctrl+F24");
        });
        z.Override.Add("2-tap");
        with(delegate(SettingsForm f, Func<string, Control> get) {
            ((RadioButton)get("fingers2")).Checked = true; f.Read = Only("TwoFingerTapEnabled", "TapsEnabled"); f.Warn();
            string before = get("save").Enabled.ToString(); ClickLink((LinkLabel)get("undo-2-tap"));
            Expect(s, "Undo marks the settings unsaved", before + " " + get("save").Enabled + " " + f.Selected.Override.Count, "False True 0");
        });
        z.Override.Clear();
        // The links at each scale, on every tab, locked and overridden. The zones' own overrides are taken out again.
        float scale; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96;
        foreach (float t in new float[] { 1f, 1.25f, 1.5f }) {
            foreach (bool overridden in new bool[] { false, true }) {
                if (overridden) for (int n = 1; n <= 4; n++) foreach (GestureDef g in GestureDef.All) if (GestureDef.Fits(g.Kind, n)) z.Override.Add(n + "-" + g.Name);
                with(delegate(SettingsForm f, Func<string, Control> get) {
                    f.Read = delegate { return 1; }; f.Zoom(t / scale); f.Warn();
                    foreach (Size size in new Size[] { new Size((int)(960 * t), (int)(660 * t)), new Size((int)(1200 * t), (int)(800 * t)) })
                        for (int n = 1; n <= 4; n++) {
                            ((RadioButton)get("fingers" + n)).Checked = true; Resized(f, size);
                            string id = n + "-tap", shown = Clipped.Shown(get("windows-" + id)) + " " + Clipped.Shown(get("override-" + id)) + " " + Clipped.Shown(get("undo-" + id));
                            Expect(s, (overridden ? "overridden" : "locked") + " rows on tab " + n + " at " + (int)(t * 100) + "%, " + size.Width, shown + " " + Laid(f, size), overridden ? "False False True " : "True True False ");
                        }
                });
                z.Override.Clear();
            }
            using (MsgBox f = new MsgBox(null, SettingsForm.OverrideWarning, "CornerTap", MessageBoxButtons.YesNoCancel,
                    MsgBox.Answer("cancel", "Cancel", DialogResult.Cancel), MsgBox.Answer("proceed", "Proceed Anyway", DialogResult.Yes), MsgBox.Answer("open", "Open Windows touchpad settings", DialogResult.No)))
            using (Form host = Unshown(f)) {
                f.Room = new Rectangle(0, 0, 1280, 720); f.Zoom(t / scale);
                Control bar = f.Controls.Find("bar", true)[0]; int inside = 0; foreach (Control part in bar.Controls) if (part.Left >= 0 && part.Right <= bar.Width) inside++;
                Expect(s, "the override warning fits at " + (int)(t * 100) + "%", inside + " " + (f.Width <= 1280) + " " + Uneven(f) + string.Join("; ", Clipped.Find(f).ToArray()), "3 True ");
            }
        }
        with(delegate(SettingsForm f, Func<string, Control> get) {
            Expect(s, "an edge out of reach cannot be set", box(get, "1-edgeright").Enabled + " " + get("why-1-edgeright").Text, "False Zone must touch the right edge");
            Expect(s, "an edge in reach can", box(get, "1-edgeleft").Enabled + " " + Clipped.Shown(get("why-1-edgeleft")), "True False");
        });
        z.Act["1-edgeright"] = Deed.Key("A");
        with(delegate(SettingsForm f, Func<string, Control> get) {
            Expect(s, "a set edge out of reach stays editable", box(get, "1-edgeright").Enabled + " " + Clipped.Shown(get("warn-1-edgeright")) + " " + get("why-1-edgeright").Text, "True True Zone must touch the right edge");
            RadioButton one = (RadioButton)get("fingers1");
            Expect(s, "the tab warns of the edge too", one.Text + " " + (one.Image != null) + " " + f.tip.GetToolTip(one), "1 finger (1) True One finger, swipe from right edge: Zone must touch the right edge");
        });
        z.Act.Remove("1-edgeright");

        // The open tab, the finger notes and Ctrl+Tab.
        Config two_ = new Config();
        for (int i = 0; i < 2; i++) {
            Profile p = new Profile(); p.Name = "P" + i; two_.Profiles.Add(p);
            for (int j = 0; j < 2; j++) { Zone each = new Zone(); each.Name = "Z" + j; if (j == 1) each.Act["3-tap"] = Deed.Key("A"); p.Zones.Add(each); }
        }
        int contacts = Pad.MaxContacts; Config first = c; c = two_;
        with(delegate(SettingsForm f, Func<string, Control> get) {
            Func<string> at = delegate { string r = ""; for (int n = 1; n <= 4; n++) if (((RadioButton)get("fingers" + n)).Checked) r += n; return r + " " + open(get("action-" + r + "-tap")); };
            ((RadioButton)get("fingers3")).Checked = true;
            ((ListBox)get("zonelist")).SelectedIndex = 1;
            Expect(s, "the tab stays when the zone changes", at() + " " + get("fingers3").Text, "3 True 3 fingers (1)");
            ((ListBox)get("profile")).SelectedIndex = 1;
            Expect(s, "the tab stays when the profile changes", at() + " " + get("fingers3").Text, "3 True 3 fingers");
            foreach (int most in new int[] { 0, 2, 3 }) {
                Pad.MaxContacts = most; f.Warn(); string seen = "";
                for (int n = 1; n <= 4; n++) { ((RadioButton)get("fingers" + n)).Checked = true; seen += Clipped.Shown(get("fingersreported")) ? "y" : "n"; }
                Expect(s, "the finger note on tabs above " + most, seen, most == 0 ? "nnnn" : most == 2 ? "nnyy" : "nnny");
            }
            Expect(s, "the note's words", get("fingersreported").Text, "This trackpad reports up to 3 fingers.");
            System.Reflection.MethodInfo cmd = typeof(Control).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Func<string, Keys, string> key = delegate(string from, Keys k) { return (bool)cmd.Invoke(get(from), new object[] { new Message(), k }) + " " + at(); };
            Expect(s, "Ctrl+Tab goes round the tabs", key("profilename", Keys.Control | Keys.Tab) + " " + key("save", Keys.Control | Keys.Tab), "True 1 True True 2 True");
            Expect(s, "Ctrl+Shift+Tab goes back", key("zonelist", Keys.Control | Keys.Shift | Keys.Tab) + " " + key("action-1-tap", Keys.Control | Keys.Shift | Keys.Tab), "True 1 True True 4 True");
            f.Page(true);
            Expect(s, "Ctrl+Tab leaves the tabs alone on the tuning page", key("tuning", Keys.Control | Keys.Tab), "False 4 False");
        });
        Pad.MaxContacts = contacts; c = first;

        Action<Control> press = delegate(Control b) { typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(b, new object[] { EventArgs.Empty }); };
        Action<ActionDialog> move = delegate(ActionDialog d) { // to a 3-finger swipe up
            ComboBox n = (ComboBox)d.Controls.Find("fingers", true)[0], g = (ComboBox)d.Controls.Find("gesture", true)[0];
            n.SelectedIndex = 2; for (int i = 0; i < g.Items.Count; i++) if (g.GetItemText(g.Items[i]).StartsWith("Swipe up")) { g.SelectedIndex = i; break; }
        };
        with(delegate(SettingsForm f, Func<string, Control> get) {
            f.Editor = delegate(ActionDialog d) { move(d); press(d.Controls.Find("ok", true)[0]); return d.DialogResult; };
            press(get("edit-2-tap"));
            Expect(s, "a moved action opens its new tab", has(f, "2-tap") + " " + has(f, "3-up") + " " + open(get("action-3-up")) + " " + ((RadioButton)get("fingers3")).Checked + " " + get("fingers2").Text + " " + get("fingers3").Text, "none Key Ctrl+F24 True True 2 fingers (1) 3 fingers (1)");
            Expect(s, "the moved action is read out", box(get, "3-up").AccessibleDescription, "Ctrl+F24");
        });
        with(delegate(SettingsForm f, Func<string, Control> get) {
            f.Updated = 0; f.Warn(); f.Warn();
            Expect(s, "unchanged rows are left alone", f.Updated.ToString(), "0");
            pick(box(get, "1-tap"), "Copy");
            Expect(s, "only the changed row is drawn again", f.Updated.ToString(), "1");
            Expect(s, "Edit says which gesture", get("edit-2-tap").AccessibleName, "Edit: " + GestureDef.Full("2-tap"));
            Expect(s, "a custom action is read out", box(get, "2-tap").AccessibleDescription + "|" + box(get, "2-double").AccessibleDescription + "|" + box(get, "1-hold").AccessibleDescription, "Ctrl+F24|A|");
        });

        // Every tab with everything set and long values, then with nothing set.
        Pad.MaxContacts = 3; c = Crowded();
        foreach (string kind in new string[] { "set", "unset" }) {
            if (kind == "unset") c.Profiles[0].Zones[0].Act.Clear();
            with(delegate(SettingsForm f, Func<string, Control> get) {
                for (int n = 1; n <= 4; n++) {
                    ((RadioButton)get("fingers" + n)).Checked = true;
                    Resized(f, new Size(960, 660)); Expect(s, kind + " tab, " + n + " fingers", Laid(f, new Size(960, 660)), "");
                }
            });
        }
        Pad.MaxContacts = contacts;
    }
    // The picture's keys and clicks, its marks, the empty states, renaming and its least height.
    static void CheckPicture(StringBuilder s) {
        using (PadView pad = new PadView()) {
            pad.Size = new Size(561, 329);
            Zone a = new Zone(), b = new Zone(); a.Name = "A"; a.L = .2f; a.R = .6f; a.T = .2f; a.B = .6f; b.Name = "B"; b.L = .4f; b.R = .8f; b.T = .4f; b.B = .8f;
            List<Zone> zones = new List<Zone>(); zones.Add(a); zones.Add(b); pad.Zones = zones; pad.Sel = 0;
            int picked = 0, edited = 0; pad.Picked += delegate { picked++; }; pad.Edited += delegate { edited++; };
            Func<Zone, string> at = delegate(Zone z) { return Math.Round(z.L * 100) + " " + Math.Round(z.T * 100) + " " + Math.Round(z.R * 100) + " " + Math.Round(z.B * 100); };
            pad.Press(Keys.PageDown); string seen = pad.Sel + " "; pad.Press(Keys.PageDown); seen += pad.Sel + " "; pad.Press(Keys.PageUp);
            Expect(s, "PageDown and PageUp pick a zone", seen + pad.Sel + " " + picked, "1 0 1 3");
            pad.Sel = 0; pad.Press(Keys.Right);
            Expect(s, "Right moves 1%", at(a) + " " + edited, "21 20 61 60 1");
            pad.Press(Keys.Shift | Keys.Right); pad.Press(Keys.Shift | Keys.Down);
            Expect(s, "Shift and arrows move the right and bottom edge", at(a) + " " + edited, "21 20 62 61 3");
            Expect(s, "the picture reports the zone", pad.AccessibleName, "Trackpad, zone A, left 21%, top 20%, width 41%, height 41%");
            a.L = .6f; a.R = 1; a.T = 0; a.B = .08f; edited = 0;
            pad.Press(Keys.Right); pad.Press(Keys.Up); pad.Press(Keys.Shift | Keys.Right); pad.Press(Keys.Shift | Keys.Up);
            Expect(s, "keys stop at the pad's edge and the minimum size", at(a) + " " + edited, "60 0 100 8 0");
            a.L = .2f; a.R = .6f; a.T = .2f; a.B = .6f; pad.Sel = -1;
            Point both = new Point(280, 164); seen = "";
            for (int i = 0; i < 3; i++) { pad.Down(both, true); pad.Up(); seen += pad.Sel; }
            Expect(s, "a second click goes to the zone under", seen, "010");
            edited = 0; pad.Down(both, true); pad.MoveTo(new Point(both.X + 56, both.Y)); pad.Up();
            Expect(s, "a drag moves and picks nothing else", pad.Sel + " " + at(a) + " " + edited, "0 30 20 70 60 1");
            // The focus scrolls the parent 60 up: the same spot on the screen is then 60 further down the pad.
            edited = 0; pad.ClickAt(both, true, delegate { pad.Top -= 60; });
            pad.MoveTo(new Point(both.X, both.Y + 60)); pad.Up(); pad.Top += 60;
            Expect(s, "a click that scrolls moves nothing", at(a) + " " + edited, "30 20 70 60 0");
            edited = 0; pad.Down(both, false); pad.MoveTo(new Point(both.X + 56, both.Y)); pad.Up();
            Expect(s, "a right button drag moves nothing", at(a) + " " + edited, "30 20 70 60 0");
            edited = 0; pad.Down(both, true);
            typeof(Control).GetMethod("OnMouseCaptureChanged", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(pad, new object[] { EventArgs.Empty });
            pad.MoveTo(new Point(both.X + 56, both.Y)); pad.Up();
            Expect(s, "a lost mouse capture ends the drag", at(a) + " " + edited, "30 20 70 60 0");
        }
        Config kept = new Config(); Profile one1 = new Profile(); Zone zone = new Zone(); zone.Name = "Z"; zone.R = zone.B = .5f; one1.Zones.Add(zone); kept.Profiles.Add(one1);
        using (SettingsForm f = new SettingsForm(kept, "", null, delegate { }))
        using (Form host = Unshown(f)) {
            f.RenameZone(); f.Controls.Find("zonename", true)[0].Text = "Other";
            typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(f.Controls.Find("zonename", true)[0], new object[] { new KeyEventArgs(Keys.Escape) });
            Expect(s, "Esc leaves an unchanged profile clean", f.Controls.Find("save", true)[0].Enabled.ToString(), "False");
        }
        string blank = "";
        using (Bitmap b = new Bitmap(40, 28))
        using (Graphics g = Graphics.FromImage(b))
            for (int f = 1; f <= 4; f++) foreach (GestureDef def in GestureDef.All) {
                string id = f + "-" + def.Name; if (!GestureDef.Valid(id)) continue;
                g.Clear(Color.Black); PadView.DrawMark(g, new RectangleF(0, 0, 40, 28), id, Color.White);
                bool any = false; for (int x = 0; x < 40 && !any; x++) for (int y = 0; y < 28 && !any; y++) any = b.GetPixel(x, y).R > 100;
                if (!any) blank += id + " ";
            }
        Expect(s, "every gesture has a mark", blank, "");
        string drawn = "";
        foreach (int side in new int[] { 16, 128 }) { // 256 is a PNG, which Icon.ToBitmap does not read; the list below has it
            using (Icon icon = AppIcon.Load(new Size(side, side)))
            using (Bitmap b = icon.ToBitmap()) { Color lime = b.GetPixel(side * 170 / 256, side * 170 / 256); drawn += b.Width + " " + (lime.G > 200 && lime.B < 100) + " "; }
        }
        Expect(s, "the icon loads small and large", drawn, "16 True 128 True ");
        using (Stream ico = typeof(AppIcon).Assembly.GetManifestResourceStream("CornerTap.ico"))
        using (BinaryReader r = new BinaryReader(ico)) {
            r.ReadInt32(); string sizes = ""; int count = r.ReadInt16();
            for (int i = 0; i < count; i++) { int side = r.ReadByte(); sizes += (side == 0 ? 256 : side) + " "; r.ReadBytes(15); }
            Expect(s, "the icon has every size", sizes, "16 20 24 32 40 48 64 128 256 ");
        }

        using (SettingsForm f = new SettingsForm(new Config(), "", null, delegate { })) {
            Func<string, Control> one = delegate(string n) { return f.Controls.Find(n, true)[0]; };
            Func<string> state = delegate { return one("emptytext").Text + " " + Clipped.Shown(one("gesturearea")) + " " + Clipped.Shown(one("addfirstzone")) + " " + Clipped.Shown(one("pad")); };
            Expect(s, "no profiles", state(), "Add a profile to start False False False");
        }
        Config c = new Config(); c.Profiles.Add(new Profile());
        using (SettingsForm f = new SettingsForm(c, "", null, delegate { }))
        using (Form host = Unshown(f)) {
            Func<string, Control> one = delegate(string n) { return f.Controls.Find(n, true)[0]; };
            Expect(s, "no zones hide the list", Clipped.Shown(one("zoneside")).ToString(), "False");
            Expect(s, "no zones", one("emptytext").Text + " " + Clipped.Shown(one("gesturearea")) + " " + Clipped.Shown(one("addfirstzone")) + " " + Clipped.Shown(one("pad")), "Add a zone to start False True False");
            Resized(f, new Size(1200, 800)); Expect(s, "the empty picture fits", Laid(f, new Size(1200, 800)), "");
            typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(one("addfirstzone"), new object[] { EventArgs.Empty });
            Expect(s, "the first zone shows the rows", Clipped.Shown(one("gesturearea")) + " " + Clipped.Shown(one("pad")) + " " + Clipped.Shown(one("empty")) + " " + Clipped.Shown(one("zonelist").Parent), "True True False True");

            f.RenameZone();
            Expect(s, "Rename shows the name box in the list", Clipped.Shown(one("zonename").Parent)+ " " + (one("zonename").Parent.Parent == one("zonelist")) + " " + one("zonename").Text, "True True Zone 1");
            one("zonename").Text = "Corner";
            typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(one("zonename"), new object[] { new KeyEventArgs(Keys.Escape) });
            Expect(s, "Esc restores the name", Clipped.Shown(one("zonename").Parent)+ " " + ((ListBox)one("zonelist")).Text, "False Zone 1");

            Func<bool> changed = delegate { return one("save").Enabled; };
            f.RenameZone(); one("zonename").Text = "Other";
            typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(one("zonename"), new object[] { new KeyEventArgs(Keys.Escape) });
            Expect(s, "Esc keeps earlier changes unsaved", changed().ToString(), "True");

            float k; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96;
            Size small = new Size((int)(960 * k), (int)(660 * k)); Resized(f, small);
            Expect(s, "the picture and the rows keep a least height", (one("pad").Height >= (int)(155 * k)) + " " + (one("gesturearea").Height >= (int)(160 * k)), "True True");
            // The rows scroll under the tabs; the page does not. A short window takes height from the picture.
            ScrollableControl page = (ScrollableControl)one("content"), area = (ScrollableControl)one("gestures"); Control pic = one("pad");
            Func<string> fit = delegate { return (area.Height >= (int)(112 * k) - 1) + " " + area.VerticalScroll.Visible + " " + page.VerticalScroll.Visible; };
            Expect(s, "the least size keeps three rows and no page scroll", fit() + " " + (pic.Height >= (int)(160 * k)), "True True False True");
            Resized(f, new Size((int)(1200 * k), (int)(1600 * k))); Expect(s, "a tall window gives the picture the rest", fit() + " " + (pic.Height > (int)(300 * k)), "True False False True");
            Expect(s, "the drop-down is level with the name box", one("active").Top.ToString(), one("profilenameframe").Top.ToString());
            Expect(s, "the list is beside the pad and as high", (one("zoneside").Left > one("pad").Right) + " " + (one("zoneside").Height == one("pad").Height) + " " + (one("zoneside").Width == (int)(180 * k)), "True True True");
            Resized(f, new Size((int)(800 * k), (int)(660 * k)));
            Expect(s, "a narrow window narrows the list beside the pad", (one("zoneside").Left > one("pad").Right) + " " + (one("zoneside").Width == (int)(140 * k)) + " " + Laid(f, f.Size), "True True ");
        }
        // The window as it is used: a gesture Windows also has, so the banner shows.
        Config taken = new Config(); Profile tp = new Profile(); Zone tz = new Zone(); tz.Name = "Zone 1"; tz.R = tz.B = .5f;
        tz.Act["1-tap"] = tz.Act["3-tap"] = Deed.Key("LWin"); tp.Zones.Add(tz); taken.Profiles.Add(tp);
        using (SettingsForm f = new SettingsForm(taken, "", null, delegate { }))
        using (Form host = Unshown(f)) {
            Func<string, Control> one = delegate(string n) { return f.Controls.Find(n, true)[0]; };
            float k; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96;
            ScrollableControl page = (ScrollableControl)one("content"), area = (ScrollableControl)one("gestures"); Control pic = one("pad");
            f.Read = delegate(string n) { return 1; }; f.Warn();
            Resized(f, new Size((int)(1200 * k), (int)(800 * k)));
            Expect(s, "at the default size the picture is large and the rows scroll", Clipped.Shown(one("banner")) + " " + (pic.Height >= (int)(300 * k) && pic.Height <= (int)(340 * k)) + " " + (area.Height >= (int)(112 * k) - 1) + " " + area.VerticalScroll.Visible + " " + page.VerticalScroll.Visible, "True True True True False");
            ((RadioButton)one("fingers3")).Checked = true;
            Func<string> row = delegate { return Clipped.Shown(one("action-3-tap")) + " " + Clipped.Shown(one("windowsdoes-3-tap")) + " " + one("windowsdoes-3-tap").Text; };
            Expect(s, "a gesture Windows has says what Windows does", row() + " " + Clipped.Shown(one("windows-3-tap")), "False True Search True");
            f.Read = delegate(string n) { return n == "ThreeFingerTapEnabled" ? 4 : 1; }; f.Warn();
            Expect(s, "it follows a change in Windows", row(), "False True Middle-click");
            f.Read = delegate(string n) { return 0; }; f.Warn();
            Expect(s, "the drop-down comes back", row() + " " + ((DarkCombo)one("action-3-tap")).Shows, "True False  LWin");
            f.Read = delegate(string n) { return 1; }; f.Warn();
            ((RadioButton)one("fingers1")).Checked = true;
            // A scroll position is only taken by a control that has been made, as on a window that is up.
            typeof(Control).GetMethod("CreateControl", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new Type[] { typeof(bool) }, null).Invoke(area, new object[] { true });
            area.AutoScrollPosition = new Point(0, 10000); int down = -area.AutoScrollPosition.Y;
            ((RadioButton)one("fingers2")).Checked = true;
            Expect(s, "another tab starts at the top", (down > 0) + " " + area.AutoScrollPosition.Y, "True 0");
            area.AutoScrollPosition = new Point(0, 10000); down = -area.AutoScrollPosition.Y;
            typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(one("addzone"), new object[] { EventArgs.Empty });
            Expect(s, "another zone starts at the top", (down > 0) + " " + area.AutoScrollPosition.Y, "True 0");
        }
        CheckBanner(s);
        CheckZones(s);
    }
    // The warning banner: only on the finger tabs it is about, with all of its headline to be read.
    static void CheckBanner(StringBuilder s) {
        Config c = new Config(); Profile p = new Profile(); p.Name = "P"; Zone z = new Zone(); z.Name = "Z"; z.R = z.B = .5f;
        z.Act["2-tap"] = Deed.Key("A"); z.Act["3-tap"] = Deed.Key("B"); p.Zones.Add(z); c.Profiles.Add(p);
        float dpi; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96;
        foreach (float t in new float[] { 1f, 1.25f, 1.5f }) {
            string at = " at " + (int)(t * 100) + "%";
            using (SettingsForm f = new SettingsForm(c, "", null, delegate { }))
            using (Form host = Unshown(f)) {
                Func<string, Control> one = delegate(string n) { return f.Controls.Find(n, true)[0]; };
                ScrollableControl page = (ScrollableControl)one("content"); Control banner = one("banner"), words = one("warning");
                f.Read = Only("TwoFingerTapEnabled", "TapsEnabled", "ThreeFingerTapEnabled"); f.Zoom(t / dpi); f.Warn();
                foreach (Size size in new Size[] { new Size((int)(960 * t), (int)(660 * t)), new Size((int)(1200 * t), (int)(800 * t)) }) {
                    string on = " " + size.Width + "x" + size.Height + at;
                    string seen = ""; int hidden = 0;
                    for (int n = 1; n <= 4; n++) {
                        ((RadioButton)one("fingers" + n)).Checked = true; Resized(f, size);
                        seen += Clipped.Shown(banner) ? "y" : "n";
                        if (!Clipped.Shown(banner)) { hidden = page.AutoScrollMinSize.Height; continue; }
                        string detail = f.tip.GetToolTip(words);
                        Expect(s, "the headline on tab " + n + on, words.Text, "Some of your gestures are set by Windows. You can disable individual gestures in Windows touchpad settings to control them here without conflict.");
                        Expect(s, "the details are the tab's on tab " + n + on, detail.Contains("two-finger") + " " + detail.Contains("three-finger"), n == 2 ? "True False" : "False True");
                        Expect(s, "the headline is whole on tab " + n + on, (words.Height >= words.GetPreferredSize(new Size(words.Width, 0)).Height) + " " + (words.Bottom <= banner.Height) + " " + Laid(f, size), "True True ");
                        Expect(s, "the banner takes its room on tab " + n + on, (page.AutoScrollMinSize.Height - hidden == banner.Height + banner.Margin.Vertical).ToString(), "True");
                        Expect(s, "the banner's buttons are in the window on tab " + n + on, InWindow(f, "details") + " " + InWindow(f, "touchpad"), "True True");
                    }
                    Expect(s, "the banner is only on its tabs" + on, seen, "nyyn");
                }
            }
        }
    }
    // The zone list: its order is the layers, changed by dragging, keys and menu.
    static void CheckZones(StringBuilder s) {
        Config c = new Config(), saved = null; c.Profiles.Clear(); Profile p = new Profile();
        foreach (string n in new string[] { "A", "B", "C" }) { Zone z = new Zone(); z.Name = n; z.R = z.B = .5f; p.Zones.Add(z); }
        c.Profiles.Add(p);
        string ini = Path.Combine(Path.GetTempPath(), "cornertap-zones-" + Guid.NewGuid().ToString("N") + ".ini");
        System.Reflection.MethodInfo press = typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        System.Reflection.MethodInfo key = typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        using (SettingsForm f = new SettingsForm(c, ini, null, delegate(Config got) { saved = got; }))
        using (Form host = Unshown(f)) {
            Func<string, Control> one = delegate(string n) { return f.Controls.Find(n, true)[0]; };
            Resized(f, new Size(1200, 800));
            SideList list = (SideList)one("zonelist"); PadView pad = (PadView)one("pad");
            Func<string> written = delegate {
                f.Save(); string r = "";
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(saved.Text(), "\\[zone\\]\r\nname=([^\r\n]*)")) r += m.Groups[1].Value + ";";
                return r;
            };
            Func<string> rows = delegate { string r = ""; foreach (object item in list.Items) r += (string)item + ";"; return r; };
            Func<int, Point> middle = delegate(int row) { Rectangle b = list.GetItemRectangle(row); return new Point(b.X + b.Width / 2, b.Y + b.Height / 2); };
            Func<int, Point> low = delegate(int row) { Rectangle b = list.GetItemRectangle(row); return new Point(b.X + b.Width / 2, b.Bottom - 2); };
            Func<string> menu = delegate { string r = ""; foreach (ToolStripItem item in f.ZoneMenu().Items) r += item.Enabled ? "1" : "0"; return r; };
            Expect(s, "the zones in file order, the first chosen", rows() + " " + list.SelectedIndex + " " + list.AccessibleName, "A;B;C; 0 Zones");
            list.Mouse(0x201, middle(1)); list.Mouse(0x200, low(1)); list.Mouse(0x202, low(1));
            Expect(s, "a zone dropped in place changes nothing", rows() + " " + one("save").Enabled, "A;B;C; False");
            list.Mouse(0x201, middle(0)); list.Mouse(0x200, low(2)); list.Mouse(0x202, low(2));
            Expect(s, "a drag changes the zone order", written() + " " + list.SelectedIndex + " " + f.Selected.Name, "B;C;A; 2 A");
            list.Key(Keys.Alt | Keys.Up);
            Expect(s, "Alt+Up changes the zone order", written() + " " + list.SelectedIndex + " " + pad.Sel, "B;A;C; 1 1");
            list.Key(Keys.Alt | Keys.Down);
            Expect(s, "Alt+Down changes it back", written() + " " + list.SelectedIndex, "B;C;A; 2");
            Expect(s, "the last zone's menu", menu(), "11110");
            f.ZoneMenu().Items[3].PerformClick();
            Expect(s, "Move up in the menu", rows() + " " + menu(), "B;A;C; 11111");
            list.SelectedIndex = 0;
            Expect(s, "the list picks the pad's zone", pad.Sel + " " + f.Selected.Name + " " + menu(), "0 B 11101");
            pad.Press(Keys.PageDown);
            Expect(s, "the pad picks the list's row", list.SelectedIndex + " " + f.Selected.Name, "1 A");
            key.Invoke(list, new object[] { new KeyEventArgs(Keys.F2) });
            Expect(s, "F2 renames over the row", Clipped.Shown(one("zonename").Parent)+ " " + one("zonename").Text + " " + list.GetItemRectangle(1).IntersectsWith(one("zonename").Parent.Bounds), "True A True");
            Expect(s, "renaming clips nothing", Laid(f, f.Size), "");
            one("zonename").Text = "Edge";
            key.Invoke(one("zonename"), new object[] { new KeyEventArgs(Keys.Enter) });
            Expect(s, "Enter keeps the name", Clipped.Shown(one("zonename").Parent)+ " " + rows() + " " + written(), "False B;Edge;C; B;Edge;C;");
            press.Invoke(one("addzone"), new object[] { EventArgs.Empty });
            Expect(s, "a new zone goes on top", rows() + " " + list.SelectedIndex, "Zone 4;B;Edge;C; 0");
            list.SelectedIndex = 2; f.ZoneMenu().Items[1].PerformClick();
            Expect(s, "a duplicate goes on top", rows() + " " + list.SelectedIndex, "Edge copy;Zone 4;B;Edge;C; 0");
        }
        Config alone = new Config(); alone.Profiles.Clear(); Profile q = new Profile(); q.Zones.Add(new Zone()); alone.Profiles.Add(q);
        using (SettingsForm f = new SettingsForm(alone, ini, null, delegate { })) {
            string r = ""; foreach (ToolStripItem item in f.ZoneMenu().Items) r += item.Enabled ? "1" : "0";
            Expect(s, "one zone cannot move", r, "11100");
        }
        File.Delete(ini);
    }
    static void CheckTheme(StringBuilder s) {
        using (Panel host = Host(300, 100))
        using (DarkCombo c = new DarkCombo()) {
            host.Controls.Add(c); c.Items.AddRange(new object[] { "alpha", "beta", "gamma" }); c.SelectedIndex = 1; c.ConfirmOnly = true;
            int chosen = 0; c.Chosen += delegate { chosen++; };
            IntPtr h = c.Handle;
            Send(h, 0x100, (IntPtr)(int)Keys.Down, IntPtr.Zero); Expect(s, "a closed list ignores the down arrow", c.SelectedIndex + " " + chosen, "1 0");
            Send(h, 0x102, (IntPtr)'g', IntPtr.Zero); Expect(s, "a closed list ignores typing", c.SelectedIndex + " " + chosen, "1 0");
            Send(h, 0x20A, (IntPtr)(-120 << 16), IntPtr.Zero); Expect(s, "a closed list ignores the wheel", c.SelectedIndex + " " + chosen, "1 0");
            c.Confirm(2); Expect(s, "a confirmed pick is told once", c.SelectedIndex + " " + chosen, "2 1");
            System.Reflection.MethodInfo drop = typeof(ComboBox).GetMethod("OnDropDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            drop.Invoke(c, new object[] { EventArgs.Empty }); string rows = (c.DropDownHeight - 2) / c.ItemHeight + " ";
            for (int i = 0; i < 20; i++) c.Items.Add("more");
            drop.Invoke(c, new object[] { EventArgs.Empty });
            Expect(s, "a list is as tall as its entries, 16 at most", rows + (c.DropDownHeight - 2) / c.ItemHeight, "3 16");
            if (!SystemInformation.HighContrast) using (Bitmap b = new Bitmap(c.Width, c.Height)) {
                c.DrawToBitmap(b, new Rectangle(Point.Empty, c.Size));
                Expect(s, "the dark box shows in a bitmap", b.GetPixel(2, c.Height / 2).ToArgb().ToString("x8"), Theme.Field.ToArgb().ToString("x8"));
            }
        }
        if (SystemInformation.HighContrast) return; // the colours are the system's
        Color[] fore = { Theme.Text, Theme.Secondary, Theme.Accent }, back = { Theme.Window, Theme.Panel, Theme.Field };
        string low = "";
        for (int i = 0; i < fore.Length; i++) for (int j = 0; j < back.Length; j++) if (Contrast(fore[i], back[j]) < 4.5) low += i + " on " + j + "; ";
        if (Contrast(Theme.OnAccent, Theme.Accent) < 4.5) low += "on accent; ";
        if (Contrast(Theme.Border, Theme.Window) < 3) low += "border; ";
        Expect(s, "theme contrast", low, "");
    }
    static void CheckPopup(StringBuilder s) {
        // A touch on the pad when a popup opens, or one that starts while it is open.
        Config k = Of(Full(0, "1-tap", "1-hold", "1-right"));
        Func<Profile, bool> any = delegate { return true; };
        Recognizer q = Down(1); string before = q.MaybeSwipe(k, 1, 50, any).ToString(); q.UseUp();
        Expect(s, "a used up touch gives no hold and holds no pointer", before + " " + q.MaybeSwipe(k, 1, 50, any) + " " + q.HoldDue(600), "True False False");
        q.Update(0, false, 0, 0, 100);
        Expect(s, "a used up touch gives no gesture at its lift", q.Finish(100, Taps(350)) == null ? "none" : "tap", "none");
        q.Update(0, true, .4f, .5f, 1000); q.Update(0, false, 0, 0, 1080);
        Expect(s, "the next touch counts again", q.Finish(1080, Taps(350)) == null ? "none" : "tap", "tap");
        q = Down(1); q.HoldDue(500); q.UseUp();
        Expect(s, "the opening hold keeps blocking until the lift", q.Holding(600) + " " + q.Held, "True True");
        q = Down(1); q.UseUp(); q.Expire(3000); q.Update(0, true, .4f, .5f, 3000);
        Expect(s, "a resting finger stays used up after a silence", q.Used + " " + q.HoldDue(3600), "True False");

        // Held clicks go out before the popup opens.
        Deed menu = Made(DeedType.Popup, "", Deed.Key("a"));
        Config c = Of(Full(0, "1-tap=a", "1-double=b")); c.Profiles[0].Zones[0].Act["1-tap"] = menu; IntPtr w = IntPtr.Zero;
        Func<Sequencer> tapped = delegate {
            Sequencer n = Seq(c); n.Run = delegate(string g, string id, Zone z, Point p) { log.Append(z == null ? g + " -;" : "popup;"); };
            Touched(n, "1-tap", .7f, 0); n.Start(200, w); n.Keep(new ClickGate().Keep(0x201, Point.Empty), true); return n;
        };
        Sequencer seq = tapped(); Recognizer two = new Recognizer(); two.Update(0, true, .7f, .5f, 200); two.Update(1, true, .76f, .5f, 200); seq.Watch(two, 210, w);
        Expect(s, "click held during a touch goes before the popup", log.ToString(), "click LButton;popup;");
        seq = tapped(); seq.Result(new string[] { "1-left" }, .7f, .5f, Point.Empty, 280, w);
        Expect(s, "and when the touch ends as something else", log.ToString(), "click LButton;popup;1-left -;");

        // A pick runs with the window that was in front at opening.
        Fake f = new Fake(); IntPtr under = new IntPtr(7); Deed chosen = null;
        Deed choices = Made(DeedType.Popup, "", Made(DeedType.Text, "hi"), Deed.Key("LButton"));
        Action<Deed> pick = delegate(Deed d) {
            chosen = d; f.Log.Length = 0; ThreadStart job = null;
            Picked(d, under, new Point(3, 4), delegate(Point p) { f.Log.Append("move " + p.X + "," + p.Y + ";"); }, delegate(Deed e, IntPtr win, Point p) { job = f.R.Accept(e, win, p); });
            if (job != null) job();
        };
        f.Front = under; using (ActionPopup m = new ActionPopup(choices, under, pick)) m.Choose(0);
        Expect(s, "a pick runs its choice", (chosen == choices.Kids[0]) + " " + f.Log, "True text hi;");
        using (ActionPopup m = new ActionPopup(choices, under, pick)) m.Choose(1);
        Expect(s, "a picked click moves the pointer back first", f.Log.ToString(), "move 3,4;key LButton@3,4;");
        f.Front = new IntPtr(8); using (ActionPopup m = new ActionPopup(choices, under, pick)) m.Choose(0);
        Expect(s, "a pick is for the window in front at opening", f.Log.ToString(), "");
        ThreadStart running = f.R.Accept(Deed.Key("a"), f.Front, Point.Empty); string busy = f.R.Busy.ToString(); running();
        Expect(s, "the runner says when it is busy", busy + " " + f.R.Busy, "True False");

        // Placement, never shown.
        Rectangle area = new Rectangle(-6000, -6000, 500, 300);
        Expect(s, "a popup opens beside the point", ActionPopup.Beside(new Point(-5900, -5900), new Size(100, 50), area).ToString(), new Point(-5892, -5892).ToString());
        Expect(s, "and is pushed back at the edges", ActionPopup.Beside(new Point(-5501, -5701), new Size(100, 50), area) + " " + ActionPopup.Beside(new Point(-7000, -7000), new Size(100, 50), area),
            new Point(-5600, -5750) + " " + new Point(-6000, -6000));
        Deed many = Made(DeedType.Popup, "");
        for (int i = 0; i < Deed.MaxChoices; i++) {
            Deed d = Made(DeedType.Text, Filled("Long typed text ")); if (i % 2 == 0) d.Name = Filled(i % 4 == 0 ? "W" : "Long choice name "); many.Kids.Add(d);
        }
        using (ActionPopup m = new ActionPopup(many, under, pick)) {
            m.Fit(new Point(-5510, -5710), area);
            Expect(s, "12 long choices stay on the screen", area.Contains(m.Bounds) ? "yes" : m.Bounds.ToString(), "yes");
            Expect(s, "12 long choices are not cut off", string.Join("; ", Clipped.Find(m).ToArray()), "");
            Control rows = m.Controls[0].Controls[0];
            Expect(s, "a list too tall scrolls", rows.Controls.Count + " " + (rows.Height > m.Controls[0].Height) + " " + ((ScrollableControl)m.Controls[0]).VerticalScroll.Visible, "12 True True");
        }
        using (ActionPopup m = new ActionPopup(Made(DeedType.Popup, "", Deed.Key("a"), Made(DeedType.Text, "hi")), under, pick)) {
            m.Fit(new Point(-5900, -5900), area);
            Expect(s, "unnamed choices show their label", m.Controls[0].Controls[0].Controls[0].Text + " / " + m.Controls[0].Controls[0].Controls[1].Text, "a / Type: hi");
            Expect(s, "a short popup needs no scrolling", ((ScrollableControl)m.Controls[0]).VerticalScroll.Visible + " " + Faults(m), "False ");
            Control list = m.Controls[0].Controls[0]; // the panel colour, which is the system one in high contrast
            Expect(s, "the popup has the panel background", m.Controls[0].BackColor + " " + list.BackColor + " " + list.Controls[0].BackColor, Theme.Panel + " " + Theme.Panel + " " + Theme.Panel);
        }
    }
    static void CheckList(StringBuilder s) {
        Zone z = new Zone(); z.L = .3f; z.R = .7f; z.T = .3f; z.B = 1;
        foreach (string id in new string[] { "2-tap", "1-edgebottom", "1-left", "1-double" }) z.Act[id] = Deed.Key("x");
        Expect(s, "list order", string.Join(" ", z.Ids().ToArray()), "1-double 1-left 1-edgebottom 2-tap");
        Expect(s, "edge out of reach", z.Warning("1-edgeleft"), "Zone must touch the left edge");
        Expect(s, "edges in reach", (z.Warning("1-edgebottom") ?? "ok") + " " + (z.Warning("1-tap") ?? "ok"), "ok ok");
        Converter<GestureDef, string> name = delegate(GestureDef g) { return g.Name; };
        Func<int, string, string> edges = delegate(int f, string old) { return string.Join(" ", z.Offers(f, old).FindAll(delegate(GestureDef g) { return g.Kind == GKind.Edge; }).ConvertAll(name).ToArray()); };
        Expect(s, "edges offered", edges(1, null) + " / " + edges(1, "1-edgetop") + " / " + edges(2, "1-edgetop"), "edgebottom / edgetop edgebottom / ");
        Expect(s, "note on a used gesture", ActionDialog.Notes(z, "1-left", "2-tap", 0), "Already set: x. OK replaces it.");
        Expect(s, "no note on the edited gesture", ActionDialog.Notes(z, "2-tap", "2-tap", 3), "");
        Expect(s, "note on four-finger hold", ActionDialog.Notes(z, null, "4-hold", 3), "A finger resting here can trigger this.\nThis trackpad reports up to 3 fingers.");
        Expect(s, "no finger note when unknown or enough", ActionDialog.Notes(z, null, "4-tap", 0) + ActionDialog.Notes(z, null, "4-tap", 5), "");
    }
    // The faults found, without their sizes.
    static string Faults(Control host) { return string.Join("; ", Clipped.Find(host).ConvertAll(delegate(string x) { int i = x.IndexOf(" ("); return i < 0 ? x : x.Substring(0, i); }).ToArray()); }
    static T Child<T>(Control host, string name, string text, int x, int y, int w, int h) where T : Control, new() {
        T c = new T(); c.Name = name; c.Text = text; c.AutoSize = false; c.SetBounds(x, y, w, h); host.Controls.Add(c); return c;
    }
    static Panel Host(int w, int h) { Panel p = new Panel(); p.Font = SettingsForm.UiFont; p.Size = new Size(w, h); return p; }
    static void CheckClipped(StringBuilder s) {
        const string Long = "A caption much too long for this";
        using (Panel p = Host(400, 300)) {
            Child<Button>(p, "narrow", Long, 0, 0, 60, 24);
            Child<CheckBox>(p, "check", Long, 0, 30, 60, 20);
            Child<Label>(p, "label", Long, 0, 60, 60, 18);
            Child<LinkLabel>(p, "link", Long, 0, 90, 60, 18);
            Child<TextBox>(p, "key", Long, 0, 120, 60, 24).ReadOnly = true;
            TextBox tall = Child<TextBox>(p, "lines", Long, 80, 120, 60, 24); tall.ReadOnly = tall.Multiline = true;
            ComboBox list = Child<ComboBox>(p, "list", "", 0, 150, 60, 24); list.DropDownStyle = ComboBoxStyle.DropDownList; list.Items.Add(Long);
            Child<WrapLabel>(p, "squashed", Long, 0, 180, 60, 18);
            Expect(s, "cut text is found", Faults(p), "narrow: cut text; check: cut text; label: cut text; link: cut text; key: cut text; lines: cut text; list: cut text; squashed: cut text");
            foreach (Control c in p.Controls) c.Visible = false;
            Expect(s, "hidden controls are skipped", Faults(p), "");
        }
        using (Panel p = Host(400, 300)) {
            Panel inner = Child<Panel>(p, "inner", "", 0, 0, 100, 100); Child<Button>(inner, "out", "OK", 60, 0, 80, 28);
            Expect(s, "outside the parent is found", Faults(p), "out: outside parent");
            inner.AutoScroll = true; Expect(s, "a scrolling parent may overflow", Faults(p), "");
            inner.AutoScroll = false; inner.Visible = false; Expect(s, "inside a hidden parent is skipped", Faults(p), "");
        }
        using (Panel p = Host(400, 300)) {
            Child<Button>(p, "first", "OK", 0, 0, 80, 28); Button second = Child<Button>(p, "second", "OK", 40, 10, 80, 28);
            Expect(s, "overlap is found", Faults(p), "second: overlaps first");
            second.Left = 80; Expect(s, "touching is not overlapping", Faults(p), "");
        }
        using (Panel p = Host(400, 300)) {
            Child<Label>(p, "label", "Fingers", 0, 0, 0, 0).AutoSize = true;
            Child<LinkLabel>(p, "link", "Show the window", 0, 30, 0, 0).AutoSize = true;
            Child<CheckBox>(p, "check", "Start with Windows", 0, 60, 0, 0).AutoSize = true;
            Child<Button>(p, "ok", "OK", 0, 90, 75, 23);
            Child<KeyBox>(p, "key", "Ctrl+Right", 0, 120, 200, 24);
            ComboBox list = Child<ComboBox>(p, "list", "", 0, 150, 200, 24); list.DropDownStyle = ComboBoxStyle.DropDownList; list.Items.Add("Volume up");
            Child<TextBox>(p, "typed", Long, 0, 180, 60, 24); Child<TrackBar>(p, "bar", "", 0, 210, 200, 45);
            Expect(s, "a good layout has no faults", Faults(p), "");
        }
        using (Panel p = Host(400, 300)) {
            Label dots = Child<Label>(p, "dots", Long, 0, 0, 60, 18); dots.AutoEllipsis = true;
            ComboBox list = Child<ComboBox>(p, "list", "", 0, 30, 60, 24); list.DropDownStyle = ComboBoxStyle.DropDownList; list.Items.Add(Long);
            Button plain = Child<Button>(p, "plain", Long, 0, 60, 60, 24); plain.Tag = "ellipsis";
            Expect(s, "dots need the tag", Faults(p), "dots: cut text; list: cut text; plain: cut text");
            dots.Tag = list.Tag = "ellipsis"; Expect(s, "the ellipsis tag exempts", Faults(p), "plain: cut text");
        }
        using (Panel p = Host(400, 400)) {
            TableLayoutPanel t = new TableLayoutPanel(); t.Name = "table"; t.SetBounds(0, 0, 200, 300); t.ColumnCount = 1; t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            WrapLabel path = new WrapLabel(); path.Name = "path"; path.Margin = Padding.Empty; path.Anchor = AnchorStyles.Left | AnchorStyles.Right; path.Text = @"C:\" + new string('a', 197);
            p.Controls.Add(t); t.Controls.Add(path); t.PerformLayout();
            Expect(s, "a long path wraps to several lines", path.Width == 200 && path.Height >= 3 * path.Font.Height ? "yes" : path.Size.ToString(), "yes");
            Expect(s, "a wrapped path fits", Faults(p), "");
            int tall = path.Height; t.Width = 400; t.PerformLayout();
            Expect(s, "a wider label gets shorter", path.Height < tall ? "yes" : path.Size.ToString(), "yes");
        }
        using (Panel p = Host(400, 300)) {
            Child<Label>(p, "label", Long, 0, 0, 60, 18).MaximumSize = new Size(60, 18);
            Child<LinkLabel>(p, "link", Long, 0, 30, 60, 18).MaximumSize = new Size(60, 18);
            Child<CheckBox>(p, "check", Long, 0, 60, 60, 20).MaximumSize = new Size(60, 20);
            Expect(s, "a maximum size hides no cut text", Faults(p), "label: cut text; link: cut text; check: cut text");
            Expect(s, "the maximum size is put back", p.Controls[0].MaximumSize + " " + p.Controls[0].Size, new Size(60, 18) + " " + new Size(60, 18));
        }
        using (FlowLayoutPanel f = new FlowLayoutPanel()) {
            f.Font = SettingsForm.UiFont; f.FlowDirection = FlowDirection.TopDown; f.AutoSize = true;
            WrapLabel w = new WrapLabel(); w.Text = Long; w.Anchor = AnchorStyles.Left | AnchorStyles.Right; f.Controls.Add(w);
            Size free = w.GetPreferredSize(new Size(int.MaxValue, int.MaxValue));
            Expect(s, "an unbounded width gives the text width", free.Width < 1000 && f.PreferredSize.Width < 1000 ? "yes" : free + " " + f.PreferredSize, "yes");
        }
        using (Panel p = Host(400, 300)) {
            KeyBox key = Child<KeyBox>(p, "key", Long, 0, 0, 60, 24);
            Expect(s, "a key box grows to show a long text", key.Height > 2 * key.Font.Height ? Faults(p) : key.Size.ToString(), "");
        }
        using (ToolTip tip = new ToolTip())
        using (PadView pad = new PadView()) {
            Zone z = new Zone(); z.Name = "before"; pad.Tip = tip; pad.Hint(z); z.Name = "after"; pad.Hint(z);
            Expect(s, "an edited zone gets a new tooltip", tip.GetToolTip(pad), "after");
            pad.Hint(null); Expect(s, "no zone, no tooltip", tip.GetToolTip(pad), "");
        }
        CheckWindows(s);
    }
    // 120 characters: the word over and over. A word with no space in it gives one unbroken run.
    static string Filled(string word) { StringBuilder b = new StringBuilder(); while (b.Length < 120) b.Append(word); return b.ToString(0, 120); }
    // The worst settings to lay out: long names everywhere, every gesture, long keys and more clashes than the warning names.
    static Config Crowded() {
        const string Keys = "Ctrl+Alt+Shift+Win+MediaPreviousTrack";
        Config c = new Config();
        for (int i = 0; i < 2; i++) {
            Profile p = new Profile(); p.Name = Filled("Wide profile name "); p.InApps = true; p.Apps = Filled("somelongprogramname.exe; "); p.Title = Filled("Window title words ");
            for (int j = 0; j < 2; j++) {
                Zone z = new Zone(); z.Name = j == 0 ? Filled("W") : Filled("Wide zone name "); z.R = .8f; z.B = 1; // short of the right edge
                for (int f = 1; f <= 4; f++) foreach (GestureDef g in GestureDef.All) if (GestureDef.Valid(f + "-" + g.Name)) z.Act[f + "-" + g.Name] = Deed.Key(Keys);
                z.Act["1-tap"] = Deed.Key(Filled("Ctrl+Alt+Shift+Win+") + Keys);
                Deed open = Made(DeedType.Open, @"C:\" + Filled("averylongfoldername") + ".exe"); open.Args = Filled("--argument ");
                Deed text = Made(DeedType.Text, Filled("Long typed text ")), steps = Made(DeedType.Steps, "", text, Waits(500), open, text);
                Deed named = text.Clone(); named.Name = Filled("Long choice name ");
                z.Act["1-double"] = open;
                z.Act["1-hold"] = text; z.Act["1-left"] = steps; z.Act["1-right"] = Made(DeedType.Toggle, "", open, steps); z.Act["1-up"] = Made(DeedType.Popup, "", named, open, steps);
                p.Zones.Add(z);
            }
            c.Profiles.Add(p);
        }
        return c;
    }
    // Lays a form out inside a form that is never shown, so the screen's size does not limit it.
    static Form Unshown(Form f) {
        Form host = new Form(); f.TopLevel = false; f.MinimumSize = Size.Empty; f.MaximumSize = new Size(8000, 8000); f.WindowState = FormWindowState.Normal;
        host.Controls.Add(f); return host;
    }
    static void Resized(Form f, Size size) { f.Size = size; f.PerformLayout(); }
    static string Laid(Form f, Size want) { Made(f); return (f.Size == want ? "" : "size is " + f.Size + "; ") + Uneven(f) + string.Join("; ", Clipped.Find(f).ToArray()); }
    // Gives the drop-downs in view their windows, as showing the form would: until then a gesture row's has no true height.
    static void Made(Control root) {
        foreach (Control c in root.Controls) if (Clipped.Shown(c)) { if (c is ComboBox) { IntPtr h = c.Handle; } else Made(c); }
    }
    static bool InWindow(Form f, string name) {
        Control c = f.Controls.Find(name, true)[0]; Rectangle r = c.Bounds;
        for (Control p = c.Parent; p != f; p = p.Parent) r.Offset(p.Location);
        return f.ClientRectangle.Contains(r);
    }
    // What would bring a horizontal scroll bar: a scrolling panel's child or least size wider than the panel.
    static string Sideways(Control p) {
        ScrollableControl sc = p as ScrollableControl; bool scrolls = sc != null && sc.AutoScroll; string r = "";
        if (scrolls && sc.AutoScrollMinSize.Width > sc.ClientSize.Width) r += p.Name + " least width; ";
        foreach (Control c in p.Controls) {
            if (!Clipped.Shown(c) || c is ScrollBar) continue;
            if (scrolls && c.Right > p.ClientSize.Width) r += c.Name + " in " + p.Name + " (" + c.Right + " in " + p.ClientSize.Width + "); ";
            r += Sideways(c);
        }
        return r;
    }
    // Both windows with crowded settings, at each size and at 100%, 125% and 150%.
    // What does not have the shared height: buttons, drop-downs, tabs, list rows, and boxes outside a frame or framed wrongly.
    static string Uneven(Control root) {
        string r = "";
        foreach (Control c in root.Controls) {
            if (!Clipped.Shown(c)) continue;
            Frame frame = c as Frame; ListBox list = c as ListBox; RadioButton tab = c as RadioButton; TextBox box = c as TextBox;
            int high = Theme.High(c), want = frame != null ? Math.Max(high, frame.Inner.Height + 4) : high;
            if ((frame != null || c is Button || c is ComboBox || (tab != null && tab.Appearance == Appearance.Button)) && c.Height != want) r += c.Name + " is " + c.Height + " high, not " + want + "; ";
            if (!(root is Frame) && (c is UpDownBase || (box != null && (!box.Multiline || box is KeyBox)))) r += c.Name + " has no frame; ";
            if (list != null) for (int i = 0; i < list.Items.Count; i++) if (list.GetItemRectangle(i).Height != high) { r += c.Name + " row is " + list.GetItemRectangle(i).Height + " high, not " + high + "; "; break; }
            if (!(c is UpDownBase || c is ComboBox)) r += Uneven(c);
        }
        return r;
    }
    // The boxes among these names that the Tab key comes to, in its order.
    static string TabReaches(Control root, params string[] names) {
        string r = "";
        for (Control c = root.GetNextControl(null, true); c != null; c = root.GetNextControl(c, true))
            if (c.TabStop && Array.IndexOf(names, c.Name) >= 0) r += c.Name + " ";
        return r;
    }
    static void CheckWindows(StringBuilder s) {
        float dpi; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96;
        Config c = Crowded(); Zone z = c.Profiles[0].Zones[0]; int contacts = Pad.MaxContacts; Pad.MaxContacts = 3; // for the finger note
        foreach (float t in new float[] { 1f, 1.25f, 1.5f }) {
            string at = " at " + (int)(t * 100) + "%";
            Func<int, int, Size> scaled = delegate(int w, int h) { return new Size((int)(w * t), (int)(h * t)); };
            using (SettingsForm f = new SettingsForm(c, "", null, delegate { }))
            using (Form host = Unshown(f)) {
                f.Read = delegate(string n) { return n == "FourFingerTapEnabled" ? null : (object)1; };
                f.Zoom(t / dpi); f.Warn();
                f.Live("Last gesture: " + Filled("Four fingers, swipe from bottom edge ") + Filled("Ctrl+Alt+Shift+Win+"));
                // A four finger touch that moved too little: the longest words the tuning page shows.
                Recognizer four = new Recognizer();
                for (int i = 0; i < 4; i++) four.Update(i, true, .2f + .2f * i, .95f, 100 + 20 * i);
                for (int i = 0; i < 4; i++) four.Update(i, true, .2f + .2f * i, .88f, 300);
                for (int i = 0; i < 4; i++) four.Update(i, false, .2f + .2f * i, .88f, 9000);
                f.Last(four, 9000);
                // The two pages, then the other gesture tabs.
                string[] views = { " profile page", " tuning page", " 2 fingers", " 3 fingers", " 4 fingers" };
                int open = 1;
                for (int view = 0; view < views.Length; view++) {
                    bool second = view == 1; f.Page(!second); f.Page(second);
                    if (view > 1) ((RadioButton)f.Controls.Find("fingers" + (open = view), true)[0]).Checked = true;
                    string on = views[view] + at;
                    foreach (Size size in new Size[] { scaled(800, 600), scaled(960, 660), scaled(1200, 800), new Size(2048, 1112) }) {
                        Resized(f, size); Expect(s, "settings " + size.Width + "x" + size.Height + on, Laid(f, size), "");
                        Expect(s, "no sideways scrolling " + size.Width + "x" + size.Height + on, Sideways(f), "");
                        if (second) continue;
                        if (size != scaled(800, 600)) Expect(s, "profile settings in the window " + size.Width + "x" + size.Height + on, InWindow(f, "pickapp") + " " + InWindow(f, "deleteprofile"), "True True");
                        Control left = f.Controls.Find("column" + open + "-0", true)[0], right = f.Controls.Find("column" + open + "-1", true)[0];
                        Expect(s, "columns " + size.Width + "x" + size.Height + on, left.Left == right.Left && right.Top >= left.Bottom ? "stacked" : "side by side", size == scaled(800, 600) ? "stacked" : "side by side");
                    }
                    Expect(s, "only the chosen" + on, Clipped.Shown(f.Controls.Find("content", true)[0]) + " " + Clipped.Shown(f.Controls.Find("tuning", true)[0]), second ? "False True" : "True False");
                    Resized(f, new Size(900, 600));
                    Expect(s, "Save and Close in a 900x600 window" + on, f.Size.Width + " " + InWindow(f, "save") + " " + InWindow(f, "close"), "900 True True");
                }
                // 1366 wide, less a vertical scroll bar
                if (t == 1.5f) {
                    foreach (string panel in new string[] { "content", "tuning" })
                        Expect(s, "no sideways scrolling in " + panel + " at 1366" + at, ((ScrollableControl)f.Controls.Find(panel, true)[0]).AutoScrollMinSize.Width <= 1366 - 26 ? "yes" : "no", "yes");
                    Expect(s, "the limits table fits 1366" + at, f.Controls.Find("limits", true)[0].GetPreferredSize(Size.Empty).Width <= 1366 - 26 ? "yes" : "no", "yes");
                }
                f.Page(false);
                Resized(f, new Size(2000, 1200)); f.Fit(new Size(800, 600));
                Expect(s, "a smaller screen shrinks the window" + at, f.MinimumSize + " " + f.Size, new Size(800, 600) + " " + new Size(800, 600));
                f.Fit(new Size(4000, 3000));
                Expect(s, "a larger screen restores the minimum size" + at, f.MinimumSize.ToString(), scaled(960, 660).ToString());
                bool was = SettingsForm.big;
                foreach (bool max in new bool[] { true, false }) {
                    SettingsForm.big = max; f.WindowState = FormWindowState.Minimized; f.Restore();
                    Expect(s, "back from minimized" + at, f.WindowState.ToString(), max ? "Maximized" : "Normal");
                }
                SettingsForm.big = was; Expect(s, "tooltips stay up" + at, f.tip.AutoPopDelay.ToString(), "30000");
            }
            // Nothing to show: no profile, then a profile with no zone.
            Config bare = new Config();
            for (int empty = 0; empty < 2; empty++) {
                if (empty == 1) bare.Profiles.Add(new Profile());
                using (SettingsForm f = new SettingsForm(bare, "", null, delegate { }))
                using (Form host = Unshown(f)) {
                    f.Read = delegate(string n) { return 0; };
                    f.Zoom(t / dpi); f.Warn();
                    foreach (Size size in new Size[] { scaled(800, 600), scaled(960, 660), scaled(1200, 800), new Size(2048, 1112) }) {
                        Resized(f, size); Expect(s, (empty == 0 ? "no profile " : "no zone ") + size.Width + "x" + size.Height + at, Laid(f, size) + Sideways(f), "");
                    }
                }
            }
            // Crowded sets every gesture. With only one set, the rows are as most people have them.
            Config sparse = Crowded();
            foreach (Profile p in sparse.Profiles) foreach (Zone one in p.Zones) { Deed tap = one.Act["1-tap"]; one.Act.Clear(); one.Act["1-tap"] = tap; }
            using (SettingsForm f = new SettingsForm(sparse, "", null, delegate { }))
            using (Form host = Unshown(f)) {
                f.Read = delegate(string n) { return n == "FourFingerTapEnabled" ? null : (object)1; };
                f.Zoom(t / dpi); f.Warn();
                for (int n = 1; n <= 4; n++) {
                    ((RadioButton)f.Controls.Find("fingers" + n, true)[0]).Checked = true;
                    string on = " mostly unset, " + n + " fingers" + at;
                    foreach (Size size in new Size[] { scaled(800, 600), scaled(960, 660), scaled(1200, 800), new Size(2048, 1112) }) {
                        Resized(f, size);
                        Expect(s, "settings " + size.Width + "x" + size.Height + on, Laid(f, size), "");
                        Expect(s, "no sideways scrolling " + size.Width + "x" + size.Height + on, Sideways(f), "");
                        Control left = f.Controls.Find("column" + n + "-0", true)[0], right = f.Controls.Find("column" + n + "-1", true)[0];
                        Expect(s, "columns " + size.Width + "x" + size.Height + on, left.Left == right.Left && right.Top >= left.Bottom ? "stacked" : "side by side", size == scaled(800, 600) ? "stacked" : "side by side");
                    }
                }
            }
            // A hold that keeps a button down says, under its row, how to drag with several fingers.
            foreach (Profile p in sparse.Profiles) foreach (Zone one in p.Zones) for (int n = 1; n <= 4; n++) one.Act[n + "-hold"] = Made(DeedType.HoldButton, "right");
            using (SettingsForm f = new SettingsForm(sparse, "", null, delegate { }))
            using (Form host = Unshown(f)) {
                f.Read = delegate(string n) { return 0; };
                f.Zoom(t / dpi); f.Warn();
                for (int n = 1; n <= 4; n++) {
                    ((RadioButton)f.Controls.Find("fingers" + n, true)[0]).Checked = true;
                    foreach (Size size in new Size[] { scaled(800, 600), scaled(960, 660), scaled(1200, 800), new Size(2048, 1112) }) {
                        Resized(f, size);
                        Control why = f.Controls.Find("why-" + n + "-hold", true)[0];
                        Expect(s, "drag hint " + size.Width + "x" + size.Height + ", " + n + " fingers" + at, Clipped.Shown(why) + " " + (Clipped.Shown(why) ? why.Text.StartsWith("Drag with the fingers") : false) + " " + Laid(f, size) + Sideways(f),
                            n == 1 ? "False False " : "True True ");
                    }
                }
            }
            foreach (string id in new string[] { null, "1-tap", "1-edgeright", "1-double", "1-hold", "1-left", "1-right", "1-up", "4-rollleft" })
                using (ActionDialog d = new ActionDialog(z, id, Only()))
                using (Form host = Unshown(d)) {
                    d.Room = new Rectangle(0, 0, 4000, 3000); d.Zoom(t / dpi);
                    if (id == null) { // 4-double has the most notes
                        ((ComboBox)d.Controls.Find("fingers", true)[0]).SelectedIndex = 3; ((ComboBox)d.Controls.Find("gesture", true)[0]).SelectedIndex = 1;
                    }
                    EveryType(s, d, id == null ? "add dialog" : "edit dialog for " + id, t);
                }
            // With greyed gestures, the reason and its button take room too.
            Func<string, object> every = delegate(string n) { return 1; };
            foreach (string id in new string[] { null, "4-rollleft" })
                using (ActionDialog d = new ActionDialog(z, id, every))
                using (Form host = Unshown(d)) {
                    d.Room = new Rectangle(0, 0, 4000, 3000); d.Zoom(t / dpi);
                    if (id == null) ((ComboBox)d.Controls.Find("fingers", true)[0]).SelectedIndex = 3;
                    EveryType(s, d, (id == null ? "add" : "edit") + " dialog with greyed gestures", t);
                }
            // Inside another action: a popup choice, a step (new, so empty) and a toggle side.
            Deed[] inner = { z.Act["1-up"].Kids[0], null, z.Act["1-right"].Kids[1] };
            string[] titles = { "Popup choice 2", "Step 3", "Toggle: Then" };
            for (int i = 0; i < 3; i++)
                using (ActionDialog d = new ActionDialog(inner[i], i == 1 ? Place.Step : Place.Choice, titles[i], i == 0))
                using (Form host = Unshown(d)) {
                    d.Room = new Rectangle(0, 0, 4000, 3000); d.Zoom(t / dpi);
                    EveryType(s, d, titles[i], t);
                }
        }
        Pad.MaxContacts = contacts;
        CheckPicker(s);
        CheckSidebar(s);
        CheckTuning(s);
    }
    static List<KeyValuePair<string, string>> Procs(params string[] pairs) {
        List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
        for (int i = 0; i < pairs.Length; i += 2) r.Add(new KeyValuePair<string, string>(pairs[i], pairs[i + 1]));
        return r;
    }
    // The app dialog: what it lists, moving rows, what OK gives back, and what the settings window does with it.
    static void CheckPicker(StringBuilder s) {
        const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        System.Reflection.MethodInfo press = typeof(Button).GetMethod("OnClick", Hidden), twice = typeof(Control).GetMethod("OnDoubleClick", Hidden);
        Config c = new Config(); c.Profiles.Clear();
        Profile one = new Profile(); one.Name = "One"; one.InApps = true; one.Apps = "Notepad.exe; gimp"; c.Profiles.Add(one);
        List<KeyValuePair<string, string>> fake = Procs("notepad", "notes.txt", "CornerTap", "CornerTap settings", "firefox", "Inbox", "Code", new string('x', 60), "firefox", "second window");
        Func<AppPicker, string, ListBox> box = delegate(AppPicker d, string n) { return (ListBox)d.Controls.Find(n, true)[0]; };
        Func<AppPicker, string, string> rows = delegate(AppPicker d, string n) { List<string> r = new List<string>(); foreach (object item in box(d, n).Items) r.Add(item.ToString()); return string.Join(",", r.ToArray()); };
        string cut = "Code  (" + new string('x', 50) + "...)";
        using (AppPicker d = new AppPicker("zed; ZED.exe;; NOTEPAD", fake, c))
        using (Form host = Unshown(d)) {
            ListBox known = box(d, "known"), chosen = box(d, "selected"); Control filter = d.Controls.Find("filter", true)[0];
            Expect(s, "known apps from windows and profiles", rows(d, "known"), cut + ",firefox  (Inbox),gimp");
            Expect(s, "saved apps stay, without duplicates", rows(d, "selected"), "zed,notepad  (notes.txt)");
            Expect(s, "no change gives the text back as it was", d.Result, "zed; ZED.exe;; NOTEPAD");
            known.SetSelected(0, true); known.SetSelected(2, true); press.Invoke(d.Controls.Find("add", true)[0], new object[] { EventArgs.Empty });
            Expect(s, "> adds the chosen rows", d.Result + " | " + rows(d, "known"), "zed; NOTEPAD; Code; gimp | firefox  (Inbox)");
            chosen.SetSelected(0, true); chosen.SetSelected(2, true); press.Invoke(d.Controls.Find("remove", true)[0], new object[] { EventArgs.Empty });
            Expect(s, "< removes the chosen rows", d.Result + " | " + rows(d, "known"), "NOTEPAD; gimp | " + cut + ",firefox  (Inbox),zed");
            known.SetSelected(1, true); twice.Invoke(known, new object[] { EventArgs.Empty });
            Expect(s, "a double-click adds", d.Result, "NOTEPAD; gimp; firefox");
            chosen.SetSelected(2, true); twice.Invoke(chosen, new object[] { EventArgs.Empty });
            Expect(s, "a double-click removes", d.Result, "NOTEPAD; gimp");
            d.ActiveControl = known; known.SetSelected(1, true);
            Expect(s, "Enter adds and does not press OK", d.Key(Keys.Enter) + " " + d.Result, "True NOTEPAD; gimp; firefox");
            d.ActiveControl = chosen; chosen.SetSelected(2, true);
            Expect(s, "Delete removes", d.Key(Keys.Delete) + " " + d.Result, "True NOTEPAD; gimp");
            filter.Text = "INB";
            Expect(s, "the filter looks at names and titles", rows(d, "known") + " | " + rows(d, "selected"), "firefox  (Inbox) | notepad  (notes.txt),gimp");
            d.ActiveControl = filter;
            Expect(s, "Enter in the filter adds the only match", d.Key(Keys.Enter) + " " + d.Result, "True NOTEPAD; gimp; firefox");
            filter.Text = "";
            d.Browsed(@"C:\Program Files\Some Tool\Tool.exe"); d.Browsed(@"D:\other\GIMP.EXE");
            Expect(s, "a browsed program is added by name, once", d.Result, "NOTEPAD; gimp; firefox; Tool");
        }
        Config fresh = new Config(); fresh.Profiles.Clear(); Profile p = new Profile(); p.InApps = true; p.Apps = "a;b"; fresh.Profiles.Add(p);
        using (SettingsForm f = new SettingsForm(fresh, "", null, delegate { })) {
            Control save = f.Controls.Find("save", true)[0], choose = f.Controls.Find("pickapp", true)[0], apps = f.Controls.Find("apps", true)[0], name = f.Controls.Find("profilename", true)[0];
            Func<bool, string> run = delegate(bool take) {
                f.Picker = delegate(AppPicker d) { if (take) d.Browsed("tool.exe"); return take ? DialogResult.OK : DialogResult.Cancel; };
                press.Invoke(choose, new object[] { EventArgs.Empty });
                return apps.Text + " " + name.Text + " " + save.Enabled;
            };
            Expect(s, "Cancel changes nothing", run(false), "a;b New profile False");
            f.Picker = delegate(AppPicker d) { return DialogResult.OK; }; press.Invoke(choose, new object[] { EventArgs.Empty });
            Expect(s, "OK with no change changes nothing", apps.Text + " " + name.Text + " " + save.Enabled, "a;b New profile False");
            Expect(s, "OK takes the apps and names a new profile", run(true), "a; b; tool A True");
        }
        float dpi; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96;
        foreach (float t in new float[] { 1f, 1.25f, 1.5f })
            using (AppPicker d = new AppPicker("gimp", fake, c))
            using (Form host = Unshown(d)) {
                d.Zoom(t / dpi); d.PerformLayout();
                Expect(s, "app dialog at " + (int)(t * 100) + "%", Laid(d, d.Size) + Sideways(d), "");
            }
    }
    // One list in priority order: dragged, moved by keys and menu, with Default held in place.
    static void CheckSidebar(StringBuilder s) {
        string ini = Path.Combine(Path.GetTempPath(), "cornertap-side-" + Guid.NewGuid().ToString("N") + ".ini");
        Config c = new Config(), saved = null; c.Profiles.Clear();
        foreach (string n in new string[] { "A", "Default", "B", "C" }) { Profile p = new Profile(); p.Name = n; p.IsDefault = n == "Default"; p.InApps = n == "A" || n == "C"; if (p.InApps) p.Apps = "notepad"; c.Profiles.Add(p); }
        Func<string> written = delegate {
            List<string> r = new List<string>();
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(saved.Text(), "\\[profile\\]\r\nname=([^\r\n]*)")) r.Add(m.Groups[1].Value);
            return string.Join(",", r.ToArray());
        };
        System.Reflection.MethodInfo press = typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        using (SettingsForm f = new SettingsForm(c, ini, null, delegate(Config got) { saved = got; })) {
            SideList list = (SideList)f.Controls.Find("profile", true)[0]; list.Dock = DockStyle.None; list.Size = new Size(300, 600);
            Control name = f.Controls.Find("profilename", true)[0], panel = f.Controls.Find("profilesettings", true)[0], note = f.Controls.Find("ordernote", true)[0], save = f.Controls.Find("save", true)[0];
            Button del = (Button)f.Controls.Find("deleteprofile", true)[0];
            Func<string> rows = delegate { List<string> r = new List<string>(); foreach (object item in list.Items) r.Add((string)item); return string.Join(",", r.ToArray()); };
            Func<int, Point> middle = delegate(int row) { Rectangle b = list.GetItemRectangle(row); return new Point(b.X + b.Width / 2, b.Y + b.Height / 2); };
            Func<int, Point> low = delegate(int row) { Rectangle b = list.GetItemRectangle(row); return new Point(b.X + b.Width / 2, b.Bottom - 2); };
            Func<string> menu = delegate { string r = ""; foreach (ToolStripItem item in f.ProfileMenu().Items) r += item.Enabled ? "1" : "0"; return r; };
            Expect(s, "Tab reaches the framed boxes", TabReaches(f, "profilename", "title"), "profilename title ");
            Expect(s, "profile settings show without a click", Clipped.Shown(panel) + " " + f.Controls.Find("profilesettingsbutton", true).Length, "True 0");
            Control active = f.Controls.Find("active", true)[0], chosen = f.Controls.Find("apps", true)[0], choose = f.Controls.Find("pickapp", true)[0], words = f.Controls.Find("title", true)[0], copy = f.Controls.Find("copyprofile", true)[0];
            Func<string> usable = delegate { string r = ""; foreach (Control x in new Control[] { name, active, chosen, choose, words, copy, del }) r += x.Enabled ? "1" : "0"; return r; };
            Func<Control, string> why = delegate(Control x) {
                Control at = x.Parent is Frame ? x.Parent : x; // a greyed box leaves the mouse to the row, as its frame is greyed too
                IntPtr row = at.Parent.Handle; // the row finds it by its window, made under the row's as when shown
                typeof(Control).GetMethod(at.IsHandleCreated ? "RecreateHandle" : "CreateHandle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, Type.EmptyTypes, null).Invoke(at, null);
                typeof(Control).GetMethod("OnMouseMove", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(at.Parent, new object[] { new MouseEventArgs(MouseButtons.None, 0, at.Left + at.Width / 2, at.Top + at.Height / 2, 0) });
                return f.tip.GetToolTip(at.Parent);
            };
            Expect(s, "selected applications enable everything", usable() + " " + chosen.Text + " " + f.tip.GetToolTip(chosen), "1111111 notepad notepad");
            ((ComboBox)active).SelectedIndex = 0;
            Expect(s, "Everywhere greys the apps and Choose", usable() + " " + chosen.Text + "/" + why(choose), "1100111 notepad/");
            ((ComboBox)active).SelectedIndex = 1; f.Save();
            Expect(s, "the apps survive Everywhere and back", usable() + " " + chosen.Text + " " + saved.Profiles[0].Apps, "1111111 notepad notepad");
            list.SelectedIndex = 1;
            Expect(s, "Default greys all but Duplicate", usable(), "0000010");
            foreach (Control x in new Control[] { name, active, chosen, choose, words, del }) Expect(s, "Default's reason on " + x.Name, why(x), "Default applies everywhere");
            Expect(s, "no reason on Duplicate", why(copy), "");
            list.SelectedIndex = 0;
            Expect(s, "one flat list in file order", rows(), "A,Default,B,C");
            Expect(s, "the list is captioned", f.Controls.Find("ordercaption", true)[0].Text, "Top one wins");
            Expect(s, "the note counts what is below Default", Clipped.Shown(note) + " " + note.Text, "True Default is above 2 profiles. Its gestures win over theirs in the same spot.");
            f.Page(true); list.Mouse(0x201, middle(2)); list.Mouse(0x202, middle(2)); f.SideClick(middle(2));
            Expect(s, "a click picks a profile", name.Text + " " + Clipped.Shown(f.Controls.Find("content", true)[0]), "B True");
            list.Mouse(0x201, middle(2)); list.Mouse(0x200, low(2)); list.Mouse(0x202, low(2));
            Expect(s, "a drop in place changes nothing", rows() + " " + save.Enabled, "A,Default,B,C False");
            list.Mouse(0x201, middle(0)); list.Mouse(0x200, low(2));
            Expect(s, "a drag shows the gap and keeps the pressed row", list.DropAt + " " + list.SelectedIndex, "3 0");
            Expect(s, "Esc is taken by the drag", list.Key(Keys.Escape) + " " + list.DropAt, "True -1");
            list.Mouse(0x202, low(2));
            Expect(s, "Esc cancels the drag", rows() + " " + save.Enabled, "A,Default,B,C False");
            list.Mouse(0x201, middle(0)); list.Mouse(0x200, low(2)); list.Mouse(0x202, low(2));
            f.Save();
            Expect(s, "a drag changes the saved order", written(), "Default,B,A,C");
            Expect(s, "the dragged profile stays chosen", list.SelectedIndex + " " + name.Text, "2 A");
            list.Key(Keys.Alt | Keys.Up); f.Save();
            Expect(s, "Alt+Up changes the saved order", written() + " " + list.SelectedIndex, "Default,A,B,C 1");
            list.Key(Keys.Alt | Keys.Down); f.Save();
            Expect(s, "Alt+Down changes it back", written(), "Default,B,A,C");
            list.SelectedIndex = 0;
            Expect(s, "Default's menu", menu() + " " + f.ProfileMenu().Items[3].ToolTipText, "0110 Default cannot be deleted");
            Expect(s, "Default cannot be renamed or deleted", name.Enabled + " " + del.Enabled, "False False");
            list.SelectedIndex = 3;
            Expect(s, "the last profile's menu", menu(), "1011");
            f.MoveProfile(0, 3);
            Expect(s, "no note with nothing below Default", rows() + " " + Clipped.Shown(note), "B,A,C,Default False");
            f.MoveProfile(3, 2);
            Expect(s, "the note for one profile", note.Text, "Default is above 1 profile. Its gestures win over that profile's in the same spot.");
            list.SelectedIndex = 0; press.Invoke(f.Controls.Find("copyprofile", true)[0], new object[] { EventArgs.Empty });
            Expect(s, "a copy goes just below", rows() + " " + list.SelectedIndex, "B,B copy,A,Default,C 1");
            press.Invoke(f.Controls.Find("newprofile", true)[0], new object[] { EventArgs.Empty });
            Expect(s, "a new profile goes on top", rows() + " " + list.SelectedIndex, "New profile,B,B copy,A,Default,C 0");
            press.Invoke(del, new object[] { EventArgs.Empty });
            Expect(s, "Delete removes it", rows(), "B,B copy,A,Default,C");
            press.Invoke(f.Controls.Find("newprofile", true)[0], new object[] { EventArgs.Empty });
            list.SelectedIndex = 3; f.Page(true);
            Profile lacks = f.NeedsApp();
            Expect(s, "a missing app selects its profile and Choose", (lacks == null ? "none" : lacks.Name) + " " + list.SelectedIndex + " " + name.Text + " " + (f.ActiveControl == null ? "none" : f.ActiveControl.Name) + " " + Clipped.Shown(f.Controls.Find("content", true)[0]), "New profile 0 New profile pickapp True");
        }
        Config alone = new Config(); alone.Profiles.Clear(); Profile only = new Profile(); only.Name = "Default"; only.IsDefault = true; alone.Profiles.Add(only);
        using (SettingsForm f = new SettingsForm(alone, ini, null, delegate { })) {
            string r = ""; foreach (ToolStripItem item in f.ProfileMenu().Items) r += item.Enabled ? "1" : "0";
            Expect(s, "one profile cannot move", r, "0010");
        }
        File.Delete(ini);
    }
    // The second page: typed values are saved, Reset limits brings the defaults back and the last touch follows the boxes.
    static void CheckTuning(StringBuilder s) {
        string ini = Path.Combine(Path.GetTempPath(), "cornertap-tuning-" + Guid.NewGuid().ToString("N") + ".ini");
        Config saved = null; int opened = 0;
        using (SettingsForm f = new SettingsForm(new Config(), ini, null, delegate(Config c) { saved = c; }, delegate { opened++; })) {
            Func<string, Control> one = delegate(string n) { return f.Controls.Find(n, true)[0]; };
            Action<string> press = delegate(string n) { typeof(Button).GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(one(n), new object[] { EventArgs.Empty }); };
            Func<string> values = delegate {
                Limits a = saved.Of(1), b = saved.Of(2);
                return a.Tap + " " + b.Tap + " " + b.Roll + " " + Recognizer.Share(b.Spacing) + " " + Recognizer.Share(a.Swipe) + " " + saved.Log + " " + saved.LogDays;
            };
            Expect(s, "no box for a one finger roll", f.Controls.Find("roll1", true).Length + " " + f.Controls.Find("spacing1", true).Length, "0 0");
            Expect(s, "nothing to save at first", one("save").Enabled.ToString(), "False");
            one("tap2").Text = "420";
            Expect(s, "typing enables Save", one("save").Enabled.ToString(), "True");
            one("roll2").Text = "60"; one("spacing2").Text = "12"; one("swipe1").Text = "9"; one("logdays").Text = "30"; ((CheckBox)one("logon")).Checked = false;
            f.Save();
            Expect(s, "typed values are saved", values(), "350 420 60 12% 9% False 30");
            one("tap1").Text = "500";
            press("resetlimits");
            Expect(s, "Reset limits enables Save", one("save").Enabled.ToString(), "True");
            Expect(s, "Reset limits fills the boxes", one("tap1").Text + " " + one("tap2").Text + " " + one("roll2").Text + " " + one("spacing2").Text + " " + one("swipe1").Text, "350 350 25 0 7");
            f.Save();
            Expect(s, "Reset limits restores the defaults", values(), "350 350 25 0% 7% False 30");
            press("openlog"); Expect(s, "Open log asks the app", opened.ToString(), "1");
            one("hold2").Text = "800"; f.Save(); Expect(s, "a typed hold wait is saved", saved.Of(1).Hold + " " + saved.Of(2).Hold, "500 800");
            press("resetlimits"); f.Save(); Expect(s, "Reset limits restores the hold wait", saved.Of(2).Hold + " " + one("hold2").Text, "500 500");

            // Into the inner text box, as typing does: setting the number box's own Text validates at once.
            Action<string, string> type = delegate(string n, string texts) { foreach (Control part in one(n).Controls) if (part is TextBox) foreach (string t in texts.Split(',')) part.Text = t; };
            type("spacing2", "1,12,1,"); f.Save();
            Expect(s, "typed then erased keeps what the box had", Recognizer.Share(saved.Of(2).Spacing) + " " + one("spacing2").Text, "0% 0");
            type("roll2", "200"); f.Save();
            type("roll2", ",2,25,250"); f.Save();
            Expect(s, "typed past the most keeps what the box shows", saved.Of(2).Roll + " " + one("roll2").Text, "200 200");
            type("tap2", "7,70,700");
            typeof(Control).GetMethod("OnLeave", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(one("tap2"), new object[] { EventArgs.Empty });
            Expect(s, "out of range text is a change once the box is left", one("save").Enabled + " " + one("tap2").Text, "True 600");
            type("tap2", "350"); type("roll2", "25"); f.Save();

            Action<Recognizer> replay = delegate(Recognizer q) { f.TouchStart(q.Start); f.TouchEnd(q, q.Start + q.Duration); };
            Recognizer two = new Recognizer();
            two.Update(1, true, .3f, .5f, 1000); two.Update(2, true, .5f, .5f, 1031); two.Update(1, false, .3f, .5f, 1120); two.Update(2, false, .5f, .5f, 1120);
            // What can be clicked is above the last touch, whose height changes with every touch.
            Func<string> clickable = delegate { return one("resetlimits").Top + " " + one("logrow").Top + " " + one("loghelp").Top; };
            string before = clickable(); int head = one("lasthead").Top;
            Expect(s, "Reset limits and the log are above the last touch", (one("resetlimits").Bottom <= one("logrow").Top) + " " + (one("logrow").Bottom <= one("loghelp").Top) + " " + (one("loghelp").Bottom <= head), "True True True");
            replay(two);
            Expect(s, "a touch moves nothing that can be clicked", clickable(), before);
            foreach (string box in new string[] { "tap1", "logdays" }) {
                Control number = one(box); string pointers = "";
                foreach (Control part in number.Controls) pointers += (part is TextBoxBase ? part.Cursor == Cursors.IBeam : part.Cursor == Cursors.Default) + " ";
                Expect(s, "the arrow pointer over the arrow buttons of " + box, pointers + (number.Cursor == Cursors.Default), "True True True");
            }
            // The frame round the gesture rows, drawn in their parent's margin.
            Control rows = one("gestures"), around = rows.Parent;
            using (Bitmap shot = new Bitmap(around.Width, around.Height)) {
                around.DrawToBitmap(shot, new Rectangle(Point.Empty, around.Size));
                Expect(s, "the scrolling rows have an edge", (shot.GetPixel(rows.Left - 1, rows.Top + rows.Height / 2).ToArgb() == Theme.Border.ToArgb()).ToString(), "True");
            }
            Func<string> said = delegate { return one("last").Text + " / " + one("lastname").Text; };
            Func<int, string> measured = delegate(int row) { return one("measure" + row + "-0").Text + " | " + one("measure" + row + "-1").Text + " | " + one("measure" + row + "-2").Text; };
            Expect(s, "last touch of a tap from the left", said(), "Last touch: 2 fingers / Tap left to right");
            Expect(s, "its touch length", measured(0), "120 ms | at most 700 ms | \u2713 side-to-side tap");
            Expect(s, "its finger time", measured(1), "31 ms | at least 25 ms | \u2713 long enough");
            Expect(s, "its finger gap, check off", measured(2), "20% | off | \u2013 off");
            Expect(s, "its distance", measured(3), "0% | at least 7% | \u2013 not a swipe");
            Expect(s, "its rest", measured(4), "89 ms | 500 ms to hold | \u2013 not a hold");
            type("roll2", "60");
            Expect(s, "a changed time judges the touch again", said() + " / " + measured(1), "Last touch: 2 fingers / Tap / 31 ms | at least 60 ms | \u2717 too quick");
            type("spacing2", "30");
            Expect(s, "a changed gap judges the touch again", measured(2), "20% | at least 30% | \u2717 too close");
            press("resetlimits");
            Expect(s, "Reset limits judges the touch again", said() + " / " + measured(2), "Last touch: 2 fingers / Tap left to right / 20% | off | \u2013 off");
            two.Update(9, true, .9f, .9f, 1500);
            Expect(s, "the next touch does not change the kept one", measured(1), "31 ms | at least 25 ms | \u2713 long enough");
            Recognizer slow = new Recognizer(); slow.Update(1, true, .5f, .5f, 2000); slow.Update(1, false, .5f, .5f, 2400);
            replay(slow);
            Expect(s, "last touch over Longest tap", said(), "Last touch: 1 finger / No gesture: 400 ms is over Longest tap 350");
            Expect(s, "no symbol for no gesture", Clipped.Shown(one("lastmark")).ToString(), "False");
            Expect(s, "one finger has no time or gap", measured(1) + " / " + measured(2), "- | - | - / - | - | -");
            Expect(s, "too long for a tap", measured(0), "400 ms | at most 350 ms | \u2717 too long");
            one("tap1").Text = "500";
            Expect(s, "last touch follows the unsaved Longest tap", said() + " / " + measured(0), "Last touch: 1 finger / Tap / 400 ms | at most 500 ms | \u2713 tap");
            Expect(s, "a symbol for a gesture", Clipped.Shown(one("lastmark")).ToString(), "True");
            one("hold1").Text = "300";
            Expect(s, "rested long enough to hold", measured(4), "400 ms | 300 ms to hold | \u2713 long enough to hold");
            Recognizer swipe = new Recognizer(); swipe.Update(1, true, .3f, .5f, 3000); swipe.Update(1, true, .42f, .5f, 3100); swipe.Update(1, false, .42f, .5f, 3120);
            replay(swipe);
            Expect(s, "last touch that moved", said(), "Last touch: 1 finger / Swipe right");
            Expect(s, "its length, distance and rest", measured(0) + " / " + measured(3) + " / " + measured(4), "120 ms | at most 500 ms | \u2713 quick enough / 12% | at least 7% | \u2713 far enough / 100 ms | 300 ms to hold | \u2013 not a hold");
            one("swipe1").Text = "20";
            Expect(s, "too short for the Swipe length", said() + " / " + measured(3), "Last touch: 1 finger / No gesture: moved 12% is under Swipe length 20% / 12% | at least 20% | \u2717 too short");
        }
        File.Delete(ini);
        CheckActivates(s, ini);
    }
    // Under the last touch: what each profile would run for it.
    static void CheckActivates(StringBuilder s, string ini) {
        Config k = new Config();
        Action<string, string, string> add = delegate(string profile, string zone, string id) {
            Profile p = new Profile(); p.Name = profile; p.IsDefault = profile == "Default"; k.Profiles.Add(p);
            if (zone == null) return;
            Zone z = new Zone(); z.Name = zone; z.R = z.B = 1; z.Act[id] = Deed.Key("x"); p.Zones.Add(z);
        };
        add("Firefox", "Zone YT", "2-up"); add("Chrome", null, null); add("Default", "Middle", "3-right");
        using (SettingsForm f = new SettingsForm(k, ini, null, delegate { })) {
            f.Read = Only(); f.InFront = delegate(Profile p) { return p.Name == "Firefox" || p.IsDefault; };
            Func<string, Control> one = delegate(string n) { return f.Controls.Find(n, true)[0]; };
            Func<string> listed = delegate { List<string> r = new List<string>(); foreach (Control line in one("activates").Controls) r.Add(line.AccessibleName); return string.Join("; ", r.ToArray()); };
            Func<int, float, float, Recognizer> moved = delegate(int n, float dx, float dy) {
                Recognizer q = new Recognizer();
                for (int i = 0; i < n; i++) q.Update(i, true, .2f + .15f * i, .6f, 1000);
                for (int i = 0; i < n; i++) q.Update(i, true, .2f + .15f * i + dx, .6f + dy, 1100);
                return q;
            };
            Action<Recognizer, long> lift = delegate(Recognizer q, long t) { for (int i = 0; i < q.MaxFingers; i++) q.Update(i, false, 0, 0, t); f.Last(q, t); };
            Recognizer three = moved(3, .2f, 0); lift(three, 1120);
            Expect(s, "what a swipe would run, with inherited zones", listed(),
                "Firefox \u2192 Middle (from Default) : 3-finger swipe right (in front); Chrome \u2192 Middle (from Default) : 3-finger swipe right; Default \u2192 Middle : 3-finger swipe right");
            Recognizer up = moved(2, 0, -.3f); up.Scroll("2-up", new string[] { "2-up" }); lift(up, 2500);
            Expect(s, "a scrolled touch is shown as its gesture", one("lastname").Text + " / " + one("measure0-1").Text + " " + one("measure0-2").Text + " / " + one("measure3-2").Text,
                "Swipe up (scrolled) / none for a scroll \u2713 scrolled / \u2713 scrolled");
            Expect(s, "and what it would run", listed(), "Firefox \u2192 Zone YT : 2-finger swipe up (in front)");
            one("zonename").Text = "Video";
            Expect(s, "the list follows unsaved settings", listed(), "Firefox \u2192 Video : 2-finger swipe up (in front)");
            f.Read = delegate(string n) { return 1; }; lift(moved(3, .2f, 0), 1120);
            Expect(s, "a gesture Windows has", listed(), "Set by Windows");
            f.Read = Only(); lift(moved(4, .2f, 0), 1120);
            Expect(s, "a gesture set nowhere", listed(), "Nothing is set for it in any profile.");
            Recognizer refused = moved(2, 0, -.3f); refused.Scroll(); lift(refused, 1120);
            Expect(s, "a touch that ran nothing", one("lastname").Text + " / " + listed(), "No gesture: a popup or another action had this touch / ");
        }
        File.Delete(ini);
    }
    // Each action type the dialog offers, at its minimum size and grown from its opening size.
    static void EveryType(StringBuilder s, ActionDialog d, string what, float t) {
        Size least = new Size((int)(420 * t), (int)(380 * t)), open = new Size((int)(480 * t), (int)(380 * t));
        ComboBox types = (ComboBox)d.Controls.Find("type", true)[0];
        for (int i = 0; i < types.Items.Count; i++) {
            types.SelectedIndex = i;
            string at = what + ", " + types.Items[i] + " at " + (int)(t * 100) + "%";
            Resized(d, least); Expect(s, at + " at minimum size", Laid(d, least), "");
            Resized(d, open); d.Grow(); d.PerformLayout();
            Expect(s, at + " at opening size", Laid(d, new Size(open.Width, Math.Max(open.Height, d.Height))), "");
            Expect(s, at + " grows instead of scrolling", Scrolls(d) + " " + InWindow(d, "ok"), "False True");
        }
    }
    static bool Scrolls(ActionDialog d) { return d.Controls.Find("middle", true)[0].Height > d.Controls.Find("body", true)[0].ClientSize.Height; }
    static void CheckMouseSettings(StringBuilder s, string outPath) {
        string tmp = outPath + ".mouse.ini";
        foreach (string button in new string[] { "left", "right", "middle" }) {
            Config c = new Config(); Profile p = new Profile(); Zone z = new Zone(); z.R = z.B = 1; z.Act["2-hold"] = Made(DeedType.HoldButton, button); p.Zones.Add(z); c.Profiles.Add(p);
            c.Save(tmp); Deed got; Config.Load(tmp).Profiles[0].Zones[0].Act.TryGetValue("2-hold", out got);
            Expect(s, "hold " + button + " survives save and load", got == null ? "none" : got.Type + " " + got.Value + " / " + got.Label() + " / " + got.Details(), "HoldButton " + button + " / Hold " + button + " button / Hold " + button + " button");
        }
        File.WriteAllText(tmp, "[profile]\r\nname=p\r\n[zone]\r\nrect=0,0,100,100\r\n1-tap=hold: left\r\n1-double=popup\r\n1-double.1=hold: left\r\n1-double.2=a\r\n1-hold=hold: up\r\n3-hold=hold: Right\r\n");
        Zone r = Config.Load(tmp).Profiles[0].Zones[0]; File.Delete(tmp);
        Expect(s, "bad mouse holds are dropped", string.Join(" ", r.Ids().ToArray()) + " / " + r.Act["1-double"].Label() + " / " + r.Act["3-hold"].Value, "1-double 3-hold / Popup: 1 choice / right");
    }
    static void CheckScrollConfig(StringBuilder s, string outPath) {
        string tmp = outPath + ".scroll.ini", v8 = Path.ChangeExtension(tmp, ".v8.ini"); File.Delete(tmp); File.Delete(v8);
        Config c = new Config(); Profile p = new Profile(); Zone z = new Zone(); z.R = z.B = 1; p.Zones.Add(z); c.Profiles.Add(p);
        Deed up = Made(DeedType.Scroll, ""), down = Made(DeedType.Scroll, ""); up.Speed = 500; up.Coast = 1000; down.Speed = 10000; down.Coast = 0;
        z.Act["3-up"] = up; z.Act["2-down"] = down;
        c.Save(tmp); string file = File.ReadAllText(tmp); Zone back = Config.Load(tmp).Profiles[0].Zones[0];
        Func<string, string> got = delegate(string id) { Deed d; return back.Act.TryGetValue(id, out d) ? d.Type + " " + d.Speed + " " + d.Coast : "none"; };
        Expect(s, "scroll survives save and load", got("3-up") + " / " + got("2-down"), "Scroll 500 1000 / Scroll 10000 0");
        Expect(s, "scroll lines", file.Contains("\r\n3-up=scroll: 500\r\n3-up.coast=1000\r\n") ? "yes" : "no", "yes");
        Expect(s, "scroll label", new Deed { Type = DeedType.Scroll }.Label() + " / " + new Deed { Type = DeedType.Scroll }.Details(), "Scroll, speed 2500, coasting 325 ms / Scroll, speed 2500, coasting 325 ms");
        const string head = "version=9\r\n[profile]\r\n[zone]\r\nrect=0,0,100,100\r\n";
        File.WriteAllText(tmp, head + "2-up=scroll: 499\r\n2-down=scroll: 10001\r\n2-left=scroll: fast\r\n2-right=scroll: 900\r\n2-right.coast=1001\r\n3-up=scroll: 900\r\n3-up.coast=x\r\n3-down=scroll: 900\r\n3-down.coast=-1\r\n"
            + "1-up=scroll: 900\r\n2-upleft=scroll: 900\r\n2-tap=scroll: 900\r\n4-left=popup\r\n4-left.1=scroll: 900\r\n4-left.2=a\r\n4-up=scroll: 900\r\n");
        back = Config.Load(tmp).Profiles[0].Zones[0];
        Expect(s, "bad scrolls are dropped", string.Join(" ", back.Ids().ToArray()) + " / " + back.Act["4-left"].Label(), "4-left 4-up / Popup: 1 choice");
        Expect(s, "no coast line means no coasting", got("4-up"), "Scroll 900 0");
        string old = "version=8\r\n" + Marked(Section("Default", "", "", "def")) + Section("app", "firefox", "", "app");
        Config o = Loaded(tmp, old); o.Save(tmp);
        Expect(s, "version 8 keeps the profile order", Names(o) + " / " + Names(Config.Load(tmp)), "Default* app / Default* app");
        Expect(s, "version 8 file is copied first", File.Exists(v8) && File.ReadAllText(v8) == old ? "v8" : "wrong", "v8");
        Zone three = new Zone(); three.R = three.B = 1; three.Act["3-up"] = Made(DeedType.Scroll, ""); Profile tp = new Profile(); tp.Zones.Add(three); Config t = Of(tp);
        Expect(s, "a scroll counts as a swipe", three.HasSwipe(3) + " " + three.HoldsPointer(3, .5f, .5f) + " " + t.HasSwipe(3, .5f, .5f, delegate { return true; }), "True True True");
        File.Delete(tmp); File.Delete(v8);
    }
    // A zone from the top of the pad down to b. Each action is "id" for a scroll at this speed, or "id=keys".
    static Zone Pane(float b, int speed, string acts) {
        Zone z = new Zone(); z.R = 1; z.B = b;
        foreach (string a in acts.Split(' ')) {
            string[] v = a.Split('='); Deed d = v.Length > 1 ? Deed.Key(v[1]) : Made(DeedType.Scroll, ""); d.Speed = speed; z.Act[v[0]] = d;
        }
        return z;
    }
    static Config Panes(params Zone[] zones) { Profile p = new Profile(); p.Name = "Default"; p.Zones.AddRange(zones); return Of(p); }
    static void CheckScroll(StringBuilder s) {
        Scroller sc = null; Recognizer q = null; Config c = null; long t = 0; int v = 0, h = 0; string no = null;
        Func<Profile, bool> ok = delegate { return true; };
        Action start = delegate {
            sc = new Scroller(); sc.Wheel += delegate(int units, bool sideways) { if (sideways) h += units; else v += units; };
            q = new Recognizer(); t = 0; v = h = 0; no = null;
        };
        // One report with these fingers side by side, applied as the app does it.
        Action<float, float, int[]> report = delegate(float x, float y, int[] ids) {
            q.Expire(t); foreach (int i in ids) q.Update(i, true, x + i * .06f, y, t);
            sc.Update(q, t, c, ok, delegate { return no; });
        };
        int[] one = { 0 }, two = { 0, 1 }, three = { 0, 1, 2 };
        Action<float, float> move = delegate(float x, float y) { t += 8; report(x, y, two); };
        Action<int> lift = delegate(int id) { t += 8; q.Update(id, false, 0, 0, t); sc.Update(q, t, c, ok, delegate { return no; }); };
        Action<float, float> begin = delegate(float x, float y) { start(); report(x, y, two); };
        Func<string> wheel = delegate { return v + " " + h; };
        Func<string> finish = delegate { string[] g = q.Finish(t, c); return g == null ? "none" : g[0]; };
        Func<int> coasted = delegate { int before = v; for (int i = 0; i < 2000 && sc.Coast(t += 8); i++) { } return v - before; };

        c = Panes(Pane(1, 1000, "2-up 2-down 2-left 2-right"));
        string got = "";
        begin(.4f, .75f); move(.4f, .25f); got += wheel();
        begin(.4f, .25f); move(.4f, .75f); got += " / " + wheel();
        begin(.75f, .5f); move(.25f, .5f); got += " / " + wheel();
        begin(.25f, .5f); move(.75f, .5f); got += " / " + wheel();
        Expect(s, "wheel follows the fingers in all four directions", got, "-500 0 / 500 0 / 0 799 / 0 -799"); // 800 less float error, the last unit still carried
        begin(.4f, .75f); move(.4f, .625f); move(.7f, .5f); Expect(s, "a scroll keeps its axis", wheel(), "-250 0");
        begin(.4f, .25f); for (int i = 1; i <= 512; i++) move(.4f, .25f + i / 2048f);
        Expect(s, "fractions of slow movement are carried", wheel(), "250 0");
        c = Panes(Pane(1, 1000, "2-up"));
        begin(.4f, .75f); move(.4f, .5f); lift(0); lift(1);
        Expect(s, "a scrolled touch counts as its gesture", q.Counts(t, c) + " " + finish(), "2-up none");
        begin(.4f, .75f); no = "popup open"; move(.4f, .5f); lift(0); lift(1);
        Expect(s, "a refused scroll counts as nothing", q.Used + " " + (q.Counts(t, c) ?? "none"), "True none");

        c = Panes(Pane(.5f, 1000, "2-up"), Pane(1, 2000, "2-up 2-down"));
        begin(.4f, .25f); move(.4f, .125f); got = wheel(); begin(.4f, .25f); move(.4f, .375f);
        Expect(s, "the upper zone scrolls, its unset row falls through", got + " / " + wheel(), "-125 0 / 250 0");
        c = Panes(Pane(1, 1000, "2-up 2-upright=x"));
        begin(.4f, .75f); move(.48f, .625f); move(.48f, .25f);
        Expect(s, "a set diagonal blocks, also if straightened later", wheel() + " " + q.Used, "0 0 False");
        c = Panes(Pane(1, 1000, "2-up"));
        begin(.4f, .75f); move(.48f, .625f); Expect(s, "an empty diagonal falls back to straight", wheel(), "-125 0");
        c = Panes(Pane(1, 1000, "2-up 2-upright=x"));
        begin(.4f, .75f); move(.4f, .625f); move(.6f, .5f); lift(0); lift(1);
        Expect(s, "no diagonal once scrolling", wheel() + " " + finish(), "-250 0 none");
        c.Locked = delegate(string g) { return g == "2-up"; };
        begin(.4f, .75f); move(.4f, .5f); Expect(s, "a locked row does not scroll", wheel(), "0 0");
        c = Panes(Pane(1, 1000, "2-up")); Profile app = new Profile(); app.Zones.Add(Pane(1, 2000, "2-up")); c.Profiles.Insert(0, app);
        begin(.4f, .75f); move(.4f, .5f); got = wheel(); ok = delegate(Profile p) { return p != app; }; begin(.4f, .75f); move(.4f, .5f); ok = delegate { return true; };
        Expect(s, "an app profile is asked before Default", got + " / " + wheel(), "-500 0 / -250 0");
        got = "";
        foreach (string acts in new string[] { "2-up", "2-up 2-downleft=x", "2-up 2-upleft=x", "2-up 2-upright=x" }) {
            c = Panes(Pane(1, 1000, acts)); begin(.4f, .5f); move(.4f, .48f); got += (v != 0) + " "; move(.4f, .46f); got += (v != 0) + ", ";
        }
        Expect(s, "3% only beside a set diagonal", got, "True True, True True, False True, False True, ");

        c = Panes(Pane(1, 1000, "2-up 2-left=x 2-hold=x"));
        begin(.4f, .75f); move(.4f, .5f); t += 700; bool held = q.HoldDue(t); report(.4f, .5f, two); lift(0); lift(1);
        Expect(s, "a scroll runs nothing else", held + " " + finish() + " " + sc.Said(q), "False none 2-up, profile Default, ran Scroll");
        begin(.4f, .5f); lift(0); lift(1); got = wheel() + " " + finish() + " " + (sc.Said(q) ?? "-");
        begin(.4f, .5f); t = 600; got += " / " + q.HoldDue(t); move(.4f, .25f); got += " " + wheel();
        begin(.4f, .5f); move(.25f, .5f); lift(0); lift(1); got += " / " + wheel() + " " + finish();
        Expect(s, "tap, hold and key swipe send no wheel", got, "0 0 2-tap - / True 0 0 / 0 0 2-left");
        c = Panes(Pane(1, 1000, "2-up"), Pane(1, 2000, "2-down"));
        begin(.4f, .5f); move(.4f, .25f); move(.4f, .75f); got = wheel(); lift(0); lift(1);
        Expect(s, "reversing runs no opposite row", got + " " + finish(), "250 0 none");

        c = Panes(Pane(1, 1000, "2-up 3-up=x"));
        begin(.4f, .75f); move(.4f, .625f); t += 8; report(.4f, .625f, three); got = sc.Active + " " + sc.Coasting + " " + q.Used;
        t += 8; report(.4f, .5f, three); lift(0); lift(1); lift(2);
        Expect(s, "a third finger ends the scroll and is judged again", got + " " + wheel() + " " + finish() + " " + (sc.Said(q) ?? "-"), "False False False -125 0 3-up -");
        c = Panes(Pane(1, 1000, "2-up"), Pane(1, 1000, "3-up")); c.Profiles[0].Zones[1].Act["3-up"].Speed = 2000;
        begin(.4f, .75f); move(.4f, .625f); t += 8; report(.4f, .625f, three); t += 8; report(.4f, .5f, three);
        Expect(s, "a third finger can scroll with its own speed", wheel() + " " + sc.Said(q), "-375 0 3-up, profile Default, ran Scroll");
        begin(.4f, .75f); move(.4f, .625f); lift(1); got = sc.Active + " " + sc.Coasting; t += 8; report(.4f, .25f, one); t += 8; report(.4f, .25f, two); t += 8; report(.4f, .125f, two);
        Expect(s, "one finger lifting ends it for good", got + " " + sc.Active + " " + wheel(), "False False False -125 0");
        begin(.4f, .75f); move(.4f, .625f); t += 3000; q.Expire(t); report(.4f, .625f, one); got = sc.Active + " " + wheel(); report(.4f, .625f, two); t += 8; report(.4f, .5f, two);
        Expect(s, "resting fingers carry on after a silence", got + " / " + sc.Active + " " + wheel(), "True -125 0 / True -250 0");

        c = Panes(Pane(1, 1000, "2-up"));
        Action flick = delegate { begin(.4f, .75f); for (int i = 1; i <= 6; i++) move(.4f, .75f - i * .03f); };
        flick(); lift(0); lift(1); got = sc.Coasting.ToString(); int more = coasted();
        Expect(s, "a flick coasts on the same way and stops", got + " " + (more < -100) + " " + sc.Coasting, "True True False");
        // Creeping at about 156 units a second: the movement caught up at the start is no speed.
        c.Profiles[0].Zones[0].Act["2-up"].Speed = 2500; begin(.4f, .75f); int step = 0;
        while (!sc.Active && step < 100) move(.4f, .75f - ++step * .0005f);
        move(.4f, .75f - ++step * .0005f); lift(0); Expect(s, "no coast after a creep and a quick lift", sc.Coasting + " " + coasted(), "False 0");
        c.Profiles[0].Zones[0].Act["2-up"].Speed = 1000;
        flick(); t += 60; lift(0); Expect(s, "no coast after a rest", sc.Coasting + " " + coasted(), "False 0");
        c.Profiles[0].Zones[0].Act["2-up"].Coast = 0; flick(); lift(0); Expect(s, "no coast at 0", sc.Coasting + " " + coasted(), "False 0");
        c.Profiles[0].Zones[0].Act["2-up"].Coast = 325;
        flick(); lift(0); sc.Stop(); Expect(s, "nothing coasts after a stop", sc.Coasting + " " + coasted(), "False 0");
        flick(); sc.Stop(); got = wheel(); move(.4f, .25f); Expect(s, "a stopped scroll does not resume", sc.Active + " " + (wheel() == got), "False True");
        flick(); sc.Tick(t + 9999); got = sc.Active.ToString(); sc.Tick(t + 10000); string ended = wheel(); move(.4f, .25f);
        Expect(s, "10 s of silence ends a scroll", got + " " + sc.Active + " " + (wheel() == ended), "True False True");
        flick(); lift(0); lift(1); t += 8; report(.4f, .5f, one); Expect(s, "a new touch ends a coast", sc.Coasting + " " + coasted(), "False 0");
        start(); no = "popup open"; report(.4f, .75f, two); move(.4f, .5f); no = null; move(.4f, .25f); lift(0); lift(1);
        Expect(s, "a refused scroll sends nothing and says why", wheel() + " " + sc.Active + " " + finish() + " " + sc.Said(q), "0 0 False none 2-up, popup open");
        flick(); lift(0); lift(1); bool going = sc.Coast(t += 8); sc.Stop(); got = wheel();
        Expect(s, "a stop during a coast leaves no further wheel call", going + " " + coasted() + " " + (wheel() == got), "True 0 True");
        start(); report(.4f, .75f, two); sc.Bar(q); move(.4f, .625f); got = wheel() + " " + q.Used; lift(0); lift(1);
        Expect(s, "a barred touch does not scroll but can still swipe", got + " " + finish() + " " + (sc.Said(q) ?? "-"), "0 0 False 2-up -");
        // The host is only asked to refuse, so it sends no wheel.
        ScrollHost host = new ScrollHost(); host.Bar = delegate(Scroller x) { x.Bar(q); };
        Action tried = delegate {
            start(); q.Update(0, true, .4f, .75f, t); q.Update(1, true, .46f, .75f, t);
            host.Do(delegate(Scroller x) { x.Update(q, t, c, ok, delegate { return "test"; }); });
            t += 8; q.Update(0, true, .4f, .5f, t); q.Update(1, true, .46f, .5f, t);
        };
        Action then = delegate {
            host.Do(delegate(Scroller x) { x.Update(q, t, c, ok, delegate { return "test"; }); got = x.Said(q) ?? "-"; });
        };
        tried(); host.Halted = true; then();
        Expect(s, "a button press does not bar a touch not yet scrolling", got, "2-up, test");
        tried(); host.Stop(); then();
        Expect(s, "letting go of everything bars the touch", got, "-");
        c = Panes(Pane(1, 1000, "2-up 3-up"));
        begin(.4f, .75f); move(.4f, .625f); sc.Pressed(); got = wheel(); move(.4f, .5f); t += 8; report(.4f, .5f, three); t += 8; report(.4f, .25f, three);
        Expect(s, "a button press ends a scroll for the whole touch", sc.Active + " " + (wheel() == got), "False True");
        Expect(s, "a real button down counts as held", App.AnyDown(delegate(int vk) { return (short)(vk == 2 ? -32768 : 0); }) + " " + App.AnyDown(delegate { return 1; }), "True False");
        Expect(s, "the wheel is marked as ours", KeySender.DescribeWheel(-120, false) + " / " + KeySender.DescribeWheel(7, true), "m2048 -120 / m4096 7");
    }
    static void CheckEditor(StringBuilder s) {
        Zone rolled = new Zone(); Deed scroll = Made(DeedType.Scroll, ""); scroll.Speed = 4000; scroll.Coast = 50; rolled.Act["3-up"] = scroll;
        using (ActionDialog e = new ActionDialog(rolled, "3-up", Only())) {
            Control yes = e.Controls.Find("ok", true)[0];
            Func<string> state = delegate { return e.Id + " " + yes.Enabled + " " + e.Controls.Find("scrollnote", true)[0].Text.StartsWith("Only"); };
            Expect(s, "the editor keeps a scroll", Flat(e.Entered()), Flat(scroll));
            string seen = state();
            ComboBox gesture = (ComboBox)e.Controls.Find("gesture", true)[0];
            gesture.SelectedIndex = gesture.Items.IndexOf("Tap"); seen += " / " + state();
            gesture.SelectedIndex = gesture.Items.IndexOf("Swipe up-left"); seen += " / " + state();
            gesture.SelectedIndex = gesture.Items.IndexOf("Swipe left"); seen += " / " + state();
            ((ComboBox)e.Controls.Find("fingers", true)[0]).SelectedIndex = 0; seen += " / " + state();
            Expect(s, "a scroll needs a straight swipe with more than one finger", seen, "3-up True False / 3-tap False True / 3-upleft False True / 3-left True False / 1-left False True");
        }
        using (ActionDialog e = new ActionDialog(new Zone(), null, Only())) {
            ComboBox types = (ComboBox)e.Controls.Find("type", true)[0], gesture = (ComboBox)e.Controls.Find("gesture", true)[0]; Control yes = e.Controls.Find("ok", true)[0];
            types.SelectedIndex = types.Items.IndexOf("Hold mouse button");
            Func<string> state = delegate { return e.Id + " " + yes.Enabled + " " + e.Controls.Find("holdnote", true)[0].Text.StartsWith("Only"); };
            string seen = state();
            gesture.SelectedIndex = gesture.Items.IndexOf("Hold"); seen += " / " + state();
            ((ComboBox)e.Controls.Find("fingers", true)[0]).SelectedIndex = 1; seen += " / " + state();
            gesture.SelectedIndex = gesture.Items.IndexOf("Tap"); seen += " / " + state();
            Expect(s, "a mouse hold needs a hold gesture", seen, "1-tap False True / 1-hold True False / 2-hold True False / 2-tap False True");
        }
        Zone held = new Zone(); held.Act["1-hold"] = Made(DeedType.HoldButton, "middle");
        using (ActionDialog e = new ActionDialog(held, "1-hold", Only()))
            Expect(s, "the editor keeps a mouse hold", e.Entered().Type + " " + e.Entered().Value + " " + e.Controls.Find("ok", true)[0].Enabled, "HoldButton middle True");
        Expect(s, "open target tidied", ActionDialog.Tidy(" \"C:\\a b\\x.exe\" ") + " | " + ActionDialog.Tidy("WWW.example.com") + " | " + ActionDialog.Tidy("\"www.example.com\"") + " | " + ActionDialog.Tidy("mailto:") + " | " + ActionDialog.Tidy("\""),
            "C:\\a b\\x.exe | https://WWW.example.com | https://www.example.com | mailto: | \"");
        Expect(s, "tabs become spaces", ActionDialog.Untab("a\tb\t\tc"), "a b  c");
        Deed key = Deed.Key("a"), open = Made(DeedType.Open, "notepad"), text = Made(DeedType.Text, "hi");
        Func<Deed, string> done = delegate(Deed d) { return ActionDialog.Complete(d) ? "y" : "n"; };
        Expect(s, "complete single actions", done(key) + done(Deed.Key("")) + done(open) + done(Made(DeedType.Open, "")) + done(text) + done(Made(DeedType.Text, ""))
            + done(Waits(50)) + done(Waits(60000)) + done(Waits(49)) + done(Waits(60001)), "ynynynyynn");
        Deed full = Made(DeedType.Steps, ""), over = Made(DeedType.Popup, "");
        for (int i = 0; i < Deed.MaxSteps; i++) full.Kids.Add(key);
        for (int i = 0; i <= Deed.MaxChoices; i++) over.Kids.Add(key);
        Expect(s, "complete lists", done(Made(DeedType.Steps, "")) + done(Made(DeedType.Steps, "", key)) + done(full) + done(Made(DeedType.Toggle, "", key)) + done(Made(DeedType.Toggle, "", key, text))
            + done(Made(DeedType.Popup, "")) + done(Made(DeedType.Popup, "", key)) + done(over) + done(Made(DeedType.Popup, "", Made(DeedType.Text, ""))), "nyynynynn");
        Func<Deed[], string> pause = delegate(Deed[] d) { return ActionDialog.Unpaused(new List<Deed>(d)).ToString(); };
        Expect(s, "pause suggested", pause(new Deed[] { open, text }) + " " + pause(new Deed[] { key, open, open, key }) + " " + pause(new Deed[] { open, Waits(500), key }) + " " + pause(new Deed[] { text, open }), "1 3 -1 -1");

        // What goes in comes out, also after looking at the other types.
        Deed args = open.Clone(); args.Args = "--new \"My file\"";
        Deed lines = Made(DeedType.Text, "one\ntwo"); lines.Enter = true;
        Deed choice = lines.Clone(); choice.Name = "Thanks";
        Deed[] all = { Deed.Key("Ctrl+c"), args, lines, Made(DeedType.Steps, "", args, Waits(55), lines), Made(DeedType.Toggle, "", key, text), Made(DeedType.Popup, "", choice, key) };
        foreach (Deed d in all) {
            Zone z = new Zone(); z.Act["1-tap"] = d;
            using (ActionDialog e = new ActionDialog(z, "1-tap")) {
                e.Room = new Rectangle(0, 0, 4000, 3000);
                ComboBox types = (ComboBox)e.Controls.Find("type", true)[0]; int was = types.SelectedIndex;
                for (int i = 0; i < types.Items.Count; i++) types.SelectedIndex = i;
                types.SelectedIndex = was; Deed got = e.Entered();
                Expect(s, "the editor keeps " + d.Type, Flat(got) + " " + e.Controls.Find("ok", true)[0].Enabled + " " + (got == d), Flat(d) + " True False");
            }
        }
        using (ActionDialog e = new ActionDialog(choice, Place.Choice, "Popup choice 1", true))
            Expect(s, "a choice keeps its name", e.Entered().Name + " " + ((ComboBox)e.Controls.Find("type", true)[0]).Items.Count, "Thanks 4");
        using (ActionDialog e = new ActionDialog(null, Place.Step, "Step 1", false))
            Expect(s, "a new step is not complete", e.Controls.Find("ok", true)[0].Enabled + " " + ((ComboBox)e.Controls.Find("type", true)[0]).Items.Count, "False 4");

        using (ActionDialog e = new ActionDialog(new Zone(), null, Only("ThreeFingerTapEnabled")))
        using (Form host = Unshown(e)) {
            e.PerformLayout();
            Func<string, Rectangle> at = delegate(string n) { Control c = e.Controls.Find(n, true)[0]; Rectangle b = c.Bounds; for (Control p = c.Parent; p != e; p = p.Parent) b.Offset(p.Location); return b; };
            string above = "";
            foreach (string n in new string[] { "usefor", "fingers", "gesture" }) if (at(n).Top < at("type").Bottom) above += n + " ";
            Expect(s, "Use for sits below the action type", above, "");
            ((ComboBox)e.Controls.Find("fingers", true)[0]).SelectedIndex = 2; string why = e.Controls.Find("blocked", true)[0].Text;
            Expect(s, "three fingers are set to Nothing", why.Contains("set three-finger taps to \"Nothing\"") ? "yes" : why, "yes");
        }
        Zone filled = new Zone(); filled.Act["1-tap"] = args;
        using (ActionDialog e = new ActionDialog(filled, "1-tap", Only())) {
            ComboBox types = (ComboBox)e.Controls.Find("type", true)[0];
            e.StartAt(DeedType.Open); Expect(s, "starting on its own type keeps the fields", Flat(e.Entered()), Flat(args));
            e.StartAt(DeedType.Text); Expect(s, "starting on another type selects it", types.Text + " " + e.Entered().Type, "Type text Text");
        }

        // It grows with its content and stays on its screen, scrolling only when the screen is too small.
        float dpi; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96;
        Zone one = new Zone(); one.Act["1-tap"] = Made(DeedType.Popup, "", key);
        using (ActionDialog e = new ActionDialog(one, "1-tap"))
        using (Form host = Unshown(e)) {
            e.Zoom(1 / dpi);
            Rectangle area = new Rectangle(0, 0, 900, 700); e.Room = area;
            Resized(e, new Size(480, 380)); e.Location = new Point(600, 500); e.Grow();
            Expect(s, "the dialog is pushed back onto its screen", area.Contains(e.Bounds) ? "yes" : e.Bounds.ToString(), "yes");
            e.Room = area = new Rectangle(0, 0, 500, 240); e.Location = new Point(100, 100); e.Grow(); e.PerformLayout();
            Expect(s, "a small screen makes the middle scroll", area.Contains(e.Bounds) + " " + Scrolls(e) + " " + InWindow(e, "ok") + " " + InWindow(e, "cancel"), "True True True True");
        }
    }
    static void Shot(Form f, string path) {
        f.StartPosition = FormStartPosition.Manual; f.Location = new Point(-6000, -6000); f.ShowInTaskbar = false; f.Show(); Application.DoEvents();
        using (Bitmap b = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(b, new Rectangle(0, 0, b.Width, b.Height)); b.Save(path, System.Drawing.Imaging.ImageFormat.Png); }
        f.Dispose();
    }
    // Every copy shares one settings file, so a new build keeps them. One beside the exe is taken over only while there is none.
    static string SharedIni(string exeDir, string sharedDir) {
        Directory.CreateDirectory(sharedDir);
        string ini = Path.Combine(sharedDir, "CornerTap.ini"), beside = Path.Combine(exeDir, "CornerTap.ini");
        if (!File.Exists(ini) && File.Exists(beside)) File.Copy(beside, ini);
        return ini;
    }
    [STAThread] static void Main(string[] a) {
        string dir = AppDomain.CurrentDomain.BaseDirectory, ini = Path.Combine(dir, "CornerTap.ini"), arg = a.Length > 0 ? a[0] : "";
        SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); // tests measure as the app does
        if (arg == "--check") {
            string o = Path.Combine(dir, "check.txt");
            try { Check(ini, o); if (fails > 0) Environment.ExitCode = 1; } catch (Exception x) { File.WriteAllText(o, "FAILED " + x); Environment.ExitCode = 1; }
            return;
        }
        if (arg == "--shot") {
            Config c = Config.Load(ini);
            if (c.Profiles.Count > 0 && c.Profiles[0].Zones.Count > 2) { // a few more gestures, for the picture only
                List<Zone> z = c.Profiles[0].Zones;
                Deed thanks = Made(DeedType.Text, "Thanks! Pat"); thanks.Name = "Thanks";
                Deed mail = Made(DeedType.Open, "mailto:"); mail.Name = "Open email";
                z[0].Act["1-double"] = Made(DeedType.Popup, "", thanks, mail);
                z[0].Act["1-edgeleft"] = Made(DeedType.Toggle, "", Deed.Key("MediaPlayPause"), Deed.Key("VolumeMute"));
                z[0].Act["2-hold"] = Made(DeedType.Steps, "", Made(DeedType.Open, "notepad"), Waits(1000), Made(DeedType.Text, "Hello"));
                z[2].Act["1-up"] = Deed.Key("VolumeUp"); z[2].Act["1-down"] = Deed.Key("VolumeDown");
            }
            Zone zone = c.Profiles.Count > 0 && c.Profiles[0].Zones.Count > 0 ? c.Profiles[0].Zones[0] : new Zone();
            Shot(new SettingsForm(c, ini, null, delegate { }), Path.Combine(dir, "shot1.png")); Shot(new ActionDialog(zone, zone.Act.ContainsKey("1-double") ? "1-double" : null), Path.Combine(dir, "shot2.png"));
            SettingsForm second = new SettingsForm(c, ini, null, delegate { }); second.Page(true); Shot(second, Path.Combine(dir, "shot3.png"));
            Shot(new AppPicker("firefox; gimp", Procs("firefox", "Inbox - Gmail - Mozilla Firefox", "notepad", "Untitled - Notepad", "explorer", "Downloads"), c), Path.Combine(dir, "shot4.png")); return;
        }
        if (arg == "--admin") { // the elevated helper; its exit code says how it went
            try { Environment.ExitCode = AdminMode.Current.Helper(a, Launch.Raised); } catch (Exception) { Environment.ExitCode = 1; }
            return;
        }
        if (!Claim()) { Msg.Show(null, "CornerTap is already running. Look for its icon near the clock.", "CornerTap", MessageBoxButtons.OK); return; }
        try {
            // A held button is let go however the app fails. Set before the first form is made.
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) {
                LetGoHeld("error");
                using (ThreadExceptionDialog box = new ThreadExceptionDialog(e.Exception))
                    if (box.ShowDialog() == DialogResult.Abort) { Application.Exit(); Environment.Exit(0); }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate { LetGoHeld("crash"); KeySender.Flush(1000); };
            AppDomain.CurrentDomain.ProcessExit += delegate { LetGoHeld("process exit"); KeySender.Flush(1000); };
            try {
                string shared = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CornerTap");
                AsUser.Do(delegate { ini = SharedIni(dir, shared); });
                AdminMode mode = AdminMode.Current;
                if (arg == "--settings" && mode.On && !Launch.Raised) AsUser.Do(delegate { File.WriteAllText(Reopen(ini), ""); }); // the task takes no arguments
                string note; if (!Arrive(mode, out note)) return;
                if (Launch.Raised) { // what it opens starts where the user's own CornerTap would
                    string origin = mode.On ? mode.Origin : Application.ExecutablePath;
                    Launch.Folder = origin != null && Directory.Exists(Path.GetDirectoryName(origin)) ? Path.GetDirectoryName(origin) : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                }
                bool reopen = File.Exists(Reopen(ini)); if (reopen) AsUser.Do(delegate { File.Delete(Reopen(ini)); });
                App f = new App(ini); if (arg == "--settings" || reopen || !File.Exists(ini)) f.ShowSettings();
                if (note != null) f.Note(note);
                Application.Run(); GC.KeepAlive(f);
            }
            catch (Exception x) { LetGoHeld("error"); Msg.Show(null, x.Message, "CornerTap", MessageBoxButtons.OK); }
        } finally { Unclaim(); }
    }
}
