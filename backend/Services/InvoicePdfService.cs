using System.Globalization;
using System.Text.RegularExpressions;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PgManagement.Api.Services;

public interface IInvoicePdfService
{
    byte[] GenerateReceiptPdf(RentInvoice invoice, string verificationUrl);
    string BuildSafeFileName(RentInvoice invoice);
}

public partial class InvoicePdfService : IInvoicePdfService
{
    private const string EmeraldPrimary = "#10B981";
    private const string EmeraldDark = "#059669";
    private const string EmeraldSoft = "#ECFDF5";
    private const string EmeraldBorder = "#A7F3D0";
    private const string SlateText = "#0F172A";
    private const string MutedText = "#64748B";
    private const string DividerColor = "#E2E8F0";

    private const string BuildingSvgIcon =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="#FFFFFF" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="4" y="2" width="16" height="20" rx="2" ry="2"/><path d="M9 22v-4h6v4"/><path d="M8 6h.01"/><path d="M16 6h.01"/><path d="M12 6h.01"/><path d="M12 10h.01"/><path d="M12 14h.01"/><path d="M16 10h.01"/><path d="M16 14h.01"/><path d="M8 10h.01"/><path d="M8 14h.01"/></svg>""";

    private const string CheckCircleSvgIcon =
        """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" fill="none" stroke="#059669" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="10"/><path d="m9 12 2 2 4-4"/></svg>""";

    static InvoicePdfService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public string BuildSafeFileName(RentInvoice invoice)
    {
        var propertyName = string.IsNullOrWhiteSpace(invoice.Property?.Name)
            ? "Receipt"
            : invoice.Property.Name.Trim();
        var safeName = NonAlphaNumRegex().Replace(propertyName, "-").Trim('-');
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "Receipt";
        }

