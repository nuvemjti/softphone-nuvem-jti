using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed partial class Phone
{
    private DirectoryEntry[] personalContacts;
    private bool loadingContacts;
    private DateTime nextContactUpdate;
    private static string ContactFile { get { return Path.Combine(AccountProfile.Folder, "personal-contacts.json"); } }
    private DirectoryEntry[] PersonalContacts
    {
        get
        {
            if (personalContacts == null)
            {
                try {
                    personalContacts = File.Exists(ContactFile)
                        ? new JavaScriptSerializer().Deserialize<DirectoryEntry[]>(File.ReadAllText(ContactFile)) : null;
                } catch (IOException) { } catch (InvalidOperationException) { } catch (ArgumentException) { }
                if (personalContacts == null) personalContacts = new DirectoryEntry[0];
            }
            return personalContacts;
        }
    }

    private async void RefreshContactsWhenOpen()
    {
        if (Visible && !showingCall && selectedPage == 1 && !loadingContacts && currentProfile != null
            && DateTime.UtcNow >= nextContactUpdate) await LoadContacts(null);
    }

    private void EditPersonalContact(DirectoryEntry current)
    {
        using (var dialog = new Form { Text = current == null ? "Novo contato pessoal" : "Editar contato pessoal",
            StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ClientSize = new Size(337, 177), Font = Font })
        {
            var fields = Table(1, 5);
            fields.Padding = new Padding(10);
            var name = new TextBox { Text = current == null ? "" : current.name, MaxLength = 100, Dock = DockStyle.Fill };
            var value = new TextBox { Text = current == null ? "" : current.number, MaxLength = 32, Dock = DockStyle.Fill };
            fields.Controls.Add(TextLabel("Nome"), 0, 0);
            fields.Controls.Add(name, 0, 1);
            fields.Controls.Add(TextLabel("Número"), 0, 2);
            fields.Controls.Add(value, 0, 3);
            Button save = ButtonFor("Salvar", () => {
                string caption = name.Text.Trim(), digits = value.Text.Trim();
                if (caption.Length == 0 || !Regex.IsMatch(digits, @"\A\+?[0-9*#]{1,32}\z"))
                    throw new InvalidOperationException("Informe um nome e um número válido.");
                var updated = PersonalContacts.Where(item => item != current && item.number != digits)
                    .Concat(new[] { new DirectoryEntry { name = caption, number = digits, type = "pessoal" } }).ToArray();
                SavePersonal(updated);
                dialog.Close();
            }, 0);
            var buttons = current == null ? EqualButtons(save) : EqualButtons(save, ButtonFor("Excluir", () => {
                SavePersonal(PersonalContacts.Where(item => item != current).ToArray());
                dialog.Close();
            }, 0));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            fields.Controls.Add(buttons, 0, 4);
            dialog.Controls.Add(fields);
            dialog.AcceptButton = save;
            dialog.ShowDialog(this);
        }
    }

    private void SavePersonal(DirectoryEntry[] next)
    {
        try {
            Directory.CreateDirectory(AccountProfile.Folder);
            string pending = ContactFile + ".tmp";
            File.WriteAllText(pending, new JavaScriptSerializer().Serialize(next));
            if (File.Exists(ContactFile)) File.Replace(pending, ContactFile, null); else File.Move(pending, ContactFile);
            personalContacts = next;
            ShowContacts();
        } catch (IOException) {
            throw new InvalidOperationException("Não foi possível salvar os contatos pessoais.");
        } catch (UnauthorizedAccessException) {
            throw new InvalidOperationException("Não foi possível salvar os contatos pessoais.");
        }
    }
}
