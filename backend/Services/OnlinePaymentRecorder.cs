using Microsoft.EntityFrameworkCore;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Services;

public record OnlinePaymentRecordResult(
    bool AlreadyProcessed,
    int InvoiceId,
    string PaymentId,
    decimal Amount,
    InvoiceStatus InvoiceStatus);

public interface IOnlinePaymentRecorder
{
    Task<OnlinePaymentRecordResult> RecordCapturedPaymentAsync(
        RentInvoice invoice,
        string? orderId,
        string paymentId,
        decimal amountInr,
        PaymentMode paymentMode,
        string gatewayLabel,
        CancellationToken cancellationToken = default);
}

public class OnlinePaymentRecorder : IOnlinePaymentRecorder
{
    private readonly AppDbContext _db;
    private readonly IRentCalculationService _rentService;

    public OnlinePaymentRecorder(AppDbContext db, IRentCalculationService rentService)
    {
        _db = db;
        _rentService = rentService;
    }

    public async Task<OnlinePaymentRecordResult> RecordCapturedPaymentAsync(
        RentInvoice invoice,
        string? orderId,
        string paymentId,
        decimal amountInr,
        PaymentMode paymentMode,
        string gatewayLabel,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);

        var alreadyCaptured = await _db.PaymentTransactions
            .IgnoreQueryFilters()
            .AnyAsync(pt => pt.GatewayPaymentId == paymentId, cancellationToken);

        if (alreadyCaptured)
        {
            return new OnlinePaymentRecordResult(
                AlreadyProcessed: true,
                invoice.Id,
                paymentId,
                amountInr,
                invoice.Status);
        }

        var roundedAmount = Math.Round(amountInr, 2, MidpointRounding.AwayFromZero);

        var paymentTx = new PaymentTransaction
        {
            PgOwnerId = invoice.PgOwnerId,
            PropertyId = invoice.PropertyId,
            InvoiceId = invoice.Id,
            GatewayOrderId = string.IsNullOrWhiteSpace(orderId) ? invoice.GatewayOrderId : orderId.Trim(),
            GatewayPaymentId = paymentId.Trim(),
            Amount = roundedAmount,
            PaymentMode = paymentMode,
            PaidAt = DateTime.UtcNow
        };

        _db.PaymentTransactions.Add(paymentTx);

        invoice.AmountPaid = Math.Round(invoice.AmountPaid + roundedAmount, 2, MidpointRounding.AwayFromZero);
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
            MessageBody = $"Online {gatewayLabel} payment ({paymentId}) of INR {roundedAmount:F2} captured for {invoice.BillingMonth}. Invoice status: {invoice.Status}.",
            Status = CommunicationStatus.Sent,
            SentAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new OnlinePaymentRecordResult(
            AlreadyProcessed: false,
            invoice.Id,
            paymentId,
            roundedAmount,
            invoice.Status);
    }
}
