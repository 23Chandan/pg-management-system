using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PgManagement.Api.Controllers;
using PgManagement.Api.Data;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;
using PgManagement.Api.DTOs;
using PgManagement.Api.Services;
using Xunit;

namespace PgManagement.Api.Tests;

public class OnboardingFlowTests
{
    private const string SamplePngDataUrl =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=";

    private sealed class TestTenantContext : ITenantContext
    {
        public bool IsAuthenticated { get; set; } = true;
        public int? CurrentUserId { get; set; }
        public UserRole? CurrentRole { get; set; } = UserRole.PgOwner;
        public int? EffectiveOwnerId { get; set; }
        public bool IsSuperAdmin => CurrentRole == UserRole.SuperAdmin;
        public bool RestrictToAssignedProperties { get; set; } = false;
        public List<int> AssignedPropertyIds { get; set; } = new();
    }

    private sealed class TestOptionsMonitor<T>(T currentValue) : IOptionsMonitor<T>
    {
        public T CurrentValue { get; } = currentValue;
        public T Get(string? name) => CurrentValue;
        public IDisposable OnChange(Action<T, string?> listener) => NoopDisposable.Instance;

        private sealed class NoopDisposable : IDisposable
        {
            public static readonly NoopDisposable Instance = new();
            public void Dispose() { }
        }
    }

    private sealed class TestWebHostEnvironment(string rootPath) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "PgManagement.Api.Tests";
        public string WebRootPath { get; set; } = rootPath;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = rootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class DummyHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class TestFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly string _tempRoot;

        public DbContextOptions<AppDbContext> DbOptions { get; }
        public TestTenantContext Tenant { get; } = new();
        public IConfiguration Configuration { get; }
        public OnboardingOptions OnboardingOpts { get; }
        public CashfreeOptions CashfreeOpts { get; }
        public WhatsAppOptions WhatsAppOpts { get; }
        public PrivateFileStorageService FileStorage { get; }

        public User OwnerA { get; private set; } = null!;
        public User OwnerB { get; private set; } = null!;
        public PgProperty PropertyA { get; private set; } = null!;
        public Bed BedA { get; private set; } = null!;
        public Bed BedB { get; private set; } = null!;

