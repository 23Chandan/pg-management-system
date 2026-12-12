using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public static partial class OnboardingSecurityHelper
{
    public const string DefaultHouseRulesText =
        "1. Monthly rent is due on or before the 5th of every month.\n" +
        "2. Guests must provide valid government ID and follow quiet hours (10:30 PM – 6:00 AM).\n" +
        "3. Smoking, illegal substances, and unauthorized overnight visitors are strictly prohibited.\n" +
        "4. Advance notice is required prior to checkout as per PG policy; damages to property are deductible from the security deposit.";

    public static bool TryNormalizeIndianMobile(string? raw, out string normalizedPhone)
    {
        normalizedPhone = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (digits.Length == 11 && digits.StartsWith("0", StringComparison.Ordinal))
        {
            digits = digits[1..];
        }

        if (digits.Length != 10 || digits[0] is < '6' or > '9')
        {
            return false;
        }

        normalizedPhone = $"+91{digits}";
        return true;
    }

    public static string GenerateSecureToken() =>
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

    public static string HashToken(string token)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token.Trim()));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string GenerateOtpCode() =>
        RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

    public static string HashOtp(string otp, string salt)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{salt}:{otp.Trim()}"));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static bool VerifyOtpHash(string otp, string salt, string? expectedHash)
    {
        if (string.IsNullOrWhiteSpace(expectedHash) || string.IsNullOrWhiteSpace(otp))
        {
            return false;
        }

        var actual = HashOtp(otp, salt);
        var actualBytes = Encoding.UTF8.GetBytes(actual);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedHash.Trim().ToLowerInvariant());
        return actualBytes.Length == expectedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    public static bool TryValidateIdLast4(string? rawValue, out string last4, out string? error)
    {
        last4 = string.Empty;
        error = null;

        var trimmed = (rawValue ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            error = "Enter the last 4 characters of the ID document.";
            return false;
        }

        if (trimmed.Length > 4 || FullIdDigitPattern().IsMatch(trimmed))
        {
            error = "Enter only the last 4 characters of your ID; never submit a full Aadhaar or full ID number.";
            return false;
        }

        if (!Last4AlnumPattern().IsMatch(trimmed))
        {
            error = "ID last 4 characters must be exactly 4 letters or digits.";
            return false;
        }

        last4 = trimmed.ToUpperInvariant();
        return true;
    }

    public static string MaskPhone(string? rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone))
        {
            return string.Empty;
        }

        var trimmed = rawPhone.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        if (digits.Length >= 4)
        {
            return $"******{digits[^4..]}";
        }

        return trimmed.Length >= 4
            ? $"******{trimmed[^4..]}"
            : "****";
    }

    public static string ResolveSigningSecret(
        IHostEnvironment env,
        IOptions<OnboardingOptions> options,
        IConfiguration configuration)
    {
        var configuredSecret = options.Value.FileSigningSecret?.Trim();
        if (env.IsProduction())
        {
            if (string.IsNullOrWhiteSpace(configuredSecret) || configuredSecret.Length < 32)
            {
                throw new InvalidOperationException(
                    "Onboarding:FileSigningSecret must be configured and at least 32 characters long in Production.");
            }
            return configuredSecret;
        }

        var jwtFallback = configuration["Jwt:Key"]?.Trim();
        if (!string.IsNullOrWhiteSpace(configuredSecret))
        {
            return configuredSecret;
        }

        if (!string.IsNullOrWhiteSpace(jwtFallback))
        {
            return jwtFallback;
        }

        throw new InvalidOperationException(
            "Onboarding:FileSigningSecret (or Jwt:Key in non-Production) must be configured.");
    }

    [GeneratedRegex(@"^[A-Za-z0-9]{4}$")]
    private static partial Regex Last4AlnumPattern();

    [GeneratedRegex(@"\d{5,}")]
    private static partial Regex FullIdDigitPattern();
}
