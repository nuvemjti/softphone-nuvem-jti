using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed partial class Phone
{
    private static readonly string[] NavGlyphs = { "\uE717", "\uE716", "\uE81C", "\uE713" };
    private const string PhoneGlyph = "\uE717";
    private Label callDescription;
    private TableLayoutPanel navigationBar;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);

    private static void SetCue(TextBox field, string text)
    {
        if (!IsLinux) SendMessage(field.Handle, 0x1501, IntPtr.Zero, text);
    }

    private void BuildPreviewLayout()
    {
        var shell = Table(1, 3);
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 57));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 63));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        phoneShell = shell;
        Controls.Add(shell);

        var header = Table(3, 1);
        header.Tag = "chrome";
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 134));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 45));
        header.Padding = new Padding(11, 8, 10, 8);
        var title = Row(150);
        title.Dock = DockStyle.Fill;
        title.Margin = Padding.Empty;
        brand = new BrandMark { Width = 52, Height = 35, AccessibleName = "Nuvem JTi",
            Margin = new Padding(0, 3, 9, 0) };
        lightLogo = ReadLogo("logo-light.png");
        darkLogo = ReadLogo("logo-dark.png");
        title.Controls.Add(brand);
        var name = TextLabel("Softphone", 10);
        name.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        name.Margin = new Padding(0, 12, 0, 0);
        title.Controls.Add(name);
        header.Controls.Add(title, 0, 0);
        compactButton = ButtonFor("Modo compacto", ToggleCompact, 125);
        themeButton = ButtonFor("", ToggleTheme, 39);
        themeButton.AccessibleName = "Alternar tema claro e escuro";
        ((PhoneButton)themeButton).Glyph = "\uE708";
        header.Controls.Add(compactButton, 1, 0);
        header.Controls.Add(themeButton, 2, 0);
        shell.Controls.Add(header, 0, 0);

        navigationBar = Table(4, 1);
        navigationBar.Tag = "chrome";
        navigationBar.Padding = new Padding(5, 3, 5, 3);
        string[] names = { "Discador", "Contatos", "Histórico", "Configurações" };
        for (int i = 0; i < names.Length; i++)
        {
            int page = i;
            navigationBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            var button = (PhoneButton)ButtonFor(names[i], () => OpenPage(page), 100);
            button.Glyph = NavGlyphs[i];
            button.Stacked = true;
            button.DrawBorder = false;
            button.Dock = DockStyle.Fill;
            button.Font = new Font("Segoe UI", 8);
            navigation[i] = button;
            navigationBar.Controls.Add(button, i, 0);
        }
        shell.Controls.Add(navigationBar, 0, 1);

        var workspace = Table(1, 2);
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        workspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
        workspace.Controls.Add(deck, 0, 0);
        status.Margin = new Padding(13, 2, 8, 0);
        status.Font = new Font("Segoe UI", 8);
        workspace.Controls.Add(status, 0, 1);
        shell.Controls.Add(workspace, 0, 2);
        pages[0] = BuildPreviewPhone();
        BuildCallScreen();
        pages[1] = BuildList(false);
        pages[2] = BuildList(true);
        pages[3] = BuildSettings();
        OpenPage(0);
        ApplyTheme();
        RestoreAppearance();
        FormClosed += (sender, e) => { lightLogo.Dispose(); darkLogo.Dispose(); };
    }

    private Panel BuildPreviewPhone()
    {
        var dialScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        var dialContent = Table(1, 7);
        dialContent.Dock = DockStyle.Top;
        dialContent.Margin = Padding.Empty;
        int[] heights = { 74, 44, 24, 39, 9, 216, 46 };
        dialContent.Height = 452;
        foreach (var height in heights) dialContent.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        dialScroll.Controls.Add(dialContent);

        var callCard = new PhoneCard { Dock = DockStyle.Fill, Tag = "card", Margin = new Padding(0, 0, 0, 5),
            Padding = new Padding(12, 10, 12, 7) };
        var callHeader = Table(2, 1);
        callHeader.Tag = "card";
        callHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 43));
        callHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var symbol = new PhoneCard { Width = 37, Height = 37, Radius = 10, Tag = "tint", Margin = new Padding(0, 5, 4, 0) };
        symbol.Controls.Add(new Label { Text = IsLinux ? "☎" : PhoneGlyph, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe MDL2 Assets", 12), Tag = "accent" });
        callHeader.Controls.Add(symbol);
        var context = Stack(Paper, 0);
        context.AutoScroll = false;
        context.Tag = "card";
        callTitle.Text = "Chamada";
        callTitle.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        callTitle.Margin = new Padding(0, 0, 0, 1);
        callDescription = TextLabel("Nenhuma chamada em andamento", 9);
        callDescription.Margin = Padding.Empty;
        callDescription.Tag = "muted";
        context.Controls.AddRange(new Control[] { callTitle, callDescription });
        callHeader.Controls.Add(context, 1, 0);
        callCard.Controls.Add(callHeader);
        dialContent.Controls.Add(callCard, 0, 0);

        var title = TextLabel("Discador", 17);
        title.Font = new Font("Segoe UI", 17, FontStyle.Bold);
        title.Margin = new Padding(0, 10, 0, 0);
        dialContent.Controls.Add(title, 0, 1);
        var prompt = TextLabel("Número ou ramal", 9);
        prompt.Tag = "muted";
        prompt.Margin = new Padding(0, 2, 0, 0);
        dialContent.Controls.Add(prompt, 0, 2);
        var inputRow = Table(2, 1);
        inputRow.Margin = Padding.Empty;
        inputRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 48));
        var field = new PhoneCard { Dock = DockStyle.Fill, Tag = "input", Radius = 9, Margin = Padding.Empty,
            Padding = new Padding(9, 9, 8, 0) };
        number.Font = new Font("Segoe UI", 10);
        number.BorderStyle = BorderStyle.None;
        number.Dock = DockStyle.Top;
        number.Tag = "input";
        number.AccessibleName = "Número ou ramal";
        number.HandleCreated += (sender, e) => SetCue(number, "Digite para ligar");
        field.Controls.Add(number);
        inputRow.Controls.Add(field);
        var erase = ButtonFor("⌫", DeleteDigit, 40);
        erase.Font = new Font("Segoe UI Symbol", 12);
        erase.AccessibleName = "Apagar último dígito";
        erase.Dock = DockStyle.Fill;
        erase.Margin = new Padding(9, 1, 0, 1);
        erase.Tag = "plain";
        inputRow.Controls.Add(erase, 1, 0);
        dialContent.Controls.Add(inputRow, 0, 3);

        var keypad = Table(3, 4);
        keypad.Margin = Padding.Empty;
        for (int i = 0; i < 3; i++) keypad.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        for (int i = 0; i < 4; i++) keypad.RowStyles.Add(new RowStyle(SizeType.Percent, 25));
        var letters = new[] { "", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ", "", "", "" };
        for (int i = 0; i < 12; i++)
        {
            char digit = "123456789*0#"[i];
            var key = (PhoneButton)ButtonFor(digit.ToString(), () => DialKey(digit), 0);
            key.Hint = letters[i];
            key.Font = new Font("Segoe UI", 13, FontStyle.Bold);
            key.Tag = "key";
            key.Dock = DockStyle.Fill;
            key.Margin = new Padding(i % 3 == 0 ? 0 : 5, 0, 0, 6);
            keypad.Controls.Add(key, i % 3, i / 3);
        }
        dialContent.Controls.Add(keypad, 0, 5);
        dial = ButtonFor("Ligar", () => sip.Dial(Destination(number.Text)), 0);
        ((PhoneButton)dial).Glyph = PhoneGlyph;
        dial.Dock = DockStyle.Fill;
        dial.Margin = new Padding(0, 3, 0, 6);
        dial.Tag = "primary";
        dial.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        dialContent.Controls.Add(dial, 0, 6);
        number.KeyDown += (sender, e) => { if (e.KeyCode == Keys.Enter && dial.Enabled) { dial.PerformClick(); e.SuppressKeyPress = true; } };

        return dialScroll;
    }

    private void DeleteDigit()
    {
        if (number.SelectionLength > 0) { number.SelectedText = ""; return; }
        int cursor = number.SelectionStart;
        if (cursor == 0) return;
        number.Text = number.Text.Remove(cursor - 1, 1);
        number.SelectionStart = cursor - 1;
    }

    private void DialKey(char digit)
    {
        if (sip.CallState == SipCore.Active) sip.Dtmf(digit);
        else if (number.TextLength - number.SelectionLength < number.MaxLength) number.SelectedText = digit.ToString();
    }
}
