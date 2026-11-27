using Amazon;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Sureshot.Application.Files;

namespace Sureshot.Infrastructure.Storage;

/// <summary>Where files live. With an S3 bucket configured, files go to S3 (private, server-side encrypted); otherwise to a local folder.</summary>
public class FileStorageOptions
{
    public const string Section = "Files";
    public string LocalPath { get; set; } = "App_Data/files";
    public string? S3Bucket { get; set; }
    public string? S3Region { get; set; } = "ap-south-1";
    /// <summary>Optional S3-compatible endpoint (MinIO, Cloudflare R2, DigitalOcean Spaces).</summary>
    public string? S3ServiceUrl { get; set; }
    public string? S3AccessKey { get; set; }
    public string? S3SecretKey { get; set; }
}

/// <summary>Development and single-server storage. Files are never served directly; the API streams them for a signed token.</summary>
public sealed class LocalFileStore(IOptions<FileStorageOptions> options) : IFileStore
{
    private readonly string root = Path.GetFullPath(options.Value.LocalPath);
    public string Name => "local";

    private string PathFor(string key)
    {
        var full = Path.GetFullPath(Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.Ordinal)) throw new InvalidOperationException("Invalid storage key.");
        return full;
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var f = File.Create(path);
        await content.CopyToAsync(f, ct);
    }

    public Task<Stream?> OpenAsync(string key, CancellationToken ct)
    {
        var path = PathFor(key);
        return Task.FromResult<Stream?>(File.Exists(path) ? File.OpenRead(path) : null);
    }

    public string? PresignedUrl(string key, string fileName, string contentType, TimeSpan ttl) => null;

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        var path = PathFor(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }
}

/// <summary>Private S3 bucket; downloads use pre-signed GET links that expire in minutes.</summary>
public sealed class S3FileStore : IFileStore, IDisposable
{
    private readonly FileStorageOptions o;
    private readonly AmazonS3Client client;
    public string Name => "s3";

    public S3FileStore(IOptions<FileStorageOptions> options)
    {
        o = options.Value;
        var cfg = new AmazonS3Config();
        if (!string.IsNullOrWhiteSpace(o.S3ServiceUrl)) { cfg.ServiceURL = o.S3ServiceUrl; cfg.ForcePathStyle = true; }
        else cfg.RegionEndpoint = RegionEndpoint.GetBySystemName(o.S3Region ?? "ap-south-1");
        // Without explicit keys the SDK uses the server's role (recommended on AWS).
        client = string.IsNullOrWhiteSpace(o.S3AccessKey) ? new AmazonS3Client(cfg) : new AmazonS3Client(o.S3AccessKey, o.S3SecretKey, cfg);
    }

    public async Task PutAsync(string key, Stream content, string contentType, CancellationToken ct) =>
        await client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = o.S3Bucket, Key = key, InputStream = content, ContentType = contentType, ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256,
        }, ct);

    public async Task<Stream?> OpenAsync(string key, CancellationToken ct)
    {
        try { return (await client.GetObjectAsync(o.S3Bucket, key, ct)).ResponseStream; }
        catch (AmazonS3Exception e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound) { return null; }
    }

    public string? PresignedUrl(string key, string fileName, string contentType, TimeSpan ttl) =>
        client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = o.S3Bucket, Key = key, Verb = HttpVerb.GET, Expires = DateTime.UtcNow.Add(ttl),
            ResponseHeaderOverrides = { ContentDisposition = $"attachment; filename=\"{fileName}\"", ContentType = contentType },
        });

    public async Task DeleteAsync(string key, CancellationToken ct) => await client.DeleteObjectAsync(o.S3Bucket, key, ct);

    public void Dispose() => client.Dispose();
}

/// <summary>Time-limited download tokens, protected with the app's data-protection keys.</summary>
public sealed class UrlSigner(IDataProtectionProvider provider) : IUrlSigner
{
    private readonly ITimeLimitedDataProtector protector = provider.CreateProtector("sureshot.files.download").ToTimeLimitedDataProtector();

    public string Sign(Guid fileId, TimeSpan ttl) => protector.Protect(fileId.ToString("N"), ttl);

    public Guid? Verify(string token)
    {
        try { return Guid.TryParseExact(protector.Unprotect(token), "N", out var id) ? id : null; }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or FormatException) { return null; }
    }
}
