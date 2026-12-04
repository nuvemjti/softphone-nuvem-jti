package br.com.nuvemjti.softphone;

import android.content.Context;
import android.content.SharedPreferences;
import org.json.JSONObject;
import org.linphone.core.AudioDevice;
import org.linphone.core.Core;
import org.linphone.core.PayloadType;
import java.util.Arrays;
import java.util.Comparator;
import java.util.List;
import java.util.Locale;

final class MediaOptions {
    private static final String[] TRANSPORTS = {"", "udp", "tcp", "tls"};
    static final String[] TRANSPORT_LABELS = {"Do perfil do PABX", "UDP", "TCP", "TLS"};
    static final String[] CODEC_LABELS = {"Padrão", "G.711 A-law, μ-law", "Opus, G.711 A-law, μ-law"};
    static final String[] DTMF_LABELS = {"Padrão", "RFC 4733 · RTP", "SIP INFO", "RTP com fallback SIP INFO"};
    int transport, codecs, dtmf;
    int port = 5060;
    String capture = "", playback = "", ringer = "";

    private static SharedPreferences storage(Context context, JSONObject profile) {
        String identity = profile.optString("username") + "@" + profile.optString("server") + ":" + profile.optInt("port");
        String key = android.util.Base64.encodeToString(identity.getBytes(java.nio.charset.StandardCharsets.UTF_8),
            android.util.Base64.URL_SAFE | android.util.Base64.NO_WRAP);
        return context.getSharedPreferences("media-" + key, Context.MODE_PRIVATE);
    }

    static MediaOptions load(Context context, JSONObject profile) {
        SharedPreferences saved = storage(context, profile);
        MediaOptions options = new MediaOptions();
        options.transport = Math.max(0, Math.min(saved.getInt("transport", 0), 3));
        options.codecs = Math.max(0, Math.min(saved.getInt("codecs", 0), 2));
        options.dtmf = Math.max(0, Math.min(saved.getInt("dtmf", 0), 3));
        options.port = Math.max(1, Math.min(saved.getInt("port", profile.optInt("port", 5060)), 65535));
        options.capture = saved.getString("capture", "");
        options.playback = saved.getString("playback", "");
        options.ringer = saved.getString("ringer", "");
        return options;
    }

    void save(Context context, JSONObject profile) {
        storage(context, profile).edit().putInt("transport", transport).putInt("codecs", codecs)
            .putInt("dtmf", dtmf).putInt("port", port).putString("capture", capture)
            .putString("playback", playback).putString("ringer", ringer).apply();
    }

    String transport(String provisioned) { return transport == 0 ? provisioned : TRANSPORTS[transport]; }
    int port(int provisioned) { return transport == 0 ? provisioned : port; }

    void apply(Core engine, String effectiveTransport) {
        if (dtmf != 0) {
            engine.setUseRfc2833ForDtmf(dtmf != 2);
            engine.setUseInfoForDtmf(dtmf != 1);
        }
        if (codecs != 0 || "udp".equals(effectiveTransport)) {
            List<String> priority = codecs == 2 ? Arrays.asList("OPUS", "PCMA", "PCMU") : Arrays.asList("PCMA", "PCMU");
            PayloadType[] entries = engine.getAudioPayloadTypes();
            Arrays.sort(entries, Comparator.comparingInt(codec -> rank(priority, codec)));
            if (entries.length == 0 || rank(priority, entries[0]) == priority.size()) throw new IllegalStateException();
            for (PayloadType entry : entries) entry.enable(rank(priority, entry) < priority.size());
            engine.setAudioPayloadTypes(entries);
        }
        AudioDevice[] devices = engine.getExtendedAudioDevices();
        boolean hasRinger = !ringer.isEmpty() && Arrays.stream(devices)
            .anyMatch(device -> device.getId().equals(ringer) && device.hasCapability(AudioDevice.Capabilities.CapabilityPlay));
        for (AudioDevice device : devices) {
            String id = device.getId();
            if (!capture.isEmpty() && id.equals(capture)) engine.setDefaultInputAudioDevice(device);
            if (!playback.isEmpty() && id.equals(playback)) engine.setDefaultOutputAudioDevice(device);
            if (hasRinger && device.hasCapability(AudioDevice.Capabilities.CapabilityPlay))
                device.setUseForRinging(id.equals(ringer));
        }
    }

    private static int rank(List<String> priority, PayloadType codec) {
        int rank = priority.indexOf(codec.getMimeType().toUpperCase(Locale.ROOT));
        return rank < 0 ? priority.size() : rank;
    }
}
