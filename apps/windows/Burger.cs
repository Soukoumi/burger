// Burger pour Windows : vraie appli avec sa fenêtre (moteur Edge WebView2 intégré à Windows),
// une icône à côté de l'horloge et des notifications Windows pour les messages, même fenêtre fermée.
// Un seul fichier Burger.exe : au premier lancement il s'installe dans %LOCALAPPDATA%\Programs\Burger
// (raccourcis menu Démarrer et Bureau, lancement avec Windows). L'interface est embarquée dans l'exe.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Burger")]
[assembly: AssemblyProduct("Burger")]
[assembly: AssemblyCompany("Saucissonuwu")]
[assembly: AssemblyCopyright("Saucissonuwu - https://burgerchatapp.com/")]
[assembly: AssemblyDescription("Burger : messagerie")]
[assembly: AssemblyVersion("1.4.9.0")]
[assembly: AssemblyFileVersion("1.4.9.0")]

namespace Burger
{
    static class Program
    {
        public const string Vue = "1.0.0"; // version affichée ; Version est le numéro interne, qui doit monter à chaque nouvel exe
        public const string Version = "1.4.20";
        public static string Test = Environment.GetEnvironmentVariable("BURGER_TEST") ?? "";
        public static string InstallDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Burger Messagerie"); // pas « Burger\Burger.exe » : c'est aussi un jeu Steam, et d'autres applis nous prenaient pour lui
        static string OldDir { get { return Path.Combine(Path.GetDirectoryName(InstallDir), "Burger"); } }
        public static string DataDir, BinDir, UiDir;
        public static string Sfx { get { return Test != "" ? "-test" : Store.On ? "-store" : ""; } }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            DataDir = Test != "" ? Path.Combine(Test, "data") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Burger");
            if (Store.On && Test == "") DataDir = Store.Dir();
            string exe = Application.ExecutablePath;
            bool installed = Test != "" || Store.On || string.Equals(Path.GetDirectoryName(exe).TrimEnd('\\'), InstallDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            if (!Store.On && Array.IndexOf(args, "--uninstall") >= 0) { QuitRunning(); Uninstall(); return; }
            if (!installed) { Install(exe); return; }

            bool created;
            using (Mutex mx = new Mutex(true, "Burger-app-1" + Sfx, out created))
            {
                if (!created) { Signal(); return; }
                BinDir = Path.Combine(Test != "" ? Test : Store.On ? DataDir : InstallDir, "bin");
                UiDir = Path.Combine(BinDir, "ui");
                Directory.CreateDirectory(DataDir);
                Extract();
                AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
                {
                    string f = Path.Combine(BinDir, new AssemblyName(e.Name).Name + ".dll");
                    return File.Exists(f) ? Assembly.LoadFrom(f) : null;
                };
                Run(Array.IndexOf(args, "--hidden") >= 0 || Store.On && Store.AtStartup());
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Run(bool hidden) { Application.Run(new AppCtx(hidden)); }

        public static void QuitRunning()
        {
            try { using (EventWaitHandle ev = EventWaitHandle.OpenExisting("Burger-quit-1" + Sfx)) { ev.Set(); Thread.Sleep(2000); } } catch { }
        }
        public static void TestLog(string t) { if (Test != "") try { File.AppendAllText(Path.Combine(Test, "journal.txt"), DateTime.Now.ToString("HH:mm:ss.f ") + t + "\n"); } catch { } }
        static void Signal()
        {
            try { using (EventWaitHandle ev = EventWaitHandle.OpenExisting("Burger-show-1" + Sfx)) ev.Set(); } catch { }
        }

        // fichiers embarqués (moteur WebView2 + interface) copiés dans bin\ à chaque nouvelle version
        static void Extract()
        {
            string vf = Path.Combine(BinDir, "version.txt");
            if (File.Exists(vf) && File.ReadAllText(vf) == Version && File.Exists(Path.Combine(UiDir, "index.html"))) return;
            Directory.CreateDirectory(UiDir);
            Assembly a = Assembly.GetExecutingAssembly();
            foreach (string r in a.GetManifestResourceNames())
            {
                if (!r.StartsWith("bg/")) continue;
                string dst = Path.Combine(BinDir, r.Substring(3).Replace('/', '\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                using (Stream s = a.GetManifestResourceStream(r)) using (FileStream f = File.Create(dst)) s.CopyTo(f);
            }
            File.WriteAllText(Path.Combine(BinDir, "ui-version.txt"), Version); // interface embarquée
            File.WriteAllText(vf, Version);
        }

        static void Install(string exe)
        {
            try
            {
                Directory.CreateDirectory(InstallDir);
                bool moved = File.Exists(Path.Combine(OldDir, "Burger.exe"));
                if (moved) QuitRunning();
                string dst = Path.Combine(InstallDir, "Burger.exe");
                for (int i = 0; ; i++)
                {
                    try { File.Copy(exe, dst, true); break; }
                    catch (IOException)
                    {
                        if (i == 0) { QuitRunning(); continue; }
                        if (MessageBox.Show("Burger est déjà ouvert. Ferme-le (clic droit sur l'icône burger à côté de l'horloge → Quitter), puis clique sur Réessayer.",
                            "Mise à jour de Burger", MessageBoxButtons.RetryCancel, MessageBoxIcon.Information) != DialogResult.Retry) return;
                    }
                }
                try { Directory.Delete(Path.Combine(InstallDir, "bin"), true); } catch { }
                Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Burger.lnk"), dst);
                Shortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Burger.lnk"), dst);
                if (moved) Leave(dst);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Burger"))
                {
                    k.SetValue("DisplayName", "Burger");
                    k.SetValue("DisplayVersion", Vue);
                    k.SetValue("Publisher", "Saucissonuwu");
                    k.SetValue("DisplayIcon", dst);
                    k.SetValue("InstallLocation", InstallDir);
                    k.SetValue("UninstallString", "\"" + dst + "\" --uninstall");
                    k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1);
                }
                Process.Start(dst);
            }
            catch (Exception e) { MessageBox.Show("Installation impossible : " + e.Message, "Burger", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        // l'appli était dans l'ancien dossier : on l'enlève, et ce qui pointait vers lui suit (raccourci épinglé, lancement avec Windows)
        static void Leave(string dst)
        {
            string pin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Burger.lnk");
            if (File.Exists(pin)) Shortcut(pin, dst);
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) if (k != null && k.GetValue("Burger") != null) k.SetValue("Burger", "\"" + dst + "\" --hidden"); } catch { }
            for (int i = 0; i < 5; i++)
            {
                try { File.Delete(Path.Combine(OldDir, "Burger.exe")); Directory.Delete(Path.Combine(OldDir, "bin"), true); } catch { }
                try { Directory.Delete(OldDir); return; } catch { } // seulement s'il ne reste rien dedans
                if (!Directory.Exists(OldDir)) return;
                Thread.Sleep(700);
            }
        }

        public static void Uninstall()
        {
            if (MessageBox.Show("Désinstaller Burger ? Ton compte et tes messages restent en ligne : tu les retrouveras en te reconnectant.", "Burger",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true)) if (k != null) k.DeleteValue("Burger", false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Burger", false); } catch { }
            try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Burger.lnk")); } catch { }
            try { File.Delete(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Burger.lnk")); } catch { }
            try { Directory.Delete(DataDir, true); } catch { }
            Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 2 >nul & rmdir /s /q \"" + InstallDir + "\"") { WindowStyle = ProcessWindowStyle.Hidden, CreateNoWindow = true });
            MessageBox.Show("Burger est désinstallé.", "Burger");
        }

        // raccourcis de Burger encore là (menu Démarrer, Bureau, barre des tâches) : ils prennent l'icône choisie
        public static void IconLinks()
        {
            List<string> l = new List<string>();
            if (Test != "") l.Add(Path.Combine(Test, "Burger.lnk"));
            else if (Store.On) return;
            else
            {
                l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Burger.lnk"));
                l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Burger.lnk"));
                l.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar\Burger.lnk"));
            }
            foreach (string f in l) if (File.Exists(f)) { Shortcut(f, Application.ExecutablePath); Icone.Refresh(f); }
        }

        static void Shortcut(string lnk, string target)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                object sh = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "Burger : messagerie" });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { Icone.FileName == Application.ExecutablePath ? target + ",0" : Icone.FileName + ",0" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }
    }

    // l'appli tourne à côté de l'horloge ; la fenêtre n'est créée que quand on l'ouvre
    // (ou en cachette au démarrage de Windows si on est connecté, pour recevoir les messages)
    class AppCtx : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        readonly NotifyIcon tray;
        readonly SynchronizationContext ui;
        readonly JavaScriptSerializer js = new JavaScriptSerializer();
        readonly object lk = new object();
        Dictionary<string, object> settings = new Dictionary<string, object>();
        MainForm form;
        string clickHash = "";
        ToolStripMenuItem autoItem;

        public AppCtx(bool hidden)
        {
            ui = new WindowsFormsSynchronizationContext();
            try { if (File.Exists(P("settings.json"))) settings = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(P("settings.json"), Encoding.UTF8)) ?? settings; } catch { }

            tray = new NotifyIcon();
            tray.Icon = Icone.Get(true);
            tray.Text = "Burger";
            tray.Visible = true;
            tray.BalloonTipClicked += delegate { ShowWin(clickHash); };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowWin(""); };
            ContextMenuStrip m = new ContextMenuStrip();
            ToolStripItem open = m.Items.Add("Ouvrir Burger", null, delegate { ShowWin(""); });
            open.Font = new Font(m.Font, FontStyle.Bold);
            autoItem = new ToolStripMenuItem("Lancer au démarrage de Windows", null, delegate { SetAuto(!IsAuto()); });
            m.Items.Add(autoItem);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Quitter", null, delegate { Quit(); });
            m.Opening += delegate { autoItem.Checked = IsAuto(); };
            tray.ContextMenuStrip = m;

            EventWaitHandle showEv = new EventWaitHandle(false, EventResetMode.AutoReset, "Burger-show-1" + Program.Sfx);
            Thread w = new Thread(delegate() { while (true) { showEv.WaitOne(); ui.Post(delegate { ShowWin(""); }, null); } });
            w.IsBackground = true; w.Start();
            EventWaitHandle quitEv = new EventWaitHandle(false, EventResetMode.AutoReset, "Burger-quit-1" + Program.Sfx);
            Thread q = new Thread(delegate() { quitEv.WaitOne(); ui.Post(delegate { Quit(); }, null); });
            q.IsBackground = true; q.Start();

            // pendant que l'appli reste à côté de l'horloge : mises à jour cherchées toutes les 30 min, seulement fenêtre fermée
            System.Windows.Forms.Timer up = new System.Windows.Forms.Timer();
            up.Interval = 30 * 60 * 1000;
            up.Tick += async delegate
            {
                if (!ready || (form != null && !form.IsDisposed && form.Visible)) return;
                if (form != null && !form.IsDisposed && await form.InCall()) return;
                bool did = await System.Threading.Tasks.Task.Run(() => UiUpdate.Run(delegate { }));
                if (did && form != null && !form.IsDisposed && !form.Visible && !await form.InCall()) form.ReloadUi();
            };
            up.Start();

            if (!hidden) Open();
            else Open(GetFlag("social"));
        }
        bool ready;
        // à l'ouverture : petite fenêtre de chargement, mise à jour automatique, puis l'appli
        async void Open()
        {
            Splash sp = new Splash(); sp.Show();
            DateTime t0 = DateTime.UtcNow;
            await System.Threading.Tasks.Task.Run(() => UiUpdate.Run(delegate(string m) { ui.Post(delegate { if (!sp.IsDisposed) sp.Say(m); }, null); }));
            sp.Say("Ouverture…");
            int left = 1300 - (int)(DateTime.UtcNow - t0).TotalMilliseconds;
            if (left > 0) await System.Threading.Tasks.Task.Delay(left);
            ready = true; ShowWin("");
            sp.Close();
        }
        // au démarrage de Windows : pareil, mais sans rien afficher
        async void Open(bool social)
        {
            await System.Threading.Tasks.Task.Delay(social ? 10000 : 1000);
            await System.Threading.Tasks.Task.Run(() => UiUpdate.Run(delegate { }));
            ready = true;
            if (wantShow) { ShowWin(""); return; }
            if (social)
            {
                System.Windows.Forms.Timer bg = new System.Windows.Forms.Timer();
                bg.Interval = 5000;
                bg.Tick += delegate { bg.Stop(); bg.Dispose(); StartBackground(); };
                bg.Start();
            }
        }

