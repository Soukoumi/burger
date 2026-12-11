package io.github.soukoumi.burger;

import android.Manifest;
import android.app.Activity;
import android.app.NotificationManager;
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
import android.webkit.JavascriptInterface;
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
public class MainActivity extends Activity {
    static final String HOST = "appassets.androidplatform.net";
    static final String HOME = "https://" + HOST + "/index.html";
    static final String BG = "#0a0a0c";
    private WebView wv;
    private FrameLayout root;
    private View fullView;
    private WebChromeClient.CustomViewCallback fullCb;
    private ValueCallback<Uri[]> fileCb;
    private PermissionRequest pendingPerm;
    private volatile String pageUrl = "";

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        getWindow().setStatusBarColor(Color.parseColor(BG));
        getWindow().setNavigationBarColor(Color.parseColor(BG));
        setVolumeControlStream(AudioManager.STREAM_VOICE_CALL);
        root = new FrameLayout(this);
        root.setBackgroundColor(Color.parseColor(BG));
        wv = new WebView(this);
        root.addView(wv, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        setContentView(root);

        WebSettings s = wv.getSettings();
        s.setJavaScriptEnabled(true);
        s.setDomStorageEnabled(true);
        s.setMediaPlaybackRequiresUserGesture(false); // le son de l'appel démarre tout seul
        s.setUserAgentString(s.getUserAgentString() + " BurgerApp/1.0");
        wv.setBackgroundColor(Color.parseColor(BG));
        wv.addJavascriptInterface(new Bridge(), "BurgerApp");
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
                Uri u = r.getUrl();
                if (!HOST.equals(u.getHost())) return null;
                String path = u.getPath() == null || u.getPath().equals("/") ? "/index.html" : u.getPath();
                try {
                    InputStream in = getAssets().open("www" + path);
                    String mime = path.endsWith(".html") ? "text/html" : path.endsWith(".png") ? "image/png" : path.endsWith(".json") ? "application/json" : path.endsWith(".js") ? "text/javascript" : "application/octet-stream";
                    return new WebResourceResponse(mime, "UTF-8", in);
                } catch (Exception e) {
                    return new WebResourceResponse("text/plain", "UTF-8", 404, "Not Found", null, null);
                }
            }
            @Override
            public void onPageStarted(WebView v, String url, android.graphics.Bitmap f) { pageUrl = url; }
            @Override
            public void doUpdateVisitedHistory(WebView v, String url, boolean reload) { pageUrl = url; }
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

        String hash = getIntent().getStringExtra("hash");
        if (b != null) wv.restoreState(b);
        else wv.loadUrl(HOME + (hash != null ? hash : ""));

        Sched.channel(this);
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, 1);
        Sched.schedule(this);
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
        if (hash != null) wv.evaluateJavascript("location.hash=" + org.json.JSONObject.quote(hash), null);
    }
    @Override
    protected void onResume() { super.onResume(); Sched.appOpen = true; }
    @Override
    protected void onPause() { super.onPause(); Sched.appOpen = false; }

    @Override
    protected void onSaveInstanceState(Bundle b) { super.onSaveInstanceState(b); wv.saveState(b); }

    @Override
    protected void onActivityResult(int req, int res, Intent data) {
        if (req == 7 && fileCb != null) { fileCb.onReceiveValue(WebChromeClient.FileChooserParams.parseResult(res, data)); fileCb = null; return; }
        super.onActivityResult(req, res, data);
    }

    @Override
    public void onBackPressed() {
        if (fullView != null) { wv.getWebChromeClient().onHideCustomView(); return; }
        if (wv.canGoBack()) wv.goBack(); else moveTaskToBack(true); // l'appli reste prête à recevoir les appels
    }

    /** Fonctions appelées par l'interface (seulement quand c'est bien Burger qui est affiché). */
    class Bridge {
        @JavascriptInterface
        public String status() {
            if (!ours(pageUrl)) return "{}";
            int v = 1;
            try { v = getPackageManager().getPackageInfo(getPackageName(), 0).versionCode; } catch (Exception ignored) { }
            boolean n = ((NotificationManager) getSystemService(NOTIFICATION_SERVICE)).areNotificationsEnabled();
            return "{\"app\":\"android\",\"v\":" + v + ",\"notif\":" + n + "}";
        }

        @JavascriptInterface
        public void update() {
            if (!ours(pageUrl)) return;
            try { startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse("https://soukoumi.github.io/burger/download/Burger.apk"))); } catch (Exception ignored) { }
        }

        /** Connexion (gardée dans l'appli seulement) pour vérifier les nouveaux messages appli fermée. Vide = déconnecté. */
        @JavascriptInterface
        public void social(String json) {
            if (!ours(pageUrl)) return;
            android.content.SharedPreferences p = Sched.prefs(MainActivity.this);
            if (json == null || json.isEmpty()) p.edit().remove("acc").apply();
            else {
                try {
                    org.json.JSONObject n = new org.json.JSONObject(json), old = new org.json.JSONObject(p.getString("acc", "{}"));
                    if (old.optString("uid").equals(n.optString("uid")) && old.has("seen")) n.put("seen", old.get("seen"));
                    p.edit().putString("acc", n.toString()).apply();
                } catch (Exception e) { return; }
            }
            Sched.schedule(MainActivity.this);
        }

        @JavascriptInterface
        public void showNotif(String title, String text, String hash) {
            if (!ours(pageUrl)) return;
            Sched.show(MainActivity.this, 3000 + Math.abs((title + text).hashCode() % 1000), title, text, hash);
        }
    }
}
