using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal sealed partial class SipCore
{
    private const int ReceiveOnly = 2, SendReceive = 3, UpdatedByRemote = 16;

    [UnmanagedFunctionPointer(Cdecl)] private delegate void VideoCallState(IntPtr engine, IntPtr call, int state, IntPtr message);
    [UnmanagedFunctionPointer(Cdecl)] private delegate void VideoFrameDecoded(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_create_core_cbs(IntPtr factory);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_cbs_unref(IntPtr callbacks);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_cbs_set_call_state_changed(IntPtr callbacks, VideoCallState handler);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_add_callbacks(IntPtr engine, IntPtr callbacks);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_create_video_activation_policy(IntPtr factory);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_video_activation_policy_unref(IntPtr policy);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_video_activation_policy_set_automatically_initiate(IntPtr policy, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_video_activation_policy_set_automatically_accept(IntPtr policy, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_video_activation_policy_set_automatically_accept_direction(IntPtr policy, int direction);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_video_activation_policy(IntPtr engine, IntPtr policy);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern byte linphone_core_video_supported(IntPtr engine);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_enable_video_capture(IntPtr engine, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_enable_video_display(IntPtr engine, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_enable_video_preview(IntPtr engine, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_enable_self_view(IntPtr engine, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_static_picture(IntPtr engine, byte[] path);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_use_preview_window(IntPtr engine, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_native_preview_window_id(IntPtr engine, IntPtr window);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_video_display_filter(IntPtr engine, string filter);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_video_devices(IntPtr engine);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_reload_video_devices(IntPtr engine);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_video_device(IntPtr engine);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_core_set_video_device(IntPtr engine, IntPtr device);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_native_video_window_id(IntPtr engine, IntPtr window);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_enable_camera(IntPtr call, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_create_call_params(IntPtr engine, IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern byte linphone_call_params_video_enabled(IntPtr parameters);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_params_get_video_direction(IntPtr parameters);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_params_enable_video(IntPtr parameters, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_params_set_video_direction(IntPtr parameters, int direction);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_params_unref(IntPtr parameters);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_update(IntPtr call, IntPtr parameters);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_get_remote_params(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern int linphone_call_accept_update(IntPtr call, IntPtr parameters);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_send_vfu_request(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_factory_create_call_cbs(IntPtr factory);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_cbs_set_next_video_frame_decoded(
        IntPtr callbacks, VideoFrameDecoded callback);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_add_callbacks(IntPtr call, IntPtr callbacks);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_cbs_unref(IntPtr callbacks);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_call_request_notify_next_video_frame_decoded(IntPtr call);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_video_payload_types(IntPtr core);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_video_payload_types(IntPtr core, IntPtr payloads);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_call_params_get_used_video_payload_type(IntPtr parameters);

    private VideoCallState videoCallState;
    private VideoFrameDecoded videoFrameDecoded;
    private IntPtr videoProbeCall;
    private int videoProbeAttempts;
    private DateTime videoProbeDeadline;
    private IntPtr cameraCall, videoWindow, callPreviewWindow;
    private IntPtr remoteDisplay, previewDisplay;
    private string preferredCamera;
    private bool previewing;
    private bool videoIceEnabled;

    [StructLayout(LayoutKind.Sequential)]
    private struct ClientRectangle { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr window, out ClientRectangle rectangle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    [DllImport("kernel32.dll")]
    private static extern bool FreeLibrary(IntPtr module);

    private static bool WindowsVideoRuntimeAvailable()
    {
        const uint loadFromAppAndSystem = 0x00000100 | 0x00001000;
        string bin = AppDomain.CurrentDomain.BaseDirectory;
        IntPtr graphics = LoadLibraryEx(Path.Combine(bin, "libGLESv2.dll"), IntPtr.Zero, loadFromAppAndSystem);
        if (graphics == IntPtr.Zero) return false;
        IntPtr egl = LoadLibraryEx(Path.Combine(bin, "libEGL.dll"), IntPtr.Zero, loadFromAppAndSystem);
        if (egl != IntPtr.Zero) FreeLibrary(egl);
        FreeLibrary(graphics);
        return egl != IntPtr.Zero;
    }

    // The renderer receives a context pointer, not the WinForms HWND itself.
    [StructLayout(LayoutKind.Sequential)]
    private struct VideoDisplayContext
    {
        public IntPtr Window;
        public uint Width, Height;
        public IntPtr GetProcAddress;
    }

    private static bool IsWindows { get { return Environment.OSVersion.Platform == PlatformID.Win32NT; } }

    private static IntPtr DisplayTarget(IntPtr window, ref IntPtr context)
    {
        if (window == IntPtr.Zero) return IntPtr.Zero;
        if (!IsWindows) return window; // The X11 renderer accepts the native XID.
        if (context == IntPtr.Zero) context = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(VideoDisplayContext)));
        var target = new VideoDisplayContext { Window = window };
        ClientRectangle rectangle;
        if (GetClientRect(window, out rectangle))
        {
            target.Width = (uint)Math.Max(0, rectangle.Right - rectangle.Left);
            target.Height = (uint)Math.Max(0, rectangle.Bottom - rectangle.Top);
        }
        Marshal.StructureToPtr(target, context, false);
        return context;
    }

    private void FreeVideoDisplays()
    {
        if (remoteDisplay != IntPtr.Zero) Marshal.FreeHGlobal(remoteDisplay);
        if (previewDisplay != IntPtr.Zero) Marshal.FreeHGlobal(previewDisplay);
        remoteDisplay = previewDisplay = IntPtr.Zero;
    }
    internal bool VideoAvailable { get; private set; }
    private bool videoRuntimeMissing;
    internal bool SendingVideo { get { return cameraCall != IntPtr.Zero && cameraCall == Call; } }
    internal bool RemoteVideoReady { get; private set; }
    internal string ActiveVideoCodec
    {
        get
        {
            if (Ended(Call)) return "";
            IntPtr parameters = linphone_call_get_current_params(Call);
            return parameters == IntPtr.Zero ? "" : CodecName(linphone_call_params_get_used_video_payload_type(parameters));
        }
    }
    internal bool ReceivingVideo
    {
        get
        {
            if (!VideoAvailable || Ended(Call)) return false;
            var parameters = linphone_call_get_current_params(Call);
            if (parameters == IntPtr.Zero || linphone_call_params_video_enabled(parameters) == 0) return false;
            int direction = linphone_call_params_get_video_direction(parameters);
            return direction == ReceiveOnly || direction == SendReceive;
        }
    }

    private void ConfigureVideo(IntPtr factory)
    {
        try
        {
            if (linphone_core_video_supported(core) == 0) return;
            if (IsWindows)
            {
                videoRuntimeMissing = !WindowsVideoRuntimeAvailable();
                if (videoRuntimeMissing) return;
                linphone_core_set_video_display_filter(core, "MSOGL");
            }
            linphone_core_enable_video_capture(core, 1);
            linphone_core_enable_video_preview(core, 0);
            linphone_core_enable_self_view(core, 0);
            linphone_core_use_preview_window(core, 1);
            string cameraOff = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "camera-off.jpg");
            if (File.Exists(cameraOff)) linphone_core_set_static_picture(core, Encoding.UTF8.GetBytes(cameraOff + "\0"));
            PreferCommonVideoCodec();
            var policy = linphone_factory_create_video_activation_policy(factory);
            if (policy == IntPtr.Zero) return;
            try
            {
                linphone_video_activation_policy_set_automatically_initiate(policy, 0);
                try { linphone_video_activation_policy_set_automatically_accept_direction(policy, videoIceEnabled ? ReceiveOnly : SendReceive); }
                catch (EntryPointNotFoundException) { /* Older desktop engines default to bidirectional video. */ }
                linphone_video_activation_policy_set_automatically_accept(policy, 1);
                linphone_core_set_video_activation_policy(core, policy);
            }
            finally { linphone_video_activation_policy_unref(policy); }

            var callbacks = linphone_factory_create_core_cbs(factory);
            if (callbacks == IntPtr.Zero) return;
            videoFrameDecoded = call =>
            {
                if (call == videoProbeCall) RemoteVideoReady = true;
            };
            videoCallState = (engine, call, state, message) =>
            {
                if (call == IntPtr.Zero) return;
                if (state == Incoming || state == 3)
                {
                    var frames = linphone_factory_create_call_cbs(factory);
                    if (frames != IntPtr.Zero)
                    {
                        linphone_call_cbs_set_next_video_frame_decoded(frames, videoFrameDecoded);
                        linphone_call_add_callbacks(call, frames);
                        linphone_call_cbs_unref(frames);
                    }
                }
                if (call == cameraCall && (state == End || state == Error || state == Released)) StopCamera();
                else if (call != cameraCall && (state == Incoming || state == IncomingEarlyMedia || state == 3 || state == Connected))
                    linphone_call_enable_camera(call, 0);
                if (state == UpdatedByRemote) AcceptVideoUpdate(call);
                if (call == videoProbeCall && (state == End || state == Error || state == Released))
                    ResetVideoProbe(IntPtr.Zero);
                if (state == Active && call == Call) ResetVideoProbe(ReceivingVideo ? call : IntPtr.Zero);
            };
            linphone_core_cbs_set_call_state_changed(callbacks, videoCallState);
            linphone_core_add_callbacks(core, callbacks);
            linphone_core_cbs_unref(callbacks);
            linphone_core_set_native_video_window_id(core, IntPtr.Zero);
            linphone_core_enable_video_display(core, 1);
            VideoAvailable = true;
        }
        catch (EntryPointNotFoundException)
        {
            // Older Linux runtimes may not support receive-only activation policy.
            VideoAvailable = false;
        }
    }

    private void AcceptVideoUpdate(IntPtr call)
    {
        var offered = linphone_call_get_remote_params(call);
        if (offered == IntPtr.Zero || linphone_call_params_video_enabled(offered) == 0) return;
        var parameters = linphone_core_create_call_params(core, call);
        if (parameters == IntPtr.Zero) return;
        try
        {
            bool sending = call == cameraCall;
            linphone_call_enable_camera(call, (byte)(sending ? 1 : 0));
            linphone_call_params_enable_video(parameters, 1);
            linphone_call_params_set_video_direction(parameters, sending || !videoIceEnabled ? SendReceive : ReceiveOnly);
            linphone_call_accept_update(call, parameters);
        }
        finally { linphone_call_params_unref(parameters); }
    }

#if VOICE_ONLY
    private void DisableVideo(IntPtr factory)
    {
        linphone_core_enable_video_capture(core, 0);
        linphone_core_enable_video_display(core, 0);
        linphone_core_enable_video_preview(core, 0);
        var policy = linphone_factory_create_video_activation_policy(factory);
        if (policy == IntPtr.Zero) return;
        try
        {
            linphone_video_activation_policy_set_automatically_initiate(policy, 0);
            linphone_video_activation_policy_set_automatically_accept(policy, 0);
            linphone_core_set_video_activation_policy(core, policy);
        }
        finally { linphone_video_activation_policy_unref(policy); }
    }
#endif

    internal void SetVideoWindow(IntPtr window)
    {
        if (!VideoAvailable) return;
        if (window != IntPtr.Zero && IsWindows)
        {
            ClientRectangle size;
            if (!GetClientRect(window, out size) || size.Right <= size.Left || size.Bottom <= size.Top) return;
        }
        if (window == videoWindow) return;
        videoWindow = window;
        BindRemoteVideo();
        if (window != IntPtr.Zero && ReceivingVideo && !RemoteVideoReady) ResetVideoProbe(Call);
    }

    internal void BindRemoteVideo()
    {
        if (VideoAvailable)
            linphone_core_set_native_video_window_id(core, DisplayTarget(videoWindow, ref remoteDisplay));
    }

    internal void SetCallPreviewWindow(IntPtr window)
    {
        if (!VideoAvailable || previewing || callPreviewWindow == window) return;
        callPreviewWindow = window;
        linphone_core_set_native_preview_window_id(core, DisplayTarget(window, ref previewDisplay));
    }

    private void ResetVideoProbe(IntPtr call)
    {
        videoProbeCall = call;
        RemoteVideoReady = false;
        videoProbeAttempts = 0;
        videoProbeDeadline = DateTime.UtcNow;
    }

    private void PreferCommonVideoCodec()
    {
        IntPtr list = linphone_core_get_video_payload_types(core), ordered = IntPtr.Zero;
        try
        {
            var alternatives = new List<IntPtr>();
            for (var item = list; item != IntPtr.Zero; item = bctbx_list_next(item))
            {
                var payload = bctbx_list_get_data(item);
                if (string.Equals(CodecName(payload), "VP8", StringComparison.OrdinalIgnoreCase))
                    ordered = bctbx_list_append(ordered, payload);
                else alternatives.Add(payload);
            }
            if (ordered == IntPtr.Zero) return;
            foreach (var payload in alternatives) ordered = bctbx_list_append(ordered, payload);
            linphone_core_set_video_payload_types(core, ordered);
        }
        finally
        {
            bctbx_list_free(list);
            bctbx_list_free(ordered);
        }
    }

    private void RecoverRemoteVideo()
    {
        if (!ReceivingVideo || CallState != Active) return;
        if (videoProbeCall != Call) ResetVideoProbe(Call);
        if (RemoteVideoReady || videoProbeAttempts >= 4 || DateTime.UtcNow < videoProbeDeadline) return;
        videoProbeAttempts++;
        videoProbeDeadline = DateTime.UtcNow.AddMilliseconds(videoProbeAttempts < 3 ? 650 : 1500);
        if (videoProbeAttempts == 1) BindRemoteVideo();
        linphone_call_request_notify_next_video_frame_decoded(Call);
        linphone_call_send_vfu_request(Call);
    }

    private static bool PhysicalCamera(string device)
    {
        return !string.IsNullOrEmpty(device) && device.IndexOf("StaticImage", StringComparison.OrdinalIgnoreCase) < 0
            && device.IndexOf("Static picture", StringComparison.OrdinalIgnoreCase) < 0;
    }

    private IEnumerable<IntPtr> CameraIds()
    {
        if (!VideoAvailable) yield break;
        var devices = linphone_core_get_video_devices(core);
        if (devices == IntPtr.Zero) yield break;
        for (int offset = 0; offset < 128 * IntPtr.Size; offset += IntPtr.Size)
        {
            var name = Marshal.ReadIntPtr(devices, offset);
            if (name == IntPtr.Zero) yield break;
            if (PhysicalCamera(DecodeDeviceName(NativeName(name)))) yield return name;
        }
    }

    internal string[] Cameras()
    {
        var names = new List<string>();
        foreach (var id in CameraIds())
        {
            string name = DecodeDeviceName(NativeName(id));
            if (!names.Contains(name)) names.Add(name);
        }
        return names.ToArray();
    }

    internal bool SelectPhysicalCamera(string requested = null)
    {
        if (!VideoAvailable) return false;
        requested = requested ?? preferredCamera;
        if (string.IsNullOrEmpty(requested))
        {
            var selected = linphone_core_get_video_device(core);
            if (selected != IntPtr.Zero && PhysicalCamera(DecodeDeviceName(NativeName(selected)))) return true;
        }
        foreach (var id in CameraIds())
            if ((string.IsNullOrEmpty(requested) || requested == DecodeDeviceName(NativeName(id))) &&
                linphone_core_set_video_device(core, id) == 0) return true;
        return false;
    }

    internal void StartCameraTest(IntPtr window, string selectedCamera = null)
    {
        if (videoRuntimeMissing)
            throw new InvalidOperationException("O componente de vídeo não está disponível. Atualize o Softphone.");
        if (!VideoAvailable || CallState != 0 || Consulting || !SelectPhysicalCamera(selectedCamera ?? ""))
            throw new InvalidOperationException("Câmera indisponível. Atualize os dispositivos e confira as permissões do sistema.");
        SetCallPreviewWindow(IntPtr.Zero);
        linphone_core_set_native_preview_window_id(core, DisplayTarget(window, ref previewDisplay));
        linphone_core_enable_video_preview(core, 1);
        previewing = true;
    }

    internal void StopCameraTest()
    {
        if (!previewing) return;
        previewing = false;
        linphone_core_enable_video_preview(core, 0);
        linphone_core_set_native_preview_window_id(core, IntPtr.Zero);
    }

    internal void StopCamera()
    {
        if (cameraCall == IntPtr.Zero) return;
        IntPtr call = cameraCall;
        cameraCall = IntPtr.Zero;
        linphone_call_enable_camera(call, 0);
        linphone_call_unref(call);
    }

    internal void ToggleCamera()
    {
        if (!VideoAvailable || Consulting || CallState != Active) return;
        bool enable = !SendingVideo;
        if (enable && !SelectPhysicalCamera())
            throw new InvalidOperationException("Câmera indisponível. Atualize os dispositivos e confira as permissões do sistema.");
        SetCallCamera(enable);
    }

    private void SetCallCamera(bool enable)
    {
        IntPtr call = Call;
        var parameters = linphone_core_create_call_params(core, call);
        if (parameters == IntPtr.Zero) throw new InvalidOperationException("Não foi possível preparar o vídeo.");
        StopCameraTest();
        StopCamera();
        try
        {
            if (enable)
            {
                cameraCall = linphone_call_ref(call);
                linphone_call_enable_camera(call, 1);
            }
            linphone_call_params_enable_video(parameters, (byte)(enable || ReceivingVideo ? 1 : 0));
            linphone_call_params_set_video_direction(parameters, enable || !videoIceEnabled ? SendReceive : ReceiveOnly);
            if (linphone_call_update(call, parameters) != 0)
            {
                StopCamera();
                throw new InvalidOperationException("Não foi possível mudar o vídeo. A chamada continua por voz.");
            }
        }
        finally { linphone_call_params_unref(parameters); }
    }
}
