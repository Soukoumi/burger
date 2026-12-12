package io.github.soukoumi.burger;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;

/** Vérifie les nouveaux messages : toutes les 15 min, au redémarrage du téléphone et après une mise à jour. */
public class CheckReceiver extends BroadcastReceiver {
    @Override
    public void onReceive(Context c, Intent i) {
        String a = i.getAction();
        if (a == null) return;
        if (!a.equals(Intent.ACTION_BOOT_COMPLETED) && !a.equals(Intent.ACTION_MY_PACKAGE_REPLACED) && !a.equals(Sched.CHECK)) return;
        final PendingResult r = goAsync();
        final Context c2 = c.getApplicationContext();
        Live.sync(c2);
        new Thread(new Runnable() { public void run() { try { Sched.check(c2); } catch (Throwable ignored) { } r.finish(); } }).start();
    }
}
