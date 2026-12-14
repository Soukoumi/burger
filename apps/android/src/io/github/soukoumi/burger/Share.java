package io.github.soukoumi.burger;

import android.Manifest;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ServiceInfo;
import android.content.res.Configuration;
import android.graphics.Point;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.AudioAttributes;
import android.media.AudioFormat;
import android.media.AudioPlaybackCaptureConfiguration;
import android.media.AudioRecord;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.IBinder;
import android.view.Display;
import android.view.Surface;
import android.webkit.WebResourceResponse;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.util.ArrayDeque;
import java.util.Collections;

/**
 * Partage d'écran pendant un appel. L'écran est filmé et compressé (H.264) par le téléphone, avec le son des autres applis (Android 10 et plus, jamais celui de Burger).
 * Les morceaux attendent dans une file ; la page vient les chercher à l'adresse /_partage, avec une clé qui change à chaque partage.
 * Morceau : type (1 image complète, 2 suite, 3 son), taille sur 4 octets, contenu.
 */
public class Share extends Service {
    static volatile Share me;
    static volatile Home home;
    private static final ArrayDeque<byte[]> Q = new ArrayDeque<>();
    private static int size;
    private static volatile String key = "";

    private MediaProjection mp;
    private VirtualDisplay vd;
    private MediaCodec enc;
    private Surface in;
    private AudioRecord rec;
    private HandlerThread th;
    private Handler ui;
    private byte[] csd = new byte[0];
    private int w, h, side, fps, br, sw, sh;
    private volatile boolean end;
    private boolean wait; // file trop pleine : on attend la prochaine image complète
    private boolean one; // une seule appli partagée : c'est elle qui donne la taille

    static void stop() { Share s = me; if (s != null) s.close(); }
    static void key() { final Share s = me; if (s != null && s.ui != null) s.ui.post(new Runnable() { public void run() { s.sync(); } }); }

    @Override public IBinder onBind(Intent i) { return null; }

    @Override
    public int onStartCommand(Intent i, int flags, int id) {
        if (i != null && "stop".equals(i.getAction())) { close(); stopSelf(); return START_NOT_STICKY; }
        NotificationManager nm = (NotificationManager) getSystemService(NOTIFICATION_SERVICE);
        if (nm.getNotificationChannel("partage") == null) nm.createNotificationChannel(new NotificationChannel("partage", "Partage d'écran", NotificationManager.IMPORTANCE_LOW));
        Notification n = new Notification.Builder(this, "partage").setSmallIcon(R.drawable.ic_notif).setColor(0xFFFF4757).setContentTitle("Partage d'écran en cours").setOngoing(true)
                .setContentIntent(PendingIntent.getActivity(this, 2, new Intent(this, Home.class), PendingIntent.FLAG_IMMUTABLE))
                .addAction(new Notification.Action.Builder(null, "Arrêter", PendingIntent.getService(this, 3, new Intent(this, Share.class).setAction("stop"), PendingIntent.FLAG_IMMUTABLE)).build()).build();
        boolean mic = checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
        try {
            if (Build.VERSION.SDK_INT >= 30) startForeground(2, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION | (mic ? ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE : 0));
            else if (Build.VERSION.SDK_INT >= 29) startForeground(2, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION);
            else startForeground(2, n);
            Intent ok = i == null ? null : (Intent) i.getParcelableExtra("ok");
            if (ok == null || me != null) throw new IllegalStateException("rien à partager");
            me = this; open(ok, i, mic);
        } catch (Exception e) {
            android.util.Log.i("Burger", "partage : " + e);
            Home z = home; close(); stopSelf();
            if (z != null) z.shared("{}");
        }
        return START_NOT_STICKY;
    }

    private void open(Intent ok, Intent i, boolean mic) throws Exception {
        side = i.getIntExtra("h", 720); fps = i.getIntExtra("fps", 30); br = i.getIntExtra("br", 6000000);
        synchronized (Q) { Q.clear(); size = 0; }
        byte[] r = new byte[16]; new java.security.SecureRandom().nextBytes(r);
        StringBuilder k = new StringBuilder(); for (byte x : r) k.append(String.format("%02x", x));
        key = k.toString();
        th = new HandlerThread("partage"); th.start(); ui = new Handler(th.getLooper());
        mp = ((MediaProjectionManager) getSystemService(MEDIA_PROJECTION_SERVICE)).getMediaProjection(android.app.Activity.RESULT_OK, ok);
        mp.registerCallback(new MediaProjection.Callback() {
            @Override public void onStop() { close(); } // arrêté depuis Android
            @Override public void onCapturedContentResize(int a, int b) { one = true; turn(a, b); }
        }, ui);
        Point p = screen(); sw = p.x; sh = p.y; fit(sw, sh);
        encoder();
        vd = mp.createVirtualDisplay("Burger", w, h, getResources().getDisplayMetrics().densityDpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, in, null, ui);
        boolean snd = i.getBooleanExtra("snd", true) && mic && Build.VERSION.SDK_INT >= 29 && sound();
        Home z = home;
        if (z != null) z.shared("{\"k\":\"" + key + "\",\"snd\":" + snd + "}");
    }