        return $"{safeName}-Receipt-INV-{invoice.Id:000}.pdf";
    }

    public byte[] GenerateReceiptPdf(RentInvoice invoice, string verificationUrl)
    {
        var propertyName = string.IsNullOrWhiteSpace(invoice.Property?.Name)
            ? "Paying Guest"
            : invoice.Property.Name.Trim();

        var addressParts = new[] { invoice.Property?.Address, invoice.Property?.City }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!.Trim());
        var propertyLocation = string.Join(", ", addressParts);

        var guestName = string.IsNullOrWhiteSpace(invoice.Stay?.GuestUser?.FullName)
            ? "Guest"
            : invoice.Stay.GuestUser.FullName.Trim();

        var floorLabel = invoice.Stay?.Bed?.Unit?.Floor is { } fl
            ? (string.IsNullOrWhiteSpace(fl.Label) ? $"Floor {fl.Level}" : fl.Label)
            : "-";
        var roomNumber = invoice.Stay?.Bed?.Unit?.Name ?? "-";
        var bedLabel = invoice.Stay?.Bed?.BedLabel ?? "Unassigned";
        var roomDisplay = $"{floorLabel} · {roomNumber} · Bed {bedLabel}";

        var checkInDate = invoice.Stay?.CheckInDate ?? invoice.DueDate;
        var latestPayment = invoice.PaymentTransactions?
            .Where(p => p.ApprovalStatus == PaymentApprovalStatus.Approved)
            .OrderByDescending(p => p.PaidAt)
            .FirstOrDefault();

        var isPaid = invoice.Status == InvoiceStatus.Paid || invoice.AmountPaid >= invoice.TotalAmount;
        var paidDateText = latestPayment is not null
            ? latestPayment.PaidAt.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        var paymentMethod = latestPayment is not null
            ? FormatPaymentMode(latestPayment.PaymentMode)
            : (isPaid ? "Paid" : "Pending");

        var displayTotal = isPaid ? invoice.TotalAmount : Math.Max(0m, invoice.TotalAmount - invoice.AmountPaid);
        var acElectricity = Math.Round(invoice.ElectricityCharges, 2, MidpointRounding.AwayFromZero);
        var lateFee = Math.Round(invoice.LateFee, 2, MidpointRounding.AwayFromZero);
        var securityDeposit = Math.Round(invoice.OtherCharges, 2, MidpointRounding.AwayFromZero);
        var baseRent = Math.Round(invoice.BaseRent, 2, MidpointRounding.AwayFromZero);
        var discount = Math.Round(invoice.Discount, 2, MidpointRounding.AwayFromZero);

        var invoiceCode = $"INV-{invoice.Id:000}";
        var qrBytes = GenerateQrPngBytes(verificationUrl);

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                // Compact mobile-first receipt card (105mm wide, auto height)
                page.ContinuousSize(105, QuestPDF.Infrastructure.Unit.Millimetre);
                page.Margin(0);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontColor(SlateText));

                page.Content().Column(col =>
                {
                    // 1. Emerald Top Banner (#10B981) — ONLY specific PG name, NO SaaS branding
                    col.Item()
                        .Background(EmeraldPrimary)
                        .PaddingHorizontal(14)
                        .PaddingVertical(14)
                        .Row(row =>
                        {
                            row.AutoItem()
                                .PaddingRight(8)
                                .AlignMiddle()
                                .Width(22)
                                .Height(22)
                                .Svg(BuildingSvgIcon);

                            row.RelativeItem().AlignMiddle().Column(titleCol =>
                            {
                                titleCol.Item()
                                    .Text(propertyName)
                                    .FontSize(13.5f)
                                    .Bold()
                                    .FontColor(Colors.White);

                                if (!string.IsNullOrWhiteSpace(propertyLocation))
                                {
                                    titleCol.Item()
                                        .PaddingTop(1)
                                        .Text(propertyLocation)
                                        .FontSize(7.5f)
                                        .FontColor(EmeraldSoft);
                                }
                            });
                        });

                    // 2. Hero Status Section
                    col.Item()
                        .PaddingHorizontal(14)
                        .PaddingTop(14)
                        .PaddingBottom(10)
                        .AlignCenter()
                        .Column(hero =>
                        {
                            hero.Item().AlignCenter().Row(statusRow =>
                            {
                                statusRow.AutoItem()
                                    .PaddingRight(5)
                                    .AlignMiddle()
                                    .Width(14)
                                    .Height(14)
                                    .Svg(CheckCircleSvgIcon);

                                statusRow.AutoItem()
                                    .AlignMiddle()
                                    .Text(isPaid ? "Payment Successful" : "Payment Summary")
                                    .FontSize(9.5f)
                                    .SemiBold()
                                    .FontColor(isPaid ? EmeraldDark : "#B45309");
                            });

                            hero.Item()
                                .PaddingTop(5)
                                .AlignCenter()
                                .Text($"INR {displayTotal:N2}")
                                .FontSize(19)
                                .Bold()
                                .FontColor(SlateText);

                            hero.Item()
                                .PaddingTop(5)
                                .AlignCenter()
                                .Background(isPaid ? EmeraldPrimary : "#F59E0B")
                                .PaddingHorizontal(10)
                                .PaddingVertical(2.5f)
                                .Text(isPaid ? "PAID" : invoice.Status.ToString().ToUpperInvariant())
                                .FontSize(7.5f)
                                .Bold()
                                .FontColor(Colors.White);
                        });

                    col.Item().PaddingHorizontal(14).LineHorizontal(0.8f).LineColor(DividerColor);

                    // 3. Key-Value Summary Rows
                    col.Item()
                        .PaddingHorizontal(14)
                        .PaddingVertical(6)
                        .Column(kv =>
                        {
                            AddSummaryRow(kv, "Invoice", invoiceCode);
                            AddSummaryRow(kv, "Date", paidDateText);
                            AddSummaryRow(kv, "Guest", guestName);
                            AddSummaryRow(kv, "Property", propertyName);
                            AddSummaryRow(kv, "Room", roomDisplay);
                            AddSummaryRow(kv, "Check-In", checkInDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                            AddSummaryRow(kv, "Payment Method", paymentMethod, showDivider: false);
                        });

                    // 4. Amount Breakdown Section
                    col.Item()
                        .PaddingHorizontal(14)
                        .PaddingTop(4)
                        .PaddingBottom(10)
                        .Border(0.75f)
                        .BorderColor(DividerColor)
                        .Column(brk =>
                        {
                            brk.Item()
                                .Background("#F8FAFC")
                                .PaddingHorizontal(9)
                                .PaddingVertical(5)
                                .Text("AMOUNT BREAKDOWN")
                                .FontSize(7)
                                .Bold()
                                .FontColor(MutedText);

                            brk.Item().PaddingHorizontal(9).PaddingVertical(4).Column(lines =>
                            {
                                AddAmountRow(lines, "Monthly Rent", $"INR {baseRent:N2}");

                                if (acElectricity > 0m)
                                {
                                    AddAmountRow(lines, "AC Electricity Bill", $"INR {acElectricity:N2}");
                                    if (!string.IsNullOrWhiteSpace(invoice.AcBillBreakdown))
                                    {
                                        lines.Item()
                                            .PaddingBottom(3)
                                            .Text(invoice.AcBillBreakdown)
                                            .FontSize(6.5f)
                                            .FontColor(MutedText);
                                    }
                                }

                                if (securityDeposit > 0m)
                                {
                                    AddAmountRow(lines, "Security Deposit", $"INR {securityDeposit:N2}");
                                }

                                if (lateFee > 0m)
                                {
                                    AddAmountRow(lines, "Late Fee", $"INR {lateFee:N2}");
                                }

                                if (discount > 0m)
                                {
                                    AddAmountRow(lines, "Discount", $"-INR {discount:N2}", EmeraldDark);
                                }
                            });

                            brk.Item()
                                .Background(EmeraldSoft)
                                .BorderTop(0.75f)
                                .BorderColor(EmeraldBorder)
                                .PaddingHorizontal(9)
                                .PaddingVertical(7)
                                .Row(totalRow =>
                                {
                                    totalRow.RelativeItem()
                                        .Text(isPaid ? "Total Paid" : "Total Payable")
                                        .FontSize(9.5f)
                                        .Bold()
                                        .FontColor(SlateText);

                                    totalRow.AutoItem()
                                        .Text($"INR {invoice.TotalAmount:N2}")
                                        .FontSize(10f)
                                        .Bold()
                                        .FontColor(EmeraldDark);
                                });
                        });

                    // 4b. Deposit Policy Notice (from PropertyPaymentSettings)
                    var ps = invoice.Property?.PaymentSettings;
                    var policyLabel = ps?.DepositRefundPolicy switch
                    {
                        "NonRefundable" => "Non-Refundable",
                        "PartiallyRefundable" => "Partially Refundable",
                        _ => "Refundable"
                    };
                    var policyText = !string.IsNullOrWhiteSpace(ps?.DepositPolicyNote)
                        ? $"{policyLabel}: {ps.DepositPolicyNote.Trim()}"
                        : $"Deposit Policy: {policyLabel}";

                    col.Item()
                        .PaddingHorizontal(14)
                        .PaddingBottom(8)
                        .Container()
                        .Background("#F8FAFC")
                        .Border(0.5f)
                        .BorderColor(DividerColor)
                        .PaddingHorizontal(8)
                        .PaddingVertical(5)
                        .Text($"Policy: {policyText}")
                        .FontSize(7f)
                        .FontColor(MutedText);

                    // 5. Minimal Footer (NO SaaS branding) + QR Code
                    col.Item()
                        .PaddingHorizontal(14)
                        .PaddingBottom(12)
                        .Row(footer =>
                        {
                            footer.RelativeItem().AlignMiddle().Column(fCol =>
                            {
                                fCol.Item()
                                    .Text($"{propertyName} · Receipt {invoiceCode}")
                                    .FontSize(7.5f)
                                    .SemiBold()
                                    .FontColor(SlateText);

                                fCol.Item()
                                    .PaddingTop(1)
                                    .Text("Scan QR to verify & download receipt")
                                    .FontSize(6.5f)
                                    .FontColor(MutedText);
                            });

                            if (qrBytes.Length > 0)
                            {
                                footer.AutoItem()
                                    .PaddingLeft(8)
                                    .AlignMiddle()
                                    .Width(42)
                                    .Height(42)
                                    .Image(qrBytes);
                            }
                        });
                });
            });
        });

        return document.GeneratePdf();
    }

    private static void AddSummaryRow(ColumnDescriptor col, string label, string value, bool showDivider = true)
    {
        col.Item()
            .PaddingVertical(4)
            .Row(r =>
            {
                r.ConstantItem(82)
                    .Text(label)
                    .FontSize(8)
                    .FontColor(MutedText);

                r.RelativeItem()
                    .AlignRight()
                    .Text(value)
                    .FontSize(8)
                    .SemiBold()
                    .FontColor(SlateText);
            });

        if (showDivider)
        {
            col.Item().LineHorizontal(0.5f).LineColor(DividerColor);
        }
    }

    private static void AddAmountRow(ColumnDescriptor col, string label, string value, string? valueColor = null)
    {
        col.Item()
            .PaddingVertical(2.5f)
            .Row(r =>
            {
                r.RelativeItem()
                    .Text(label)
                    .FontSize(8)
                    .FontColor(MutedText);

                r.AutoItem()
                    .Text(value)
                    .FontSize(8)
                    .SemiBold()
                    .FontColor(valueColor ?? SlateText);
            });
    }

    private static string FormatPaymentMode(PaymentMode mode) => mode switch
    {
        PaymentMode.Cashfree => "Cashfree Online",
        PaymentMode.Razorpay => "Razorpay Online",
        PaymentMode.Upi => "UPI",
        PaymentMode.BankTransfer => "Bank Transfer",
        PaymentMode.Card => "Card",
        PaymentMode.Cash => "Cash",
        _ => mode.ToString()
    };

    private static byte[] GenerateQrPngBytes(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return Array.Empty<byte>();
        }

        try
        {
            using var qrGenerator = new QRCodeGenerator();
            using var qrCodeData = qrGenerator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
            var qrCode = new PngByteQRCode(qrCodeData);
            return qrCode.GetGraphic(5);
        }
        catch
        {
            return Array.Empty<byte>();
        }
    }

    [GeneratedRegex(@"[^A-Za-z0-9]+")]
    private static partial Regex NonAlphaNumRegex();
}
