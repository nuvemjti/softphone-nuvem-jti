using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Phone : Form
{
    private readonly SipCore sip = new SipCore();
    private readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 30 };
    private readonly Label status = new Label { AutoSize = true, Text = "Ramal não configurado" };
    private readonly TextBox number = new TextBox { Width = 290, MaxLength = 32, Font = new Font("Segoe UI", 21) };
    private readonly TextBox activation = new TextBox { Width = 290, UseSystemPasswordChar = true };
    private Button dial, answer, hangup, hold, transfer, activate;
    private string extension;
    internal static bool IsLinux { get { return Environment.OSVersion.Platform == PlatformID.Unix; } }

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--sdk-check") {
            using (var check = new SipCore()) {
                check.Start(new AccountProfile { Number = "1000", Username = "smoke", Password = "synthetic",
                    Server = "127.0.0.1", Port = 9, Transport = "udp" }, step => File.AppendAllText(args[1], step + "\n"),
                    Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1])), "test-sip-data"));
                check.Tick();
                check.ActiveCodecs();
                File.AppendAllText(args[1], SipCore.Version + "\n");
            }
            return;
        }
        string link = args.Length == 0 ? "" : args[0];
        using (var guard = new Mutex(false, PhoneInstance.MutexName))
        {
            if (!PhoneInstance.Acquire(guard, 0)) {
                Uri panel;
                string code;
                if (AccountProfile.ParseActivation(link.Trim(), out panel, out code)) {
                    if (!PhoneInstance.RequestStop(guard, Application.ExecutablePath)) {
                        MessageBox.Show("O Softphone ainda está encerrando. Abra o link de ativação novamente.", "Nuvem JTi");
                        return;
                    }
                } else {
                    if (!PhoneInstance.Signal(PhoneInstance.OpenEventName))
                        MessageBox.Show("O Softphone está ativo. Abra-o pelo ícone ao lado do relógio.", "Nuvem JTi");
                    return;
                }
            }
            try {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Phone(link));
            }
            finally { guard.ReleaseMutex(); }
        }
    }

    private Phone(string initialLink)
    {
        Text = "Nuvem JTi · Softphone";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(516, 641);
        MinimumSize = new Size(379, 580);
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(246, 241, 250);
        using (var icon = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("phone-icon.ico"))
            Icon = icon == null ? System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath)
                : (Icon)new Icon(icon).Clone();
        BuildPreviewLayout();

        clock.Tick += (sender, e) => {
            if (HandleInstanceSignals()) return;
            sip.Tick(); UpdateStatus(); RefreshContactsWhenOpen();
        };
        Shown += async (sender, e) => {
            EnableTray();
            try {
                var profile = AccountProfile.Load();
                if (profile != null) Connect(profile);
                clock.Start();
            } catch (Exception) { ShowError("Não foi possível carregar a conta deste computador."); clock.Start(); }
            if (initialLink != "") await Activate(initialLink);
        };
        FormClosing += CloseToTray;
        FormClosed += (sender, e) => { ReleaseTray(); SaveAppearance(); clock.Stop(); sip.Dispose(); clock.Dispose(); };
        UpdateStatus();
    }

    private Button ButtonFor(string label, Action action, int width)
    {
        var button = new PhoneButton { Text = label, Width = Math.Max(1, width), Height = 36, Margin = new Padding(2), FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(232, 224, 242), ForeColor = Color.FromArgb(35, 16, 49) };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (sender, e) => { try { action(); } catch (InvalidOperationException error) { ShowError(error.Message); } };
        return button;
    }
    private static string Destination(string input)
    {
        if (!Regex.IsMatch(input, @"\A\+?[0-9*#]{1,32}\z"))
            throw new InvalidOperationException("Digite o número de destino.");
        return input.Replace("#", "%23");
    }
    private void Connect(AccountProfile profile)
    {
        preferences = PhonePreferences.Load(profile);
        sip.Start(profile, preferences: preferences);
        currentProfile = profile;
        extension = profile.Number;
        micMuted = false;
        sip.Mute(false);
        FillMedia();
        ApplyAudio();
        contacts = new DirectoryEntry[0];
        ShowContacts();
        ShowHistory();
    }
    private async System.Threading.Tasks.Task Activate(string link)
    {
        Uri panel;
        string code;
        if (!AccountProfile.ParseActivation(link.Trim(), out panel, out code)) {
            ShowError("Abra a página de ativação do PABX e escolha Abrir aplicativo.");
            return;
        }
        if (sip.CallState != 0 || MessageBox.Show("Ativar o ramal fornecido por " + panel.Authority + "?",
            Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        activate.Enabled = false;
        try {
            var profile = await AccountProfile.Redeem(panel, code);
            if (IsDisposed) return;
            Connect(profile);
            profile.Save();
            activation.Clear();
        } catch (InvalidOperationException error) { ShowError(error.Message); }
        catch (Exception) { ShowError("Não foi possível ativar o ramal. Confira o acesso HTTPS ao PABX e gere um novo código."); }
        finally { activate.Enabled = true; }
    }
    private void UpdateStatus()
    {
        int state = sip.CallState;
        string[] registration = { "Aguardando registro", "Registrando", "Disponível", "Desconectado", "Falha no registro", "Atualizando" };
        int registered = sip.Registration;
        string message = extension == null ? "Sem ramal" : "Ramal " + extension + " · "
            + registration[Math.Min(Math.Max(registered, 0), registration.Length - 1)];
        if (status.Text != message) status.Text = message;
        bool hasCall = state != 0 || sip.Consulting;
        ShowCallActions(hasCall);
        if (hasCall) RenderCallScreen(state, sip.RemoteName, sip.Remote, sip.Duration, sip.ActiveCodec);
        SyncTray(state, message);
        transferStatus.Text = sip.TransferStatus ?? "";
        dial.Enabled = registered == 2 && state == 0 && !applyingMedia;
        answer.Enabled = state == 1;
        hangup.Enabled = state != 0 && !sip.Consulting;
        hold.Enabled = !sip.Consulting && (state == SipCore.Connected || state == SipCore.Active || state == SipCore.Paused);
        hold.Text = state == SipCore.Paused ? "Retomar" : "Espera";
        transfer.Enabled = consult.Enabled = state == SipCore.Active && !sip.Consulting;
        conclude.Enabled = sip.CanComplete;
        cancel.Enabled = sip.CanCancel;
        mute.Enabled = state == SipCore.Active;
    }
    private void ShowError(string message) { MessageBox.Show(message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
}
