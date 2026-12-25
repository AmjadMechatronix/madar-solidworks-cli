// MadarSW (msw) - short-answer SOLIDWORKS tools. C# 5 (built with the .NET Framework csc).
// Rules: works in its own background SOLIDWORKS; never saves a source file; outputs are always new files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

static partial class Msw
{
    const string Version = "1.2";
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly string Home = System.Environment.GetEnvironmentVariable("MSW_HOME") ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "MadarSW");
    static ISldWorks app;
    static bool full;
    static int targetPid;

    [DllImport("ole32.dll")] static extern int CreateBindCtx(int r, out IBindCtx c);

    static string N(double v) { return (Math.Abs(v) < 5e-5 ? 0 : v).ToString("0.####", Inv); }
    static string N1(double v) { return (Math.Abs(v) < 5e-3 ? 0 : v).ToString("0.##", Inv); }
    static double D(string s) { return double.Parse(s, NumberStyles.Float, Inv); }
    static bool Has(string s, string part) { return s != null && s.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0; }
    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static string Cut(string s, int n) { return s.Length <= n ? s : s.Substring(0, n - 1) + "~"; }

    // ---------- sessions ----------
    static ISldWorks FromRot(int pid)
    {
        IBindCtx ctx; CreateBindCtx(0, out ctx);
        IRunningObjectTable rot; ctx.GetRunningObjectTable(out rot);
        IEnumMoniker en; rot.EnumRunning(out en);
        IMoniker[] m = new IMoniker[1];
        while (en.Next(1, m, IntPtr.Zero) == 0)
        {
            string n; m[0].GetDisplayName(ctx, null, out n);
            if (n != "SolidWorks_PID_" + pid) continue;
            object o; rot.GetObject(m[0], out o); return o as ISldWorks;
        }
        return null;
    }

    static string WorkerFile { get { return Path.Combine(Home, "worker.txt"); } }

    // The worker is recognised by PID and start time, so a reused PID can never be mistaken for it.
    static Process Worker()
    {
        if (!File.Exists(WorkerFile)) return null;
        string[] s = File.ReadAllText(WorkerFile).Split('|');
        try
        {
            Process p = Process.GetProcessById(int.Parse(s[0]));
            if (!p.HasExited && Same(p.ProcessName, "SLDWORKS") && p.StartTime.ToUniversalTime().Ticks.ToString() == s[1]) return p;
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        return null;
    }

    [StructLayout(LayoutKind.Sequential)] struct MemStatus { public uint Len, Load; public ulong Total, Avail, PageTotal, PageAvail, VirtTotal, VirtAvail, Ext; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);
    static long FreeMb() { MemStatus m = new MemStatus(); m.Len = (uint)Marshal.SizeOf(typeof(MemStatus)); return GlobalMemoryStatusEx(ref m) ? (long)(m.Avail >> 20) : long.MaxValue; }

    // Between commands our session holds no open window. If it does, the user or another program
    // started working in it: hand it over (visible, stays open) and never touch it again.
    static bool Adopted(Process w)
    {
        ISldWorks s = FromRot(w.Id); if (s == null) return false;
        foreach (object d in s.GetDocuments() as object[] ?? new object[0])
            if (((IModelDoc2)d).Visible) { s.UserControl = true; s.Visible = true; File.Delete(WorkerFile); return true; }
        return false;
    }

    static void Connect()
    {
        if (app != null) return;
        if (targetPid != 0)
        {
            app = FromRot(targetPid);
            if (app == null) throw new Exception("No reachable SOLIDWORKS with PID " + targetPid);
            return;
        }
        Process w = Worker();
        if (w != null && Adopted(w)) w = null;
        if (w == null)
        {
            long free = FreeMb(); if (free < 4000) throw new Exception("Only " + free + " MB of memory is free; close a SOLIDWORKS session first, or use --pid N.");
            string exe = @"C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS\SLDWORKS.exe";
            if (!File.Exists(exe)) throw new Exception("SLDWORKS.exe not found: " + exe);
            ProcessStartInfo si = new ProcessStartInfo(exe, "/r"); // /r = no splash screen
            si.UseShellExecute = true; si.WindowStyle = ProcessWindowStyle.Minimized;
            w = Process.Start(si);
            File.WriteAllText(WorkerFile, w.Id + "|" + w.StartTime.ToUniversalTime().Ticks);
        }
        Stopwatch t = Stopwatch.StartNew();
        while (t.Elapsed.TotalSeconds < 180)
        {
            if (w.HasExited) throw new Exception("The background SOLIDWORKS closed while starting.");
            app = FromRot(w.Id);
            if (app != null)
            {
                try { if (app.StartupProcessCompleted) { app.UserControl = true; app.Visible = false; return; /* UserControl=false would make SOLIDWORKS exit after each command */ } }
                catch (COMException) { }
            }
            Thread.Sleep(500);
        }
        throw new Exception("Background SOLIDWORKS did not become ready in 180 s (a dialog may be open).");
    }

    static void Stop(Out o)
    {
        Process w = Worker();
        if (w == null) { o.Line("No background session."); return; }
        if (Adopted(w)) { o.Line("PID " + w.Id + " is now used by someone else; left open and handed over."); return; }
        app = FromRot(w.Id);
        if (app != null)
        {
            app.ExitApp(); Marshal.FinalReleaseComObject(app); app = null;
        }
        if (!w.WaitForExit(30000)) { o.Line("Exit requested; PID " + w.Id + " is still closing."); return; }
        File.Delete(WorkerFile); o.Line("Background session closed.");
    }

    // Each session is asked on its own thread, so a busy one cannot hold up the answer.
    static void Sessions(Out o)
    {
        Process w = Worker();
        var jobs = Process.GetProcessesByName("SLDWORKS").Select(delegate(Process p)
        {
            Out r = new Out(); string id = "PID " + p.Id + (w != null && w.Id == p.Id ? " msw-background" : " other");
            Thread th = new Thread(delegate() { try { Session(p.Id, id, r); } catch (Exception e) { r.Line(id + " | " + e.Message); } });
            th.IsBackground = true; th.Start(); return new { id, r, th };
        }).ToList();
        DateTime end = DateTime.Now.AddSeconds(10);
        foreach (var j in jobs)
        {
            if (!j.th.Join((int)Math.Max(1, (end - DateTime.Now).TotalMilliseconds))) { o.Line(j.id + " | busy, no answer in 10 s"); continue; }
            o.Short.Append(j.r.Short); o.All.Append(j.r.All);
        }
        if (jobs.Count == 0) o.Line("SOLIDWORKS is not running.");
    }

    static void Session(int pid, string id, Out o)
    {
        ISldWorks s = FromRot(pid); if (s == null) { o.Line(id + " | not reachable"); return; }
        IModelDoc2 act = s.ActiveDoc as IModelDoc2;
        o.Line(id + " | docs " + s.GetDocumentCount() + " | active: " + (act == null ? "none" : (act.GetSaveFlag() ? "UNSAVED " : "") + (act.GetPathName() == "" ? act.GetTitle() : act.GetPathName())));
        if (!full) return;
        foreach (object d in s.GetDocuments() as object[] ?? new object[0]) o.Detail("  " + (((IModelDoc2)d).Visible ? "window " : "loaded ") + ((IModelDoc2)d).GetPathName());
    }

    // ---------- files ----------
    static string Existing(string p)
    {
        p = Path.GetFullPath(p);
        if (!File.Exists(p)) throw new Exception("File not found: " + p);
        return p;
    }

    static string NewFile(string p, params string[] exts)
    {
        p = Path.GetFullPath(p);
        if (exts.Length > 0 && !exts.Contains(Path.GetExtension(p).ToLowerInvariant())) throw new Exception("Output must end with " + string.Join(" ", exts));
        if (File.Exists(p)) throw new Exception("Output already exists, choose a new name: " + p);
        if (!Directory.Exists(Path.GetDirectoryName(p))) throw new Exception("Output folder not found: " + Path.GetDirectoryName(p));
        return p;
    }

    static int DocType(string p)
    {
        switch (Path.GetExtension(p).ToLowerInvariant())
        {
            case ".sldprt": return (int)swDocumentTypes_e.swDocPART;
            case ".sldasm": return (int)swDocumentTypes_e.swDocASSEMBLY;
            case ".slddrw": return (int)swDocumentTypes_e.swDocDRAWING;
        }
        throw new Exception("Not a SOLIDWORKS file: " + p);
    }

    static void With(string path, bool readOnly, Action<IModelDoc2> work)
    {
        Connect();
        IModelDoc2 doc = app.GetOpenDocumentByName(path) as IModelDoc2;
        IModelDoc2 before = app.ActiveDoc as IModelDoc2;
        bool opened = doc == null;
        // A hidden document may be a stale copy from an earlier failure in the background session.
        if (opened)
        {
            int err = 0, warn = 0;
            int opt = (int)swOpenDocOptions_e.swOpenDocOptions_Silent | (readOnly ? (int)swOpenDocOptions_e.swOpenDocOptions_ReadOnly : 0);
            doc = app.OpenDoc6(path, DocType(path), opt, "", ref err, ref warn) as IModelDoc2;
            if (doc == null) throw new Exception("Open failed, code " + err);
            if (!Same(doc.GetPathName(), path)) throw new Exception("Another file with the same name is already loaded: " + doc.GetPathName());
        }
        try { work(doc); }
        finally
        {
            if (opened) app.CloseDoc(doc.GetTitle());
            if (before != null && targetPid != 0) { int e = 0; app.ActivateDoc3(before.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref e); }
        }
    }

    // ---------- output: short on screen, everything in a file ----------
    class Out
    {
        public readonly StringBuilder Short = new StringBuilder(), All = new StringBuilder();
        public void Line(string s) { Short.AppendLine(s); All.AppendLine(s); }
        public void Detail(string s) { All.AppendLine(s); }
        public void List(string title, IList<string> rows, int max)
        {
            if (rows.Count == 0) return;
            if (title != "") Line(title);
            for (int i = 0; i < rows.Count; i++) { if (i < max) Line("  " + rows[i]); else Detail("  " + rows[i]); }
            if (rows.Count > max) Short.AppendLine("  +" + (rows.Count - max) + " more");
        }
    }

    // ---------- cache: a result is reused only while every file it came from is unchanged ----------
    static string Stamp(string f) { FileInfo i = new FileInfo(f); return i.Exists ? i.Length + ":" + i.LastWriteTimeUtc.Ticks : "missing"; }

    static string CacheBase(string cmd, string[] args)
    {
        string key = Version + "|" + cmd + "|" + string.Join("|", args.Select(x => x.ToLowerInvariant()).ToArray());
        using (SHA1 h = SHA1.Create()) return Path.Combine(Home, "cache", cmd + "_" + BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").Substring(0, 16));
    }

    static bool FromCache(string b, out string s, out string all)
    {
        s = all = null;
        if (!File.Exists(b + ".deps") || !File.Exists(b + ".short") || !File.Exists(b + ".txt")) return false;
        foreach (string l in File.ReadAllLines(b + ".deps", Encoding.UTF8))
        {
            int k = l.IndexOf('|');
            if (Stamp(l.Substring(k + 1)) != l.Substring(0, k)) return false;
        }
        s = File.ReadAllText(b + ".short", Encoding.UTF8); all = File.ReadAllText(b + ".txt", Encoding.UTF8);
        return true;
    }

    static List<string> Refs(string path)
    {
        Connect();
        string[] r = app.GetDocumentDependencies2(path, true, true, false) as string[] ?? new string[0];
        HashSet<string> files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < r.Length; i += 2) files.Add(r[i]);
        return files.ToList();
    }

    static void Log(string cmd, int fullChars, int shown, bool cached, long ms)
    {
        File.AppendAllText(Path.Combine(Home, "usage.csv"), string.Join(",", new[] { DateTime.Now.ToString("s"), cmd, fullChars.ToString(), shown.ToString(), cached ? "cache" : "live", ms.ToString() }) + "\r\n");
    }

    static void Savings(Out o)
    {
        string f = Path.Combine(Home, "usage.csv");
        if (!File.Exists(f)) { o.Line("No usage yet."); return; }
        var rows = File.ReadAllLines(f).Select(x => x.Split(',')).Where(x => x.Length == 6).ToList();
        foreach (var g in rows.GroupBy(x => x[1]).OrderBy(x => x.Key))
        {
            double a = g.Sum(x => D(x[2])), b = g.Sum(x => D(x[3]));
            o.Line(g.Key + ": " + g.Count() + " runs | full " + a + " chars -> shown " + b + " | saved " + N1(a == 0 ? 0 : 100 * (1 - b / a)) + "%");
        }
        double ta = rows.Sum(x => D(x[2])), tb = rows.Sum(x => D(x[3]));
        o.Line("TOTAL: " + ta + " -> " + tb + " chars | saved " + N1(ta == 0 ? 0 : 100 * (1 - tb / ta)) + "% of tool output (not of the whole conversation)");
    }

    static int Usage()
    {
        Console.WriteLine(@"msw " + Version + @"  (short answers; add --full for everything, --pid N to use an open session)
READ   brief <file> | dims <file> [text] | find <file> <text> | check <file> | bom <asm> [new.csv]
       clash <asm> [name-filter] | diff <fileA> <fileB> | measure <file>
WRITE  make <recipe.txt> <new.sldprt> | setdim <part> <new.sldprt> D1@Sketch1=8 [more...]
       export <file> <new.step|.x_t|.stl|.pdf|.dxf> | shot <file> <new.png> [iso|front|top|right]
OTHER  sessions | stop | savings | recipe (recipe language help)");
        return 2;
    }

    static int Main(string[] argv)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        List<string> a = argv.ToList();
        try
        {
            full = a.Remove("--full");
            int k = a.IndexOf("--pid");
            if (k >= 0) { if (k + 1 >= a.Count) return Usage(); targetPid = int.Parse(a[k + 1]); a.RemoveRange(k, 2); }
            if (a.Count == 0) return Usage();
            string cmd = a[0].ToLowerInvariant(); a.RemoveAt(0);
            Dictionary<string, int[]> arity = new Dictionary<string, int[]> {
                {"brief",new[]{1,1}},{"dims",new[]{1,2}},{"find",new[]{2,2}},{"check",new[]{1,1}},{"bom",new[]{1,2}},{"clash",new[]{1,2}},{"diff",new[]{2,2}},{"measure",new[]{1,1}},
                {"make",new[]{2,2}},{"setdim",new[]{3,99}},{"export",new[]{2,2}},{"shot",new[]{2,3}},{"sessions",new[]{0,0}},{"stop",new[]{0,0}},{"savings",new[]{0,0}},{"recipe",new[]{0,0}} };
            if (!arity.ContainsKey(cmd) || a.Count < arity[cmd][0] || a.Count > arity[cmd][1]) return Usage();
            if (cmd == "recipe") { Console.WriteLine(RecipeHelp); return 0; }
            Directory.CreateDirectory(Path.Combine(Home, "cache"));

            Stopwatch t = Stopwatch.StartNew();
            Out o = new Out();
            if (cmd == "savings") { Savings(o); Console.Write(o.Short); return 0; }
            if (cmd == "sessions") { Sessions(o); Console.Write(full ? o.All : o.Short); return 0; }

            // One msw at a time: they share one background session.
            using (Mutex mx = new Mutex(false, "Local\\MadarSW_Worker"))
            {
                bool got; try { got = mx.WaitOne(300000); } catch (AbandonedMutexException) { got = true; }
                if (!got) throw new Exception("Another msw command has been running for over 5 minutes.");
                try { return Run(cmd, a, o, t); }
                finally { mx.ReleaseMutex(); }
            }
        }
        catch (Exception e) { Console.WriteLine("ERROR: " + e.Message); if (full) Console.WriteLine(e.StackTrace); return 1; }
    }

    static int Run(string cmd, List<string> a, Out o, Stopwatch t)
    {
        if (cmd == "stop") { Stop(o); Console.Write(o.Short); return 0; }
        bool cacheable = targetPid == 0 && (cmd == "brief" || cmd == "dims" || cmd == "find" || cmd == "check" || cmd == "clash" || cmd == "diff" || cmd == "measure" || (cmd == "bom" && a.Count == 1));
        a[0] = Existing(a[0]);
        if (cmd == "diff") a[1] = Existing(a[1]);
        string b = CacheBase(cmd, a.ToArray()), s = null, all = null;
        bool hit = cacheable && FromCache(b, out s, out all);
        if (!hit)
        {
            string[] deps = new string[0];
            if (cacheable)
            {
                List<string> f = new List<string> { a[0] }; if (cmd == "diff") f.Add(a[1]);
                foreach (string x in f.ToArray()) f.AddRange(Refs(x));
                deps = f.Distinct(StringComparer.OrdinalIgnoreCase).Select(x => Stamp(x) + "|" + x).ToArray(); // stamped before reading
            }
            switch (cmd)
            {
                case "brief": Brief(a[0], o); break;
                case "dims": Dims(a[0], a.Count > 1 ? a[1] : null, o); break;
                case "find": Find(a[0], a[1], o); break;
                case "check": Check(a[0], o); break;
                case "bom": Bom(a[0], a.Count > 1 ? NewFile(a[1], ".csv") : null, o); break;
                case "clash": Clash(a[0], a.Count > 1 ? a[1] : null, o); break;
                case "diff": Diff(a[0], a[1], o); break;
                case "measure": Measure(a[0], o); break;
                case "make": Make(a[0], NewFile(a[1], ".sldprt"), o); break;
                case "setdim": SetDim(a[0], NewFile(a[1], ".sldprt"), a.Skip(2).ToList(), o); break;
                case "export": Export(a[0], NewFile(a[1], ".step", ".stp", ".x_t", ".stl", ".pdf", ".dxf"), o); break;
                case "shot": Shot(a[0], NewFile(a[1], ".png"), a.Count > 2 ? a[2] : "iso", o); break;
            }
            s = o.Short.ToString(); all = o.All.ToString();
            File.WriteAllText(b + ".txt", all, Encoding.UTF8);
            if (cacheable) { File.WriteAllText(b + ".short", s, Encoding.UTF8); File.WriteAllLines(b + ".deps", deps, Encoding.UTF8); }
        }
        string shown = full ? all : s;
        if (!full && all.Length > s.Length) shown += "[full: " + b + ".txt]\r\n";
        Console.Write(shown);
        Log(cmd, all.Length, shown.Length, hit, t.ElapsedMilliseconds);
        return 0;
    }
}
