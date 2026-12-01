package br.com.nuvemjti.softphone;

import android.app.NotificationManager;
import android.content.Context;
import android.media.AudioAttributes;
import android.media.AudioManager;
import android.media.Ringtone;
import android.media.RingtoneManager;
import android.media.ToneGenerator;
import android.net.Uri;
import android.os.Build;
import android.os.SystemClock;
import android.os.VibrationAttributes;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.os.VibratorManager;

final class IncomingAlert {
    private final Context context;
    private final Vibrator vibrator;
    private Ringtone ringtone;
    private ToneGenerator fallback;
    private long nextFallbackTone;
    private boolean soundAttempted, vibrating;

    IncomingAlert(Context context) {
        this.context = context;
        vibrator = Build.VERSION.SDK_INT >= 31
            ? context.getSystemService(VibratorManager.class).getDefaultVibrator()
            : context.getSystemService(Vibrator.class);
    }

    void update(boolean ringing) {
        AudioManager audio = context.getSystemService(AudioManager.class);
        int mode = audio.getRingerMode();
        int interruption = context.getSystemService(NotificationManager.class).getCurrentInterruptionFilter();
        if (!ringing || mode == AudioManager.RINGER_MODE_SILENT || interruption == NotificationManager.INTERRUPTION_FILTER_NONE
            || interruption == NotificationManager.INTERRUPTION_FILTER_ALARMS) {
            stop();
            return;
        }
        if (mode == AudioManager.RINGER_MODE_NORMAL) {
            try {
                if (!soundAttempted) {
                    soundAttempted = true;
                    Uri uri = RingtoneManager.getActualDefaultRingtoneUri(context, RingtoneManager.TYPE_RINGTONE);
                    if (uri != null) {
                        ringtone = RingtoneManager.getRingtone(context, uri);
                        if (ringtone != null) {
                            ringtone.setAudioAttributes(new AudioAttributes.Builder()
                                .setUsage(AudioAttributes.USAGE_NOTIFICATION_RINGTONE).build());
                            if (Build.VERSION.SDK_INT >= 28) ringtone.setLooping(true);
                            ringtone.play();
                        }
                        if (ringtone == null || !ringtone.isPlaying()) startFallback();
                    }
                } else if (Build.VERSION.SDK_INT < 28 && ringtone != null && !ringtone.isPlaying()) {
                    ringtone.play();
                }
                if (fallback != null && SystemClock.elapsedRealtime() >= nextFallbackTone) {
                    fallback.startTone(ToneGenerator.TONE_SUP_RINGTONE, 1000);
                    nextFallbackTone = SystemClock.elapsedRealtime() + 2350;
                }
            } catch (RuntimeException error) { stopSound(); soundAttempted = true; startFallback(); }
        } else {
            stopSound();
        }
        if (!vibrating && vibrator != null && vibrator.hasVibrator()) {
            vibrating = true;
            VibrationEffect pulse = VibrationEffect.createWaveform(new long[]{0, 450, 400, 450, 900}, 0);
            if (Build.VERSION.SDK_INT >= 33)
                vibrator.vibrate(pulse, new VibrationAttributes.Builder().setUsage(VibrationAttributes.USAGE_RINGTONE).build());
            else vibrator.vibrate(pulse, new AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_NOTIFICATION_RINGTONE).build());
        }
    }

    void stop() {
        stopSound();
        if (vibrating && vibrator != null) vibrator.cancel();
        vibrating = false;
    }

    private void stopSound() {
        if (ringtone != null) {
            ringtone.stop();
            ringtone = null;
        }
        if (fallback != null) {
            fallback.release();
            fallback = null;
        }
        soundAttempted = false;
    }

    private void startFallback() {
        if (fallback != null) return;
        try {
            fallback = new ToneGenerator(AudioManager.STREAM_RING, 85);
            nextFallbackTone = 0;
        } catch (RuntimeException unavailable) { }
    }
}
