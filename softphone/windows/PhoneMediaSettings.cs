using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;

internal sealed partial class Phone
{
    private PhonePreferences preferences = new PhonePreferences();
    private static readonly string[] Protocols = { "", "udp", "tcp", "tls" };
    private static readonly string[] ProtocolLabels = { "Do perfil do PABX", "UDP", "TCP", "TLS" };
    private readonly ComboBox sipProtocol = Picker(), dtmf = Picker(), codecs = Picker();
    private readonly ComboBox input = Picker(), output = Picker(), ring = Picker(), videoDevice = Picker();
    private readonly NumericUpDown sipPort = new NumericUpDown { Minimum = 1, Maximum = 65535, Width = 112 };
    private readonly NumericUpDown ear = new NumericUpDown { Minimum = -20, Maximum = 10, Width = 82 };
    private readonly NumericUpDown mic = new NumericUpDown { Minimum = -20, Maximum = 10, Width = 82 };
    private readonly Label appliedMedia = new Label { Dock = DockStyle.Fill, Margin = new Padding(1, 3, 3, 1) };
    private Button saveMedia;
    private bool applyingMedia;
    private readonly Button[] settingsTabs = new Button[3];
    private readonly Panel[] settingsPages = new Panel[3];
    private Panel settingsBody;
    private TableLayoutPanel settingsFooter;
    private int selectedSettings;

    private static ComboBox Picker(int width = 276)
    {
        return new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
    }

    private void BuildMedia(TableLayoutPanel audio, TableLayoutPanel phone)
    {
        PlaceSetting(audio, MakeField("Microfone", input), 0);
        PlaceSetting(audio, MakeField("Alto-falante", output), 1);
        PlaceSetting(audio, MakeField("Dispositivo de toque", ring), 2);
        audio.Controls.Add(MakeField("Volume de escuta (dB)", ear), 0, 3);
        audio.Controls.Add(MakeField("Ganho do microfone (dB)", mic), 1, 3);
        PlaceSetting(audio, EqualButtons(ButtonFor("Testar alto-falante", TestSpeaker, 0),
            ButtonFor("Testar microfone", () => ShowMediaTest(false), 0)), 4);
        PlaceSetting(audio, MakeField("Câmera", videoDevice), 5);
        PlaceSetting(audio, EqualButtons(ButtonFor("Testar câmera", () => ShowMediaTest(true), 0),
            ButtonFor("Atualizar dispositivos", () => { sip.ReloadDevices(); FillDevices(); }, 0)), 6);
        sipProtocol.Items.AddRange(ProtocolLabels);
        codecs.Items.AddRange(new object[] { "Padrão", "Compatibilidade · G.711 A-law, μ-law", "HD · Opus, G.711 A-law, μ-law" });
        dtmf.Items.AddRange(new object[] { "Padrão", "RFC 4733 · RTP", "SIP INFO", "RTP com fallback SIP INFO" });
        phone.Controls.Add(MakeField("Transporte SIP", sipProtocol), 0, 0);
        phone.Controls.Add(MakeField("Porta do servidor SIP", sipPort), 1, 0);
        PlaceSetting(phone, MakeField("Perfil de codecs, por prioridade", codecs), 1);
        PlaceSetting(phone, MakeField("Método DTMF", dtmf), 2);
        sipProtocol.SelectedIndexChanged += (sender, e) => { sipPort.Enabled = sipProtocol.SelectedIndex > 0; };
        saveMedia = ButtonFor("Aplicar configurações", () => { }, 184);
        saveMedia.Tag = "primary";
        saveMedia.Click += async (sender, e) => await SaveMediaSettings();
        settingsFooter.Controls.Add(EqualButtons(saveMedia), 0, 0);
        settingsFooter.Controls.Add(appliedMedia, 0, 1);
        FillMedia();
    }

    private void TestSpeaker()
    {
        sip.TestPlayback();
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
        var openMixer = MessageBox.Show(this,
            "Você ouviu o som? Se não ouviu, escolha Não para abrir o mixer e conferir o volume do Softphone no Windows.",
            "Teste de alto-falante", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (openMixer != DialogResult.No) return;
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:apps-volume") { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Process.Start(new ProcessStartInfo("sndvol.exe") { UseShellExecute = true });
        }
    }

