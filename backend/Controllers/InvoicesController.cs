using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;

namespace PgManagement.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class InvoicesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ITenantContext _tenantContext;
    private readonly IRentCalculationService _rentService;
    private readonly IRazorpayService _razorpayService;
    private readonly ICashfreeService _cashfreeService;
    private readonly IOnlinePaymentRecorder _paymentRecorder;
    private readonly IWhatsAppService _whatsAppService;
    private readonly IWhatsAppNotificationService _whatsAppNotificationService;
    private readonly IOptionsMonitor<WhatsAppOptions> _whatsAppOptions;
    private readonly IPrivateFileStorageService _fileStorage;
    private readonly IInvoicePdfService _invoicePdfService;
    private readonly IInvoiceReceiptService _invoiceReceiptService;
    private readonly IPublicPaymentTokenService _publicPaymentTokenService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<InvoicesController> _logger;

    public InvoicesController(
        AppDbContext db,
        ITenantContext tenantContext,
        IRentCalculationService rentService,
        IRazorpayService razorpayService,
        ICashfreeService cashfreeService,
        IOnlinePaymentRecorder paymentRecorder,
        IWhatsAppService whatsAppService,
        IWhatsAppNotificationService whatsAppNotificationService,
        IOptionsMonitor<WhatsAppOptions> whatsAppOptions,
        IPrivateFileStorageService fileStorage,
        IInvoicePdfService invoicePdfService,
        IInvoiceReceiptService invoiceReceiptService,
        IPublicPaymentTokenService publicPaymentTokenService,
        IConfiguration configuration,
        ILogger<InvoicesController> logger)
    {
        _db = db;
        _tenantContext = tenantContext;
        _rentService = rentService;
        _razorpayService = razorpayService;
        _cashfreeService = cashfreeService;
        _paymentRecorder = paymentRecorder;
        _whatsAppService = whatsAppService;
        _whatsAppNotificationService = whatsAppNotificationService;
        _whatsAppOptions = whatsAppOptions;
        _fileStorage = fileStorage;
        _invoicePdfService = invoicePdfService;
        _invoiceReceiptService = invoiceReceiptService;
        _publicPaymentTokenService = publicPaymentTokenService;
        _configuration = configuration;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/pdf")]
    public async Task<IActionResult> DownloadReceiptPdf(int id, [FromQuery] string? token = null)
    {
        var hasValidToken = !string.IsNullOrWhiteSpace(token) &&
            _publicPaymentTokenService.TryParseInvoiceToken(token, out var tokenInvoiceId, out var tokenOwnerId) &&
            tokenInvoiceId == id;

        if (!hasValidToken && User.Identity?.IsAuthenticated != true)
        {
            return Unauthorized(new { message = "Authentication or a valid receipt token is required." });
        }

        IQueryable<RentInvoice> query = hasValidToken
            ? _db.RentInvoices.IgnoreQueryFilters()
            : _db.RentInvoices;

        var invoice = await query
            .AsNoTracking()
            .Include(i => i.Property)
                .ThenInclude(p => p.PaymentSettings)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit)
                        .ThenInclude(u => u.Floor)
            .Include(i => i.PaymentTransactions)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invoice is null)
        {
            return NotFound(new { message = "Invoice not found." });
        }

        var verificationUrl = _invoiceReceiptService.BuildReceiptPdfUrl(invoice);
        var pdfBytes = _invoicePdfService.GenerateReceiptPdf(invoice, verificationUrl);
        var fileName = _invoicePdfService.BuildSafeFileName(invoice);

        Response.Headers.ContentDisposition = $"inline; filename=\"{fileName}\"";
        return File(pdfBytes, "application/pdf");
    }

    [HttpGet]
    public async Task<ActionResult<List<RentInvoiceDto>>> GetInvoices(
        [FromQuery] int? propertyId = null,
        [FromQuery] int? stayId = null,
        [FromQuery] string? billingMonth = null,
        [FromQuery] InvoiceStatus? status = null,
        [FromQuery] int limit = 250)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.RentInvoices
            .AsNoTracking()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b.Unit)
            .AsQueryable();

        if (_tenantContext.CurrentRole == UserRole.Guest)
        {
            var guestUserId = _tenantContext.CurrentUserId!.Value;
            query = query.Where(i => i.Stay.GuestUserId == guestUserId);
        }

        if (propertyId.HasValue)
        {
            query = query.Where(i => i.PropertyId == propertyId.Value);
        }

        if (stayId.HasValue)
        {
            query = query.Where(i => i.StayId == stayId.Value);
        }

        if (!string.IsNullOrWhiteSpace(billingMonth))
        {
            query = query.Where(i => i.BillingMonth == billingMonth.Trim());
        }

        if (status.HasValue)
        {
            query = query.Where(i => i.Status == status.Value);
        }

        var safeLimit = Math.Clamp(limit, 1, 500);
        var invoices = await query
            .OrderByDescending(i => i.BillingMonth)
            .ThenByDescending(i => i.Id)
            .Take(safeLimit)
            .ToListAsync();

        var invoiceIds = invoices.Select(i => i.Id).ToList();
        var txLookup = invoiceIds.Count == 0
            ? new Dictionary<int, List<PaymentTransactionDto>>()
            : (await _db.PaymentTransactions
                .AsNoTracking()
                .Where(pt => invoiceIds.Contains(pt.InvoiceId))
                .OrderByDescending(pt => pt.PaidAt)
                .Select(DomainMappers.PaymentTransactionProjection)
                .ToListAsync())
                .GroupBy(pt => pt.InvoiceId)
                .ToDictionary(g => g.Key, g => g.ToList());

        return Ok(invoices.Select(i => DomainMappers.ToRentInvoiceDto(
            i,
            txLookup.TryGetValue(i.Id, out var txs) ? txs : new List<PaymentTransactionDto>())).ToList());
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RentInvoiceDto>> GetInvoice(int id)
    {
        var invoice = await _db.RentInvoices
            .AsNoTracking()
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b.Unit)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest &&
            invoice.Stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        var txs = await _db.PaymentTransactions
            .AsNoTracking()
            .Where(pt => pt.InvoiceId == id)
            .OrderByDescending(pt => pt.PaidAt)
            .Select(DomainMappers.PaymentTransactionProjection)
            .ToListAsync();

        return Ok(DomainMappers.ToRentInvoiceDto(invoice, txs));
    }

    [HttpPost("calculate-pro-rata")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<RentCalculationBreakdownDto>> PreviewProRata([FromBody] ProRataPreviewRequest request)
    {
        var today = _rentService.GetBillingToday();
        var year = today.Year;
        var month = today.Month;

        if (!string.IsNullOrWhiteSpace(request.BillingMonth) &&
            !_rentService.TryParseBillingMonth(request.BillingMonth, out year, out month))
        {
            return BadRequest(new { message = "BillingMonth must be in YYYY-MM format." });
        }

        decimal agreedRent;
        DateOnly checkInDate;
        DateOnly? checkOutDate;

        if (request.StayId.HasValue)
        {
            var stay = await _db.GuestStays
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.StayId.Value);

            if (stay is null)
            {
                return NotFound(new { message = "Guest stay not found in your scope." });
            }

            agreedRent = request.AgreedMonthlyRent ?? stay.AgreedMonthlyRent;
            checkInDate = request.CheckInDate ?? stay.CheckInDate;
            checkOutDate = request.CheckOutDate ?? stay.CheckOutDate;
        }
        else
        {
            if (!request.AgreedMonthlyRent.HasValue || !request.CheckInDate.HasValue)
            {
                return BadRequest(new { message = "Provide StayId or both AgreedMonthlyRent and CheckInDate." });
            }

            agreedRent = request.AgreedMonthlyRent.Value;
            checkInDate = request.CheckInDate.Value;
            checkOutDate = request.CheckOutDate;
        }

        var breakdown = _rentService.CalculateProRataRent(agreedRent, checkInDate, checkOutDate, year, month);
        return Ok(breakdown);
    }

    [HttpPost("generate-monthly")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<MonthlyBillingBatchResultDto>> GenerateMonthlyInvoices(
        [FromBody] GenerateMonthlyInvoicesRequest? request = null)
    {
        if (_tenantContext.IsSuperAdmin &&
            request?.OwnerId is not null &&
            _tenantContext.EffectiveOwnerId.HasValue &&
            request.OwnerId.Value != _tenantContext.EffectiveOwnerId.Value)
        {
            return BadRequest(new { message = "Body ownerId does not match target ownerId header/query parameter." });
        }

        if (request?.PropertyId is not null &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(request.PropertyId.Value))
        {
            return Forbid();
        }

        var today = _rentService.GetBillingToday();
        var year = today.Year;
        var month = today.Month;

        if (!string.IsNullOrWhiteSpace(request?.BillingMonth) &&
            !_rentService.TryParseBillingMonth(request.BillingMonth, out year, out month))
        {
            return BadRequest(new { message = "BillingMonth must be in YYYY-MM format." });
        }

        var targetOwnerId = _tenantContext.IsSuperAdmin
            ? (request?.OwnerId ?? _tenantContext.EffectiveOwnerId)
            : _tenantContext.EffectiveOwnerId;

        var result = await _rentService.GenerateMonthlyInvoicesAsync(
            year,
            month,
            targetOwnerId,
            request?.PropertyId,
            bypassTenantFilters: false);

        return Ok(result);
    }

    [HttpPost("generate-for-stay")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<RentInvoiceDto>> GenerateForStay([FromBody] GenerateStayInvoiceRequest request)
    {
        var today = _rentService.GetBillingToday();
        var year = today.Year;
        var month = today.Month;

        if (!string.IsNullOrWhiteSpace(request.BillingMonth) &&
            !_rentService.TryParseBillingMonth(request.BillingMonth, out year, out month))
        {
            return BadRequest(new { message = "BillingMonth must be in YYYY-MM format." });
        }

        try
        {
            var created = await _rentService.GenerateInvoiceForStayAsync(
                request.StayId,
                year,
                month,
                request.ElectricityCharges,
                request.OtherCharges,
                request.Discount);

            return CreatedAtAction(nameof(GetInvoice), new { id = created.Id }, created);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("apply-late-fees")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<LateFeeRunResultDto>> ApplyLateFees([FromBody] ApplyLateFeesRequest? request = null)
    {
        if (request?.PropertyId is not null &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(request.PropertyId.Value))
        {
            return Forbid();
        }

        var targetOwnerId = _tenantContext.IsSuperAdmin
            ? (request?.OwnerId ?? _tenantContext.EffectiveOwnerId)
            : _tenantContext.EffectiveOwnerId;

        var result = await _rentService.ApplyLateFeesAsync(
            request?.AsOfDate,
            targetOwnerId,
            request?.PropertyId,
            bypassTenantFilters: false);

        return Ok(result);
    }

    [HttpPatch("{id:int}/charges")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<RentInvoiceDto>> UpdateCharges(
        int id,
        [FromBody] UpdateInvoiceChargesRequest request)
    {
        var invoice = await _db.RentInvoices
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b.Unit)
            .Include(i => i.PaymentTransactions)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        if (invoice.Status == InvoiceStatus.Paid)
        {
            return BadRequest(new { message = "Cannot modify charges on a fully paid invoice." });
        }

        invoice.ElectricityCharges = Math.Round(request.ElectricityCharges, 2);
        invoice.OtherCharges = Math.Round(request.OtherCharges, 2);
        invoice.LateFee = Math.Round(request.LateFee, 2);
        invoice.Discount = Math.Round(request.Discount, 2);
        invoice.TotalAmount = _rentService.CalculateInvoiceTotal(
            invoice.BaseRent,
            invoice.ElectricityCharges,
            invoice.OtherCharges,
            invoice.LateFee,
            invoice.Discount);
        invoice.Status = _rentService.ComputeInvoiceStatus(
            invoice.TotalAmount,
            invoice.AmountPaid,
            invoice.DueDate,
            _rentService.GetBillingToday());

        await _db.SaveChangesAsync();

        return Ok(DomainMappers.ToRentInvoiceDto(invoice));
    }

    [HttpPost("{id:int}/payments/manual")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<RentInvoiceDto>> RecordManualPayment(
        int id,
        [FromBody] RecordManualPaymentRequest request)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var invoice = await _db.RentInvoices
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b.Unit)
            .Include(i => i.PaymentTransactions)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        if (invoice.Status == InvoiceStatus.Paid || invoice.AmountPaid >= invoice.TotalAmount)
        {
            return BadRequest(new { message = "Invoice is already fully paid." });
        }

        var remainingBalance = invoice.TotalAmount - invoice.AmountPaid;
        if (request.Amount > remainingBalance)
        {
            return BadRequest(new { message = $"Payment amount ({request.Amount}) exceeds remaining balance ({remainingBalance})." });
        }

        var isCash = request.PaymentMode == PaymentMode.Cash;
        var payment = new PaymentTransaction
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            InvoiceId = invoice.Id,
            GatewayOrderId = null,
            GatewayPaymentId = request.ReferenceNumber?.Trim(),
            Amount = Math.Round(request.Amount, 2),
            PaymentMode = request.PaymentMode,
            PaymentMethod = isCash ? "Cash" : request.PaymentMode.ToString(),
            VerificationStatus = isCash ? "AwaitingCashApproval" : "Paid",
            ApprovalStatus = isCash ? PaymentApprovalStatus.PendingApproval : PaymentApprovalStatus.Approved,
            PaidAt = request.PaidAt ?? DateTime.UtcNow
        };

        _db.PaymentTransactions.Add(payment);

        if (!isCash)
        {
            invoice.AmountPaid = Math.Round(invoice.AmountPaid + payment.Amount, 2);
            invoice.Status = _rentService.ComputeInvoiceStatus(
                invoice.TotalAmount,
                invoice.AmountPaid,
                invoice.DueDate,
                _rentService.GetBillingToday());
        }

        _db.CommunicationLogs.Add(new CommunicationLog
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            GuestId = invoice.Stay.GuestUserId,
            Type = CommunicationType.PaymentReceipt,
            Channel = CommunicationChannel.InApp,
            MessageBody = $"Payment of INR {payment.Amount:F2} via {payment.PaymentMode} received for {invoice.BillingMonth}. Invoice status: {invoice.Status}.",
            Status = CommunicationStatus.Sent,
            SentAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        if (invoice.Status == InvoiceStatus.Paid)
        {
            try
            {
                await _invoiceReceiptService.TrySendPaymentReceiptAsync(invoice);
            }
            catch (Exception pdfEx)
            {
                _logger.LogWarning(pdfEx, "Non-blocking receipt PDF dispatch failed for Invoice #{InvoiceId}.", invoice.Id);
            }
        }

        try
        {
            var guestPhone = invoice.Stay?.GuestUser?.Phone;
            if (!string.IsNullOrWhiteSpace(guestPhone))
            {
                var waMsg =
                    $"Hello {invoice.Stay!.GuestUser.FullName},\n" +
                    $"Rent Payment Confirmed for {invoice.BillingMonth}!\n" +
                    $"Reference: {payment.GatewayPaymentId ?? "Manual"}\n" +
                    $"Amount Paid: ₹{payment.Amount:F2}\n" +
                    $"Mode: {payment.PaymentMode}\n" +
                    $"Invoice Status: {invoice.Status}";

                var waRes = await _whatsAppService.SendTextMessageAsync(guestPhone, waMsg);
                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = invoice.PgOwnerId,
                    PropertyId = invoice.PropertyId,
                    GuestId = invoice.Stay.GuestUserId,
                    Type = CommunicationType.PaymentReceipt,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = waMsg,
                    Status = waRes.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync();
            }
        }
        catch
        {
            // Never fail manual payment recording if WhatsApp dispatch fails.
        }

        return Ok(DomainMappers.ToRentInvoiceDto(invoice));
    }

    [HttpPost("{id:int}/send-reminder")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<WhatsAppDispatchResponseDto>> SendRentReminder(
        int id,
        CancellationToken cancellationToken = default)
    {
        var invoice = await _db.RentInvoices
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        if (invoice.Status == InvoiceStatus.Paid || balanceDue <= 0m)
        {
            return BadRequest(new { message = "Rent invoice is already paid." });
        }

        var dto = await DispatchRentReminderForInvoiceAsync(invoice, cancellationToken);
        return Ok(dto);
    }

    [HttpPost("{id:int}/mark-reminded")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<object>> MarkInvoiceReminded(
        int id,
        CancellationToken cancellationToken = default)
    {
        var invoice = await _db.RentInvoices
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        var now = DateTime.UtcNow;
        invoice.LastReminderSentAt = now;

        var balanceDue = Math.Round(Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid), 2, MidpointRounding.AwayFromZero);
        var roomLabel = invoice.Stay?.Bed?.Unit?.Name ?? "-";
        var bedLabel = invoice.Stay?.Bed?.BedLabel ?? "Unassigned";
        var dueLabel = invoice.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        _db.CommunicationLogs.Add(new CommunicationLog
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            GuestId = invoice.Stay?.GuestUserId ?? 0,
            Type = CommunicationType.RentReminder,
            Channel = CommunicationChannel.WhatsApp,
            MessageBody = $"WhatsApp reminder opened for {invoice.Stay?.GuestUser?.FullName ?? "Guest"}: INR {balanceDue:F2} ({invoice.Property.Name}, Room {roomLabel}-{bedLabel}) due on {dueLabel}.",
            Status = CommunicationStatus.Sent,
            SentAt = now
        });

        await _db.SaveChangesAsync(cancellationToken);

        return Ok(new
        {
            invoiceId = invoice.Id,
            lastReminderSentAt = now
        });
    }

    [HttpPost("send-reminders-bulk")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<BulkRentReminderResultDto>> SendBulkRentReminders(
        [FromBody] BulkRentRemindersRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        if (request?.OverdueOnly == true && request.ApplyLateFee)
        {
            await _rentService.ApplyLateFeesAsync(
                asOfDate: null,
                ownerId: _tenantContext.EffectiveOwnerId,
                propertyId: request.PropertyId,
                bypassTenantFilters: false,
                cancellationToken: cancellationToken);
        }

        var query = _db.RentInvoices
            .Include(i => i.Property)
                .ThenInclude(p => p.PaymentSettings)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .Include(i => i.Stay)
                .ThenInclude(s => s.Bed)
                    .ThenInclude(b => b!.Unit)
            .Where(i =>
                i.Status != InvoiceStatus.Paid &&
                i.AmountPaid < i.TotalAmount &&
                i.Stay.IsActive &&
                i.Stay.StayStatus != GuestStayStatus.CheckedOut &&
                !i.Stay.CheckOutDate.HasValue);

        if (request?.PropertyId is > 0)
        {
            query = query.Where(i => i.PropertyId == request.PropertyId.Value);
        }

        if (request?.InvoiceIds is { Count: > 0 })
        {
            var ids = request.InvoiceIds.Distinct().ToList();
            query = query.Where(i => ids.Contains(i.Id));
        }

        if (request?.OverdueOnly == true)
        {
            var todayIst = DateOnly.FromDateTime(DateTime.UtcNow.AddMinutes(330));
            query = query.Where(i => i.Status == InvoiceStatus.Overdue || i.DueDate < todayIst);
        }

        var unpaidInvoices = await query
            .OrderBy(i => i.DueDate)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

        var items = new List<BulkRentReminderItemDto>(unpaidInvoices.Count);
        var sentCount = 0;
        var failedCount = 0;
        var skippedCount = 0;

        foreach (var invoice in unpaidInvoices)
        {
            var guest = invoice.Stay?.GuestUser;
            var balanceDue = Math.Round(Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid), 2, MidpointRounding.AwayFromZero);
            if (guest is null || string.IsNullOrWhiteSpace(guest.Phone) || balanceDue <= 0m)
            {
                skippedCount++;
                continue;
            }

            var res = await DispatchRentReminderForInvoiceAsync(
                invoice,
                cancellationToken,
                overdueOnly: request?.OverdueOnly == true);
            if (res.Success)
            {
                sentCount++;
            }
            else
            {
                failedCount++;
            }

            items.Add(new BulkRentReminderItemDto(
                invoice.Id,
                guest.FullName,
                res.NormalizedPhone ?? guest.Phone,
                balanceDue,
                res.Success,
                res.ErrorMessage,
                res.LastReminderSentAt,
                res.WhatsappShareUrl));
        }

        return Ok(new BulkRentReminderResultDto(
            unpaidInvoices.Count,
            sentCount,
            failedCount,
            skippedCount,
            items));
    }

    private async Task<WhatsAppDispatchResponseDto> DispatchRentReminderForInvoiceAsync(
        RentInvoice invoice,
        CancellationToken cancellationToken,
        bool overdueOnly = false)
    {
        if (invoice.Stay is null || !invoice.Stay.IsActive || invoice.Stay.StayStatus == GuestStayStatus.CheckedOut || invoice.Stay.CheckOutDate.HasValue)
        {
            return new WhatsAppDispatchResponseDto(
                Success: false,
                Simulated: false,
                NormalizedPhone: null,
                HttpStatusCode: null,
                ExternalId: null,
                UsedTemplateFallback: false,
                MetaErrorCode: null,
                ErrorMessage: "Guest has already checked out; WhatsApp reminder skipped.",
                MessageBody: null,
                WhatsappShareUrl: null,
                Provider: null,
                LastReminderSentAt: invoice.LastReminderSentAt);
        }

        var balanceDue = Math.Round(Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid), 2, MidpointRounding.AwayFromZero);
        var frontendBaseUrl = ResolveFrontendBaseUrl();
        var payLink = $"{frontendBaseUrl}/pay/{invoice.Id}";

        if ((string.IsNullOrWhiteSpace(invoice.GatewayOrderId) || string.IsNullOrWhiteSpace(invoice.CashfreePaymentSessionId)) &&
            _cashfreeService.IsConfiguredForProperty(invoice.Property))
        {
            try
            {
                var returnUrl = $"{frontendBaseUrl}/payment-status?order_id={{order_id}}&invoice_id={invoice.Id}";
                var order = await _cashfreeService.CreateOrderAsync(
                    invoice.Property,
                    invoice,
                    balanceDue,
                    returnUrl,
                    cancellationToken);

                invoice.GatewayOrderId = order.OrderId;
                invoice.CashfreePaymentSessionId = order.PaymentSessionId;
                await _db.SaveChangesAsync(cancellationToken);
            }
            catch (Exception cfEx)
            {
                _logger.LogWarning(
                    cfEx,
                    "Unable to ensure Cashfree order before WhatsApp reminder for Invoice #{InvoiceId}.",
                    invoice.Id);
            }
        }

        var guest = invoice.Stay.GuestUser;
        var waOpts = _whatsAppOptions.CurrentValue;
        var amountLabel = WhatsAppNotificationService.FormatCleanAmount(balanceDue);
        var roomLabel = invoice.Stay?.Bed?.Unit?.Name ?? "-";
        var bedLabel = invoice.Stay?.Bed?.BedLabel ?? "Unassigned";
        var dueLabel = invoice.DueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        var message =
            $"Hello {guest.FullName}, your monthly rent of INR {amountLabel} for {invoice.Property.Name} (Room {roomLabel}-{bedLabel}) is due on {dueLabel}. Please pay online here: {payLink}";

        NotificationDeliveryResult result;
        if (overdueOnly)
        {
            var baseDuesExcludingLateFee = Math.Round(Math.Max(0m, invoice.TotalAmount - invoice.LateFee), 2, MidpointRounding.AwayFromZero);
            var lateFeeAmt = Math.Round(invoice.LateFee, 2, MidpointRounding.AwayFromZero);
            result = await _whatsAppNotificationService.SendOverduePaymentReminderAsync(
                invoice.Property,
                invoice.Property.PaymentSettings,
                guest.Phone,
                guest.FullName,
                $"Room {roomLabel} - Bed {bedLabel}",
                invoice.DueDate,
                baseDuesExcludingLateFee,
                lateFeeAmt,
                balanceDue,
                payLink,
                frontendBaseUrl,
                cancellationToken);
        }
        else if (!waOpts.IsWaLinkProvider)
        {
            var buttonSlug = waOpts.PaymentReminderTemplateIncludePortalButton
                ? invoice.Id.ToString(CultureInfo.InvariantCulture)
                : null;

            result = await _whatsAppNotificationService.SendRentPaymentReminderAsync(
                guest.Phone,
                guest.FullName,
                invoice.Property.Name,
                balanceDue,
                invoice.BillingMonth,
                invoice.DueDate,
                buttonSlug,
                cancellationToken);
        }
        else
        {
            result = await _whatsAppService.SendTextMessageAsync(
                guest.Phone,
                message,
                allowTemplateFallback: false,
                cancellationToken: cancellationToken);
        }

        if (result.Success)
        {
            invoice.LastReminderSentAt = DateTime.UtcNow;

            if (!overdueOnly && !waOpts.IsWaLinkProvider && invoice.ElectricityCharges > 0m)
            {
                var acMsg = BuildAcBreakdownFollowUpMessage(invoice, balanceDue);
                var acResult = await _whatsAppService.SendTextMessageAsync(
                    guest.Phone,
                    acMsg,
                    allowTemplateFallback: false,
                    cancellationToken: cancellationToken);

                _db.CommunicationLogs.Add(new CommunicationLog
                {
                    PgOwnerId = invoice.PgOwnerId,
                    PropertyId = invoice.PropertyId,
                    GuestId = guest.Id,
                    GuestName = guest.FullName,
                    RecipientPhone = WhatsAppLinkHelper.FormatE164(acResult.NormalizedPhone ?? guest.Phone),
                    ExternalMessageId = acResult.ExternalId,
                    ErrorMessage = acResult.Success ? null : acResult.ErrorMessage,
                    Type = CommunicationType.RentReminder,
                    Channel = CommunicationChannel.WhatsApp,
                    MessageBody = acMsg,
                    Status = acResult.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
                    SentAt = DateTime.UtcNow
                });
            }
        }

        _db.CommunicationLogs.Add(new CommunicationLog
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            GuestId = guest.Id,
            GuestName = guest.FullName,
            RecipientPhone = WhatsAppLinkHelper.FormatE164(result.NormalizedPhone ?? guest.Phone),
            TemplateName = overdueOnly
                ? (waOpts.Templates?.OverduePaymentReminder ?? "pg_overdue_payment_reminder")
                : (waOpts.Templates?.RentPaymentReminder ?? waOpts.RentReminderTemplateName),
            ExternalMessageId = result.ExternalId,
            ErrorMessage = result.Success ? null : result.ErrorMessage,
            Type = CommunicationType.RentReminder,
            Channel = CommunicationChannel.WhatsApp,
            MessageBody = message,
            Status = result.Success ? CommunicationStatus.Sent : CommunicationStatus.Failed,
            SentAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);

        return new WhatsAppDispatchResponseDto(
            result.Success,
            result.Simulated,
            result.NormalizedPhone,
            result.HttpStatusCode,
            result.ExternalId,
            result.UsedTemplateFallback,
            result.MetaErrorCode,
            result.ErrorMessage,
            message,
            result.WhatsAppShareUrl ?? WhatsAppLinkHelper.BuildWhatsAppLink(guest.Phone, message),
            result.Provider,
            invoice.LastReminderSentAt);
    }

    private string ResolveFrontendBaseUrl()
    {
        var configured = (_configuration["App:FrontendUrl"] ?? _configuration["FRONTEND_URL"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        return !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim().TrimEnd('/')
            : "http://localhost:3000";
    }

    [HttpPost("{id:int}/razorpay-order")]
    public async Task<ActionResult<RazorpayOrderResponseDto>> CreateRazorpayOrder(int id)
    {
        var invoice = await _db.RentInvoices
            .Include(i => i.Property)
            .Include(i => i.Stay)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest &&
            invoice.Stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        var balanceDue = invoice.TotalAmount - invoice.AmountPaid;
        if (balanceDue <= 0m || invoice.Status == InvoiceStatus.Paid)
        {
            return BadRequest(new { message = "Invoice has no remaining balance due." });
        }

        var amountInPaise = (long)Math.Round(balanceDue * 100m, MidpointRounding.AwayFromZero);

        var order = await _razorpayService.CreateOrderAsync(invoice.Property, invoice, amountInPaise);

        invoice.GatewayOrderId = order.OrderId;
        await _db.SaveChangesAsync();

        return Ok(new RazorpayOrderResponseDto(
            invoice.Id,
            order.OrderId,
            amountInPaise,
            balanceDue,
            "INR",
            order.KeyId,
            order.Receipt,
            order.IsSimulated));
    }

    [HttpPost("{id:int}/cashfree-order")]
    public async Task<ActionResult<CashfreeOrderResponseDto>> CreateCashfreeOrder(
        int id,
        [FromBody] CreateCashfreeOrderRequest? request = null)
    {
        var invoice = await _db.RentInvoices
            .Include(i => i.Property)
            .Include(i => i.Stay)
                .ThenInclude(s => s.GuestUser)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest &&
            invoice.Stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        var balanceDue = Math.Round(invoice.TotalAmount - invoice.AmountPaid, 2, MidpointRounding.AwayFromZero);
        if (balanceDue <= 0m || invoice.Status == InvoiceStatus.Paid)
        {
            return BadRequest(new { message = "Invoice has no remaining balance due." });
        }

        var order = await _cashfreeService.CreateOrderAsync(
            invoice.Property,
            invoice,
            balanceDue,
            request?.ReturnUrl);

        invoice.GatewayOrderId = order.OrderId;
        invoice.CashfreePaymentSessionId = order.PaymentSessionId;
        await _db.SaveChangesAsync();

        return Ok(new CashfreeOrderResponseDto(
            invoice.Id,
            order.OrderId,
            order.PaymentSessionId,
            balanceDue,
            "INR",
            order.Environment,
            order.IsSimulated));
    }

    [HttpPost("cashfree/verify")]
    public async Task<ActionResult<CashfreePaymentVerificationDto>> VerifyCashfreeOrder(
        [FromBody] VerifyCashfreeOrderRequest request)
    {
        var orderId = request.OrderId.Trim();
        var invoice = await _db.RentInvoices
            .Include(i => i.Property)
            .Include(i => i.Stay)
            .FirstOrDefaultAsync(i => i.GatewayOrderId == orderId);

        if (invoice is null)
        {
            return NotFound(new { message = "Matching rent invoice not found for this Cashfree order." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest &&
            invoice.Stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        var verification = await _cashfreeService.VerifyOrderAsync(orderId, invoice.Property);
        if (!verification.IsPaid)
        {
            return Ok(new CashfreePaymentVerificationDto(
                "pending",
                invoice.Id,
                verification.OrderId,
                verification.OrderStatus,
                null,
                verification.AmountPaid,
                invoice.Status,
                AlreadyProcessed: false));
        }

        var balanceDue = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        var amountToRecord = verification.AmountPaid > 0m ? verification.AmountPaid : balanceDue;
        var paymentMode = CashfreeService.MapPaymentMode(verification.PaymentGroup);
        var paymentId = verification.PaymentId ?? $"cf_paid_{verification.OrderId}";

        var recordResult = await _paymentRecorder.RecordCapturedPaymentAsync(
            invoice,
            verification.OrderId,
            paymentId,
            amountToRecord,
            paymentMode,
            "Cashfree");

        return Ok(new CashfreePaymentVerificationDto(
            recordResult.AlreadyProcessed ? "already_processed" : "paid",
            invoice.Id,
            verification.OrderId,
            verification.OrderStatus,
            recordResult.PaymentId,
            recordResult.Amount,
            recordResult.InvoiceStatus,
            recordResult.AlreadyProcessed));
    }

    [HttpPost("{id:int}/upi-proof")]
    public async Task<ActionResult<PaymentTransactionDto>> SubmitUpiProof(
        int id,
        [FromBody] SubmitUpiProofRequest request)
    {
        var invoice = await _db.RentInvoices
            .Include(i => i.Stay)
            .FirstOrDefaultAsync(i => i.Id == id);

        if (invoice is null)
        {
            return NotFound(new { message = "Rent invoice not found in your scope." });
        }

        if (_tenantContext.CurrentRole == UserRole.Guest &&
            invoice.Stay.GuestUserId != _tenantContext.CurrentUserId)
        {
            return Forbid();
        }

        if (invoice.Status == InvoiceStatus.Paid || invoice.AmountPaid >= invoice.TotalAmount)
        {
            return BadRequest(new { message = "Invoice is already fully paid." });
        }

        var remaining = Math.Round(invoice.TotalAmount - invoice.AmountPaid, 2);
        if (request.Amount > remaining)
        {
            return BadRequest(new { message = $"Submitted amount ({request.Amount}) exceeds remaining balance ({remaining})." });
        }

        string storedProofRef;
        if (!string.IsNullOrWhiteSpace(request.ProofImageBase64))
        {
            try
            {
                var fileKey = await _fileStorage.SavePaymentProofFromDataUrlAsync(
                    invoice.PgOwnerId,
                    request.ProofImageBase64);
                storedProofRef = $"private:{fileKey}";
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }
        else if (!string.IsNullOrWhiteSpace(request.ProofFileKey))
        {
            var trimmedKey = request.ProofFileKey.Trim().Replace('\\', '/').TrimStart('/');
            if (!trimmedKey.StartsWith($"{invoice.PgOwnerId}/", StringComparison.Ordinal))
            {
                return BadRequest(new { message = "Invalid payment proof file key for this invoice." });
            }
            storedProofRef = $"private:{trimmedKey}";
        }
        else if (!string.IsNullOrWhiteSpace(request.ProofScreenshotUrl))
        {
            var trimmedUrl = request.ProofScreenshotUrl.Trim();
            if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return BadRequest(new { message = "Screenshot URL must be a valid http(s) URL." });
            }
            storedProofRef = trimmedUrl;
        }
        else
        {
            return BadRequest(new { message = "Please upload a UPI receipt screenshot or provide a valid screenshot URL." });
        }

        var payment = new PaymentTransaction
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            InvoiceId = invoice.Id,
            GatewayPaymentId = request.UtrReference.Trim(),
            Amount = Math.Round(request.Amount, 2),
            PaymentMode = PaymentMode.Upi,
            PaidAt = DateTime.UtcNow,
            ProofScreenshotUrl = storedProofRef,
            ApprovalStatus = PaymentApprovalStatus.PendingApproval
        };

        _db.PaymentTransactions.Add(payment);
        await _db.SaveChangesAsync();

        return Ok(DomainMappers.ToPaymentTransactionDto(payment));
    }

    [HttpGet("pending-approvals")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<List<PendingPaymentApprovalDto>>> GetPendingApprovals([FromQuery] int? propertyId = null)
    {
        if (propertyId.HasValue &&
            _tenantContext.RestrictToAssignedProperties &&
            !_tenantContext.AssignedPropertyIds.Contains(propertyId.Value))
        {
            return Forbid();
        }

        var query = _db.PaymentTransactions
            .AsNoTracking()
            .Where(pt => pt.ApprovalStatus == PaymentApprovalStatus.PendingApproval ||
                         pt.VerificationStatus == "ScreenshotReceived" ||
                         pt.VerificationStatus == "AwaitingCashApproval");

        if (propertyId.HasValue)
        {
            query = query.Where(pt => pt.PropertyId == propertyId.Value);
        }

        var pending = await query
            .OrderByDescending(pt => pt.PaidAt)
            .Select(pt => new
            {
                pt.Id,
                pt.PropertyId,
                PropertyName = pt.Property.Name,
                pt.InvoiceId,
                pt.Invoice.BillingMonth,
                pt.Invoice.Stay.GuestUserId,
                pt.Invoice.Stay.GuestUser.FullName,
                pt.Invoice.Stay.GuestUser.Phone,
                UnitName = pt.Invoice.Stay.Bed != null ? pt.Invoice.Stay.Bed.Unit.Name : "-",
                BedLabel = pt.Invoice.Stay.Bed != null ? pt.Invoice.Stay.Bed.BedLabel : "Unassigned",
                pt.Amount,
                pt.UtrReference,
                pt.GatewayPaymentId,
                pt.ScreenshotImageUrl,
                pt.ProofScreenshotUrl,
                pt.ApprovalStatus,
                pt.PaidAt,
                pt.VerificationStatus,
                pt.PaymentMode,
                pt.PaymentMethod,
                HasDb = pt.ScreenshotImageData != null && pt.ScreenshotImageData.Length > 0
            })
            .ToListAsync();

        var result = pending.Select(pt =>
        {
            var url = pt.HasDb
                ? $"/api/payments/{pt.Id}/screenshot?sourceType=PaymentTransaction"
                : (pt.ScreenshotImageUrl ?? pt.ProofScreenshotUrl);
            var methodLabel = pt.PaymentMode == PaymentMode.Cash || string.Equals(pt.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase)
                ? "Cash"
                : (string.IsNullOrWhiteSpace(pt.PaymentMethod) ? "DirectUpi" : pt.PaymentMethod);
            return new PendingPaymentApprovalDto(
                pt.Id,
                pt.PropertyId,
                pt.PropertyName,
                pt.InvoiceId,
                pt.BillingMonth,
                pt.GuestUserId,
                pt.FullName,
                pt.Phone,
                pt.UnitName,
                pt.BedLabel,
                pt.Amount,
                pt.UtrReference ?? pt.GatewayPaymentId,
                url,
                pt.ApprovalStatus,
                pt.PaidAt,
                "PaymentTransaction",
                pt.VerificationStatus,
                url,
                pt.HasDb,
                methodLabel);
        }).ToList();

        var opQuery = _db.OnboardingPayments
            .AsNoTracking()
            .Where(op => op.PaymentStatus == OnboardingPaymentStatus.Pending &&
                         op.VerificationStatus != "Superseded" &&
                         (op.VerificationStatus == "ScreenshotReceived" ||
                          op.VerificationStatus == "AwaitingCashApproval" ||
                          op.PaymentMode == OnboardingPaymentMode.Cash));

        if (propertyId.HasValue)
        {
            opQuery = opQuery.Where(op => op.PropertyId == propertyId.Value);
        }

        var pendingOps = await opQuery
            .OrderByDescending(op => op.ScreenshotReceivedAt ?? op.CreatedAt)
            .Select(op => new
            {
                op.Id,
                op.PropertyId,
                PropertyName = op.Property != null ? op.Property.Name : "PG Property",
                op.PaymentType,
                op.GuestUserId,
                op.GuestStayId,
                op.GuestName,
                op.GuestPhone,
                op.RoomNumber,
                op.BedLabel,
                op.Amount,
                op.UtrReference,
                op.TransactionId,
                op.ScreenshotImageUrl,
                op.ScreenshotReceivedAt,
                op.CreatedAt,
                op.VerificationStatus,
                op.PaymentMode,
                op.PaymentMethod,
                HasDb = op.ScreenshotImageData != null && op.ScreenshotImageData.Length > 0,
                StayIsActive = op.GuestStay != null && op.GuestStay.IsActive && op.GuestStay.StayStatus == GuestStayStatus.Active
            })
            .ToListAsync();

        var paidOpKeys = await _db.OnboardingPayments
            .AsNoTracking()
            .Where(op => op.PaymentStatus == OnboardingPaymentStatus.Paid && (!propertyId.HasValue || op.PropertyId == propertyId.Value))
            .Select(op => new { op.PropertyId, op.GuestPhone, op.RoomNumber, op.BedLabel, op.GuestStayId })
            .ToListAsync();

        static string Last10(string? phone)
        {
            var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
            return digits.Length > 10 ? digits[^10..] : digits;
        }

        foreach (var op in pendingOps)
        {
            var opLast10 = Last10(op.GuestPhone);
            var alreadyPaidForGuestBed = paidOpKeys.Any(paid =>
                paid.PropertyId == op.PropertyId &&
                ((op.GuestStayId.HasValue && paid.GuestStayId == op.GuestStayId) ||
                 (!string.IsNullOrEmpty(opLast10) &&
                  Last10(paid.GuestPhone) == opLast10 &&
                  string.Equals((paid.RoomNumber ?? "-").Trim(), (op.RoomNumber ?? "-").Trim(), StringComparison.OrdinalIgnoreCase) &&
                  string.Equals((paid.BedLabel ?? "Unassigned").Trim(), (op.BedLabel ?? "Unassigned").Trim(), StringComparison.OrdinalIgnoreCase))));

            if (alreadyPaidForGuestBed)
            {
                continue;
            }

            var url = op.HasDb
                ? $"/api/payments/{op.Id}/screenshot?sourceType=OnboardingPayment"
                : op.ScreenshotImageUrl;
            var methodLabel = (op.HasDb || string.Equals(op.VerificationStatus, "ScreenshotReceived", StringComparison.OrdinalIgnoreCase))
                ? "DirectUpi"
                : (op.PaymentMode == OnboardingPaymentMode.Cash || string.Equals(op.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase)
                    ? "Cash"
                    : (string.IsNullOrWhiteSpace(op.PaymentMethod) ? "DirectUpi" : op.PaymentMethod));
            result.Add(new PendingPaymentApprovalDto(
                op.Id,
                op.PropertyId,
                op.PropertyName,
                0,
                op.PaymentType == OnboardingPaymentType.AdvanceBooking ? "Advance Booking" : "Self-Onboarding",
                op.GuestUserId ?? 0,
                op.GuestName,
                op.GuestPhone,
                op.RoomNumber ?? "-",
                op.BedLabel ?? "Unassigned",
                op.Amount,
                op.UtrReference ?? op.TransactionId,
                url,
                PaymentApprovalStatus.PendingApproval,
                op.ScreenshotReceivedAt.HasValue ? op.ScreenshotReceivedAt.Value.UtcDateTime : op.CreatedAt,
                "OnboardingPayment",
                op.VerificationStatus,
                url,
                op.HasDb,
                methodLabel));
        }

        var deduplicated = result
            .OrderByDescending(r => r.HasDbScreenshot || string.Equals(r.VerificationStatus, "ScreenshotReceived", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(r => r.PaidAt)
            .ThenByDescending(r => r.Id)
            .GroupBy(r => new
            {
                r.PropertyId,
                Phone = Last10(r.GuestPhone),
                Room = (r.RoomNumber ?? "-").Trim().ToLowerInvariant(),
                Bed = (r.BedLabel ?? "Unassigned").Trim().ToLowerInvariant()
            })
            .Select(g => g.First())
            .OrderByDescending(r => r.PaidAt)
            .ToList();

        return Ok(deduplicated);
    }

    [HttpPost("payments/{paymentId:int}/approve")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<RentInvoiceDto>> ApprovePaymentProof(int paymentId)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync();

        var payment = await _db.PaymentTransactions
            .Include(pt => pt.Invoice)
                .ThenInclude(i => i.Property)
            .Include(pt => pt.Invoice)
                .ThenInclude(i => i.Stay)
                    .ThenInclude(s => s.GuestUser)
            .Include(pt => pt.Invoice)
                .ThenInclude(i => i.Stay)
                    .ThenInclude(s => s.Bed)
                        .ThenInclude(b => b!.Unit)
            .Include(pt => pt.Invoice)
                .ThenInclude(i => i.PaymentTransactions)
            .FirstOrDefaultAsync(pt => pt.Id == paymentId);

        if (payment is null)
        {
            return NotFound(new { message = "Payment transaction not found in your scope." });
        }

        if (payment.ApprovalStatus != PaymentApprovalStatus.PendingApproval)
        {
            return BadRequest(new { message = $"Payment is already {payment.ApprovalStatus}." });
        }

        var invoice = payment.Invoice;
        var remaining = Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        if (payment.Amount > remaining)
        {
            return BadRequest(new { message = $"Payment amount ({payment.Amount}) exceeds current remaining balance ({remaining})." });
        }

        var approverId = _tenantContext.CurrentUserId;
        var approverName = approverId.HasValue
            ? await _db.Users.AsNoTracking().Where(u => u.Id == approverId.Value).Select(u => u.FullName).FirstOrDefaultAsync()
            : null;

        payment.ApprovalStatus = PaymentApprovalStatus.Approved;
        payment.VerificationStatus = "Paid";
        payment.ReviewedByUserId = approverId;
        payment.ReviewedAt = DateTime.UtcNow;
        payment.VerifiedByUserId = approverId;
        payment.VerifiedAt = DateTimeOffset.UtcNow;
        payment.ApprovedByUserName = approverName;

        invoice.AmountPaid = Math.Round(invoice.AmountPaid + payment.Amount, 2);
        invoice.Status = _rentService.ComputeInvoiceStatus(
            invoice.TotalAmount,
            invoice.AmountPaid,
            invoice.DueDate,
            _rentService.GetBillingToday());

        _db.CommunicationLogs.Add(new CommunicationLog
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            GuestId = invoice.Stay.GuestUserId,
            Type = CommunicationType.PaymentReceipt,
            Channel = CommunicationChannel.InApp,
            MessageBody = $"UPI proof payment ({payment.GatewayPaymentId ?? "UPI"}) of INR {payment.Amount:F2} approved for {invoice.BillingMonth}. Invoice status: {invoice.Status}.",
            Status = CommunicationStatus.Sent,
            SentAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        if (invoice.Status == InvoiceStatus.Paid)
        {
            try
            {
                await _invoiceReceiptService.TrySendPaymentReceiptAsync(invoice);
            }
            catch (Exception pdfEx)
            {
                _logger.LogWarning(pdfEx, "Non-blocking receipt PDF dispatch failed for Invoice #{InvoiceId}.", invoice.Id);
            }
        }

        return Ok(DomainMappers.ToRentInvoiceDto(invoice));
    }

    [HttpPost("payments/{paymentId:int}/reject")]
    [Authorize(Roles = "SuperAdmin,PgOwner,PgManager")]
    public async Task<ActionResult<PaymentTransactionDto>> RejectPaymentProof(
        int paymentId,
        [FromBody] RejectUpiProofRequest? request = null)
    {
        var payment = await _db.PaymentTransactions
            .Include(pt => pt.Invoice)
                .ThenInclude(i => i.Stay)
            .FirstOrDefaultAsync(pt => pt.Id == paymentId);

        if (payment is null)
        {
            return NotFound(new { message = "Payment transaction not found in your scope." });
        }

        if (payment.ApprovalStatus != PaymentApprovalStatus.PendingApproval)
        {
            return BadRequest(new { message = $"Payment is already {payment.ApprovalStatus}." });
        }

        payment.ApprovalStatus = PaymentApprovalStatus.Rejected;
        payment.RejectionReason = string.IsNullOrWhiteSpace(request?.RejectionReason)
            ? "Rejected by property management"
            : request.RejectionReason.Trim();
        payment.ReviewedByUserId = _tenantContext.CurrentUserId;
        payment.ReviewedAt = DateTime.UtcNow;

        _db.CommunicationLogs.Add(new CommunicationLog
        {
            PgOwnerId = payment.PgOwnerId,
            PropertyId = payment.PropertyId,
            GuestId = payment.Invoice.Stay.GuestUserId,
            Type = CommunicationType.Notice,
            Channel = CommunicationChannel.InApp,
            MessageBody = $"UPI payment proof ({payment.GatewayPaymentId ?? "UPI"}) of INR {payment.Amount:F2} for {payment.Invoice.BillingMonth} was rejected. Reason: {payment.RejectionReason}",
            Status = CommunicationStatus.Sent,
            SentAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();

        return Ok(DomainMappers.ToPaymentTransactionDto(payment));
    }

    private static string BuildAcBreakdownFollowUpMessage(RentInvoice invoice, decimal balanceDue)
    {
        var lines = new List<string>
        {
            "⚡ *AC Electricity Bill Breakdown*",
            $"Property: {invoice.Property.Name}",
            $"Period: {invoice.BillingMonth}"
        };

        if (!string.IsNullOrWhiteSpace(invoice.AcBillBreakdown))
        {
            lines.Add($"Meter Reading: {invoice.AcBillBreakdown}");
        }

        lines.Add($"Monthly Rent: INR {invoice.BaseRent:N2}");
        lines.Add($"Your AC Share: INR {invoice.ElectricityCharges:N2}");
        lines.Add($"Total Payable: INR {balanceDue:N2}");
        return string.Join("\n", lines);
    }
}
