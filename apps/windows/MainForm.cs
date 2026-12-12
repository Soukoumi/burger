// Fenêtre de Burger : affiche l'interface embarquée (https://app.burger/, servie depuis bin\ui) avec WebView2.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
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
        readonly WebView2 wv;
        readonly JavaScriptSerializer js = new JavaScriptSerializer();
        bool reallyClose;
        string startHash;

        // fonctions de l'appli données à l'interface (window.burgerDesktop), par messages WebView2
        const string BridgeJs = @"(()=>{let n=0;const p={};
 window.chrome.webview.addEventListener('message',e=>{const d=e.data;if(d&&d.rid&&p[d.rid]){p[d.rid](d.res);delete p[d.rid]}});
 const call=(cmd,...a)=>new Promise(r=>{const rid='r'+(++n);p[rid]=r;window.chrome.webview.postMessage(JSON.stringify({rid,cmd,a}))});
 window.burgerDesktop={status:()=>call('status'),autostart:o=>call('autostart',!!o),update:()=>call('update'),notify:(t,x,h,q)=>call('notify',String(t),String(x),String(h),!!q),badge:n=>call('badge',+n||0),fullscreen:o=>o===undefined?call('fullscreen'):call('fullscreen',!!o),social:o=>call('social',!!o)};})();";

        public MainForm(AppCtx c, string hash)
        {
            ctx = c; startHash = hash ?? "";
            js.MaxJsonLength = 20 * 1024 * 1024;
            Text = "Burger";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = ColorTranslator.FromHtml("#0a0a0c");
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(1280, wa.Width - 60), Math.Min(860, wa.Height - 60));
            MinimumSize = new Size(960, 600);
            if (Program.Test == "") WindowState = FormWindowState.Maximized; // toujours en grand
            if (Program.Test != "") { StartPosition = FormStartPosition.Manual; Location = new Point(-5000, -5000); ShowInTaskbar = false; } // essai : fenêtre hors de l'écran
            wv = new WebView2();
            wv.Dock = DockStyle.Fill;
            wv.DefaultBackgroundColor = ColorTranslator.FromHtml("#0a0a0c");
            Controls.Add(wv);
            Load += async delegate { if (!Background && ctx.GetFlag("full")) SetFull(true); if (inited) return; inited = true; await Init(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (reallyClose || e.CloseReason == CloseReason.WindowsShutDown) return;
                e.Cancel = true; Hide(); ctx.FormClosedToTray(); // fermer = l'appli reste à côté de l'horloge
            };
        }
        bool inited, full;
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
            try
            {
                CoreWebView2Environment.SetLoaderDllFolderPath(Program.BinDir);
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.DataDir, "WebView2"),
                    new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required")); // la sonnerie d'un appel part toute seule
                await wv.EnsureCoreWebView2Async(env);
            }
            catch (Exception e)
            {
                if (Program.Test != "") Environment.Exit(3); // essais automatiques : pas de fenêtre à l'écran
                MessageBox.Show("Le moteur d'affichage Microsoft Edge WebView2 est introuvable. Il est inclus dans Windows 11 ; sur Windows 10, installe « WebView2 Runtime » depuis le site de Microsoft.\n\n" + e.Message,
                    "Burger", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            CoreWebView2 cw = wv.CoreWebView2;
            cw.SetVirtualHostNameToFolderMapping(Host, Program.UiDir, CoreWebView2HostResourceAccessKind.Allow);
            cw.Settings.AreDevToolsEnabled = Program.Test != "";
            cw.Settings.IsStatusBarEnabled = false;
            cw.Settings.AreDefaultContextMenusEnabled = Program.Test != "";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(BridgeJs);
            // liens externes : dans le navigateur
            cw.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; OpenExternal(e.Uri); };
            cw.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e)
            {
                if (!e.Uri.StartsWith("https://" + Host + "/")) { e.Cancel = true; OpenExternal(e.Uri); }
            };
            cw.WebMessageReceived += OnMessage;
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
            cw.Navigate(Home + "?v=" + UiUpdate.Current + startHash);
            // Mélangeur de volume de Windows : nos sessions audio s'appellent « Burger »
            Timer vol = new Timer(); vol.Interval = 3000; bool busy = false;
            vol.Tick += async delegate
            {
                if (busy) return;
                busy = true;
                try
                {
                    List<int> pids = new List<int>();
                    foreach (CoreWebView2ProcessInfo p in wv.CoreWebView2.Environment.GetProcessInfos()) pids.Add(p.ProcessId);
                    string exe = Application.ExecutablePath;
                    await Task.Run(() => Volume.Label(pids, "Burger", exe));
                }
                catch { }
                busy = false;
            };
            vol.Start();
            FormClosed += delegate { vol.Dispose(); };
        }
        public void ShowBadge() { if (IsHandleCreated) Badge.Overlay(Handle, ctx.BadgeCount); }
        // Windows prévient quand le bouton de la barre des tâches est (re)créé : la pastille doit y être remise
        protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg == Badge.ButtonCreated && ctx != null) ShowBadge(); }
        public void ReloadUi() { if (wv.CoreWebView2 != null) wv.CoreWebView2.Navigate(Home + "?v=" + UiUpdate.Current); }
        public async Task<bool> InCall()
        {
            try { return wv.CoreWebView2 != null && await wv.CoreWebView2.ExecuteScriptAsync("typeof CALL!=='undefined'&&!!CALL") == "true"; } catch { return false; }
        }

        public void Go(string hash)
        {
            if (wv.CoreWebView2 != null) wv.CoreWebView2.ExecuteScriptAsync("location.hash=" + js.Serialize(hash));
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
            object[] a = m.ContainsKey("a") && m["a"] is System.Collections.ArrayList ? ((System.Collections.ArrayList)m["a"]).ToArray() : new object[0];
            try
            {
                if (cmd == "status") res = new Dictionary<string, object> { { "app", "windows" }, { "v", Program.Version }, { "autostart", ctx.IsAuto() } };
                else if (cmd == "notify") { ctx.Notify(a[0].ToString(), a[1].ToString(), a[2].ToString(), a.Length > 3 && a[3] is bool && (bool)a[3]); res = true; }
                else if (cmd == "badge") { ctx.SetBadge(Math.Max(0, Convert.ToInt32(a[0]))); res = true; }
                else if (cmd == "fullscreen") { SetFull(a.Length > 0 && a[0] is bool ? (bool)a[0] : !full); res = full; }
                else if (cmd == "social") { ctx.SetFlag("social", (bool)a[0]); res = true; }
                else if (cmd == "autostart") { ctx.SetAuto((bool)a[0]); res = ctx.IsAuto(); }
                else if (cmd == "update") res = await Task.Run(() => DownloadUpdate());
            }
            catch { res = false; }
            await Task.Yield();
            wv.CoreWebView2.PostWebMessageAsJson(js.Serialize(new Dictionary<string, object> { { "rid", m.ContainsKey("rid") ? m["rid"] : "" }, { "res", res } }));
        }

        // mise à jour : le navigateur télécharge la nouvelle version depuis le site officiel, la personne l'ouvre elle-même
        // (une appli qui télécharge puis lance un .exe toute seule ressemble trop à un virus pour les antivirus)
        static bool DownloadUpdate()
        {
            try { Process.Start(new ProcessStartInfo("https://soukoumi.github.io/burger/download/Burger.exe") { UseShellExecute = true }); return true; }
            catch { return false; }
        }

    }
}
