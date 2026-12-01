using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;
using System.Web.Script.Serialization;

internal sealed class AccountProfile
{
    public string Number { get; set; }
    public string Username { get; set; }
    public string Password { get; set; }
    public string Server { get; set; }
    public int Port { get; set; }
    public string Transport { get; set; }
    public string DirectoryUrl { get; set; }
    public string DirectoryToken { get; set; }

    internal async Task<DirectoryEntry[]> Contacts()
    {
        Uri url;
        if (!Uri.TryCreate(DirectoryUrl, UriKind.Absolute, out url) || url.Scheme != "https"
            || url.UserInfo != "" || url.Query != "?softphone=directory"
            || !Regex.IsMatch(DirectoryToken ?? "", @"\A[a-f0-9]{64}\z"))
            throw new InvalidOperationException("Ative o ramal novamente para habilitar os contatos.");
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        using (var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1048576 })
        {
            http.DefaultRequestHeaders.Add("X-Softphone-Token", DirectoryToken);
            return new JavaScriptSerializer().Deserialize<DirectoryEntry[]>(await http.GetStringAsync(url));
        }
    }

    internal static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nuvem JTi", "Softphone");
    private static readonly string FilePath = Path.Combine(Folder, "account.dpapi");

    internal void Validate()
    {
        if (!Regex.IsMatch(Number ?? "", @"\A[0-9]{1,16}\z") ||
            !Regex.IsMatch(Username ?? "", @"\A[A-Za-z0-9_.-]{1,64}\z") ||
            string.IsNullOrEmpty(Password) || Password.IndexOf('\0') >= 0 ||
            !Regex.IsMatch(Server ?? "", @"\A[a-zA-Z0-9][a-zA-Z0-9.-]{0,252}\z") ||
            Port < 1 || Port > 65535 || Array.IndexOf(new[] {"udp", "tcp", "tls"}, Transport) < 0)
            throw new InvalidOperationException("O painel retornou uma conta SIP inválida.");
    }

    internal static AccountProfile Load()
    {
        if (!File.Exists(FilePath)) return null;
        byte[] clear = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser);
        try { return new JavaScriptSerializer().Deserialize<AccountProfile>(Encoding.UTF8.GetString(clear)); }
        finally { Array.Clear(clear, 0, clear.Length); }
    }

    internal void Save()
    {
        Directory.CreateDirectory(Folder);
        byte[] clear = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this));
        string tmp = Path.Combine(Folder, Guid.NewGuid() + ".tmp");
        try
        {
            File.WriteAllBytes(tmp, ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
            else File.Move(tmp, FilePath);
        }
        finally { Array.Clear(clear, 0, clear.Length); if (File.Exists(tmp)) File.Delete(tmp); }
    }

    internal static void Clear() { File.Delete(FilePath); }

    internal static bool ParseActivation(string link, out Uri panel, out string code)
    {
        panel = null;
        code = null;
        Uri uri;
        if (!Uri.TryCreate(link, UriKind.Absolute, out uri) || uri.Scheme != "nuvemjti" || uri.Host != "activate") return false;
        var query = HttpUtility.ParseQueryString(uri.Query);
        code = query["code"];
        return Regex.IsMatch(code ?? "", @"\A[a-f0-9]{64}\z") && Uri.TryCreate(query["panel"], UriKind.Absolute, out panel)
            && panel.Scheme == Uri.UriSchemeHttps && panel.UserInfo == "" && panel.Query == "" && panel.Fragment == ""
            && Regex.IsMatch(panel.AbsolutePath, @"\A(?:/[A-Za-z0-9_-]+)*/\z");
    }

    internal static async Task<AccountProfile> Redeem(Uri panel, string code)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        using (var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 16384 })
        using (var form = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("code", code) }))
        using (var response = await http.PostAsync(new Uri(panel.AbsoluteUri + "?softphone=redeem"), form))
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new InvalidOperationException("Código inválido, usado ou expirado. Gere outro no PABX.");
            response.EnsureSuccessStatusCode();
            var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(await response.Content.ReadAsStringAsync());
            var profile = new AccountProfile {
                Number = Convert.ToString(json["number"]), Username = Convert.ToString(json["username"]),
                Password = Convert.ToString(json["password"]), Server = Convert.ToString(json["server"]),
                Port = Convert.ToInt32(json["port"]), Transport = Convert.ToString(json["transport"]),
                DirectoryUrl = json.ContainsKey("directory_url") ? Convert.ToString(json["directory_url"]) : null,
                DirectoryToken = json.ContainsKey("directory_token") ? Convert.ToString(json["directory_token"]) : null
            };
            var directory = new Uri(panel.AbsoluteUri + "?softphone=directory").AbsoluteUri;
            if (profile.DirectoryUrl != directory) { profile.DirectoryUrl = null; profile.DirectoryToken = null; }
            profile.Validate();
            return profile;
        }
    }
}

internal sealed class DirectoryEntry
{
    public string name { get; set; }
    public string number { get; set; }
    public string type { get; set; }
}
