package br.com.nuvemjti.softphone;

import android.Manifest;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Person;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ServiceInfo;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import org.json.JSONObject;
import org.linphone.core.Address;
import org.linphone.core.Call;
import org.linphone.core.RegistrationState;

public final class PhoneService extends Service {
    static final String ANSWER = "br.com.nuvemjti.softphone.ANSWER";
    static final String SHOW = "br.com.nuvemjti.softphone.SHOW_CALL";
    static final String CALL_ID = "sip-call-id";
    private static final String DECLINE = "br.com.nuvemjti.softphone.DECLINE";
    private static final String ACCOUNT_CHANNEL = "softphone-registration";
    private static final String CALL_CHANNEL = "softphone-incoming-call";
    private static final int FOREGROUND_ID = 1120;
    private static final int INCOMING_ID = 1121;
    private static PhoneService running;
    private final SipSession sip = SipSession.INSTANCE;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private NotificationManager notifications;
    private IncomingAlert alert;
    private String shownIncoming, shownStatus;
    private Call presented;
    private long nextRetry, micRequestedAt;
    private boolean microphone;
    private final Runnable heartbeat = new Runnable() {
        @Override public void run() {
            try { update(); }
            catch (RuntimeException error) { Log.w("Softphone", "Falha ao atualizar a sinalização.", error); }
            finally { handler.postDelayed(this, 350); }
        }
    };

    static void sessionChanged() {
        PhoneService service = running;
        if (service == null) return;
        service.handler.removeCallbacks(service.heartbeat);
        service.handler.post(service.heartbeat);
    }

    static Call incomingFor(String token) {
        PhoneService service = running;
        return service != null && token != null && token.equals(service.shownIncoming) && SipSession.live(service.presented)
            && SipSession.isIncoming(service.presented.getState()) ? service.presented : null;
    }

    static void ensure(Context context) {
        if (running != null || !Enrollment.exists(context)) return;
        try { context.startForegroundService(new Intent(context, PhoneService.class)); }
        catch (IllegalStateException | SecurityException error) {
            Log.w("Softphone", "O Android adiou o serviço de telefonia.");
        }
    }

    static boolean allowMicrophone() {
        if (running == null) return false;
        if (running.checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) return false;
        running.micRequestedAt = SystemClock.elapsedRealtime();
        running.microphone = true;
        try {
            running.publishRegistration();
            return true;
        } catch (SecurityException | IllegalStateException error) {
            running.microphone = false;
            return false;
        }
    }

    @Override public void onCreate() {
        super.onCreate();
        notifications = getSystemService(NotificationManager.class);
        NotificationChannel account = new NotificationChannel(ACCOUNT_CHANNEL, "Ramal em segundo plano", NotificationManager.IMPORTANCE_LOW);
        account.setShowBadge(false);
        notifications.createNotificationChannel(account);
        NotificationChannel calls = new NotificationChannel(CALL_CHANNEL, "Chamadas recebidas", NotificationManager.IMPORTANCE_HIGH);
        calls.setSound(null, null);
        calls.enableVibration(false);
        calls.setLockscreenVisibility(Notification.VISIBILITY_PRIVATE);
        notifications.createNotificationChannel(calls);
        alert = new IncomingAlert(this);
        publishRegistration();
        running = this;
        handler.post(heartbeat);
    }

    @Override public int onStartCommand(Intent intent, int flags, int startId) {
        if (!Enrollment.exists(this)) {
            stopSelf();
            return START_NOT_STICKY;
        }
        if (intent != null && DECLINE.equals(intent.getAction())) {
            Call call = incomingFor(intent.getStringExtra(CALL_ID));
            if (call != null) {
                call.terminate();
                alert.stop();
            }
        }
        return START_STICKY;
    }