    private Point screen() {
        Point p = new Point();
        ((DisplayManager) getSystemService(DISPLAY_SERVICE)).getDisplay(Display.DEFAULT_DISPLAY).getRealSize(p);
        return p;
    }
    /** Petit côté à 720 au plus, dimensions multiples de 80 : elles restent paires une fois réduites à 540, 432 ou 288 (les puces vidéo refusent les tailles impaires). */
    private void fit(int a, int b) {
        float k = Math.min(1f, side / (float) Math.min(a, b)); k = Math.min(k, 1920f / Math.max(a, b));
        w = Math.max(160, Math.round(a * k / 80) * 80); h = Math.max(160, Math.round(b * k / 80) * 80);
    }
    private final Runnable later = new Runnable() { public void run() { resize(nw, nh); } };
    private int nw, nh;
    /** Un petit temps d'attente : Android finit de tourner l'écran. */
    private void turn(int a, int b) { nw = a; nh = b; ui.removeCallbacks(later); ui.postDelayed(later, 250); }
    /** Téléphone tourné, ou appli partagée qui change de taille. */
    private void resize(int a, int b) {
        if (end || vd == null || a < 1 || b < 1 || a == sw && b == sh) return;
        int ow = w, oh = h; sw = a; sh = b; fit(a, b);
        if (w == ow && h == oh) return;
        try {
            MediaCodec old = enc; Surface os = in;
            encoder(); vd.setSurface(in); vd.resize(w, h, getResources().getDisplayMetrics().densityDpi); // dans cet ordre, sinon Android cadre parfois l'image sur l'ancienne taille
            old.stop(); old.release(); os.release();
        } catch (Exception e) { android.util.Log.i("Burger", "partage, taille : " + e); close(); }
    }
    @Override
    public void onConfigurationChanged(Configuration c) {
        super.onConfigurationChanged(c);
        if (ui != null) ui.postDelayed(new Runnable() { public void run() { if (!one && !end) { Point p = screen(); turn(p.x, p.y); } } }, 120);
    }

