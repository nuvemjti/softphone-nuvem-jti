using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

internal sealed partial class Phone
{
    private static readonly Color Ink = Color.FromArgb(18, 8, 26);
    private static readonly Color Purple = Color.FromArgb(137, 23, 178);
    private static readonly Color Lime = Color.FromArgb(201, 219, 83);
    private static readonly Color Paper = Color.FromArgb(249, 245, 252);
    private readonly TableLayoutPanel deck = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, Padding = new Padding(12) };
    private readonly Label callTitle = new Label { AutoSize = true };
    private readonly Label transferStatus = new Label { AutoSize = true, MaximumSize = new Size(340, 0) };
    private readonly TextBox target = new TextBox { Width = 225, MaxLength = 33 };
    private readonly TextBox search = new TextBox { Width = 210 };
    private readonly ComboBox contactType = Picker(138);
    private readonly ListView directory = new ListView();
    private readonly ListView history = new ListView();
    private readonly Panel[] pages = new Panel[4];
    private readonly Button[] navigation = new Button[4];
    private Button consult, conclude, cancel;
    private TrackBar speaker, microphone;
    private AccountProfile currentProfile;
    private DirectoryEntry[] contacts = new DirectoryEntry[0];
    private PictureBox brand;
    private Bitmap lightLogo, darkLogo;
    private Button compactButton, themeButton;
    private bool compact, dark;
    private int selectedPage;
    private Size expandedSize;

    private static TableLayoutPanel Table(int columns, int rows)
    {
        return new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows };
    }
    private static FlowLayoutPanel Stack(Color background, int padding = 15)
    {
        return new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = background, ForeColor = background == Paper ? Ink : Color.White,
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(padding) };
    }
    private static FlowLayoutPanel Row(int width, params Control[] controls)
    {
        var row = new FlowLayoutPanel { Width = width, AutoSize = false, Height = 42, WrapContents = false, Margin = new Padding(0, 3, 0, 0) };
        row.Controls.AddRange(controls);
        return row;
    }
    private static Label TextLabel(string text, int size = 10)
    {
        return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 5, 3, 4), Font = new Font("Segoe UI", size) };
    }

    private TrackBar Gain(FlowLayoutPanel panel, string label)
    {
        var caption = TextLabel(label + " · 0 dB");
        var gain = new TrackBar { Minimum = -20, Maximum = 10, Value = 0, Width = 167, Height = 33, TickStyle = TickStyle.None,
            AccessibleName = label };
        gain.ValueChanged += (sender, e) => caption.Text = label + " · " + gain.Value + " dB";
        panel.Controls.Add(caption);
        panel.Controls.Add(Row(272, gain, ButtonFor("Restaurar", () => gain.Value = 0, 83)));
        return gain;
    }
    private void ApplyAudio() { sip.Audio(speaker.Value, microphone.Value); }

    private Panel BuildSettings()
    {
        var settings = Table(1, 4);
        settings.Padding = new Padding(3, 0, 3, 0);
        settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        settings.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 79));
        var title = TextLabel("Configurações", 17);
        title.Margin = new Padding(1, 8, 0, 0);
        var heading = Table(1, 2);
        heading.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        heading.Controls.Add(title, 0, 0);
        var version = TextLabel("Versão " + Application.ProductVersion);
        version.Margin = new Padding(1, 0, 0, 0);
        heading.Controls.Add(version, 0, 1);
        settings.Controls.Add(heading, 0, 0);

        string[] names = { "Áudio", "Telefonia e rede", "Conta" };
        for (int i = 0; i < names.Length; i++)
        {
            int destination = i;
            settingsTabs[i] = ButtonFor(names[i], () => ShowSettings(destination), 0);
        }
        settings.Controls.Add(EqualButtons(settingsTabs), 0, 1);
        settingsBody = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        settings.Controls.Add(settingsBody, 0, 2);
        settingsFooter = Table(1, 2);
        settingsFooter.Margin = Padding.Empty;
        settingsFooter.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        settingsFooter.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        settings.Controls.Add(settingsFooter, 0, 3);
        var audio = SettingsGrid(50, 50, 50, 50, 42, 50, 42);
        var phone = SettingsGrid(50, 50, 50);
        settingsPages[0] = audio;
        settingsPages[1] = phone;
        var account = SettingsGrid(58, 42, 42);
        settingsPages[2] = account;
        activation.AccessibleName = "Link de ativação";
        PlaceSetting(account, MakeField("Link de ativação do PABX", activation), 0);
        activate = ButtonFor("Ativar ramal", () => { }, 120);
        activate.Click += async (sender, e) => await Activate(activation.Text);
        PlaceSetting(account, EqualButtons(activate), 1);
        var remove = ButtonFor("Remover conta", () => {
            if (sip.CallState != 0 || applyingMedia) { ShowError("Aguarde o ramal ficar livre antes de remover a conta."); return; }
            if (MessageBox.Show("Remover a conta SIP deste computador?", Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            sip.Dispose();
            AccountProfile.Clear();
            currentProfile = null;
            extension = null;
            contacts = new DirectoryEntry[0];
            ShowContacts();
            ShowHistory();
            FillMedia();
        }, 140);
        PlaceSetting(account, EqualButtons(remove), 2);
        BuildMedia(audio, phone);
        settingsBody.Controls.Add(audio);
        return settings;
    }

    private Panel BuildList(bool isHistory)
    {
        var page = Table(1, 4);
        page.Padding = new Padding(3, 0, 3, 0);
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        var heading = TextLabel(isHistory ? "Histórico deste aparelho" : "Contatos da empresa", 17);
        heading.Margin = new Padding(1, 8, 0, 0);
        page.Controls.Add(heading, 0, 0);
        var tools = Table(isHistory ? 2 : 3, 1);
        tools.Margin = Padding.Empty;
        tools.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var refresh = ButtonFor("Atualizar", () => { if (isHistory) ShowHistory(); }, 80);
        refresh.Dock = DockStyle.Fill;
        refresh.Margin = new Padding(4, 2, 0, 5);
        if (!isHistory)
        {
            refresh.Click += async (sender, e) => await LoadContacts(refresh);
            search.AccessibleName = "Buscar contatos";
            search.HandleCreated += (sender, e) => SetCue(search, "Buscar por nome ou número");
            contactType.AccessibleName = "Tipo de contato";
            contactType.Items.AddRange(new object[] { "Todos", "Ramais", "Filas", "URAs", "Pessoais" });
            contactType.SelectedIndex = 0;
            search.TextChanged += (sender, e) => ShowContacts();
            contactType.SelectedIndexChanged += (sender, e) => ShowContacts();
            search.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            contactType.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            search.Margin = new Padding(1, 0, 5, 0);
            contactType.Margin = new Padding(0, 0, 4, 0);
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            tools.Controls.Add(search, 0, 0);
            tools.Controls.Add(contactType, 1, 0);
        }
        tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 83));
        tools.Controls.Add(refresh, isHistory ? 1 : 2, 0);
        page.Controls.Add(tools, 0, 1);
        var list = isHistory ? history : directory;
        list.View = View.Details;
        list.Dock = DockStyle.Fill;
        list.FullRowSelect = true;
        list.MultiSelect = false;
        list.HideSelection = false;
        list.Margin = Padding.Empty;
        list.Columns.Add("Número");
        list.Columns.Add(isHistory ? "Chamada" : "Nome");
        list.Columns.Add(isHistory ? "Início" : "Tipo");
        if (isHistory) list.Columns.Add("Duração");
        list.ClientSizeChanged += (sender, e) => FitListColumns(list, isHistory);
        list.HandleCreated += (sender, e) => FitListColumns(list, isHistory);
        page.Controls.Add(list, 0, 2);
        list.DoubleClick += (sender, e) => SelectNumber(list, false);
        var call = ButtonFor(isHistory ? "Retornar ligação" : "Ligar", () => SelectNumber(list, false), 0);
        var send = ButtonFor("Usar na transferência", () => SelectNumber(list, true), 0);
        var actions = isHistory ? EqualButtons(call, send) : EqualButtons(call, send, ButtonFor("Novo contato", () => EditPersonalContact(null), 0));
        if (!isHistory) {
            var menu = new ContextMenuStrip();
            var edit = menu.Items.Add("Editar contato pessoal", null, (sender, e) => {
                if (directory.SelectedItems.Count > 0) EditPersonalContact(directory.SelectedItems[0].Tag as DirectoryEntry);
            });
            menu.Opening += (sender, e) => {
                var item = directory.SelectedItems.Count == 0 ? null : directory.SelectedItems[0].Tag as DirectoryEntry;
                edit.Enabled = item != null && item.type == "pessoal";
            };
            directory.ContextMenuStrip = menu;
        }
        page.Controls.Add(actions, 0, 3);
        return page;
    }

    private static void FitListColumns(ListView list, bool isHistory)
    {
        // Reserve room for the native vertical scrollbar so loading results never adds horizontal scrolling.
        int available = Math.Max(0, list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4);
        if (available < 160) return;
        int[] sizes = isHistory ? new[] { 21, 24, 37, 18 } : new[] { 24, 54, 22 };
        int remaining = available;
        for (int i = 0; i < sizes.Length; i++)
        {
            int width = i == sizes.Length - 1 ? remaining : available * sizes[i] / 100;
            if (list.Columns[i].Width != width) list.Columns[i].Width = width;
            remaining -= width;
        }
    }

    private static TableLayoutPanel EqualButtons(params Button[] buttons)
    {
        var bar = Table(buttons.Length, 1);
        bar.Margin = Padding.Empty;
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 0; i < buttons.Length; i++)
        {
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / buttons.Length));
            var button = buttons[i];
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(i == 0 ? 0 : 6, 5, 0, 4);
            bar.Controls.Add(button, i, 0);
        }
        return bar;
    }

    private void SelectNumber(ListView list, bool forTransfer)
    {
        if (list.SelectedItems.Count == 0) return;
        var selected = list.SelectedItems[0].Text;
        if (forTransfer) { target.Text = selected; OpenPage(0); target.Focus(); }
        else { OpenPage(0); number.Text = selected; if (dial.Enabled) dial.PerformClick(); }
    }

    private async void OpenPage(int index)
    {
        deck.Controls.Clear();
        deck.Controls.Add(pages[index]);
        selectedPage = index;
        StyleNavigation();
        if (index == 2) ShowHistory();
        if (index == 1) {
            ShowContacts();
            if (currentProfile != null) await LoadContacts(null);
        }
    }

    private async System.Threading.Tasks.Task LoadContacts(Button refresh)
    {
        var requested = currentProfile;
        if (requested == null) { ShowError("Ative o ramal para consultar os contatos."); return; }
        if (loadingContacts) return;
        loadingContacts = true;
        nextContactUpdate = DateTime.UtcNow.AddMinutes(1);
        if (refresh != null) refresh.Enabled = false;
        try
        {
            var entries = await requested.Contacts();
            if (requested != currentProfile || IsDisposed) return;
            contacts = entries;
            ShowContacts();
        }
        catch (InvalidOperationException error) { if (!IsDisposed && refresh != null) ShowError(error.Message); }
        catch (Exception) { if (!IsDisposed && refresh != null) ShowError("Não foi possível atualizar o catálogo pelo HTTPS do painel."); }
        finally {
            loadingContacts = false;
            if (refresh != null && !refresh.IsDisposed) refresh.Enabled = true;
        }
    }
    private void ShowContacts()
    {
        string[] types = { "", "ramal", "fila", "ura", "pessoal" };
        string type = types[Math.Max(0, contactType.SelectedIndex)];
        string term = search.Text.Trim();
        directory.BeginUpdate();
        directory.Items.Clear();
        foreach (var item in contacts.Concat(PersonalContacts).Where(item => (type == "" || type == item.type)
            && (item.name.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 || item.number.Contains(term))))
            directory.Items.Add(new ListViewItem(new[] { item.number, item.name, item.type == "ura" ? "URA" : item.type == "fila" ? "Fila" : item.type == "pessoal" ? "Pessoal" : "Ramal" }) { Tag = item });
        directory.EndUpdate();
    }
    private void ShowHistory()
    {
        history.BeginUpdate();
        history.Items.Clear();
        foreach (var item in sip.History()) history.Items.Add(new ListViewItem(item));
        history.EndUpdate();
    }
}
