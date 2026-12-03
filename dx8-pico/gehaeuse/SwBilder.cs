// Zusaetzliche Bilder der Baugruppe: Gehaeuse durchsichtig, Litzen sichtbar.
// Aufruf: SwBilder.exe <Ordner>
using System;
using System.IO;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

class SwBilder {
    static SldWorks sw;
    static ModelDoc2 doc;
    static string dir;

    static int Main(string[] args) {
        dir = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
        try { sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
        catch (COMException) { sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application")); }
        sw.Visible = true;
        int e = 0, w = 0;
        doc = (ModelDoc2)sw.OpenDoc6(Path.Combine(dir, "ChargeDeck-Pico-Bruecke.SLDASM"), (int)swDocumentTypes_e.swDocASSEMBLY,
            (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        if (doc == null) { Console.WriteLine("FEHLER: Baugruppe nicht geoeffnet (" + e + ")"); return 1; }
        var asm = (AssemblyDoc)doc;
        Component2 cBase = null, cLid = null, cPico = null;
        foreach (Component2 c in (object[])asm.GetComponents(true)) {
            string n = c.Name2;
            if (n.StartsWith("ChargeDeck-Pico-Unterteil")) cBase = c;
            else if (n.StartsWith("ChargeDeck-Pico-Deckel")) cLid = c;
            else if (n.StartsWith("Pico-W-offiziell")) cPico = c;
        }
        if (cBase == null || cLid == null || cPico == null) { Console.WriteLine("FEHLER: Komponenten fehlen"); return 1; }

        doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDisplayPlanes, 0, false);
        doc.Extension.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDisplayOrigins, 0, false);
        cLid.Visible = (int)swComponentVisibilityState_e.swComponentHidden;
        // Unterteil halbdurchsichtig
        cBase.MaterialPropertyValues = new double[] { 0.75, 0.78, 0.85, 1, 1, 0.3, 0.3, 0.7, 0 };

        Shot("*Isometric", "ChargeDeck-Pico-Kabel-iso.jpg");
        Shot("*Top", "ChargeDeck-Pico-Kabel-oben.jpg");
        // Pico weg: Litzen und Loetpunkte auf der Unterseite
        cPico.Visible = (int)swComponentVisibilityState_e.swComponentHidden;
        Shot("*Isometric", "ChargeDeck-Pico-Kabel-ohne-Pico.jpg");

        // nur Pico und Kabel, von unten: Litzen an TP1-TP3
        cPico.Visible = (int)swComponentVisibilityState_e.swComponentVisible;
        cBase.Visible = (int)swComponentVisibilityState_e.swComponentHidden;
        doc.ShowNamedView2("", (int)swStandardViews_e.swBottomView);
        Shot(null, "ChargeDeck-Pico-Kabel-unten.jpg");
        // schraeg von unten
        doc.ShowNamedView2("", (int)swStandardViews_e.swIsometricView);
        ((ModelView)doc.ActiveView).RotateAboutCenter(Math.PI * 0.62, 0);
        Shot(null, "ChargeDeck-Pico-Kabel-schraeg-unten.jpg");
        cBase.Visible = (int)swComponentVisibilityState_e.swComponentVisible;

        // zurueck: alles sichtbar, Farben wie im Teil
        cPico.Visible = (int)swComponentVisibilityState_e.swComponentVisible;
        cLid.Visible = (int)swComponentVisibilityState_e.swComponentVisible;
        cBase.RemoveMaterialProperty2((int)swInConfigurationOpts_e.swThisConfiguration, null);
        doc.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref e, ref w);
        return 0;
    }

    static void Shot(string view, string file) {
        if (view != null) doc.ShowNamedView2(view, -1);
        doc.ViewZoomtofit2();
        doc.GraphicsRedraw2();
        int e = 0, w = 0;
        string p = Path.Combine(dir, file);
        bool ok = doc.Extension.SaveAs(p, 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref e, ref w);
        Console.WriteLine((ok ? "gespeichert: " : "FEHLER (" + e + "): ") + p);
    }
}
