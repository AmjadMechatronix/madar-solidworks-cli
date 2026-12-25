// Read-only commands.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

static partial class Msw
{
    struct Dim { public string Name, Unit, Flags; public double Value; public string Text { get { return Name + "=" + N(Value) + Unit + Flags; } } }

    static double Factor(IDimension d)
    {
        int t = d.GetType();
        return t == (int)swDimensionParamType_e.swDimensionParamTypeDoubleLinear ? 1000.0 : t == (int)swDimensionParamType_e.swDimensionParamTypeDoubleAngular ? 180.0 / Math.PI : 1.0;
    }

    static void Walk(IModelDoc2 doc, Action<IFeature> act)
    {
        HashSet<int> seen = new HashSet<int>();
        IFeature f = doc.FirstFeature() as IFeature;
        while (f != null) { WalkSub(f, act, seen); f = f.GetNextFeature() as IFeature; }
    }

    static void WalkSub(IFeature f, Action<IFeature> act, HashSet<int> seen)
    {
        if (!seen.Add(f.GetID())) return;
        act(f);
        IFeature s = f.GetFirstSubFeature() as IFeature;
        while (s != null) { WalkSub(s, act, seen); s = s.GetNextSubFeature() as IFeature; }
    }

    static List<Dim> ReadDims(IModelDoc2 doc)
    {
        List<Dim> r = new List<Dim>(); HashSet<string> seen = new HashSet<string>();
        Walk(doc, delegate(IFeature f)
        {
            IDisplayDimension dd = f.GetFirstDisplayDimension() as IDisplayDimension;
            while (dd != null)
            {
                IDimension d = dd.GetDimension2(0) as IDimension;
                if (d != null && seen.Add(d.FullName))
                {
                    double k = Factor(d); string[] p = d.FullName.Split('@');
                    r.Add(new Dim { Name = p.Length > 1 ? p[0] + "@" + p[1] : d.FullName, Value = d.SystemValue * k, Unit = k == 1000 ? "" : k == 1 ? "x" : "deg", Flags = d.DrivenState == (int)swDimensionDrivenState_e.swDimensionDriven ? "(driven)" : d.ReadOnly ? "(locked)" : "" });
                }
                dd = f.GetNextDisplayDimension(dd) as IDisplayDimension;
            }
        });
        return r;
    }

    static readonly HashSet<string> Noise = new HashSet<string> { "CommentsFolder", "FavoriteFolder", "HistoryFolder", "SelectionSetFolder", "SensorFolder", "DocsFolder", "DetailCabinet", "SurfaceBodyFolder", "SolidBodyFolder", "EnvFolder", "InkMarkupFolder", "EqnFolder", "MaterialFolder", "RefPlane", "OriginProfileFeature", "ProfileFeature", "MateGroup", "Reference", "ReferencePattern", "AmbientLight", "DirectionLight", "PointLight", "SpotLight", "LiveSectionFolder", "NotesAreaFtrFolder", "BlockFolder", "GraphicBodyFolder", "UnifiedViewFolder", "SwiftSchemaFolder", "AnnotationViewFeat", "MarkupCommentsFolder" };
    static bool IsNoise(string t) { return Noise.Contains(t) || t.StartsWith("Mate") || t.EndsWith("Folder"); }

    static List<string> Features(IModelDoc2 doc)
    {
        List<string> r = new List<string>();
        Walk(doc, delegate(IFeature f) { string t = f.GetTypeName2(); if (!IsNoise(t)) r.Add(f.Name + "[" + t + "]"); });
        return r;
    }

    static List<IComponent2> Components(IModelDoc2 doc, bool top)
    {
        object[] c = ((IAssemblyDoc)doc).GetComponents(top) as object[] ?? new object[0];
        return c.Cast<IComponent2>().ToList();
    }

