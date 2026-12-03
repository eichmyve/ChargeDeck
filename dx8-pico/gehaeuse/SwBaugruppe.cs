// Baugruppe der ChargeDeck Bluetooth-Bruecke in SolidWorks: Unterteil, Deckel und Platzhalter fuer
// Pico 2 W und S09-Wandler. Setzt voraus, dass SwGehaeuse.exe die beiden Gehaeuseteile erzeugt hat.
// Aufruf: SwBaugruppe.exe <Ordner mit den Teilen>
using System;
using System.IO;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

class SwBaugruppe {
    const double MM = 0.001;
    static SldWorks sw;
    static ModelDoc2 doc;
    static MathUtility mu;
    static string dir;

    static int Main(string[] args) {
        dir = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        try { sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
        catch (COMException) {
            Console.WriteLine("Starte SolidWorks ...");
            sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application"));
        }
        sw.Visible = true;
        mu = (MathUtility)sw.GetMathUtility();
        try {
            foreach (var n in new[] { "ChargeDeck-Pico-Bruecke.SLDASM", "Pico-2W-Platzhalter.SLDPRT", "USB-Kabel-Litzen.SLDPRT" })
                sw.CloseDoc(Path.Combine(dir, n));
            Kabel();
            Assembly();
        } catch (Exception e) {
            Console.WriteLine("FEHLER: " + e.Message);
            return 1;
        }
        return 0;
    }

    // ------------------------------------------------------------------------------------ Hilfen
    static ModelDoc2 NewDoc(swUserPreferenceStringValue_e tpl) {
        string t = sw.GetUserPreferenceStringValue((int)tpl);
        var d = (ModelDoc2)sw.NewDocument(t, 0, 0, 0);
        if (d == null) throw new Exception("Neues Dokument nicht moeglich (" + t + ")");
        return d;
    }

    static Feature TopPlane() {
        Feature f = (Feature)doc.FirstFeature();
        int i = 0;
        while (f != null) {
            if (f.GetTypeName2() == "RefPlane") { if (i == 1) return f; i++; }
            f = (Feature)f.GetNextFeature();
        }
        throw new Exception("Ebene oben fehlt");
    }

    /** Rechteck (Mitte cx/cz in Modellkoordinaten, mm) auf der Ebene oben, extrudiert von y0 bis y0+h. */
    static void Block(double cx, double cz, double lx, double lz, double y0, double h, double[] holes) {
        doc.ClearSelection2(true);
        TopPlane().Select2(false, 0);
        doc.SketchManager.AddToDB = true;
        doc.SketchManager.InsertSketch(true);
        // Ebene oben: Skizze x = Modell x, Skizze y = -Modell z
        double sx = cx * MM, sy = -cz * MM;
        doc.SketchManager.CreateCenterRectangle(sx, sy, 0, sx + lx / 2 * MM, sy + lz / 2 * MM, 0);
        if (holes != null)
            for (int i = 0; i + 2 < holes.Length + 1; i += 3)
                doc.SketchManager.CreateCircleByRadius(holes[i] * MM, -holes[i + 1] * MM, 0, holes[i + 2] / 2 * MM);
        var sk = (Feature)doc.SketchManager.ActiveSketch;
        doc.SketchManager.InsertSketch(true);
        doc.ClearSelection2(true);
        sk.Select2(false, 0);
        var f = doc.FeatureManager.FeatureExtrusion3(true, false, false, (int)swEndConditions_e.swEndCondBlind, 0,
            h * MM, 0, false, false, false, false, 0, 0, false, false, false, false, true, true, true,
            y0 > 0 ? (int)swStartConditions_e.swStartOffset : (int)swStartConditions_e.swStartSketchPlane, y0 * MM, false);
        if (f == null) throw new Exception("Block nicht erzeugt");
    }

    static void Color(double r, double g, double b) {
        doc.MaterialPropertyValues = new double[] { r, g, b, 1, 1, 0.5, 0.3, 0, 0 };
    }

    static string Save(string name) {
        string p = Path.Combine(dir, name);
        int err = 0, warn = 0;
        if (!doc.Extension.SaveAs(p, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref err, ref warn)) {
            int r = doc.SaveAs3(p, 0, 2);
            if (r != 0) throw new Exception("Speichern fehlgeschlagen (" + err + "/" + r + "): " + p + " Titel " + doc.GetTitle());
        }
        Console.WriteLine("gespeichert: " + p);
        return p;
    }

    // ------------------------------------------------------------------------------------ Platzhalter
    static void Pico() {
        doc = NewDoc(swUserPreferenceStringValue_e.swDefaultTemplatePart);
        // Platine 51 x 21 x 1 mit 4 Loechern (2,1 mm), Ursprung in der Platinenmitte unten, USB bei +x
        Block(0, 0, 51, 21, 0, 1, new double[] { -23.5, -5.7, 2.1, 23.5, -5.7, 2.1, -23.5, 5.7, 2.1, 23.5, 5.7, 2.1 });
        Block(24.15, 0, 5.3, 7.5, 1, 2.6, null);      // Micro-USB-Buchse, ragt 1,3 mm ueber
        Block(2, 0, 7, 7, 1, 0.9, null);              // RP2350
        Block(-14, 0, 11, 10, 1, 1.6, null);          // Funkmodul mit Abschirmung
        Color(0.1, 0.5, 0.25);
        Save("Pico-2W-Platzhalter.SLDPRT");
    }

    static void S09() {
        doc = NewDoc(swUserPreferenceStringValue_e.swDefaultTemplatePart);
        Block(0, 0, 19, 14, 0, 1.2, null);            // Platine
        Block(2, 0, 6, 6, 1.2, 3, null);              // Spule
        Color(0.15, 0.3, 0.7);
        Save("S09-Wandler-Platzhalter.SLDPRT");
    }

    // ------------------------------------------------------------------------------------ Kabel
    // Alle Masse in Baugruppen-Koordinaten (mm): Kabelloch bei x = 30 (Wand), y = 6, z = -11.
    // Pico-Platine x -24,3..26,7, y 5..6 (Unterseite 5), z -7..14.
    const double WIRE = 1.0;

    static Feature StdPlane(int n) {
        Feature f = (Feature)doc.FirstFeature();
        int i = 0;
        while (f != null) {
            if (f.GetTypeName2() == "RefPlane") { if (i == n) return f; i++; }
            f = (Feature)f.GetNextFeature();
        }
        throw new Exception("Standardebene fehlt");
    }

    static double[] ToSketch(Sketch sk, double x, double y, double z) {
        var t = (MathTransform)sk.ModelToSketchTransform;
        var pt = (MathPoint)mu.CreatePoint(new[] { x * MM, y * MM, z * MM });
        return (double[])((MathPoint)pt.MultiplyTransform(t)).ArrayData;
    }

    /** Zylinder (Durchmesser d) von a nach b, a und b liegen auf einer Achsparallelen. */
    static void Cyl(double[] a, double[] b, double d, double[] rgb) {
        int ax = a[0] != b[0] ? 0 : a[1] != b[1] ? 1 : 2;
        int plane = ax == 0 ? 2 : ax == 1 ? 1 : 0;           // rechts / oben / vorne
        double lo = Math.Min(a[ax], b[ax]), len = Math.Abs(b[ax] - a[ax]);
        doc.ClearSelection2(true);
        StdPlane(plane).Select2(false, 0);
        doc.SketchManager.AddToDB = true;
        doc.SketchManager.InsertSketch(true);
        var sk = doc.SketchManager.ActiveSketch;
        double[] c = { a[0], a[1], a[2] };
        c[ax] = 0;
        double[] q = ToSketch(sk, c[0], c[1], c[2]);
        doc.SketchManager.CreateCircleByRadius(q[0], q[1], 0, d / 2 * MM);
        doc.SketchManager.InsertSketch(true);
        doc.ClearSelection2(true);
        ((Feature)sk).Select2(false, 0);
        bool offset = Math.Abs(lo) > 1e-9;
        var f = (Feature)doc.FeatureManager.FeatureExtrusion3(true, false, false, (int)swEndConditions_e.swEndCondBlind, 0,
            len * MM, 0, false, false, false, false, 0, 0, false, false, false, false, true, true, true,
            offset ? (int)swStartConditions_e.swStartOffset : (int)swStartConditions_e.swStartSketchPlane,
            Math.Abs(lo) * MM, lo < 0);
        if (f == null) throw new Exception("Zylinder nicht erzeugt");
        f.SetMaterialPropertyValues2(new double[] { rgb[0], rgb[1], rgb[2], 1, 1, 0.5, 0.4, 0, 0 },
            (int)swInConfigurationOpts_e.swThisConfiguration, null);
    }

    /** Litze als Folge achsparalleler Stuecke; Stuecke an den Knicken um den Radius verlaengert. */
    static void Wire(double[][] pts, double[] rgb) {
        double r = WIRE / 2;
        for (int i = 0; i + 1 < pts.Length; i++) {
            double[] a = (double[])pts[i].Clone(), b = (double[])pts[i + 1].Clone();
            int ax = a[0] != b[0] ? 0 : a[1] != b[1] ? 1 : 2;
            double dir = Math.Sign(b[ax] - a[ax]);
            if (i > 0) a[ax] -= dir * r;
            if (i + 2 < pts.Length) b[ax] += dir * r;
            Cyl(a, b, WIRE, rgb);
        }
    }

    static double[] P(double x, double y, double z) { return new[] { x, y, z }; }

    static void Kabel() {
        doc = NewDoc(swUserPreferenceStringValue_e.swDefaultTemplatePart);
        double[] RED = { 0.85, 0.1, 0.1 }, BLACK = { 0.08, 0.08, 0.08 }, WHITE = { 0.95, 0.95, 0.95 },
                 GREEN = { 0.1, 0.65, 0.25 }, JACKET = { 0.35, 0.35, 0.38 }, PAD = { 0.85, 0.7, 0.3 };
        // Lage der Anschluesse aus dem offiziellen Modell (Loetstopplack-Oeffnungen), in Baugruppen-Koordinaten:
        //   TP1 GND (22,2 | 3,5), TP2/TP3 USB D-/D+ (25,5 | 2,5) und (25,5 | 4,5) auf der Unterseite (y = 5),
        //   Pin 40 VBUS (25,3 | 12,4) oben (y = 6). Welche der beiden TP2 bzw. TP3 ist: Aufdruck pruefen.
        // Mantel: aussen 15 mm, durch das Loch, zwischen den Zugentlastungs-Stegen hindurch, endet innen bei x = 23
        Cyl(P(23, 6, -11), P(45, 6, -11), 3.3, JACKET);
        // Litzen beginnen 1 mm im Mantel (rot/schwarz oben, weiss/gruen unten) und laufen unter der Platine
        // in drei Hoehen, damit sie sich nicht kreuzen
        Wire(new[] { P(24, 6.6, -10.4), P(21, 6.6, -10.4), P(21, 10, -10.4), P(21, 10, 12.4), P(25.3, 10, 12.4), P(25.3, 6, 12.4) }, RED);
        Wire(new[] { P(24, 6.6, -11.6), P(18.2, 6.6, -11.6), P(18.2, 4.4, -11.6), P(18.2, 4.4, 3.5), P(22.2, 4.4, 3.5), P(22.2, 5, 3.5) }, BLACK);
        Wire(new[] { P(24, 5.4, -10.4), P(20.6, 5.4, -10.4), P(20.6, 2.9, -10.4), P(20.6, 2.9, 2.5), P(25.5, 2.9, 2.5), P(25.5, 5, 2.5) }, WHITE);
        Wire(new[] { P(24, 5.4, -11.6), P(19.4, 5.4, -11.6), P(19.4, 2.9, -11.6), P(19.4, 2.9, 4.5), P(25.5, 2.9, 4.5), P(25.5, 5, 4.5) }, GREEN);
        // Loetstellen (Zinn) als kleine Scheiben
        foreach (var t in new[] { P(22.2, 4.6, 3.5), P(25.5, 4.6, 2.5), P(25.5, 4.6, 4.5) }) Cyl(t, P(t[0], 5, t[2]), 1.4, PAD);
        Cyl(P(25.3, 6, 12.4), P(25.3, 6.4, 12.4), 1.6, PAD);
        var part = (PartDoc)doc;
        Save("USB-Kabel-Litzen.SLDPRT");
    }

    // ------------------------------------------------------------------------------------ Baugruppe
    static Component2 Add(AssemblyDoc asm, string file, double x, double y, double z) {
        return Add(asm, file, x, y, z, new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 });
    }

