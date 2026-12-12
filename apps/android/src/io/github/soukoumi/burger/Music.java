package io.github.soukoumi.burger;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.webkit.WebView;

/**
 * Musique en cours dans Spotify. Spotify l'annonce lui-même aux applis du téléphone si la personne a activé
 * « Device Broadcast Status » dans ses réglages : aucune autorisation ni connexion à Spotify n'est demandée.
 */
class Music extends BroadcastReceiver {
    private static final String P = "com.spotify.music.";
    private static Music me;
    private static String track = "", artist = "";
    private static long len, pos, at;
    private static Boolean playing;
    static WebView page; // la page de Burger qui écoute en ce moment

    static synchronized void start(Context c) {
        if (me != null) return;
        Context a = c.getApplicationContext();
        me = new Music();
        for (String k : new String[]{"metadatachanged", "playbackstatechanged"}) {
            IntentFilter f = new IntentFilter(P + k);
            Intent last = Build.VERSION.SDK_INT >= 33 ? a.registerReceiver(me, f, Context.RECEIVER_EXPORTED) : a.registerReceiver(me, f);
            if (last != null) take(last);
        }
    }

    @Override public void onReceive(Context c, Intent i) {
        take(i);
        new Handler(Looper.getMainLooper()).post(new Runnable() { public void run() { if (page != null) page.evaluateJavascript("window.musIn&&musIn()", null); } });
    }

    private static synchronized void take(Intent i) {
        try {
            long t = i.getLongExtra("timeSent", System.currentTimeMillis());
            if ((P + "metadatachanged").equals(i.getAction())) {
                String n = i.getStringExtra("track"), a = i.getStringExtra("artist");
                track = n == null ? "" : n; artist = a == null ? "" : a;
                long l = i.getIntExtra("length", 0);
                len = l < 10000 ? l * 1000 : l; // secondes ou millisecondes selon la version de Spotify
                pos = 0; at = t;
                if (playing == null) playing = true;
            } else {
                playing = i.getBooleanExtra("playing", false);
                pos = i.getIntExtra("playbackPosition", 0); at = t;
            }
        } catch (Exception ignored) { }
    }

    /** {n, a, p, d} comme sur PC, ou « null » si rien ne joue. */
    static synchronized String json() {
        try {
            if (playing == null || !playing || track.isEmpty() || artist.isEmpty()) return "null";
            long p = pos + Math.max(0, System.currentTimeMillis() - at);
            if (len > 0 && p > len + 15000) return "null"; // terminé, et plus de nouvelles
            return new org.json.JSONObject().put("n", track).put("a", artist).put("p", p).put("d", len).put("i", "").toString();
        } catch (Exception e) { return "null"; }
    }
}
