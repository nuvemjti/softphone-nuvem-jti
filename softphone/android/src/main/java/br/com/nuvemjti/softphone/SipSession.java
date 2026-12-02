package br.com.nuvemjti.softphone;

import android.content.Context;
import android.media.AudioManager;
import android.os.SystemClock;
import org.json.JSONObject;
import org.linphone.core.Account;
import org.linphone.core.AccountParams;
import org.linphone.core.Address;
import org.linphone.core.Call;
import org.linphone.core.CallParams;
import org.linphone.core.Core;
import org.linphone.core.CoreListenerStub;
import org.linphone.core.Factory;
import org.linphone.core.MediaDirection;
import org.linphone.core.VideoActivationPolicy;

final class SipSession {
    static final SipSession INSTANCE = new SipSession();
    Core core;
    Account account;
    JSONObject profile;
    MediaOptions media;
    String domain, extension;
    int speakerGain, micGain;
    Call original, consultation;
    String transferStatus = "";
    private String destination;
    private long deadline;
    private boolean finishing, cancelling, transferFailed;
    private Call ringing;
    private Call cameraCall;
    private AudioManager audioManager;
    private boolean communicationMode;
    private final CoreListenerStub events = new CoreListenerStub() {
        @Override public void onCallStateChanged(Core engine, Call call, Call.State state, String message) {
            if (engine != core) return;
            if (call.equals(cameraCall) && !live(call)) stopCamera();
            else if (!call.equals(cameraCall) && (isIncoming(state) || state == Call.State.OutgoingInit
                    || state == Call.State.Connected)) call.setCameraEnabled(false);
            if (state == Call.State.UpdatedByRemote) acceptVideoUpdate(call);
            if (state == Call.State.Connected || state == Call.State.StreamsRunning) prepareCallAudio();
            if (!live(call) && java.util.Arrays.stream(engine.getCalls()).noneMatch(SipSession::live)) finishCallAudio();
            if (isIncoming(state)) ringing = call;
            else if (call.equals(ringing)) ringing = null;
            PhoneService.sessionChanged();
        }
    };

    void connect(Context context, JSONObject nextProfile, MediaOptions options) throws Exception {
        String user = nextProfile.getString("username");
        String password = nextProfile.getString("password");
        String server = nextProfile.getString("server");
        String transport = nextProfile.getString("transport");
        int port = nextProfile.getInt("port");
        String number = nextProfile.getString("number");
        if (!user.matches("[a-zA-Z0-9_.-]{1,64}") || password.isEmpty() || !server.matches("[a-zA-Z0-9][a-zA-Z0-9.-]{0,252}")
            || !transport.matches("udp|tcp|tls") || port < 1 || port > 65535 || !number.matches("[0-9]{1,16}"))
            throw new IllegalArgumentException();
        stop();
        audioManager = context.getSystemService(AudioManager.class);
        domain = server + ":" + options.port(port) + ";transport=" + options.transport(transport);
        Factory factory = Factory.instance();
        try {
            core = factory.createCore(null, null, context.getApplicationContext());
            core.addListener(events);
            core.setAutoIterateEnabled(true);
            if (core.start() != 0) throw new IllegalStateException();
            core.setUserAgent("NuvemJTiSoftphone-Android", BuildConfig.VERSION_NAME);
            options.apply(core);
            if (core.videoSupported()) {
                core.setVideoDisplayEnabled(true);
                core.setVideoCaptureEnabled(true);
                core.setVideoPreviewEnabled(false);
                VideoActivationPolicy video = factory.createVideoActivationPolicy();
                video.setAutomaticallyInitiate(false);
                video.setAutomaticallyAccept(true);
                video.setAutomaticallyAcceptDirection(MediaDirection.RecvOnly);
                core.setVideoActivationPolicy(video);
            }
            core.setNativeRingingEnabled(false);
            core.setRing(null);
            core.setVibrationOnIncomingCallEnabled(false);
            AccountParams params = core.createAccountParams();
            Address identity = factory.createAddress("sip:" + user + "@" + server);
            Address proxy = factory.createAddress("sip:" + domain);
            if (identity == null || proxy == null || params.setIdentityAddress(identity) != 0 || params.setServerAddress(proxy) != 0)
                throw new IllegalStateException();
            params.setRegisterEnabled(true);
            core.addAuthInfo(factory.createAuthInfo(user, null, password, null, null, server));
            account = core.createAccount(params);
            if (core.addAccount(account) != 0) throw new IllegalStateException();
            core.setDefaultAccount(account);
            extension = number;
            profile = nextProfile;
            media = options;
            applyGains();
        } catch (Exception error) {
            stop();
            throw error;
        }
    }

