// Gehaeuse fuer die ChargeDeck Bluetooth-Bruecke (Pico 2 W + S09) in SolidWorks erzeugen.
// Verbindet sich mit dem laufenden SolidWorks, baut Unterteil und Deckel und speichert je SLDPRT, STEP und JPG.
// Bauen: siehe build-sw.ps1. Masse in mm (die SolidWorks-API rechnet in Metern).
using System;
using System.IO;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

class SwGehaeuse {
    const double MM = 0.001;
    // Aussenmasse und Wand
    // Versorgung ueber Micro-USB von einer Powerbank, DX8 ueber angeloetetes USB-C-Kabel: kein Wandler, kein Akku innen
    const double L = 60, W = 36, H = 16, WALL = 2, R_OUT = 5, R_BOTTOM = 1.5;
    // Pico 2 W (Platine 51 x 21, Loecher 47 x 11,4); Layout-Koordinaten u (Laenge), v (Breite), USB-Wand bei u = -L/2
    // Platine u -26,7..24,3 / v -14..7
    static readonly double[,] HOLES = { { -24.7, -9.2 }, { 22.3, -9.2 }, { -24.7, 2.2 }, { 22.3, 2.2 } };
    // Micro-USB-Buchse des Pico (Stecker der Powerbank)
    const double USB_V = -3.5, USB_Y = 7.5, USB_W = 12, USB_H = 8;
    const double BOSS_D = 4.5, BOSS_HOLE = 1.8, BOSS_H = 3;   // Sockel ueber dem Boden
    // USB-Kabel zum DX8 direkt an den Pico geloetet (TP1-TP3 + VBUS): Kabel 3,3 mm, Loch neben der Platine
    const double CABLE_V = 11, CABLE_Y = 6, CABLE_D = 3.6;
    // Zugentlastung: zwei Stege innen beidseits des Kabels, Kabelbinder darum
    const double RELIEF_U = -24.5, RELIEF_W = 2, RELIEF_H = 6, RELIEF_GAP = 3.7;
    // Deckel
    const double LID_T = 2, LIP_H = 2, LIP_W = 1.2, LIP_GAP = 0.2;
    const double LED_X = 21.9, LED_Z = -2.2, LED_D = 2.0;          // Lichtloch ueber der LED
    // Schnappverbindung: Nasen an federnden Zungen des Steckrands (Laengsseiten), Rillen in den Innenwaenden
    const double SNAP_L = 20, SNAP_PROUD = 0.5, SNAP_H = 1.0, SNAP_Y = -1.0;   // Nase: Laenge, Ueberstand, Hoehe, Mitte (Deckel-y)
    const double SLIT_W = 1.0, SLIT_GAP = 0.5;                                  // Schlitze neben der Nase
    const double GROOVE_EXTRA = 0.2, GROOVE_DEPTH = 0.7;                        // Rille: Spiel, Tiefe in der Wand
    const double NOTCH_W = 8, NOTCH_H = 1.0;                                    // Hebelkerbe an der Antennenseite

    static SldWorks sw;
    static ModelDoc2 doc;
    static MathUtility mu;
    static string outDir;

