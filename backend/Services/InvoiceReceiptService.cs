using System.Globalization;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Services;

public record ReceiptLinksResult(
    string ReceiptPdfUrl,
    string PublicToken,
    string WhatsappReceiptUrl,
    string FileName,
    NotificationDeliveryResult? Delivery = null);

public interface IInvoiceReceiptService
{
    string ResolveFrontendBaseUrl(string? candidate = null);
    string BuildReceiptPdfUrl(RentInvoice invoice, string? frontendBaseUrl = null);
    string BuildWhatsappReceiptUrl(RentInvoice invoice, string receiptPdfUrl);
    Task<ReceiptLinksResult> TrySendPaymentReceiptAsync(
        RentInvoice invoice,
        string? frontendBaseUrl = null,
        CancellationToken cancellationToken = default);
}

public class InvoiceReceiptService : IInvoiceReceiptService
{
    private readonly AppDbContext _db;
    private readonly IInvoicePdfService _pdfService;
    private readonly IPublicPaymentTokenService _tokenService;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IOptionsMonitor<WhatsAppOptions> _whatsAppOptions;
    private readonly IConfiguration _configuration;
    private readonly ILogger<InvoiceReceiptService> _logger;

    public InvoiceReceiptService(
        AppDbContext db,
        IInvoicePdfService pdfService,
        IPublicPaymentTokenService tokenService,
        IWhatsAppNotificationService whatsAppNotificationService,
        IOptionsMonitor<WhatsAppOptions> whatsAppOptions,
        IConfiguration configuration,
        ILogger<InvoiceReceiptService> logger)
    {
        _db = db;
        _pdfService = pdfService;
        _tokenService = tokenService;
        _whatsAppNotificationService = whatsAppNotificationService;
        _whatsAppOptions = whatsAppOptions;
        _configuration = configuration;
        _logger = logger;
    }

