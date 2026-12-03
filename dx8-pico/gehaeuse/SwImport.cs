// Offizielles STEP-Modell des Pico W in SolidWorks importieren, Bauteile mit Lage ausgeben, als Teil speichern.
// Aufruf: SwImport.exe <stp-Datei> <Zielordner>
using System;
using System.IO;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

class SwImport {
    const double MM = 0.001;

    static int Main(string[] args) {
        SldWorks sw;
        try { sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
        catch (COMException) { sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application")); }
        sw.Visible = true;
        int err = 0;
        var doc = (ModelDoc2)sw.LoadFile4(args[0], "r", null, ref err);
        if (doc == null) { Console.WriteLine("FEHLER: Import (" + err + ")"); return 1; }
        Console.WriteLine("Typ: " + (swDocumentTypes_e)doc.GetType() + ", Titel " + doc.GetTitle());
        if (doc.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY) {
            var asm = (AssemblyDoc)doc;
            var box = (double[])asm.GetBox((int)swBoundingBoxOptions_e.swBoundingBoxIncludeRefPlanes);
            Console.WriteLine(Fmt("Gesamt", box));
            foreach (Component2 c in (object[])asm.GetComponents(false)) {
                var b = (double[])c.GetBox(false, false);
                if (b != null) Console.WriteLine(Fmt(c.Name2, b));
            }
        } else {
            var part = (PartDoc)doc;
            foreach (Body2 body in (object[])part.GetBodies2((int)swBodyType_e.swSolidBody, false))
                Console.WriteLine(Fmt(body.Name, (double[])body.GetBodyBox()));
        }
        int e = 0, w = 0;
        string outp = Path.Combine(args[1], "Pico-W-offiziell" + (doc.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY ? ".SLDASM" : ".SLDPRT"));
        bool ok = doc.Extension.SaveAs(outp, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref e, ref w);
        Console.WriteLine((ok ? "gespeichert: " : "NICHT gespeichert (" + e + "): ") + outp);
        return 0;
    }

    static string Fmt(string n, double[] b) {
        return string.Format("{0,-40} x {1,7:0.00}..{2,7:0.00}  y {3,7:0.00}..{4,7:0.00}  z {5,7:0.00}..{6,7:0.00}",
            n, b[0] / MM, b[3] / MM, b[1] / MM, b[4] / MM, b[2] / MM, b[5] / MM);
    }
}
