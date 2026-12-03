// Oeffnungen im unteren Loetstopplack des offiziellen Pico-W-Modells auflisten (= freiliegende Loetflaechen).
// Aufruf: SwPads.exe <Pico-W-offiziell.SLDASM>
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

class SwPads {
    const double MM = 0.001;

    static int Main(string[] args) {
        SldWorks sw;
        try { sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
        catch (COMException) { sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application")); }
        int e = 0, w = 0;
        var doc = (ModelDoc2)sw.OpenDoc6(args[0], (int)swDocumentTypes_e.swDocASSEMBLY, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        var asm = (AssemblyDoc)doc;
        foreach (string want in new[] { "SOLDERMASK_BOTTOM", "SOLDERMASK_TOP" }) {
            foreach (Component2 c in (object[])asm.GetComponents(false)) {
                if (!c.Name2.Contains(want)) continue;
                object bi; var bodies = (object[])c.GetBodies3((int)swBodyType_e.swSolidBody, out bi);
                if (bodies == null) continue;
                foreach (Body2 b in bodies) {
                    // groesste ebene Flaeche
                    Face2 best = null; double area = 0;
                    foreach (Face2 f in (object[])b.GetFaces()) {
                        var s = (Surface)f.GetSurface();
                        if (!s.IsPlane()) continue;
                        if (f.GetArea() > area) { area = f.GetArea(); best = f; }
                    }
                    if (best == null) continue;
                    var list = new List<string>();
                    foreach (Loop2 lp in (object[])best.GetLoops()) {
                        if (lp.IsOuter()) continue;
                        double[] bb = { 1e9, 1e9, -1e9, -1e9 };
                        bool round = false;
                        foreach (Edge ed in (object[])lp.GetEdges()) {
                            var cu = (Curve)ed.GetCurve();
                            if (cu.IsCircle()) {
                                var cp = (double[])cu.CircleParams;
                                double r = cp[6];
                                if (ed.GetStartVertex() == null) round = true;
                                Inc(bb, cp[0] - r, cp[1] - r); Inc(bb, cp[0] + r, cp[1] + r);
                            } else {
                                var sv = (Vertex)ed.GetStartVertex(); var ev = (Vertex)ed.GetEndVertex();
                                if (sv != null) { var p = (double[])sv.GetPoint(); Inc(bb, p[0], p[1]); }
                                if (ev != null) { var p = (double[])ev.GetPoint(); Inc(bb, p[0], p[1]); }
                            }
                        }
                        double wx = (bb[2] - bb[0]) / MM, wy = (bb[3] - bb[1]) / MM;
                        list.Add(string.Format("  Mitte x {0,6:0.00} y {1,6:0.00}  Groesse {2:0.00} x {3:0.00}{4}",
                            (bb[0] + bb[2]) / 2 / MM, (bb[1] + bb[3]) / 2 / MM, wx, wy, round ? " rund" : ""));
                    }
                    list.Sort();
                    Console.WriteLine(want + ": " + list.Count + " Oeffnungen (Flaeche " + (area / MM / MM).ToString("0") + " mm2)");
                    foreach (var l in list) Console.WriteLine(l);
                }
            }
        }
        return 0;
    }

    static void Inc(double[] bb, double x, double y) {
        bb[0] = Math.Min(bb[0], x); bb[1] = Math.Min(bb[1], y); bb[2] = Math.Max(bb[2], x); bb[3] = Math.Max(bb[3], y);
    }
}
