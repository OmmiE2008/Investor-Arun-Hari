using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Sureshot.Application.Engagement;

namespace Sureshot.Infrastructure.Messaging;

/// <summary>
/// Provider settings for outgoing channels. Every value comes from configuration or secrets (never the repository).
/// A channel with missing settings reports itself as not configured, and its deliveries are recorded as such.
/// </summary>
public class ChannelOptions
{
    public const string Section = "Channels";
    /// <summary>Firebase project id and the service-account JSON (as a string) for FCM HTTP v1.</summary>
    public string? FcmProjectId { get; set; }
    public string? FcmServiceAccountJson { get; set; }
    /// <summary>WhatsApp Business Platform (Cloud API): phone number id and a permanent access token.</summary>
    public string? WhatsAppPhoneNumberId { get; set; }
    public string? WhatsAppAccessToken { get; set; }
    public string WhatsAppApiVersion { get; set; } = "v21.0";
    public string WhatsAppDefaultLanguage { get; set; } = "en";
    /// <summary>SMTP relay (for example Amazon SES SMTP).</summary>
    public string? SmtpHost { get; set; }
    public int SmtpPort { get; set; } = 587;
    public string? SmtpUser { get; set; }
    public string? SmtpPassword { get; set; }
    public string? EmailFrom { get; set; }
    /// <summary>Base URL used to turn in-app links into full links in email and WhatsApp.</summary>
    public string? PublicBaseUrl { get; set; }
}

/// <summary>Firebase Cloud Messaging HTTP v1, signed with the service account (OAuth 2 JWT bearer flow).</summary>
public sealed class FcmSender(IHttpClientFactory http, IOptions<ChannelOptions> options) : IChannelSender
{
    private readonly ChannelOptions o = options.Value;
    private string? token;
    private DateTimeOffset tokenExpiry;
    private readonly SemaphoreSlim gate = new(1, 1);

    public string Channel => "push";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(o.FcmProjectId) && !string.IsNullOrWhiteSpace(o.FcmServiceAccountJson);

    public async Task<ChannelResult> SendAsync(ChannelMessage m, CancellationToken ct)
    {
        try
        {
            var client = http.CreateClient("channels");
            var access = await AccessTokenAsync(client, ct);
            using var req = new HttpRequestMessage(HttpMethod.Post, $"https://fcm.googleapis.com/v1/projects/{o.FcmProjectId}/messages:send");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            req.Content = JsonContent.Create(new
            {
                message = new
                {
                    token = m.Address,
                    notification = new { title = m.Title, body = m.Body },
                    data = new Dictionary<string, string> { ["link"] = m.Link ?? "/home" },
                    android = new { priority = "HIGH" },
                },
            });
            using var res = await client.SendAsync(req, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            if (res.IsSuccessStatusCode)
                return new ChannelResult(true, JsonDocument.Parse(text).RootElement.TryGetProperty("name", out var n) ? n.GetString() : null, null);
            var invalid = res.StatusCode == HttpStatusCode.NotFound || text.Contains("UNREGISTERED") || text.Contains("INVALID_ARGUMENT");
            return new ChannelResult(false, null, $"FCM {(int)res.StatusCode}: {Trim(text)}", invalid);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new ChannelResult(false, null, ex.Message);
        }
    }

    private async Task<string> AccessTokenAsync(HttpClient client, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (token is not null && tokenExpiry > DateTimeOffset.UtcNow.AddMinutes(2)) return token;
            using var sa = JsonDocument.Parse(o.FcmServiceAccountJson!);
            var email = sa.RootElement.GetProperty("client_email").GetString()!;
            var key = sa.RootElement.GetProperty("private_key").GetString()!;
            var tokenUri = sa.RootElement.TryGetProperty("token_uri", out var tu) ? tu.GetString()! : "https://oauth2.googleapis.com/token";
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var header = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
            var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new
            {
                iss = email, scope = "https://www.googleapis.com/auth/firebase.messaging", aud = tokenUri, iat = now, exp = now + 3600,
            }));
            using var rsa = RSA.Create();
            rsa.ImportFromPem(key);
            var sig = B64(rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{claims}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            using var res = await client.PostAsync(tokenUri, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = $"{header}.{claims}.{sig}",
            }), ct);
            res.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            token = doc.RootElement.GetProperty("access_token").GetString();
            tokenExpiry = DateTimeOffset.UtcNow.AddSeconds(doc.RootElement.GetProperty("expires_in").GetInt32());
            return token!;
        }
        finally { gate.Release(); }
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    internal static string Trim(string s) => s.Length > 300 ? s[..300] : s;
}