        public TestFixture()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();
            DbOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            _tempRoot = Path.Combine(Path.GetTempPath(), $"pgms-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_tempRoot);

            Configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:Key"] = "Test_Signing_Secret_Key_For_Unit_Tests_2026_Super_Long!"
                })
                .Build();

            OnboardingOpts = new OnboardingOptions
            {
                InviteHoldHours = 48,
                OtpExpiryMinutes = 10,
                MaxOtpAttempts = 5,
                SignedUrlExpiryMinutes = 5,
                FileSigningSecret = "UnitTest_File_Signing_Secret_Key_123456!",
                PrivateStorageRoot = Path.Combine(_tempRoot, "private-idproofs")
            };

            CashfreeOpts = new CashfreeOptions
            {
                AppId = "",
                SecretKey = "",
                WebhookSecret = "global_cf_secret_fallback"
            };

            WhatsAppOpts = new WhatsAppOptions
            {
                Enabled = false,
                PhoneNumberId = "",
                AccessToken = ""
            };

            FileStorage = new PrivateFileStorageService(
                new TestWebHostEnvironment(_tempRoot),
                Options.Create(OnboardingOpts),
                Configuration);
        }

        public async Task InitializeAsync()
        {
            Tenant.IsAuthenticated = false;
            await using var db = new AppDbContext(DbOptions, Tenant);
            await db.Database.EnsureCreatedAsync();

            OwnerA = new User
            {
                FullName = "Owner Alpha",
                Email = "alpha@pgtest.local",
                Phone = "+919000000101",
                PasswordHash = "hash",
                Role = UserRole.PgOwner,
                IsActive = true
            };
            OwnerB = new User
            {
                FullName = "Owner Beta",
                Email = "beta@pgtest.local",
                Phone = "+919000000202",
                PasswordHash = "hash",
                Role = UserRole.PgOwner,
                IsActive = true
            };
            db.Users.AddRange(OwnerA, OwnerB);
            await db.SaveChangesAsync();

            Tenant.IsAuthenticated = true;
            ActAs(OwnerA);

            var setup = new PropertySetupService(db, Tenant);
            var propsCtrl = new PropertiesController(db, Tenant, setup);
            var propRes = await propsCtrl.CreateProperty(
                new CreatePropertyRequest(
                    Name: "Alpha Nest PG",
                    Address: "12 MG Road",
                    City: "Bengaluru",
                    PgType: "Co-living",
                    CashfreeWebhookSecret: "cf_prop_secret_alpha"),
                CancellationToken.None);
            var createdProp = Assert.IsType<PropertySummaryDto>(Assert.IsType<CreatedAtActionResult>(propRes.Result).Value);

            PropertyA = await db.PgProperties.FirstAsync(p => p.Id == createdProp.Id);

            var floor = (await setup.CreateFloorAsync(PropertyA.Id, new CreateFloorRequest(1, "Floor 1"))).Data!;
            var unit = (await setup.CreateUnitAsync(floor.Id, new UpsertUnitRequest(
                Type: UnitType.Room,
                Name: "101",
                HasBeds: true,
                BedCount: 2,
                DefaultRent: 9500m,
                IsAc: true,
                HasAttachedBathroom: true,
                SecurityDeposit: 10000m))).Data!;

            var beds = await db.Beds
                .Where(b => b.UnitId == unit.Id)
                .OrderBy(b => b.BedLabel)
                .ToListAsync();

            BedA = beds[0];
            BedB = beds[1];
        }

        public void ActAs(User owner)
        {
            Tenant.IsAuthenticated = true;
            Tenant.CurrentUserId = owner.Id;
            Tenant.EffectiveOwnerId = owner.Id;
            Tenant.CurrentRole = UserRole.PgOwner;
        }

        public void ActPublic()
        {
            Tenant.IsAuthenticated = false;
            Tenant.CurrentUserId = null;
            Tenant.EffectiveOwnerId = null;
            Tenant.CurrentRole = null;
        }

        public AppDbContext CreateDb() => new(DbOptions, Tenant);

        public GuestOnboardingService CreateOnboardingService(AppDbContext db)
        {
            var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
            var wa = new MetaWhatsAppService(new DummyHttpClientFactory(), new TestOptionsMonitor<WhatsAppOptions>(WhatsAppOpts), NullLogger<MetaWhatsAppService>.Instance);
            var cf = new CashfreeService(new DummyHttpClientFactory(), Options.Create(CashfreeOpts));
            var recorder = new OnlinePaymentRecorder(db, rent, wa, NullLogger<OnlinePaymentRecorder>.Instance);

            return new GuestOnboardingService(
                db,
                rent,
                cf,
                wa,
                FileStorage,
                recorder,
                new TestOptionsMonitor<WhatsAppOptions>(WhatsAppOpts),
                new TestOptionsMonitor<OnboardingOptions>(OnboardingOpts),
                new TestWebHostEnvironment(_tempRoot),
                Configuration,
                NullLogger<GuestOnboardingService>.Instance);
        }

        public WebhooksController CreateWebhooksController(AppDbContext db)
        {
            var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
            var wa = new MetaWhatsAppService(new DummyHttpClientFactory(), new TestOptionsMonitor<WhatsAppOptions>(WhatsAppOpts), NullLogger<MetaWhatsAppService>.Instance);
            var cf = new CashfreeService(new DummyHttpClientFactory(), Options.Create(CashfreeOpts));
            var rzp = new RazorpayService(new DummyHttpClientFactory(), Options.Create(new RazorpayOptions()));
            var recorder = new OnlinePaymentRecorder(db, rent, wa, NullLogger<OnlinePaymentRecorder>.Instance);
            var onb = CreateOnboardingService(db);

            return new WebhooksController(db, rzp, cf, recorder, onb, NullLogger<WebhooksController>.Instance);
        }

        public async ValueTask DisposeAsync()
        {
            await _connection.DisposeAsync();
            try
            {
                if (Directory.Exists(_tempRoot))
                {
                    Directory.Delete(_tempRoot, recursive: true);
                }
            }
            catch
            {
                // ignore temp cleanup lock in tests
            }
        }
    }

    private static string SignCashfreeWebhook(string secret, string timestamp, string rawPayload)
    {
        var payloadBytes = Encoding.UTF8.GetBytes($"{timestamp}{rawPayload}");
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return Convert.ToBase64String(hmac.ComputeHash(payloadBytes));
    }

    private static void AttachHttpBody(ControllerBase controller, string body, string timestamp, string signature)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.Headers["x-webhook-timestamp"] = timestamp;
        context.Request.Headers["x-webhook-signature"] = signature;
        controller.ControllerContext = new ControllerContext { HttpContext = context };
    }

    [Fact]
    public async Task DoubleBooking_Blocked_OnHeldAndOccupiedBeds()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();
        await using var db = fx.CreateDb();
        var svc = fx.CreateOnboardingService(db);

        // Mode B invite holds Bed A
        var invite = await svc.CreateSelfOnboardingInviteAsync(
            new CreateGuestOnboardingInviteRequest(
                BedId: fx.BedA.Id,
                GuestName: "Rohan Verma",
                WhatsAppNumber: "9876543210",
                CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                AgreedMonthlyRent: 9500m,
                SecurityDepositAmount: 10000m,
                InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
            "http://localhost:3000",
            fx.OwnerA.Id);

        Assert.Equal(GuestOnboardingStatus.LinkSent, invite.OnboardingStatus);
        Assert.Equal(19500m, invite.InitialPayableAmount);

        var bedAAfterInvite = await db.Beds.AsNoTracking().FirstAsync(b => b.Id == fx.BedA.Id);
        Assert.Equal(BedStatus.Reserved, bedAAfterInvite.Status);

        // Second invite on held Bed A fails
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.CreateSelfOnboardingInviteAsync(
                new CreateGuestOnboardingInviteRequest(
                    BedId: fx.BedA.Id,
                    GuestName: "Another Guest",
                    WhatsAppNumber: "9876543211",
                    CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                    AgreedMonthlyRent: 9500m,
                    SecurityDepositAmount: 10000m,
                    InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
                "http://localhost:3000",
                fx.OwnerA.Id));

        // Manual onboarding on held Bed A fails
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.OnboardManualAsync(
                new ManualGuestOnboardingRequest(
                    BedId: fx.BedA.Id,
                    FullName: "Desk Guest",
                    WhatsAppNumber: "9876543212",
                    CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                    AgreedMonthlyRent: 9500m,
                    SecurityDepositAmount: 10000m,
                    InitialPaymentOption: InitialPaymentOption.RentAndDeposit,
                    IdProofType: "Aadhaar",
                    IdProofLast4: "4321",
                    IdProofBase64: SamplePngDataUrl,
                    ManualPaymentMode: OnboardingManualPaymentMode.Cash),
                "http://localhost:3000"));

        // Manual onboarding on free Bed B succeeds -> becomes Occupied, subsequent booking fails
        var manual = await svc.OnboardManualAsync(
            new ManualGuestOnboardingRequest(
                BedId: fx.BedB.Id,
                FullName: "Karan Patel",
                WhatsAppNumber: "9876543213",
                CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                AgreedMonthlyRent: 9500m,
                SecurityDepositAmount: 10000m,
                InitialPaymentOption: InitialPaymentOption.RentAndDeposit,
                IdProofType: "Aadhaar",
                IdProofLast4: "9087",
                IdProofBase64: SamplePngDataUrl,
                ManualPaymentMode: OnboardingManualPaymentMode.Upi,
                PaymentReference: "UPI-REF-001"),
            "http://localhost:3000");

        Assert.Equal(BedStatus.Occupied, (await db.Beds.AsNoTracking().FirstAsync(b => b.Id == fx.BedB.Id)).Status);
        Assert.Equal(InvoiceStatus.Paid, manual.InitialInvoice.Status);
        Assert.Equal(19500m, manual.InitialInvoice.TotalAmount);
        Assert.Equal("9087", manual.Stay.IdProofLast4);
        Assert.False(string.IsNullOrWhiteSpace(manual.Stay.IdProofFileKey));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.CreateSelfOnboardingInviteAsync(
                new CreateGuestOnboardingInviteRequest(
                    BedId: fx.BedB.Id,
                    GuestName: "Third Guest",
                    WhatsAppNumber: "9876543214",
                    CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                    AgreedMonthlyRent: 9500m,
                    SecurityDepositAmount: 10000m,
                    InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
                "http://localhost:3000",
                fx.OwnerA.Id));
    }

    [Fact]
    public async Task ExpiredLink_ReleasesBed_AndRejectsCompletion()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();
        await using var db = fx.CreateDb();
        var svc = fx.CreateOnboardingService(db);

        var invite = await svc.CreateSelfOnboardingInviteAsync(
            new CreateGuestOnboardingInviteRequest(
                BedId: fx.BedA.Id,
                GuestName: "Meera Nair",
                WhatsAppNumber: "9811112233",
                CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                AgreedMonthlyRent: 9500m,
                SecurityDepositAmount: 10000m,
                InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
            "http://localhost:3000",
            fx.OwnerA.Id);

        var token = invite.OnboardingUrl.Split('/').Last();

        // Force expiry past due
        var entity = await db.GuestOnboardingInvites.FirstAsync(i => i.Id == invite.Id);
        entity.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync();

        // Background sweep releases bed and marks invite Expired
        var expiredCount = await svc.ExpireOverdueHoldsAsync();
        Assert.Equal(1, expiredCount);

        var refreshedBed = await db.Beds.AsNoTracking().FirstAsync(b => b.Id == fx.BedA.Id);
        var refreshedInvite = await db.GuestOnboardingInvites.AsNoTracking().FirstAsync(i => i.Id == invite.Id);
        Assert.Equal(BedStatus.Vacant, refreshedBed.Status);
        Assert.Equal(GuestOnboardingStatus.Expired, refreshedInvite.OnboardingStatus);

        fx.ActPublic();
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RequestPublicOtpAsync(token));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.CompleteSelfOnboardingAsync(token, new CompleteSelfOnboardingRequest(
                FullName: "Meera Nair",
                Email: "meera@test.local",
                Phone: "9811112233",
                DateOfBirth: new DateOnly(2000, 5, 10),
                Gender: "Female",
                PermanentAddress: "Kochi",
                OccupationOrCollege: "Student",
                EmergencyContactName: "Parent",
                EmergencyContactPhone: "9811112200",
                IdProofType: "Aadhaar",
                IdProofLast4: "1234",
                IdProofBase64: SamplePngDataUrl,
                AcceptedHouseRules: true), "http://localhost:3000"));
    }

    [Fact]
    public async Task CashfreeWebhook_VerifiesSignature_MatchesAmount_ActivatesStay_IdempotentOnRepeat_SingleUseLink()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();

        string token;
        int inviteId;
        int stayId;
        int invoiceId;
        string gatewayOrderId;

        // Owner creates Mode B invite
        await using (var db = fx.CreateDb())
        {
            var svc = fx.CreateOnboardingService(db);
            var created = await svc.CreateSelfOnboardingInviteAsync(
                new CreateGuestOnboardingInviteRequest(
                    BedId: fx.BedA.Id,
                    GuestName: "Siddharth Rao",
                    WhatsAppNumber: "9822223344",
                    CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                    AgreedMonthlyRent: 9500m,
                    SecurityDepositAmount: 10000m,
                    InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
                "http://localhost:3000",
                fx.OwnerA.Id);
            inviteId = created.Id;
            token = created.OnboardingUrl.Split('/').Last();
        }

        // Guest OTP + KYC + House Rules (Stay stays PendingVerification & Bed stays Reserved until webhook!)
        fx.ActPublic();
        await using (var db = fx.CreateDb())
        {
            var svc = fx.CreateOnboardingService(db);
            var otpRes = await svc.RequestPublicOtpAsync(token);
            Assert.True(otpRes.Success);
            Assert.False(string.IsNullOrWhiteSpace(otpRes.DevOtpPreview));

            var verifyRes = await svc.VerifyPublicOtpAsync(token, otpRes.DevOtpPreview!);
            Assert.True(verifyRes.Verified);

            var submitted = await svc.CompleteSelfOnboardingAsync(
                token,
                new CompleteSelfOnboardingRequest(
                    FullName: "Siddharth Rao",
                    Email: "sid@test.local",
                    Phone: "9822223344",
                    DateOfBirth: new DateOnly(1999, 8, 15),
                    Gender: "Male",
                    PermanentAddress: "Pune",
                    OccupationOrCollege: "Engineer",
                    EmergencyContactName: "Father",
                    EmergencyContactPhone: "9822220000",
                    IdProofType: "Aadhaar",
                    IdProofLast4: "4821",
                    IdProofBase64: SamplePngDataUrl,
                    AcceptedHouseRules: true),
                "http://localhost:3000");

            stayId = submitted.StayId;
            invoiceId = submitted.InvoiceId;
            Assert.Equal(19500m, submitted.TotalPayableAmount);
            Assert.Equal("DetailsSubmitted", submitted.OnboardingStatus);

            var inv = await db.GuestOnboardingInvites.IgnoreQueryFilters().FirstAsync(i => i.Id == inviteId);
            gatewayOrderId = $"cf_link_{invoiceId}";
            inv.GatewayOrderId = gatewayOrderId;
            var rentInv = await db.RentInvoices.IgnoreQueryFilters().FirstAsync(i => i.Id == invoiceId);
            rentInv.GatewayOrderId = gatewayOrderId;
            await db.SaveChangesAsync();

            Assert.Equal(GuestStayStatus.PendingVerification, (await db.GuestStays.IgnoreQueryFilters().FirstAsync(s => s.Id == stayId)).StayStatus);
            Assert.Equal(BedStatus.Reserved, (await db.Beds.IgnoreQueryFilters().FirstAsync(b => b.Id == fx.BedA.Id)).Status);
        }

        string MakeWebhookBody(decimal amount, string paymentId) => $$"""
        {
          "type": "PAYMENT_SUCCESS_WEBHOOK",
          "data": {
            "order": {
              "order_id": "{{gatewayOrderId}}",
              "order_amount": {{amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}},
              "order_tags": { "invoice_id": "{{invoiceId}}" }
            },
            "payment": {
              "cf_payment_id": "{{paymentId}}",
              "payment_amount": {{amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}},
              "payment_status": "SUCCESS",
              "payment_group": "upi"
            }
          }
        }
        """;

        // 1) Invalid webhook signature -> 401
        await using (var db = fx.CreateDb())
        {
            var ctrl = fx.CreateWebhooksController(db);
            var body = MakeWebhookBody(19500m, "cf_pay_invalid");
            AttachHttpBody(ctrl, body, "1700000001", "invalid_sig");
            var res = await ctrl.CashfreeWebhook();
            Assert.IsType<UnauthorizedObjectResult>(res);
        }

        // 2) Valid signature but amount mismatch -> 400 and does NOT activate stay
        await using (var db = fx.CreateDb())
        {
            var ctrl = fx.CreateWebhooksController(db);
            var body = MakeWebhookBody(12000m, "cf_pay_mismatch");
            var sig = SignCashfreeWebhook("cf_prop_secret_alpha", "1700000002", body);
            AttachHttpBody(ctrl, body, "1700000002", sig);
            var res = await ctrl.CashfreeWebhook();
            var objRes = Assert.IsType<ObjectResult>(res);
            Assert.Equal(StatusCodes.Status400BadRequest, objRes.StatusCode);

            Assert.Equal(GuestStayStatus.PendingVerification, (await db.GuestStays.IgnoreQueryFilters().FirstAsync(s => s.Id == stayId)).StayStatus);
            Assert.Equal(BedStatus.Reserved, (await db.Beds.IgnoreQueryFilters().FirstAsync(b => b.Id == fx.BedA.Id)).Status);
        }

        // 3) Valid signature + matching amount -> 200 OK & activates stay, occupies bed, marks single-use token null
        var validBody = MakeWebhookBody(19500m, "cf_pay_ok_1");
        var validSig = SignCashfreeWebhook("cf_prop_secret_alpha", "1700000003", validBody);
        await using (var db = fx.CreateDb())
        {
            var ctrl = fx.CreateWebhooksController(db);
            AttachHttpBody(ctrl, validBody, "1700000003", validSig);
            var res = await ctrl.CashfreeWebhook();
            Assert.IsType<OkObjectResult>(res);

            var stay = await db.GuestStays.IgnoreQueryFilters().FirstAsync(s => s.Id == stayId);
            var bed = await db.Beds.IgnoreQueryFilters().FirstAsync(b => b.Id == fx.BedA.Id);
            var inv = await db.GuestOnboardingInvites.IgnoreQueryFilters().FirstAsync(i => i.Id == inviteId);
            var rentInv = await db.RentInvoices.IgnoreQueryFilters().FirstAsync(i => i.Id == invoiceId);

            Assert.Equal(GuestStayStatus.Active, stay.StayStatus);
            Assert.True(stay.IsActive);
            Assert.Equal(BedStatus.Occupied, bed.Status);
            Assert.Equal(InvoiceStatus.Paid, rentInv.Status);
            Assert.Equal(GuestOnboardingStatus.Active, inv.OnboardingStatus);
            Assert.Null(inv.OnboardingToken);
        }

        // 4) Duplicate webhook is idempotent -> single PaymentTransaction row, stay still Active
        await using (var db = fx.CreateDb())
        {
            var ctrl = fx.CreateWebhooksController(db);
            AttachHttpBody(ctrl, validBody, "1700000003", validSig);
            var res = await ctrl.CashfreeWebhook();
            Assert.IsType<OkObjectResult>(res);

            var txCount = await db.PaymentTransactions.IgnoreQueryFilters().CountAsync(p => p.InvoiceId == invoiceId);
            Assert.Equal(1, txCount);
        }

        // 5) Re-using completed token is rejected
        await using (var db = fx.CreateDb())
        {
            var svc = fx.CreateOnboardingService(db);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                svc.CompleteSelfOnboardingAsync(token, new CompleteSelfOnboardingRequest(
                    FullName: "Replay",
                    Email: "replay@test.local",
                    Phone: "9822223344",
                    DateOfBirth: new DateOnly(1999, 8, 15),
                    Gender: "Male",
                    PermanentAddress: "Pune",
                    OccupationOrCollege: "Engineer",
                    EmergencyContactName: "Father",
                    EmergencyContactPhone: "9822220000",
                    IdProofType: "Aadhaar",
                    IdProofLast4: "4821",
                    IdProofBase64: SamplePngDataUrl,
                    AcceptedHouseRules: true), "http://localhost:3000"));
        }
    }

    [Fact]
    public async Task CancelOrLateWebhook_AfterPayment_FlagsRefundRequired()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();
        await using var db = fx.CreateDb();
        var svc = fx.CreateOnboardingService(db);

        var created = await svc.CreateSelfOnboardingInviteAsync(
            new CreateGuestOnboardingInviteRequest(
                BedId: fx.BedA.Id,
                GuestName: "Priya Kapoor",
                WhatsAppNumber: "9833334455",
                CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                AgreedMonthlyRent: 9500m,
                SecurityDepositAmount: 10000m,
                InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
            "http://localhost:3000",
            fx.OwnerA.Id);

        var token = created.OnboardingUrl.Split('/').Last();

        fx.ActPublic();
        var otp = await svc.RequestPublicOtpAsync(token);
        await svc.VerifyPublicOtpAsync(token, otp.DevOtpPreview!);
        var submitted = await svc.CompleteSelfOnboardingAsync(token, new CompleteSelfOnboardingRequest(
            FullName: "Priya Kapoor",
            Email: "priya@test.local",
            Phone: "9833334455",
            DateOfBirth: new DateOnly(2001, 2, 1),
            Gender: "Female",
            PermanentAddress: "Jaipur",
            OccupationOrCollege: "Analyst",
            EmergencyContactName: "Mother",
            EmergencyContactPhone: "9833330000",
            IdProofType: "Aadhaar",
            IdProofLast4: "7788",
            IdProofBase64: SamplePngDataUrl,
            AcceptedHouseRules: true), "http://localhost:3000");

        // Owner cancels invite (bed released), then a late Cashfree webhook arrives!
        fx.ActAs(fx.OwnerA);
        await svc.CancelInviteAsync(created.Id);
        Assert.Equal(BedStatus.Vacant, (await db.Beds.AsNoTracking().FirstAsync(b => b.Id == fx.BedA.Id)).Status);

        fx.ActPublic();
        var invoice = await db.RentInvoices.IgnoreQueryFilters().FirstAsync(i => i.Id == submitted.InvoiceId);
        var lateOutcome = await svc.ActivateFromCashfreeWebhookAsync(
            invoice,
            invoice.GatewayOrderId,
            "cf_pay_late_999",
            19500m,
            PaymentMode.Upi);

        Assert.True(lateOutcome.RefundFlagged);
        var updatedInv = await db.GuestOnboardingInvites.IgnoreQueryFilters().FirstAsync(i => i.Id == created.Id);
        Assert.True(updatedInv.RefundRequired);
        Assert.False(string.IsNullOrWhiteSpace(updatedInv.RefundReason));
        // Bed remains Vacant — NOT silently activated after cancel!
        Assert.Equal(BedStatus.Vacant, (await db.Beds.IgnoreQueryFilters().FirstAsync(b => b.Id == fx.BedA.Id)).Status);
    }

    [Fact]
    public async Task OwnerIsolation_And_SecurityRules_Enforced()
    {
        await using var fx = new TestFixture();
        await fx.InitializeAsync();
        await using var db = fx.CreateDb();
        var svc = fx.CreateOnboardingService(db);

        // Full 12-digit Aadhaar rejected
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.OnboardManualAsync(
                new ManualGuestOnboardingRequest(
                    BedId: fx.BedA.Id,
                    FullName: "Security Test",
                    WhatsAppNumber: "9844445566",
                    CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                    AgreedMonthlyRent: 9500m,
                    SecurityDepositAmount: 10000m,
                    InitialPaymentOption: InitialPaymentOption.RentAndDeposit,
                    IdProofType: "Aadhaar",
                    IdProofLast4: "123456789012",
                    IdProofBase64: SamplePngDataUrl),
                "http://localhost:3000"));

        // Owner A creates stay with private ID proof
        var manual = await svc.OnboardManualAsync(
            new ManualGuestOnboardingRequest(
                BedId: fx.BedA.Id,
                FullName: "Secure Guest",
                WhatsAppNumber: "9844445566",
                CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                AgreedMonthlyRent: 9500m,
                SecurityDepositAmount: 10000m,
                InitialPaymentOption: InitialPaymentOption.RentAndDeposit,
                IdProofType: "Aadhaar",
                IdProofLast4: "5566",
                IdProofBase64: SamplePngDataUrl),
            "http://localhost:3000");

        var signedUrl = fx.FileStorage.CreateSignedIdProofUrl(manual.Stay.IdProofFileKey!, fx.OwnerA.Id);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri("http://localhost" + signedUrl).Query);
        Assert.True(fx.FileStorage.TryResolveSignedFile(
            query["key"]!,
            fx.OwnerA.Id,
            long.Parse(query["expires"]!),
            query["sig"]!,
            out _,
            out var contentType));
        Assert.Equal("image/png", contentType);

        // Tampered ownerId or signature fails
        Assert.False(fx.FileStorage.TryResolveSignedFile(
            query["key"]!,
            fx.OwnerB.Id,
            long.Parse(query["expires"]!),
            query["sig"]!,
            out _,
            out _));
        Assert.False(fx.FileStorage.TryResolveSignedFile(
            query["key"]!,
            fx.OwnerA.Id,
            long.Parse(query["expires"]!),
            "tampered_sig",
            out _,
            out _));

        // Owner B cannot access Owner A's beds or private stay ID signing
        await using var dbB = fx.CreateDb();
        fx.ActAs(fx.OwnerB);
        var svcB = fx.CreateOnboardingService(dbB);
        var filesCtrlB = new FilesController(dbB, fx.FileStorage);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            svcB.CreateSelfOnboardingInviteAsync(
                new CreateGuestOnboardingInviteRequest(
                    BedId: fx.BedB.Id,
                    GuestName: "Cross Tenant",
                    WhatsAppNumber: "9855556677",
                    CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                    AgreedMonthlyRent: 9500m,
                    SecurityDepositAmount: 10000m,
                    InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
                "http://localhost:3000",
                fx.OwnerB.Id));

        var signAttemptB = await filesCtrlB.SignStayIdProofUrl(manual.Stay.Id, CancellationToken.None);
        Assert.IsType<NotFoundObjectResult>(signAttemptB);
    }
}
