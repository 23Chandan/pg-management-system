using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public interface IPrivateFileStorageService
{
    Task<string> SaveIdProofAsync(int ownerId, Stream contentStream, string? fileName, string? contentType, long byteLength, CancellationToken ct = default);
    Task<string> SaveIdProofFromDataUrlAsync(int ownerId, string dataUrl, CancellationToken ct = default);
    Task<string> SavePaymentProofFromDataUrlAsync(int ownerId, string dataUrl, CancellationToken ct = default);
    string CreateSignedIdProofUrl(string fileKey, int ownerId);
    string CreateSignedPaymentProofUrl(string fileKey, int ownerId);
    bool TryResolveSignedFile(string fileKey, int ownerId, long expiresUnix, string signature, out string fullPath, out string contentType);
}

public class PrivateFileStorageService : IPrivateFileStorageService
{
    private const long MaxBytes = 5 * 1024 * 1024; // 5 MB
    private readonly string _storageRoot;
    private readonly OnboardingOptions _options;
    private readonly string _signingSecret;

    public PrivateFileStorageService(
        IWebHostEnvironment env,
        IOptions<OnboardingOptions> options,
        IConfiguration configuration)
    {
        _options = options.Value;
        var root = string.IsNullOrWhiteSpace(_options.PrivateStorageRoot)
            ? "App_Data/private-idproofs"
            : _options.PrivateStorageRoot;
        _storageRoot = Path.GetFullPath(Path.IsPathRooted(root)
            ? root
            : Path.Combine(env.ContentRootPath, root));
        Directory.CreateDirectory(_storageRoot);

        _signingSecret = OnboardingSecurityHelper.ResolveSigningSecret(env, options, configuration);
    }

    public async Task<string> SaveIdProofAsync(
        int ownerId,
        Stream contentStream,
        string? fileName,
        string? contentType,
        long byteLength,
        CancellationToken ct = default)
    {
        if (byteLength <= 0 || byteLength > MaxBytes)
        {
            throw new InvalidOperationException("ID proof file must be between 1 byte and 5 MB.");
        }

        using var ms = new MemoryStream();
        await contentStream.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        return await SaveValidatedBytesAsync(ownerId, bytes, fileName, contentType, ct);
    }

    public Task<string> SaveIdProofFromDataUrlAsync(int ownerId, string dataUrl, CancellationToken ct = default) =>
        SaveDataUrlAsync(ownerId, dataUrl, filePrefix: string.Empty, ct);

    public Task<string> SavePaymentProofFromDataUrlAsync(int ownerId, string dataUrl, CancellationToken ct = default) =>
        SaveDataUrlAsync(ownerId, dataUrl, filePrefix: "upi-", ct);

    private async Task<string> SaveDataUrlAsync(int ownerId, string dataUrl, string filePrefix, CancellationToken ct)
    {
        var commaIdx = dataUrl.IndexOf(',');
        if (!dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || commaIdx < 0)
        {
            throw new InvalidOperationException("Invalid uploaded file encoding.");
        }

        var header = dataUrl[5..commaIdx];
        var mime = header.Split(';')[0].Trim().ToLowerInvariant();
        var base64 = dataUrl[(commaIdx + 1)..].Trim();

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException("Invalid base64 file payload.");
        }

        return await SaveValidatedBytesAsync(ownerId, bytes, null, mime, ct, filePrefix);
    }

    public string CreateSignedIdProofUrl(string fileKey, int ownerId) =>
        CreateSignedFileUrl("/api/files/id-proof", fileKey, ownerId);

    public string CreateSignedPaymentProofUrl(string fileKey, int ownerId) =>
        CreateSignedFileUrl("/api/files/upi-proof", fileKey, ownerId);

    private string CreateSignedFileUrl(string endpointPath, string fileKey, int ownerId)
    {
        var expires = DateTimeOffset.UtcNow
            .AddMinutes(Math.Max(1, _options.SignedUrlExpiryMinutes))
            .ToUnixTimeSeconds();
        var sig = ComputeSignature(fileKey, ownerId, expires);
        return $"{endpointPath}?key={Uri.EscapeDataString(fileKey)}&ownerId={ownerId}&expires={expires}&sig={Uri.EscapeDataString(sig)}";
    }

    public bool TryResolveSignedFile(
        string fileKey,
        int ownerId,
        long expiresUnix,
        string signature,
        out string fullPath,
        out string contentType)
    {
        fullPath = string.Empty;
        contentType = "application/octet-stream";

        if (string.IsNullOrWhiteSpace(fileKey) || string.IsNullOrWhiteSpace(signature) || ownerId <= 0)
        {
            return false;
        }

        if (expiresUnix < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            return false;
        }

        var expected = ComputeSignature(fileKey, ownerId, expiresUnix);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var providedBytes = Encoding.UTF8.GetBytes(signature.Trim());
        if (expectedBytes.Length != providedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
        {
            return false;
        }

        var normalizedKey = fileKey.Replace('\\', '/').TrimStart('/');
        if (!normalizedKey.StartsWith($"{ownerId}/", StringComparison.Ordinal))
        {
            return false;
        }

        var candidatePath = Path.GetFullPath(Path.Combine(_storageRoot, normalizedKey));
        if (!candidatePath.StartsWith(_storageRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!File.Exists(candidatePath))
        {
            return false;
        }

        contentType = Path.GetExtension(candidatePath).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };

        fullPath = candidatePath;
        return true;
    }

    private async Task<string> SaveValidatedBytesAsync(
        int ownerId,
        byte[] bytes,
        string? fileName,
        string? contentType,
        CancellationToken ct,
        string filePrefix = "")
    {
        if (bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            throw new InvalidOperationException("File must be between 1 byte and 5 MB.");
        }

        var ext = DetectExtensionByMagicBytes(bytes);
        if (ext is null)
        {
            throw new InvalidOperationException("File must be a valid PNG, JPG, WEBP, or PDF file.");
        }

        var ownerDir = Path.Combine(_storageRoot, ownerId.ToString());
        Directory.CreateDirectory(ownerDir);

        var file = $"{filePrefix}{Guid.NewGuid():N}.{ext}";
        var fullPath = Path.Combine(ownerDir, file);
        await File.WriteAllBytesAsync(fullPath, bytes, ct);

        return $"{ownerId}/{file}";
    }

    private string ComputeSignature(string fileKey, int ownerId, long expiresUnix)
    {
        var payload = $"{fileKey}|{ownerId}|{expiresUnix}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_signingSecret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? DetectExtensionByMagicBytes(byte[] bytes)
    {
        if (bytes.Length >= 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46)
            return "pdf"; // %PDF
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return "png"; // PNG
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "jpg"; // JPEG
        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return "webp"; // RIFF....WEBP
        return null;
    }
}
