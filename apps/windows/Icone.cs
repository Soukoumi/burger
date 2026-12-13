// Couleur de l'icône choisie dans Burger (Apparence) : on refait l'icône avec cette couleur,
// puis on la met sur la fenêtre, à côté de l'horloge et sur les raccourcis de Burger.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Burger
{
    static class Icone
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern void SHChangeNotify(int ev, int flags, string a, IntPtr b);
        const string Ok = "^[0-9a-f]{6}-[0-9a-f]{6}$";
        static string Note { get { return Path.Combine(Program.DataDir, "icone.txt"); } }
        static string PathOf(string hex) { return Path.Combine(Program.DataDir, "icone-" + hex + ".ico"); }

        /// <summary>Couleurs choisies « fond-burger » (6 chiffres chacune), ou vide pour l'icône d'origine.</summary>
        public static string Color
        {
            get { try { string h = File.ReadAllText(Note).Trim(); return Regex.IsMatch(h, Ok) && File.Exists(PathOf(h)) ? h : ""; } catch { return ""; } }
        }
        public static string FileName { get { string h = Color; return h == "" ? Application.ExecutablePath : PathOf(h); } }
        public static Icon Get(bool small)
        {
            string h = Color;
            try { if (h != "") return small ? new Icon(PathOf(h), SystemInformation.SmallIconSize) : new Icon(PathOf(h)); } catch { }
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }

        public static void Set(string c)
        {
            c = (c ?? "").Replace("#", "").ToLowerInvariant();
            if (c != "" && !Regex.IsMatch(c, Ok)) throw new ArgumentException("couleur");
            if (c == "") File.Delete(Note); else { Make(c); File.WriteAllText(Note, c); }
            foreach (string f in Directory.GetFiles(Program.DataDir, "icone-*.ico")) if (c == "" || f != PathOf(c)) try { File.Delete(f); } catch { }
            Program.IconLinks();
        }
        public static void Refresh(string lnk) { SHChangeNotify(0x2000, 0x1005, lnk, IntPtr.Zero); } // ce raccourci a changé

        static void Make(string hex)
        {
            Color bg = ColorTranslator.FromHtml("#" + hex.Substring(0, 6)), fg = ColorTranslator.FromHtml("#" + hex.Substring(7));
            using (Bitmap src = new Bitmap(Path.Combine(Program.UiDir, "icon-512.png")))
            using (Bitmap big = new Bitmap(512, 512, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(big)) g.DrawImage(src, 0, 0, 512, 512);
                BitmapData d = big.LockBits(new Rectangle(0, 0, 512, 512), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                byte[] p = new byte[512 * 512 * 4]; Marshal.Copy(d.Scan0, p, 0, p.Length);
                for (int i = 0; i < p.Length; i += 4)
                {
                    double k = Math.Max(0, Math.Min(1, (p[i + 1] - 10) / 245.0)); // 0 : fond, 1 : burger
                    p[i] = (byte)(bg.B + (fg.B - bg.B) * k); p[i + 1] = (byte)(bg.G + (fg.G - bg.G) * k); p[i + 2] = (byte)(bg.R + (fg.R - bg.R) * k);
                }
                Marshal.Copy(p, 0, d.Scan0, p.Length); big.UnlockBits(d);
                Save(big, PathOf(hex));
            }
        }
        static void Save(Bitmap big, string path)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
            List<byte[]> img = new List<byte[]>();
            foreach (int n in sizes)
                using (Bitmap b = new Bitmap(n, n, PixelFormat.Format32bppArgb))
                {
                    using (Graphics g = Graphics.FromImage(b)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(big, 0, 0, n, n); }
                    using (MemoryStream m = new MemoryStream())
                    {
                        if (n == 256) { b.Save(m, ImageFormat.Png); img.Add(m.ToArray()); continue; }
                        BinaryWriter w = new BinaryWriter(m);
                        w.Write(40); w.Write(n); w.Write(n * 2); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(0); w.Write(0L); w.Write(0L);
                        for (int y = n - 1; y >= 0; y--) for (int x = 0; x < n; x++) w.Write(b.GetPixel(x, y).ToArgb());
                        w.Write(new byte[(n + 31) / 32 * 4 * n]);
                        w.Flush(); img.Add(m.ToArray());
                    }
                }
            using (BinaryWriter w = new BinaryWriter(File.Create(path)))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int at = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte s = (byte)(sizes[i] == 256 ? 0 : sizes[i]);
                    w.Write(s); w.Write(s); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(img[i].Length); w.Write(at); at += img[i].Length;
                }
                foreach (byte[] b in img) w.Write(b);
            }
        }
    }
}