    static int Main(string[] args) {
        outDir = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        try { sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
        catch (COMException) {
            Console.WriteLine("Starte SolidWorks ...");
            sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application"));
        }
        sw.Visible = true;
        mu = (MathUtility)sw.GetMathUtility();
        try {
            sw.CloseDoc(Path.Combine(outDir, "ChargeDeck-Pico-Bruecke.SLDASM"));
            CloseOld("ChargeDeck-Pico-Unterteil");
            CloseOld("ChargeDeck-Pico-Deckel");
            Base();
            Lid();
        } catch (Exception e) {
            Console.WriteLine("FEHLER: " + e.Message);
            return 1;
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------ Hilfen
    static ModelDoc2 NewPart() {
        string tpl = sw.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
        var d = (ModelDoc2)sw.NewDocument(tpl, 0, 0, 0);
        if (d == null) throw new Exception("Neues Teil nicht moeglich (Vorlage " + tpl + ")");
        d.SketchManager.AddToDB = true;
        d.SketchManager.DisplayWhenAdded = false;
        return d;
    }

    /** Standardebene: 0 = vorne, 1 = oben, 2 = rechts (unabhaengig von der Sprache). */
    static Feature StdPlane(int n) {
        Feature f = (Feature)doc.FirstFeature();
        int i = 0;
        while (f != null) {
            if (f.GetTypeName2() == "RefPlane") { if (i == n) return f; i++; }
            f = (Feature)f.GetNextFeature();
        }
        throw new Exception("Standardebene fehlt");
    }

    static Feature OffsetPlane(Feature from, double dist) {
        doc.ClearSelection2(true);
        from.Select2(false, 0);
        var p = (Feature)doc.FeatureManager.InsertRefPlane((int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_Distance, dist * MM, 0, 0, 0, 0);
        if (p == null) throw new Exception("Ebene nicht erzeugt");
        return p;
    }

    /** Ebene parallel zu "oben" in Hoehe y (mm), Seite wird geprueft. */
    static Feature PlaneAtY(Feature top, double y) {
        var p = OffsetPlane(top, Math.Abs(y));
        if (Math.Sign(PlaneOrigin(p)[1]) == Math.Sign(y)) return p;
        doc.ClearSelection2(true);
        p.Select2(false, 0);
        doc.EditDelete();
        doc.ClearSelection2(true);
        top.Select2(false, 0);
        p = (Feature)doc.FeatureManager.InsertRefPlane((int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_Distance
            | (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_OptionFlip, Math.Abs(y) * MM, 0, 0, 0, 0);
        if (p == null || Math.Sign(PlaneOrigin(p)[1]) != Math.Sign(y)) throw new Exception("Ebene in Hoehe " + y + " nicht moeglich");
        return p;
    }

    /** Rechteck in Modellkoordinaten x0..x1 / z0..z1 auf einer Ebene parallel zu "oben". */
    static void RectXZ(Sketch s, double y, double x0, double x1, double z0, double z1) {
        double[] a = ToSketch(s, x0, y, z0), b = ToSketch(s, x1, y, z1);
        doc.SketchManager.CreateCornerRectangle(a[0], a[1], 0, b[0], b[1], 0);
    }

    static Feature ExtrudeMid(double depth) {
        var f = (Feature)doc.FeatureManager.FeatureExtrusion3(true, false, false,
            (int)swEndConditions_e.swEndCondMidPlane, 0, depth * MM, 0, false, false, false, false, 0, 0,
            false, false, false, false, true, true, true, 0, 0, false);
        if (f == null) throw new Exception("Extrusion (Mitte) fehlgeschlagen");
        return f;
    }

    /** Ursprung einer Ebene (Modellkoordinaten in mm). */
    static double[] PlaneOrigin(Feature plane) {
        var rp = (RefPlane)plane.GetSpecificFeature2();
        var t = (MathTransform)rp.Transform;
        var a = (double[])t.ArrayData;
        return new[] { a[9] / MM, a[10] / MM, a[11] / MM };
    }

    static Sketch OpenSketch(Feature plane) {
        doc.ClearSelection2(true);
        plane.Select2(false, 0);
        doc.SketchManager.InsertSketch(true);
        return doc.SketchManager.ActiveSketch;
    }

    static Feature CloseSketch(Sketch s) {
        doc.SketchManager.InsertSketch(true);
        var f = (Feature)s;
        doc.ClearSelection2(true);
        f.Select2(false, 0);
        return f;
    }

    /** Modellpunkt (mm) in Skizzenkoordinaten (m). */
    static double[] ToSketch(Sketch s, double x, double y, double z) {
        var t = (MathTransform)s.ModelToSketchTransform;
        var p = (MathPoint)mu.CreatePoint(new[] { x * MM, y * MM, z * MM });
        p = (MathPoint)p.MultiplyTransform(t);
        return (double[])p.ArrayData;
    }

    /** Abgerundetes Rechteck in Skizzenkoordinaten (m), Mitte (cx, cy). */
    static void RoundRect(double cx, double cy, double w, double h, double r) {
        var sm = doc.SketchManager;
        double x0 = cx - w / 2, x1 = cx + w / 2, y0 = cy - h / 2, y1 = cy + h / 2;
        sm.CreateLine(x0 + r, y0, 0, x1 - r, y0, 0);
        sm.CreateArc(x1 - r, y0 + r, 0, x1 - r, y0, 0, x1, y0 + r, 0, 1);
        sm.CreateLine(x1, y0 + r, 0, x1, y1 - r, 0);
        sm.CreateArc(x1 - r, y1 - r, 0, x1, y1 - r, 0, x1 - r, y1, 0, 1);
        sm.CreateLine(x1 - r, y1, 0, x0 + r, y1, 0);
        sm.CreateArc(x0 + r, y1 - r, 0, x0 + r, y1, 0, x0, y1 - r, 0, 1);
        sm.CreateLine(x0, y1 - r, 0, x0, y0 + r, 0);
        sm.CreateArc(x0 + r, y0 + r, 0, x0, y0 + r, 0, x0 + r, y0, 0, 1);
    }

    static Feature Extrude(double depth, bool reverse) {
        var f = (Feature)doc.FeatureManager.FeatureExtrusion3(true, false, reverse,
            (int)swEndConditions_e.swEndCondBlind, 0, depth * MM, 0, false, false, false, false, 0, 0,
            false, false, false, false, true, true, true, 0, 0, false);
        if (f == null) throw new Exception("Extrusion fehlgeschlagen");
        return f;
    }

    static Feature Cut(int endCond, double depth, bool reverse) {
        var f = (Feature)doc.FeatureManager.FeatureCut4(true, false, reverse, endCond, 0, depth * MM, 0,
            false, false, false, false, 0, 0, false, false, false, false, false, true, true, true, true, false,
            0, 0, false, false);
        if (f == null) throw new Exception("Schnitt fehlgeschlagen");
        return f;
    }

    static void SelectFace(double x, double y, double z, bool append) {
        if (!doc.Extension.SelectByID2("", "FACE", x * MM, y * MM, z * MM, append, 0, null, 0))
            throw new Exception(string.Format("Flaeche bei ({0}, {1}, {2}) nicht gefunden", x, y, z));
    }

    static void Fillet(double r) {
        var f = doc.FeatureManager.FeatureFillet3(195, r * MM, 0, 0, 0, 0, 0, null, null, null, null, null, null, null);
        if (f == null) throw new Exception("Verrundung fehlgeschlagen");
    }

    static double[] Box() {
        var part = (PartDoc)doc;
        var bodies = (object[])part.GetBodies2((int)swBodyType_e.swSolidBody, true);
        double[] b = { 1e9, 1e9, 1e9, -1e9, -1e9, -1e9 };
        foreach (Body2 body in bodies) {
            var bb = (double[])body.GetBodyBox();
            for (int k = 0; k < 3; k++) { b[k] = Math.Min(b[k], bb[k] / MM); b[k + 3] = Math.Max(b[k + 3], bb[k + 3] / MM); }
        }
        return b;
    }

    static double Volume() {
        var mp = (MassProperty)doc.Extension.CreateMassProperty();
        return mp.Volume / (MM * MM * MM);
    }

    static void CloseOld(string name) {
        foreach (var ext in new[] { ".SLDPRT" }) sw.CloseDoc(Path.Combine(outDir, name + ext));
    }

    static void Save(string name) {
        doc.ClearSelection2(true);
        doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDisplayPlanes, 0, false);
        doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDisplaySketches, 0, false);
        doc.ShowNamedView2("*Isometric", 7);
        doc.ViewZoomtofit2();
        doc.GraphicsRedraw2();
        sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swStepAP, 214);
        foreach (var ext in new[] { ".SLDPRT", ".STEP", ".jpg" }) {
            string p = Path.Combine(outDir, name + ext);
            int err = 0, warn = 0;
            bool ok = doc.Extension.SaveAs(p, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref err, ref warn);
            Console.WriteLine((ok ? "gespeichert: " : "NICHT gespeichert (" + err + "): ") + p);
        }
    }

    // ------------------------------------------------------------------------------------ Unterteil
    static void Base() {
        doc = NewPart();
        Feature top = StdPlane(1), right = StdPlane(2);

        // Grundkoerper: abgerundeter Block, unten verrundet, dann ausgehoehlt (oben offen)
        var s = OpenSketch(top);
        RoundRect(0, 0, L * MM, W * MM, R_OUT * MM);
        CloseSketch(s);
        Extrude(H, false);
        var b = Box();
        if (b[1] < -0.01) throw new Exception("Block in falscher Richtung");
        doc.ClearSelection2(true);
        SelectFace(0, 0, 0, false);
        Fillet(R_BOTTOM);
        doc.ClearSelection2(true);
        SelectFace(0, H, 0, false);
        double vs = Volume();
        doc.InsertFeatureShell(WALL * MM, false);
        if (Volume() > vs * 0.6) throw new Exception("Wandung fehlgeschlagen");
        Console.WriteLine("Unterteil: Block, Verrundung, Wandung");

        // Wand mit den Oeffnungen: Ebene im Abstand L/2 von "rechts"; ihre Seite bestimmt die Spiegelung
        var wallPlane = OffsetPlane(right, L / 2);
        double wx = PlaneOrigin(wallPlane)[0];
        double m = wx < 0 ? 1 : -1;               // Layout: USB-Wand bei u = -L/2
        Console.WriteLine("USB-Wand bei x = " + wx.ToString("0.0"));

        // Sockel fuer den Pico (rund, mit Loch fuer M2-Blechschrauben)
        s = OpenSketch(top);
        for (int i = 0; i < 4; i++) {
            double[] c = ToSketch(s, m * HOLES[i, 0], 0, -HOLES[i, 1]);
            doc.SketchManager.CreateCircleByRadius(c[0], c[1], 0, BOSS_D / 2 * MM);
            doc.SketchManager.CreateCircleByRadius(c[0], c[1], 0, BOSS_HOLE / 2 * MM);
        }
        CloseSketch(s);
        Extrude(WALL + BOSS_H, false);
        Console.WriteLine("Sockel");

        // Oeffnungen in der Wand (Mittelebene, 5 mm tief: Wand ganz, innen nichts)
        s = OpenSketch(wallPlane);
        double[] c1 = ToSketch(s, wx, CABLE_Y, -CABLE_V);
        double[] c2 = ToSketch(s, wx, USB_Y, -USB_V);
        double[] ex = ToSketch(s, wx, USB_Y + 1, -USB_V);    // Lage der Hoehe in der Skizze
        bool yUp = Math.Abs(ex[1] - c2[1]) > Math.Abs(ex[0] - c2[0]);
        double uw = USB_W * MM, uh = USB_H * MM;
        if (yUp) RoundRect(c2[0], c2[1], uw, uh, 2 * MM);
        else RoundRect(c2[0], c2[1], uh, uw, 2 * MM);
        doc.SketchManager.CreateCircleByRadius(c1[0], c1[1], 0, CABLE_D / 2 * MM);
        CloseSketch(s);
        double v0 = Volume();
        Cut((int)swEndConditions_e.swEndCondMidPlane, 5, false);
        Console.WriteLine("Oeffnungen: " + (v0 - Volume()).ToString("0") + " mm3 entfernt");

        // Zugentlastung: zwei Stege (2 x 2 mm, 6 mm hoch) beidseits des Kabels hinter dem Loch
        s = OpenSketch(top);
        foreach (double dv in new[] { -(RELIEF_GAP + RELIEF_W) / 2, (RELIEF_GAP + RELIEF_W) / 2 }) {
            double[] c = ToSketch(s, m * RELIEF_U, 0, -(CABLE_V + dv));
            RoundRect(c[0], c[1], RELIEF_W * MM, RELIEF_W * MM, 0.4 * MM);
        }
        CloseSketch(s);
        Extrude(WALL + RELIEF_H, false);
        Console.WriteLine("Zugentlastung");

        // Rillen fuer die Schnappnasen in beiden Laengswaenden (Deckel liegt bei y = H auf)
        double zi = W / 2 - WALL;                          // Innenwand
        double gy = H + SNAP_Y;                            // Hoehe der Nasenmitte im Unterteil
        var gp = PlaneAtY(top, gy);
        s = OpenSketch(gp);
        double gl = SNAP_L / 2 + GROOVE_EXTRA;
        RectXZ(s, gy, -gl, gl, zi - 0.1, zi + GROOVE_DEPTH);
        RectXZ(s, gy, -gl, gl, -zi - GROOVE_DEPTH, -zi + 0.1);
        CloseSketch(s);
        double vg = Volume();
        Cut((int)swEndConditions_e.swEndCondMidPlane, SNAP_H + 2 * GROOVE_EXTRA, false);
        Console.WriteLine("Rillen: " + (vg - Volume()).ToString("0.0") + " mm3");
        gp.Select2(false, 0); doc.BlankRefGeom();

        // Hebelkerbe oben in der Wand an der Antennenseite (gegenueber der USB-Wand)
        double xa = -Math.Sign(wx) * L / 2;
        var np = PlaneAtY(top, H);
        s = OpenSketch(np);
        RectXZ(s, H, xa - 1, xa + Math.Sign(-xa) * (WALL + 0.01), -NOTCH_W / 2, NOTCH_W / 2);
        CloseSketch(s);
        double vn = Volume();
        Cut((int)swEndConditions_e.swEndCondMidPlane, 2 * NOTCH_H, false);
        Console.WriteLine("Hebelkerbe: " + (vn - Volume()).ToString("0.0") + " mm3");
        np.Select2(false, 0); doc.BlankRefGeom();

        // Innenkante oben leicht brechen (Deckel rutscht besser hinein) - Aussenkante oben verrunden
        doc.ClearSelection2(true);
        b = Box();
        Console.WriteLine(string.Format("Unterteil {0:0.0} x {1:0.0} x {2:0.0} mm, Volumen {3:0} mm3",
            b[3] - b[0], b[5] - b[2], b[4] - b[1], Volume()));
        // Ebenen ausblenden
        wallPlane.Select2(false, 0);
        doc.BlankRefGeom();
        Save("ChargeDeck-Pico-Unterteil");
    }

    // ------------------------------------------------------------------------------------ Deckel
    static void Lid() {
        doc = NewPart();
        Feature top = StdPlane(1);

        var s = OpenSketch(top);
        RoundRect(0, 0, L * MM, W * MM, R_OUT * MM);
        CloseSketch(s);
        Extrude(LID_T, false);
        doc.ClearSelection2(true);
        SelectFace(0, LID_T, 0, false);
        Fillet(1.0);
        Console.WriteLine("Deckel: Platte, Verrundung");

        // Steckrand nach unten (beim Drucken liegt der Deckel auf der Oberseite)
        double g = WALL + LIP_GAP;
        double ow = L - 2 * g, oh = W - 2 * g, ro = R_OUT - g;
        s = OpenSketch(top);
        RoundRect(0, 0, ow * MM, oh * MM, ro * MM);
        RoundRect(0, 0, (ow - 2 * LIP_W) * MM, (oh - 2 * LIP_W) * MM, (ro - LIP_W) * MM);
        CloseSketch(s);
        Extrude(LIP_H, true);
        var b = Box();
        if (b[1] > -LIP_H + 0.1) throw new Exception("Steckrand in falscher Richtung");
        Console.WriteLine("Steckrand");

        // Lichtloch ueber der LED des Pico (aus dem offiziellen Modell: Baugruppe x 21,9 / z -2,2)
        s = OpenSketch(top);
        double[] led = ToSketch(s, LED_X, 0, LED_Z);
        doc.SketchManager.CreateCircleByRadius(led[0], led[1], 0, LED_D / 2 * MM);
        CloseSketch(s);
        double vl = Volume();
        Cut((int)swEndConditions_e.swEndCondMidPlane, 10, false);
        Console.WriteLine("LED-Loch: " + (vl - Volume()).ToString("0.0") + " mm3");

        // Schnappzungen: je Laengsseite zwei Schlitze durch den Steckrand, dazwischen die Nase aussen
        double zo = W / 2 - g;                             // Aussenseite Steckrand
        var mp = PlaneAtY(top, -LIP_H / 2);
        s = OpenSketch(mp);
        double xs = SNAP_L / 2 + SLIT_GAP;
        foreach (double sx in new[] { -1.0, 1.0 })
            foreach (double sz in new[] { -1.0, 1.0 }) {
                double x0 = sx > 0 ? xs : -xs - SLIT_W, x1 = x0 + SLIT_W;
                double z0 = sz > 0 ? zo - LIP_W - 0.1 : -zo - 0.1, z1 = sz > 0 ? zo + 0.1 : -zo + LIP_W + 0.1;
                RectXZ(s, -LIP_H / 2, x0, x1, z0, z1);
            }
        CloseSketch(s);
        double vs2 = Volume();
        Cut((int)swEndConditions_e.swEndCondMidPlane, LIP_H, false);
        Console.WriteLine("Schlitze: " + (vs2 - Volume()).ToString("0.0") + " mm3");
        mp.Select2(false, 0); doc.BlankRefGeom();

        var np2 = PlaneAtY(top, SNAP_Y);
        s = OpenSketch(np2);
        RectXZ(s, SNAP_Y, -SNAP_L / 2, SNAP_L / 2, zo - 0.4, zo + SNAP_PROUD);
        RectXZ(s, SNAP_Y, -SNAP_L / 2, SNAP_L / 2, -zo - SNAP_PROUD, -zo + 0.4);
        CloseSketch(s);
        double vn2 = Volume();
        ExtrudeMid(SNAP_H);
        Console.WriteLine("Nasen: " + (Volume() - vn2).ToString("0.0") + " mm3");
        np2.Select2(false, 0); doc.BlankRefGeom();

        // Schriftzug 0,4 mm tief in die Oberseite
        var tp = OffsetPlane(top, LID_T);
        if (PlaneOrigin(tp)[1] < 0) throw new Exception("Textebene auf der falschen Seite");
        s = OpenSketch(tp);
        double[] p1 = ToSketch(s, -20, LID_T, -1);
        double[] p2 = ToSketch(s, -16.5, LID_T, 8);
        Text("ChargeDeck", p1, 4.5);
        Text("DX8 · Bluetooth", p2, 3.0);
        CloseSketch(s);
        double v0 = Volume();
        Cut((int)swEndConditions_e.swEndCondBlind, 0.4, false);
        if (Volume() >= v0 - 1) {
            doc.EditUndo2(1);
            CloseSketch(s);
            Cut((int)swEndConditions_e.swEndCondBlind, 0.4, true);
        }
        Console.WriteLine("Schriftzug: " + (v0 - Volume()).ToString("0.0") + " mm3");
        tp.Select2(false, 0);
        doc.BlankRefGeom();
        b = Box();
        Console.WriteLine(string.Format("Deckel {0:0.0} x {1:0.0} x {2:0.0} mm", b[3] - b[0], b[5] - b[2], b[4] - b[1]));
        Save("ChargeDeck-Pico-Deckel");
    }

    static void Text(string text, double[] p, double heightMm) {
        var st = (SketchText)doc.InsertSketchText(p[0], p[1], 0, text, 0, 0, 0, 100, 100);
        if (st == null) throw new Exception("Text nicht eingefuegt");
        var tf = (TextFormat)st.GetTextFormat();
        tf.CharHeight = heightMm * MM;
        st.SetTextFormat(false, tf);
    }
}
