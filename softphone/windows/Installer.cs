using Microsoft.Win32;
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

internal static class Installer
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool validate = args.Length == 2 && args[0] == "--verify-payload";
        Mutex update = null;
        bool ownsUpdate = false;
        try
        {
            if (!Environment.Is64BitOperatingSystem)
                throw new InvalidOperationException("O softphone requer Windows de 64 bits.");
            string root = validate ? Path.GetFullPath(args[1]) : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuvem JTi", "Softphone", "Application");
            if (!validate && MessageBox.Show("Instalar o softphone Nuvem JTi para este usuário?", "Nuvem JTi",
                MessageBoxButtons.YesNo) != DialogResult.Yes) return 0;
            if (!validate)
            {
                update = new Mutex(false, PhoneInstance.MutexName);
                ownsUpdate = PhoneInstance.RequestStop(update, Path.Combine(root, "bin", "NuvemJTi.Softphone.exe"));
                if (!ownsUpdate) return 2;
            }
            Directory.CreateDirectory(root);
            using (Stream payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("softphone.zip"))
            using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry item in archive.Entries)
                {
                    string destination = Path.GetFullPath(Path.Combine(root, item.FullName));
                    if (!destination.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Caminho inválido no instalador.");
                    if (item.Name == "") Directory.CreateDirectory(destination);
                    else {
                        Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        item.ExtractToFile(destination, true);
                    }
                }
            }
            if (validate) return 0;
            string bin = Path.Combine(root, "bin");
            string app = Path.Combine(bin, "NuvemJTi.Softphone.exe");
            using (RegistryKey protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\nuvemjti"))
            {
                protocol.SetValue("", "URL: Softphone Nuvem JTi");
                protocol.SetValue("URL Protocol", "");
                using (RegistryKey icon = protocol.CreateSubKey("DefaultIcon"))
                    icon.SetValue("", "\"" + app + "\",0");
                using (RegistryKey command = protocol.CreateSubKey(@"shell\open\command"))
                    command.SetValue("", "\"" + app + "\" \"%1\"");
            }
            Type automation = Type.GetTypeFromProgID("WScript.Shell");
            dynamic shell = Activator.CreateInstance(automation);
            foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.DesktopDirectory })
            {
                string destination = Environment.GetFolderPath(folder);
                if (string.IsNullOrEmpty(destination) || !Directory.Exists(destination)) continue;
                string link = Path.Combine(destination, "Softphone Nuvem JTi.lnk");
                dynamic shortcut = shell.CreateShortcut(link);
                shortcut.TargetPath = app;
                shortcut.WorkingDirectory = bin;
                shortcut.IconLocation = app + ",0";
                shortcut.Save();
            }
            MessageBox.Show("Instalação concluída. Volte à página do seu ramal e clique em Abrir aplicativo e ativar ramal.",
                "Nuvem JTi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception)
        {
            if (!validate) MessageBox.Show("Não foi possível instalar. Feche o aplicativo e tente novamente.", "Nuvem JTi");
            return 1;
        }
        finally
        {
            if (ownsUpdate) update.ReleaseMutex();
            if (update != null) update.Dispose();
        }
    }
}
