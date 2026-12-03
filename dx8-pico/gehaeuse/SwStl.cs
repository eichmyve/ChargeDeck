// Teile als STL speichern: SwStl.exe <Teil.SLDPRT> <Ziel.stl> [...]
using System;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
class SwStl {
    static int Main(string[] a) {
        SldWorks sw;
        try { sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
        catch (COMException) { sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application")); }
        // STL: binaer, Millimeter, feine Aufloesung
        sw.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swSTLBinaryFormat, true);
        sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swExportStlUnits, (int)swLengthUnit_e.swMM);
        sw.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swSTLQuality, (int)swSTLQuality_e.swSTLQuality_Fine);
        int rc = 0;
        for (int i = 0; i + 1 < a.Length; i += 2) {
            int e = 0, w = 0;
            var doc = (ModelDoc2)sw.OpenDoc6(a[i], (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
            if (doc == null) { Console.WriteLine("FEHLER: nicht geoeffnet " + a[i]); rc = 1; continue; }
            sw.ActivateDoc3(doc.GetTitle(), false, 0, ref e);
            bool ok = doc.Extension.SaveAs(a[i + 1], 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref e, ref w);
            Console.WriteLine((ok ? "gespeichert: " : "FEHLER " + e + ": ") + a[i + 1]);
            if (!ok) rc = 1;
        }
        return rc;
    }
}
