// Pastille rouge avec le nombre de messages non lus (1 à 9, puis +9) : barre des tâches et icône à côté de l'horloge.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Burger
{
    static class Badge
    {
        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList3
        {
            void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h); void SetActiveAlt(IntPtr h);
            void MarkFullscreenWindow(IntPtr h, bool f);
            void SetProgressValue(IntPtr h, ulong a, ulong b); void SetProgressState(IntPtr h, int s);
            void RegisterTab(IntPtr a, IntPtr b); void UnregisterTab(IntPtr a); void SetTabOrder(IntPtr a, IntPtr b); void SetTabActive(IntPtr a, IntPtr b, uint c);
            void ThumbBarAddButtons(IntPtr h, uint c, IntPtr p); void ThumbBarUpdateButtons(IntPtr h, uint c, IntPtr p); void ThumbBarSetImageList(IntPtr h, IntPtr i);
            void SetOverlayIcon(IntPtr h, IntPtr icon, [MarshalAs(UnmanagedType.LPWStr)] string text);
        }
        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")] class TaskbarList { }
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);
        public static readonly int ButtonCreated = RegisterWindowMessage("TaskbarButtonCreated");
        static ITaskbarList3 bar;

        public static void NoTab(IntPtr w)
        {
            try { if (bar == null) { bar = (ITaskbarList3)new TaskbarList(); bar.HrInit(); } bar.DeleteTab(w); } catch { }
        }

        public static string Text(int n) { return n > 9 ? "+9" : n.ToString(); }

        static void Draw(Graphics g, RectangleF r, int n)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (Brush b = new SolidBrush(Color.FromArgb(237, 50, 66))) g.FillEllipse(b, r);
            string s = Text(n);
            using (GraphicsPath p = new GraphicsPath()) using (FontFamily f = new FontFamily("Segoe UI"))
            {
                p.AddString(s, f, (int)FontStyle.Bold, r.Height * (s.Length > 1 ? .68f : .86f), PointF.Empty, StringFormat.GenericTypographic);
                RectangleF b = p.GetBounds();
                using (Matrix m = new Matrix()) { m.Translate(r.X + (r.Width - b.Width) / 2 - b.X, r.Y + (r.Height - b.Height) / 2 - b.Y); p.Transform(m); }
                g.FillPath(Brushes.White, p);
            }
        }
        // icône de l'appli avec la pastille (près de l'horloge), ou pastille seule si app = null
        public static Icon Make(int n, Icon app)
        {
            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    if (app != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; using (Bitmap a = app.ToBitmap()) g.DrawImage(a, 0, 0, 32, 32); Draw(g, new RectangleF(10, 10, 22, 22), n); }
                    else Draw(g, new RectangleF(.5f, .5f, 31, 31), n);
                }
                return Icon.FromHandle(b.GetHicon());
            }
        }
        public static void Free(Icon i) { if (i != null) { IntPtr h = i.Handle; i.Dispose(); DestroyIcon(h); } }

        public static bool Overlay(IntPtr win, int n)
        {
            Icon i = null;
            try
            {
                if (bar == null) { bar = (ITaskbarList3)new TaskbarList(); bar.HrInit(); }
                if (n > 0) i = Make(n, null);
                bar.SetOverlayIcon(win, i == null ? IntPtr.Zero : i.Handle, n > 0 ? Text(n) + " messages non lus" : "");
                return true;
            }
            catch { return false; }
            finally { Free(i); }
        }

        // notification Windows sans son (NIIF_NOSOUND) : la classe NotifyIcon ne le propose pas
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NotifyData
        {
            public int cbSize; public IntPtr hWnd; public int uID, uFlags, uCallbackMessage; public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public int dwState, dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public int uTimeout;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int msg, ref NotifyData d);
        public static bool ClearBalloon(NotifyIcon t) { return Balloon(t, "", ""); } // texte vide : Windows retire la notification
        public static bool SilentBalloon(NotifyIcon t, string title, string text) { return Balloon(t, title, text.Length == 0 ? " " : text); }
        static bool Balloon(NotifyIcon t, string title, string text)
        {
            try
            {
                const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
                NotifyData d = new NotifyData();
                d.cbSize = Marshal.SizeOf(typeof(NotifyData));
                d.hWnd = ((NativeWindow)typeof(NotifyIcon).GetField("window", F).GetValue(t)).Handle;
                d.uID = (int)typeof(NotifyIcon).GetField("id", F).GetValue(t);
                d.uFlags = 0x10; d.dwInfoFlags = 0x10; d.uTimeout = 8000; d.szTip = "";
                d.szInfo = text; d.szInfoTitle = title.Length > 60 ? title.Substring(0, 60) : title;
                return Shell_NotifyIcon(1, ref d);
            }
            catch { return false; }
        }
    }
}
