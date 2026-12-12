// « Joue à… » : cherche un jeu ouvert. Seuls les jeux connus de l'interface, ou rangés dans un dossier de jeux
// (Steam, Epic Games, Xbox), sont donnés ; les autres programmes du PC ne sont jamais transmis.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Burger
{
    static class Games
    {
        delegate bool EnumProc(IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr w, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder b, int n);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder b, ref int n);

        static string PathOf(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid); // droit minimal : lire seulement le nom du programme
            if (h == IntPtr.Zero) return "";
            try { StringBuilder b = new StringBuilder(1024); int n = b.Capacity; return QueryFullProcessImageName(h, 0, b, ref n) ? b.ToString() : ""; }
            finally { CloseHandle(h); }
        }
        // C:\…\steamapps\common\Nom du jeu\jeu.exe -> « Nom du jeu »
        static string Folder(string path)
        {
            foreach (string k in new string[] { "\\steamapps\\common\\", "\\Epic Games\\", "\\XboxGames\\", "\\HoYoPlay\\games\\", "\\Ubisoft Game Launcher\\games\\", "\\GOG Galaxy\\Games\\", "\\GOG Games\\", "\\EA Games\\" })
            {
                int i = path.IndexOf(k, StringComparison.OrdinalIgnoreCase);
                if (i < 0) continue;
                string r = path.Substring(i + k.Length);
                int j = r.IndexOf('\\');
                if (j <= 0) return "";
                r = r.Substring(0, j);
                return k.StartsWith("\\HoYo") && r.EndsWith(" Game") ? r.Substring(0, r.Length - 5) : r; // « Petit Planet Game »
            }
            return Engine(path);
        }
        // jeu rangé ailleurs : reconnu aux fichiers de son moteur (Unity, Unreal) posés à côté de lui
        static readonly Dictionary<string, string> engines = new Dictionary<string, string>();
        static string Engine(string path)
        {
            string r;
            lock (engines) if (engines.TryGetValue(path, out r)) return r;
            r = "";
            try
            {
                string dir = System.IO.Path.GetDirectoryName(path), exe = System.IO.Path.GetFileNameWithoutExtension(path), info = System.IO.Path.Combine(dir, exe + "_Data", "app.info");
                int b = path.IndexOf("\\Binaries\\Win64\\", StringComparison.OrdinalIgnoreCase);
                if (System.IO.File.Exists(System.IO.Path.Combine(dir, "UnityPlayer.dll")) && System.IO.File.Exists(info))
                {
                    string[] l = System.IO.File.ReadAllLines(info); // studio, puis nom du jeu
                    r = l.Length > 1 && l[1].Trim() != "" ? l[1].Trim() : exe;
                }
                else if (b > 0 && exe.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase))
                    r = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(path.Substring(0, b)));
            }
            catch { }
            lock (engines) engines[path] = r;
            return r;
        }
        // image du jeu : l'icône de son programme (ou de sa fenêtre pour Minecraft Java), en PNG ; gardée pour ne pas la relire
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int PrivateExtractIcons(string file, int index, int w, int h, IntPtr[] icons, int[] ids, int n, int flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr w, int msg, IntPtr a, IntPtr b, int flags, int ms, out IntPtr res);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr w, int i);
        static readonly Dictionary<string, string> icons = new Dictionary<string, string>();
        static string Icon(string path, IntPtr w, bool fromWindow)
        {
            string r;
            lock (icons) if (icons.TryGetValue(path, out r)) return r;
            r = "";
            try
            {
                IntPtr[] h = new IntPtr[1];
                if (!fromWindow && PrivateExtractIcons(path, 0, 128, 128, h, new int[1], 1, 0) == 1 && h[0] != IntPtr.Zero)
                {
                    try { r = Png(h[0]); } finally { DestroyIcon(h[0]); }
                }
                if (r == "")
                {
                    IntPtr i;
                    SendMessageTimeout(w, 0x7F, (IntPtr)1, IntPtr.Zero, 2, 300, out i); // WM_GETICON, grande icône
                    if (i == IntPtr.Zero) i = GetClassLongPtr(w, -14);
                    if (i != IntPtr.Zero) r = Png(i); // cette icône appartient au jeu : on ne la détruit pas
                }
            }
            catch { }
            if (r.Length > 120000) r = "";
            if (r != "") lock (icons) icons[path] = r;
            return r;
        }
        public static string IconOf(int pid, IntPtr w) { string p = PathOf(pid); return p == "" ? "" : Icon(p, w, p.EndsWith("javaw.exe", StringComparison.OrdinalIgnoreCase)); }
        static string Png(IntPtr h)
        {
            using (System.Drawing.Icon ic = System.Drawing.Icon.FromHandle(h))
            using (System.Drawing.Bitmap b = ic.ToBitmap())
            using (System.IO.MemoryStream m = new System.IO.MemoryStream())
            {
                b.Save(m, System.Drawing.Imaging.ImageFormat.Png);
                return Convert.ToBase64String(m.ToArray());
            }
        }
        public static List<object> Running(List<string> known)
        {
            // programmes qui ont une vraie fenêtre (un jeu resté en arrière-plan sans fenêtre ne compte pas)
            Dictionary<int, string> win = new Dictionary<int, string>();
            Dictionary<int, IntPtr> win2 = new Dictionary<int, IntPtr>();
            EnumWindows(delegate(IntPtr w, IntPtr l)
            {
                if (!IsWindowVisible(w)) return true;
                StringBuilder b = new StringBuilder(200);
                if (GetWindowText(w, b, 200) == 0) return true;
                int pid; GetWindowThreadProcessId(w, out pid);
                if (!win2.ContainsKey(pid)) win2[pid] = w;
                win[pid] = win.ContainsKey(pid) ? win[pid] + "\n" + b : b.ToString();
                return true;
            }, IntPtr.Zero);
            int front; GetWindowThreadProcessId(GetForegroundWindow(), out front);
            List<object> res = new List<object>();
            foreach (KeyValuePair<int, string> kv in win)
            {
                string path = PathOf(kv.Key);
                if (path == "") try { using (Process p = Process.GetProcessById(kv.Key)) path = p.ProcessName + ".exe"; } catch { continue; } // jeu protégé contre la triche : son nom suffit
                string exe = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant(), hit = "";
                foreach (string k in known)
                {
                    int i = k.IndexOf('|'); // « programme|début du titre » pour les programmes qui servent à plusieurs choses
                    if (i < 0 ? exe == k : exe == k.Substring(0, i) && ("\n" + kv.Value).IndexOf("\n" + k.Substring(i + 1), StringComparison.OrdinalIgnoreCase) >= 0) { hit = k; break; }
                }
                string dir = hit == "" ? Folder(path) : "";
                if (hit == "" && dir == "") continue;
                double t = 0;
                try { using (Process p = Process.GetProcessById(kv.Key)) t = Math.Floor((p.StartTime.ToUniversalTime() - new DateTime(1970, 1, 1)).TotalMilliseconds); } catch { }
                Dictionary<string, object> o = new Dictionary<string, object> { { "k", hit }, { "n", dir }, { "t", t }, { "i", Icon(path, win2[kv.Key], hit.StartsWith("javaw")) } };
                if (kv.Key == front) res.Insert(0, o); else res.Add(o); // celui qu'on regarde d'abord
            }
            return res;
        }
    }
}