        bool wantShow;
        public void ShowWin(string hash)
        {
            if (!ready) { wantShow = true; return; }
            if (form == null || form.IsDisposed) { form = new MainForm(this, hash); form.Show(); }
            else
            {
                form.ShowForReal();
                if (hash != "") form.Go(hash);
                form.Show();
                if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Maximized;
                form.Activate();
            }
        }
        void StartBackground()
        {
            if (form != null && !form.IsDisposed) return;
            form = new MainForm(this, "");
            form.Background = true;
            form.WindowState = FormWindowState.Normal;
            form.Opacity = 0;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-32000, -32000);
            form.Show(); form.Hide();
        }
        public void FormClosedToTray()
        {
            if (!GetFlag("toldTray"))
            {
                SetFlag("toldTray", true);
                Notify("Burger reste ouvert", "Je suis à côté de l'horloge pour te prévenir des nouveaux messages. Clic droit sur l'icône pour quitter.", "", false);
            }
        }
        public void Notify(string title, string text, string hash, bool silent)
        {
            ui.Post(delegate
            {
                clickHash = hash;
                tray.BalloonTipTitle = title;
                tray.BalloonTipText = text.Length > 200 ? text.Substring(0, 200) + "…" : text;
                if (silent && Badge.SilentBalloon(tray, title, tray.BalloonTipText)) return; // Burger joue déjà son propre son
                tray.BalloonTipIcon = ToolTipIcon.None;
                tray.ShowBalloonTip(8000);
            }, null);
        }
        // la discussion est lue : sa notification encore affichée s'enlève
        public void ClearNotif(string hash)
        {
            ui.Post(delegate { if (hash != "" && hash == clickHash) { clickHash = ""; Badge.ClearBalloon(tray); } }, null);
        }
        // nombre de messages non lus : sur l'icône à côté de l'horloge et sur le bouton de la barre des tâches
        public string SetIcon(string c)
        {
            Icone.Set(c);
            int n = badge; baseIcon = Icone.Get(true); badge = -1; SetBadge(n);
            if (form != null && !form.IsDisposed) form.Icon = Icone.Get(false);
            return Icone.Color;
        }
        int badge; Icon baseIcon, badgeIcon;
        public int BadgeCount { get { return badge; } }
        public void SetBadge(int n)
        {
            if (n == badge) return;
            badge = n;
            if (baseIcon == null) baseIcon = tray.Icon;
            Icon old = badgeIcon;
            badgeIcon = n > 0 ? Badge.Make(n, baseIcon) : null;
            tray.Icon = badgeIcon ?? baseIcon;
            tray.Text = n > 0 ? "Burger (" + Badge.Text(n) + ")" : "Burger";
            Badge.Free(old);
            if (form != null && !form.IsDisposed) form.ShowBadge();
        }
        public void Quit() { tray.Visible = false; if (form != null) form.ReallyClose(); ExitThread(); Environment.Exit(0); }

        string P(string f) { return Path.Combine(Program.DataDir, f); }
        public bool GetFlag(string k) { lock (lk) { return settings.ContainsKey(k) && settings[k] is bool && (bool)settings[k]; } }
        public void SetFlag(string k, bool on)
        {
            lock (lk) { settings[k] = on; try { File.WriteAllText(P("settings.json"), js.Serialize(settings), Encoding.UTF8); } catch { } }
        }
        public bool IsAuto() { if (Store.On) return Store.IsAuto(); using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) { return k != null && k.GetValue("Burger") != null; } }
        public void SetAuto(bool on)
        {
            if (Program.Test != "") return;
            if (Store.On) { Store.SetAuto(on); return; }
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("Burger", "\"" + Application.ExecutablePath + "\" --hidden");
                    else k.DeleteValue("Burger", false);
                }
            }
            catch { }
        }
    }
}
