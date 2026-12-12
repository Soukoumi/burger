package io.github.soukoumi.burger;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebView;
import android.webkit.WebViewClient;

/**
 * Messages reçus tout de suite, même appli fermée et écran verrouillé : ce service garde Burger connecté.
 * Tant que la fenêtre existe, c'est elle qui écoute ; sinon une page cachée prend le relais.
 */
public class Live extends Service {
    static final String CH = "live";
    static boolean window; // la fenêtre de Burger existe (devant ou en arrière-plan)
    static Live me;
    private static final Handler ui = new Handler(Looper.getMainLooper());
    private WebView wv;

    static boolean wanted(Context c) { return Sched.prefs(c).contains("acc") && Sched.prefs(c).getBoolean("live", true); }

    /** Démarre, arrête ou ajuste le service selon la situation. */
    static void sync(final Context c) {
        ui.post(new Runnable() { public void run() {
            Context a = c.getApplicationContext();
            if (!wanted(a)) { a.stopService(new Intent(a, Live.class)); return; }
            if (me != null) { me.page(); return; }
            try { a.startForegroundService(new Intent(a, Live.class)); } catch (Exception e) { android.util.Log.i("Burger", "service : " + e); } // refusé en arrière-plan : la vérification régulière reste
        } });
    }

    @Override
    public int onStartCommand(Intent i, int flags, int id) {
        me = this;
        NotificationManager nm = (NotificationManager) getSystemService(NOTIFICATION_SERVICE);
        if (nm.getNotificationChannel(CH) == null) {
            NotificationChannel ch = new NotificationChannel(CH, "Connexion", NotificationManager.IMPORTANCE_MIN);
            ch.setDescription("Garde Burger connecté pour recevoir les messages tout de suite. Tu peux cacher cette notification.");
            ch.setShowBadge(false);
            ch.setLockscreenVisibility(Notification.VISIBILITY_SECRET);
            nm.createNotificationChannel(ch);
        }
        Notification n = new Notification.Builder(this, CH).setSmallIcon(R.drawable.ic_notif).setColor(0xFFFF4757)
                .setContentTitle("Burger reçoit tes messages").setVisibility(Notification.VISIBILITY_SECRET).setOngoing(true)
                .setContentIntent(PendingIntent.getActivity(this, 1, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE)).build();
        try {
            if (Build.VERSION.SDK_INT >= 34) startForeground(1, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_REMOTE_MESSAGING);
            else startForeground(1, n);
        } catch (Exception e) { android.util.Log.i("Burger", "service : " + e); stopSelf(); return START_NOT_STICKY; }
        if (!wanted(this)) { stopSelf(); return START_NOT_STICKY; }
        page();
        return START_STICKY;
    }

    private void page() {
        if (window) { drop(); return; }
        if (wv != null) return;
        try {
            final WebView w = wv = new WebView(this);
            final Bridge b = new Bridge(this, true);
            Music.page = w; Music.start(this);
            MainActivity.settings(w);
            w.addJavascriptInterface(b, "BurgerApp");
            w.setWebViewClient(new WebViewClient() {
                @Override public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) { return !MainActivity.ours(r.getUrl().toString()); }
                @Override public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest r) { return MainActivity.asset(Live.this, r); }
                @Override public void onPageStarted(WebView v, String url, android.graphics.Bitmap f) { b.url = url; }
                @Override public boolean onRenderProcessGone(WebView v, RenderProcessGoneDetail d) { // mémoire reprise par le téléphone : on recommence un peu plus tard
                    drop();
                    ui.postDelayed(new Runnable() { public void run() { if (me == Live.this) page(); } }, 30000);
                    return true;
                }
            });
            w.loadUrl(MainActivity.HOME);
        } catch (Exception e) { wv = null; android.util.Log.i("Burger", "page cachée : " + e); }
    }
    private void drop() { if (wv != null) { WebView w = wv; wv = null; if (Music.page == w) Music.page = null; w.destroy(); } }

    @Override public void onDestroy() { drop(); if (me == this) me = null; super.onDestroy(); }
    @Override public IBinder onBind(Intent i) { return null; }
}
