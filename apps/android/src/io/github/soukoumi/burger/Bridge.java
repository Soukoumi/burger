package io.github.soukoumi.burger;

import android.app.NotificationManager;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.webkit.JavascriptInterface;

/** Fonctions appelées par l'interface (seulement quand c'est bien Burger qui est affiché). */
class Bridge {
    private final Context c;
    private final boolean hidden; // page cachée du service
    volatile String url = "";
    Bridge(Context c, boolean hidden) { this.c = c; this.hidden = hidden; }

    @JavascriptInterface
    public String status() {
        if (!MainActivity.ours(url)) return "{}";
        int v = 1;
        try { v = c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionCode; } catch (Exception ignored) { }
        boolean n = ((NotificationManager) c.getSystemService(Context.NOTIFICATION_SERVICE)).areNotificationsEnabled();
        return "{\"app\":\"android\",\"v\":" + v + ",\"notif\":" + n + ",\"free\":" + free() + ",\"live\":" + Sched.prefs(c).getBoolean("live", true) + "}";
    }

    @JavascriptInterface
    public void update() {
        if (!MainActivity.ours(url)) return;
        try { c.startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse("https://soukoumi.github.io/burger/download/Burger.apk")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); } catch (Exception ignored) { }
    }

    /** Connexion (gardée dans l'appli seulement) pour vérifier les nouveaux messages appli fermée. Vide = déconnecté. */
    @JavascriptInterface
    public void social(String json) {
        if (!MainActivity.ours(url)) return;
        android.content.SharedPreferences p = Sched.prefs(c);
        if (json == null || json.isEmpty()) p.edit().remove("acc").apply();
        else {
            try {
                org.json.JSONObject n = new org.json.JSONObject(json), old = new org.json.JSONObject(p.getString("acc", "{}"));
                if (old.optString("uid").equals(n.optString("uid")) && old.has("seen")) n.put("seen", old.get("seen"));
                p.edit().putString("acc", n.toString()).apply();
            } catch (Exception e) { return; }
        }
        Sched.schedule(c);
        Live.sync(c);
    }

    /** Discussion lue : sa notification s'enlève. */
    @JavascriptInterface
    public void clearNotif(String hash) {
        if (!MainActivity.ours(url) || hash == null || !hash.startsWith("#/c/")) return;
        ((NotificationManager) c.getSystemService(Context.NOTIFICATION_SERVICE)).cancel(Sched.chatCode(hash));
    }

    @JavascriptInterface
    public void showNotif(String title, String text, String hash) {
        if (!MainActivity.ours(url)) return;
        boolean chat = hash != null && hash.startsWith("#/c/");
        if (chat) Sched.seen(c, hash.substring(4)); // déjà annoncé : la vérification régulière ne le redira pas
        Sched.show(c, chat ? Sched.chatCode(hash) : 3000 + Math.abs((title + text).hashCode() % 1000), title, text, hash);
    }

    /** Musique en cours dans Spotify (JSON, ou « null »). */
    @JavascriptInterface
    public String music() { return MainActivity.ours(url) ? Music.json() : "null"; }

    /** Page cachée qui ne sert qu'à recevoir les messages. */
    @JavascriptInterface
    public boolean bg() { return hidden; }

    /** Téléphone en silencieux ou en vibreur : pas de sonnerie. */
    @JavascriptInterface
    public boolean quiet() { return ((android.media.AudioManager) c.getSystemService(Context.AUDIO_SERVICE)).getRingerMode() != android.media.AudioManager.RINGER_MODE_NORMAL; }

    /** Recevoir les messages tout de suite, appli fermée : oui ou non. */
    @JavascriptInterface
    public void live(boolean on) {
        if (!MainActivity.ours(url)) return;
        Sched.prefs(c).edit().putBoolean("live", on).apply();
        Live.sync(c);
    }

    private boolean free() { return ((android.os.PowerManager) c.getSystemService(Context.POWER_SERVICE)).isIgnoringBatteryOptimizations(c.getPackageName()); }
    /** Question d'Android : laisser Burger travailler en arrière-plan. C'est la personne qui répond. */
    @JavascriptInterface
    public void askFree() {
        if (!MainActivity.ours(url) || hidden || free()) return;
        try { c.startActivity(new Intent(android.provider.Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + c.getPackageName())).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); } catch (Exception ignored) { }
    }
}
