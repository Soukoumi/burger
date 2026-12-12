// Mélangeur de volume de Windows : le son de Burger sort d'un processus du moteur Edge WebView2.
// On donne à ses sessions audio le nom et l'icône de Burger, pour le retrouver dans Paramètres > Son > Mélangeur de volume.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Burger
{
    static class Volume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            int EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection c);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int Item(int i, out IMMDevice d);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr g, int f, out IntPtr o);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr g, int f, out IntPtr o);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
        }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s);
        }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int s);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string n);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string n, ref Guid ctx);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string p);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string p, ref Guid ctx);
            [PreserveSig] int GetGroupingParam(out Guid g);
            [PreserveSig] int SetGroupingParam(ref Guid g, ref Guid ctx);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr p);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr p);
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string s);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string s);
            [PreserveSig] int GetProcessId(out int pid);
        }

        /// <summary>Nomme les sessions audio de ces processus ; renvoie une ligne par session (pour les tests). Ne touche à aucune autre appli.</summary>
        public static List<string> Label(ICollection<int> pids, string name, string icon)
        {
            List<string> log = new List<string>();
            IMMDeviceCollection devs; int nd;
            ((IMMDeviceEnumerator)new MMDeviceEnumerator()).EnumAudioEndpoints(0, 1, out devs);
            devs.GetCount(out nd);
            for (int d = 0; d < nd; d++)
            {
                IMMDevice dev; object o; Guid iid = typeof(IAudioSessionManager2).GUID;
                if (devs.Item(d, out dev) != 0 || dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) continue;
                IAudioSessionEnumerator en; int n;
                if (((IAudioSessionManager2)o).GetSessionEnumerator(out en) != 0) continue;
                en.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    object so; if (en.GetSession(i, out so) != 0) continue;
                    IAudioSessionControl2 s = (IAudioSessionControl2)so; int pid, st; string dn; Guid none = Guid.Empty;
                    s.GetProcessId(out pid);
                    if (!pids.Contains(pid)) continue;
                    s.GetDisplayName(out dn); s.GetState(out st);
                    if (name != null && dn != name) { s.SetDisplayName(name, ref none); s.SetIconPath(icon, ref none); }
                    log.Add("pid " + pid + " etat " + st + " nom \"" + dn + "\"");
                }
            }
            return log;
        }
    }
}
