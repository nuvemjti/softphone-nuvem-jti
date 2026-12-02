using System;
using System.Runtime.InteropServices;

internal sealed partial class SipCore
{
    private const int ReceiveOnly = 2, SendReceive = 3, UpdatedByRemote = 16;

    [UnmanagedFunctionPointer(Cdecl)] private delegate void VideoCallState(IntPtr engine, IntPtr call, int state, IntPtr message);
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
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_use_preview_window(IntPtr engine, byte enabled);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_native_preview_window_id(IntPtr engine, IntPtr window);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern void linphone_core_set_video_display_filter(IntPtr engine, string filter);
    [DllImport(Dll, CallingConvention = Cdecl)] private static extern IntPtr linphone_core_get_video_devices(IntPtr engine);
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

    private VideoCallState videoCallState;
    private IntPtr cameraCall, videoWindow;
    private bool previewing;
    internal bool VideoAvailable { get; private set; }
    internal bool SendingVideo { get { return cameraCall != IntPtr.Zero && cameraCall == Call; } }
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
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                linphone_core_set_video_display_filter(core, "MSOGL");
            linphone_core_enable_video_capture(core, 1);
            linphone_core_enable_video_preview(core, 0);
            var policy = linphone_factory_create_video_activation_policy(factory);
            if (policy == IntPtr.Zero) return;
            try
            {
                linphone_video_activation_policy_set_automatically_initiate(policy, 0);
                try
                {
                    linphone_video_activation_policy_set_automatically_accept_direction(policy, ReceiveOnly);
                    linphone_video_activation_policy_set_automatically_accept(policy, 1);
                }
                catch (EntryPointNotFoundException) { linphone_video_activation_policy_set_automatically_accept(policy, 0); }
                linphone_core_set_video_activation_policy(core, policy);
            }
            finally { linphone_video_activation_policy_unref(policy); }

            var callbacks = linphone_factory_create_core_cbs(factory);
            if (callbacks == IntPtr.Zero) return;
            videoCallState = (engine, call, state, message) =>
            {
                if (call == IntPtr.Zero) return;
                if (call == cameraCall && (state == End || state == Error || state == Released)) StopCamera();
                else if (call != cameraCall && (state == Incoming || state == 3 || state == Connected))
                    linphone_call_enable_camera(call, 0);
                if (state == UpdatedByRemote) AcceptVideoUpdate(call);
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
            linphone_call_params_set_video_direction(parameters, sending ? SendReceive : ReceiveOnly);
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
        if (!VideoAvailable || window == videoWindow) return;
        linphone_core_set_native_video_window_id(core, window);
        videoWindow = window;
    }

    private static bool PhysicalCamera(string device)
    {
        return !string.IsNullOrEmpty(device) && device.IndexOf("StaticImage", StringComparison.OrdinalIgnoreCase) < 0
            && device.IndexOf("Static picture", StringComparison.OrdinalIgnoreCase) < 0;
    }

    internal bool SelectPhysicalCamera()
    {
        if (!VideoAvailable) return false;
        var selected = linphone_core_get_video_device(core);
        if (selected != IntPtr.Zero && PhysicalCamera(DecodeDeviceName(NativeName(selected)))) return true;
        var devices = linphone_core_get_video_devices(core);
        if (devices == IntPtr.Zero) return false;
        for (int offset = 0; ; offset += IntPtr.Size)
        {
            var name = Marshal.ReadIntPtr(devices, offset);
            if (name == IntPtr.Zero) return false;
            if (PhysicalCamera(DecodeDeviceName(NativeName(name))) &&
                linphone_core_set_video_device(core, name) == 0) return true;
        }
    }

    internal void StartCameraTest(IntPtr window)
    {
        if (!VideoAvailable || CallState != 0 || Consulting || !SelectPhysicalCamera())
            throw new InvalidOperationException("Nenhuma câmera disponível para teste. Confira a câmera e as permissões do Windows.");
        linphone_core_use_preview_window(core, 1);
        linphone_core_set_native_preview_window_id(core, window);
        linphone_core_enable_video_preview(core, 1);
        previewing = true;
    }

    internal void StopCameraTest()
    {
        if (!previewing) return;
        previewing = false;
        linphone_core_enable_video_preview(core, 0);
        linphone_core_set_native_preview_window_id(core, IntPtr.Zero);
        linphone_core_use_preview_window(core, 0);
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
        IntPtr call = Call;
        bool enable = !SendingVideo;
        StopCamera();
        var parameters = linphone_core_create_call_params(core, call);
        if (parameters == IntPtr.Zero) throw new InvalidOperationException("Não foi possível preparar o vídeo.");
        try
        {
            if (enable)
            {
                cameraCall = linphone_call_ref(call);
                linphone_call_enable_camera(call, 1);
            }
            linphone_call_params_enable_video(parameters, (byte)(enable || ReceivingVideo ? 1 : 0));
            linphone_call_params_set_video_direction(parameters, enable ? SendReceive : ReceiveOnly);
            if (linphone_call_update(call, parameters) != 0)
            {
                StopCamera();
                throw new InvalidOperationException("Não foi possível mudar o vídeo. A chamada continua por voz.");
            }
        }
        finally { linphone_call_params_unref(parameters); }
    }
}
