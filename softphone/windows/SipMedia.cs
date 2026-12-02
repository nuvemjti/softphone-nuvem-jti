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
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_capture_device(IntPtr value, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_playback_device(IntPtr value, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_ringer_device(IntPtr value, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_play_local(IntPtr value, string file);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_get_current_params(IntPtr value);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_params_get_used_audio_payload_type(IntPtr value);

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
        var file = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "share", "sounds", "linphone", "hello8000.wav"));
        if (core == IntPtr.Zero || CallState != 0 || linphone_core_play_local(core, file) != 0)
            throw new InvalidOperationException("A saída não pôde ser testada. Confira o dispositivo e tente com o ramal livre.");
    }

    internal string[] Devices(bool capture)
    {
        var names = new List<string>();
        if (core == IntPtr.Zero) return names.ToArray();
        var list = linphone_core_get_sound_devices_list(core);
        try
        {
            for (var node = list; node != IntPtr.Zero; node = bctbx_list_next(node))
            {
                var id = bctbx_list_get_data(node);
                if (id == IntPtr.Zero) continue;
                if ((capture ? linphone_core_sound_device_can_capture(core, id) : linphone_core_sound_device_can_playback(core, id)) == 0) continue;
                int length = 0;
                while (Marshal.ReadByte(id, length) != 0) ++length;
                var bytes = new byte[length];
                Marshal.Copy(id, bytes, 0, length);
                names.Add(Encoding.UTF8.GetString(bytes));
            }
        }
        finally
        {
            for (var node = list; node != IntPtr.Zero; node = bctbx_list_next(node))
                bctbx_free(bctbx_list_get_data(node));
            bctbx_list_free(list);
        }
        return names.ToArray();
    }

    internal void ReloadDevices()
    {
        if (core == IntPtr.Zero) return;
        if (CallState != 0 || Consulting) throw new InvalidOperationException("Finalize a ligação para atualizar os dispositivos.");
        linphone_core_reload_sound_devices(core);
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

    private void ConfigureMedia(PhonePreferences options)
    {
        if (options.Dtmf != 0)
        {
            linphone_core_set_use_rfc2833_for_dtmf(core, (byte)(options.Dtmf == 2 ? 0 : 1));
            linphone_core_set_use_info_for_dtmf(core, (byte)(options.Dtmf == 1 ? 0 : 1));
        }
        if (options.Codec != 0)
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
        var inputs = Devices(true);
        var outputs = Devices(false);
        linphone_core_set_capture_device(core, inputs.Contains(options.Capture) ? options.Capture : null);
        linphone_core_set_playback_device(core, outputs.Contains(options.Playback) ? options.Playback : null);
        linphone_core_set_ringer_device(core, outputs.Contains(options.Ringer) ? options.Ringer : null);
        Audio(options.EarGain, options.MicGain);
    }
}
