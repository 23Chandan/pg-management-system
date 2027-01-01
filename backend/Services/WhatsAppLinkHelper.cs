namespace PgManagement.Api.Services;

public static class WhatsAppLinkHelper
{
    public static string NormalizePhoneNumber(string? phone, string defaultCountryCode = "91")
    {
        var stripped = (phone ?? string.Empty)
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Replace("+", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal);

        var digits = new string(stripped.Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
        {
            return string.Empty;
        }

        if (digits.Length == 11 && digits.StartsWith("0", StringComparison.Ordinal))
        {
            digits = digits[1..];
        }

        var cc = new string((defaultCountryCode ?? "91").Where(char.IsDigit).ToArray());
        if (digits.Length == 10 && !string.IsNullOrWhiteSpace(cc))
        {
            return $"{cc}{digits}";
        }

        return digits;
    }

    public static string FormatE164(string? phone, string defaultCountryCode = "91")
    {
        var digits = NormalizePhoneNumber(phone, defaultCountryCode);
        return string.IsNullOrWhiteSpace(digits) ? string.Empty : $"+{digits}";
    }

    public static string BuildWhatsAppLink(string? phone, string? message, string defaultCountryCode = "91")
    {
        var cleanPhone = NormalizePhoneNumber(phone, defaultCountryCode);
        if (string.IsNullOrWhiteSpace(cleanPhone))
        {
            return string.Empty;
        }

        var encodedText = Uri.EscapeDataString(message ?? string.Empty);
        return $"https://wa.me/{cleanPhone}?text={encodedText}";
    }
}