    private void ShowMediaTest(bool cameraTest)
    {
        using (var dialog = new Form { Text = cameraTest ? "Teste de câmera" : "Teste de microfone",
            ClientSize = new Size(370, cameraTest && Environment.OSVersion.Platform == PlatformID.Win32NT ? 310 : 130), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ShowInTaskbar = false })
        using (var pulse = new Timer { Interval = 150 })
        {
            var guidance = new Label { Dock = DockStyle.Top, Height = 56, Padding = new Padding(12),
                Text = cameraTest ? "Confira sua imagem. O vídeo fica neste computador."
                    : "Fale normalmente para ouvir sua voz. Para evitar retorno, use fones ou reduza o volume." };
            var stop = new Button { Text = "Encerrar teste", DialogResult = DialogResult.Cancel, Dock = DockStyle.Bottom, Height = 38 };
            var surface = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black };
            if (cameraTest && Environment.OSVersion.Platform == PlatformID.Win32NT) dialog.Controls.Add(surface);
            dialog.Controls.Add(guidance);
            dialog.Controls.Add(stop);
            dialog.CancelButton = stop;
            var until = DateTime.UtcNow.AddSeconds(20);
            pulse.Tick += (sender, args) => { if (sip.CallState != 0 || DateTime.UtcNow >= until) dialog.Close(); };
            Exception failure = null;
            dialog.Shown += (sender, args) => {
                try
                {
                    if (cameraTest) sip.StartCameraTest(Environment.OSVersion.Platform == PlatformID.Win32NT ? surface.Handle : new IntPtr(-1), Device(videoDevice));
                    else sip.StartMicrophoneTest();
                    pulse.Start();
                }
                catch (Exception error) { failure = error; dialog.Close(); }
            };
            dialog.FormClosing += (sender, args) => {
                if (cameraTest) sip.StopCameraTest();
                else sip.StopMicrophoneTest();
            };
            try
            {
                dialog.ShowDialog(this);
                if (failure != null) throw failure;
            }
            finally
            {
                if (cameraTest) sip.StopCameraTest();
                else sip.StopMicrophoneTest();
            }
        }
    }

    private static TableLayoutPanel SettingsGrid(params int[] heights)
    {
        var grid = Table(2, heights.Length);
        grid.Dock = DockStyle.Top;
        grid.Margin = Padding.Empty;
        grid.Padding = new Padding(0, 7, 0, 0);
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        int height = grid.Padding.Vertical;
        foreach (int row in heights)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, row));
            height += row;
        }
        grid.Height = height;
        return grid;
    }

    private static void PlaceSetting(TableLayoutPanel page, Control setting, int row)
    {
        page.Controls.Add(setting, 0, row);
        page.SetColumnSpan(setting, 2);
    }

    private static TableLayoutPanel MakeField(string label, Control input)
    {
        var field = Table(1, 2);
        field.Margin = new Padding(0, 0, 6, 2);
        field.RowStyles.Add(new RowStyle(SizeType.Absolute, 21));
        field.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var caption = TextLabel(label, 9);
        caption.Margin = new Padding(0, 2, 0, 0);
        field.Controls.Add(caption, 0, 0);
        input.AccessibleName = label;
        input.Margin = Padding.Empty;
        input.Dock = DockStyle.Top;
        field.Controls.Add(input, 0, 1);
        return field;
    }

    private void ShowSettings(int index)
    {
        selectedSettings = index;
        settingsBody.Controls.Clear();
        settingsBody.Controls.Add(settingsPages[index]);
        bool showApply = index != 2;
        var page = (TableLayoutPanel)settingsBody.Parent;
        page.RowStyles[3].Height = showApply ? 79 : 0;
        settingsFooter.Visible = showApply;
        ApplyTheme();
    }

    private void StyleSettingsTabs()
    {
        for (int i = 0; i < settingsTabs.Length; i++)
        {
            var button = settingsTabs[i];
            if (button == null) continue;
            if (selectedSettings == i)
            {
                button.BackColor = dark ? Color.FromArgb(72, 43, 89) : Color.FromArgb(240, 226, 248);
                button.ForeColor = dark ? Color.FromArgb(236, 198, 251) : Purple;
            }
        }
    }

    private void FillMedia()
    {
        FillDevices();
        sipProtocol.SelectedIndex = Math.Max(0, Array.IndexOf(Protocols, preferences.Protocol));
        sipPort.Value = preferences.Protocol == "" && currentProfile != null ? currentProfile.Port : preferences.Port;
        sipPort.Enabled = sipProtocol.SelectedIndex > 0;
        codecs.SelectedIndex = preferences.Codec;
        dtmf.SelectedIndex = preferences.Dtmf;
        ear.Value = Math.Max(-20, Math.Min(10, preferences.EarGain));
        mic.Value = Math.Max(-20, Math.Min(10, preferences.MicGain));
        speaker.Value = (int)ear.Value;
        microphone.Value = (int)mic.Value;
        saveMedia.Enabled = currentProfile != null;
        appliedMedia.Text = currentProfile == null ? "Ative o ramal para aplicar as opções de telefonia."
            : "Transporte do perfil: " + currentProfile.Transport.ToUpperInvariant() + " · porta " + currentProfile.Port + ".";
    }

    private void FillDevices()
    {
        string[] playback = sip.Devices(false);
        DevicePicker(input, sip.Devices(true), preferences.Capture);
        DevicePicker(output, playback, preferences.Playback);
        DevicePicker(ring, playback, preferences.Ringer);
        DevicePicker(videoDevice, sip.Cameras(), preferences.Camera);
    }

    private static void DevicePicker(ComboBox list, string[] devices, string selected)
    {
        list.Items.Clear();
        list.Items.Add("Padrão do sistema");
        list.Items.AddRange(devices);
        int match = Array.IndexOf(devices, selected);
        list.SelectedIndex = match + 1;
    }

    private static string Device(ComboBox list) { return list.SelectedIndex > 0 ? list.SelectedItem.ToString() : null; }

    private async Task SaveMediaSettings()
    {
        var profile = currentProfile;
        if (profile == null || applyingMedia) return;
        if (sip.CallState != 0 || sip.Consulting) { ShowError("Conclua a chamada antes de aplicar as configurações."); return; }
        var prior = preferences;
        var chosen = new PhonePreferences {
            Protocol = Protocols[sipProtocol.SelectedIndex], Port = (int)sipPort.Value, Codec = codecs.SelectedIndex,
            Dtmf = dtmf.SelectedIndex, Capture = Device(input), Playback = Device(output), Ringer = Device(ring),
            Camera = Device(videoDevice),
            EarGain = (int)ear.Value, MicGain = (int)mic.Value
        };
        saveMedia.Enabled = false;
        applyingMedia = true;
        activate.Enabled = false;
        appliedMedia.Text = "Verificando o registro SIP…";
        try
        {
            sip.Start(profile, preferences: chosen);
            for (int attempt = 0; attempt < 50 && sip.Registration != 2 && sip.Registration != 4 && !IsDisposed; attempt++)
                await Task.Delay(250);
            if (IsDisposed) return;
            if (sip.Registration != 2) throw new InvalidOperationException("O PABX não confirmou o registro com estas opções.");
            chosen.Save(profile);
            preferences = chosen;
            FillMedia();
            appliedMedia.Text = "Configurações salvas. Registro SIP confirmado.";
        }
        catch (Exception)
        {
            if (IsDisposed) return;
            try { sip.Start(profile, preferences: prior); }
            catch (Exception) { }
            FillMedia();
            appliedMedia.Text = "Falha ao aplicar. Opções anteriores restauradas.";
        }
        finally
        {
            applyingMedia = false;
            if (!IsDisposed) { saveMedia.Enabled = true; activate.Enabled = true; }
        }
    }
}
