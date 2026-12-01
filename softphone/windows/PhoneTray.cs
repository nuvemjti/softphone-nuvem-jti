using System;
using System.Windows.Forms;

internal sealed partial class Phone
{
    private NotifyIcon tray;
    private ContextMenuStrip trayMenu;
    private int previousCallState;
    private bool exitRequested;

    private void EnableTray()
    {
        trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Abrir Softphone", null, (sender, e) => RestoreFromTray());
        trayMenu.Items.Add("Sair", null, (sender, e) => {
            exitRequested = true;
            Close();
        });
        tray = new NotifyIcon { Icon = Icon, Text = "Softphone Nuvem JTi", ContextMenuStrip = trayMenu, Visible = true };
        tray.DoubleClick += (sender, e) => RestoreFromTray();
        Resize += (sender, e) => { if (WindowState == FormWindowState.Minimized) Hide(); };
        VisibleChanged += (sender, e) => { if (!Visible) sip.StopCamera(); };
    }

    private void CloseToTray(object sender, FormClosingEventArgs e)
    {
        if (exitRequested || e.CloseReason != CloseReason.UserClosing || tray == null) return;
        e.Cancel = true;
        Hide();
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void SyncTray(int state, string status)
    {
        if (tray == null) return;
        string tooltip = "Nuvem JTi · " + status;
        if (tooltip.Length > 63) tooltip = tooltip.Substring(0, 63);
        if (tray.Text != tooltip) tray.Text = tooltip;
        if (state == SipCore.Incoming && previousCallState != state && !Visible)
        {
            OpenPage(0);
            RestoreFromTray();
        }
        previousCallState = state;
    }

    private void ReleaseTray()
    {
        if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        if (trayMenu != null) trayMenu.Dispose();
    }
}