    private void encoder() throws Exception {
        MediaFormat f = MediaFormat.createVideoFormat("video/avc", w, h);
        f.setInteger(MediaFormat.KEY_COLOR_FORMAT, MediaCodecInfo.CodecCapabilities.COLOR_FormatSurface);
        f.setInteger(MediaFormat.KEY_BIT_RATE, br); f.setInteger(MediaFormat.KEY_FRAME_RATE, fps); f.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 5);
        f.setLong(MediaFormat.KEY_REPEAT_PREVIOUS_FRAME_AFTER, 400000); // écran immobile : l'image est renvoyée quand même
        f.setInteger(MediaFormat.KEY_PRIORITY, 0);
        if (Build.VERSION.SDK_INT >= 29) { f.setFloat(MediaFormat.KEY_MAX_FPS_TO_ENCODER, fps); f.setInteger(MediaFormat.KEY_MAX_B_FRAMES, 0); }
        final MediaCodec c = MediaCodec.createEncoderByType("video/avc");
        c.setCallback(new MediaCodec.Callback() {
            @Override public void onInputBufferAvailable(MediaCodec m, int x) { }
            @Override public void onOutputFormatChanged(MediaCodec m, MediaFormat o) { }
            @Override public void onError(MediaCodec m, MediaCodec.CodecException e) { if (m == enc) { android.util.Log.i("Burger", "partage, image : " + e); close(); } }
            @Override public void onOutputBufferAvailable(MediaCodec m, int x, MediaCodec.BufferInfo b) {
                try {
                    if (m == enc && b.size > 0) {
                        ByteBuffer o = m.getOutputBuffer(x); o.position(b.offset); o.limit(b.offset + b.size);
                        byte[] d = new byte[b.size]; o.get(d);
                        if ((b.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0) csd = d;
                        else image(d, (b.flags & MediaCodec.BUFFER_FLAG_KEY_FRAME) != 0);
                    }
                    m.releaseOutputBuffer(x, false);
                } catch (IllegalStateException ignored) { } // compresseur remplacé entre-temps
            }
        }, ui);
        c.configure(f, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
        in = c.createInputSurface(); enc = c; c.start();
    }
    private void image(byte[] d, boolean full) {
        if (full) {
            if (!(d.length > 4 && (d[d[2] == 1 ? 3 : 4] & 31) == 7)) { byte[] z = new byte[csd.length + d.length]; System.arraycopy(csd, 0, z, 0, csd.length); System.arraycopy(d, 0, z, csd.length, d.length); d = z; }
            wait = false;
        } else if (wait) return;
        if (!put(full ? 1 : 2, d, d.length)) { wait = true; sync(); }
    }
    private void sync() { try { Bundle b = new Bundle(); b.putInt(MediaCodec.PARAMETER_KEY_REQUEST_SYNC_FRAME, 0); enc.setParameters(b); } catch (Exception ignored) { } }

    /** Faux si la page ne suit plus : la file est vidée. */
    private static boolean put(int t, byte[] d, int n) {
        byte[] z = new byte[n + 5];
        z[0] = (byte) t; z[1] = (byte) (n >> 24); z[2] = (byte) (n >> 16); z[3] = (byte) (n >> 8); z[4] = (byte) n;
        System.arraycopy(d, 0, z, 5, n);
        synchronized (Q) {
            boolean ok = size < 4000000 && Q.size() < 240;
            if (!ok) { Q.clear(); size = 0; }
            if (ok || t != 2) { Q.add(z); size += z.length; Q.notifyAll(); }
            return ok || t != 2;
        }
    }

    private boolean sound() {
        try {
            final AudioRecord a = rec = new AudioRecord.Builder().setAudioPlaybackCaptureConfig(new AudioPlaybackCaptureConfiguration.Builder(mp)
                    .addMatchingUsage(AudioAttributes.USAGE_MEDIA).addMatchingUsage(AudioAttributes.USAGE_GAME).addMatchingUsage(AudioAttributes.USAGE_UNKNOWN).excludeUid(android.os.Process.myUid()).build())
                    .setAudioFormat(new AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(48000).setChannelMask(AudioFormat.CHANNEL_IN_STEREO).build()).setBufferSizeInBytes(38400).build();
            if (a.getState() != AudioRecord.STATE_INITIALIZED) return false;
            a.startRecording();
            new Thread(new Runnable() { public void run() {
                byte[] b = new byte[3840]; int n;
                while (!end && (n = a.read(b, 0, b.length)) >= 0) if (n > 0) put(3, b, n);
                a.release();
            } }, "partage-son").start();
            return true;
        } catch (Exception e) { android.util.Log.i("Burger", "partage, son : " + e); return false; }
    }

    private synchronized void close() {
        if (end) return;
        end = true; if (me == this) { me = null; key = ""; home = null; }
        synchronized (Q) { Q.clear(); size = 0; Q.notifyAll(); }
        try { if (rec != null) rec.stop(); } catch (Exception ignored) { }
        try { if (vd != null) vd.release(); } catch (Exception ignored) { }
        try { if (enc != null) { enc.stop(); enc.release(); } } catch (Exception ignored) { }
        try { if (in != null) in.release(); } catch (Exception ignored) { }
        try { if (mp != null) mp.stop(); } catch (Exception ignored) { }
        if (th != null) th.quitSafely();
        stopForeground(true); stopSelf();
    }
    @Override public void onDestroy() { close(); super.onDestroy(); }

    /** Ce que la page vient chercher : tout ce qui attend, ou rien si l'écran ne donne rien pendant 5 s. Partage fini : 404. */
    static WebResourceResponse take(final String k) {
        if (k == null || k.isEmpty() || !k.equals(key)) return new WebResourceResponse("text/plain", "UTF-8", 404, "Not Found", null, null);
        return new WebResourceResponse("application/octet-stream", null, 200, "OK", Collections.singletonMap("Cache-Control", "no-store"), new InputStream() {
            private byte[] b; private int p;
            private void fill() {
                if (b != null) return;
                ByteArrayOutputStream o = new ByteArrayOutputStream();
                synchronized (Q) {
                    long t = System.currentTimeMillis() + 5000, n;
                    while (Q.isEmpty() && k.equals(key) && (n = t - System.currentTimeMillis()) > 0) try { Q.wait(n); } catch (InterruptedException e) { break; }
                    if (k.equals(key)) { for (byte[] x : Q) o.write(x, 0, x.length); Q.clear(); size = 0; }
                }
                b = o.toByteArray();
            }
            @Override public int available() { return b == null ? 0 : b.length - p; }
            @Override public int read() { fill(); return p < b.length ? b[p++] & 255 : -1; }
            @Override public int read(byte[] d, int s, int n) { fill(); if (p >= b.length) return -1; n = Math.min(n, b.length - p); System.arraycopy(b, p, d, s, n); p += n; return n; }
        });
    }
}
