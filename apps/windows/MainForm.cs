// Fenêtre de Burger : affiche l'interface embarquée (https://app.burger/, servie depuis bin\ui) avec WebView2.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Burger
{
    class MainForm : Form
    {
        const string Host = "app.burger";
        const string Home = "https://" + Host + "/index.html";
        readonly AppCtx ctx;
        WebView2 wv;
        Timer vol;
        int crashes; DateTime crashAt; static bool loader;
        readonly JavaScriptSerializer js = new JavaScriptSerializer();
        bool reallyClose;
        string startHash;

        // fonctions de l'appli données à l'interface (window.burgerDesktop), par messages WebView2
        const string BridgeJs = @"(()=>{let n=0;const p={};
 window.chrome.webview.addEventListener('message',e=>{const d=e.data;if(d&&d.rid&&p[d.rid]){p[d.rid](d.res);delete p[d.rid]}});
 const call=(cmd,...a)=>new Promise(r=>{const rid='r'+(++n);p[rid]=r;window.chrome.webview.postMessage(JSON.stringify({rid,cmd,a}))});
 window.burgerDesktop={pip:()=>call('pip'),status:()=>call('status'),autostart:o=>call('autostart',!!o),update:()=>call('update'),notify:(t,x,h,q)=>call('notify',String(t),String(x),String(h),!!q),badge:n=>call('badge',+n||0),fullscreen:o=>o===undefined?call('fullscreen'):call('fullscreen',!!o),social:o=>call('social',!!o),icon:c=>call('icon',String(c||'')),clear:h=>call('clear',String(h)),game:l=>call('game',l),music:k=>call('music',String(k||'')),share:{can:()=>call('cap?'),list:()=>call('caplist'),start:(i,s)=>call('capstart',String(i),!!s),stop:()=>call('capstop'),done:s=>window.chrome.webview.postMessage(JSON.stringify({cmd:'capok',a:[s]}))}};})();";

        public MainForm(AppCtx c, string hash)
        {
            ctx = c; startHash = hash ?? "";
            js.MaxJsonLength = 20 * 1024 * 1024;
            Text = "Burger";
            Icon = Icone.Get(false);
            BackColor = ColorTranslator.FromHtml("#0a0a0c");
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            float k; using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f; // agrandissement de l'écran choisi dans Windows
            Size = new Size(Math.Min((int)(1280 * k), wa.Width - 60), Math.Min((int)(860 * k), wa.Height - 60));
            MinimumSize = new Size(Math.Min((int)(960 * k), wa.Width), Math.Min((int)(600 * k), wa.Height));
            if (Program.Test == "") WindowState = FormWindowState.Maximized; // toujours en grand
            if (Program.Test != "") { StartPosition = FormStartPosition.Manual; Location = new Point(-5000, -5000); ShowInTaskbar = false; } // essai : fenêtre hors de l'écran
            NewView();
            Activated += delegate { if (Core != null) try { wv.Focus(); } catch { } }; // fenêtre au premier plan : la page doit le savoir
            Load += async delegate { if (!Background && ctx.GetFlag("full")) SetFull(true); if (inited) return; inited = true; await Init(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (reallyClose || e.CloseReason == CloseReason.WindowsShutDown) return;
                e.Cancel = true; Hide(); ctx.FormClosedToTray(); // fermer = l'appli reste à côté de l'horloge
            };
        }
        bool inited, full;
        // zone d'affichage neuve : au départ, et chaque fois que le moteur WebView2 a raté son démarrage ou s'est arrêté
        void NewView()
        {
            if (vol != null) { vol.Dispose(); vol = null; }
            WebView2 old = wv;
            wv = new WebView2();
            wv.Dock = DockStyle.Fill;
            wv.DefaultBackgroundColor = ColorTranslator.FromHtml("#0a0a0c");
            Controls.Add(wv);
            if (old != null) { Controls.Remove(old); try { old.Dispose(); } catch { } }
        }
        CoreWebView2 Core { get { try { return wv.CoreWebView2; } catch { return null; } } } // null si le moteur est arrêté
        // F11 : plein écran sans bordure (par-dessus la barre des tâches), F11 ou Échap pour sortir
        public void SetFull(bool on) { SetFull(on, true); }
        // save = false : plein écran d'une vidéo, qui ne change pas le réglage gardé pour les prochains lancements
        public void SetFull(bool on, bool save)
        {
            if (on == full) return;
            full = on;
            SuspendLayout();
            WindowState = FormWindowState.Normal;
            FormBorderStyle = on ? FormBorderStyle.None : FormBorderStyle.Sizable;
            WindowState = FormWindowState.Maximized;
            ResumeLayout();
            if (save) ctx.SetFlag("full", on);
        }
        public bool Background; // fenêtre chargée en cachette pour recevoir les messages
        public void ShowForReal()
        {
            if (!Background) return;
            Background = false; Opacity = 1;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            WindowState = FormWindowState.Maximized;
            if (ctx.GetFlag("full")) SetFull(true);
        }
        public void ReallyClose() { reallyClose = true; Close(); }

        async Task Init()
        {
            for (int n = 0; ; n++)
            {
                Exception err;
                try
                {
                    if (!loader) { CoreWebView2Environment.SetLoaderDllFolderPath(Program.BinDir); loader = true; } // une seule fois par lancement
                    CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.DataDir, "WebView2"),
                        new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-renderer-backgrounding")); // la sonnerie d'un appel part toute seule ; Burger reste fluide derrière un jeu
                    await wv.EnsureCoreWebView2Async(env);
                    break;
                }
                catch (Exception e) { err = e; }
                if (IsDisposed || reallyClose) return;
                Program.TestLog("essai " + n + " : " + err.GetType().Name + " " + err.Message);
                bool missing = err is WebView2RuntimeNotFoundException;
                if (missing || n >= 7) // le moteur peut rater son démarrage de temps en temps : on réessaie avant de déranger
                {
                    if (Program.Test != "") Environment.Exit(3);
                    string t = missing ? "Il manque Microsoft Edge WebView2, le moteur d'affichage de Burger. Installe « WebView2 Runtime » depuis le site de Microsoft, puis réessaie."
                        : "L'affichage de Burger n'arrive pas à démarrer. Réessaie ; si ça continue, redémarre le PC.";
                    if (MessageBox.Show(this, t + "\n\n" + err.Message, "Burger", MessageBoxButtons.RetryCancel, MessageBoxIcon.Error) != DialogResult.Retry) { ctx.Quit(); return; }
                    n = -1;
                }
                await Task.Delay(500 + 400 * Math.Max(0, n));
                if (IsDisposed || reallyClose) return;
                NewView();
            }
            CoreWebView2 cw = wv.CoreWebView2;
            cw.SetVirtualHostNameToFolderMapping(Host, Program.UiDir, CoreWebView2HostResourceAccessKind.Allow);
            cw.Settings.AreDevToolsEnabled = Program.Test != "";
            cw.Settings.IsStatusBarEnabled = false;
            cw.Settings.IsZoomControlEnabled = false; cw.Settings.IsPinchZoomEnabled = false; // une appli, pas un site : pas de zoom de page
            cw.Settings.AreDefaultContextMenusEnabled = Program.Test != "";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(BridgeJs);
            // liens externes : dans le navigateur
            cw.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; OpenExternal(e.Uri); };
            cw.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e)
            {
                if (!e.Uri.StartsWith("https://" + Host + "/")) { e.Cancel = true; OpenExternal(e.Uri); }
                else CapStop(); // page rechargée : plus personne ne regarde
            };
            cw.WebMessageReceived += OnMessage;
            cw.ProcessFailed += delegate(object s, CoreWebView2ProcessFailedEventArgs e)
            {
                CoreWebView2ProcessFailedKind k = e.ProcessFailedKind;
                if (k == CoreWebView2ProcessFailedKind.BrowserProcessExited || k == CoreWebView2ProcessFailedKind.RenderProcessExited) CapStop();
                Program.TestLog("arrêt : " + k + " " + e.Reason + " code " + e.ExitCode);
                if (k != CoreWebView2ProcessFailedKind.BrowserProcessExited && k != CoreWebView2ProcessFailedKind.RenderProcessExited) return; // les autres repartent tout seuls
                if ((DateTime.UtcNow - crashAt).TotalMinutes > 2) crashes = 0;
                crashAt = DateTime.UtcNow;
                if (reallyClose || ++crashes > 6) return;
                BeginInvoke(new Action(async delegate
                {
                    if (IsDisposed || reallyClose) return;
                    if (k == CoreWebView2ProcessFailedKind.RenderProcessExited) { ReloadUi(); return; }
                    if (full && FormBorderStyle == FormBorderStyle.None && !ctx.GetFlag("full")) SetFull(false, false);
                    NewView();
                    await Task.Delay(400);
                    if (!IsDisposed && !reallyClose) await Init();
                }));
            };
            // bouton plein écran d'une vidéo : tout l'écran, pas seulement la fenêtre
            bool wasFull = false;
            cw.ContainsFullScreenElementChanged += delegate
            {
                if (cw.ContainsFullScreenElement) { wasFull = full; SetFull(true, false); }
                else SetFull(wasFull, false);
            };
            cw.DocumentTitleChanged += delegate { Text = "Burger"; };
            // micro et caméra : autorisés pour les appels (seulement l'interface de Burger) ; le reste est refusé
            cw.PermissionRequested += delegate(object s, CoreWebView2PermissionRequestedEventArgs e)
            {
                bool ours = e.Uri.StartsWith("https://" + Host + "/");
                e.State = ours && (e.PermissionKind == CoreWebView2PermissionKind.Microphone || e.PermissionKind == CoreWebView2PermissionKind.Camera)
                    ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            };
            Taskbar.Watch(this, cw.BrowserProcessId);
            cw.Navigate(Home + "?v=" + UiUpdate.Current + startHash);
            // Mélangeur de volume de Windows : nos sessions audio s'appellent « Burger »
            Timer tv = vol = new Timer(); tv.Interval = 3000; bool busy = false;
            tv.Tick += async delegate
            {
                if (busy) return;
                busy = true;
                try
                {
                    List<int> pids = new List<int>();
                    foreach (CoreWebView2ProcessInfo p in cw.Environment.GetProcessInfos()) pids.Add(p.ProcessId);
                    string exe = Icone.FileName;
                    await Task.Run(() => Volume.Label(pids, "Burger", exe));
                }
                catch { }
                busy = false;
            };
            tv.Start();
            FormClosed += delegate { CapStop(); tv.Dispose(); };
            Program.TestLog("ouvert");
        }
        public void ShowBadge() { if (IsHandleCreated) Badge.Overlay(Handle, ctx.BadgeCount); }
        // Windows prévient quand le bouton de la barre des tâches est (re)créé : la pastille doit y être remise
        protected override void WndProc(ref Message m)
        {
            // fenêtre déplacée sur un écran réglé autrement : Windows donne la bonne taille
            if (m.Msg == 0x02E0 && WindowState == FormWindowState.Normal && m.LParam != IntPtr.Zero)
            {
                int[] r = new int[4]; System.Runtime.InteropServices.Marshal.Copy(m.LParam, r, 0, 4);
                Bounds = Rectangle.FromLTRB(r[0], r[1], r[2], r[3]);
            }
            base.WndProc(ref m);
            if (m.Msg == Badge.ButtonCreated && ctx != null) ShowBadge();
        }
        public void ReloadUi() { CoreWebView2 c = Core; if (c != null) c.Navigate(Home + "?v=" + UiUpdate.Current); }
        public async Task<bool> InCall()
        {
            try { return Core != null && await Core.ExecuteScriptAsync("typeof CALL!=='undefined'&&!!(CALL||typeof VC!=='undefined'&&VC)") == "true"; } catch { return false; }
        }

        public void Go(string hash)
        {
            CoreWebView2 c = Core; if (c != null) c.ExecuteScriptAsync("location.hash=" + js.Serialize(hash));
            else startHash = hash;
        }

        static void OpenExternal(string u)
        {
            if (u != null && (u.StartsWith("https://") || u.StartsWith("http://")))
                try { Process.Start(new ProcessStartInfo(u) { UseShellExecute = true }); } catch { }
        }

        async void OnMessage(object s, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!e.Source.StartsWith("https://" + Host + "/")) return; // seulement l'interface de Burger
            Dictionary<string, object> m;
            try { m = js.Deserialize<Dictionary<string, object>>(e.TryGetWebMessageAsString()); } catch { return; }
            object res = null;
            string cmd = m.ContainsKey("cmd") ? m["cmd"] as string : "";
            if (cmd == "capok") { Capture k = cap; if (k != null) k.Done(Convert.ToInt32(((System.Collections.ArrayList)m["a"])[0])); return; } // image lue par la page
            object[] a = m.ContainsKey("a") && m["a"] is System.Collections.ArrayList ? ((System.Collections.ArrayList)m["a"]).ToArray() : new object[0];
            try
            {
                if (cmd == "status") res = new Dictionary<string, object> { { "app", "windows" }, { "v", Program.Version }, { "autostart", ctx.IsAuto() }, { "store", Store.On }, { "icon", Icone.Color } };
                else if (cmd == "icon") res = new Dictionary<string, object> { { "ok", true }, { "icon", ctx.SetIcon(a[0].ToString()) } };
                else if (cmd == "notify") { ctx.Notify(a[0].ToString(), a[1].ToString(), a[2].ToString(), a.Length > 3 && a[3] is bool && (bool)a[3]); res = true; }
                else if (cmd == "badge") { ctx.SetBadge(Math.Max(0, Convert.ToInt32(a[0]))); res = true; }
                else if (cmd == "fullscreen") { SetFull(a.Length > 0 && a[0] is bool ? (bool)a[0] : !full); res = full; }
                else if (cmd == "social") { ctx.SetFlag("social", (bool)a[0]); res = true; }
                else if (cmd == "autostart") { ctx.SetAuto((bool)a[0]); res = ctx.IsAuto(); }
                else if (cmd == "pip") res = await Pipette.Pick();
                else if (cmd == "clear") { ctx.ClearNotif(a[0].ToString()); res = true; }
                else if (cmd == "game")
                {
                    List<string> names = new List<string>();
                    foreach (object o in (System.Collections.ArrayList)a[0]) names.Add(o.ToString());
                    res = await Task.Run(() => Games.Running(names));
                }
                else if (cmd == "music") { string k = a[0].ToString(); res = await Task.Run(() => Music.Now(k)); }
                else if (cmd == "cap?") res = Burger.Capture.Possible();
                else if (cmd == "caplist") res = await Task.Run(() => Sources.List(true));
                else if (cmd == "capstart") res = CapStart(a[0].ToString(), (bool)a[1]);
                else if (cmd == "capstop") { CapStop(); res = true; }
                else if (cmd == "update") res = await Task.Run(() => DownloadUpdate());
            }
            catch { res = false; }
            await Task.Yield();
            CoreWebView2 c = Core; if (c == null) return; // le moteur vient de s'arrêter
            c.PostWebMessageAsJson(js.Serialize(new Dictionary<string, object> { { "rid", m.ContainsKey("rid") ? m["rid"] : "" }, { "res", res } }));
        }

        // ---- partage d'écran choisi dans Burger
        Capture cap; CoreWebView2SharedBuffer capMem;
        object CapStart(string id, bool sound)
        {
            CapStop();
            CoreWebView2 c = Core; if (c == null) return false;
            capMem = c.Environment.CreateSharedBuffer((ulong)Burger.Capture.Total);
            Capture mine = null;
            Action<string> post = delegate(string j)
            {
                try { BeginInvoke(new Action(delegate { if (cap == null || mine != null && cap != mine) return; CoreWebView2 k = Core; if (k != null) k.PostWebMessageAsJson(j); })); } catch { }
            };
            try
            {
                c.PostSharedBufferToScript(capMem, CoreWebView2SharedBufferAccess.ReadOnly, "{\"cap\":1}");
                cap = mine = new Capture(id, sound, capMem.Buffer, post, (int)c.BrowserProcessId);
                Boost(c, true);
                return new Dictionary<string, object> { { "ok", true }, { "sound", mine.HasSound } };
            }
            catch (Exception e) { Program.TestLog("partage : " + e.Message); CapStop(); return false; }
        }
        // pendant un partage : un jeu qui prend tout le processeur ne doit pas figer l'image envoyée
        [StructLayout(LayoutKind.Sequential)] struct THROTTLE { public int Version, Control, State; }
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr p, int kind, ref THROTTLE t, int size);
        static void Boost(CoreWebView2 c, bool on)
        {
            List<int> L = new List<int>(); L.Add(Process.GetCurrentProcess().Id);
            try { foreach (CoreWebView2ProcessInfo i in c.Environment.GetProcessInfos()) if (i.Kind != CoreWebView2ProcessKind.Gpu) L.Add(i.ProcessId); } catch { }
            foreach (int id in L)
                try
                {
                    using (Process p = Process.GetProcessById(id))
                    {
                        p.PriorityClass = on ? ProcessPriorityClass.AboveNormal : ProcessPriorityClass.Normal;
                        THROTTLE t = new THROTTLE(); t.Version = 1; t.Control = on ? 1 : 0; SetProcessInformation(p.Handle, 4, ref t, 12); // pas de mode économie
                    }
                }
                catch { }
        }
        void CapStop()
        {
            CoreWebView2 w = cap != null ? Core : null; if (w != null) Boost(w, false);
            Capture k = cap; cap = null; bool free = k == null || k.Stop();
            if (capMem != null && free) try { capMem.Dispose(); } catch { }
            capMem = null;
        }

        // mise à jour : le navigateur télécharge la nouvelle version depuis le site officiel, la personne l'ouvre elle-même
        // (une appli qui télécharge puis lance un .exe toute seule ressemble trop à un virus pour les antivirus)
        static bool DownloadUpdate()
        {
            if (Store.On) return false; // le Store s'en occupe
            try { Process.Start(new ProcessStartInfo("https://burgerchatapp.com/download/Burger.exe") { UseShellExecute = true }); return true; }
            catch { return false; }
        }

    }
}
