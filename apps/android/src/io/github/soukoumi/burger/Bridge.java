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
        if (!Home.ours(url)) return "{}";
        int v = 1;
        try { v = c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionCode; } catch (Exception ignored) { }
        boolean n = ((NotificationManager) c.getSystemService(Context.NOTIFICATION_SERVICE)).areNotificationsEnabled();
        return "{\"app\":\"android\",\"v\":" + v + ",\"notif\":" + n + ",\"free\":" + free() + ",\"live\":" + Sched.prefs(c).getBoolean("live", true) + "}";
    }

    @JavascriptInterface
    public void update() {
        if (!Home.ours(url)) return;
        try { c.startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse("https://burgerchatapp.com/download/Burger.apk")).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); } catch (Exception ignored) { }
    }

    static final String[] COL = {"noir", "rouge", "orange", "jaune", "vert", "turquoise", "bleu", "violet", "rose", "blanc"};
    private static android.content.ComponentName alias(Context c, String k) { return new android.content.ComponentName(c, "io.github.soukoumi.burger." + (k.equals("noir_blanc") ? "MainActivity" : "Icone_" + k)); }
    static final int ON = android.content.pm.PackageManager.COMPONENT_ENABLED_STATE_ENABLED, OFF = android.content.pm.PackageManager.COMPONENT_ENABLED_STATE_DISABLED, KEEP = android.content.pm.PackageManager.DONT_KILL_APP;
    private static String active(Context c) {
        for (String f : COL) for (String b : COL) if (!f.equals(b) && c.getPackageManager().getComponentEnabledSetting(alias(c, f + "_" + b)) == ON) return f + "_" + b;
        return "noir_blanc";
    }

    /** Couleurs de l'icône, « fond_burger » : "" demande seulement laquelle est choisie. Elle est posée en sortant de l'appli (Android ferme la fenêtre à ce moment-là). */
    @JavascriptInterface
    public String icon(String k) {
        if (!Home.ours(url)) return "";
        String[] x = k.split("_");
        if (x.length == 2 && !x[0].equals(x[1]) && java.util.Arrays.asList(COL).containsAll(java.util.Arrays.asList(x))) Sched.prefs(c).edit().putString("ico", k).apply();
        String w = Sched.prefs(c).getString("ico", "");
        return w.isEmpty() ? active(c) : w;
    }
    static synchronized void putIcon(Context c) {
        String k = Sched.prefs(c).getString("ico", "");
        if (k.isEmpty()) return;
        String cur = active(c);
        if (!k.equals(cur)) {
            android.content.pm.PackageManager pm = c.getPackageManager();
            pm.setComponentEnabledSetting(alias(c, k), ON, KEEP); // la nouvelle d'abord : il y a toujours une icône
            pm.setComponentEnabledSetting(alias(c, cur), OFF, KEEP);
        }
        Sched.prefs(c).edit().remove("ico").apply();
    }

    /** Connexion (gardée dans l'appli seulement) pour vérifier les nouveaux messages appli fermée. Vide = déconnecté. */
    @JavascriptInterface
    public void social(String json) {
        if (!Home.ours(url)) return;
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
        if (!Home.ours(url) || hash == null || !hash.startsWith("#/c/")) return;
        ((NotificationManager) c.getSystemService(Context.NOTIFICATION_SERVICE)).cancel(Sched.chatCode(hash));
    }

    @JavascriptInterface
    public void showNotif(String title, String text, String hash) {
        if (!Home.ours(url)) return;
        boolean chat = hash != null && hash.startsWith("#/c/");
        if (chat) Sched.seen(c, hash.substring(4)); // déjà annoncé : la vérification régulière ne le redira pas
        Sched.show(c, chat ? Sched.chatCode(hash) : 3000 + Math.abs((title + text).hashCode() % 1000), title, text, hash);
    }

    /** Musique en cours dans Spotify (JSON, ou « null »). */
    @JavascriptInterface
    public String music() { return Home.ours(url) ? Music.json() : "null"; }

    /** Page cachée qui ne sert qu'à recevoir les messages. */
    @JavascriptInterface
    public boolean bg() { return hidden; }

    /** Téléphone en silencieux ou en vibreur : pas de sonnerie. */
    @JavascriptInterface
    public boolean quiet() { return ((android.media.AudioManager) c.getSystemService(Context.AUDIO_SERVICE)).getRingerMode() != android.media.AudioManager.RINGER_MODE_NORMAL; }

    /** Recevoir les messages tout de suite, appli fermée : oui ou non. */
    @JavascriptInterface
    public void live(boolean on) {
        if (!Home.ours(url)) return;
        Sched.prefs(c).edit().putBoolean("live", on).apply();
        Live.sync(c);
    }

    /** Partage d'écran pendant un appel : Android demande d'abord à la personne si elle est d'accord. Réponse à la page par BurgerShare(…). */
    @JavascriptInterface
    public void shareStart(final int h, final int fps, final int br, final boolean snd) {
        if (!Home.ours(url) || hidden || !(c instanceof Home)) return;
        ((Home) c).runOnUiThread(new Runnable() { public void run() { ((Home) c).askShare(h, fps, br, snd); } });
    }
    @JavascriptInterface
    public void shareStop() { if (Home.ours(url) && !hidden) Share.stop(); }
    /** La page a perdu le fil : une image complète, vite. */
    @JavascriptInterface
    public void shareKey() { if (Home.ours(url) && !hidden) Share.key(); }

    private boolean free() { return ((android.os.PowerManager) c.getSystemService(Context.POWER_SERVICE)).isIgnoringBatteryOptimizations(c.getPackageName()); }
    /** Question d'Android : laisser Burger travailler en arrière-plan. C'est la personne qui répond. */
    @JavascriptInterface
    public void askFree() {
        if (!Home.ours(url) || hidden || free()) return;
        try { c.startActivity(new Intent(android.provider.Settings.ACTION_REQUEST_IGNORE_BATTERY_OPTIMIZATIONS, Uri.parse("package:" + c.getPackageName())).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); } catch (Exception ignored) { }
    }
}
