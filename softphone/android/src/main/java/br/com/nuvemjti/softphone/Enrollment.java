package br.com.nuvemjti.softphone;

import android.content.Context;
import android.net.Uri;
import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.util.Base64;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;
import javax.net.ssl.HttpsURLConnection;
import org.json.JSONObject;
import org.json.JSONArray;

final class Enrollment {
    private static final String KEY = "softphone-account";
    private static final String AES = "AES/GCM/NoPadding";
    final URI panel;
    private final String code;

    Enrollment(Uri link) {
        if (link == null || !"nuvemjti".equals(link.getScheme()) || !"activate".equals(link.getHost()))
            throw new IllegalArgumentException();
        code = link.getQueryParameter("code");
        panel = URI.create(link.getQueryParameter("panel"));
        if (code == null || !code.matches("[a-f0-9]{64}") || !"https".equals(panel.getScheme())
            || panel.getHost() == null || panel.getUserInfo() != null || panel.getQuery() != null
            || panel.getFragment() != null || !panel.getRawPath().matches("(?:/[a-zA-Z0-9_-]+)*/"))
            throw new IllegalArgumentException();
    }

    JSONObject redeem() throws Exception {
        HttpsURLConnection request = (HttpsURLConnection) URI.create(panel + "?softphone=redeem").toURL().openConnection();
        request.setInstanceFollowRedirects(false);
        request.setConnectTimeout(10000);
        request.setReadTimeout(10000);
        request.setRequestMethod("POST");
        request.setRequestProperty("Content-Type", "application/x-www-form-urlencoded");
        request.setDoOutput(true);
        try {
            try (OutputStream body = request.getOutputStream()) {
                body.write(("code=" + code).getBytes(StandardCharsets.UTF_8));
            }
            if (request.getResponseCode() != 200) throw new IllegalStateException("Gere um novo código no painel.");
            try (InputStream data = request.getInputStream(); ByteArrayOutputStream json = new ByteArrayOutputStream()) {
                byte[] page = new byte[2048];
                for (int count; (count = data.read(page)) != -1;) {
                    if (json.size() + count > 16384) throw new IllegalStateException();
                    json.write(page, 0, count);
                }
                JSONObject profile = new JSONObject(new String(json.toByteArray(), StandardCharsets.UTF_8));
                if (!profile.optString("directory_url").equals(panel + "?softphone=directory")) {
                    profile.remove("directory_url");
                    profile.remove("directory_token");
                }
                return profile;
            }
        } finally { request.disconnect(); }
    }

    static JSONArray directory(JSONObject profile) throws Exception {
        URI url = URI.create(profile.getString("directory_url"));
        String token = profile.getString("directory_token");
        if (!"https".equals(url.getScheme()) || url.getHost() == null || url.getUserInfo() != null
            || !"softphone=directory".equals(url.getQuery()) || !token.matches("[a-f0-9]{64}"))
            throw new IllegalArgumentException();
        HttpsURLConnection request = (HttpsURLConnection) url.toURL().openConnection();
        request.setConnectTimeout(10000);
        request.setReadTimeout(10000);
        request.setInstanceFollowRedirects(false);
        request.setRequestProperty("X-Softphone-Token", token);
        try (InputStream data = request.getInputStream(); ByteArrayOutputStream json = new ByteArrayOutputStream()) {
            byte[] block = new byte[4096];
            for (int count; (count = data.read(block)) != -1;) {
                if (json.size() + count > 1048576) throw new IllegalStateException();
                json.write(block, 0, count);
            }
            return new JSONArray(new String(json.toByteArray(), StandardCharsets.UTF_8));
        } finally { request.disconnect(); }
    }

    private static SecretKey key() throws Exception {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        if (store.containsAlias(KEY)) return (SecretKey) store.getKey(KEY, null);
        KeyGenerator newKey = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        newKey.init(new KeyGenParameterSpec.Builder(KEY, KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).build());
        return newKey.generateKey();
    }

    static void save(Context context, JSONObject profile) throws Exception {
        Cipher cipher = Cipher.getInstance(AES);
        cipher.init(Cipher.ENCRYPT_MODE, key());
        String encrypted = Base64.encodeToString(cipher.getIV(), Base64.NO_WRAP) + ":" +
            Base64.encodeToString(cipher.doFinal(profile.toString().getBytes(StandardCharsets.UTF_8)), Base64.NO_WRAP);
        if (!context.getSharedPreferences(KEY, Context.MODE_PRIVATE).edit().putString("profile", encrypted).commit())
            throw new IllegalStateException();
    }

    static boolean exists(Context context) {
        return context.getSharedPreferences(KEY, Context.MODE_PRIVATE).contains("profile");
    }

    static JSONObject load(Context context) throws Exception {
        String encrypted = context.getSharedPreferences(KEY, Context.MODE_PRIVATE).getString("profile", null);
        if (encrypted == null) return null;
        String[] values = encrypted.split(":", 2);
        Cipher cipher = Cipher.getInstance(AES);
        cipher.init(Cipher.DECRYPT_MODE, key(), new GCMParameterSpec(128, Base64.decode(values[0], Base64.NO_WRAP)));
        return new JSONObject(new String(cipher.doFinal(Base64.decode(values[1], Base64.NO_WRAP)), StandardCharsets.UTF_8));
    }

    static void clear(Context context) {
        context.getSharedPreferences(KEY, Context.MODE_PRIVATE).edit().remove("profile").apply();
    }
}
