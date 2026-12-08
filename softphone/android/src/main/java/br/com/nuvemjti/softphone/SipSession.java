package br.com.nuvemjti.softphone;

import android.content.Context;
import android.media.AudioManager;
import org.linphone.core.AudioDevice;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;
import android.util.Log;
import java.io.File;
import java.io.InputStream;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import org.json.JSONObject;
import org.linphone.core.Account;
import org.linphone.core.AccountParams;
import org.linphone.core.Address;
import org.linphone.core.Call;
import org.linphone.core.CallListenerStub;
import org.linphone.core.CallParams;
import org.linphone.core.CallStats;
import org.linphone.core.Core;
import org.linphone.core.CoreListenerStub;
import org.linphone.core.Factory;
import org.linphone.core.LogLevel;
import org.linphone.core.LoggingService;
import org.linphone.core.LoggingServiceListenerStub;
import org.linphone.core.MediaDirection;
import org.linphone.core.PayloadType;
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
    private int videoSamples;
    private Call videoIceLabCall;
    private long nextVideoSample;
    private final StringBuilder videoDiagnostic = new StringBuilder();
    private final Handler main = new Handler(Looper.getMainLooper());
    private final java.util.Set<String> mediaErrors = new java.util.HashSet<>();
    private LoggingService logging;
    private final LoggingServiceListenerStub mediaLog = new LoggingServiceListenerStub() {
        @Override public void onLogMessageWritten(LoggingService service, String domain, LogLevel level, String message) {
            if (message == null || (level != LogLevel.Warning && level != LogLevel.Error && level != LogLevel.Fatal
                    && !BuildConfig.VIDEO_ICE_LAB)) return;
            String entry = classifyVideoError(message);
            if (entry != null) main.post(() -> {
                if ((cameraCall != null || videoIceLabCall != null) && mediaErrors.add(entry)) videoDiagnostic(entry);
            });
        }
    };
    private Call videoProbeCall;
    private boolean remoteVideoReady;
    private int videoProbeAttempts;
    private long nextVideoProbe;
    private final CallListenerStub videoEvents = new CallListenerStub() {
        @Override public void onNextVideoFrameDecoded(Call call) {
            if (call.equals(videoProbeCall)) {
                remoteVideoReady = true;
                videoDiagnostic("Primeiro quadro remoto decodificado.");
            }
        }
    };
    private AudioManager audioManager;
    private boolean communicationMode;
    private Call manualAudioRouteCall;
    private final CoreListenerStub events = new CoreListenerStub() {
        @Override public void onCallStateChanged(Core engine, Call call, Call.State state, String message) {
            if (engine != core) return;
            if (BuildConfig.VIDEO_ICE_LAB && (isIncoming(state) || state == Call.State.OutgoingInit)
                    && !call.equals(videoIceLabCall)) {
                videoIceLabCall = call;
                beginVideoDiagnostic();
                videoSamples = 0;
                nextVideoSample = 0;
                videoDiagnostic(BuildConfig.REMOTE_VIDEO_LAB
                    ? "Modo de diagnóstico: vídeo remoto com ICE, captura local desativada."
                    : "Modo de diagnóstico: vídeo bidirecional com ICE. Câmera local inicia desligada.");
            }
            if ((isIncoming(state) || state == Call.State.OutgoingInit) && engine.isVideoPreviewEnabled()) {
                engine.setVideoPreviewEnabled(false);
                engine.setNativePreviewWindowId(null);
                engine.usePreviewWindow(false);
            }
            if (call.equals(cameraCall) && !live(call)) stopCamera();
            else if (!call.equals(cameraCall) && (isIncoming(state) || state == Call.State.OutgoingInit
                    || state == Call.State.Connected)) call.setCameraEnabled(false);
            if (state == Call.State.UpdatedByRemote) acceptVideoUpdate(call);
            if (state == Call.State.StreamsRunning && call.equals(current())) {
                resetRemoteVideo(receivingVideo(call) ? call : null);
                if (sendingVideo(call)) {
                    if (canSendVideo(call)) {
                        if (!call.isCameraEnabled()) call.setCameraEnabled(true);
                    } else {
                        videoDiagnostic("O SDP negociado não permite enviar vídeo.");
                        stopCamera();
                    }
                }
            }
            if (!live(call) && call.equals(videoProbeCall)) resetRemoteVideo(null);
            if (!live(call) && call.equals(videoIceLabCall)) videoIceLabCall = null;
            if (!live(call) && call.equals(manualAudioRouteCall)) manualAudioRouteCall = null;
            if (state == Call.State.Connected || state == Call.State.StreamsRunning) {
                prepareCallAudio();
                preferBluetooth(call);
            }
            if (!live(call) && java.util.Arrays.stream(engine.getCalls()).noneMatch(SipSession::live)) finishCallAudio();
            if (isIncoming(state)) ringing = call;
            else if (call.equals(ringing)) ringing = null;
            PhoneService.sessionChanged();
        }

        @Override public void onAudioDevicesListUpdated(Core engine) {
            main.post(() -> {
                if (engine != core || media == null) return;
                Call call = current();
                if (call != null && call.getState() == Call.State.StreamsRunning) preferBluetooth(call);
            });
        }
    };

    private void preferBluetooth(Call call) {
        if (!call.equals(current()) || call.equals(manualAudioRouteCall) || media == null
                || !media.capture.isEmpty() || !media.playback.isEmpty()) return;
        AudioDevice current = call.getOutputAudioDevice();
        if (current != null && current.getType() != AudioDevice.Type.Earpiece) return;
        for (AudioDevice device : core.getExtendedAudioDevices()) {
            if (device.getType() == AudioDevice.Type.Bluetooth && device.hasCapability(AudioDevice.Capabilities.CapabilityPlay)
                    && selectBluetooth(call, device)) return;
        }
    }

    boolean selectCallAudio(Call call, AudioDevice device) {
        if (device.getType() == AudioDevice.Type.Bluetooth) {
            if (!selectBluetooth(call, device)) return false;
        } else {
            AudioDevice input = device.hasCapability(AudioDevice.Capabilities.CapabilityRecord) ? device
                : java.util.Arrays.stream(core.getAudioDevices())
                    .filter(candidate -> candidate.getType() == AudioDevice.Type.Microphone
                        && candidate.hasCapability(AudioDevice.Capabilities.CapabilityRecord))
                    .findFirst().orElse(null);
            if (input != null) call.setInputAudioDevice(input);
            call.setOutputAudioDevice(device);
        }
        manualAudioRouteCall = call;
        return true;
    }

    private boolean selectBluetooth(Call call, AudioDevice output) {
        AudioDevice input = output;
        if (!output.hasCapability(AudioDevice.Capabilities.CapabilityRecord)) {
            input = java.util.Arrays.stream(core.getExtendedAudioDevices())
                .filter(device -> device.getType() == AudioDevice.Type.Bluetooth
                    && device.getDeviceName().equals(output.getDeviceName())
                    && device.hasCapability(AudioDevice.Capabilities.CapabilityRecord))
                .findFirst().orElse(null);
        }
        if (input == null) return false;
        call.setInputAudioDevice(input);
        call.setOutputAudioDevice(output);
        return true;
    }

    void sampleVideo(Call call) {
        long now = SystemClock.elapsedRealtime();
        boolean checkRemote = BuildConfig.VIDEO_ICE_LAB && call != null && call.equals(videoIceLabCall)
            && call.getState() == Call.State.StreamsRunning && receivingVideo(call);
        if ((!sendingVideo(call) && !checkRemote) || videoSamples >= 5 || now < nextVideoSample) return;
        videoSamples++;
        nextVideoSample = now + 1000;
        CallParams params = call.getCurrentParams();
        CallStats stats = call.getVideoStats();
        if (params == null || !params.isVideoEnabled()) {
            videoDiagnostic("Estado=" + call.getState() + " · vídeo ainda sem negociação.");
            return;
        }
        PayloadType codec = params.getUsedVideoPayloadType();
        videoDiagnostic("Estado=" + call.getState() + " · direção=" + params.getVideoDirection()
            + " · codec=" + (codec == null ? "-" : codec.getMimeType())
            + " · quadroEnviado=" + frameSize(params.getSentVideoDefinition())
            + " · quadroRecebido=" + frameSize(params.getReceivedVideoDefinition())
            + " · fpsEnvio=" + params.getSentFramerate() + " · fpsRecepção=" + params.getReceivedFramerate()
            + (stats == null ? " · fluxo sem estatísticas."
                : " · txKbps=" + stats.getUploadBandwidth() + " · rxKbps=" + stats.getDownloadBandwidth()
                    + (BuildConfig.VIDEO_ICE_LAB ? " · ICE=" + stats.getIceState() : "")));
    }

    private static String frameSize(org.linphone.core.VideoDefinition frame) {
        return frame == null ? "-" : frame.getWidth() + "x" + frame.getHeight();
    }

    void beginVideoDiagnostic() {
        videoDiagnostic.setLength(0);
        mediaErrors.clear();
        videoDiagnostic("Softphone Android " + BuildConfig.VERSION_NAME + " · API " + android.os.Build.VERSION.SDK_INT);
        if (core != null) videoDiagnostic("SDK de mídia " + core.getVersion());
    }

    private static String classifyVideoError(String message) {
        if (message.startsWith("[Camera2 Capture]")) {
            if (BuildConfig.CALL_CAMERA_SURFACE) {
                if (message.contains("Single ImageReader output")) return "Camera2: saída YUV única para miniatura e codificador.";
                if (message.contains("Created image reader")) return "Camera2: saída para o codificador criada.";
                if (message.endsWith("Capture started")) return "Camera2: captura iniciada.";
                if (message.contains("TextureView wasn't set") || message.contains("configuration not finished"))
                    return "Camera2: configuração da superfície pendente.";
                if (message.contains("Failed to open camera")) return "Camera2: falha ao abrir a câmera.";
            }
            if (message.contains("image reader") || message.contains("acquire image") || message.contains("image listener"))
                return "Camera2: falha ao entregar quadros ao motor.";
            if (message.contains("capture session") || message.contains("repeating request"))
                return "Camera2: falha ao configurar a sessão de captura.";
        }
        if (message.contains("Image size must match encoder"))
            return "Codificação: dimensões do quadro incompatíveis com o codificador.";
        if (message.contains("vpx_codec_enc_init failed") || message.contains("vpx_codec_encode failed"))
            return "VP8: falha ao iniciar ou alimentar o codificador.";
        if (message.contains("vpx_codec_decode failed"))
            return "VP8: falha ao decodificar um quadro recebido.";
        return null;
    }

    void videoDiagnostic(String event) {
        if (videoDiagnostic.length() < 3600) videoDiagnostic.append(event).append('\n');
        Log.i("SoftphoneVideo", event);
    }

    String videoDiagnostic() {
        return videoDiagnostic.length() == 0 ? "Nenhuma tentativa de vídeo registrada." : videoDiagnostic.toString();
    }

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
        String effectiveTransport = options.transport(transport);
        domain = server + ":" + options.port(port) + ";transport=" + effectiveTransport;
        Factory factory = Factory.instance();
        try {
            core = factory.createCore(null, null, context.getApplicationContext());
            core.addListener(events);
            core.setAutoIterateEnabled(true);
            if (core.start() != 0) throw new IllegalStateException();
            core.setUserAgent("NuvemJTiSoftphone-Android", BuildConfig.VERSION_NAME);
            options.apply(core, effectiveTransport);
            if (BuildConfig.VIDEO_ICE_LAB || server.equalsIgnoreCase("new-pabx.nuvemjti.com.br")) {
                org.linphone.core.NatPolicy nat = core.createNatPolicy();
                nat.setIceEnabled(true);
                core.setNatPolicy(nat);
            }
            if (core.videoSupported()) {
                logging = factory.getLoggingService();
                logging.addListener(mediaLog);
                core.setVideoDisplayEnabled(true);
                core.setVideoCaptureEnabled(!BuildConfig.REMOTE_VIDEO_LAB);
                core.setVideoPreviewEnabled(false);
                core.setSelfViewEnabled(false);
                // The media engine creates the preview output when the video stream starts.
                core.usePreviewWindow(false);
                PayloadType[] codecs = core.getVideoPayloadTypes();
                java.util.Arrays.sort(codecs, java.util.Comparator.comparingInt(
                    codec -> "VP8".equalsIgnoreCase(codec.getMimeType()) ? 0 : 1));
                core.setVideoPayloadTypes(codecs);
                File cameraOff = new File(context.getCacheDir(), "camera-off.jpg");
                try (InputStream image = context.getAssets().open("camera-off.jpg")) {
                    Files.copy(image, cameraOff.toPath(), StandardCopyOption.REPLACE_EXISTING);
                }
                core.setStaticPicture(cameraOff.getPath());
                VideoActivationPolicy video = factory.createVideoActivationPolicy();
                video.setAutomaticallyInitiate(false);
                video.setAutomaticallyAccept(!BuildConfig.LOCAL_CAMERA_LAB);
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
        if (logging != null) {
            logging.removeListener(mediaLog);
            logging = null;
        }
        resetRemoteVideo(null);
        finishCallAudio();
        resetConsultation("");
        account = null;
        domain = extension = null;
        profile = null;
        media = null;
        ringing = null;
        if (core != null) {
            core.setNativeVideoWindowId(null);
            core.setNativePreviewWindowId(null);
            core.removeListener(events);
            core.stop();
            core = null;
        }
    }

    boolean sendingVideo(Call call) { return call != null && call.equals(cameraCall); }

    private boolean canSendVideo(Call call) {
        CallParams params = call.getCurrentParams();
        return params != null && params.isVideoEnabled() && (params.getVideoDirection() == MediaDirection.SendOnly
            || params.getVideoDirection() == MediaDirection.SendRecv);
    }

    boolean receivingVideo(Call call) {
        if (!live(call)) return false;
        CallParams params = call.getCurrentParams();
        return params != null && params.isVideoEnabled() && (params.getVideoDirection() == MediaDirection.RecvOnly
            || params.getVideoDirection() == MediaDirection.SendRecv);
    }

    void resetRemoteVideo(Call call) {
        if (videoProbeCall != null && !videoProbeCall.equals(call)) videoProbeCall.removeListener(videoEvents);
        if (call != null && !call.equals(videoProbeCall)) call.addListener(videoEvents);
        videoProbeCall = call;
        remoteVideoReady = false;
        videoProbeAttempts = 0;
        nextVideoProbe = 0;
    }

    boolean recoverRemoteVideo(Call call) {
        if (!receivingVideo(call) || call.getState() != Call.State.StreamsRunning) return false;
        if (!call.equals(videoProbeCall)) resetRemoteVideo(call);
        long now = SystemClock.elapsedRealtime();
        if (!remoteVideoReady && videoProbeAttempts < 4 && now >= nextVideoProbe) {
            videoProbeAttempts++;
            nextVideoProbe = now + (videoProbeAttempts < 3 ? 650 : 1500);
            call.requestNotifyNextVideoFrameDecoded();
            call.sendVfuRequest();
        }
        return remoteVideoReady;
    }

    void stopCamera() {
        if (cameraCall == null) return;
        if (live(cameraCall)) cameraCall.setCameraEnabled(false);
        cameraCall = null;
        if (core != null) core.setSelfViewEnabled(false);
    }

    void prepareCallAudio() {
        if (audioManager == null || communicationMode || audioManager.getMode() == AudioManager.MODE_IN_CALL) return;
        if (audioManager.getMode() != AudioManager.MODE_IN_COMMUNICATION) {
            audioManager.setMode(AudioManager.MODE_IN_COMMUNICATION);
            communicationMode = true;
        }
    }

    void finishCallAudio() {
        manualAudioRouteCall = null;
        if (!communicationMode) return;
        communicationMode = false;
        if (audioManager != null && audioManager.getMode() == AudioManager.MODE_IN_COMMUNICATION)
            audioManager.setMode(AudioManager.MODE_NORMAL);
    }

    boolean selectCamera() {
        if (core == null || !core.videoSupported()) return false;
        String[] devices = core.getVideoDevicesList();
        for (String device : devices)
            if (isPhysicalCamera(device) && device.toLowerCase(java.util.Locale.ROOT).contains("front")
                && core.setVideoDevice(device) == 0) return true;
        if (isPhysicalCamera(core.getVideoDevice())) return true;
        for (String device : devices)
            if (isPhysicalCamera(device) && core.setVideoDevice(device) == 0) return true;
        return false;
    }

    private static boolean isPhysicalCamera(String device) {
        if (device == null || device.isEmpty()) return false;
        String lower = device.toLowerCase(java.util.Locale.ROOT);
        return !lower.contains("staticimage") && !lower.contains("static picture") && !lower.contains("static image");
    }

    private void acceptVideoUpdate(Call call) {
        CallParams offered = call.getRemoteParams();
        if (offered == null || !offered.isVideoEnabled()) return;
        CallParams answer = core.createCallParams(call);
        if (answer == null) return;
        boolean sending = sendingVideo(call);
        MediaDirection direction = sending ? MediaDirection.SendRecv : MediaDirection.RecvOnly;
        call.setCameraEnabled(sending);
        answer.setVideoEnabled(!BuildConfig.LOCAL_CAMERA_LAB);
        answer.setVideoDirection(direction);
        int result = call.acceptUpdate(answer);
        if (BuildConfig.VIDEO_ICE_LAB) {
            videoSamples = 0;
            nextVideoSample = SystemClock.elapsedRealtime() + 1000;
            videoDiagnostic("Oferta de vídeo remoto: " + offered.getVideoDirection()
                + " · resposta " + direction + ": " + (result == 0 ? "aceita" : "erro " + result));
        }
    }

    void toggleCamera(Call call) {
        if (core == null || !core.videoSupported() || !live(call) || call.getState() != Call.State.StreamsRunning
            || !call.equals(current()) || original != null) return;
        if (sendingVideo(call)) {
            boolean receive = receivingVideo(call);
            stopCamera();
            if (receive) {
                CallParams receiveOnly = core.createCallParams(call);
                if (receiveOnly != null) {
                    receiveOnly.setVideoEnabled(true);
                    receiveOnly.setVideoDirection(MediaDirection.RecvOnly);
                    if (call.update(receiveOnly) != 0) videoDiagnostic("O vídeo remoto foi mantido sem atualizar a direção.");
                }
            }
            return;
        }
        if (!selectCamera()) throw new IllegalStateException("Câmera do dispositivo indisponível.");
        core.setVideoPreviewEnabled(false);
        CallParams params = core.createCallParams(call);
        if (params == null) throw new IllegalStateException();
        cameraCall = call;
        // The call renderer draws self-view from the frames shared with the encoder.
        core.setSelfViewEnabled(!BuildConfig.CALL_CAMERA_SURFACE);
        videoSamples = 0;
        nextVideoSample = SystemClock.elapsedRealtime() + 1000;
        call.setCameraEnabled(true);
        params.setVideoEnabled(true);
        params.setVideoDirection(MediaDirection.SendRecv);
        int result = call.update(params);
        videoDiagnostic("Solicitação de vídeo bidirecional: " + (result == 0 ? "enviada" : "falhou (" + result + ")"));
        if (result != 0) {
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