    void stop() {
        stopCamera();
        finishCallAudio();
        resetConsultation("");
        account = null;
        domain = extension = null;
        profile = null;
        media = null;
        ringing = null;
        if (core != null) { core.setNativeVideoWindowId(null); core.removeListener(events); core.stop(); core = null; }
    }

    boolean sendingVideo(Call call) { return call != null && call.equals(cameraCall); }

    boolean receivingVideo(Call call) {
        if (!live(call)) return false;
        CallParams params = call.getCurrentParams();
        return params != null && params.isVideoEnabled() && (params.getVideoDirection() == MediaDirection.RecvOnly
            || params.getVideoDirection() == MediaDirection.SendRecv);
    }

    void stopCamera() {
        if (cameraCall == null) return;
        if (live(cameraCall)) cameraCall.setCameraEnabled(false);
        cameraCall = null;
    }

    void prepareCallAudio() {
        if (audioManager == null || communicationMode || audioManager.getMode() == AudioManager.MODE_IN_CALL) return;
        if (audioManager.getMode() != AudioManager.MODE_IN_COMMUNICATION) {
            audioManager.setMode(AudioManager.MODE_IN_COMMUNICATION);
            communicationMode = true;
        }
    }

    void finishCallAudio() {
        if (!communicationMode) return;
        communicationMode = false;
        if (audioManager != null && audioManager.getMode() == AudioManager.MODE_IN_COMMUNICATION)
            audioManager.setMode(AudioManager.MODE_NORMAL);
    }

    boolean selectCamera() {
        if (core == null || !core.videoSupported()) return false;
        if (isPhysicalCamera(core.getVideoDevice())) return true;
        for (String device : core.getVideoDevicesList())
            if (isPhysicalCamera(device) && core.setVideoDevice(device) == 0) return true;
        return false;
    }

    private static boolean isPhysicalCamera(String device) {
        if (device == null || device.isEmpty()) return false;
        String lower = device.toLowerCase(java.util.Locale.ROOT);
        return !lower.contains("staticimage") && !lower.contains("static picture");
    }

    private void acceptVideoUpdate(Call call) {
        CallParams offered = call.getRemoteParams();
        if (offered == null || !offered.isVideoEnabled()) return;
        CallParams answer = core.createCallParams(call);
        if (answer == null) return;
        boolean sending = sendingVideo(call);
        call.setCameraEnabled(sending);
        answer.setVideoEnabled(true);
        answer.setVideoDirection(sending ? MediaDirection.SendRecv : MediaDirection.RecvOnly);
        call.acceptUpdate(answer);
    }

    void toggleCamera(Call call) {
        if (core == null || !core.videoSupported() || !live(call) || call.getState() != Call.State.StreamsRunning
            || !call.equals(current()) || original != null) return;
        boolean enable = !sendingVideo(call);
        if (enable && !selectCamera()) throw new IllegalStateException("Câmera do dispositivo indisponível.");
        stopCamera();
        CallParams params = core.createCallParams(call);
        if (params == null) throw new IllegalStateException();
        if (enable) {
            cameraCall = call;
            call.setCameraEnabled(true);
        }
        params.setVideoEnabled(enable || receivingVideo(call));
        params.setVideoDirection(enable ? MediaDirection.SendRecv : MediaDirection.RecvOnly);
        if (call.update(params) != 0) {
            stopCamera();
            throw new IllegalStateException();
        }
    }