    public string ResolveFrontendBaseUrl(string? candidate = null)
    {
        if (!string.IsNullOrWhiteSpace(candidate))
        {
            return candidate.Trim().TrimEnd('/');
        }

        var configured = (_configuration["App:FrontendUrl"] ?? _configuration["FRONTEND_URL"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        return !string.IsNullOrWhiteSpace(configured)
            ? configured.TrimEnd('/')
            : "http://localhost:3000";
    }

    public string BuildReceiptPdfUrl(RentInvoice invoice, string? frontendBaseUrl = null)
    {
        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        var token = _tokenService.CreateInvoiceToken(invoice.Id, invoice.PgOwnerId);
        return $"{baseUrl}/invoices/{invoice.Id}/pdf?token={Uri.EscapeDataString(token)}";
    }

    public string BuildWhatsappReceiptUrl(RentInvoice invoice, string receiptPdfUrl)
    {
        var guest = invoice.Stay?.GuestUser;
        var guestName = string.IsNullOrWhiteSpace(guest?.FullName) ? "Guest" : guest.FullName.Trim();
        var propertyName = string.IsNullOrWhiteSpace(invoice.Property?.Name) ? "Paying Guest" : invoice.Property.Name.Trim();
        var rawRoom = invoice.Stay?.Bed?.Unit?.Name?.Trim() ?? "-";
        var roomLabel = rawRoom.StartsWith("Room ", StringComparison.OrdinalIgnoreCase) || rawRoom.StartsWith("Hall ", StringComparison.OrdinalIgnoreCase)
            ? rawRoom
            : $"Room {rawRoom}";
        var bedLabel = invoice.Stay?.Bed?.BedLabel ?? "Unassigned";
        var amount = invoice.TotalAmount.ToString("N2", CultureInfo.InvariantCulture);

        var message =
            $"Hello {guestName},\n\n" +
            $"Thank you! Your payment of INR {amount} for {propertyName} ({roomLabel} - Bed {bedLabel}) is confirmed (Invoice INV-{invoice.Id:000}).\n\n" +
            $"Download your Payment Receipt PDF here:\n{receiptPdfUrl}";

        return WhatsAppLinkHelper.BuildWhatsAppLink(guest?.Phone ?? string.Empty, message);
    }

    public async Task<ReceiptLinksResult> TrySendPaymentReceiptAsync(
        RentInvoice invoice,
        string? frontendBaseUrl = null,
        CancellationToken cancellationToken = default)
    {
        var token = _tokenService.CreateInvoiceToken(invoice.Id, invoice.PgOwnerId);
        var baseUrl = ResolveFrontendBaseUrl(frontendBaseUrl);
        var receiptPdfUrl = $"{baseUrl}/invoices/{invoice.Id}/pdf?token={Uri.EscapeDataString(token)}";
        var whatsappReceiptUrl = BuildWhatsappReceiptUrl(invoice, receiptPdfUrl);
        var fileName = _pdfService.BuildSafeFileName(invoice);

        NotificationDeliveryResult? delivery = null;
        var guest = invoice.Stay?.GuestUser;
        var waOpts = _whatsAppOptions.CurrentValue;

        var stayCheckedOut = invoice.Stay is not null && (!invoice.Stay.IsActive || invoice.Stay.StayStatus == GuestStayStatus.CheckedOut || invoice.Stay.CheckOutDate.HasValue);

        if (guest is not null && !string.IsNullOrWhiteSpace(guest.Phone) && !waOpts.IsWaLinkProvider && !stayCheckedOut)
        {
            try
            {
                var pdfBytes = _pdfService.GenerateReceiptPdf(invoice, receiptPdfUrl);
                var propertyName = string.IsNullOrWhiteSpace(invoice.Property?.Name) ? "Paying Guest" : invoice.Property.Name.Trim();
                var guestName = string.IsNullOrWhiteSpace(guest.FullName) ? "Guest" : guest.FullName.Trim();
                var floorLabel = invoice.Stay?.Bed?.Unit?.Floor?.Label ?? $"Floor {invoice.Stay?.Bed?.Unit?.Floor?.Level ?? 0}";
                var roomBedLabel = $"{floorLabel} · {invoice.Stay?.Bed?.Unit?.Name ?? "-"} · Bed {invoice.Stay?.Bed?.BedLabel ?? "Unassigned"}";

                var nextDueDate = invoice.Stay?.NextDueDate ?? invoice.DueDate;

                var templateName = string.IsNullOrWhiteSpace(waOpts.Templates?.PaymentReceiptPdf)
                    ? "pg_payment_receipt_pdf"
                    : waOpts.Templates.PaymentReceiptPdf.Trim();
                var formattedPhone = WhatsAppLinkHelper.FormatE164(guest.Phone);

                delivery = await _whatsAppNotificationService.SendPaymentReceiptPdfTemplateAsync(
                    guest.Phone,
                    guestName,
                    propertyName,
                    roomBedLabel,
                    $"INV-{invoice.Id:000}",
                    invoice.TotalAmount,
                    DateTime.UtcNow,
                    receiptPdfUrl,
                    nextDueDate,
                    cancellationToken);

                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = invoice.PgOwnerId,
                    PropertyId = invoice.PropertyId,
                    GuestId = guest.Id,
                    GuestName = guestName,
                    RecipientPhone = WhatsAppLinkHelper.FormatE164(delivery.NormalizedPhone ?? formattedPhone),
                    TemplateName = templateName,
                    ExternalMessageId = delivery.ExternalId,
                    ErrorMessage = delivery.Success ? null : delivery.ErrorMessage,
                    Type = CommunicationType.PaymentReceipt,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = delivery.Success
                        ? $"Payment receipt template ({templateName}) sent for {fileName}."
                        : $"Payment receipt template ({templateName}) failed ({delivery.ErrorMessage}).",
                    Status = delivery.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });

                // Always upload the PDF binary directly via Meta /media and send as a WhatsApp document
                var caption = $"Payment Receipt INV-{invoice.Id:000} · {propertyName} · INR {invoice.TotalAmount:N2} (PAID)";
                var docDelivery = await _whatsAppNotificationService.SendDocumentMessageAsync(
                    guest.Phone,
                    pdfBytes,
                    fileName,
                    caption,
                    cancellationToken);

                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = invoice.PgOwnerId,
                    PropertyId = invoice.PropertyId,
                    GuestId = guest.Id,
                    GuestName = guestName,
                    RecipientPhone = WhatsAppLinkHelper.FormatE164(docDelivery.NormalizedPhone ?? formattedPhone),
                    TemplateName = null,
                    ExternalMessageId = docDelivery.ExternalId,
                    ErrorMessage = docDelivery.Success ? null : docDelivery.ErrorMessage,
                    Type = CommunicationType.PaymentReceipt,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = docDelivery.Success
                        ? $"Payment receipt PDF ({fileName}) uploaded to Meta Media API and sent via WhatsApp."
                        : $"Payment receipt PDF document send failed ({docDelivery.ErrorMessage}). Share link: {receiptPdfUrl}",
                    Status = docDelivery.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });

                if (docDelivery.Success)
                {
                    delivery = docDelivery;
                }

                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Non-blocking failure sending WhatsApp PDF receipt for Invoice #{InvoiceId}.", invoice.Id);
                delivery = new NotificationDeliveryResult(
                    Success: false,
                    Simulated: false,
                    ExternalId: null,
                    ErrorMessage: ex.Message,
                    NormalizedPhone: guest.Phone,
                    Provider: "MetaCloudApi");
            }
        }

        return new ReceiptLinksResult(receiptPdfUrl, token, whatsappReceiptUrl, fileName, delivery);
    }
}
