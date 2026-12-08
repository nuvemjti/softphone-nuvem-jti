package br.com.nuvemjti.softphone;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.media.AudioManager;
import android.media.ToneGenerator;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.view.View;
import android.view.WindowInsets;
import android.view.inputmethod.InputMethodManager;
import android.widget.FrameLayout;
import android.view.Gravity;
import android.widget.Button;
import android.widget.ArrayAdapter;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.Spinner;
import android.widget.ImageView;
import android.graphics.BitmapFactory;
import android.graphics.SurfaceTexture;
import android.graphics.drawable.GradientDrawable;
import org.linphone.core.AudioDevice;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;
import org.json.JSONArray;
import org.json.JSONObject;
import org.linphone.core.Address;
import org.linphone.core.Call;
import org.linphone.core.CallLog;
import org.linphone.core.Factory;
import org.linphone.core.RegistrationState;
import org.linphone.mediastream.video.capture.CaptureTextureView;

public final class PhoneActivity extends Activity {
    private static final int CAMERA_CALL_PERMISSION = 23, CAMERA_TEST_PERMISSION = 24,
        MICROPHONE_TEST_PERMISSION = 25, NOTIFICATION_PERMISSION = 26, BLUETOOTH_PERMISSION = 27;
    private final Handler ui = new Handler(Looper.getMainLooper());
    private final SipSession sip = SipSession.INSTANCE;
    private Call answerOnPermission;
    private JSONArray pbxContacts = new JSONArray();
    private JSONObject directoryOwner;
    private boolean directoryLoading;
    private long nextDirectoryUpdate;
    private String directoryFilter = "";
    private TextView status, recordTitle, avatar, callName, callNumber, callState, callTime;
    private PhoneDesign design;
    private FrameLayout root;
    private ScrollView main, callScreen;
    private LinearLayout dialer, records, recordList, preferences, callControls;
    private LinearLayout keypadPanel, transferPanel, audioPanel, openedCallPanel;
    private android.view.TextureView remoteVideo;
    private CameraPreview callCameraPreview;
    private org.linphone.core.Core callCameraPreviewCore;
    private android.view.Surface callCameraPreviewSurface;
    private SurfaceTexture callCameraPreviewTexture;
    private Call callCameraPending;
    private long callCameraWaitUntil;
    private long callCameraBeforeFrame;
    private boolean callCameraFrameLogged;
    private LocalCameraLabPreview localCameraLab;
    private Call localCameraCall;
    private FrameLayout callVideo;
    private org.linphone.core.Core videoRenderer;
    private SurfaceTexture callVideoSurface;
    private Call pendingCameraPermission;
    private AlertDialog visibleDialog;
    private AlertDialog mediaTestDialog;
    private Runnable releaseMediaTest;
    private ToneGenerator speakerTest;
    private final Button[] tabs = new Button[4];
    private int selectedTab;
    private boolean dark, showingCall;
    private String previousOutput;
    private EditText number;
    private EditText target;
    private Button dial, answer, end, hold, mute, transfer;
    private Button consult, complete, cancel, direct, keypad, speaker;
    private Button camera;
    private TextView transferState;
    private final java.util.List<SeekBar> speakerSliders = new java.util.ArrayList<>();
    private final java.util.List<SeekBar> micSliders = new java.util.ArrayList<>();
    private boolean applyingMedia;
    private boolean activating;
    private final Runnable refresh = new Runnable() {
        @Override public void run() {
            update();
            ui.postDelayed(this, 200);
        }
    };

    @Override public void onCreate(Bundle state) {
        dark = getPreferences(MODE_PRIVATE).getBoolean("tema-escuro", false);
        setTheme(dark ? android.R.style.Theme_Material_NoActionBar : android.R.style.Theme_Material_Light_NoActionBar);
        super.onCreate(state);
        design = new PhoneDesign(this, dark);
        root = new FrameLayout(this);
        root.setOnApplyWindowInsetsListener((view, insets) -> {
            if (android.os.Build.VERSION.SDK_INT >= 30) {
                android.graphics.Insets safe = insets.getInsets(WindowInsets.Type.systemBars()
                    | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                view.setPadding(safe.left, safe.top, safe.right, safe.bottom);
            } else {
                view.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(),
                    insets.getSystemWindowInsetRight(), insets.getSystemWindowInsetBottom());
            }
            return insets;
        });
        buildMain();
        buildCall();
        setContentView(root);
        showCall(false);
        if (android.os.Build.VERSION.SDK_INT >= 33) {
            getOnBackInvokedDispatcher().registerOnBackInvokedCallback(
                android.window.OnBackInvokedDispatcher.PRIORITY_DEFAULT, this::goBack);
        }
        PhoneService.ensure(this);
        handleIntent(getIntent());
        if (getIntent().getData() == null && Enrollment.exists(this) && !PhoneService.ANSWER.equals(getIntent().getAction())
            && !PhoneService.SHOW.equals(getIntent().getAction()))
            askForNotifications();
        update();
    }

    private void buildMain() {
        main = new ScrollView(this);
        main.setFillViewport(true);
        root.addView(main);
        LinearLayout content = column(16);
        content.setFocusableInTouchMode(true);
        main.addView(content);

        LinearLayout header = row(content);
        header.setGravity(Gravity.CENTER_VERTICAL);
        ImageView logo = new ImageView(this);
        logo.setScaleType(ImageView.ScaleType.FIT_CENTER);
        try (java.io.InputStream asset = getAssets().open(dark ? "logo-dark.png" : "logo-light.png")) {
            logo.setImageBitmap(BitmapFactory.decodeStream(asset));
        } catch (java.io.IOException error) { /* O nome permanece ao lado do logo. */ }
        logo.setContentDescription("Nuvem JTi");
        header.addView(logo, new LinearLayout.LayoutParams(design.dp(58), design.dp(42)));
        TextView title = design.text("Softphone", 20, design.ink, true);
        title.setPadding(design.dp(10), 0, 0, 0);
        header.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        Button theme = new Button(this);
        theme.setText(dark ? "☀" : "☾");
        theme.setContentDescription(dark ? "Ativar tema claro" : "Ativar tema escuro");
        design.button(theme, design.surface, design.accent, design.line, 13);
        theme.setTextSize(23);
        theme.setOnClickListener(view -> {
            if (current() != null || applyingMedia) return;
            getPreferences(MODE_PRIVATE).edit().putBoolean("tema-escuro", !dark).apply();
            setIntent(new Intent(this, PhoneActivity.class));
            recreate();
        });
        header.addView(theme, new LinearLayout.LayoutParams(design.dp(48), design.dp(48)));

        LinearLayout navigation = row(content);
        String[] names = {"Discador", "Contatos", "Histórico", "Ajustes"};
        for (int i = 0; i < names.length; i++) {
            final int tab = i;
            tabs[i] = button(navigation, names[i], () -> showTab(tab));
            tabs[i].setTextSize(12);
        }

        status = design.text("Ramal não configurado", 13, design.muted, true);
        status.setPadding(design.dp(13), design.dp(10), design.dp(13), design.dp(10));
        status.setBackground(design.shape(design.soft, 12, design.line));
        content.addView(status);

        dialer = card(content);
        addTitle(dialer, "Discador");
        addText(dialer, "Número ou ramal");
        LinearLayout input = row(dialer);
        number = new EditText(this);
        number.setHint("Digite para ligar");
        number.setTextSize(19);
        number.setSingleLine();
        number.setInputType(InputType.TYPE_CLASS_PHONE);
        design.input(number);
        input.addView(number, new LinearLayout.LayoutParams(0, -2, 4));
        Button backspace = button(input, "⌫", this::backspace);
        backspace.setContentDescription("Apagar último dígito");
        backspace.setOnLongClickListener(view -> { number.setText(""); return true; });
        makeKeypad(dialer, false);
        dial = button(dialer, "Ligar", () -> {
            String destination = destination();
            permission(21, () -> {
                placeCall(destination);
            });
        });
        design.button(dial, PhoneDesign.LIME, 0xff24310c, 0, 13);

        records = card(content);
        recordTitle = addTitle(records, "");
        recordList = column(0);
        records.addView(recordList);

        preferences = card(content);
        addTitle(preferences, "Configurações");
        addText(preferences, "Versão " + BuildConfig.VERSION_NAME + " (" + BuildConfig.VERSION_CODE + ")");
        addText(preferences, "Ajuste o áudio e as opções de telefonia do ramal.");
        button(preferences, "Dispositivos, transporte SIP, codecs e DTMF", this::settings);
        button(preferences, "Bluetooth para chamadas", this::allowBluetooth);
        button(preferences, "Testar alto-falante", this::testSpeaker);
        button(preferences, "Testar microfone", () -> requestMediaTest(false));
        button(preferences, "Testar câmera", () -> requestMediaTest(true));
        button(preferences, "Copiar diagnóstico de vídeo", this::copyVideoDiagnostic);
        addGain(preferences, "Volume de quem eu ouço", false);
        addGain(preferences, "Volume do meu microfone", true);
        addText(preferences, "Leia o QR Code do ramal com a câmera para ativar a conta.");
        button(preferences, "Som e vibração do Android", () ->
            startActivity(new Intent(android.provider.Settings.ACTION_SOUND_SETTINGS)));
        button(preferences, "Notificações de chamadas", () -> startActivity(
            new Intent(android.provider.Settings.ACTION_APP_NOTIFICATION_SETTINGS)
                .putExtra(android.provider.Settings.EXTRA_APP_PACKAGE, getPackageName())));
        if (android.os.Build.VERSION.SDK_INT >= 34) {
            button(preferences, "Chamadas em tela cheia", () -> startActivity(
                new Intent(android.provider.Settings.ACTION_MANAGE_APP_USE_FULL_SCREEN_INTENT,
                    android.net.Uri.parse("package:" + getPackageName()))));
        }
        button(preferences, "Política de privacidade", () -> startActivity(new Intent(Intent.ACTION_VIEW,
            android.net.Uri.parse("https://new-pabx.nuvemjti.com.br/privacidade-softphone.html"))));
        button(preferences, "Remover conta", () -> showDialog(new AlertDialog.Builder(this)
            .setMessage("Remover o ramal deste aparelho?").setNegativeButton("Cancelar", null)
            .setPositiveButton("Remover", (dialog, choice) -> {
                if (current() != null) return;
                Enrollment.clear(this);
                stopService(new Intent(this, PhoneService.class));
                sip.stop();
                update();
            })));
        showTab(0);
        content.requestFocus();
    }

