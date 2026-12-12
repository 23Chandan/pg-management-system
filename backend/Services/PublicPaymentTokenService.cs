using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public interface IPublicPaymentTokenService
{
    string CreateInvoiceToken(int invoiceId, int pgOwnerId);
    bool TryParseInvoiceToken(string? token, out int invoiceId, out int pgOwnerId);
}

public class PublicPaymentTokenService : IPublicPaymentTokenService
{
    private readonly byte[] _secretBytes;

    public PublicPaymentTokenService(
        IWebHostEnvironment env,
        IOptions<OnboardingOptions> options,
        IConfiguration configuration)
    {
        var secret = OnboardingSecurityHelper.ResolveSigningSecret(env, options, configuration);
        _secretBytes = Encoding.UTF8.GetBytes(secret);
    }

    public string CreateInvoiceToken(int invoiceId, int pgOwnerId)
    {
        if (invoiceId <= 0 || pgOwnerId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(invoiceId), "InvoiceId and PgOwnerId must be positive.");
        }

        var payload = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes($"{invoiceId}:{pgOwnerId}"));
        var signature = ComputeSignature(invoiceId, pgOwnerId);
        return $"{payload}.{signature}";
    }

    public bool TryParseInvoiceToken(string? token, out int invoiceId, out int pgOwnerId)
    {
        invoiceId = 0;
        pgOwnerId = 0;

        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var trimmed = token.Trim();
        var dotIdx = trimmed.IndexOf('.');
        if (dotIdx <= 0 || dotIdx >= trimmed.Length - 1 || trimmed.IndexOf('.', dotIdx + 1) >= 0)
        {
            return false;
        }

        var payloadPart = trimmed[..dotIdx];
        var sigPart = trimmed[(dotIdx + 1)..];

        string decoded;
        try
        {
            var payloadBytes = WebEncoders.Base64UrlDecode(payloadPart);
            decoded = Encoding.UTF8.GetString(payloadBytes);
        }
        catch
        {
            return false;
        }

        var segments = decoded.Split(':');
        if (segments.Length != 2 ||
            !int.TryParse(segments[0], out invoiceId) || invoiceId <= 0 ||
            !int.TryParse(segments[1], out pgOwnerId) || pgOwnerId <= 0)
        {
            invoiceId = 0;
            pgOwnerId = 0;
            return false;
        }

        var expectedSig = ComputeSignature(invoiceId, pgOwnerId);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedSig);
        var providedBytes = Encoding.UTF8.GetBytes(sigPart);

        if (expectedBytes.Length != providedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
        {
            invoiceId = 0;
            pgOwnerId = 0;
            return false;
        }

        return true;
    }

    private string ComputeSignature(int invoiceId, int pgOwnerId)
    {
        var message = Encoding.UTF8.GetBytes($"pay-invoice:{invoiceId}:{pgOwnerId}");
        using var hmac = new HMACSHA256(_secretBytes);
        var hash = hmac.ComputeHash(message);
        return WebEncoders.Base64UrlEncode(hash);
    }
}
