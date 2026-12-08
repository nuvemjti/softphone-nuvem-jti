using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

internal sealed partial class SipCore : IDisposable
{
    internal const int Incoming = 1, OutgoingInit = 3, OutgoingProgress = 4, OutgoingRinging = 5, OutgoingEarlyMedia = 6;
    internal const int Connected = 7, Active = 8, Paused = 10;
    private const int IncomingEarlyMedia = 17;
    private const int Error = 13, End = 14, Released = 19;
    private const string Dll = "liblinphone.dll";
    private const CallingConvention Cdecl = CallingConvention.Cdecl;

    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_get();
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_factory_set_top_resources_dir(IntPtr factory, string path);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_factory_set_msplugins_dir(IntPtr factory, string path);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_factory_set_data_dir(IntPtr factory, string path);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_factory_set_config_dir(IntPtr factory, string path);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_factory_set_cache_dir(IntPtr factory, string path);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_create_core_3(IntPtr factory, string path, string defaults, IntPtr context);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_create_transports(IntPtr factory);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_transports_set_udp_port(IntPtr transports, int port);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_transports_set_tcp_port(IntPtr transports, int port);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_transports_set_tls_port(IntPtr transports, int port);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_transports(IntPtr core, IntPtr transports);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_transports_unref(IntPtr transports);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_create_address(IntPtr factory, string uri);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_create_auth_info(IntPtr factory, string user, string id, string password, string ha1, string realm, string domain);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_add_auth_info(IntPtr core, IntPtr info);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_auth_info_unref(IntPtr auth);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_address_unref(IntPtr address);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_root_ca(IntPtr core, string path);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_start(IntPtr core);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_create_nat_policy(IntPtr engine);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_nat_policy_enable_ice(IntPtr policy, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_nat_policy(IntPtr engine, IntPtr policy);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_nat_policy_unref(IntPtr policy);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_iterate(IntPtr core);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_stop(IntPtr core);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_unref(IntPtr core);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_create_account_params(IntPtr core);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_create_account(IntPtr core, IntPtr parameters);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_account_params_set_identity_address(IntPtr parameters, IntPtr address);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_account_params_set_server_address(IntPtr parameters, IntPtr address);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_account_params_enable_register(IntPtr parameters, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_account_params_unref(IntPtr parameters);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_add_account(IntPtr core, IntPtr account);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_default_account(IntPtr core, IntPtr account);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_account_unref(IntPtr account);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_account_get_state(IntPtr account);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_current_call(IntPtr core);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_calls(IntPtr core);
    [DllImport("bctoolbox.dll", CallingConvention = Cdecl)] private static extern IntPtr bctbx_list_get_data(IntPtr item);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_invite(IntPtr core, string uri);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_accept(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_terminate(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_pause(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_resume(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_send_dtmf(IntPtr call, byte digit);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_transfer_to(IntPtr call, string target);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_enable_mic(IntPtr core, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_get_state(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_get_remote_address(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_address_get_username(IntPtr address);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_address_get_display_name(IntPtr address);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_version();
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_ref(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_unref(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_transfer_to_another(IntPtr call, IntPtr dest);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_get_transfer_state(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_get_duration(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_playback_gain_db(IntPtr core, float db);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_mic_gain_db(IntPtr core, float db);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_call_logs(IntPtr core);
    [DllImport("bctoolbox.dll", CallingConvention = Cdecl)] private static extern IntPtr bctbx_list_next(IntPtr item);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_log_get_remote_address(IntPtr log);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern long linphone_call_log_get_start_date(IntPtr log);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_log_get_duration(IntPtr log);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_log_get_dir(IntPtr log);

    private IntPtr core;
    private IntPtr account;
    private string targetDomain;
    private IntPtr original, consultation;
    private string consultNumber;
    private DateTime consultDeadline;
    private bool finishing, cancelling, transferFailed;
    internal string TransferStatus { get; private set; }
    internal bool Consulting { get { return original != IntPtr.Zero; } }
    internal bool CanCancel { get { return Consulting && !finishing && !cancelling; } }
    internal bool CanComplete { get { return CanCancel && !transferFailed && State(original) == Paused && State(consultation) == Active; } }
    internal int Duration { get { return Call == IntPtr.Zero ? 0 : linphone_call_get_duration(Call); } }

    internal static string Version { get { return Marshal.PtrToStringAnsi(linphone_core_get_version()); } }
    internal int Registration { get { return account == IntPtr.Zero ? 0 : linphone_account_get_state(account); } }
    internal int CallState
    {
        get
        {
            int state = Call == IntPtr.Zero ? 0 : linphone_call_get_state(Call);
            return state == IncomingEarlyMedia ? Incoming : state;
        }
    }
    internal string Remote
    {
        get
        {
            if (Call == IntPtr.Zero) return "";
            IntPtr address = linphone_call_get_remote_address(Call);
            return address == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(linphone_address_get_username(address));
        }
    }
    internal string RemoteName
    {
        get
        {
            IntPtr call = Call;
            IntPtr address = call == IntPtr.Zero ? IntPtr.Zero : linphone_call_get_remote_address(call);
            IntPtr display = address == IntPtr.Zero ? IntPtr.Zero : linphone_address_get_display_name(address);
            if (display == IntPtr.Zero) return "";
            int length = 0;
            while (Marshal.ReadByte(display, length) != 0) ++length;
            var bytes = new byte[length];
            Marshal.Copy(display, bytes, 0, length);
            return Encoding.UTF8.GetString(bytes);
        }
    }
    private IntPtr Call
    {
        get
        {
            if (core == IntPtr.Zero) return IntPtr.Zero;
            IntPtr call = linphone_core_get_current_call(core);
            if (call != IntPtr.Zero) return call;
            IntPtr calls = linphone_core_get_calls(core);
            return calls == IntPtr.Zero ? IntPtr.Zero : bctbx_list_get_data(calls);
        }
    }

    internal void Start(AccountProfile profile, Action<string> progress = null, string runtime = null, PhonePreferences preferences = null)
    {
        profile.Validate();
        preferences = preferences ?? new PhonePreferences();
        string transport = preferences.Protocol == "" ? profile.Transport : preferences.Protocol;
        int port = preferences.Protocol == "" ? profile.Port : preferences.Port;
        Dispose();
        preferredCamera = preferences.Camera;
        string baseDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
        bool linux = Environment.OSVersion.Platform == PlatformID.Unix;
        if (!linux) Environment.CurrentDirectory = baseDir;
        if (runtime == null)
        {
            using (var sha = SHA256.Create())
                runtime = Path.Combine(AccountProfile.Folder, "SipRuntime", BitConverter.ToString(
                    sha.ComputeHash(Encoding.UTF8.GetBytes(profile.Server + ":" + profile.Port + "/" + profile.Username))).Replace("-", ""));
        }
        Directory.CreateDirectory(runtime);
        IntPtr factory = linphone_factory_get();
        if (!linux)
        {
            linphone_factory_set_top_resources_dir(factory, Path.Combine(baseDir, "share"));
            linphone_factory_set_msplugins_dir(factory, Path.Combine(baseDir, "lib", "mediastreamer", "plugins"));
            linphone_factory_set_cache_dir(factory, runtime);
        }
        linphone_factory_set_config_dir(factory, runtime);
        linphone_factory_set_data_dir(factory, runtime);
        if (progress != null) progress("Criando Core");
        core = linphone_factory_create_core_3(factory, null, null, IntPtr.Zero);
        if (core == IntPtr.Zero) throw new InvalidOperationException("Não foi possível iniciar a telefonia.");
        var transports = linphone_factory_create_transports(factory);
        try
        {
            linphone_transports_set_udp_port(transports, transport == "udp" ? -1 : 0);
            linphone_transports_set_tcp_port(transports, transport == "tcp" ? -1 : 0);
            linphone_transports_set_tls_port(transports, transport == "tls" ? -1 : 0);
            if (linphone_core_set_transports(core, transports) != 0) throw new InvalidOperationException("Falha na porta SIP local.");
        }
        finally { linphone_transports_unref(transports); }
        string ca = linux ? (File.Exists("/etc/ssl/certs/ca-certificates.crt") ? "/etc/ssl/certs/ca-certificates.crt"
            : "/etc/pki/tls/certs/ca-bundle.crt") : Path.Combine(baseDir, "share", "linphone", "rootca.pem");
        if (File.Exists(ca)) linphone_core_set_root_ca(core, ca);
        if (progress != null) progress("Iniciando Core");
        if (linphone_core_start(core) != 0) throw new InvalidOperationException("O motor SIP não iniciou.");
        videoIceEnabled = string.Equals(profile.Server, "new-pabx.nuvemjti.com.br", StringComparison.OrdinalIgnoreCase)
            && EnableMediaIce();
        ConfigureMedia(preferences, transport);
#if VOICE_ONLY
        DisableVideo(factory);
#else
        ConfigureVideo(factory);
#endif
        if (progress != null) progress("Configurando conta");
        targetDomain = profile.Server + ":" + port + ";transport=" + transport;
        IntPtr identity = linphone_factory_create_address(factory, "sip:" + profile.Username + "@" + profile.Server);
        IntPtr server = linphone_factory_create_address(factory, "sip:" + targetDomain);
        IntPtr parameters = linphone_core_create_account_params(core);
        IntPtr auth = linphone_factory_create_auth_info(factory, profile.Username, null, profile.Password, null, null, profile.Server);
        try
        {
            if (identity == IntPtr.Zero || server == IntPtr.Zero || parameters == IntPtr.Zero || auth == IntPtr.Zero
                || linphone_account_params_set_identity_address(parameters, identity) != 0
                || linphone_account_params_set_server_address(parameters, server) != 0)
                throw new InvalidOperationException("O perfil SIP está inválido.");
            linphone_core_add_auth_info(core, auth);
            linphone_account_params_enable_register(parameters, 1);
            account = linphone_core_create_account(core, parameters);
            if (account == IntPtr.Zero || linphone_core_add_account(core, account) != 0)
                throw new InvalidOperationException("Não foi possível cadastrar a conta SIP.");
            linphone_core_set_default_account(core, account);
            if (progress != null) progress("Conta configurada");
        }
        finally
        {
            if (identity != IntPtr.Zero) linphone_address_unref(identity);
            if (server != IntPtr.Zero) linphone_address_unref(server);
            if (parameters != IntPtr.Zero) linphone_account_params_unref(parameters);
            if (auth != IntPtr.Zero) linphone_auth_info_unref(auth);
        }
    }

    private bool EnableMediaIce()
    {
        try
        {
            var policy = linphone_core_create_nat_policy(core);
            if (policy == IntPtr.Zero) return false;
            try
            {
                linphone_nat_policy_enable_ice(policy, 1);
                linphone_core_set_nat_policy(core, policy);
                return true;
            }
            finally { linphone_nat_policy_unref(policy); }
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    internal void Tick()
    {
        if (core == IntPtr.Zero) return;
        linphone_core_iterate(core);
        if (CallState != 0) { StopMicrophoneTest(); StopCameraTest(); }
        PreferBluetoothForCall();
        if (VideoAvailable) RecoverRemoteVideo();
        if (!Consulting) return;
        if (finishing)
        {
            int outcome = linphone_call_get_transfer_state(original);
            if (outcome == Connected || outcome == Active) ResetConsultation("Transferência concluída.");
            else if (outcome == Error || DateTime.UtcNow > consultDeadline)
            {
                finishing = false;
                transferFailed = true;
                TransferStatus = "Transferência sem confirmação. Cancele a consulta para voltar.";
            }
            return;
        }
        if (Ended(original))
        {
            if (!Ended(consultation)) linphone_call_terminate(consultation);
            ResetConsultation("A chamada original encerrou.");
        }
        else if (cancelling || (consultation != IntPtr.Zero && Ended(consultation))
            || (consultation == IntPtr.Zero && DateTime.UtcNow > consultDeadline))
        {
            if (State(original) == 9) { cancelling = true; return; }
            if (State(original) == Paused && linphone_call_resume(original) != 0)
            {
                ResetConsultation("A chamada segue em espera. Use Retomar.");
                return;
            }
            ResetConsultation("Consulta encerrada.");
        }
        else if (consultation == IntPtr.Zero && State(original) == Paused)
        {
            var call = linphone_core_invite(core, "sip:" + consultNumber + "@" + targetDomain);
            if (call == IntPtr.Zero) { cancelling = true; return; }
            consultation = linphone_call_ref(call);
            TransferStatus = "Chamando o destino da consulta…";
        }
        else if (CanComplete && TransferStatus == "Chamando o destino da consulta…")
        {
            TransferStatus = "Consulta atendida. Conclua ou cancele.";
        }
    }

    private static int State(IntPtr call) { return call == IntPtr.Zero ? 0 : linphone_call_get_state(call); }
    private static bool Ended(IntPtr call) { int state = State(call); return state == 0 || state == Error || state == End || state == Released; }

    internal void Consult(string number)
    {
        IntPtr call = Call;
        if (Consulting || State(call) != Active || linphone_call_pause(call) != 0)
            throw new InvalidOperationException("A consulta exige uma chamada ativa.");
        StopCamera();
        original = linphone_call_ref(call);
        consultNumber = number;
        consultDeadline = DateTime.UtcNow.AddSeconds(12);
        TransferStatus = "Colocando a chamada original em espera…";
    }

    internal void CompleteConsultation()
    {
        if (!CanComplete || linphone_call_transfer_to_another(original, consultation) != 0)
            throw new InvalidOperationException("O pedido de transferência não foi aceito pelo motor SIP.");
        finishing = true;
        consultDeadline = DateTime.UtcNow.AddSeconds(25);
        TransferStatus = "Aguardando confirmação da transferência…";
    }

    internal void CancelConsultation()
    {
        if (!CanCancel) return;
        if (!Ended(consultation)) linphone_call_terminate(consultation);
        cancelling = true;
    }

    private void ResetConsultation(string message)
    {
        if (original != IntPtr.Zero) linphone_call_unref(original);
        if (consultation != IntPtr.Zero) linphone_call_unref(consultation);
        original = consultation = IntPtr.Zero;
        cancelling = finishing = transferFailed = false;
        TransferStatus = message;
    }

    internal void Audio(int playback, int mic)
    {
        if (core == IntPtr.Zero) return;
        linphone_core_set_playback_gain_db(core, playback);
        linphone_core_set_mic_gain_db(core, mic);
    }

    internal IEnumerable<string[]> History()
    {
        if (core == IntPtr.Zero) yield break;
        for (IntPtr entry = linphone_core_get_call_logs(core); entry != IntPtr.Zero; entry = bctbx_list_next(entry))
        {
            IntPtr log = bctbx_list_get_data(entry);
            var address = linphone_call_log_get_remote_address(log);
            string number = address == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(linphone_address_get_username(address));
            int duration = linphone_call_log_get_duration(log);
            yield return new[] { number ?? "", (linphone_call_log_get_dir(log) == 0 ? "Saída" : duration > 0 ? "Recebida" : "Não atendida"),
                DateTimeOffset.FromUnixTimeSeconds(linphone_call_log_get_start_date(log)).LocalDateTime.ToString("dd/MM/yyyy HH:mm"),
                TimeSpan.FromSeconds(duration).ToString(@"mm\:ss") };
        }
    }
    internal void Dial(string number)
    {
        if (Registration != 2 || Call != IntPtr.Zero || linphone_core_invite(core, "sip:" + number + "@" + targetDomain) == IntPtr.Zero)
            throw new InvalidOperationException("Não foi possível iniciar a chamada.");
    }
    internal void Answer() { if (CallState == Incoming) linphone_call_accept(Call); }
    internal void HangUp() { if (Call != IntPtr.Zero) linphone_call_terminate(Call); }
    internal void Hold()
    {
        if (CallState == Connected || CallState == Active) linphone_call_pause(Call);
        else if (CallState == Paused) linphone_call_resume(Call);
    }
    internal void Mute(bool mute) { if (core != IntPtr.Zero) linphone_core_enable_mic(core, (byte)(mute ? 0 : 1)); }
    internal void Dtmf(char digit)
    {
        if (CallState == Active && linphone_call_send_dtmf(Call, (byte)digit) != 0)
            throw new InvalidOperationException("O motor SIP não conseguiu enviar a tecla.");
    }
    internal void Transfer(string number)
    {
        if (Consulting || CallState != Active || linphone_call_transfer_to(Call, "sip:" + number + "@" + targetDomain) != 0)
            throw new InvalidOperationException("Não foi possível transferir a chamada.");
    }
    public void Dispose()
    {
        StopMicrophoneTest();
        StopCameraTest();
        StopCamera();
        SetVideoWindow(IntPtr.Zero);
        VideoAvailable = false;
        ResetConsultation(null);
        if (account != IntPtr.Zero) { linphone_account_unref(account); account = IntPtr.Zero; }
        if (core != IntPtr.Zero) { linphone_core_stop(core); linphone_core_unref(core); core = IntPtr.Zero; }
        FreeVideoDisplays();
        RemovePlaybackTest();
        videoCallState = null;
        videoFrameDecoded = null;
        ResetVideoProbe(IntPtr.Zero);
    }
}
