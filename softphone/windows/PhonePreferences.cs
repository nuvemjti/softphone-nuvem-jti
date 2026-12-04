using System;
using System.IO;
using System.Web.Script.Serialization;

internal sealed class PhonePreferences
{
    public string Protocol { get; set; }
    public int Port { get; set; }
    public int Dtmf { get; set; }
    public int Codec { get; set; }
    public string Capture { get; set; }
    public string Playback { get; set; }
    public string Ringer { get; set; }
    public string Camera { get; set; }
    public int EarGain { get; set; }
    public int MicGain { get; set; }

    public PhonePreferences() { Protocol = ""; Port = 5060; }

    private static string PathFor(AccountProfile profile)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return Path.Combine(AccountProfile.Folder, "Media-" + Convert.ToBase64String(sha.ComputeHash(
                System.Text.Encoding.UTF8.GetBytes(profile.Username + "@" + profile.Server + ":" + profile.Port)))
                    .Replace("/", "_").Replace("+", "-").TrimEnd('=') + ".json");
    }

    internal static PhonePreferences Load(AccountProfile profile)
    {
        string file = PathFor(profile);
        try
        {
            var prefs = new JavaScriptSerializer().Deserialize<PhonePreferences>(File.ReadAllText(file));
            if (prefs != null && (prefs.Protocol == "" || prefs.Protocol == "udp" || prefs.Protocol == "tcp" || prefs.Protocol == "tls")
                && prefs.Port >= 1 && prefs.Port <= 65535 && prefs.Dtmf >= 0 && prefs.Dtmf <= 3 && prefs.Codec >= 0 && prefs.Codec <= 2)
                return prefs;
        }
        catch (IOException) { }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        return new PhonePreferences();
    }

    internal void Save(AccountProfile profile)
    {
        Directory.CreateDirectory(AccountProfile.Folder);
        string file = PathFor(profile);
        string temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
