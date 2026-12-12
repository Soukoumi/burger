package io.github.soukoumi.burger;

import android.app.AlarmManager;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;

/** Appli fermée : vérifie toutes les 15 min s'il y a des messages non lus, et les notifie (une fois chacun). */
final class Sched {
    static final String CHANNEL = "messages3"; // un canal ne peut plus changer une fois créé : nouveau nom pour le son de Burger, puis pour l'écran verrouillé
    static final String CHECK = "io.github.soukoumi.burger.CHECK";
    static final long CHECK_MS = 15L * 60 * 1000;
    static volatile boolean appOpen; // appli ouverte : c'est l'interface qui notifie

    static SharedPreferences prefs(Context c) { return c.getSharedPreferences("burger", Context.MODE_PRIVATE); }

    static void schedule(Context c) {
        AlarmManager am = (AlarmManager) c.getSystemService(Context.ALARM_SERVICE);
        PendingIntent pi = PendingIntent.getBroadcast(c, 7, new Intent(c, CheckReceiver.class).setAction(CHECK),
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        if (!prefs(c).contains("acc")) { am.cancel(pi); return; }
        am.setAndAllowWhileIdle(AlarmManager.RTC_WAKEUP, System.currentTimeMillis() + CHECK_MS, pi);
    }

    static long num(JSONObject f, String k) {
        JSONObject v = f == null ? null : f.optJSONObject(k);
        if (v == null) return 0;
        if (v.has("integerValue")) return Long.parseLong(v.optString("integerValue", "0"));
        return (long) v.optDouble("doubleValue", 0);
    }
    static String str(JSONObject f, String k) {
        JSONObject v = f == null ? null : f.optJSONObject(k);
        return v == null ? "" : v.optString("stringValue", "");
    }
    static JSONObject map(JSONObject f, String k) {
        JSONObject v = f == null ? null : f.optJSONObject(k);
        JSONObject mv = v == null ? null : v.optJSONObject("mapValue");
        return mv == null ? null : mv.optJSONObject("fields");
    }

    static void check(Context c) throws Exception {
        schedule(c);
        if (appOpen) return;
        SharedPreferences p = prefs(c);
        String raw = p.getString("acc", "");
        if (raw.isEmpty()) return;
        JSONObject s = new JSONObject(raw);
        // jeton de connexion -> jeton d'accès d'une heure (seulement auprès de Google)
        JSONObject t = new JSONObject(http("POST", "https://securetoken.googleapis.com/v1/token?key=" + s.getString("k"), "application/x-www-form-urlencoded",
                "grant_type=refresh_token&refresh_token=" + java.net.URLEncoder.encode(s.getString("rt"), "UTF-8"), null));
        if (t.has("refresh_token")) s.put("rt", t.getString("refresh_token"));
        String uid = s.getString("uid"), tok = t.getString("id_token");
        String base = "https://firestore.googleapis.com/v1/projects/" + s.getString("p") + "/databases/(default)/documents";
        String q = "{\"structuredQuery\":{\"from\":[{\"collectionId\":\"chats\"}],\"where\":{\"fieldFilter\":{\"field\":{\"fieldPath\":\"m\"},\"op\":\"ARRAY_CONTAINS\",\"value\":{\"stringValue\":" + JSONObject.quote(uid) + "}}}}}";
        JSONArray res = new JSONArray(http("POST", base + ":runQuery", "application/json", q, tok));
        JSONObject seen = s.optJSONObject("seen");
        if (seen == null) seen = new JSONObject();
        for (int i = 0; i < res.length(); i++) {
            JSONObject doc = res.getJSONObject(i).optJSONObject("document");
            if (doc == null) continue;
            String name = doc.getString("name"), cid = name.substring(name.lastIndexOf('/') + 1);
            JSONObject f = doc.optJSONObject("fields"), last = map(f, "last"), read = map(f, "read");
            if (last == null) continue;
            String by = str(last, "by");
            long at = num(last, "at");
            if (by.isEmpty() || by.equals(uid) || at <= num(read, uid) || at <= seen.optLong(cid, 0)) continue;
            String who = "Nouveau message";
            try { who = str(new JSONObject(http("GET", base + "/users/" + by, null, null, tok)).optJSONObject("fields"), "name"); } catch (Exception ignored) { }
            if ("group".equals(str(f, "type"))) who = who + " · " + (str(f, "name").isEmpty() ? "Groupe" : str(f, "name"));
            String txt = str(last, "t");
            if (s.optBoolean("hide")) txt = ""; // la personne ne veut pas montrer le texte
            show(c, chatCode("#/c/" + cid), who, txt.isEmpty() ? "Nouveau message" : txt, "#/c/" + cid);
            seen.put(cid, at);
        }
        s.put("seen", seen);
        if (p.contains("acc")) p.edit().putString("acc", s.toString()).apply();
    }

    static String http(String method, String url, String type, String body, String bearer) throws Exception {
        HttpURLConnection h = (HttpURLConnection) new URL(url).openConnection();
        h.setRequestMethod(method);
        h.setConnectTimeout(20000);
        h.setReadTimeout(30000);
        if (bearer != null) h.setRequestProperty("Authorization", "Bearer " + bearer);
        if (body != null) {
            h.setDoOutput(true);
            h.setRequestProperty("Content-Type", type);
            OutputStream o = h.getOutputStream();
            o.write(body.getBytes("UTF-8"));
            o.close();
        }
        if (h.getResponseCode() != 200) throw new Exception("HTTP " + h.getResponseCode());
        InputStream in = h.getInputStream();
        ByteArrayOutputStream b = new ByteArrayOutputStream();
        byte[] buf = new byte[8192];
        int n;
        while ((n = in.read(buf)) > 0) b.write(buf, 0, n);
        in.close();
        return b.toString("UTF-8");
    }

    /** Discussion déjà annoncée jusqu'à maintenant. */
    static synchronized void seen(Context c, String cid) {
        try {
            SharedPreferences p = prefs(c);
            JSONObject s = new JSONObject(p.getString("acc", ""));
            JSONObject o = s.optJSONObject("seen");
            if (o == null) s.put("seen", o = new JSONObject());
            o.put(cid, System.currentTimeMillis());
            p.edit().putString("acc", s.toString()).apply();
        } catch (Exception ignored) { }
    }

    /** Une seule notification par discussion : elle peut être retirée quand la discussion est lue. */
    static int chatCode(String hash) { return 5000 + (hash.hashCode() & 0xffff); }

    static void channel(Context c) {
        NotificationManager nm = (NotificationManager) c.getSystemService(Context.NOTIFICATION_SERVICE);
        if (nm.getNotificationChannel(CHANNEL) == null) {
            NotificationChannel ch = new NotificationChannel(CHANNEL, "Messages et appels", NotificationManager.IMPORTANCE_HIGH);
            ch.setDescription("Nouveaux messages, demandes d'amis et appels");
            ch.setSound(android.net.Uri.parse("android.resource://" + c.getPackageName() + "/" + R.raw.burger),
                    new android.media.AudioAttributes.Builder().setUsage(android.media.AudioAttributes.USAGE_NOTIFICATION)
                            .setContentType(android.media.AudioAttributes.CONTENT_TYPE_SONIFICATION).build());
            ch.setLockscreenVisibility(Notification.VISIBILITY_PUBLIC); // visible sur l'écran verrouillé
            ch.enableVibration(true);
            ch.enableLights(true);
            nm.createNotificationChannel(ch);
            nm.deleteNotificationChannel("messages");
            nm.deleteNotificationChannel("messages2");
        }
    }

    static void show(Context c, int code, String title, String text, String hash) {
        channel(c);
        Intent open = new Intent(c, MainActivity.class).putExtra("hash", hash).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent pi = PendingIntent.getActivity(c, code, open, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        Notification n = new Notification.Builder(c, CHANNEL)
                .setSmallIcon(R.drawable.ic_notif)
                .setColor(0xFFFF4757)
                .setContentTitle(title)
                .setContentText(text)
                .setStyle(new Notification.BigTextStyle().bigText(text))
                .setContentIntent(pi)
                .setAutoCancel(true)
                .setVisibility(Notification.VISIBILITY_PUBLIC)
                .setCategory(Notification.CATEGORY_MESSAGE)
                .setShowWhen(true)
                .build();
        ((NotificationManager) c.getSystemService(Context.NOTIFICATION_SERVICE)).notify(code, n);
    }
}
