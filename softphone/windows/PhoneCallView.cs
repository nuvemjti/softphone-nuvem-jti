using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class Phone
{
    private static readonly Color CallBackground = Color.FromArgb(37, 25, 51);
    private static readonly Color CallSurface = Color.FromArgb(52, 34, 70);
    private static readonly Color CallControl = Color.FromArgb(78, 51, 100);
    private static readonly Color CallSecondary = Color.FromArgb(221, 204, 235);
    private Control phoneShell;
    private TableLayoutPanel callScreen, callControls, callPanels;
    private TableLayoutPanel callKeypad, callTransfer;
    private FlowLayoutPanel callAudio;
    private Label callPerson, callNumber, callPhase, callAvatar, callDuration;
    private Button mute, keypadButton, transferButton, audioButton;
    private Button cameraButton;
    private Panel callVideo, remoteVideo, localVideo;
    private RowStyle videoRow;
    private bool micMuted, showingCall;

    private void BuildCallScreen()
    {
        callScreen = Table(1, 2);
        callScreen.Tag = "call-screen";
        callScreen.Name = "CallScreen";
        callScreen.AccessibleName = "Ligação";
        callScreen.BackColor = CallBackground;
        callScreen.Padding = new Padding(14, 12, 14, 12);
        callScreen.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        callScreen.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        Controls.Add(callScreen);
        callScreen.Hide();

        var scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = CallBackground, Margin = Padding.Empty };
        callScreen.Controls.Add(scroller, 0, 0);
        var body = Table(1, 4);
        body.AutoSize = true;
        body.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        body.Dock = DockStyle.Top;
        body.BackColor = CallBackground;
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 204));
        videoRow = new RowStyle(SizeType.Absolute, 0);
        body.RowStyles.Add(videoRow);
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        scroller.Controls.Add(body);

        var header = Table(1, 5);
        header.BackColor = CallSurface;
        header.Margin = new Padding(0, 0, 0, 10);
        foreach (int height in new[] { 80, 38, 23, 23, 26 })
            header.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        body.Controls.Add(header, 0, 0);
        var badge = new PhoneCard { BackColor = CallControl, Stroke = CallControl, Width = 62, Height = 62, Radius = 31,
            Anchor = AnchorStyles.None, Margin = Padding.Empty };
        callAvatar = CenterCallLabel("☎", 20, Lime, true);
        callAvatar.BackColor = Color.Transparent;
        badge.Controls.Add(callAvatar);
        header.Controls.Add(badge, 0, 0);
        callPerson = CenterCallLabel("", 22, Color.White, true);
        callNumber = CenterCallLabel("", 10, CallSecondary);
        callPhase = CenterCallLabel("", 10, CallSecondary);
        callDuration = CenterCallLabel("", 12, Lime, true);
        header.Controls.Add(callPerson, 0, 1);
        header.Controls.Add(callNumber, 0, 2);
        header.Controls.Add(callPhase, 0, 3);
        header.Controls.Add(callDuration, 0, 4);
        callVideo = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8), BackColor = Color.Black, Visible = false };
        remoteVideo = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black,
            AccessibleName = "Vídeo da outra pessoa", Visible = false };
        remoteVideo.HandleDestroyed += (sender, args) => sip.SetVideoWindow(IntPtr.Zero);
        remoteVideo.SizeChanged += (sender, args) =>
        {
            if (remoteVideo.IsHandleCreated && remoteVideo.Visible) sip.BindRemoteVideo();
        };
        localVideo = new Panel { Size = new Size(112, 84), BackColor = Color.Black,
            AccessibleName = "Minha câmera", Visible = false };
        localVideo.HandleDestroyed += (sender, args) => sip.SetCallPreviewWindow(IntPtr.Zero);
        callVideo.SizeChanged += (sender, args) => PositionLocalVideo();
        callVideo.Controls.Add(remoteVideo);
        callVideo.Controls.Add(localVideo);
        localVideo.BringToFront();
        body.Controls.Add(callVideo, 0, 1);

        callControls = Table(1, 2);
        callControls.AutoSize = true;
        callControls.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        callControls.Margin = Padding.Empty;
        callControls.BackColor = CallBackground;
        callControls.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        callControls.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        body.Controls.Add(callControls, 0, 2);
        mute = CallButton("Mudo", "\uE74F", () => { micMuted = !micMuted; sip.Mute(micMuted); });
        keypadButton = CallButton("Teclado", "\uE75F", () => ToggleCallPanel(callKeypad));
        audioButton = CallButton("Áudio", "\uE767", () => ToggleCallPanel(callAudio));
        hold = CallButton("Espera", "\uE769", sip.Hold);
        transferButton = CallButton("Transferir", "\uE8AA", () => ToggleCallPanel(callTransfer));
        cameraButton = CallButton("Ligar câmera", "\uE714", () =>
        {
            try
            {
                if (!sip.SendingVideo && !sip.SelectPhysicalCamera())
                    throw new InvalidOperationException("Nenhuma câmera disponível. Confira a câmera e as permissões do Windows.");
                sip.ToggleCamera();
            }
            catch (InvalidOperationException error) { ShowError(error.Message); }
        });
        callControls.Controls.Add(EqualButtons(mute, keypadButton, audioButton), 0, 0);
        callControls.Controls.Add(EqualButtons(hold, transferButton, cameraButton), 0, 1);

        callPanels = Table(1, 1);
        callPanels.AutoSize = true;
        callPanels.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        callPanels.BackColor = CallBackground;
        body.Controls.Add(callPanels, 0, 3);
        callKeypad = Table(3, 4);
        callKeypad.BackColor = CallBackground;
        callKeypad.Height = 164;
        callKeypad.Dock = DockStyle.Top;
        for (int index = 0; index < 3; ++index) callKeypad.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        for (int index = 0; index < 4; ++index) callKeypad.RowStyles.Add(new RowStyle(SizeType.Percent, 25));
        for (int index = 0; index < 12; ++index)
        {
            char digit = "123456789*0#"[index];
            callKeypad.Controls.Add(CallButton(digit.ToString(), "", () => sip.Dtmf(digit)), index % 3, index / 3);
        }
        callTransfer = Table(1, 5);
        callTransfer.BackColor = CallSurface;
        callTransfer.Padding = new Padding(8, 4, 8, 6);
        callTransfer.Height = 180;
        callTransfer.Dock = DockStyle.Top;
        foreach (int height in new[] { 26, 28, 38, 38, 32 })
            callTransfer.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        callTransfer.Controls.Add(CenterCallLabel("Destino da transferência", 10, CallSecondary), 0, 0);
        target.AccessibleName = "Destino da transferência";
        target.Dock = DockStyle.Fill;
        callTransfer.Controls.Add(target, 0, 1);
        transfer = CallButton("Transferir direto", "", () => sip.Transfer(Destination(target.Text)));
        consult = CallButton("Consultar", "", () => sip.Consult(Destination(target.Text)));
        conclude = CallButton("Concluir", "", sip.CompleteConsultation);
        cancel = CallButton("Cancelar consulta", "", sip.CancelConsultation);
        callTransfer.Controls.Add(EqualButtons(transfer, consult), 0, 2);
        callTransfer.Controls.Add(EqualButtons(conclude, cancel), 0, 3);
        transferStatus.AutoSize = false;
        transferStatus.MaximumSize = Size.Empty;
        transferStatus.Dock = DockStyle.Fill;
        transferStatus.ForeColor = CallSecondary;
        callTransfer.Controls.Add(transferStatus, 0, 4);

        callAudio = Stack(CallSurface, 8);
        callAudio.Dock = DockStyle.Top;
        callAudio.Height = 157;
        callAudio.AutoScroll = false;
        speaker = Gain(callAudio, "Volume de quem eu ouço");
        microphone = Gain(callAudio, "Volume do meu microfone");
        speaker.ValueChanged += (sender, args) => ApplyAudio();
        microphone.ValueChanged += (sender, args) => ApplyAudio();
        foreach (Control child in callAudio.Controls)
            if (child is Label) child.ForeColor = CallSecondary;

        answer = CallButton("Atender", PhoneGlyph, sip.Answer);
        answer.BackColor = Lime;
        answer.ForeColor = Ink;
        hangup = CallButton("Desligar", "\uE137", sip.HangUp);
        hangup.BackColor = Color.FromArgb(173, 49, 79);
        var bottom = Table(2, 1);
        bottom.BackColor = CallBackground;
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bottom.Controls.Add(answer, 0, 0);
        bottom.Controls.Add(hangup, 1, 0);
        callScreen.Controls.Add(bottom, 0, 1);
    }

    private Label CenterCallLabel(string text, int size, Color color, bool bold = false)
    {
        return new Label { Text = text, Dock = DockStyle.Fill, AutoEllipsis = true, ForeColor = color,
            TextAlign = ContentAlignment.MiddleCenter, Margin = Padding.Empty,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular) };
    }

    private Button CallButton(string label, string icon, Action action)
    {
        var button = (PhoneButton)ButtonFor(label, action, 0);
        button.Glyph = icon;
        button.Stacked = icon.Length > 0;
        button.DrawBorder = false;
        button.BackColor = CallControl;
        button.ForeColor = Color.White;
        button.Dock = DockStyle.Fill;
        button.Font = new Font("Segoe UI", 9);
        return button;
    }

    private void ToggleCallPanel(Control panel)
    {
        bool close = panel == null || callPanels.Contains(panel);
        callPanels.Controls.Clear();
        if (!close)
        {
            callPanels.Controls.Add(panel, 0, 0);
            ((Panel)callPanels.Parent.Parent).ScrollControlIntoView(panel);
        }
    }

    private void ShowCallActions(bool active)
    {
        if (showingCall == active) return;
        showingCall = active;
        phoneShell.Visible = !active;
        callScreen.Visible = active;
        if (active) callScreen.BringToFront();
        else
        {
            SetVideoVisible(false);
            ToggleCallPanel(null);
            micMuted = false;
            sip.Mute(false);
        }
    }

    private void RenderCallScreen(int state, string displayName, string remote, int elapsed, string codec)
    {
        bool incoming = state == SipCore.Incoming;
        bool calling = state >= SipCore.OutgoingInit && state <= SipCore.OutgoingEarlyMedia;
        bool connected = !calling && !incoming && (state == SipCore.Connected || state == SipCore.Active || state == SipCore.Paused || elapsed > 0);
        string person = string.IsNullOrWhiteSpace(displayName) ? remote : displayName;
        SetCallText(callPerson, string.IsNullOrWhiteSpace(person) ? "Número desconhecido" : person);
        SetCallText(callNumber, person != remote ? remote : "");
        string initials = "";
        foreach (string word in (person ?? "").Split(new[] {' '}, StringSplitOptions.RemoveEmptyEntries))
        {
            if (char.IsLetter(word[0])) initials += char.ToUpperInvariant(word[0]);
            if (initials.Length == 2) break;
        }
        SetCallText(callAvatar, initials.Length == 0 ? "☎" : initials);
        SetCallText(callPhase, incoming ? "Chamada recebida" : state == SipCore.Paused ? "Em espera"
            : connected ? "Em chamada" : state == SipCore.OutgoingRinging ? "Tocando no destino…"
            : state == SipCore.OutgoingEarlyMedia ? "Aguardando atendimento…" : "Conectando…");
        var duration = TimeSpan.FromSeconds(Math.Max(0, elapsed));
        SetCallText(callDuration, !connected ? "" : duration.ToString(elapsed < 3600 ? @"mm\:ss" : @"hh\:mm\:ss")
            + (string.IsNullOrEmpty(codec) ? "" : " · " + codec));
        if (answer.Visible != incoming)
        {
            answer.Visible = incoming;
            var actions = (TableLayoutPanel)hangup.Parent;
            if (incoming)
            {
                actions.SetColumnSpan(hangup, 1);
                actions.SetColumn(hangup, 1);
            }
            else
            {
                actions.SetColumn(hangup, 0);
                actions.SetColumnSpan(hangup, 2);
            }
        }
        SetCallText(hangup, incoming ? "Recusar" : "Desligar");
        SetCallText(mute, micMuted ? "Reativar microfone" : "Mudo");
        mute.ForeColor = micMuted ? Lime : Color.White;
        callControls.Visible = connected || sip.Consulting;
        cameraButton.Visible = sip.VideoAvailable;
        cameraButton.Enabled = state == SipCore.Active && !sip.Consulting;
        SetCallText(cameraButton, sip.SendingVideo ? "Desligar câmera" : "Ligar câmera");
        cameraButton.ForeColor = sip.SendingVideo ? Lime : Color.White;
        bool receivingVideo = connected && Visible && sip.ReceivingVideo;
        SetVideoVisible(Visible && sip.VideoAvailable, receivingVideo, connected && Visible && sip.SendingVideo);
        if (receivingVideo && !sip.RemoteVideoReady) SetCallText(callPhase, "Aguardando imagem da outra pessoa");
        keypadButton.Enabled = state == SipCore.Active;
        transferButton.Enabled = keypadButton.Enabled || sip.Consulting;
        if (!keypadButton.Enabled && callPanels.Contains(callKeypad)) ToggleCallPanel(null);
    }

    private void PositionLocalVideo()
    {
        if (localVideo == null) return;
        localVideo.Location = new Point(Math.Max(0, callVideo.ClientSize.Width - localVideo.Width - 8),
            Math.Max(0, callVideo.ClientSize.Height - localVideo.Height - 8));
    }

    private void SetVideoVisible(bool inCall, bool showRemote = false, bool showLocal = false)
    {
        if (!inCall)
        {
            sip.SetCallPreviewWindow(IntPtr.Zero);
            sip.SetVideoWindow(IntPtr.Zero);
        }
        videoRow.Height = showRemote || showLocal ? 220 : 0;
        callVideo.Visible = showRemote || showLocal;
        remoteVideo.Visible = showRemote;
        localVideo.Visible = showLocal;
        if (showRemote) sip.SetVideoWindow(remoteVideo.Handle);
        if (inCall)
        {
            PositionLocalVideo();
            sip.SetCallPreviewWindow(localVideo.Handle);
        }
    }

    private static void SetCallText(Control control, string value)
    {
        if (control.Text != value) control.Text = value;
    }
}
