// Version du Microsoft Store : Windows installe, met à jour et désinstalle l'appli. Elle ne copie donc rien ailleurs.
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Burger
{
    static class Store
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFamilyName(ref int n, StringBuilder b);

        /// <summary>true si l'appli tourne depuis son paquet du Store.</summary>
        public static readonly bool On = File.Exists(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "AppxManifest.xml"));

        /// <summary>Dossier de données du paquet, effacé par Windows à la désinstallation.</summary>
        public static string Dir()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            int n = 256; StringBuilder b = new StringBuilder(n);
            if (GetCurrentPackageFamilyName(ref n, b) == 0)
            {
                string d = Path.Combine(local, "Packages", b.ToString(), "LocalState");
                if (Directory.Exists(d)) return d;
            }
            return Path.Combine(local, "Burger");
        }

        // lancement avec Windows : réglage du paquet (visible aussi dans Paramètres → Applications → Démarrage)
        const string Task = "BurgerStart";
        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> o)
        {
            for (int n = 0; o.Status == Windows.Foundation.AsyncStatus.Started; n++)
            {
                if (n > 300) throw new TimeoutException();
                Thread.Sleep(10);
            }
            return o.GetResults();
        }
        static bool Enabled(Windows.ApplicationModel.StartupTaskState s) { return s == Windows.ApplicationModel.StartupTaskState.Enabled || (int)s == 4; } // 4 : activé par l'administrateur

        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Auto(int set)
        {
            Windows.ApplicationModel.StartupTask t = Wait(Windows.ApplicationModel.StartupTask.GetAsync(Task));
            if (set == 1) return Enabled(Wait(t.RequestEnableAsync()));
            if (set == 0) { t.Disable(); return false; }
            return Enabled(t.State);
        }
        static bool Safe(int set) { try { return System.Threading.Tasks.Task.Run(() => Auto(set)).Result; } catch { return false; } }
        public static bool IsAuto() { return Safe(-1); }
        public static void SetAuto(bool on) { Safe(on ? 1 : 0); }

        /// <summary>true si c'est Windows qui vient de lancer l'appli au démarrage : on reste alors à côté de l'horloge.</summary>
        public static bool AtStartup() { try { return Kind(); } catch { return false; } }
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool Kind()
        {
            Windows.ApplicationModel.Activation.IActivatedEventArgs a = Windows.ApplicationModel.AppInstance.GetActivatedEventArgs();
            return a != null && a.Kind == Windows.ApplicationModel.Activation.ActivationKind.StartupTask;
        }
    }
}
