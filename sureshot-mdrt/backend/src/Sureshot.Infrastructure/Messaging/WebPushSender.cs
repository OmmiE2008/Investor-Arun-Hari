using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sureshot.Application.Common;
using Sureshot.Application.Engagement;
using Sureshot.Domain.Platform;

namespace Sureshot.Infrastructure.Messaging;

/// <summary>
/// Notifications to phones and browsers through the web app itself (Web Push: RFC 8030, 8291, 8292). It needs no outside account:
/// the server makes its own signing key on first use and keeps it encrypted in the database. On iPhone the agent must first
/// add the app to the Home Screen (Apple's rule).
/// </summary>
public sealed class WebPushSender(IHttpClientFactory http, IServiceScopeFactory scopes, IOptions<ChannelOptions> options) : IChannelSender, IWebPushKeys
{
    private const string SettingKey = "push.vapid_private_key";
    private readonly SemaphoreSlim gate = new(1, 1);
    private ECDsa? key;
    private string? publicKey;

    public string Channel => "webpush";
    public bool IsConfigured => true;

    public async Task<string> PublicKeyAsync(CancellationToken ct = default)
    {
        await KeyAsync(ct);
        return publicKey!;
    }

    public async Task<ChannelResult> SendAsync(ChannelMessage m, CancellationToken ct)
    {
        try
        {
            using var sub = JsonDocument.Parse(m.Address);
            var endpoint = sub.RootElement.GetProperty("endpoint").GetString()!;
            var keys = sub.RootElement.GetProperty("keys");
            if (!WebPushEndpoint.IsAllowed(m.Address)) return new ChannelResult(false, null, "Unknown push service.", true);
            var payload = JsonSerializer.SerializeToUtf8Bytes(new { title = m.Title, body = m.Body.Length > 600 ? m.Body[..600] : m.Body, link = m.Link ?? "/home" });
            var body = Encrypt(payload, FromB64(keys.GetProperty("p256dh").GetString()!), FromB64(keys.GetProperty("auth").GetString()!));

            var signer = await KeyAsync(ct);
            var uri = new Uri(endpoint);
            using var req = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new ByteArrayContent(body) };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            req.Content.Headers.ContentEncoding.Add("aes128gcm");
            req.Headers.TryAddWithoutValidation("TTL", "86400");
            req.Headers.TryAddWithoutValidation("Urgency", "high");
            req.Headers.TryAddWithoutValidation("Authorization", $"vapid t={Jwt(signer, uri)}, k={publicKey}");
            using var res = await http.CreateClient("channels").SendAsync(req, ct);
            if (res.IsSuccessStatusCode) return new ChannelResult(true, res.Headers.Location?.ToString(), null);
            var gone = res.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone;
            return new ChannelResult(false, null, $"Web push {(int)res.StatusCode}: {FcmSender.Trim(await res.Content.ReadAsStringAsync(ct))}", gone);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or CryptographicException or InvalidOperationException or ArgumentException)
        {
            return new ChannelResult(false, null, "The browser's push details are not valid.", true);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return new ChannelResult(false, null, ex.Message);
        }
    }

    /// <summary>The server's signing key: read from the database, or created once. A second server that loses the race uses the stored one.</summary>
    private async Task<ECDsa> KeyAsync(CancellationToken ct)
    {
        if (key is not null) return key;
        await gate.WaitAsync(ct);
        try
        {
            if (key is not null) return key;
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var protector = scope.ServiceProvider.GetRequiredService<ISecretProtector>();
            var stored = await db.SystemSettings.AsNoTracking().Where(s => s.Key == SettingKey).Select(s => s.Value).FirstOrDefaultAsync(ct);
            if (stored is null)
            {
                using var fresh = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                db.SystemSettings.Add(new SystemSetting { Key = SettingKey, Value = protector.Protect(Convert.ToBase64String(fresh.ExportPkcs8PrivateKey())), UpdatedAt = DateTimeOffset.UtcNow });
                try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { /* another server saved its key first */ }
                stored = await db.SystemSettings.AsNoTracking().Where(s => s.Key == SettingKey).Select(s => s.Value).FirstAsync(ct);
            }
            var k = ECDsa.Create();
            k.ImportPkcs8PrivateKey(Convert.FromBase64String(protector.Unprotect(stored)), out _);
            publicKey = B64(Point(k.ExportParameters(false)));
            return key = k;
        }
        finally { gate.Release(); }
    }

    /// <summary>Push services want a contact for the sender: the site address when it is known, otherwise a placeholder.</summary>
    private string Contact => options.Value.PublicBaseUrl is { } u && u.StartsWith("https://", StringComparison.Ordinal) ? u : "mailto:push@example.com";

    private string Jwt(ECDsa key, Uri endpoint)
    {
        var head = B64(JsonSerializer.SerializeToUtf8Bytes(new { typ = "JWT", alg = "ES256" }));
        var claims = B64(JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = endpoint.GetLeftPart(UriPartial.Authority), exp = DateTimeOffset.UtcNow.AddHours(12).ToUnixTimeSeconds(), sub = Contact,
        }));
        return $"{head}.{claims}.{B64(key.SignData(Encoding.ASCII.GetBytes($"{head}.{claims}"), HashAlgorithmName.SHA256))}";
    }

    /// <summary>RFC 8291 message encryption (aes128gcm, one record). The optional arguments exist so the standard's own example can be tested.</summary>
    public static byte[] Encrypt(byte[] plain, byte[] clientPublic, byte[] auth, ECDiffieHellman? serverKey = null, byte[]? salt = null)
    {
        if (clientPublic.Length != 65 || clientPublic[0] != 4) throw new FormatException("p256dh");
        using var created = serverKey is null ? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256) : null;
        var server = serverKey ?? created!;
        using var client = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = clientPublic[1..33], Y = clientPublic[33..] } });
        var serverPublic = Point(server.ExportParameters(false));
        salt ??= RandomNumberGenerator.GetBytes(16);
        var shared = server.DeriveRawSecretAgreement(client.PublicKey);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, auth, [.. "WebPush: info\0"u8, .. clientPublic, .. serverPublic]);
        var cek = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());
        byte[] padded = [.. plain, 2];
        var cipher = new byte[padded.Length];
        var tag = new byte[16];
        using (var gcm = new AesGcm(cek, 16)) gcm.Encrypt(nonce, padded, cipher, tag);
        var size = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(size, 4096);
        return [.. salt, .. size, 65, .. serverPublic, .. cipher, .. tag];
    }

    private static byte[] Point(ECParameters p) => [4, .. p.Q.X!, .. p.Q.Y!];
    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static byte[] FromB64(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/').TrimEnd('=');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}