/// <summary>
/// Official WhatsApp Business Platform (Cloud API). Business-initiated messages must use an approved template,
/// so a message without one is refused rather than sent as free text.
/// </summary>
public sealed class WhatsAppSender(IHttpClientFactory http, IOptions<ChannelOptions> options) : IChannelSender
{
    private readonly ChannelOptions o = options.Value;
    public string Channel => "whatsapp";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(o.WhatsAppPhoneNumberId) && !string.IsNullOrWhiteSpace(o.WhatsAppAccessToken);

    public async Task<ChannelResult> SendAsync(ChannelMessage m, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(m.WhatsAppTemplate))
            return new ChannelResult(false, null, "No approved WhatsApp template is set for this message.");
        var body = m.Body.StartsWith('[') && m.Body.Contains(']') ? m.Body[(m.Body.IndexOf(']') + 1)..].Trim() : m.Body;
        try
        {
            var client = http.CreateClient("channels");
            using var req = new HttpRequestMessage(HttpMethod.Post, $"https://graph.facebook.com/{o.WhatsAppApiVersion}/{o.WhatsAppPhoneNumberId}/messages");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", o.WhatsAppAccessToken);
            req.Content = JsonContent.Create(new
            {
                messaging_product = "whatsapp",
                to = m.Address.TrimStart('+'),
                type = "template",
                template = new
                {
                    name = m.WhatsAppTemplate,
                    language = new { code = m.Locale ?? o.WhatsAppDefaultLanguage },
                    components = new object[] { new { type = "body", parameters = new object[] { new { type = "text", text = body } } } },
                },
            });
            using var res = await client.SendAsync(req, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            if (!res.IsSuccessStatusCode) return new ChannelResult(false, null, $"WhatsApp {(int)res.StatusCode}: {FcmSender.Trim(text)}");
            using var doc = JsonDocument.Parse(text);
            var id = doc.RootElement.TryGetProperty("messages", out var msgs) && msgs.GetArrayLength() > 0 ? msgs[0].GetProperty("id").GetString() : null;
            return new ChannelResult(true, id, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return new ChannelResult(false, null, ex.Message);
        }
    }
}

/// <summary>Email through an SMTP relay (Amazon SES SMTP or any provider).</summary>
public sealed class SmtpEmailSender(IOptions<ChannelOptions> options) : IChannelSender
{
    private readonly ChannelOptions o = options.Value;
    public string Channel => "email";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(o.SmtpHost) && !string.IsNullOrWhiteSpace(o.EmailFrom);

    public async Task<ChannelResult> SendAsync(ChannelMessage m, CancellationToken ct)
    {
        try
        {
            using var client = new SmtpClient(o.SmtpHost, o.SmtpPort) { EnableSsl = true };
            if (!string.IsNullOrWhiteSpace(o.SmtpUser)) client.Credentials = new NetworkCredential(o.SmtpUser, o.SmtpPassword);
            var link = m.Link is null ? "" : $"\n\n{(o.PublicBaseUrl ?? "").TrimEnd('/')}{m.Link}";
            using var mail = new MailMessage(o.EmailFrom!, m.Address, m.Title, m.Body + link);
            var id = $"<{Guid.NewGuid():N}@sureshot>";
            mail.Headers.Add("Message-ID", id);
            await client.SendMailAsync(mail, ct);
            return new ChannelResult(true, id, null);
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or FormatException)
        {
            return new ChannelResult(false, null, ex.Message, ex is FormatException);
        }
    }
}
