// Commands that create new files. A failed command leaves no file behind.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

static partial class Msw
{
    const string RecipeHelp = @"RECIPE: one step per line, mm and degrees, # = comment. Part sits on Z=0, grows to +Z; X,Y from its centre.
box W H T            base plate (W along X, H along Y, T thick)
cyl D L              base cylinder
boss D L [x y]       cylinder added on top of the part's highest flat level
hole D x y [depth]   hole from the top; no depth = through all
slot L W x y [depth] straight slot along X, L = overall length
circ D N PCD [depth] bolt circle of N holes (first on +X)
grid D NX NY SX SY   NX x NY holes, spacing SX,SY, centred
corner R             round the vertical outer edges of a box (use before holes)
material NAME        name from the SOLIDWORKS material list
prop KEY=VALUE       custom property
expect VOLUME [tol%] fail unless the volume in mm3 matches (default 0.1%)";

    static void SaveNew(IModelDoc2 doc, string output)
    {
        int e = 0, w = 0;
        if (!doc.Extension.SaveAs(output, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref e, ref w) || !File.Exists(output)) throw new Exception("Save failed, code " + e);
    }

    static void SetDim(string source, string output, List<string> sets, Out o)
    {
        if (DocType(source) != 1) throw new Exception("setdim works on parts only.");
        if (Same(Path.GetFileName(source), Path.GetFileName(output))) throw new Exception("Give the copy a different file name.");
        File.Copy(source, output, false); File.SetAttributes(output, FileAttributes.Normal);
        try
        {
            With(output, false, delegate(IModelDoc2 doc)
            {
                double[] m0 = Mass(doc); string s0 = Size(doc);
                foreach (string s in sets)
                {
                    int k = s.LastIndexOf('='); if (k < 1) throw new Exception("Write changes as Name=Value: " + s);
                    string name = s.Substring(0, k); double val = D(s.Substring(k + 1));
                    IDimension d = doc.Parameter(name) as IDimension; if (d == null) throw new Exception("Dimension not found: " + name);
                    double f = Factor(d), old = d.SystemValue * f;
                    int rc = d.SetSystemValue3(val / f, (int)swSetValueInConfiguration_e.swSetValue_InThisConfiguration, null);
                    if (rc != 0) throw new Exception("SOLIDWORKS refused " + s + ", code " + rc);
                    o.Line(name + ": " + N(old) + " -> " + N(val));
                }
                Verify(doc);
                foreach (string s in sets) { int k = s.LastIndexOf('='); IDimension d = (IDimension)doc.Parameter(s.Substring(0, k)); if (Math.Abs(d.SystemValue * Factor(d) - D(s.Substring(k + 1))) > 1e-6) throw new Exception("Read-back differs: " + s); }
                int e = 0, w = 0; if (!doc.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref e, ref w)) throw new Exception("Save failed, code " + e);
                double[] m1 = Mass(doc);
                o.Line("size " + s0 + " -> " + Size(doc) + (m0 == null || m1 == null ? "" : " | vol " + N1(m0[0]) + " -> " + N1(m1[0]) + " mm3"));
                o.Line("saved " + Path.GetFileName(output));
            });
        }
        catch { File.Delete(output); throw; }
    }

    static void Verify(IModelDoc2 doc)
    {
        if (!doc.ForceRebuild3(false)) throw new Exception("Rebuild failed.");
        List<string> bad = Problems(doc); if (bad.Count > 0) throw new Exception("Rebuild problems: " + string.Join("; ", bad.Take(3).ToArray()));
    }

    static void Export(string path, string output, Out o)
    {
        string ext = Path.GetExtension(output).ToLowerInvariant(); bool drw = DocType(path) == 3;
        if (drw != (ext == ".pdf" || ext == ".dxf")) throw new Exception(drw ? "A drawing exports to .pdf or .dxf." : "A part or assembly exports to .step, .x_t or .stl.");
        With(path, true, delegate(IModelDoc2 doc)
        {
            int e = 0, w = 0;
            bool ok = doc.Extension.SaveAs(output, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent | (int)swSaveAsOptions_e.swSaveAsOptions_Copy, null, ref e, ref w);
            if (!ok || !File.Exists(output)) throw new Exception("Export failed, code " + e);
            o.Line("saved " + new FileInfo(output).Length / 1024 + " KB " + Path.GetFileName(output));
        });
    }

    static void Shot(string path, string output, string view, Out o)
    {
        Dictionary<string, int> v = new Dictionary<string, int> { { "iso", 7 }, { "front", 1 }, { "top", 5 }, { "right", 4 } };
        if (!v.ContainsKey(view)) throw new Exception("View must be iso, front, top or right.");
        string bmp = Path.Combine(Home, "shot_" + Guid.NewGuid().ToString("N") + ".bmp");
        With(path, true, delegate(IModelDoc2 doc)
        {
            doc.ShowNamedView2("", v[view]); doc.ViewZoomtofit2();
            if (!doc.SaveBMP(bmp, 1000, 700) || !File.Exists(bmp)) throw new Exception("SOLIDWORKS could not save the picture.");
        });
        using (System.Drawing.Image i = System.Drawing.Image.FromFile(bmp)) i.Save(output, System.Drawing.Imaging.ImageFormat.Png);
        File.Delete(bmp); o.Line("saved " + Path.GetFileName(output));
    }

    // ---------- recipe ----------
    static IModelDoc2 md; static double top;
    static double Mm(double v) { return v / 1000.0; }

    static IFeature Plane(int n) // 0 = Front (XY), 1 = Top (XZ), 2 = Right (YZ); found by order, so any language works
    {
        IFeature f = md.FirstFeature() as IFeature; int i = 0;
        while (f != null) { if (f.GetTypeName2() == "RefPlane" && i++ == n) return f; f = f.GetNextFeature() as IFeature; }
        throw new Exception("Default plane not found in the part template.");
    }

    static void Begin(double z)
    {
        md.ClearSelection2(true);
        // Later steps are sketched on the real top face, so they follow when a thickness is edited.
        if (z == 0) Plane(0).Select2(false, 0); else if (!((IEntity)TopFace()).Select4(false, null)) throw new Exception("Could not select the top face.");
        md.SketchManager.InsertSketch(true); md.SketchManager.AddToDB = true;
        double[] t = (double[])md.SketchManager.ActiveSketch.ModelToSketchTransform.ArrayData;
        if (Math.Abs(t[0] - 1) + Math.Abs(t[4] - 1) + Math.Abs(t[8] - 1) > 1e-6 || Math.Abs(t[9]) + Math.Abs(t[10]) > 1e-9) throw new Exception("Sketch axes do not match the part axes.");
    }

    static IFace2 TopFace()
    {
        IBody2 b = (IBody2)((object[])((IPartDoc)md).GetBodies2((int)swBodyType_e.swSolidBody, false))[0];
        foreach (IFace2 f in (object[])b.GetFaces())
        {
            double[] n = (double[])f.Normal, x = (double[])f.GetBox();
            if (n[2] > 0.999999 && Math.Abs(x[5] - Mm(top)) < 1e-7) return f;
        }
        throw new Exception("No flat face at the top level Z=" + N(top) + ".");
    }

    static void End(string name)
    {
        md.SketchManager.AddToDB = false; md.ClearSelection2(true);
        ISketch s = md.SketchManager.ActiveSketch; int st = s.GetConstrainedStatus();
        if (st != (int)swConstrainedStatus_e.swFullyConstrained) throw new Exception("Sketch for " + name + " is not fully defined: " + (swConstrainedStatus_e)st + ", points " + ((s.GetSketchPoints2() as object[]) ?? new object[0]).Length);
        ((IFeature)s).Name = "SK_" + name;
        // Leave the sketch open: the feature call that follows consumes it.
    }

    static void DimTo(double val, params object[] ents)
    {
        md.ClearSelection2(true);
        for (int i = 0; i < ents.Length; i++)
        {
            ISketchPoint p = ents[i] as ISketchPoint; ISketchSegment s = ents[i] as ISketchSegment;
            if (!(p != null ? p.Select4(i > 0, null) : s.Select4(i > 0, null))) throw new Exception("Could not select sketch geometry.");
        }
        IDisplayDimension d = md.AddDimension2(Mm(val), Mm(val), 0) as IDisplayDimension;
        if (d == null) throw new Exception("Could not add a dimension.");
    }

    // Ties a sketch point to the origin with relations or driving dimensions.
    static void Locate(ISketchPoint p, double x, double y)
    {
        Action<bool, string> rel = delegate(bool both, string r) { md.ClearSelection2(true); p.Select4(false, null); if (both) Origin(true); md.SketchAddConstraints(r); };
        if (x == 0 && y == 0) { rel(true, "sgCOINCIDENT"); return; }
        if (x == 0) rel(true, "sgVERTICALPOINTS2D"); else AxisDim(p, x, true);
        if (y == 0) rel(true, "sgHORIZONTALPOINTS2D"); else AxisDim(p, y, false);
    }

    static void Origin(bool append)
    {
        IFeature f = md.FirstFeature() as IFeature; while (f != null && f.GetTypeName2() != "OriginProfileFeature") f = f.GetNextFeature() as IFeature;
        if (f == null || !md.Extension.SelectByID2("Point1@" + f.Name, "EXTSKETCHPOINT", 0, 0, 0, append, 0, null, 0)) throw new Exception("Could not select the origin.");
    }

    static void AxisDim(ISketchPoint p, double v, bool horizontal)
    {
        md.ClearSelection2(true); p.Select4(false, null); Origin(true);
        object d = horizontal ? md.AddHorizontalDimension2(Mm(v / 2), Mm(-20), 0) : md.AddVerticalDimension2(Mm(-20), Mm(v / 2), 0);
        if (d == null) throw new Exception("Could not add a position dimension.");
    }

    static void Circle(double d, double x, double y)
    {
        ISketchSegment c = md.SketchManager.CreateCircleByRadius(Mm(x), Mm(y), 0, Mm(d / 2));
        if (c == null) throw new Exception("Could not draw a circle."); md.SketchManager.AddToDB = false;
        Locate((ISketchPoint)((ISketchArc)c).GetCenterPoint2(), x, y); DimTo(d, c);
    }

    static IFeature Named(IFeature f, string name) { if (f == null) throw new Exception("Feature failed: " + name); f.Name = name; return f; }

    static void Add(string name, double depth)
    {
        End(name);
        Named(md.FeatureManager.FeatureExtrusion3(true, false, false, 0, 0, Mm(depth), 0, false, false, false, false, 0, 0, false, false, false, false, true, true, true, 0, 0, false), name);
    }

    static IFeature Remove(string name, double depth) // from the top level downwards; depth 0 = through all
    {
        End(name);
        int end = depth <= 0 ? (int)swEndConditions_e.swEndCondThroughAll : (int)swEndConditions_e.swEndCondBlind;
        return Named(md.FeatureManager.FeatureCut4(true, false, false, end, 0, Mm(depth), 0, false, false, false, false, 0, 0, false, false, false, false, false, true, true, false, false, false, 0, 0, false, false), name);
    }

    static IFeature Axis(int p1, int p2, string name)
    {
        md.ClearSelection2(true); Plane(p1).Select2(false, 0); Plane(p2).Select2(true, 0);
        if (!md.InsertAxis2(true)) throw new Exception("Axis failed.");
        IFeature f = md.Extension.GetLastFeatureAdded(); f.Name = name; md.BlankRefGeom(); return f;
    }

    static void Corners(double r, string name)
    {
        IBody2 b = (IBody2)((object[])((IPartDoc)md).GetBodies2((int)swBodyType_e.swSolidBody, false))[0]; int n = 0; md.ClearSelection2(true);
        ISelectData sd = ((ISelectionMgr)md.SelectionManager).CreateSelectData(); sd.Mark = 1;
        foreach (IEdge e in (object[])b.GetEdges())
        {
            ICurve c = (ICurve)e.GetCurve(); if (!c.IsLine()) continue;
            double[] l = (double[])c.LineParams; if (Math.Abs(Math.Abs(l[5]) - 1) < 1e-6) { ((IEntity)e).Select4(true, (SelectData)sd); n++; }
        }
        if (n != 4) throw new Exception("corner needs a plain box (4 vertical edges, found " + n + "); put it right after box.");
        Named(md.FeatureManager.FeatureFillet3(195, Mm(r), 0, 0, 0, 0, 0, null, null, null, null, null, null, null) as IFeature, name);
    }

    static void Make(string recipe, string output, Out o)
    {
        List<string> steps = File.ReadAllLines(recipe).Select(x => x.Split('#')[0].Trim()).Where(x => x != "").ToList();
        if (steps.Count == 0) throw new Exception("The recipe is empty.");
        Connect();
        string tpl = app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
        if (!File.Exists(tpl)) tpl = @"C:\ProgramData\SOLIDWORKS\SOLIDWORKS 2024\templates\Part.PRTDOT";
        const int ask = (int)swUserPreferenceToggle_e.swInputDimValOnCreate; bool old = app.GetUserPreferenceToggle(ask);
        string title = null; bool saved = false; top = 0; int no = 0; string cur = "";
        try
        {
            app.SetUserPreferenceToggle(ask, false);
            md = app.NewDocument(tpl, 0, 0, 0) as IModelDoc2; if (md == null) throw new Exception("New part failed, template: " + tpl);
            title = md.GetTitle();
            foreach (string step in steps)
            {
                cur = step; no++; Step(step, no, o);
            }
            cur = "final check"; Verify(md);
            object[] bodies = ((IPartDoc)md).GetBodies2((int)swBodyType_e.swSolidBody, false) as object[];
            if (bodies == null || bodies.Length != 1) throw new Exception("Result is not one solid body.");
            string sum = "size " + Size(md) + " mm | " + MassText(md) + Material(md);
            SaveNew(md, output); saved = true; title = md.GetTitle();
            o.Line("made " + steps.Count + " steps | " + sum); o.Line("saved " + Path.GetFileName(output));
        }
        catch (Exception e) { throw new Exception("step " + no + " (" + cur + "): " + e.Message + (full ? "\r\n" + o.All : "")); }
        finally
        {
            app.SetUserPreferenceToggle(ask, old);
            if (title != null) app.CloseDoc(title);
            if (!saved && File.Exists(output)) File.Delete(output); // only a file this run created
        }
    }

    static void Step(string step, int no, Out o)
    {
        int sp = step.IndexOf(' '); if (sp < 0) throw new Exception("Incomplete step.");
        string c = step.Substring(0, sp).ToLowerInvariant(), rest = step.Substring(sp + 1).Trim(), id = c.ToUpperInvariant() + no;
        if (c == "material")
        {
            ((IPartDoc)md).SetMaterialPropertyName2("", "", rest); string db;
            if (!Same(((IPartDoc)md).GetMaterialPropertyName2("", out db), rest)) throw new Exception("Material not found: " + rest);
            return;
        }
        if (c == "prop")
        {
            int k = rest.IndexOf('='); if (k < 1) throw new Exception("Write prop KEY=VALUE.");
            md.Extension.get_CustomPropertyManager("").Add3(rest.Substring(0, k).Trim(), (int)swCustomInfoType_e.swCustomInfoText, rest.Substring(k + 1).Trim(), (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue); return;
        }
        double[] p = rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(D).ToArray();
        Dictionary<string, int[]> need = new Dictionary<string, int[]> { { "box", new[] { 3, 3 } }, { "cyl", new[] { 2, 2 } }, { "boss", new[] { 2, 4 } }, { "hole", new[] { 3, 4 } }, { "slot", new[] { 4, 5 } }, { "circ", new[] { 3, 4 } }, { "grid", new[] { 5, 5 } }, { "corner", new[] { 1, 1 } }, { "expect", new[] { 1, 2 } } };
        if (!need.ContainsKey(c)) throw new Exception("Unknown step '" + c + "'. Run: msw recipe");
        if (p.Length < need[c][0] || p.Length > need[c][1] || (c == "boss" && p.Length == 3)) throw new Exception("Wrong number of values. Run: msw recipe");
        for (int i = 0; i < p.Length; i++) if (p[i] <= 0 && !((c == "hole" && (i == 1 || i == 2)) || (c == "boss" && i > 1) || (c == "slot" && (i == 2 || i == 3)))) throw new Exception("Sizes must be above zero.");
        bool isBase = c == "box" || c == "cyl";
        if (isBase != (top == 0) && c != "expect") throw new Exception(isBase ? "Only one base (box or cyl) is allowed." : "Start with box or cyl.");
        double vol0 = top == 0 || c == "expect" ? 0 : Mass(md)[0];
        ISketchManager sm = md.SketchManager; double depth;
        switch (c)
        {
            case "box":
                {
                    Begin(0);
                    object[] seg = sm.CreateCornerRectangle(Mm(-p[0] / 2), Mm(-p[1] / 2), 0, Mm(p[0] / 2), Mm(p[1] / 2), 0) as object[]; if (seg == null) throw new Exception("Could not draw the rectangle.");
                    ISketchSegment h = null, v = null; ISketchPoint lo = null, hi = null;
                    foreach (ISketchSegment s in seg)
                    {
                        ISketchLine l = (ISketchLine)s; ISketchPoint a = (ISketchPoint)l.GetStartPoint2(), b = (ISketchPoint)l.GetEndPoint2();
                        bool flat = Math.Abs(a.Y - b.Y) < 1e-9; if (flat) h = s; else v = s;
                        md.ClearSelection2(true); s.Select4(false, null); md.SketchAddConstraints(flat ? "sgHORIZONTAL2D" : "sgVERTICAL2D");
                        foreach (ISketchPoint q in new[] { a, b }) { if (q.X < 0 && q.Y < 0) lo = q; if (q.X > 0 && q.Y > 0) hi = q; }
                    }
                    // Construction diagonal with its middle on the origin keeps the plate centred when W or H changes.
                    ISketchSegment dg = sm.CreateLine(Mm(-p[0] / 2), Mm(-p[1] / 2), 0, Mm(p[0] / 2), Mm(p[1] / 2), 0); dg.ConstructionGeometry = true;
                    ISketchPoint d1 = (ISketchPoint)((ISketchLine)dg).GetStartPoint2(), d2 = (ISketchPoint)((ISketchLine)dg).GetEndPoint2();
                    sm.AddToDB = false;
                    md.ClearSelection2(true); lo.Select4(false, null); d1.Select4(true, null); md.SketchAddConstraints("sgMERGEPOINTS");
                    md.ClearSelection2(true); hi.Select4(false, null); d2.Select4(true, null); md.SketchAddConstraints("sgMERGEPOINTS");
                    md.ClearSelection2(true); dg.Select4(false, null); Origin(true); md.SketchAddConstraints("sgATMIDDLE");
                    DimTo(p[0], h); DimTo(p[1], v);
                    Add(id, p[2]); top = p[2]; break;
                }
            case "cyl": Begin(0); Circle(p[0], 0, 0); Add(id, p[1]); top = p[1]; break;
            case "boss": Begin(top); Circle(p[0], p.Length > 2 ? p[2] : 0, p.Length > 2 ? p[3] : 0); Add(id, p[1]); top += p[1]; break;
            case "hole": Begin(top); Circle(p[0], p[1], p[2]); Remove(id, p.Length > 3 ? p[3] : 0); break;
            case "slot":
                {
                    if (p[0] <= p[1]) throw new Exception("Slot length must exceed its width.");
                    depth = p.Length > 4 ? p[4] : 0; Begin(top); sm.AddToDB = false; double half = (p[0] - p[1]) / 2;
                    ISketchSlot s = sm.CreateSketchSlot((int)swSketchSlotCreationType_e.swSketchSlotCreationType_line, (int)swSketchSlotLengthType_e.swSketchSlotLengthType_CenterCenter, Mm(p[1]), Mm(p[2] - half), Mm(p[3]), 0, Mm(p[2] + half), Mm(p[3]), 0, 0, 0, 0, 1, true);
                    if (s == null) throw new Exception("Could not draw the slot.");
                    if (sm.ActiveSketch.GetConstrainedStatus() != (int)swConstrainedStatus_e.swFullyConstrained)
                    {
                        ISketchPoint cp = s.GetCenterPointHandle() as ISketchPoint; if (cp == null) throw new Exception("Slot centre not found.");
                        Locate(cp, p[2], p[3]);
                    }
                    Remove(id, depth); break;
                }
            case "circ":
                {
                    if (p[1] != Math.Floor(p[1]) || p[1] < 2) throw new Exception("Hole count must be a whole number, 2 or more.");
                    Begin(top); Circle(p[0], p[2] / 2, 0); IFeature seed = Remove(id, p.Length > 3 ? p[3] : 0);
                    IFeature ax = Axis(1, 2, "AXIS_Z_" + no); md.ClearSelection2(true); ax.Select2(false, 1); seed.Select2(true, 4);
                    Named(md.FeatureManager.FeatureCircularPattern5((int)p[1], 2 * Math.PI, false, "NULL", false, true, false, false, false, false, 1, 0, "NULL", false) as IFeature, id + "_PATTERN"); break;
                }
            case "grid":
                {
                    if (p[1] != Math.Floor(p[1]) || p[2] != Math.Floor(p[2]) || p[1] * p[2] < 2) throw new Exception("Grid counts must be whole numbers, 2 holes or more.");
                    int nx = (int)p[1], ny = (int)p[2];
                    Begin(top); Circle(p[0], -(nx - 1) * p[3] / 2, -(ny - 1) * p[4] / 2); IFeature seed = Remove(id, 0);
                    IFeature ax = Axis(0, 1, "AXIS_X_" + no), ay = Axis(0, 2, "AXIS_Y_" + no);
                    // An axis may point either way, so keep the direction pair that cuts every hole.
                    double full1 = nx * ny * (vol0 - Mass(md)[0]); bool done = false;
                    for (int k = 0; k < 4 && !done; k++)
                    {
                        md.ClearSelection2(true); ax.Select2(false, 1); ay.Select2(true, 2); seed.Select2(true, 4);
                        IFeature g = md.FeatureManager.FeatureLinearPattern5(nx, Mm(p[3]), ny, Mm(p[4]), (k & 1) != 0, (k & 2) != 0, "NULL", "NULL", false, false, false, false, false, false, true, true, false, false, 0, 0, false, false) as IFeature;
                        if (g != null && Math.Abs(vol0 - Mass(md)[0] - full1) < 1e-3 * full1) { g.Name = id + "_PATTERN"; done = true; }
                        else if (g != null) { md.ClearSelection2(true); g.Select2(false, 0); md.EditDelete(); }
                    }
                    if (!done) throw new Exception("Not every grid hole lands fully on solid material.");
                    break;
                }
            case "corner": Corners(p[0], id); break;
            case "expect":
                {
                    double v = Mass(md)[0], tol = p.Length > 1 ? p[1] : 0.1, off = 100 * Math.Abs(v - p[0]) / p[0];
                    if (off > tol) throw new Exception("Volume is " + N1(v) + " mm3, " + N1(off) + "% away.");
                    o.Line("expected volume matched within " + N(off) + "%"); return;
                }
        }
        if (vol0 > 0)
        {
            double v1 = Mass(md)[0]; o.Detail(step + " | vol " + N1(vol0) + " -> " + N1(v1));
            if (Math.Abs(v1 - vol0) < 1e-3) throw new Exception("The step changed nothing; check its position.");
            if (c != "corner" && (c == "boss") != (v1 > vol0)) throw new Exception("The step changed the volume in the wrong direction.");
        }
    }
}