    void applyGains() {
        if (core != null) { core.setPlaybackGainDb(speakerGain); core.setMicGainDb(micGain); }
    }

    Call current() {
        if (core == null) return null;
        Call active = core.getCurrentCall();
        if (live(active)) return active;
        for (Call call : core.getCalls()) if (live(call)) return call;
        return null;
    }

    Call incoming() {
        if (core == null) return null;
        if (live(ringing) && isIncoming(ringing.getState())) return ringing;
        Call active = core.getCurrentCall();
        if (live(active) && isIncoming(active.getState())) return active;
        for (Call call : core.getCalls()) if (isIncoming(call.getState())) return call;
        return null;
    }

    static boolean live(Call call) {
        if (call == null) return false;
        Call.State state = call.getState();
        return state != Call.State.End && state != Call.State.Error && state != Call.State.Released;
    }

    static boolean isIncoming(Call.State state) {
        return state == Call.State.IncomingReceived || state == Call.State.IncomingEarlyMedia;
    }

    boolean canComplete() {
        return !finishing && !cancelling && !transferFailed && live(original) && original.getState() == Call.State.Paused
            && live(consultation) && consultation.getState() == Call.State.StreamsRunning;
    }

    boolean canCancel() { return original != null && !finishing && !cancelling; }

    void startConsultation(String address) {
        Call call = current();
        if (call == null || call.getState() != Call.State.StreamsRunning || call.pause() != 0) throw new IllegalStateException();
        stopCamera();
        original = call;
        destination = address;
        deadline = SystemClock.elapsedRealtime() + 12000;
        transferStatus = "Colocando chamada original em espera…";
    }

    void completeConsultation() {
        if (!canComplete() || original.transferToAnother(consultation) != 0) throw new IllegalStateException();
        finishing = true;
        deadline = SystemClock.elapsedRealtime() + 25000;
        transferStatus = "Aguardando confirmação da transferência…";
    }

    void cancelConsultation() {
        if (!canCancel()) return;
        if (live(consultation)) consultation.terminate();
        cancelling = true;
    }

    void checkConsultation() {
        if (original == null) return;
        boolean timedOut = SystemClock.elapsedRealtime() > deadline;
        if (finishing) {
            Call.State result = original.getTransferState();
            if (result == Call.State.Connected || result == Call.State.StreamsRunning) resetConsultation("Transferência concluída.");
            else if (result == Call.State.Error || timedOut) {
                finishing = false;
                transferFailed = true;
                transferStatus = "Transferência sem confirmação. Você pode cancelar a consulta.";
            }
        } else if (!live(original)) {
            if (live(consultation)) consultation.terminate();
            resetConsultation("A chamada original encerrou.");
        } else if (cancelling || (consultation != null && !live(consultation)) || (consultation == null && timedOut)) {
            if (original.getState() == Call.State.Pausing) { cancelling = true; return; }
            if (original.getState() == Call.State.Paused && original.resume() != 0)
                resetConsultation("A chamada segue em espera. Use Retomar.");
            else resetConsultation("Consulta encerrada.");
        } else if (consultation == null && original.getState() == Call.State.Paused) {
            consultation = core.invite(destination);
            if (consultation == null) cancelling = true;
            else transferStatus = "Chamando o destino da consulta…";
        } else if (canComplete() && transferStatus.startsWith("Chamando")) {
            transferStatus = "Consulta atendida. Conclua ou cancele.";
        }
    }

    private void resetConsultation(String message) {
        original = consultation = null;
        finishing = cancelling = transferFailed = false;
        transferStatus = message;
    }
}
