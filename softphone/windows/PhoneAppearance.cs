using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

internal sealed partial class Phone
{
    private static Bitmap ReadLogo(string resource)
    {
        using (var asset = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            if (asset != null) using (var image = Image.FromStream(asset))
                return new Bitmap(image);
        return null;
    }

    private static string AppearancePath { get { return Path.Combine(AccountProfile.Folder, "appearance.txt"); } }

    private void RestoreAppearance()
    {
        try
        {
            string saved = File.ReadAllText(AppearancePath);
            if (saved.StartsWith("dark")) ToggleTheme();
            if (saved.EndsWith("compact")) ToggleCompact();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void SaveAppearance()
    {
        try
        {
            Directory.CreateDirectory(AccountProfile.Folder);
            File.WriteAllText(AppearancePath, (dark ? "dark" : "light") + (compact ? "-compact" : "-expanded"));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void ToggleTheme()
    {
        dark = !dark;
        ApplyTheme();
    }

    private void ToggleCompact()
    {
        compact = !compact;
        if (compact)
        {
            expandedSize = ClientSize;
            ClientSize = new Size(405, 641);
        }
        else ClientSize = expandedSize;
        compactButton.Text = compact ? "Expandir" : "Modo compacto";
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    private Color ChromeSurface { get { return dark ? Color.FromArgb(31, 24, 39) : Color.FromArgb(248, 245, 250); } }

    private void StyleNavigation()
    {
        for (int index = 0; index < navigation.Length; index++)
        {
            var button = navigation[index];
            bool selected = index == selectedPage;
            button.BackColor = selected
                ? (dark ? Color.FromArgb(72, 43, 89) : Color.FromArgb(240, 226, 248))
                : ChromeSurface;
            button.ForeColor = selected
                ? (dark ? Color.FromArgb(236, 198, 251) : Purple)
                : (dark ? Color.WhiteSmoke : Ink);
        }
    }

    private void ApplyTheme()
    {
        brand.Image = dark ? darkLogo : lightLogo;
        themeButton.AccessibleName = dark ? "Usar tema claro" : "Usar tema escuro";
        ((PhoneButton)themeButton).Glyph = dark ? "\uE706" : "\uE708";
        Color surface = dark ? Color.FromArgb(23, 18, 30) : Color.White;
        Color card = dark ? Color.FromArgb(40, 30, 49) : Color.FromArgb(248, 244, 250);
        Color tint = dark ? Color.FromArgb(69, 43, 84) : Color.FromArgb(241, 229, 249);
        Color stroke = dark ? Color.FromArgb(76, 59, 88) : Color.FromArgb(231, 222, 236);
        Color text = dark ? Color.FromArgb(248, 242, 252) : Color.FromArgb(31, 22, 40);
        Color secondary = dark ? Color.FromArgb(208, 195, 219) : Color.FromArgb(103, 91, 115);
        Color accent = dark ? Color.FromArgb(231, 188, 249) : Purple;
        Action<Control> style = null;
        style = control =>
        {
            string role = control.Tag as string;
            if (role == "call-screen") return;
            control.ForeColor = role == "muted" ? secondary : role == "accent" ? accent : text;
            if (control is PhoneButton)
            {
                var button = (PhoneButton)control;
                button.Stroke = stroke;
                if (role == "primary")
                {
                    button.BackColor = Lime;
                    button.ForeColor = Color.FromArgb(19, 26, 4);
                    button.DrawBorder = false;
                }
                else if (role == "danger")
                {
                    button.BackColor = Color.FromArgb(168, 40, 75);
                    button.ForeColor = Color.White;
                    button.DrawBorder = false;
                }
                else button.BackColor = role == "key" ? card : surface;
            }
            else if (control is ComboBox)
            {
                control.BackColor = Color.White;
                control.ForeColor = Ink;
            }
            else if (control is Label || control is PictureBox) control.BackColor = Color.Transparent;
            else if (role == "chrome") control.BackColor = ChromeSurface;
            else if (role == "card") control.BackColor = card;
            else if (role == "tint") control.BackColor = tint;
            else if (control is TextBox || control is ListView || control is NumericUpDown || control is CheckBox) control.BackColor = surface;
            else if (control.Parent != null && control.Parent.BackColor != Color.Transparent && role != "input")
                control.BackColor = control.Parent.BackColor;
            else control.BackColor = surface;
            var rounded = control as PhoneCard;
            if (rounded != null) rounded.Stroke = role == "tint" ? tint : stroke;
            foreach (Control child in control.Controls) style(child);
            control.Invalidate();
        };
        style(this);
        foreach (var page in pages) if (page.Parent == null) style(page);
        StyleNavigation();
        StyleSettingsTabs();
    }
}
