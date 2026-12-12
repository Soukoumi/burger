// Mises à jour automatiques : à l'ouverture, l'appli prend la dernière interface (index.html) sur le site officiel, sans rien demander.
// Seul ce fichier est remplacé, aucun programme n'est téléchargé ni lancé. Le fichier est vérifié (SHA-256 annoncé dans version.json).
// Hors ligne ou en cas de problème : l'appli s'ouvre avec la version qu'elle a déjà.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Burger
{
    static class UiUpdate
    {
        static readonly object Lk = new object();
        static string Site
        {
            get { string t = Program.Test != "" ? Environment.GetEnvironmentVariable("BURGER_TEST_SITE") : null; return string.IsNullOrEmpty(t) ? "https://soukoumi.github.io/burger/" : t; }
        }
        static string VFile { get { return Path.Combine(Program.BinDir, "ui-version.txt"); } }
        public static string Current { get { try { if (File.Exists(VFile)) return File.ReadAllText(VFile).Trim(); } catch { } return Program.Version; } }

        static bool Newer(string a, string b) { try { return new Version(b) > new Version(a); } catch { return false; } }
        static byte[] Get(string url, int ms)
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.Timeout = ms; r.ReadWriteTimeout = ms; r.UserAgent = "BurgerApp";
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse w = r.GetResponse()) using (Stream s = w.GetResponseStream()) using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        /// <summary>Renvoie true si une nouvelle interface vient d'être installée.</summary>
        public static bool Run(Action<string> say)
        {
            lock (Lk)
            {
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    Dictionary<string, object> v = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Get(Site + "version.json?t=" + DateTime.UtcNow.Ticks, 5000)));
                    if (!v.ContainsKey("ui") || !v.ContainsKey("sha") || !Newer(Current, (string)v["ui"])) return false;
                    say("Mise à jour " + v["ui"] + "…");
                    byte[] b = Get(Site + "index.html?v=" + v["ui"] + "-" + DateTime.UtcNow.Ticks, 20000);
                    string h; using (SHA256 sha = SHA256.Create()) h = BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
                    if (h != (string)v["sha"]) return false; // pas encore complètement en ligne : au prochain lancement
                    string f = Path.Combine(Program.UiDir, "index.html"), n = f + ".new";
                    File.WriteAllBytes(n, b);
                    File.Copy(n, f, true); File.Delete(n);
                    File.WriteAllText(VFile, (string)v["ui"]);
                    return true;
                }
                catch { return false; }
            }
        }
    }

    // petite fenêtre de chargement : le burger se fait manger pendant la recherche de mise à jour
    class Splash : Form
    {
        readonly Timer t = new Timer();
        Image img; int tick; string msg = "Recherche de mises à jour…";
        public Splash()
        {
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen; Size = new Size(280, 320);
            BackColor = ColorTranslator.FromHtml("#0a0a0c"); DoubleBuffered = true; Text = "Burger"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (Program.Test != "") { StartPosition = FormStartPosition.Manual; Location = new Point(-5000, -5000); ShowInTaskbar = false; }
            try { using (FileStream f = File.OpenRead(Path.Combine(Program.UiDir, "icon-512.png"))) using (Image i = Image.FromStream(f)) img = new Bitmap(i); } catch { }
            using (GraphicsPath p = new GraphicsPath())
            {
                int r = 36; p.AddArc(0, 0, r, r, 180, 90); p.AddArc(Width - r, 0, r, r, 270, 90); p.AddArc(Width - r, Height - r, r, r, 0, 90); p.AddArc(0, Height - r, r, r, 90, 90);
                p.CloseFigure(); Region = new Region(p);
            }
            t.Interval = 110; t.Tick += delegate { tick++; Invalidate(); }; t.Start();
        }
        public void Say(string s) { msg = s; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            const int S = 190; int x = (Width - S) / 2, y = 36;
            if (img != null) g.DrawImage(img, x, y, S, S);
            int bites = tick % 20; // 15 bouchées, puis une petite pause
            for (int i = 0; i < Math.Min(bites, 15); i++)
            {
                int c = i / 3, l = i % 3; float w = S * .27f;
                using (Brush bk = new SolidBrush(BackColor)) g.FillEllipse(bk, x + S * (.80f - c * .15f) - w / 2, y + S * (.26f + l * .24f + (c % 2) * .03f) - w / 2, w, w);
            }
            TextRenderer.DrawText(g, msg, new Font("Segoe UI", 10.5f, FontStyle.Bold), new Rectangle(0, 246, Width, 30), Color.FromArgb(190, 190, 200), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        protected override void Dispose(bool d) { if (d) { t.Dispose(); if (img != null) img.Dispose(); } base.Dispose(d); }
    }
}
