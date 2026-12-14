// Pipette : l'écran est figé un instant, une loupe suit la souris et un clic donne la couleur à l'interface.
// L'image de l'écran reste dans la mémoire de l'appli, elle est effacée juste après ; seule la couleur choisie est donnée.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Burger
{
    class Pipette : Form
    {
        readonly Bitmap img;
        readonly TaskCompletionSource<string> done = new TaskCompletionSource<string>();
        Point p;
        const int N = 11, Z = 13; // pixels montrés dans la loupe, et leur taille

        public static Task<string> Pick()
        {
            Rectangle r = SystemInformation.VirtualScreen;
            Bitmap b = new Bitmap(r.Width, r.Height);
            using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            Pipette f = new Pipette(b, r);
            f.Show(); f.Activate();
            return f.done.Task;
        }

        public Pipette(Bitmap b, Rectangle r)
        {
            img = b; AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            Bounds = r; ShowInTaskbar = false; TopMost = true; DoubleBuffered = true; KeyPreview = true; Cursor = Cursors.Cross; Text = "Burger";
            p = new Point(Cursor.Position.X - r.X, Cursor.Position.Y - r.Y);
        }
        public Task<string> Result { get { return done.Task; } }
        protected override bool ShowWithoutActivation { get { return false; } }

        Color At(int x, int y) { return x < 0 || y < 0 || x >= img.Width || y >= img.Height ? Color.Black : img.GetPixel(x, y); }
        static string Hex(Color c) { return "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); }
        // la loupe se met du côté où il y a de la place
        Rectangle Lens(Point q)
        {
            int s = N * Z, h = s + 30, x = q.X + 22, y = q.Y + 22;
            Rectangle w = Screen.FromPoint(new Point(q.X + Left, q.Y + Top)).Bounds; w.Offset(-Left, -Top);
            if (x + s > w.Right) x = q.X - 22 - s;
            if (y + h > w.Bottom) y = q.Y - 22 - h;
            return new Rectangle(x, y, s, h);
        }
        void End(string r) { if (done.TrySetResult(r)) Close(); }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImage(img, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            Rectangle l = Lens(p); Color c = At(p.X, p.Y);
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++)
                using (Brush b = new SolidBrush(At(p.X + i - N / 2, p.Y + j - N / 2))) g.FillRectangle(b, l.X + i * Z, l.Y + j * Z, Z, Z);
            int m = N / 2 * Z;
            g.DrawRectangle(Pens.Black, l.X + m - 1, l.Y + m - 1, Z + 1, Z + 1); g.DrawRectangle(Pens.White, l.X + m, l.Y + m, Z - 1, Z - 1);
            Rectangle t = new Rectangle(l.X, l.Bottom - 30, l.Width, 30);
            using (Brush b = new SolidBrush(Color.FromArgb(28, 18, 14))) g.FillRectangle(b, t);
            using (Brush b = new SolidBrush(c)) g.FillRectangle(b, t.X + 8, t.Y + 7, 16, 16);
            using (Font f = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel)) TextRenderer.DrawText(g, Hex(c), f, new Rectangle(t.X + 30, t.Y, t.Width - 30, t.Height), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            g.DrawRectangle(Pens.Black, l.X - 1, l.Y - 1, l.Width + 1, l.Height + 1); g.DrawRectangle(Pens.White, l.X - 2, l.Y - 2, l.Width + 3, l.Height + 3);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Location == p) return;
            Rectangle a = Lens(p); p = e.Location; Rectangle b = Lens(p);
            a.Inflate(4, 4); b.Inflate(4, 4); Invalidate(a); Invalidate(b);
        }
        protected override void OnMouseDown(MouseEventArgs e) { End(e.Button == MouseButtons.Left ? Hex(At(e.X, e.Y)) : null); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Escape) End(null); }
        protected override void OnDeactivate(EventArgs e) { base.OnDeactivate(e); End(null); }
        protected override void OnFormClosed(FormClosedEventArgs e) { done.TrySetResult(null); img.Dispose(); base.OnFormClosed(e); }
    }
}
