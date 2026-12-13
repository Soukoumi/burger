// Partage d'écran choisi dans la fenêtre de Burger : liste des écrans et des fenêtres ouvertes, puis envoi à l'interface
// de l'image (Windows.Graphics.Capture, réduite à 1080p par la carte graphique) et du son. Rien ne démarre sans un clic
// sur « Partager » et rien n'est enregistré : les images passent seulement par une mémoire partagée avec la page.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

namespace Burger
{
    // ---------- ce qu'on peut partager
    static class Sources
    {
        delegate bool EnumProc(IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr w);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, int c);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr w, int i);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder b, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder b, int n);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr w, IntPtr dc, int flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w, int a, out int v, int n);

        public static List<object> List(bool thumbs)
        {
            List<object> res = new List<object>();
            Screen[] all = Screen.AllScreens;
            for (int i = 0; i < all.Length; i++)
                res.Add(new Dictionary<string, object> { { "id", "s" + i }, { "n", all.Length > 1 ? "Écran " + (i + 1) : "Tout l'écran" }, { "th", thumbs ? OfScreen(all[i]) : "" } });
            int me = Process.GetCurrentProcess().Id;
            EnumWindows(delegate(IntPtr w, IntPtr l)
            {
                int ex = GetWindowLong(w, -20), cloak, pid; RECT r;
                if (!IsWindowVisible(w) || IsIconic(w) || (ex & 0x80) != 0) return true;
                if (GetWindow(w, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true; // fenêtre secondaire d'une autre
                if (DwmGetWindowAttribute(w, 14, out cloak, 4) == 0 && cloak != 0) return true; // cachée par Windows
                GetWindowThreadProcessId(w, out pid); if (pid == me) return true;
                if (!GetWindowRect(w, out r) || r.R - r.L < 80 || r.B - r.T < 60) return true;
                StringBuilder b = new StringBuilder(200), c = new StringBuilder(100);
                if (GetWindowText(w, b, 200) == 0) return true;
                GetClassName(w, c, 100); if (c.ToString() == "Progman" || c.ToString() == "WorkerW") return true;
                res.Add(new Dictionary<string, object> { { "id", "w" + w.ToInt64() }, { "n", b.ToString() }, { "ic", Games.IconOf(pid, w) }, { "th", thumbs && !IsHungAppWindow(w) ? OfWindow(w, r) : "" } });
                return true;
            }, IntPtr.Zero);
            return res;
        }
        // programme à qui appartient la fenêtre (une appli du Microsoft Store est rangée dans un cadre de Windows)
        public static int Pid(IntPtr w)
        {
            int pid; GetWindowThreadProcessId(w, out pid);
            int frame = pid;
            EnumChildWindows(w, delegate(IntPtr k, IntPtr l)
            {
                StringBuilder c = new StringBuilder(100); GetClassName(k, c, 100);
                if (c.ToString() != "Windows.UI.Core.CoreWindow") return true;
                int p; GetWindowThreadProcessId(k, out p); if (p != frame) pid = p; return true;
            }, IntPtr.Zero);
            return pid;
        }
        static string Jpeg(Bitmap b)
        {
            double k = Math.Min(1, Math.Min(400.0 / b.Width, 225.0 / b.Height));
            using (Bitmap t = new Bitmap(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)), PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(t))
            using (System.IO.MemoryStream m = new System.IO.MemoryStream())
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.DrawImage(b, 0, 0, t.Width, t.Height);
                t.Save(m, ImageFormat.Jpeg);
                return Convert.ToBase64String(m.ToArray());
            }
        }
        static string OfScreen(Screen s)
        {
            try
            {
                using (Bitmap b = new Bitmap(s.Bounds.Width, s.Bounds.Height, PixelFormat.Format32bppRgb))
                using (Graphics g = Graphics.FromImage(b)) { g.CopyFromScreen(s.Bounds.Location, Point.Empty, s.Bounds.Size); return Jpeg(b); }
            }
            catch { return ""; }
        }
        static string OfWindow(IntPtr w, RECT r)
        {
            try
            {
                using (Bitmap b = new Bitmap(r.R - r.L, r.B - r.T, PixelFormat.Format32bppRgb))
                using (Graphics g = Graphics.FromImage(b))
                {
                    IntPtr dc = g.GetHdc(); bool ok; try { ok = PrintWindow(w, dc, 2); } finally { g.ReleaseHdc(dc); }
                    return ok ? Jpeg(b) : "";
                }
            }
            catch { return ""; }
        }
    }

    // ---------- un partage en cours
    class Capture
    {
        public const int W = 1920, H = 1080, Slots = 4, Slot = W * H * 3 / 2, Sound = 48000 * 8, Total = Slot * Slots + Sound; // son : 1 s, 2 voies, 32 bits
        public static bool Possible()
        {
            try { return Environment.Is64BitProcess && Supported(); } catch { return false; } // Windows trop ancien
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static bool Supported() { return GraphicsCaptureSession.IsSupported(); }

        [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IItemInterop { IntPtr CreateForWindow(IntPtr w, ref Guid iid); IntPtr CreateForMonitor(IntPtr m, ref Guid iid); }
        [ComImport, Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDxgiAccess { IntPtr GetInterface(ref Guid iid); }
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, int flags, IntPtr levels, int n, int sdk, out IntPtr dev, IntPtr level, out IntPtr ctx);
        [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi, out IntPtr dev);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, int f);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
        [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void Copy(IntPtr to, IntPtr from, IntPtr n);

        // fonctions de Direct3D appelées par leur place dans l'objet
        delegate int F_Out(IntPtr o, IntPtr a, out IntPtr r);
        delegate int F_Tex(IntPtr o, uint[] desc, IntPtr init, out IntPtr r);
        delegate int F_Enum(IntPtr o, uint[] desc, out IntPtr r);
        delegate int F_Proc(IntPtr o, IntPtr en, uint rate, out IntPtr r);
        delegate int F_View(IntPtr o, IntPtr res, IntPtr en, uint[] desc, out IntPtr r);
        delegate int F_Map(IntPtr o, IntPtr res, uint sub, int type, uint flags, out MAPPED m);
        delegate void F_Unmap(IntPtr o, IntPtr res, uint sub);
        delegate void F_CopyRes(IntPtr o, IntPtr to, IntPtr from);
        delegate void F_OutCs(IntPtr o, IntPtr vp, ref uint cs);
        delegate void F_InCs(IntPtr o, IntPtr vp, uint i, ref uint cs);
        delegate void F_Auto(IntPtr o, IntPtr vp, uint i, int on);
        delegate void F_Rect(IntPtr o, IntPtr vp, uint i, int on, int[] r);
        delegate int F_Blt(IntPtr o, IntPtr vp, IntPtr view, uint frame, uint n, ref STREAM s);
        delegate int F_Prot(IntPtr o, int on);
        [StructLayout(LayoutKind.Sequential)] struct MAPPED { public IntPtr P; public int Row, Depth; }
        [StructLayout(LayoutKind.Sequential)] struct STREAM { public int Enable; public uint Out, In, Past, Future; public IntPtr PPast, Surface, PFuture, PPastR, SurfaceR, PFutureR; }
        static T Fn<T>(IntPtr o, int i) { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)); }
        static void Ok(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        static IntPtr Qi(IntPtr o, string iid) { Guid g = new Guid(iid); IntPtr r; Ok(Marshal.QueryInterface(o, ref g, out r)); return r; }
        static void Free(ref IntPtr p) { if (p != IntPtr.Zero) Marshal.Release(p); p = IntPtr.Zero; }

        readonly IntPtr mem; readonly Action<string> post; readonly IntPtr win;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly bool[] busy = new bool[Slots];
        volatile bool stop; Thread video; LoopSound sound;
        GraphicsCaptureItem item; Direct3D11CaptureFramePool pool; GraphicsCaptureSession session; IDirect3DDevice rt;
        IntPtr dev, ctx, vdev, vctx, en, vp, nv, nvView, st;
        int inW, inH, outW, outH;

        // mem : mémoire partagée avec la page ; post : petit message JSON pour la page
        public Capture(string id, bool withSound, IntPtr mem, Action<string> post, int voix)
        {
            this.mem = mem; this.post = post;
            try
            {
                Ok(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x820, IntPtr.Zero, 0, 7, out dev, IntPtr.Zero, out ctx));
                IntPtr mt = Qi(dev, "9B7E4E00-342C-4106-A19F-4F2704F689F0"); Fn<F_Prot>(mt, 5)(mt, 1); Free(ref mt);
                vdev = Qi(dev, "10EC4D5B-975A-4689-B9E4-D0AAC30FE333"); vctx = Qi(ctx, "61F21C45-3C0E-4A74-9CEA-67100D9AD5E4");
                IntPtr dx = Qi(dev, "54EC77FA-1377-44E6-8C32-88FD5F44C84C"), p; Fn<F_Prot>(dx, 10)(dx, 7); // passe avant le jeu sur la carte graphique
                 Ok(CreateDirect3D11DeviceFromDXGIDevice(dx, out p)); Free(ref dx);
                rt = (IDirect3DDevice)Marshal.GetObjectForIUnknown(p); Free(ref p);
                IItemInterop f = (IItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
                Guid iid = new Guid("79C3F95B-31F7-4EC2-A464-632EF5D30760");
                if (id[0] == 'w') { win = new IntPtr(long.Parse(id.Substring(1))); p = f.CreateForWindow(win, ref iid); }
                else { Rectangle r = Screen.AllScreens[int.Parse(id.Substring(1))].Bounds; p = f.CreateForMonitor(MonitorFromPoint(new Point(r.Left + r.Width / 2, r.Top + r.Height / 2), 2), ref iid); }
                item = (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(p); Free(ref p);
                SizeInt32 z = item.Size; inW = Math.Max(1, z.Width); inH = Math.Max(1, z.Height);
                pool = Direct3D11CaptureFramePool.CreateFreeThreaded(rt, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, z);
                pool.FrameArrived += delegate { wake.Set(); };
                session = pool.CreateCaptureSession(item);
                Build();
                try { Vite(session); } catch { } // Windows plus ancien : il reste au rythme normal
                try { SansCadre(session); } catch { } // Windows 10 : le cadre jaune reste, on n'y peut rien
                session.StartCapture();
            }
            catch { Clean(); throw; }
            video = new Thread(Run); video.IsBackground = true; video.Priority = ThreadPriority.Highest; video.Start();
            // écran entier : tout le son du PC sauf celui de Burger (les amis s'entendraient en double) ; fenêtre : seulement le sien
            if (withSound) try { sound = /* voix : le moteur web, c'est lui qui joue la voix des autres ; exclure Burger.exe ne suffit pas */ new LoopSound(win == IntPtr.Zero ? voix : Sources.Pid(win), win != IntPtr.Zero, IntPtr.Add(mem, Slot * Slots), Sound, post); } catch (Exception e) { Program.TestLog("son du partage : " + e.Message); }
        }
        public bool HasSound { get { return sound != null; } }
        // sans ça, un écran 144 Hz ne donne que 48 images par seconde
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void Vite(GraphicsCaptureSession s) { s.MinUpdateInterval = TimeSpan.FromMilliseconds(4); }
        // Windows 11 : pas de cadre jaune autour de ce qu'on partage
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void SansCadre(GraphicsCaptureSession s)
        {
            s.IsBorderRequired = false;
            // l'accord de Windows peut prendre du temps : demandé à côté, puis on redit « sans cadre » une fois qu'il est donné
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var q = GraphicsCaptureAccess.RequestAccessAsync(GraphicsCaptureAccessKind.Borderless); int i = 0; for (; i < 600 && (int)q.Status == 0; i++) Thread.Sleep(100);
                    Program.TestLog("accord sans cadre : " + q.Status + ((int)q.Status == 1 ? " " + q.GetResults() : "") + " après " + i * 100 + " ms");
                    s.IsBorderRequired = false; Program.TestLog("cadre jaune : " + s.IsBorderRequired);
                }
                catch (Exception e) { Program.TestLog("accord sans cadre : " + e.Message); }
            });
        }
        public void Done(int slot) { if (slot >= 0 && slot < Slots) busy[slot] = false; }
        /// <summary>Renvoie true quand plus rien n'écrit dans la mémoire partagée : elle peut être rendue.</summary>
        public bool Stop()
        {
            stop = true; wake.Set(); if (sound != null) sound.Stop();
            return (video == null || video.Join(3000)) & (sound == null || sound.Wait(3000));
        }

        // réduit et convertit l'image sur la carte graphique (refait quand la fenêtre change de taille)
        void Build()
        {
            Free(ref nvView); Free(ref nv); Free(ref st); Free(ref vp); Free(ref en);
            double k = Math.Min(1, Math.Min((double)W / inW, (double)H / inH));
            outW = Math.Max(2, (int)(inW * k) & ~1); outH = Math.Max(2, (int)(inH * k) & ~1);
            Ok(Fn<F_Enum>(vdev, 10)(vdev, new uint[] { 0, 60, 1, (uint)inW, (uint)inH, 60, 1, (uint)outW, (uint)outH, 0 }, out en));
            Ok(Fn<F_Proc>(vdev, 4)(vdev, en, 0, out vp));
            // largeur, hauteur, niveaux, tableau, format NV12, échantillons 1/0, usage, liaisons, accès, divers
            Ok(Fn<F_Tex>(dev, 5)(dev, new uint[] { (uint)outW, (uint)outH, 1, 1, 103, 1, 0, 0, 0x20, 0, 0 }, IntPtr.Zero, out nv));
            Ok(Fn<F_Tex>(dev, 5)(dev, new uint[] { (uint)outW, (uint)outH, 1, 1, 103, 1, 0, 3, 0, 0x20000, 0 }, IntPtr.Zero, out st));
            Ok(Fn<F_View>(vdev, 9)(vdev, nv, en, new uint[] { 1, 0, 0, 0 }, out nvView));
            uint o = 20, i = 0; Fn<F_OutCs>(vctx, 15)(vctx, vp, ref o); Fn<F_InCs>(vctx, 28)(vctx, vp, 0, ref i); // BT.709, niveaux vidéo
            Fn<F_Auto>(vctx, 37)(vctx, vp, 0, 0);
        }
        void Run()
        {
            timeBeginPeriod(1); Stopwatch sw = Stopwatch.StartNew(); double next = 0; int bad = 0;
            try
            {
                while (!stop)
                {
                    bool got = wake.WaitOne(500); if (stop) break;
                    if (win != IntPtr.Zero && !IsWindow(win)) break; // fenêtre fermée
                    if (!got) continue;
                    double left = next - sw.Elapsed.TotalMilliseconds; if (left > 4) Thread.Sleep((int)left); // 60 images par seconde au plus
                    int s = -1; for (int n = 0; n < 200 && !stop; n++) { s = Array.IndexOf(busy, false); if (s >= 0) break; Thread.Sleep(5); } // la page n'a pas fini de lire
                    if (s < 0) { wake.Set(); continue; }
                    Direct3D11CaptureFrame f = null;
                    for (; ; ) { Direct3D11CaptureFrame g = pool.TryGetNextFrame(); if (g == null) break; if (f != null) f.Dispose(); f = g; }
                    if (f == null) continue;
                    next = Math.Max(next + 16.4, sw.Elapsed.TotalMilliseconds - 12);
                    using (f)
                    {
                        SizeInt32 z = f.ContentSize;
                        try
                        {
                        if (z.Width != inW || z.Height != inH)
                        {
                            if (z.Width < 2 || z.Height < 2) continue;
                            inW = z.Width; inH = z.Height; pool.Recreate(rt, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, z); Build(); continue;
                        }
                        Draw(f, s); bad = 0;
                        }
                        catch (Exception e) // une image ratée (jeu qui change de taille ou passe en plein écran) : on prend la suivante
                        {
                            Program.TestLog("image " + e.Message); if (++bad > 120) throw;
                            inW = 0; Thread.Sleep(15); continue;
                        }
                    }
                    busy[s] = true;
                    post("{\"cap\":\"v\",\"s\":" + s + ",\"w\":" + outW + ",\"h\":" + outH + "}");
                }
            }
            catch (Exception e) { Program.TestLog("partage : " + e.Message); }
            timeEndPeriod(1); bool asked = stop; stop = true;
            if (sound != null) sound.Stop();
            Clean();
            if (!asked) post("{\"cap\":\"end\"}");
        }
        void Draw(Direct3D11CaptureFrame f, int slot)
        {
            Guid iid = new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C"); IDirect3DSurface sf = f.Surface; Direct3DSurfaceDescription sd = sf.Description;
            IntPtr tex = ((IDxgiAccess)(object)sf).GetInterface(ref iid), view = IntPtr.Zero;
            try
            {
                Ok(Fn<F_View>(vdev, 8)(vdev, tex, en, new uint[] { 0, 1, 0, 0 }, out view));
                Fn<F_Rect>(vctx, 30)(vctx, vp, 0, 1, new int[] { 0, 0, Math.Min(inW, sd.Width), Math.Min(inH, sd.Height) }); // l'image peut encore être à l'ancienne taille
                STREAM s = new STREAM(); s.Enable = 1; s.Surface = view;
                Ok(Fn<F_Blt>(vctx, 53)(vctx, vp, nvView, 0, 1, ref s));
                Fn<F_CopyRes>(ctx, 47)(ctx, st, nv);
                MAPPED m; Ok(Fn<F_Map>(ctx, 14)(ctx, st, 0, 1, 0, out m));
                IntPtr to = IntPtr.Add(mem, slot * Slot);
                for (int y = 0; y < outH * 3 / 2; y++) Copy(IntPtr.Add(to, y * outW), IntPtr.Add(m.P, y * m.Row), (IntPtr)outW);
                Fn<F_Unmap>(ctx, 15)(ctx, st, 0);
            }
            finally { Free(ref view); Free(ref tex); sf.Dispose(); }
        }
        void Clean()
        {
            try { if (session != null) session.Dispose(); } catch { }
            try { if (pool != null) pool.Dispose(); } catch { }
            session = null; pool = null; item = null; rt = null;
            Free(ref nvView); Free(ref nv); Free(ref st); Free(ref vp); Free(ref en); Free(ref vctx); Free(ref vdev); Free(ref ctx); Free(ref dev);
        }
    }

    // ---------- son d'un programme, ou de tout le PC sauf un programme (Windows 10 2004 et après)
    class LoopSound
    {
        [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOperation { void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IHandler { void ActivateCompleted(IOperation op); }
        [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAgileObject { }
        [ComVisible(true)]
        public class Handler : IHandler, IAgileObject { public readonly ManualResetEvent Ready = new ManualResetEvent(false); void IHandler.ActivateCompleted(IOperation op) { Ready.Set(); } }
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioClient
        {
            void Initialize(int mode, int flags, long dur, long per, [MarshalAs(UnmanagedType.LPArray)] byte[] fmt, IntPtr session);
            int GetBufferSize(); long GetStreamLatency(); int GetCurrentPadding();
            [PreserveSig] int IsFormatSupported(int mode, IntPtr f, out IntPtr c);
            IntPtr GetMixFormat(); void GetDevicePeriod(out long a, out long b);
            void Start(); void Stop(); void Reset(); void SetEventHandle(IntPtr h);
            [return: MarshalAs(UnmanagedType.IUnknown)] object GetService(ref Guid iid);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out int frames, out int flags, out long pos, out long qpc);
            [PreserveSig] int ReleaseBuffer(int frames);
            [PreserveSig] int GetNextPacketSize(out int frames);
        }
        [StructLayout(LayoutKind.Sequential)] struct PARAMS { public int Type, Pid, Mode; }
        [StructLayout(LayoutKind.Sequential)] struct PROP { public short Vt, A, B, C; public int Size; public IntPtr Data; }
        [DllImport("mmdevapi.dll", ExactSpelling = true)] static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string dev, ref Guid iid, ref PROP p, IHandler h, out IOperation op);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] static extern void Copy(IntPtr to, IntPtr from, IntPtr n);
        [DllImport("kernel32.dll", EntryPoint = "RtlZeroMemory")] static extern void Zero(IntPtr to, IntPtr n);

        volatile bool stop; readonly IntPtr mem; readonly int size; readonly Action<string> post; readonly int pid; readonly bool only;
        public LoopSound(int pid, bool only, IntPtr mem, int size, Action<string> post)
        {
            if (Environment.OSVersion.Version.Build < 19041) throw new Exception("Windows trop ancien");
            this.pid = pid; this.only = only; this.mem = mem; this.size = size; this.post = post;
            t = new Thread(Run); t.IsBackground = true; t.SetApartmentState(ApartmentState.MTA); t.Start();
        }
        readonly Thread t;
        public void Stop() { stop = true; }
        public bool Wait(int ms) { return t.Join(ms); }
        void Run()
        {
            IntPtr pp = Marshal.AllocHGlobal(12); IAudioClient ac = null;
            try
            {
                PARAMS a = new PARAMS(); a.Type = 1; a.Pid = pid; a.Mode = only ? 0 : 1; Marshal.StructureToPtr(a, pp, false);
                PROP v = new PROP(); v.Vt = 65; v.Size = 12; v.Data = pp;
                Guid iid = new Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"); Handler h = new Handler(); IOperation op;
                int hr = ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, ref v, h, out op); if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                if (!h.Ready.WaitOne(2500)) throw new Exception("pas de réponse");
                object o; op.GetActivateResult(out hr, out o); if (hr < 0) Marshal.ThrowExceptionForHR(hr);
                ac = (IAudioClient)o;
                // 48 000 Hz, 2 voies, 32 bits à virgule
                byte[] f = new byte[18];
                BitConverter.GetBytes((short)3).CopyTo(f, 0); BitConverter.GetBytes((short)2).CopyTo(f, 2); BitConverter.GetBytes(48000).CopyTo(f, 4);
                BitConverter.GetBytes(384000).CopyTo(f, 8); BitConverter.GetBytes((short)8).CopyTo(f, 12); BitConverter.GetBytes((short)32).CopyTo(f, 14);
                ac.Initialize(0, 0x20000, 2000000, 0, f, IntPtr.Zero);
                Guid ic = new Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"); ICaptureClient cc = (ICaptureClient)ac.GetService(ref ic);
                ac.Start(); int at = 0;
                while (!stop)
                {
                    Thread.Sleep(10); int from = at, sum = 0, n;
                    while (cc.GetNextPacketSize(out n) >= 0 && n > 0)
                    {
                        IntPtr d; int fl; long x, y; if (cc.GetBuffer(out d, out n, out fl, out x, out y) < 0 || n == 0) break;
                        int b = n * 8;
                        if (at + b > size) { Send(from, sum); from = at = 0; sum = 0; } // toujours d'un seul tenant
                        if ((fl & 2) != 0) Zero(IntPtr.Add(mem, at), (IntPtr)b); else Copy(IntPtr.Add(mem, at), d, (IntPtr)b);
                        at += b; sum += n; cc.ReleaseBuffer(n);
                    }
                    Send(from, sum);
                }
                ac.Stop();
            }
            catch (Exception e) { Program.TestLog("son du partage : " + e.Message); }
            finally { if (ac != null) Marshal.ReleaseComObject(ac); Marshal.FreeHGlobal(pp); }
        }
        void Send(int from, int n) { if (n > 0 && !stop) post("{\"cap\":\"a\",\"o\":" + from + ",\"n\":" + n + "}"); }
    }
}
