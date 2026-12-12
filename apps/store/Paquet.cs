// Fabrique un .msix à partir d'un dossier, avec la bibliothèque d'empaquetage fournie avec Windows (AppxPackaging.dll).
// Paquet.exe dossier sortie.msix : le manifeste est vérifié par Windows. Le Store signe le paquet lui-même.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

static class Paquet
{
    [StructLayout(LayoutKind.Sequential)] struct Settings { [MarshalAs(UnmanagedType.Bool)] public bool zip32; public IntPtr hash; }
    [ComImport, Guid("beb94909-e451-438b-b5a7-d79e767b75d8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFactory
    {
        [return: MarshalAs(UnmanagedType.Interface)] IWriter CreatePackageWriter(IStream o, ref Settings s);
        [return: MarshalAs(UnmanagedType.IUnknown)] object CreatePackageReader(IStream i);
    }
    [ComImport, Guid("9099e33b-246f-41e4-881a-008eb613f858"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWriter
    {
        void AddPayloadFile([MarshalAs(UnmanagedType.LPWStr)] string n, [MarshalAs(UnmanagedType.LPWStr)] string type, int comp, IStream s);
        void Close(IStream manifest);
    }
    [DllImport("urlmon.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void CreateUri(string u, int f, IntPtr r, out IntPtr o);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateStreamOnFileEx(string f, uint mode, uint attr, bool create, IntPtr t, out IStream s);
    static IStream Open(string f, bool w) { IStream s; SHCreateStreamOnFileEx(f, w ? 0x1001u | 0x10u : 0x20u, 0x80, w, IntPtr.Zero, out s); return s; }

    static int Main(string[] a)
    {
        string d = Path.GetFullPath(a[0]).TrimEnd('\\'), o = Path.GetFullPath(a[1]);
        IFactory f = (IFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("5842a140-ff9f-4166-8f5c-62f5b7b0c781")));
        Settings s = new Settings(); s.zip32 = true; CreateUri("http://www.w3.org/2001/04/xmlenc#sha256", 1, IntPtr.Zero, out s.hash);
        IStream os = Open(o, true); IWriter w = f.CreatePackageWriter(os, ref s);
        foreach (string p in Directory.GetFiles(d, "*", SearchOption.AllDirectories))
        {
            string n = p.Substring(d.Length + 1);
            if (n == "AppxManifest.xml") continue;
            bool png = n.EndsWith(".png");
            w.AddPayloadFile(n, png ? "image/png" : n.EndsWith(".exe") ? "application/x-msdownload" : "application/octet-stream", png ? 0 : 1, Open(p, false));
        }
        w.Close(Open(Path.Combine(d, "AppxManifest.xml"), false));
        Marshal.ReleaseComObject(w); Marshal.ReleaseComObject(os);
        f.CreatePackageReader(Open(o, false)); // relecture : échoue si le paquet est abîmé
        Console.WriteLine("ok " + new FileInfo(o).Length);
        return 0;
    }
}
