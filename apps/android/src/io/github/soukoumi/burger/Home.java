package io.github.soukoumi.burger;

import android.Manifest;
import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.media.AudioManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.view.View;
import android.view.ViewGroup;
import android.webkit.PermissionRequest;
import android.webkit.ValueCallback;
import android.webkit.WebChromeClient;
import android.webkit.WebResourceRequest;
import android.webkit.WebResourceResponse;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.widget.FrameLayout;

import java.io.InputStream;
import java.util.ArrayList;
import java.util.List;

/** L'interface de Burger est embarquée dans l'appli (assets/www), servie sur https://appassets.androidplatform.net/. */
public class Home extends Activity {
    static final String HOST = "appassets.androidplatform.net";
    static final String HOME = "https://" + HOST + "/index.html";
    static final String BG = "#0a0a0c";
    private WebView wv;
    private FrameLayout root;
    private View fullView;
    private WebChromeClient.CustomViewCallback fullCb;
    private ValueCallback<Uri[]> fileCb;
    private PermissionRequest pendingPerm;
    private final Bridge bridge = new Bridge(this, false);

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().setStatusBarColor(Color.parseColor(BG));
        getWindow().setNavigationBarColor(Color.parseColor(BG));
        setVolumeControlStream(AudioManager.STREAM_MUSIC);
        root = new FrameLayout(this);
        root.setBackgroundColor(Color.parseColor(BG));
        wv = new WebView(this);
        root.addView(wv, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        setContentView(root);

        Live.window = true; // la fenêtre écoute : la page cachée n'est plus utile
        Music.page = wv; Music.start(this);
        settings(wv);
        wv.setBackgroundColor(Color.parseColor(BG));
        wv.addJavascriptInterface(bridge, "BurgerApp");
        wv.setWebViewClient(new WebViewClient() {
            @Override
            public boolean shouldOverrideUrlLoading(WebView v, WebResourceRequest r) {
                Uri u = r.getUrl();
                if (ours(u.toString())) return false;
                if (!r.isForMainFrame()) return false;
                try { startActivity(new Intent(Intent.ACTION_VIEW, u)); } catch (ActivityNotFoundException ignored) { }
                return true; // liens externes : dans le navigateur
            }
            @Override
            public WebResourceResponse shouldInterceptRequest(WebView v, WebResourceRequest r) {
                return asset(Home.this, r);
            }
            @Override
            public void onPageStarted(WebView v, String url, android.graphics.Bitmap f) { bridge.url = url; }
            @Override
            public void onPageCommitVisible(WebView v, String url) { hideSplash(300); loaded = true; if (startHash != null && opened) { goHash(startHash); startHash = null; } }
            @Override
            public void doUpdateVisitedHistory(WebView v, String url, boolean reload) { bridge.url = url; }
        });
        wv.setWebChromeClient(new WebChromeClient() {
            @Override
            public void onShowCustomView(View view, CustomViewCallback cb) { // vidéo en plein écran
                if (fullView != null) { cb.onCustomViewHidden(); return; }
                fullView = view; fullCb = cb;
                root.addView(view, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
                wv.setVisibility(View.GONE);
            }
            @Override
            public void onHideCustomView() {
                if (fullView == null) return;
                root.removeView(fullView); fullView = null;
                wv.setVisibility(View.VISIBLE);
                if (fullCb != null) fullCb.onCustomViewHidden();
            }
            @Override
            public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> cb, FileChooserParams p) { // photos, vidéos, sons
                if (fileCb != null) fileCb.onReceiveValue(null);
                fileCb = cb;
                try { startActivityForResult(p.createIntent(), 7); }
                catch (ActivityNotFoundException e) { fileCb = null; return false; }
                return true;
            }
            @Override
            public boolean onConsoleMessage(android.webkit.ConsoleMessage m) { // erreurs de la page : visibles dans le journal du téléphone
                if (m.messageLevel() == android.webkit.ConsoleMessage.MessageLevel.ERROR) android.util.Log.e("Burger", m.message() + " (ligne " + m.lineNumber() + ")");
                return true;
            }
            @Override
            public void onPermissionRequest(final PermissionRequest r) { // micro et caméra pour les appels
                runOnUiThread(new Runnable() { public void run() { askMedia(r); } });
            }
        });

        // rouverte depuis les applis récentes : l'ancienne notification ne compte plus
        if ((getIntent().getFlags() & Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY) == 0 && b == null) startHash = getIntent().getStringExtra("hash");
        if (b != null) { opened = true; wv.restoreState(b); }
        else openWithUpdate();

        Sched.channel(this);
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 1);
        Sched.schedule(this);
        Live.sync(this);
    }

    private String startHash;
    private boolean opened;
    private Splash splash;

    /** L'écran de chargement reste jusqu'à ce que la page soit prête, puis s'efface en fondu. */
    private void hideSplash(long delay) {
        final Splash sp = splash;
        if (sp == null || !opened) return;
        root.postDelayed(new Runnable() { public void run() {
            if (splash != sp) return;
            splash = null;
            sp.animate().alpha(0).setDuration(250).withEndAction(new Runnable() { public void run() { root.removeView(sp); } });
        } }, delay);
    }

    /** Écran de chargement (le burger se fait manger) pendant la mise à jour automatique, puis l'interface. */
    private void openWithUpdate() {
        final Splash sp = splash = new Splash(this);
        root.addView(sp, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        final android.content.Context app = getApplicationContext();
        new Thread(new Runnable() { public void run() {
            UiUpdate.run(app, new Runnable() { public void run() { sp.say("Mise à jour…"); } });
            final long left = sp.drawn == 0 ? 1100 : Math.max(0, 1100 - (System.currentTimeMillis() - sp.drawn));
            root.postDelayed(new Runnable() { public void run() {
                if (isFinishing() || isDestroyed()) return;
                opened = true;
                wv.loadUrl(HOME + (startHash != null ? startHash : "")); startHash = null;
                hideSplash(9000); // au pire, si la page ne finit pas de charger
            } }, left);
        } }).start();
    }

    /** Le burger de l'icône, mangé bouchée par bouchée. */
    static class Splash extends View {
        private final android.graphics.Paint p = new android.graphics.Paint(3), bg = new android.graphics.Paint(1);
        private final android.graphics.Bitmap img;
        private final long t0 = System.currentTimeMillis();
        volatile long drawn; // premier affichage réel
        private volatile String msg = "Recherche de mises à jour…";
        Splash(android.content.Context c) {
            super(c);
            setBackgroundColor(Color.parseColor(BG)); bg.setColor(Color.parseColor(BG)); setClickable(true);
            android.graphics.Bitmap i = null;
            try (InputStream in = c.getAssets().open("www/icon-512.png")) { i = android.graphics.BitmapFactory.decodeStream(in); } catch (Exception ignored) { }
            img = i;
        }
        void say(String s) { msg = s; postInvalidate(); }
        @Override
        protected void onDraw(android.graphics.Canvas g) {
            if (drawn == 0) drawn = System.currentTimeMillis();
            float d = getResources().getDisplayMetrics().density, s = 190 * d, x = (getWidth() - s) / 2, y = getHeight() / 2f - s * .65f;
            if (img != null) g.drawBitmap(img, null, new android.graphics.RectF(x, y, x + s, y + s), p);
            // une vraie bouchée à la fois, de droite à gauche : bord dentelé net, et quelques miettes qui tombent
            int f = (int) ((System.currentTimeMillis() - t0) / 50 % 44), k = Math.min(5, f / 7), since = f - k * 7;
            if (k > 0) {
                float edge = x + s * (.86f - k * .14f), r = s * .085f;
                g.drawRect(edge, y, x + s + 1, y + s, bg);
                for (int i = 0; i < 5; i++) g.drawCircle(edge + r * .25f, y + s * (.20f + i * .145f), r, bg);
                p.setColor(0xffffffff);
                if (k < 5 && since < 6) for (int i = 0; i < 4; i++)
                    g.drawCircle(edge + (8 + i * 9 + since * 1.5f) * d, y + s * (.42f + i % 3 * .08f) + since * (5 + i * 2) * d, (2.2f + i % 2 * 1.3f) * d, p);
            }
            p.setColor(0xffbebec8); p.setTextSize(15 * d); p.setTextAlign(android.graphics.Paint.Align.CENTER); p.setFakeBoldText(true);
            g.drawText(msg, getWidth() / 2f, y + s + 34 * d, p);
            p.setColor(0xffffffff);
            postInvalidateDelayed(40);
        }
    }

    static void settings(WebView w) {
        WebSettings s = w.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setMediaPlaybackRequiresUserGesture(false); // le son de l'appel démarre tout seul
        s.setUserAgentString(s.getUserAgentString() + " BurgerApp/1.0");
    }
    /** Fichiers de l'interface, pris dans l'appli. */
    static WebResourceResponse asset(android.content.Context c, WebResourceRequest r) {
        Uri u = r.getUrl();
        if (!HOST.equals(u.getHost())) return null;
        if ("/_partage".equals(u.getPath())) return Share.take(u.getQueryParameter("k"));
        String path = u.getPath() == null || u.getPath().equals("/") ? "/index.html" : u.getPath();
        try {
            InputStream in = path.equals("/index.html") && UiUpdate.useDownloaded(c)
                ? new java.io.FileInputStream(UiUpdate.file(c)) : c.getAssets().open("www" + path);
            String mime = path.endsWith(".html") ? "text/html" : path.endsWith(".png") ? "image/png" : path.endsWith(".json") ? "application/json" : path.endsWith(".js") ? "text/javascript" : "application/octet-stream";
            return new WebResourceResponse(mime, "UTF-8", in);
        } catch (Exception e) {
            return new WebResourceResponse("text/plain", "UTF-8", 404, "Not Found", null, null);
        }
    }

    static boolean ours(String u) { return u != null && u.startsWith("https://" + HOST + "/"); }

    private void askMedia(PermissionRequest r) {
        if (!ours(r.getOrigin().toString() + "/") && !ours(r.getOrigin().toString())) { r.deny(); return; }
        List<String> need = new ArrayList<>();
        for (String res : r.getResources()) {
            if (res.equals(PermissionRequest.RESOURCE_AUDIO_CAPTURE) && checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) need.add(Manifest.permission.RECORD_AUDIO);
            if (res.equals(PermissionRequest.RESOURCE_VIDEO_CAPTURE) && checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) need.add(Manifest.permission.CAMERA);
        }
        if (need.isEmpty()) { grantMedia(r); return; }
        if (pendingPerm != null) pendingPerm.deny();
        pendingPerm = r;
        requestPermissions(need.toArray(new String[0]), 2);
    }
    private void grantMedia(PermissionRequest r) {
        List<String> ok = new ArrayList<>();
        for (String res : r.getResources()) {
            if (res.equals(PermissionRequest.RESOURCE_AUDIO_CAPTURE) && checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) ok.add(res);
            if (res.equals(PermissionRequest.RESOURCE_VIDEO_CAPTURE) && checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) ok.add(res);
        }
        if (ok.isEmpty()) r.deny(); else r.grant(ok.toArray(new String[0]));
    }
    @Override
    public void onRequestPermissionsResult(int code, String[] perms, int[] res) {
        if (code == 2 && pendingPerm != null) { grantMedia(pendingPerm); pendingPerm = null; }
    }

    @Override
    protected void onNewIntent(Intent i) {
        super.onNewIntent(i);
        String hash = i.getStringExtra("hash");
        if (hash == null || hash.isEmpty()) return;
        if (!opened || !loaded) startHash = hash; // Android avait fermé l'appli : la discussion s'ouvre dès que la page est là
        else goHash(hash);
    }
    private boolean loaded;
    private void goHash(String hash) { wv.evaluateJavascript("location.hash=" + org.json.JSONObject.quote(hash), null); }
    /** Boutons de volume : le son normal du téléphone ; celui des appels seulement pendant un appel (ou quand le micro sert). */
    @Override
    public boolean dispatchKeyEvent(android.view.KeyEvent e) {
        if (e.getKeyCode() == android.view.KeyEvent.KEYCODE_VOLUME_UP || e.getKeyCode() == android.view.KeyEvent.KEYCODE_VOLUME_DOWN) {
            int m = ((AudioManager) getSystemService(AUDIO_SERVICE)).getMode();
            setVolumeControlStream(m == AudioManager.MODE_IN_COMMUNICATION || m == AudioManager.MODE_IN_CALL ? AudioManager.STREAM_VOICE_CALL : AudioManager.STREAM_MUSIC);
        }
        return super.dispatchKeyEvent(e);
    }

    @Override
    protected void onResume() { super.onResume(); Sched.appOpen = true; }
    @Override
    protected void onPause() { super.onPause(); Sched.appOpen = false; }

    /** Nouvelle couleur d'icône : posée quand on sort de l'appli, sauf pendant un appel, un choix de photo ou si l'écran s'éteint. */
    @Override
    protected void onStop() {
        super.onStop();
        if (fileCb != null || pendingPerm != null || asking || Share.me != null || isChangingConfigurations()) return;
        if (((AudioManager) getSystemService(AUDIO_SERVICE)).getMode() != AudioManager.MODE_NORMAL) return;
        if (!((android.os.PowerManager) getSystemService(POWER_SERVICE)).isInteractive()) return;
        Bridge.putIcon(getApplicationContext());
    }

    @Override
    protected void onDestroy() { super.onDestroy(); if (isFinishing() || !isChangingConfigurations()) { Live.window = false; Share.stop(); if (Music.page == wv) Music.page = null; wv.destroy(); Live.sync(this); } }

    @Override
    protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); wv.saveState(b); }

    @Override
    protected void onActivityResult(int req, int res, Intent data) {
        if (req == 7 && fileCb != null) { fileCb.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(res, data)); fileCb = null; return; }
        if (req == 8) {
            asking = false;
            if (res != RESULT_OK || data == null) { shared("{\"no\":1}"); return; }
            Share.home = this;
            try { startForegroundService(new Intent(this, Share.class).putExtra("ok", data).putExtra("h", shH).putExtra("fps", shF).putExtra("br", shB).putExtra("snd", shS)); }
            catch (Exception e) { android.util.Log.i("Burger", "partage : " + e); shared("{}"); }
            return;
        }
        super.onActivityResult(req, res, data);
    }

    // ---- partage d'écran
    private boolean asking, shS;
    private int shH, shF, shB;
    void askShare(int h, int fps, int br, boolean snd) {
        if (asking) return;
        Share.stop();
        shH = Math.max(360, Math.min(1080, h)); shF = Math.max(10, Math.min(60, fps)); shB = Math.max(500000, Math.min(12000000, br)); shS = snd;
        android.media.projection.MediaProjectionManager m = (android.media.projection.MediaProjectionManager) getSystemService(MEDIA_PROJECTION_SERVICE);
        try { asking = true; // toujours tout l'écran : Android 14 et plus proposait sinon de choisir une seule appli
            startActivityForResult(Build.VERSION.SDK_INT >= 34 ? m.createScreenCaptureIntent(android.media.projection.MediaProjectionConfig.createConfigForDefaultDisplay()) : m.createScreenCaptureIntent(), 8); }
        catch (Exception e) { asking = false; shared("{}"); }
    }
    /** Réponse à la page : {"k":clé,"snd":son} si ça marche, {"no":1} si la personne a refusé, {} sinon. */
    void shared(final String json) { runOnUiThread(new Runnable() { public void run() { if (!isDestroyed()) wv.evaluateJavascript("window.BurgerShare&&BurgerShare(" + json + ")", null); } }); }

    @Override
    public void onBackPressed() {
        if (fullView != null) { wv.getWebChromeClient().onHideCustomView(); return; }
        if (wv.canGoBack()) wv.goBack(); else moveTaskToBack(true); // l'appli reste prête à recevoir les appels
    }
}
