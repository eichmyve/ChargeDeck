// Bild eines SolidWorks-Teils: SwShot.exe <Teil.SLDPRT> <Bild.jpg> [Drehung um die Bildschirm-x-Achse in Grad]
using System;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

class SwShot {
    static int Main(string[] a) {
        SldWorks sw;
        try { sw = (SldWorks)Marshal.GetActiveObject("SldWorks.Application"); }
        catch (COMException) { sw = (SldWorks)Activator.CreateInstance(Type.GetTypeFromProgID("SldWorks.Application")); }
        sw.Visible = true;
        int e = 0, w = 0;
        var doc = (ModelDoc2)sw.OpenDoc6(a[0], (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref e, ref w);
        if (doc == null) { Console.WriteLine("FEHLER: nicht geoeffnet " + e); return 1; }
        sw.ActivateDoc3(doc.GetTitle(), false, 0, ref e);
        doc.ShowNamedView2("", (int)swStandardViews_e.swIsometricView);
        if (a.Length > 2) ((ModelView)doc.ActiveView).RotateAboutCenter(double.Parse(a[2]) * Math.PI / 180, 0);
        doc.ViewZoomtofit2();
        doc.GraphicsRedraw2();
        bool ok = doc.Extension.SaveAs(a[1], 0, (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref e, ref w);
        Console.WriteLine((ok ? "gespeichert: " : "FEHLER: ") + a[1]);
        return 0;
    }
}