    private void update() {
        if (!Enrollment.exists(this)) return;
        long now = SystemClock.elapsedRealtime();
        if (now >= nextRetry) {
            nextRetry = now + 30000;
            if (sip.core == null) {
                try {
                    JSONObject profile = Enrollment.load(this);
                    if (profile != null) sip.connect(this, profile, MediaOptions.load(this, profile));
                } catch (Exception error) { Log.w("Softphone", "Falha ao iniciar o registro SIP."); }
            } else if (sip.account != null && sip.account.getState() == RegistrationState.Failed) {
                sip.core.refreshRegisters();
            }
        }
        sip.checkConsultation();
        Call incoming = sip.incoming();
        alert.update(incoming != null);
        if (incoming == null) {
            if (shownIncoming != null) notifications.cancel(INCOMING_ID);
            shownIncoming = null;
            presented = null;
        } else {
            if (presented == null || !SipSession.live(presented) || !SipSession.isIncoming(presented.getState())) {
                presented = incoming;
                shownIncoming = java.util.UUID.randomUUID().toString();
                try { showIncoming(incoming, shownIncoming); }
                catch (RuntimeException error) { Log.w("Softphone", "Falha ao exibir a chamada.", error); }
            }
        }
        if (microphone && sip.current() == null && now - micRequestedAt > 10000) {
            microphone = false;
            publishRegistration();
        } else if (!registrationText().equals(shownStatus)) {
            shownStatus = registrationText();
            notifications.notify(FOREGROUND_ID, registrationNotification(shownStatus));
        }
    }

    private String registrationText() {
        String ramal = sip.extension == null ? "Softphone" : "Ramal " + sip.extension;
        boolean registered = sip.account != null && sip.account.getState() == RegistrationState.Ok;
        return ramal + (registered ? " · Disponível" : " · Conectando");
    }

    private void publishRegistration() {
        String status = registrationText();
        Notification notice = registrationNotification(status);
        if (Build.VERSION.SDK_INT >= 29) {
            int type = Build.VERSION.SDK_INT >= 34 ? ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE : 0;
            if (microphone && Build.VERSION.SDK_INT >= 30) type |= ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE;
            startForeground(FOREGROUND_ID, notice, type);
        } else startForeground(FOREGROUND_ID, notice);
        shownStatus = status;
    }

    private Notification registrationNotification(String status) {
        return new Notification.Builder(this, ACCOUNT_CHANNEL)
            .setSmallIcon(R.drawable.ic_phone).setContentTitle("Softphone Nuvem JTi")
            .setContentText(status).setContentIntent(open(0, null, null))
            .setOnlyAlertOnce(true).setOngoing(true).setShowWhen(false).build();
    }

    private PendingIntent open(int requestCode, String action, String callId) {
        Intent intent = new Intent(this, PhoneActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        if (action != null) intent.setAction(action).putExtra(CALL_ID, callId);
        return PendingIntent.getActivity(this, requestCode, intent, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
    }

    private void showIncoming(Call call, String id) {
        if (Build.VERSION.SDK_INT >= 33 && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) return;
        Address peer = call.getRemoteAddress();
        String name = peer == null ? null : peer.getDisplayName();
        if (name == null || name.trim().isEmpty()) name = peer == null ? null : peer.getUsername();
        if (name == null || name.trim().isEmpty()) name = "Número desconhecido";
        PendingIntent answer = open(2, ANSWER, id);
        PendingIntent display = open(1, SHOW, id);
        PendingIntent decline = PendingIntent.getService(this, 3,
            new Intent(this, PhoneService.class).setAction(DECLINE).putExtra(CALL_ID, id),
            PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
        Notification.Builder notice = new Notification.Builder(this, CALL_CHANNEL)
            .setSmallIcon(R.drawable.ic_phone).setContentTitle("Chamada recebida").setContentText(name)
            .setContentIntent(display).setVisibility(Notification.VISIBILITY_PRIVATE)
            .setCategory(Notification.CATEGORY_CALL).setOngoing(true).setShowWhen(false).setOnlyAlertOnce(true);
        notice.setFullScreenIntent(display, true);
        if (Build.VERSION.SDK_INT >= 31) {
            notice.setStyle(Notification.CallStyle.forIncomingCall(
                new Person.Builder().setName(name).setImportant(true).build(), decline, answer));
        } else {
            notice.addAction(new Notification.Action.Builder(null, "Recusar", decline).build());
            notice.addAction(new Notification.Action.Builder(null, "Atender", answer).build());
        }
        try {
            notifications.notify(INCOMING_ID, notice.build());
        } catch (SecurityException denied) {
            if (Build.VERSION.SDK_INT < 34 || notifications.canUseFullScreenIntent()) throw denied;
            notifications.notify(INCOMING_ID, notice.setFullScreenIntent(null, false).build());
        }
    }

    @Override public IBinder onBind(Intent intent) { return null; }

    @Override public void onDestroy() {
        handler.removeCallbacks(heartbeat);
        alert.stop();
        notifications.cancel(INCOMING_ID);
        sip.stop();
        running = null;
        super.onDestroy();
    }
}