    static string Size(IModelDoc2 doc)
    {
        double[] b = null;
        if (doc.GetType() == (int)swDocumentTypes_e.swDocPART)
        {
            // Exact extents of the solids (GetPartBox is only approximate).
            object[] bodies = ((IPartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, false) as object[];
            if (bodies != null)
            {
                b = new[] { 1e9, 1e9, 1e9, -1e9, -1e9, -1e9 };
                foreach (IBody2 x in bodies) for (int i = 0; i < 3; i++)
                {
                    double px, py, pz; double[] dir = { 0, 0, 0 };
                    dir[i] = 1; if (x.GetExtremePoint(dir[0], dir[1], dir[2], out px, out py, out pz)) b[i + 3] = Math.Max(b[i + 3], i == 0 ? px : i == 1 ? py : pz);
                    dir[i] = -1; if (x.GetExtremePoint(dir[0], dir[1], dir[2], out px, out py, out pz)) b[i] = Math.Min(b[i], i == 0 ? px : i == 1 ? py : pz);
                }
            }
        }
        else if (doc.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY) b = ((IAssemblyDoc)doc).GetBox((int)swBoundingBoxOptions_e.swBoundingBoxIncludeRefPlanes * 0) as double[];
        return b == null ? "n/a" : N1((b[3] - b[0]) * 1000) + "x" + N1((b[4] - b[1]) * 1000) + "x" + N1((b[5] - b[2]) * 1000);
    }

    static double[] Mass(IModelDoc2 doc) // mm3, kg, cx, cy, cz, mm2
    {
        IMassProperty m = doc.Extension.CreateMassProperty() as IMassProperty;
        if (m == null) return null;
        double[] c = m.CenterOfMass as double[]; if (c == null) return null;
        return new[] { m.Volume * 1e9, m.Mass, c[0] * 1000, c[1] * 1000, c[2] * 1000, m.SurfaceArea * 1e6 };
    }

    static string MassText(IModelDoc2 doc)
    {
        double[] m = Mass(doc);
        return m == null ? "no solid" : "vol " + N1(m[0]) + " mm3 | " + N(m[1]) + " kg | CG " + N1(m[2]) + "," + N1(m[3]) + "," + N1(m[4]);
    }

    static string Material(IModelDoc2 doc)
    {
        if (doc.GetType() != (int)swDocumentTypes_e.swDocPART) return "";
        string db; string m = ((IPartDoc)doc).GetMaterialPropertyName2("", out db);
        return " | material " + (string.IsNullOrEmpty(m) ? "NOT SET" : m);
    }

    static List<string> Problems(IModelDoc2 doc)
    {
        List<string> r = new List<string>(); object f, c, w;
        if (doc.Extension.GetWhatsWrongCount() == 0 || !doc.Extension.GetWhatsWrong(out f, out c, out w)) return r;
        object[] fs = f as object[]; int[] cs = c as int[]; bool[] ws = w as bool[];
        for (int i = 0; fs != null && i < fs.Length; i++)
        {
            IFeature x = fs[i] as IFeature;
            r.Add((ws[i] ? "warning " : "ERROR ") + (x == null ? "?" : x.Name) + " code " + (swFeatureError_e)cs[i]);
        }
        return r;
    }

    // IsSuppressed() is also true for lightweight parts, so read the exact state.
    static bool Off(IComponent2 c) { return c.GetSuppression2() == (int)swComponentSuppressionState_e.swComponentSuppressed; }

    static string PartName(IComponent2 c) { string p = c.GetPathName(); return string.IsNullOrEmpty(p) ? c.Name2 : Path.GetFileNameWithoutExtension(p); }

    static List<KeyValuePair<string, int>> Quantities(IModelDoc2 doc)
    {
        return Components(doc, false).Where(c => !Off(c) && !Same(Path.GetExtension(c.GetPathName()), ".sldasm"))
            .GroupBy(c => c.GetPathName() + "|" + c.ReferencedConfiguration, StringComparer.OrdinalIgnoreCase)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Count())).OrderByDescending(x => x.Value).ThenBy(x => x.Key).ToList();
    }

    // Part names in one assembly usually share a long start; print it once.
    static string Prefix(IEnumerable<string> names, Out o)
    {
        List<string> n = names.Distinct().ToList(); if (n.Count < 3) return "";
        string p = n[0]; foreach (string x in n) while (!x.StartsWith(p)) p = p.Substring(0, p.Length - 1);
        p = p.Substring(0, p.LastIndexOfAny(new[] { '_', '-', ' ' }) + 1); if (p.Length < 4) return "";
        o.Line("names start with " + p); return p;
    }

    static void Brief(string path, Out o)
    {
        List<string> missing = Refs(path).Where(x => !File.Exists(x)).ToList();
        With(path, true, delegate(IModelDoc2 doc)
        {
            int type = doc.GetType();
            object[] cfg = doc.GetConfigurationNames() as object[];
            string conf = type == 3 ? "" : " | config " + ((IConfiguration)doc.GetActiveConfiguration()).Name + "/" + (cfg == null ? ((string[])doc.GetConfigurationNames()).Length : cfg.Length);
            o.Line(Path.GetFileName(path) + conf + Material(doc));
            if (type == 3)
            {
                IDrawingDoc dr = (IDrawingDoc)doc; string[] sh = dr.GetSheetNames() as string[];
                o.Line("sheets " + sh.Length + ": " + string.Join(", ", sh));
            }
            else o.Line("size " + Size(doc) + " mm | " + MassText(doc));
            List<string> bad = Problems(doc);
            o.Line("problems " + bad.Count + " | missing refs " + missing.Count);
            o.List("PROBLEMS", bad, 5); o.List("MISSING", missing, 5);
            if (type == 2)
            {
                var all = Components(doc, false); var q = Quantities(doc);
                int mates = 0; Walk(doc, delegate(IFeature f) { if (f.GetTypeName2().StartsWith("Mate") && f.GetTypeName2() != "MateGroup") mates++; });
                o.Line("components " + all.Count + " | suppressed " + all.Count(c => Off(c)) + " | unique parts " + q.Count + " | top mates " + mates);
                List<IComponent2> tl = Components(doc, true); int cut = Prefix(tl.Select(PartName), o).Length, fix = tl.Count(c => c.IsFixed());
                o.List("TOP LEVEL " + tl.Count + ", fixed " + fix, tl.GroupBy(c => PartName(c)).OrderByDescending(g => g.Count()).Select(g => g.Count() + "x " + g.Key.Substring(cut)).ToList(), 8);
                foreach (IComponent2 c in all) o.Detail("  " + c.Name2 + (Off(c) ? " suppressed" : "") + (c.IsFixed() ? " fixed" : ""));
            }
            if (type != 3)
            {
                List<string> fs = Features(doc);
                if (fs.Count > 0) o.Line("features " + fs.Count + ": " + Cut(string.Join(" ", fs.ToArray()), 200)); foreach (string f in fs) o.Detail("  " + f);
                List<Dim> ds = ReadDims(doc);
                if (ds.Count > 0) o.Line("dims " + ds.Count + ": " + string.Join(" ", ds.Take(12).Select(d => d.Text).ToArray()) + (ds.Count > 12 ? " +" + (ds.Count - 12) : ""));
                foreach (Dim d in ds) o.Detail("  " + d.Text);
            }
        });
    }

    static void Dims(string path, string filter, Out o)
    {
        With(path, true, delegate(IModelDoc2 doc)
        {
            List<Dim> all = ReadDims(doc), d = all.Where(x => filter == null || Has(x.Name, filter)).ToList();
            o.Line(d.Count + "/" + all.Count + " dims (mm unless marked)");
            // Grouped by sketch or feature, so its name is written once.
            o.List("", d.GroupBy(x => x.Name.Substring(x.Name.IndexOf('@') + 1)).Select(g => g.Key + ": " + string.Join(" ", g.Select(x => x.Name.Split('@')[0] + "=" + N(x.Value) + x.Unit + x.Flags).ToArray())).ToList(), 20);
        });
    }

    static void Find(string path, string text, Out o)
    {
        With(path, true, delegate(IModelDoc2 doc)
        {
            List<string> r = new List<string>();
            Walk(doc, delegate(IFeature f) { if (Has(f.Name, text)) r.Add("feature " + f.Name + "[" + f.GetTypeName2() + "]" + (f.IsSuppressed() ? " suppressed" : "")); });
            r.AddRange(ReadDims(doc).Where(d => Has(d.Name, text)).Select(d => "dim " + d.Text));
            if (doc.GetType() == 2) r.AddRange(Components(doc, false).Where(c => Has(c.Name2, text)).Select(delegate(IComponent2 c)
            {
                IMathTransform t = c.Transform2; double[] m = t == null ? null : t.ArrayData as double[];
                return "comp " + Cut(c.Name2.Substring(c.Name2.LastIndexOf((char)47) + 1), 90) + (Off(c) ? " suppressed" : "") + (m == null ? "" : " @" + N1(m[9] * 1000) + "," + N1(m[10] * 1000) + "," + N1(m[11] * 1000));
            }));
            o.Line(r.Count + " matches"); o.List("", r, 15);
        });
    }

    static void Check(string path, Out o)
    {
        List<string> refs = Refs(path), missing = refs.Where(x => !File.Exists(x)).ToList();
        string root = Path.GetDirectoryName(path);
        With(path, true, delegate(IModelDoc2 doc)
        {
            bool ok = doc.ForceRebuild3(false);
            List<string> bad = Problems(doc), loose = new List<string>(), notes = new List<string>();
            if (doc.GetType() == 2)
                foreach (IComponent2 c in Components(doc, true)) if (!Off(c) && !c.IsFixed() && c.GetConstrainedStatus() == (int)swConstrainedStatus_e.swUnderConstrained) loose.Add(c.Name2);
            if (doc.GetType() == 1)
            {
                Walk(doc, delegate(IFeature f)
                {
                    if (f.GetTypeName2() != "ProfileFeature") return;
                    int st = ((ISketch)f.GetSpecificFeature2()).GetConstrainedStatus();
                    if (st != (int)swConstrainedStatus_e.swFullyConstrained) loose.Add(f.Name + " " + ((swConstrainedStatus_e)st).ToString().Replace("sw", ""));
                });
                if (Has(Material(doc), "NOT SET")) notes.Add("material not set, so mass is not reliable");
                object[] bodies = ((IPartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, false) as object[];
                if (bodies == null) notes.Add("no solid body"); else if (bodies.Length > 1) notes.Add(bodies.Length + " separate solid bodies");
            }
            bool fail = !ok || missing.Count > 0 || bad.Any(x => x.StartsWith("ERROR"));
            o.Line((fail ? "FAIL" : bad.Count + loose.Count + notes.Count > 0 ? "PASS WITH NOTES" : "PASS") + " | rebuild " + (ok ? "ok" : "FAILED") + " | problems " + bad.Count + " | missing refs " + missing.Count + "/" + refs.Count + " | not fully defined " + loose.Count);
            o.List("PROBLEMS", bad, 10); o.List("MISSING", missing, 10); o.List("NOT FULLY DEFINED", loose, 8); o.List("NOTES", notes, 5);
            List<string> outside = refs.Where(x => !x.StartsWith(root, StringComparison.OrdinalIgnoreCase)).ToList();
            if (outside.Count > 0) { o.Line("references outside its folder: " + outside.Count); foreach (string x in outside) o.Detail("  " + x); }
        });
    }

    static void NeedAsm(string p) { if (DocType(p) != 2) throw new Exception("This command needs an assembly (.sldasm)."); }

    static void Bom(string path, string csv, Out o)
    {
        NeedAsm(path);
        With(path, true, delegate(IModelDoc2 doc)
        {
            var q = Quantities(doc);
            o.Line(q.Sum(x => x.Value) + " parts | " + q.Count + " unique");
            int cut = Prefix(q.Select(x => Path.GetFileNameWithoutExtension(x.Key.Split('|')[0])), o).Length;
            o.List("", q.Select(x => { string[] p = x.Key.Split('|'); return x.Value + "x " + Path.GetFileNameWithoutExtension(p[0]).Substring(cut) + (Same(p[1], "Default") ? "" : " [" + p[1] + "]"); }).ToList(), 25);
            if (csv == null) return;
            StringBuilder s = new StringBuilder("Item,Qty,Part,Configuration,Path\r\n"); int i = 0;
            foreach (var x in q) { string[] p = x.Key.Split('|'); s.AppendLine(++i + "," + x.Value + ",\"" + Path.GetFileNameWithoutExtension(p[0]) + "\",\"" + p[1] + "\",\"" + p[0] + "\""); }
            File.WriteAllText(csv, s.ToString(), new UTF8Encoding(true)); o.Line("saved " + Path.GetFileName(csv));
        });
    }

    static void Clash(string path, string filter, Out o)
    {
        NeedAsm(path);
        With(path, true, delegate(IModelDoc2 doc)
        {
            IAssemblyDoc asm = (IAssemblyDoc)doc; asm.ResolveAllLightWeightComponents(false);
            IInterferenceDetectionMgr m = asm.InterferenceDetectionManager;
            m.TreatCoincidenceAsInterference = false; m.TreatSubAssembliesAsComponents = false; m.IncludeMultibodyPartInterferences = false;
            object[] all = m.GetInterferences() as object[] ?? new object[0];
            List<KeyValuePair<string, double>> rows = new List<KeyValuePair<string, double>>();
            foreach (IInterference x in all)
            {
                object[] c = x.Components as object[]; if (c == null) continue;
                if (filter != null && !c.Cast<IComponent2>().Any(k => Has(k.Name2, filter))) continue;
                rows.Add(new KeyValuePair<string, double>(string.Join(" <> ", c.Cast<IComponent2>().Select(PartName).OrderBy(k => k).ToArray()), x.Volume * 1e9));
                o.Detail(N(x.Volume * 1e9) + " mm3 | " + string.Join(" <> ", c.Cast<IComponent2>().Select(k => k.Name2).ToArray()));
            }
            m.Done();
            o.Line("interferences " + rows.Count + (filter == null ? "" : " touching '" + filter + "' of " + all.Length) + " | static position only");
            o.List("BY PAIR (largest volume first)", rows.GroupBy(x => x.Key).OrderByDescending(g => g.Max(x => x.Value)).Select(g => g.Count() + "x max " + N1(g.Max(x => x.Value)) + " mm3 | " + g.Key).ToList(), 12);
        });
    }

    static void Measure(string path, Out o)
    {
        With(path, true, delegate(IModelDoc2 doc)
        {
            double[] m = Mass(doc);
            o.Line("size " + Size(doc) + " mm | " + MassText(doc) + (m == null ? "" : " | area " + N1(m[5]) + " mm2") + Material(doc));
        });
    }

    static void Diff(string pa, string pb, Out o)
    {
        if (DocType(pa) != DocType(pb)) throw new Exception("Compare two files of the same type.");
        string[] head = new string[2]; Dictionary<string, string>[] v = { new Dictionary<string, string>(), new Dictionary<string, string>() };
        string[] ps = { pa, pb };
        for (int i = 0; i < 2; i++)
        {
            int j = i;
            With(ps[i], true, delegate(IModelDoc2 doc)
            {
                head[j] = "size " + Size(doc) + " | " + MassText(doc) + Material(doc);
                foreach (Dim d in ReadDims(doc)) v[j]["dim " + d.Name] = N(d.Value) + d.Unit;
                foreach (string f in Features(doc)) v[j]["feature " + f] = "yes";
                if (doc.GetType() == 2) foreach (var q in Quantities(doc)) { string k = "part " + Path.GetFileNameWithoutExtension(q.Key.Split('|')[0]) + " [" + q.Key.Split('|')[1] + "]"; int old = v[j].ContainsKey(k) ? int.Parse(v[j][k]) : 0; v[j][k] = (old + q.Value).ToString(); }
            });
        }
        o.Line("A " + head[0]); o.Line("B " + head[1]);
        List<string> r = new List<string>();
        foreach (string k in v[0].Keys.Union(v[1].Keys)) { string x, y; v[0].TryGetValue(k, out x); v[1].TryGetValue(k, out y); if (x != y) r.Add(k + ": " + (x ?? "-") + " -> " + (y ?? "-")); }
        o.Line(r.Count + " differences in dims, features and parts"); o.List("", r, 25);
    }
}
