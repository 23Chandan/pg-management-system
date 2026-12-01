using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace PgManagement.Api.Services;

public interface IEmailService
{
    Task<NotificationDeliveryResult> SendEmailAsync(
        string recipientEmail,
        string subject,
        string body,
        CancellationToken cancellationToken = default);
}

public class SmtpEmailService : IEmailService
{
    private readonly SmtpOptions _options;
    private readonly ILogger<SmtpEmailService> _logger;

    public SmtpEmailService(IOptions<SmtpOptions> options, ILogger<SmtpEmailService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<NotificationDeliveryResult> SendEmailAsync(
        string recipientEmail,
        string subject,
        string body,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(recipientEmail))
        {
            return new NotificationDeliveryResult(false, false, null, "Recipient email is empty.");
        }

        if (!_options.Enabled || string.IsNullOrWhiteSpace(_options.Host))
        {
            if (_options.SimulateWhenDisabled)
            {
                _logger.LogInformation(
                    "[SMTP Simulated] To={Email} Subject={Subject} Body={Body}",
                    recipientEmail,
                    subject,
                    body);
                return new NotificationDeliveryResult(
                    true,
                    true,
                    $"smtp_sim_{Guid.NewGuid():N}"[..20],
                    null);
            }

            return new NotificationDeliveryResult(
                false,
                false,
                null,
                "SMTP email delivery is disabled or host is not configured.");
        }

        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(_options.FromEmail, _options.FromName),
                Subject = subject,
                Body = body,
                IsBodyHtml = false
            };
            message.To.Add(new MailAddress(recipientEmail.Trim()));

            using var client = new SmtpClient(_options.Host, _options.Port)
            {
                EnableSsl = _options.EnableSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network
            };

            if (!string.IsNullOrWhiteSpace(_options.Username))
            {
                client.Credentials = new NetworkCredential(_options.Username, _options.Password);
            }

            await client.SendMailAsync(message, cancellationToken);
            return new NotificationDeliveryResult(true, false, $"smtp_{Guid.NewGuid():N}"[..20], null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send SMTP email to {Email}.", recipientEmail);
            return new NotificationDeliveryResult(false, false, null, ex.Message);
        }
    }
}
