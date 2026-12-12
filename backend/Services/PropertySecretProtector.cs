using Microsoft.AspNetCore.DataProtection;

namespace PgManagement.Api.Services;

public interface IPropertySecretProtector
{
    string? Protect(string? plaintext);
    string? Unprotect(string? storedValue);
}

public sealed class PropertySecretProtector : IPropertySecretProtector
{
    private const string CipherPrefix = "dp:v1:";
    private readonly IDataProtector _protector;

    public PropertySecretProtector(IDataProtectionProvider dataProtectionProvider)
    {
        _protector = dataProtectionProvider.CreateProtector("PgManagement.Api.PgProperty.GatewaySecrets.v1");
    }

    public string? Protect(string? plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext))
        {
            return null;
        }

        var trimmed = plaintext.Trim();
        if (trimmed.StartsWith(CipherPrefix, StringComparison.Ordinal))
        {
            return trimmed;
        }

        return CipherPrefix + _protector.Protect(trimmed);
    }

    public string? Unprotect(string? storedValue)
    {
        if (string.IsNullOrWhiteSpace(storedValue))
        {
            return null;
        }

        var trimmed = storedValue.Trim();
        if (!trimmed.StartsWith(CipherPrefix, StringComparison.Ordinal))
        {
            return trimmed;
        }

        var payload = trimmed[CipherPrefix.Length..];
        return _protector.Unprotect(payload);
    }
}