    private void buildCall() {
        callScreen = new ScrollView(this);
        callScreen.setFillViewport(true);
        callScreen.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR,
            new int[]{0xff201832, 0xff432258, 0xff2e2356}));
        root.addView(callScreen);
        LinearLayout column = column(22);
        column.setGravity(Gravity.CENTER);
        callScreen.addView(column);

        avatar = design.text("☎", 32, PhoneDesign.LIME, true);
        avatar.setGravity(Gravity.CENTER);
        avatar.setBackground(design.shape(0xff503367, 50, 0xff76558b));
        LinearLayout.LayoutParams avatarSize = new LinearLayout.LayoutParams(design.dp(84), design.dp(84));
        avatarSize.bottomMargin = design.dp(14);
        column.addView(avatar, avatarSize);
        callName = design.text("", 27, PhoneDesign.WHITE, true);
        callNumber = design.text("", 16, PhoneDesign.CALL_TEXT, false);
        callState = design.text("", 15, PhoneDesign.CALL_TEXT, false);
        callTime = design.text("00:00", 19, PhoneDesign.LIME, true);
        for (TextView text : new TextView[]{callName, callNumber, callState, callTime}) {
            text.setGravity(Gravity.CENTER);
            text.setPadding(0, 0, 0, design.dp(8));
            column.addView(text, new LinearLayout.LayoutParams(-1, -2));
        }
        callName.setMaxLines(2);
        callNumber.setMaxLines(1);
        callVideo = new FrameLayout(this);
        callVideo.setBackgroundColor(android.graphics.Color.BLACK);
        callVideo.setVisibility(View.GONE);
        if (BuildConfig.LOCAL_CAMERA_LAB) {
            localCameraLab = new LocalCameraLabPreview(this, sip::videoDiagnostic);
            callVideo.addView(localCameraLab, new FrameLayout.LayoutParams(-1, -1, Gravity.CENTER));
        } else {
            remoteVideo = new android.view.TextureView(this);
            remoteVideo.setContentDescription("Vídeo da chamada");
            remoteVideo.setAlpha(0f);
            callVideo.addView(remoteVideo, new FrameLayout.LayoutParams(-1, -1));
        }
        column.addView(callVideo, new LinearLayout.LayoutParams(-1, 1));

        callControls = column(0);
        column.addView(callControls, new LinearLayout.LayoutParams(-1, -2));
        LinearLayout audioRow = row(callControls);
        mute = callControl(audioRow, "Mudo", R.drawable.ic_microphone, () -> sip.core.setMicEnabled(!sip.core.isMicEnabled()));
        keypad = callControl(audioRow, "Teclado", R.drawable.ic_keypad, () -> openCallPanel(keypadPanel));
        speaker = callControl(audioRow, "Viva-voz", R.drawable.ic_speaker, this::toggleSpeaker);
        LinearLayout secondRow = row(callControls);
        hold = callControl(secondRow, "Espera", R.drawable.ic_pause, () -> {
            Call call = current();
            if (call != null && call.getState() == Call.State.Paused) call.resume();
            else if (call != null) call.pause();
        });
        transfer = callControl(secondRow, "Transferir", R.drawable.ic_transfer, () -> openCallPanel(transferPanel));
        callControl(secondRow, "Áudio", R.drawable.ic_audio, () -> openCallPanel(audioPanel));
        camera = callControl(row(callControls), "Ligar câmera", R.drawable.ic_video, this::toggleCamera);
        if (BuildConfig.REMOTE_VIDEO_LAB) camera.setVisibility(View.GONE);

        keypadPanel = callCard(callControls);
        makeKeypad(keypadPanel, true);
        transferPanel = callCard(callControls);
        target = new EditText(this);
        target.setInputType(InputType.TYPE_CLASS_PHONE);
        target.setSingleLine();
        target.setHint("Número ou ramal de destino");
        design.input(target);
        transferPanel.addView(target);
        direct = callButton(transferPanel, "Transferir agora", () -> {
            Call call = current();
            Address address = Factory.instance().createAddress(addressFor(target.getText().toString()));
            if (call != null && address != null && call.transferTo(address) != 0) throw new IllegalStateException();
        });
        LinearLayout transferActions = row(transferPanel);
        consult = callButton(transferActions, "Consultar", () -> sip.startConsultation(addressFor(target.getText().toString())));
        complete = callButton(transferActions, "Concluir", sip::completeConsultation);
        cancel = callButton(transferActions, "Cancelar", sip::cancelConsultation);
        transferState = design.text("", 13, PhoneDesign.CALL_TEXT, false);
        transferPanel.addView(transferState);

        audioPanel = callCard(callControls);
        callButton(audioPanel, "Saída de áudio", this::chooseCallAudio);
        addGain(audioPanel, "Volume de quem eu ouço", false);
        addGain(audioPanel, "Volume do meu microfone", true);
        for (LinearLayout panel : new LinearLayout[]{keypadPanel, transferPanel, audioPanel}) panel.setVisibility(View.GONE);

        LinearLayout actions = row(column);
        answer = callButton(actions, "Atender", () -> answer(sip.incoming()));
        design.button(answer, PhoneDesign.LIME, 0xff24310c, 0, 24);
        design.icon(answer, R.drawable.ic_phone, 0xff24310c);
        end = callButton(actions, "Desligar", () -> {
            Call call = current();
            if (call != null && (sip.original == null || SipSession.isIncoming(call.getState()))) call.terminate();
        });
        design.button(end, PhoneDesign.DANGER, PhoneDesign.WHITE, 0, 24);
        design.icon(end, R.drawable.ic_phone_end, PhoneDesign.WHITE);
    }

    private void makeKeypad(LinearLayout parent, boolean duringCall) {
        String keys = "123456789*0#";
        String[] letters = {"", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ", "", "+", ""};
        for (int line = 0; line < 4; line++) {
            LinearLayout row = row(parent);
            for (int index = line * 3; index < line * 3 + 3; index++) {
                char key = keys.charAt(index);
                String digit = Character.toString(key);
                String label = duringCall || letters[index].isEmpty() ? digit : digit + "\n" + letters[index];
                Button cell = duringCall ? callButton(row, label, () -> {
                    Call call = current();
                    if (call != null && call.getState() == Call.State.StreamsRunning) call.sendDtmf(key);
                }) : button(row, label, () -> number.append(digit));
                cell.setContentDescription(duringCall ? "Enviar " + digit : digit);
                cell.setTextSize(duringCall ? 19 : 15);
                cell.setMinimumHeight(design.dp(50));
                if (!duringCall && key == '0') cell.setOnLongClickListener(view -> {
                    if (number.length() != 0) return false;
                    number.append("+");
                    return true;
                });
            }
        }
    }

    private void backspace() {
        int end = number.length();
        if (end > 0) number.getText().delete(end - 1, end);
    }

    private LinearLayout column(int padding) {
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        int px = design.dp(padding);
        layout.setPadding(px, px, px, px);
        return layout;
    }

    private LinearLayout row(LinearLayout parent) {
        LinearLayout row = new LinearLayout(this);
        row.setGravity(Gravity.CENTER_VERTICAL);
        parent.addView(row, new LinearLayout.LayoutParams(-1, -2));
        return row;
    }

    private LinearLayout card(LinearLayout parent) {
        LinearLayout card = column(14);
        card.setBackground(design.shape(design.surface, 17, design.line));
        LinearLayout.LayoutParams size = new LinearLayout.LayoutParams(-1, -2);
        size.topMargin = design.dp(12);
        parent.addView(card, size);
        return card;
    }

    private LinearLayout callCard(LinearLayout parent) {
        LinearLayout card = column(10);
        card.setBackground(design.shape(0xff352644, 16, 0xff634d71));
        LinearLayout.LayoutParams size = new LinearLayout.LayoutParams(-1, -2);
        size.topMargin = design.dp(8);
        parent.addView(card, size);
        return card;
    }

    private TextView addTitle(LinearLayout parent, String label) {
        TextView title = design.text(label, 21, design.ink, true);
        title.setPadding(0, 0, 0, design.dp(7));
        parent.addView(title);
        return title;
    }

    private void addText(LinearLayout parent, String label) {
        TextView text = design.text(label, 13, design.muted, false);
        text.setPadding(0, design.dp(6), 0, design.dp(7));
        parent.addView(text);
    }

    private Button button(LinearLayout parent, String label, Runnable action) {
        Button button = new Button(this);
        button.setText(label);
        design.button(button, design.soft, design.ink, design.line, 12);
        LinearLayout.LayoutParams size = parent.getOrientation() == LinearLayout.HORIZONTAL
            ? new LinearLayout.LayoutParams(0, -2, 1) : new LinearLayout.LayoutParams(-1, -2);
        size.setMargins(design.dp(3), design.dp(4), design.dp(3), design.dp(4));
        parent.addView(button, size);
        button.setOnClickListener(view -> {
            try { action.run(); } catch (RuntimeException error) { message("Confira o número de destino e o registro SIP."); }
        });
        return button;
    }

    private Button callButton(LinearLayout parent, String label, Runnable action) {
        Button button = button(parent, label, action);
        design.button(button, PhoneDesign.CALL_BUTTON, PhoneDesign.WHITE, 0, 14);
        return button;
    }

    private Button callControl(LinearLayout parent, String label, int icon, Runnable action) {
        Button button = callButton(parent, label, action);
        design.icon(button, icon, PhoneDesign.WHITE);
        return button;
    }

    private void showTab(int tab) {
        if (selectedTab != tab) directoryFilter = "";
        selectedTab = tab;
        for (int i = 0; i < tabs.length; i++) {
            boolean selected = i == tab;
            design.button(tabs[i], selected ? design.soft : design.surface,
                selected ? design.accent : design.muted, design.line, 12);
            tabs[i].setTextSize(12);
            tabs[i].setSelected(selected);
        }
        dialer.setVisibility(tab == 0 ? View.VISIBLE : View.GONE);
        records.setVisibility(tab == 1 || tab == 2 ? View.VISIBLE : View.GONE);
        preferences.setVisibility(tab == 3 ? View.VISIBLE : View.GONE);
        if (tab == 1) directory();
        if (tab == 2) history();
        main.post(() -> main.scrollTo(0, 0));
    }

    private void showCall(boolean visible) {
        showingCall = visible;
        main.setVisibility(visible ? View.GONE : View.VISIBLE);
        callScreen.setVisibility(visible ? View.VISIBLE : View.GONE);
        root.setBackgroundColor(visible ? 0xff241930 : design.canvas);
        int systemUi = visible || dark ? 0 : View.SYSTEM_UI_FLAG_LIGHT_STATUS_BAR | View.SYSTEM_UI_FLAG_LIGHT_NAVIGATION_BAR;
        getWindow().getDecorView().setSystemUiVisibility(systemUi);
        if (visible) {
            View focused = getCurrentFocus();
            if (focused != null) {
                getSystemService(InputMethodManager.class).hideSoftInputFromWindow(focused.getWindowToken(), 0);
                focused.clearFocus();
            }
            if (visibleDialog != null) visibleDialog.dismiss();
        } else {
            openCallPanel(null);
            previousOutput = null;
            if (android.os.Build.VERSION.SDK_INT >= 27) {
                setShowWhenLocked(false);
                setTurnScreenOn(false);
            }
        }
    }

    private void openCallPanel(LinearLayout requested) {
        LinearLayout next = openedCallPanel == requested ? null : requested;
        for (LinearLayout panel : new LinearLayout[]{keypadPanel, transferPanel, audioPanel}) {
            panel.setVisibility(panel == next ? View.VISIBLE : View.GONE);
        }
        openedCallPanel = next;
        if (next != null) callScreen.post(() -> next.requestRectangleOnScreen(new android.graphics.Rect(0, 0, next.getWidth(), next.getHeight())));
    }

    private void goBack() {
        if (showingCall) {
            if (openedCallPanel != null && sip.original == null) openCallPanel(null);
        } else if (selectedTab != 0) showTab(0);
        else moveTaskToBack(true);
    }

    @Override public void onBackPressed() { goBack(); }

    private void showDialog(AlertDialog.Builder builder) {
        visibleDialog = builder.create();
        visibleDialog.show();
    }

    private void permission(int code, Runnable action) {
        if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) action.run();
        else requestPermissions(new String[]{Manifest.permission.RECORD_AUDIO}, code);
    }

    @Override public void onRequestPermissionsResult(int requestCode, String[] permissions, int[] grants) {
        super.onRequestPermissionsResult(requestCode, permissions, grants);
        if (requestCode == NOTIFICATION_PERMISSION) return;
        if (requestCode == BLUETOOTH_PERMISSION) {
            if (grants.length > 0 && grants[0] == PackageManager.PERMISSION_GRANTED) {
                if (sip.core != null) sip.core.reloadSoundDevices();
                if (current() != null) chooseCallAudio();
                else message("Bluetooth para chamadas autorizado.");
            } else message("Para usar o Bluetooth, autorize Dispositivos próximos nos ajustes do Android.");
            return;
        }
        if (requestCode == MICROPHONE_TEST_PERMISSION || requestCode == CAMERA_TEST_PERMISSION) {
            if (grants.length > 0 && grants[0] == PackageManager.PERMISSION_GRANTED)
                showMediaTest(requestCode == CAMERA_TEST_PERMISSION);
            else message("Autorize o acesso ao dispositivo para fazer o teste.");
            return;
        }
        if (requestCode == CAMERA_CALL_PERMISSION) {
            Call call = pendingCameraPermission;
            pendingCameraPermission = null;
            if (grants.length > 0 && grants[0] == PackageManager.PERMISSION_GRANTED) changeCamera(call);
            else message("Autorize a câmera para enviar vídeo. A chamada continua por voz.");
            return;
        }
        if (grants.length == 0 || grants[0] != PackageManager.PERMISSION_GRANTED) {
            if (requestCode == 22) answerOnPermission = null;
            return;
        }
        try {
            if (requestCode == 21) placeCall(destination());
            if (requestCode == 22) {
                Call call = answerOnPermission;
                answerOnPermission = null;
                accept(call);
            }
        } catch (RuntimeException error) { message("Confira o número de destino e o registro SIP."); }
    }

    private void toggleCamera() {
        Call call = current();
        if (sip.sendingVideo(call) || checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) {
            changeCamera(call);
        } else {
            pendingCameraPermission = call;
            requestPermissions(new String[]{Manifest.permission.CAMERA}, CAMERA_CALL_PERMISSION);
        }
    }

    private void changeCamera(Call call) {
        if (!canStartCamera(call)) return;
        if (BuildConfig.LOCAL_CAMERA_LAB) {
            if (call.equals(localCameraCall)) {
                stopLocalCameraLab();
            } else {
                sip.beginVideoDiagnostic();
                sip.videoDiagnostic("Prévia local Camera2 durante chamada de voz.");
                localCameraCall = call;
                localCameraLab.start();
            }
            update();
            return;
        }
        if (BuildConfig.CALL_CAMERA_SURFACE && !sip.sendingVideo(call)) {
            if (callCameraPending != null) return;
            if (callCameraPreview == null) {
                try {
                    CameraPreview preview = new CameraPreview(this);
                    preview.setContentDescription("Minha câmera");
                    preview.setAspectRatio(480, 640);
                    FrameLayout.LayoutParams inset = new FrameLayout.LayoutParams(design.dp(84), design.dp(112),
                        Gravity.BOTTOM | Gravity.END);
                    inset.setMargins(design.dp(8), design.dp(8), design.dp(8), design.dp(8));
                    callVideo.addView(preview, inset);
                    callCameraPreview = preview;
                } catch (RuntimeException | LinkageError error) {
                    android.util.Log.e("SoftphoneVideo", "Falha ao criar a miniatura de chamada.", error);
                    message("Não foi possível abrir a miniatura da câmera.");
                    return;
                }
            }
            callCameraPending = call;
            callCameraWaitUntil = android.os.SystemClock.elapsedRealtime() + 2500;
            update();
            return;
        }
        applyCameraToggle(call);
        update();
    }

    private void applyCameraToggle(Call call) {
        if (!sip.sendingVideo(call)) {
            if (!BuildConfig.VIDEO_ICE_LAB) sip.beginVideoDiagnostic();
            sip.videoDiagnostic("Ativando câmera durante a chamada.");
        }
        try { sip.toggleCamera(call); }
        catch (RuntimeException error) {
            sip.videoDiagnostic("Falha ao acionar o vídeo.");
            message("Não foi possível mudar o vídeo.");
        }
    }

    private boolean canStartCamera(Call call) {
        return SipSession.live(call) && call.equals(sip.current())
            && call.getState() == Call.State.StreamsRunning && sip.original == null;
    }

    private void showCallVideo(boolean inCall, boolean remote, boolean local) {
        if (BuildConfig.LOCAL_CAMERA_LAB) {
            callVideo.getLayoutParams().height = design.dp(260);
            callVideo.setVisibility(inCall && localCameraCall != null ? View.VISIBLE : View.GONE);
            return;
        }
        org.linphone.core.Core engine = inCall ? sip.core : null;
        if (engine != videoRenderer) {
            if (videoRenderer != null && videoRenderer == sip.core) {
                videoRenderer.setNativeVideoWindowId(null);
            }
            videoRenderer = engine;
            callVideoSurface = null;
        }
        boolean visible = remote || local || callCameraPending != null;
        int height = visible ? design.dp(220) : 1;
        android.view.ViewGroup.LayoutParams size = callVideo.getLayoutParams();
        if (size.height != height) {
            size.height = height;
            callVideo.setLayoutParams(size);
        }
        callVideo.setVisibility(inCall ? View.VISIBLE : View.GONE);
        remoteVideo.setAlpha(visible ? 1f : 0f);
        remoteVideo.setImportantForAccessibility(visible ? View.IMPORTANT_FOR_ACCESSIBILITY_YES
            : View.IMPORTANT_FOR_ACCESSIBILITY_NO);

        if (callCameraPreview != null) {
            if (inCall && (local || callCameraPending != null)) {
                callCameraPreview.setVisibility(View.VISIBLE);
                updateCallCameraPreview();
            } else {
                releaseCallCameraPreview();
            }
        }
        if (engine == null) return;
        // Bind only usable surfaces. Android may recreate them when opening or resuming the call screen.
        SurfaceTexture rendered = visible && remoteVideo.isAvailable() && remoteVideo.getHeight() == height
            ? remoteVideo.getSurfaceTexture() : null;
        if (rendered != null && rendered != callVideoSurface) {
            engine.setNativeVideoWindowId(BuildConfig.VIDEO_ICE_LAB || BuildConfig.CALL_CAMERA_SURFACE
                ? remoteVideo : rendered);
            callVideoSurface = rendered;
            if (BuildConfig.VIDEO_ICE_LAB) sip.videoDiagnostic("Superfície de vídeo da chamada vinculada ao SDK.");
            if (remote) sip.resetRemoteVideo(current());
        }
    }

    private void updateCallCameraPreview() {
        SurfaceTexture texture = callCameraPreview.isAvailable() ? callCameraPreview.getSurfaceTexture() : null;
        if (callCameraPending != null) {
            Call call = callCameraPending;
            if (!canStartCamera(call) || android.os.SystemClock.elapsedRealtime() >= callCameraWaitUntil) {
                releaseCallCameraPreview();
                sip.videoDiagnostic("A superfície da miniatura não ficou disponível para a chamada.");
                return;
            }
            if (texture == null) return;
            callCameraPending = null;
            callCameraPreviewTexture = texture;
            callCameraPreviewSurface = new android.view.Surface(texture);
            callCameraBeforeFrame = texture.getTimestamp();
            callCameraFrameLogged = false;
            callCameraPreviewCore = sip.core;
            callCameraPreviewCore.usePreviewWindow(true);
            callCameraPreviewCore.setNativePreviewWindowId(callCameraPreviewSurface);
            sip.videoDiagnostic("Superfície da miniatura entregue ao renderizador.");
            applyCameraToggle(call);
        } else if (texture != callCameraPreviewTexture) {
            sip.stopCamera();
            releaseCallCameraPreview();
        } else if (texture != null && !callCameraFrameLogged && texture.getTimestamp() != 0L
                && texture.getTimestamp() != callCameraBeforeFrame) {
            callCameraFrameLogged = true;
            sip.videoDiagnostic("Primeiro quadro exibido na miniatura local.");
        }
    }

    private void releaseCallCameraPreview() {
        callCameraPending = null;
        if (callCameraPreviewSurface != null) {
            if (callCameraPreviewCore != null && callCameraPreviewCore == sip.core) {
                callCameraPreviewCore.setNativePreviewWindowId(null);
                callCameraPreviewCore.usePreviewWindow(false);
            }
            callCameraPreviewSurface.release();
            callCameraPreviewSurface = null;
            callCameraPreviewTexture = null;
            callCameraPreviewCore = null;
        }
        if (callCameraPreview.getVisibility() != View.INVISIBLE) callCameraPreview.setVisibility(View.INVISIBLE);
    }

    private void stopLocalCameraLab() {
        if (localCameraCall == null) return;
        localCameraCall = null;
        localCameraLab.stop();
    }

    private void copyVideoDiagnostic() {
        android.content.ClipboardManager clipboard = getSystemService(android.content.ClipboardManager.class);
        if (clipboard == null) return;
        clipboard.setPrimaryClip(android.content.ClipData.newPlainText("Diagnóstico de vídeo", sip.videoDiagnostic()));
        message("Diagnóstico de vídeo copiado.");
    }

    private static final class CameraPreview extends CaptureTextureView {
        CameraPreview(android.content.Context context) {
            super(context);
            mDisplayMode = DisplayMode.BLACK_BARS;
            mAlignTopRight = false;
        }

        boolean fitDefinition(org.linphone.core.VideoDefinition definition) {
            android.util.Size size = getPreviewVideoSize();
            if (size.getWidth() > 0 && size.getHeight() > 0) return true;
            if (definition == null || definition.getWidth() <= 0 || definition.getHeight() <= 0) return false;
            setAspectRatio(definition.getWidth(), definition.getHeight());
            return true;
        }
    }

    private void placeCall(String destination) {
        if (sip.core == null || current() != null) return;
        if (!PhoneService.allowMicrophone()) { message("O serviço de telefonia ainda está iniciando."); return; }
        sip.prepareCallAudio();
        if (sip.core.invite(destination) == null) sip.finishCallAudio();
    }

    private void answer(Call call) {
        answerOnPermission = call;
        permission(22, () -> {
            answerOnPermission = null;
            accept(call);
        });
    }

    private void accept(Call call) {
        if (!SipSession.live(call) || !SipSession.isIncoming(call.getState())) return;
        if (!PhoneService.allowMicrophone()) { message("O serviço de telefonia ainda está iniciando."); return; }
        sip.prepareCallAudio();
        if (call.accept() != 0) sip.finishCallAudio();
    }

    private String destination() { return addressFor(number.getText().toString()); }

    private String addressFor(String value) {
        if (!value.matches("\\+?[0-9*#]{1,32}")) throw new IllegalArgumentException();
        return "sip:" + value.replace("#", "%23") + "@" + sip.domain;
    }

    private void connect(JSONObject profile) throws Exception { connect(profile, MediaOptions.load(this, profile)); }

    private void connect(JSONObject profile, MediaOptions options) throws Exception {
        sip.connect(this, profile, options);
    }

    private Call current() {
        Call incoming = sip.incoming();
        return incoming != null ? incoming : sip.current();
    }

    private void update() {
        if (selectedTab == 1 && !showingCall && android.os.SystemClock.elapsedRealtime() >= nextDirectoryUpdate)
            refreshDirectory();
        if (!transferState.getText().toString().equals(sip.transferStatus)) transferState.setText(sip.transferStatus);
        boolean registered = !applyingMedia && sip.account != null && sip.account.getState() == RegistrationState.Ok;
        Call call = current();
        if (!SipSession.live(call)) call = null;
        if (call == null && SipSession.live(sip.original)) call = sip.original;
        boolean callVisible = call != null;
        if (callVisible) stopMediaTests();
        if (showingCall != callVisible) showCall(callVisible);
        if (localCameraCall != null && (!localCameraCall.equals(call) || !canStartCamera(call))) stopLocalCameraLab();
        boolean receivingVideo = !BuildConfig.LOCAL_CAMERA_LAB && sip.receivingVideo(call)
            && !SipSession.isIncoming(call.getState());
        showCallVideo(callVisible, receivingVideo, sip.sendingVideo(call));
        sip.sampleVideo(call);
        boolean waitingForVideo = receivingVideo && !sip.recoverRemoteVideo(call);
        status.setText(applyingMedia ? "Verificando o registro SIP…" : sip.extension == null ? "Ramal não configurado"
            : "Ramal " + sip.extension + " · " + (registered ? "Disponível"
            : sip.account != null && sip.account.getState() == RegistrationState.Failed ? "Falha no registro" : "Registrando"));
        design.enabled(dial, registered && !callVisible);
        if (!callVisible) return;

        Call.State state = call.getState();
        boolean incoming = SipSession.isIncoming(state);
        boolean active = state == Call.State.StreamsRunning;
        boolean paused = state == Call.State.Paused;
        boolean connected = active || paused || state == Call.State.Pausing || state == Call.State.Resuming
            || state == Call.State.PausedByRemote || state == Call.State.Connected || call.getDuration() > 0;
        renderCaller(call);
        callState.setText(waitingForVideo ? "Aguardando imagem da outra pessoa"
            : incoming ? "Chamada recebida"
            : paused || state == Call.State.PausedByRemote ? "Em espera"
            : active ? "Em chamada"
            : state == Call.State.OutgoingRinging || state == Call.State.OutgoingEarlyMedia ? "Chamando…"
            : state == Call.State.Pausing ? "Colocando em espera…" : "Conectando…");
        int seconds = Math.max(0, call.getDuration());
        callTime.setText(String.format(java.util.Locale.ROOT, "%02d:%02d", seconds / 60, seconds % 60));
        callTime.setVisibility(connected ? View.VISIBLE : View.GONE);
        answer.setVisibility(incoming ? View.VISIBLE : View.GONE);
        end.setText(incoming ? "Recusar" : "Desligar");
        callControls.setVisibility(connected || sip.original != null ? View.VISIBLE : View.GONE);
        design.enabled(camera, active && sip.original == null && (BuildConfig.LOCAL_CAMERA_LAB || sip.core.videoSupported()));
        boolean cameraOn = BuildConfig.LOCAL_CAMERA_LAB ? localCameraCall != null : sip.sendingVideo(call);
        String cameraLabel = BuildConfig.LOCAL_CAMERA_LAB
            ? (cameraOn ? "Fechar câmera local" : "Ver câmera local")
            : (cameraOn ? "Desligar câmera" : "Ligar câmera");
        if (!cameraLabel.contentEquals(camera.getText())) camera.setText(cameraLabel);
        updateToggle(camera, cameraOn);
        design.enabled(end, incoming || sip.original == null);
        design.enabled(hold, sip.original == null && (active || paused));
        hold.setText(paused ? "Retomar" : "Espera");
        updateToggle(hold, paused);
        design.enabled(mute, active);
        boolean muted = !sip.core.isMicEnabled();
        mute.setContentDescription(muted ? "Reativar microfone" : "Silenciar microfone");
        updateToggle(mute, muted);
        design.enabled(keypad, active);
        design.enabled(speaker, connected);
        updateToggle(speaker, isSpeaker(call.getOutputAudioDevice()));
        design.enabled(transfer, active || sip.original != null);
        design.enabled(direct, active && sip.original == null);
        design.enabled(consult, active && sip.original == null);
        design.enabled(cancel, sip.canCancel());
        design.enabled(complete, sip.canComplete());
        if (!active && openedCallPanel == keypadPanel) openCallPanel(null);
    }

    private void renderCaller(Call call) {
        Address peer = call.getRemoteAddress();
        String name = peer == null ? "" : peer.getDisplayName();
        String digits = peer == null ? "" : peer.getUsername();
        if (digits == null) digits = "";
        if (name == null || name.trim().isEmpty()) name = digits;
        if (name.isEmpty()) name = "Número desconhecido";
        callName.setText(name);
        callNumber.setText(digits);
        callNumber.setVisibility(digits.isEmpty() || name.equals(digits) ? View.GONE : View.VISIBLE);
        String initials = "";
        for (String word : name.trim().split("\\s+")) {
            if (!word.isEmpty() && Character.isLetter(word.codePointAt(0))) {
                initials += new String(Character.toChars(word.codePointAt(0)));
                if (initials.codePointCount(0, initials.length()) == 2) break;
            }
        }
        avatar.setText(initials.isEmpty() ? "☎" : initials.toUpperCase(java.util.Locale.ROOT));
    }

    private void updateToggle(Button button, boolean active) {
        if (button.isSelected() == active) return;
        button.setSelected(active);
        design.button(button, active ? PhoneDesign.CALL_SELECTED : PhoneDesign.CALL_BUTTON,
            active ? PhoneDesign.LIME : PhoneDesign.WHITE, 0, 14);
        button.setMinimumHeight(design.dp(64));
        button.getCompoundDrawables()[1].setTint(active ? PhoneDesign.LIME : PhoneDesign.WHITE);
    }

    private static boolean isSpeaker(AudioDevice device) {
        return device != null && device.getType() == AudioDevice.Type.Speaker;
    }

    private boolean hasBluetoothPermission() {
        return android.os.Build.VERSION.SDK_INT < 31
            || checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED;
    }

    private void allowBluetooth() {
        if (!hasBluetoothPermission()) {
            requestPermissions(new String[]{Manifest.permission.BLUETOOTH_CONNECT}, BLUETOOTH_PERMISSION);
        } else {
            if (sip.core != null) sip.core.reloadSoundDevices();
            message("Bluetooth para chamadas autorizado. Use Áudio → Saída de áudio durante a chamada.");
        }
    }

    private void chooseCallAudio() {
        Call call = current();
        if (call == null) return;
        AudioDevice active = call.getOutputAudioDevice();
        java.util.List<AudioDevice> routes = new java.util.ArrayList<>();
        java.util.List<String> labels = new java.util.ArrayList<>();
        int checked = -1;
        for (AudioDevice device : sip.core.getExtendedAudioDevices()) {
            if (!device.hasCapability(AudioDevice.Capabilities.CapabilityPlay)
                    || device.getType() == AudioDevice.Type.BluetoothA2DP) continue;
            if (active != null && device.getId().equals(active.getId())) checked = routes.size();
            routes.add(device);
            labels.add(device.getDeviceName());
        }
        if (routes.isEmpty()) {
            message("O aparelho não disponibilizou saídas para a chamada.");
            return;
        }
        AlertDialog.Builder picker = new AlertDialog.Builder(this).setTitle("Saída de áudio")
            .setSingleChoiceItems(labels.toArray(new String[0]), checked, (dialog, index) -> {
                dialog.dismiss();
                if (!call.equals(current())) return;
                if (!sip.selectCallAudio(call, routes.get(index)))
                    message("O Bluetooth não disponibilizou microfone para a chamada.");
            }).setNegativeButton("Fechar", null);
        if (!hasBluetoothPermission()) picker.setNeutralButton("Autorizar Bluetooth", (dialog, which) -> allowBluetooth());
        picker.show();
    }

    private void toggleSpeaker() {
        Call call = current();
        if (call == null) return;
        AudioDevice currentOutput = call.getOutputAudioDevice();
        if (!isSpeaker(currentOutput)) {
            for (AudioDevice device : sip.core.getAudioDevices()) {
                if (isSpeaker(device) && device.hasCapability(AudioDevice.Capabilities.CapabilityPlay)) {
                    previousOutput = currentOutput == null ? null : currentOutput.getId();
                    sip.selectCallAudio(call, device);
                    return;
                }
            }
        } else {
            AudioDevice earpiece = null;
            for (AudioDevice device : sip.core.getExtendedAudioDevices()) {
                if (!device.hasCapability(AudioDevice.Capabilities.CapabilityPlay)) continue;
                if (device.getId().equals(previousOutput) && !isSpeaker(device)) {
                    if (sip.selectCallAudio(call, device)) return;
                }
                if (device.getType() == AudioDevice.Type.Earpiece) earpiece = device;
            }
            if (earpiece != null) {
                sip.selectCallAudio(call, earpiece);
                return;
            }
        }
        message("O aparelho não disponibilizou essa saída de áudio.");
    }

    @Override protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        handleIntent(intent);
    }

    @Override protected void onStart() {
        super.onStart();
        PhoneService.ensure(this);
        ui.post(refresh);
    }
    @Override protected void onStop() {
        ui.removeCallbacks(refresh);
        stopMediaTests();
        stopLocalCameraLab();
        sip.stopCamera();
        showCallVideo(false, false, false);
        super.onStop();
    }
    @Override protected void onDestroy() {
        ui.removeCallbacksAndMessages(null);
        super.onDestroy();
    }

    private void handleIntent(Intent intent) {
        if (intent != null && (PhoneService.ANSWER.equals(intent.getAction()) || PhoneService.SHOW.equals(intent.getAction()))) {
            Call call = PhoneService.incomingFor(intent.getStringExtra(PhoneService.CALL_ID));
            if (call != null) {
                if (android.os.Build.VERSION.SDK_INT >= 27) {
                    setShowWhenLocked(true);
                    setTurnScreenOn(true);
                }
                if (PhoneService.ANSWER.equals(intent.getAction())) ui.post(() -> answer(call));
            }
        } else activate(intent);
    }

    private void askForNotifications() {
        if (android.os.Build.VERSION.SDK_INT < 33 || checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED
            || getPreferences(MODE_PRIVATE).getBoolean("notifications-asked", false)) return;
        getPreferences(MODE_PRIVATE).edit().putBoolean("notifications-asked", true).apply();
        requestPermissions(new String[]{Manifest.permission.POST_NOTIFICATIONS}, NOTIFICATION_PERMISSION);
    }

    private void stopMediaTests() {
        if (mediaTestDialog != null) {
            AlertDialog active = mediaTestDialog;
            finishMediaTest(active);
            active.dismiss();
        }
        if (speakerTest != null) {
            speakerTest.release();
            speakerTest = null;
        }
    }

    private void finishMediaTest(AlertDialog dialog) {
        if (mediaTestDialog != dialog) return;
        mediaTestDialog = null;
        Runnable release = releaseMediaTest;
        releaseMediaTest = null;
        if (release != null) release.run();
    }

    private void testSpeaker() {
        if (current() != null) { message("Finalize a chamada para testar o áudio."); return; }
        stopMediaTests();
        try {
            ToneGenerator tone = new ToneGenerator(AudioManager.STREAM_MUSIC, 60);
            speakerTest = tone;
            if (!tone.startTone(ToneGenerator.TONE_PROP_BEEP2, 750)) {
                stopMediaTests();
                message("Não foi possível reproduzir o som de teste.");
                return;
            }
            ui.postDelayed(() -> { if (speakerTest == tone) stopMediaTests(); }, 900);
        } catch (RuntimeException error) { message("Não foi possível reproduzir o som de teste."); }
    }

    private void requestMediaTest(boolean cameraTest) {
        String permission = cameraTest ? Manifest.permission.CAMERA : Manifest.permission.RECORD_AUDIO;
        if (checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED) showMediaTest(cameraTest);
        else requestPermissions(new String[]{permission}, cameraTest ? CAMERA_TEST_PERMISSION : MICROPHONE_TEST_PERMISSION);
    }

    private void showMediaTest(boolean cameraTest) {
        org.linphone.core.Core engine = sip.core;
        if (engine == null || current() != null) {
            message("Ative o ramal e deixe a linha livre para fazer o teste.");
            return;
        }
        stopMediaTests();
        AlertDialog.Builder builder = new AlertDialog.Builder(this)
            .setTitle(cameraTest ? "Teste de câmera" : "Teste de microfone")
            .setPositiveButton("Encerrar teste", null);
        CameraPreview preview = cameraTest ? new CameraPreview(this) : null;
        if (cameraTest) {
            if (!sip.selectCamera()) { message("Nenhuma câmera disponível no aparelho."); return; }
            FrameLayout surface = new FrameLayout(this);
            surface.setBackgroundColor(android.graphics.Color.BLACK);
            surface.addView(preview, new FrameLayout.LayoutParams(-1, design.dp(240)));
            builder.setView(surface);
        } else {
            builder.setMessage("Fale normalmente e ouça sua voz. Para evitar retorno, use fones ou reduza o volume.");
        }
        AlertDialog dialog = builder.create();
        mediaTestDialog = dialog;
        releaseMediaTest = () -> {
            if (sip.core != engine) return;
            if (cameraTest) {
                engine.setVideoPreviewEnabled(false);
                engine.setNativePreviewWindowId(null);
                engine.usePreviewWindow(false);
            } else {
                engine.stopEchoTester();
            }
        };
        dialog.setOnDismissListener(event -> finishMediaTest(dialog));
        dialog.show();
        if (cameraTest) {
            preview.post(() -> {
                if (mediaTestDialog != dialog || sip.core != engine || current() != null) return;
                engine.usePreviewWindow(true);
                engine.setNativePreviewWindowId(preview);
                engine.setVideoPreviewEnabled(true);
                ui.post(new Runnable() {
                    @Override public void run() {
                        if (mediaTestDialog != dialog || sip.core != engine) return;
                        if (!preview.fitDefinition(engine.getCurrentPreviewVideoDefinition())) ui.postDelayed(this, 120);
                    }
                });
            });
        } else if (engine.startEchoTester(16000) < 0) {
            dialog.dismiss();
            message("Não foi possível iniciar o teste do microfone.");
            return;
        }
        ui.postDelayed(() -> { if (mediaTestDialog == dialog) dialog.dismiss(); }, 20000);
    }

    private void addGain(LinearLayout parent, String label, boolean microphone) {
        boolean inCall = parent == audioPanel;
        TextView title = design.text(label + " · 0 dB", 13, inCall ? PhoneDesign.CALL_TEXT : design.ink, true);
        parent.addView(title);
        LinearLayout row = new LinearLayout(this);
        parent.addView(row);
        SeekBar slider = new SeekBar(this);
        slider.setContentDescription(label);
        slider.setMax(30);
        slider.setProgress((microphone ? sip.micGain : sip.speakerGain) + 20);
        java.util.List<SeekBar> linked = microphone ? micSliders : speakerSliders;
        linked.add(slider);
        row.addView(slider, new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 2));
        if (inCall) callButton(row, "Restaurar", () -> slider.setProgress(20));
        else button(row, "Restaurar", () -> slider.setProgress(20));
        slider.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onProgressChanged(SeekBar view, int value, boolean user) {
                if (microphone) sip.micGain = value - 20; else sip.speakerGain = value - 20;
                title.setText(label + " · " + (value - 20) + " dB");
                for (SeekBar sibling : linked) if (sibling.getProgress() != value) sibling.setProgress(value);
                sip.applyGains();
            }
            public void onStartTrackingTouch(SeekBar view) {}
            public void onStopTrackingTouch(SeekBar view) {}
        });
    }

    private Spinner mediaPicker(LinearLayout parent, String label, String[] items, int selected) {
        TextView title = new TextView(this);
        title.setText(label);
        parent.addView(title);
        Spinner picker = new Spinner(this);
        ArrayAdapter<String> adapter = new ArrayAdapter<>(this, android.R.layout.simple_spinner_item, items);
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);
        picker.setAdapter(adapter);
        picker.setSelection(selected);
        picker.setContentDescription(label);
        parent.addView(picker);
        return picker;
    }

    private Spinner mediaDevice(LinearLayout parent, String label, boolean microphone, String saved, java.util.List<String> ids) {
        java.util.List<String> labels = new java.util.ArrayList<>();
        ids.add("");
        labels.add("Padrão do sistema");
        for (AudioDevice device : sip.core.getExtendedAudioDevices()) {
            if (!device.hasCapability(microphone ? AudioDevice.Capabilities.CapabilityRecord : AudioDevice.Capabilities.CapabilityPlay)) continue;
            ids.add(device.getId());
            labels.add(device.getDeviceName());
        }
        return mediaPicker(parent, label, labels.toArray(new String[0]), Math.max(0, ids.indexOf(saved)));
    }

    private void settings() {
        if (sip.profile == null || sip.core == null) { message("Ative o ramal para configurar a telefonia."); return; }
        if (applyingMedia || current() != null || sip.original != null) { message("Aguarde o ramal ficar livre."); return; }
        ScrollView scroll = new ScrollView(this);
        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        int gap = Math.round(20 * getResources().getDisplayMetrics().density);
        content.setPadding(gap, gap, gap, gap);
        scroll.addView(content);
        java.util.List<String> inputs = new java.util.ArrayList<>(), outputs = new java.util.ArrayList<>();
        Spinner capture = mediaDevice(content, "Microfone", true, sip.media.capture, inputs);
        Spinner playback = mediaDevice(content, "Alto-falante", false, sip.media.playback, outputs);
        Spinner transport = mediaPicker(content, "Transporte SIP", MediaOptions.TRANSPORT_LABELS, sip.media.transport);
        EditText port = new EditText(this);
        port.setHint("Porta do servidor SIP");
        port.setContentDescription("Porta do servidor SIP para transporte manual");
        port.setInputType(InputType.TYPE_CLASS_NUMBER);
        port.setText(Integer.toString(sip.media.port));
        content.addView(port);
        Spinner codec = mediaPicker(content, "Perfil de codecs, por prioridade", MediaOptions.CODEC_LABELS, sip.media.codecs);
        Spinner dtmf = mediaPicker(content, "Método DTMF", MediaOptions.DTMF_LABELS, sip.media.dtmf);
        AlertDialog dialog = new AlertDialog.Builder(this).setTitle("Áudio e telefonia").setView(scroll)
            .setPositiveButton("Aplicar", null).setNegativeButton("Cancelar", null).create();
        dialog.setOnShowListener(event -> dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(button -> {
            if (current() != null || sip.original != null || applyingMedia) { message("O ramal está ocupado."); return; }
            MediaOptions next = new MediaOptions();
            next.transport = transport.getSelectedItemPosition();
            try {
                next.port = next.transport == 0 ? sip.profile.getInt("port") : Integer.parseInt(port.getText().toString());
                if (next.port < 1 || next.port > 65535) throw new IllegalArgumentException();
            } catch (Exception error) { port.setError("Use uma porta de 1 a 65535."); return; }
            next.codecs = codec.getSelectedItemPosition();
            next.dtmf = dtmf.getSelectedItemPosition();
            next.capture = inputs.get(capture.getSelectedItemPosition());
            next.playback = outputs.get(playback.getSelectedItemPosition());
            dialog.dismiss();
            tryMedia(sip.profile, sip.media, next);
        }));
        visibleDialog = dialog;
        dialog.show();
    }

    private void tryMedia(JSONObject profile, MediaOptions previous, MediaOptions next) {
        applyingMedia = true;
        status.setText("Verificando o registro SIP…");
        try { connect(profile, next); }
        catch (Exception error) { restoreMedia(profile, previous); return; }
        ui.postDelayed(new Runnable() {
            private int attempts = 50;
            @Override public void run() {
                if (isFinishing() || isDestroyed()) return;
                if (sip.account != null && sip.account.getState() == RegistrationState.Ok) {
                    next.save(PhoneActivity.this, profile);
                    applyingMedia = false;
                } else if (sip.account == null || sip.account.getState() == RegistrationState.Failed || --attempts < 0) {
                    restoreMedia(profile, previous);
                } else ui.postDelayed(this, 250);
            }
        }, 250);
    }

    private void restoreMedia(JSONObject profile, MediaOptions previous) {
        try { connect(profile, previous); message("O PABX não confirmou o registro. Opções anteriores restauradas."); }
        catch (Exception error) { message("Não foi possível restaurar o registro. Abra as configurações ou reative o ramal."); }
        finally { applyingMedia = false; }
    }

    private void directory() {
        recordTitle.setText("Contatos da empresa");
        if (directoryOwner != sip.profile) {
            pbxContacts = new JSONArray();
            directoryOwner = sip.profile;
        }
        showDirectory();
        refreshDirectory();
    }

    private void refreshDirectory() {
        nextDirectoryUpdate = android.os.SystemClock.elapsedRealtime() + 60000;
        JSONObject requested = sip.profile;
        if (directoryLoading || requested == null || !requested.has("directory_token")) return;
        directoryLoading = true;
        new Thread(() -> {
            try {
                JSONArray data = Enrollment.directory(requested);
                ui.post(() -> {
                    directoryLoading = false;
                    if (isDestroyed() || requested != sip.profile) return;
                    boolean changed = directoryOwner != requested || !data.toString().equals(pbxContacts.toString());
                    directoryOwner = requested;
                    pbxContacts = data;
                    if (changed && selectedTab == 1) showDirectory();
                });
            } catch (Exception error) {
                ui.post(() -> directoryLoading = false);
            }
        }, "Contatos").start();
    }

    private JSONObject personalContacts() {
        try { return new JSONObject(getPreferences(MODE_PRIVATE).getString("personal-contacts", "{}")); }
        catch (org.json.JSONException error) { return new JSONObject(); }
    }

    private void showDirectory() {
        recordList.removeAllViews();
        LinearLayout actions = row(recordList);
        button(actions, "Novo contato", () -> editPersonal(null));
        button(actions, "Atualizar PABX", this::refreshDirectory);
        java.util.List<String> labels = new java.util.ArrayList<>(), numbers = new java.util.ArrayList<>();
        for (int index = 0; index < pbxContacts.length(); index++) {
            JSONObject item = pbxContacts.optJSONObject(index);
            if (item == null || item.optString("number").isEmpty()) continue;
            String value = item.optString("number");
            numbers.add(value);
            labels.add(item.optString("name", value) + " · " + value + " · " + item.optString("type"));
        }
        int pbxCount = labels.size();
        JSONObject personal = personalContacts();
        for (java.util.Iterator<String> keys = personal.keys(); keys.hasNext();) {
            String value = keys.next();
            numbers.add(value);
            labels.add(personal.optString(value) + " · " + value + " · Pessoal");
        }
        showNumbers(labels.toArray(new String[0]), numbers.toArray(new String[0]), pbxCount);
    }

    private void editPersonal(String previous) {
        JSONObject personal = personalContacts();
        LinearLayout form = column(16);
        EditText name = new EditText(this);
        name.setHint("Nome");
        name.setSingleLine();
        if (previous != null) name.setText(personal.optString(previous));
        form.addView(name);
        EditText digits = new EditText(this);
        digits.setHint("Número");
        digits.setInputType(InputType.TYPE_CLASS_PHONE);
        if (previous != null) digits.setText(previous);
        form.addView(digits);
        AlertDialog.Builder editor = new AlertDialog.Builder(this)
            .setTitle(previous == null ? "Novo contato pessoal" : "Editar contato pessoal")
            .setView(form).setNegativeButton("Cancelar", null).setPositiveButton("Salvar", null);
        if (previous != null) editor.setNeutralButton("Excluir", (dialog, which) -> {
            personal.remove(previous);
            savePersonal(personal);
        });
        showDialog(editor);
        AlertDialog editing = visibleDialog;
        editing.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(view -> {
            String caption = name.getText().toString().trim(), value = digits.getText().toString().trim();
            if (caption.isEmpty() || caption.length() > 100) { name.setError("Informe um nome de até 100 caracteres."); return; }
            if (!value.matches("\\+?[0-9*#]{1,32}")) { digits.setError("Informe um número válido."); return; }
            try {
                if (previous != null && !previous.equals(value)) personal.remove(previous);
                personal.put(value, caption);
                savePersonal(personal);
                editing.dismiss();
            } catch (org.json.JSONException error) { message("Não foi possível salvar o contato."); }
        });
    }

    private void savePersonal(JSONObject personal) {
        getPreferences(MODE_PRIVATE).edit().putString("personal-contacts", personal.toString()).apply();
        showDirectory();
    }

    private void history() {
        recordTitle.setText("Histórico deste aparelho");
        recordList.removeAllViews();
        if (sip.core == null || sip.profile == null) {
            addText(recordList, "Ative o ramal para consultar o histórico.");
            return;
        }
        java.util.List<String> labels = new java.util.ArrayList<>(), numbers = new java.util.ArrayList<>();
        for (CallLog log : sip.core.getCallLogs()) {
            Address local = log.getLocalAddress(), remote = log.getRemoteAddress();
            if (local == null || remote == null || !sip.profile.optString("username").equals(local.getUsername())
                || !sip.profile.optString("server").equalsIgnoreCase(local.getDomain()) || remote.getUsername() == null) continue;
            String value = remote.getUsername();
            numbers.add(value);
            labels.add(value + " · " + (log.getDir() == Call.Dir.Outgoing ? "Saída" : log.getDuration() > 0 ? "Recebida" : "Não atendida")
                + " · " + java.text.DateFormat.getDateTimeInstance().format(new java.util.Date(log.getStartDate() * 1000)));
        }
        showNumbers(labels.toArray(new String[0]), numbers.toArray(new String[0]), -1);
    }

    private void showNumbers(String[] labels, String[] numbers, int pbxCount) {
        if (isFinishing() || isDestroyed()) return;
        if (labels.length == 0) {
            addText(recordList, "Nenhum registro disponível.");
            return;
        }
        EditText search = new EditText(this);
        search.setSingleLine();
        search.setHint("Buscar por nome ou número");
        if (pbxCount >= 0) search.setText(directoryFilter);
        design.input(search);
        recordList.addView(search);
        LinearLayout rows = column(0);
        recordList.addView(rows);
        Runnable filter = () -> {
            String term = search.getText().toString().trim().toLowerCase(java.util.Locale.ROOT);
            rows.removeAllViews();
            int count = 0;
            for (int index = 0; index < labels.length; index++) {
                if (!labels[index].toLowerCase(java.util.Locale.ROOT).contains(term)) continue;
                if (++count > 60) {
                    addText(rows, "Use a busca para ver os demais registros.");
                    break;
                }
                String selected = numbers[index];
                boolean personal = pbxCount >= 0 && index >= pbxCount;
                Button item = button(rows, labels[index], () -> showDialog(new AlertDialog.Builder(this)
                    .setTitle(selected).setItems(personal
                        ? new String[]{"Usar no discador", "Usar na transferência", "Editar contato pessoal"}
                        : new String[]{"Usar no discador", "Usar na transferência"}, (dialog, choice) -> {
                        if (choice == 0) {
                            number.setText(selected);
                            showTab(0);
                        } else if (choice == 1) {
                            target.setText(selected);
                            message("Destino preenchido para a próxima transferência.");
                        } else editPersonal(selected);
                    })));
                item.setGravity(Gravity.CENTER_VERTICAL | Gravity.START);
                item.setPadding(design.dp(12), design.dp(5), design.dp(10), design.dp(5));
            }
            if (count == 0) addText(rows, "Nenhum registro corresponde à busca.");
        };
        search.addTextChangedListener(new android.text.TextWatcher() {
            public void beforeTextChanged(CharSequence text, int start, int count, int after) {}
            public void onTextChanged(CharSequence text, int start, int before, int count) {
                if (pbxCount >= 0) directoryFilter = text.toString();
                filter.run();
            }
            public void afterTextChanged(android.text.Editable text) {}
        });
        filter.run();
    }

    private void activate(Intent intent) {
        if (intent == null || intent.getData() == null || activating) return;
        final Enrollment activation;
        try { activation = new Enrollment(intent.getData()); }
        catch (RuntimeException error) { message("Este link de ativação é inválido."); return; }
        if (current() != null || applyingMedia) { message("Aguarde o ramal ficar livre para trocar de conta."); return; }
        showDialog(new AlertDialog.Builder(this).setMessage("Ativar o ramal fornecido por " + activation.panel.getAuthority() + "?")
            .setNegativeButton("Cancelar", null).setPositiveButton("Ativar", (dialog, choice) -> {
                activating = true;
                new Thread(() -> {
                    try {
                        JSONObject profile = activation.redeem();
                        ui.post(() -> {
                            if (isFinishing() || isDestroyed()) return;
                            try {
                                if (current() != null) { message("Encerre a chamada e gere um novo código para trocar de conta."); return; }
                                connect(profile);
                                Enrollment.save(this, profile);
                                PhoneService.ensure(this);
                                askForNotifications();
                                if (selectedTab == 1 || selectedTab == 2) showTab(selectedTab);
                            }
                            catch (Exception error) { message("Não foi possível configurar a conta SIP."); }
                            finally { activating = false; }
                        });
                    } catch (Exception error) {
                        ui.post(() -> { activating = false; message("Confira a conexão e gere um novo código no painel."); });
                    }
                }, "Ativação SIP").start();
            }));
    }

    private void message(String text) {
        if (!isFinishing() && !isDestroyed())
            showDialog(new AlertDialog.Builder(this).setMessage(text).setPositiveButton("OK", null));
    }
}
