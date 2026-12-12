// Musique en cours dans Spotify, lue dans le lecteur de Windows (celui qui s'affiche avec le volume). Les autres applis ne sont pas regardées.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using Windows.Media.Control;

namespace Burger
{
    static class Music
    {
        static GlobalSystemMediaTransportControlsSessionManager mgr;

        // appelé hors du fil de la fenêtre : on peut attendre la réponse de Windows sur place
        static T Wait<T>(Windows.Foundation.IAsyncOperation<T> o)
        {
            for (int n = 0; o.Status == Windows.Foundation.AsyncStatus.Started; n++)
            {
                if (n > 300) { o.Cancel(); throw new TimeoutException(); }
                Thread.Sleep(10);
            }
            return o.GetResults();
        }

        /// <summary>{n: titre, a: artiste, p: position, d: durée (ms), i: pochette PNG si demandée}, ou null si rien ne joue.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static object Now(string known)
        {
            if (mgr == null) mgr = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
            foreach (GlobalSystemMediaTransportControlsSession s in mgr.GetSessions())
            {
                if ((s.SourceAppUserModelId ?? "").IndexOf("spotify", StringComparison.OrdinalIgnoreCase) < 0) continue;
                GlobalSystemMediaTransportControlsSessionPlaybackInfo info = s.GetPlaybackInfo();
                if (info == null || info.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing) continue;
                GlobalSystemMediaTransportControlsSessionMediaProperties m = Wait(s.TryGetMediaPropertiesAsync());
                if (m == null || string.IsNullOrEmpty(m.Title) || string.IsNullOrEmpty(m.Artist)) continue; // sans artiste : une pub
                GlobalSystemMediaTransportControlsSessionTimelineProperties t = s.GetTimelineProperties();
                double d = 0, p = 0;
                if (t != null)
                {
                    d = (t.EndTime - t.StartTime).TotalMilliseconds;
                    p = t.Position.TotalMilliseconds;
                    double since = (DateTimeOffset.UtcNow - t.LastUpdatedTime).TotalMilliseconds;
                    if (since > 0 && since < 12 * 3600e3) p += since;
                    if (d > 0) p = Math.Min(p, d);
                }
                string i = "";
                if (known != m.Title + "\n" + m.Artist && m.Thumbnail != null) try { i = Cover(m.Thumbnail); } catch { }
                return new Dictionary<string, object> { { "n", m.Title }, { "a", m.Artist }, { "p", (long)Math.Max(0, p) }, { "d", (long)Math.Max(0, d) }, { "i", i } };
            }
            return null;
        }

        static string Cover(Windows.Storage.Streams.IRandomAccessStreamReference r)
        {
            byte[] all;
            using (Windows.Storage.Streams.IRandomAccessStreamWithContentType w = Wait(r.OpenReadAsync()))
            {
                if (w.Size == 0 || w.Size > 8000000) return "";
                using (Windows.Storage.Streams.DataReader d = new Windows.Storage.Streams.DataReader(w))
                {
                    all = new byte[Wait(d.LoadAsync((uint)w.Size))];
                    d.ReadBytes(all);
                }
            }
            using (MemoryStream st = new MemoryStream(all))
            {
                using (Image im = Image.FromStream(st))
                using (Bitmap b = new Bitmap(96, 96))
                using (MemoryStream o = new MemoryStream())
                {
                    int k = Math.Min(im.Width, im.Height);
                    using (Graphics g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(im, new Rectangle(0, 0, 96, 96), new Rectangle((im.Width - k) / 2, (im.Height - k) / 2, k, k), GraphicsUnit.Pixel);
                    }
                    b.Save(o, System.Drawing.Imaging.ImageFormat.Png);
                    return Convert.ToBase64String(o.ToArray());
                }
            }
        }
    }
}
