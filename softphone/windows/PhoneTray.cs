using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class Phone
{
    private NotifyIcon tray;
    private ContextMenuStrip trayMenu;
    private int previousCallState;
    private bool exitRequested;
    private bool topMostBeforeRinging;
    private EventWaitHandle exitSignal, openSignal;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    private void EnableTray()
    {
        if (!IsLinux)
        {
            exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, PhoneInstance.ExitEventName);
            openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, PhoneInstance.OpenEventName);
        }
        trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Abrir Softphone", null, (sender, e) => RestoreFromTray());
        trayMenu.Items.Add("Sair", null, (sender, e) => {
            exitRequested = true;
            Close();
        });
        tray = new NotifyIcon { Icon = Icon, Text = "Softphone Nuvem JTi", ContextMenuStrip = trayMenu, Visible = true };
        tray.DoubleClick += (sender, e) => RestoreFromTray();
        Resize += (sender, e) => { if (WindowState == FormWindowState.Minimized) Hide(); };
    }

    private bool HandleInstanceSignals()
    {
        if (exitSignal != null && exitSignal.WaitOne(0))
        {
            exitRequested = true;
            Close();
            return true;
        }
        if (openSignal != null && openSignal.WaitOne(0)) RestoreFromTray();
        return false;
    }

    private void CloseToTray(object sender, FormClosingEventArgs e)
    {
        if (exitRequested || e.CloseReason != CloseReason.UserClosing || tray == null) return;
        e.Cancel = true;
        Hide();
    }

    private void RestoreFromTray()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private void SyncTray(int state, string status)
    {
        if (tray == null) return;
        string tooltip = "Nuvem JTi · " + status;
        if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
        if (tray.Text != tooltip) tray.Text = tooltip;
        if (state == SipCore.Incoming && previousCallState != state)
        {
            OpenPage(0);
            RestoreFromTray();
            topMostBeforeRinging = TopMost;
            TopMost = true;
            BringToFront();
            if (!IsLinux) SetForegroundWindow(Handle);
        }
        else if (previousCallState == SipCore.Incoming && state != SipCore.Incoming)
            TopMost = topMostBeforeRinging;
        previousCallState = state;
    }

    private void ReleaseTray()
    {
        if (exitSignal != null) exitSignal.Dispose();
        if (openSignal != null) openSignal.Dispose();
        if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        if (trayMenu != null) trayMenu.Dispose();
    }
}
