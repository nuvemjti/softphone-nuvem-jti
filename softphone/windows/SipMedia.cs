using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

internal sealed partial class SipCore
{
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_audio_payload_types(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_audio_payload_types(IntPtr value, IntPtr list);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_payload_type_get_mime_type(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_payload_type_enable(IntPtr value, byte active);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern byte linphone_payload_type_enabled(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_payload_type_unref(IntPtr value);
    [DllImport("bctoolbox.dll", CallingConvention = Cdecl)] private static extern IntPtr bctbx_list_append(IntPtr list, IntPtr value);
    [DllImport("bctoolbox.dll", CallingConvention = Cdecl)] private static extern void bctbx_list_free(IntPtr value);
    [DllImport("bctoolbox.dll", CallingConvention = Cdecl)] private static extern void bctbx_free(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_use_info_for_dtmf(IntPtr value, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_use_rfc2833_for_dtmf(IntPtr value, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern byte linphone_core_get_use_info_for_dtmf(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern byte linphone_core_get_use_rfc2833_for_dtmf(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_sound_devices_list(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_reload_sound_devices(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern byte linphone_core_sound_device_can_capture(IntPtr value, IntPtr name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern byte linphone_core_sound_device_can_playback(IntPtr value, IntPtr name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_capture_device(IntPtr value, IntPtr name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_playback_device(IntPtr value, IntPtr name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_ringer_device(IntPtr value, IntPtr name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_extended_audio_devices(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_audio_device_get_type(IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_audio_device_get_capabilities(IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_audio_device_get_device_name(IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_audio_device_get_driver_name(IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_audio_device_unref(IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_set_input_audio_device(IntPtr call, IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_set_output_audio_device(IntPtr call, IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_play_local(IntPtr value, string file);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_start_echo_tester(IntPtr value, uint rate);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_stop_echo_tester(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_get_current_params(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_params_get_used_audio_payload_type(IntPtr value);

    private const int Bluetooth = 4, CanRecord = 1, CanPlay = 2;
    private bool automaticCallAudio;
    private IntPtr bluetoothCall;

    private void PreferBluetoothForCall()
    {
        var call = Call;
        if (call == IntPtr.Zero)
        {
            bluetoothCall = IntPtr.Zero;
            return;
        }
        if (!automaticCallAudio || bluetoothCall == call || State(call) != Active) return;
        bluetoothCall = call;

        var list = IntPtr.Zero;
        try
        {
            list = linphone_core_get_extended_audio_devices(core);
            var inputs = new Dictionary<Tuple<string, string>, IntPtr>();
            var outputs = new Dictionary<Tuple<string, string>, IntPtr>();
            for (var node = list; node != IntPtr.Zero; node = bctbx_list_next(node))
            {
                var device = bctbx_list_get_data(node);
                if (device == IntPtr.Zero || linphone_audio_device_get_type(device) != Bluetooth) continue;
                int capabilities = linphone_audio_device_get_capabilities(device);
                if ((capabilities & (CanRecord | CanPlay)) == (CanRecord | CanPlay))
                {
                    linphone_call_set_input_audio_device(call, device);
                    linphone_call_set_output_audio_device(call, device);
                    return;
                }
                var deviceName = linphone_audio_device_get_device_name(device);
                if (deviceName == IntPtr.Zero) continue;
                string name = DecodeDeviceName(NativeName(deviceName));
                string driver = Marshal.PtrToStringAnsi(linphone_audio_device_get_driver_name(device));
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(driver)) continue;
                var identity = Tuple.Create(driver, name);
                if ((capabilities & CanRecord) != 0) inputs[identity] = device;
                if ((capabilities & CanPlay) != 0) outputs[identity] = device;
            }
            foreach (var output in outputs)
            {
                IntPtr input;
                if (!inputs.TryGetValue(output.Key, out input)) continue;
                linphone_call_set_input_audio_device(call, input);
                linphone_call_set_output_audio_device(call, output.Value);
                return;
            }
        }
        catch (EntryPointNotFoundException) { automaticCallAudio = false; }
        finally
        {
            for (var node = list; node != IntPtr.Zero; node = bctbx_list_next(node))
                linphone_audio_device_unref(bctbx_list_get_data(node));
            if (list != IntPtr.Zero) bctbx_list_free(list);
        }
    }

    internal string ActiveCodec
    {
        get
        {
            if (CallState != Active) return "";
            var current = linphone_call_get_current_params(Call);
            return current == IntPtr.Zero ? "" : CodecName(linphone_call_params_get_used_audio_payload_type(current));
        }
    }

    internal string DtmfState
    {
        get
        {
            if (core == IntPtr.Zero) return "";
            return (linphone_core_get_use_rfc2833_for_dtmf(core) != 0 ? "RTP" : "") +
                (linphone_core_get_use_info_for_dtmf(core) != 0 ? "INFO" : "");
        }
    }

    internal void TestPlayback()
    {
        if (core == IntPtr.Zero || CallState != 0 || echoTesting)
            throw new InvalidOperationException("Deixe o ramal livre para testar a saída de áudio.");
        if (playbackTestFile == null)
        {
            playbackTestFile = Path.Combine(Path.GetTempPath(), "softphone-tone-" + Guid.NewGuid().ToString("N") + ".wav");
            try
            {
                using (var wav = new BinaryWriter(new FileStream(playbackTestFile, FileMode.CreateNew)))
                {
                    const int rate = 16000, count = 8000;
                    wav.Write(Encoding.ASCII.GetBytes("RIFF")); wav.Write(36 + count * 2);
                    wav.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); wav.Write(16);
                    wav.Write((short)1); wav.Write((short)1);
                    wav.Write(rate); wav.Write(rate * 2); wav.Write((short)2); wav.Write((short)16);
                    wav.Write(Encoding.ASCII.GetBytes("data")); wav.Write(count * 2);
                    for (int i = 0; i < count; i++)
                    {
                        double fade = Math.Min(1.0, Math.Min(i, count - 1 - i) / 300.0);
                        wav.Write((short)(5700 * fade * Math.Sin(2 * Math.PI * 520 * i / rate)));
                    }
                }
            }
            catch { RemovePlaybackTest(); throw; }
        }
        if (linphone_core_play_local(core, playbackTestFile) != 0)
            throw new InvalidOperationException("A saída não pôde ser testada. Confira o dispositivo e tente com o ramal livre.");
    }

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);
    private string playbackTestFile;
    private bool echoTesting;

    internal void StartMicrophoneTest()
    {
        if (core == IntPtr.Zero || CallState != 0 || Consulting || echoTesting ||
            linphone_core_start_echo_tester(core, 16000) < 0)
            throw new InvalidOperationException("O teste do microfone só pode começar com o ramal livre.");
        echoTesting = true;
    }

    internal void StopMicrophoneTest()
    {
        if (!echoTesting) return;
        echoTesting = false;
        linphone_core_stop_echo_tester(core);
    }

    private void RemovePlaybackTest()
    {
        if (playbackTestFile == null) return;
        try { File.Delete(playbackTestFile); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        playbackTestFile = null;
    }

    private static byte[] NativeName(IntPtr pointer)
    {
        int length = 0;
        while (Marshal.ReadByte(pointer, length) != 0) ++length;
        var bytes = new byte[length];
        Marshal.Copy(pointer, bytes, 0, length);
        return bytes;
    }

    internal static string DecodeDeviceName(byte[] bytes)
    {
        try { return StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.GetEncoding(1252).GetString(bytes); }
    }

    private void ReadSoundDevices(Action<IntPtr, byte[]> action)
    {
        if (core == IntPtr.Zero) return;
        var list = linphone_core_get_sound_devices_list(core);
        try
        {
            for (var node = list; node != IntPtr.Zero; node = bctbx_list_next(node))
            {
                var id = bctbx_list_get_data(node);
                if (id != IntPtr.Zero) action(id, NativeName(id));
            }
        }
        finally
        {
            for (var node = list; node != IntPtr.Zero; node = bctbx_list_next(node))
                bctbx_free(bctbx_list_get_data(node));
            bctbx_list_free(list);
        }
    }

    internal string[] Devices(bool capture)
    {
        var names = new List<string>();
        ReadSoundDevices((id, bytes) => {
            if ((capture ? linphone_core_sound_device_can_capture(core, id) : linphone_core_sound_device_can_playback(core, id)) != 0)
                names.Add(DecodeDeviceName(bytes));
        });
        return names.Distinct().ToArray();
    }

    internal void ReloadDevices()
    {
        if (core == IntPtr.Zero) return;
        if (CallState != 0 || Consulting) throw new InvalidOperationException("Finalize a ligação para atualizar os dispositivos.");
        linphone_core_reload_sound_devices(core);
        if (VideoAvailable)
        {
            StopCameraTest();
            try { linphone_core_reload_video_devices(core); }
            catch (EntryPointNotFoundException) { }
        }
    }

    private static string CodecName(IntPtr value)
    {
        return value == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(linphone_payload_type_get_mime_type(value));
    }

    internal string[] ActiveCodecs()
    {
        var result = new List<string>();
        ReadCodecs(values => result.AddRange(values.Where(value => linphone_payload_type_enabled(value) != 0).Select(CodecName)));
        return result.ToArray();
    }

    private void ReadCodecs(Action<List<IntPtr>> action)
    {
        var list = linphone_core_get_audio_payload_types(core);
        var values = new List<IntPtr>();
        for (var item = list; item != IntPtr.Zero; item = bctbx_list_next(item))
            values.Add(bctbx_list_get_data(item));
        try { action(values); }
        finally
        {
            foreach (var value in values) linphone_payload_type_unref(value);
            bctbx_list_free(list);
        }
    }

    private void ConfigureMedia(PhonePreferences options, string transport)
    {
        if (options.Dtmf != 0)
        {
            linphone_core_set_use_rfc2833_for_dtmf(core, (byte)(options.Dtmf == 2 ? 0 : 1));
            linphone_core_set_use_info_for_dtmf(core, (byte)(options.Dtmf == 1 ? 0 : 1));
        }
        if (options.Codec != 0 || transport == "udp")
        {
            var priority = options.Codec == 2 ? new[] { "OPUS", "PCMA", "PCMU" } : new[] { "PCMA", "PCMU" };
            ReadCodecs(values => {
                Func<IntPtr, int> ordering = value => Array.IndexOf(priority, (CodecName(value) ?? "").ToUpperInvariant());
                if (!values.Any(value => ordering(value) >= 0)) throw new InvalidOperationException("Nenhum codec do perfil está disponível.");
                IntPtr ordered = IntPtr.Zero;
                try
                {
                    foreach (var payload in values.OrderBy(value => ordering(value) < 0 ? priority.Length : ordering(value)))
                    {
                        linphone_payload_type_enable(payload, (byte)(ordering(payload) >= 0 ? 1 : 0));
                        ordered = bctbx_list_append(ordered, payload);
                    }
                    linphone_core_set_audio_payload_types(core, ordered);
                }
                finally { bctbx_list_free(ordered); }
            });
        }
        automaticCallAudio = string.IsNullOrEmpty(options.Capture) && string.IsNullOrEmpty(options.Playback);
        bluetoothCall = IntPtr.Zero;
        IntPtr capture = IntPtr.Zero, playback = IntPtr.Zero, ringer = IntPtr.Zero;
        ReadSoundDevices((id, bytes) => {
            var name = DecodeDeviceName(bytes);
            var oldName = Encoding.UTF8.GetString(bytes);
            bool isInput = linphone_core_sound_device_can_capture(core, id) != 0;
            bool isOutput = linphone_core_sound_device_can_playback(core, id) != 0;
            if (isInput && (options.Capture == name || options.Capture == oldName))
            {
                linphone_core_set_capture_device(core, id);
                capture = id;
                options.Capture = name;
            }
            if (isOutput && (options.Playback == name || options.Playback == oldName))
            {
                linphone_core_set_playback_device(core, id);
                playback = id;
                options.Playback = name;
            }
            if (isOutput && (options.Ringer == name || options.Ringer == oldName))
            {
                linphone_core_set_ringer_device(core, id);
                ringer = id;
                options.Ringer = name;
            }
        });
        if (capture == IntPtr.Zero) linphone_core_set_capture_device(core, IntPtr.Zero);
        if (playback == IntPtr.Zero) linphone_core_set_playback_device(core, IntPtr.Zero);
        if (ringer == IntPtr.Zero) linphone_core_set_ringer_device(core, IntPtr.Zero);
        Audio(options.EarGain, options.MicGain);
    }
}
