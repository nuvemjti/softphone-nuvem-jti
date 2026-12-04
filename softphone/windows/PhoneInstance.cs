using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class PhoneInstance
{
    internal const string MutexName = @"Local\NuvemJTi.Softphone";
    internal const string ExitEventName = @"Local\NuvemJTi.Softphone.Exit";
    internal const string OpenEventName = @"Local\NuvemJTi.Softphone.Open";

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr wParam, IntPtr lParam,
        uint flags, uint timeoutMs, out UIntPtr result);
    private delegate bool WindowVisitor(IntPtr window, IntPtr context);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visitor, IntPtr context);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr window, StringBuilder title, int capacity);

    internal static bool Acquire(Mutex mutex, int milliseconds)
    {
        try { return mutex.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; }
    }

    internal static bool Signal(string eventName)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
        try
        {
            using (var signal = EventWaitHandle.OpenExisting(eventName))
                return signal.Set();
        }
        catch (WaitHandleCannotBeOpenedException) { return false; }
    }

    internal static bool RequestStop(Mutex mutex, string installedExecutable)
    {
        if (Acquire(mutex, 0)) return true;
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) return false;
        if (!Signal(ExitEventName)) CloseLegacy(installedExecutable);
        return Acquire(mutex, 10000);
    }

    private static void CloseLegacy(string executable)
    {
        string installedPath = Path.GetFullPath(executable);
        int session;
        using (var current = Process.GetCurrentProcess()) session = current.SessionId;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(installedPath)))
        using (process)
        {
            try
            {
                if (process.SessionId != session || !string.Equals(process.MainModule.FileName, installedPath,
                    StringComparison.OrdinalIgnoreCase)) continue;
                var window = LegacyWindow(process.Id);
                if (window == IntPtr.Zero) continue;
                UIntPtr allowed;
                var result = SendMessageTimeout(window, 0x0011, UIntPtr.Zero, new IntPtr(1), 2, 1500, out allowed);
                if (result != IntPtr.Zero && allowed != UIntPtr.Zero)
                    SendMessageTimeout(window, 0x0016, new UIntPtr(1), new IntPtr(1), 2, 1500, out allowed);
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }

    private static IntPtr LegacyWindow(int processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((window, context) => {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != (uint)processId) return true;
            var title = new StringBuilder(120);
            GetWindowText(window, title, title.Capacity);
            if (title.ToString() != "Nuvem JTi · Softphone") return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }
}
