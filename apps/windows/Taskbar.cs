// Pendant un partage d'écran, le moteur d'affichage ouvre une petite barre « partage votre écran » dans sa propre fenêtre :
// elle reste à l'écran, mais sans ajouter une deuxième appli dans la barre des tâches.
using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Burger
{
    static class Taskbar
    {
        delegate void WinEvent(IntPtr hook, int ev, IntPtr w, int obj, int child, int thread, int time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(int min, int max, IntPtr mod, WinEvent f, int pid, int thread, int flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr w, int what);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w, int what);
        static IntPtr hook; static WinEvent keep;

        public static void Watch(Form f, uint pid)
        {
            if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            keep = delegate(IntPtr h, int ev, IntPtr w, int obj, int child, int thread, int time)
            {
                if (obj != 0 || w == IntPtr.Zero || GetAncestor(w, 2) != w || GetWindow(w, 4) != IntPtr.Zero) return; // seulement une fenêtre à part entière
                Remove(w);
            };
            hook = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, keep, (int)pid, 0, 0); // 0x8002 : une fenêtre s'affiche
        }
        static async void Remove(IntPtr w)
        {
            foreach (int ms in new int[] { 0, 150, 600, 2000 }) { if (ms > 0) await Task.Delay(ms); Badge.NoTab(w); }
            Program.TestLog("hors barre des tâches : " + w);
        }
    }
}