    static Component2 Add(AssemblyDoc asm, string file, double x, double y, double z, double[] rot) {
        string p = Path.Combine(dir, file);
        int e = 0, w = 0;
        int type = p.EndsWith(".SLDASM", StringComparison.OrdinalIgnoreCase) ? (int)swDocumentTypes_e.swDocASSEMBLY : (int)swDocumentTypes_e.swDocPART;
        sw.OpenDoc6(p, type, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        sw.ActivateDoc3(Path.GetFileName(doc.GetPathName()) == "" ? doc.GetTitle() : doc.GetPathName(), false, 0, ref e);
        var c = (Component2)asm.AddComponent5(p, (int)swAddComponentConfigOptions_e.swAddComponentConfigOptions_CurrentSelectedConfig,
            "", false, "", 0, 0, 0);
        if (c == null) throw new Exception("Komponente nicht eingefuegt: " + file);
        // Lage exakt setzen: Ursprung des Teils nach (x, y, z)
        var t = (MathTransform)mu.CreateTransform(new double[] { rot[0], rot[1], rot[2], rot[3], rot[4], rot[5], rot[6], rot[7], rot[8],
            x * MM, y * MM, z * MM, 1, 0, 0, 0 });
        c.Transform2 = t;
        return c;
    }

    static void Assembly() {
        doc = NewDoc(swUserPreferenceStringValue_e.swDefaultTemplateAssembly);
        var asm = (AssemblyDoc)doc;
        string title = doc.GetTitle();
        int e = 0;
        // Unterteil: Ursprung unten Mitte, USB-Wand bei x = +32 (siehe SwGehaeuse)
        var cBase = Add(asm, "ChargeDeck-Pico-Unterteil.SLDPRT", 0, 0, 0);
        sw.ActivateDoc3(title, false, 0, ref e);
        // Pico: offizielles Modell (Raspberry Pi, Pico W, gleiche Platine wie Pico 2 W).
        // Modell: Breite x 0..21, Laenge y 0..51 (USB bei +y), Oberseite z = 0.
        // Baugruppe: Laenge entlang x (USB bei +x, Platinenkante x = 26,7), Oberseite y = 6, Breite z -7..14.
        //   x = y_m - 24,3   y = z_m + 6   z = x_m - 7
        var cPico = Add(asm, "pico-w-offiziell\\Pico-W-offiziell.SLDASM", -24.3, 6, -7, new double[] { 0, 0, 1, 1, 0, 0, 0, 1, 0 });
        sw.ActivateDoc3(title, false, 0, ref e);
        var pb = (double[])cPico.GetBox(false, false);
        bool fits = Math.Abs(pb[0] / MM + 24.3) < 0.2 && Math.Abs(pb[2] / MM + 7) < 0.2;
        if (!fits) {     // andere Matrix-Konvention: transponiert versuchen
            cPico.Transform2 = (MathTransform)mu.CreateTransform(new double[] { 0, 1, 0, 0, 0, 1, 1, 0, 0, -24.3 * MM, 6 * MM, -7 * MM, 1, 0, 0, 0 });
            pb = (double[])cPico.GetBox(false, false);
        }
        Console.WriteLine(string.Format("Pico: x {0:0.00}..{1:0.00}  y {2:0.00}..{3:0.00}  z {4:0.00}..{5:0.00}",
            pb[0] / MM, pb[3] / MM, pb[1] / MM, pb[4] / MM, pb[2] / MM, pb[5] / MM));
        // Deckel: Platte liegt auf dem Rand (16 mm), Steckrand innen
        var cLid = Add(asm, "ChargeDeck-Pico-Deckel.SLDPRT", 0, 16, 0);
        sw.ActivateDoc3(title, false, 0, ref e);
        // Kabel mit Litzen: im Teil schon in Baugruppen-Koordinaten gezeichnet
        var cCable = Add(asm, "USB-Kabel-Litzen.SLDPRT", 0, 0, 0);
        sw.ActivateDoc3(title, false, 0, ref e);
        doc.ForceRebuild3(false);

        // alle fixieren (Lage ist berechnet, keine Verknuepfungen noetig)
        doc.ClearSelection2(true);
        foreach (var c in new[] { cBase, cPico, cLid, cCable }) c.Select4(true, null, false);
        asm.FixComponent();
        doc.ClearSelection2(true);

        // Kollisionen pruefen
        var ic = (InterferenceDetectionMgr)asm.InterferenceDetectionManager;
        ic.TreatCoincidenceAsInterference = false;
        var res = (object[])ic.GetInterferences();
        int n = res == null ? 0 : res.Length;
        Console.WriteLine("Ueberschneidungen: " + n);
        int relevant = 0;
        if (res != null) foreach (IInterference i in res) {
            var comps = (object[])i.Components;
            string s = "";
            var tops = new System.Collections.Generic.HashSet<string>();
            foreach (Component2 c in comps) { s += c.Name2 + " "; tops.Add(c.Name2.Split('/')[0]); }
            if (tops.Count < 2) continue;      // innerhalb des Pico-Modells
            relevant++;
            Console.WriteLine("  " + s + string.Format("{0:0.000} mm3", i.Volume / (MM * MM * MM)));
        }
        Console.WriteLine("davon zwischen verschiedenen Teilen: " + relevant);
        ic.Done();

        doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDisplayPlanes, 0, false);
        doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDisplayOrigins, 0, false);
        doc.ShowNamedView2("*Isometric", 7);
        doc.ViewZoomtofit2();
        Save("ChargeDeck-Pico-Bruecke.SLDASM");
        Save("ChargeDeck-Pico-Bruecke.jpg");
        // zweites Bild ohne Deckel, Blick auf die Oeffnungen
        cLid.Visible = (int)swComponentVisibilityState_e.swComponentHidden;
        doc.ShowNamedView2("*Isometric", 7);
        doc.ViewZoomtofit2();
        doc.GraphicsRedraw2();
        Save("ChargeDeck-Pico-Bruecke-offen.jpg");
        cLid.Visible = (int)swComponentVisibilityState_e.swComponentVisible;
        Save("ChargeDeck-Pico-Bruecke.STEP");
        doc.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref e, ref e);
    }
}
