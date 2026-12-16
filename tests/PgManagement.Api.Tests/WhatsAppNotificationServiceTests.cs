using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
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

public class WhatsAppNotificationServiceTests
{
    private sealed class RecordingHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public List<(HttpMethod Method, string Url, string? AuthHeader, string? ContentType, string Body)> Requests { get; } = new();

        public RecordingHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is not null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : string.Empty;
            var contentType = request.Content?.Headers.ContentType?.MediaType;
            var auth = request.Headers.Authorization?.ToString();
            Requests.Add((request.Method, request.RequestUri?.ToString() ?? string.Empty, auth, contentType, body));
            return await _responder(request, cancellationToken);
        }
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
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

    private sealed class TestWebHostEnvironment(string rootPath) : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "PgManagement.Api.Tests";
        public string WebRootPath { get; set; } = rootPath;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string ContentRootPath { get; set; } = rootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("9876543210", "919876543210")]
    [InlineData("+91 98765-43210", "919876543210")]
    [InlineData("09876543210", "919876543210")]
    [InlineData("919876543210", "919876543210")]
    [InlineData("+1-415-555-0199", "14155550199")]
    public void NormalizePhoneNumber_HandlesIndianAndInternationalFormats(string input, string expected)
    {
        Assert.Equal(expected, WhatsAppNotificationService.NormalizePhoneNumber(input));
    }

    [Fact]
    public void SanitizeTemplateParameter_StripsNewlinesTabsAndExcessiveSpaces()
    {
        var input = "  Rohan\r\nVerma\tTest      Hostel  ";
        var sanitized = WhatsAppNotificationService.SanitizeTemplateParameter(input);
        Assert.DoesNotContain("\r", sanitized);
        Assert.DoesNotContain("\n", sanitized);
        Assert.DoesNotContain("\t", sanitized);
        Assert.Equal("RohanVermaTest   Hostel", sanitized);
    }

    [Fact]
    public async Task SendGuestWelcomeNotificationAsync_SendsExpectedMetaPayloadWithOptionalButtonAndSanitization()
    {
        var handler = new RecordingHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messaging_product":"whatsapp","messages":[{"id":"wamid.test123"}]}""", Encoding.UTF8, "application/json")
            }));

        var opts = new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "test_access_token",
            WelcomeTemplateName = "pg_guest_welcome_onboarding",
            TemplateLanguage = "en"
        };

        var service = new WhatsAppNotificationService(
            new StubHttpClientFactory(handler),
            new TestOptionsMonitor<WhatsAppOptions>(opts),
            NullLogger<WhatsAppNotificationService>.Instance);

        var result = await service.SendGuestWelcomeNotificationAsync(
            guestPhone: "+91 98765-43210",
            guestFullName: "Aarav\nSharma\t",
            propertyName: "Sunrise\r\nPG",
            roomOrBedNumber: "",
            portalTokenOrSlug: "slug-123\n");

        Assert.True(result.Success);
        Assert.False(result.Simulated);
        Assert.Equal("wamid.test123", result.ExternalId);
        Assert.Equal("919876543210", result.NormalizedPhone);

        Assert.Single(handler.Requests);
        var req = handler.Requests[0];
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://graph.facebook.com/v21.0/1456631387541304/messages", req.Url);
        Assert.Equal("Bearer test_access_token", req.AuthHeader);
        Assert.Equal("application/json", req.ContentType);

        using var doc = JsonDocument.Parse(req.Body);
        var root = doc.RootElement;
        Assert.Equal("whatsapp", root.GetProperty("messaging_product").GetString());
        Assert.Equal("919876543210", root.GetProperty("to").GetString());
        Assert.Equal("template", root.GetProperty("type").GetString());

        var template = root.GetProperty("template");
        Assert.Equal("pg_guest_welcome_onboarding", template.GetProperty("name").GetString());
        Assert.Equal("en", template.GetProperty("language").GetProperty("code").GetString());

        var components = template.GetProperty("components");
        Assert.Equal(2, components.GetArrayLength());

        var bodyComp = components[0];
        Assert.Equal("body", bodyComp.GetProperty("type").GetString());
        var bodyParams = bodyComp.GetProperty("parameters");
        Assert.Equal(3, bodyParams.GetArrayLength());
        Assert.Equal("AaravSharma", bodyParams[0].GetProperty("text").GetString());
        Assert.Equal("SunrisePG", bodyParams[1].GetProperty("text").GetString());
        Assert.Equal("Assigned Room", bodyParams[2].GetProperty("text").GetString());

        var btnComp = components[1];
        Assert.Equal("button", btnComp.GetProperty("type").GetString());
        Assert.Equal("url", btnComp.GetProperty("sub_type").GetString());
        Assert.Equal("0", btnComp.GetProperty("index").GetString());
        Assert.Equal("slug-123", btnComp.GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task SendGuestWelcomeNotificationAsync_OmitsButtonComponentWhenNoSlugProvided()
    {
        var handler = new RecordingHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"wamid.nobtn"}]}""", Encoding.UTF8, "application/json")
            }));

        var opts = new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "test_access_token",
            WelcomeTemplateName = "pg_guest_welcome_onboarding",
            TemplateLanguage = "en"
        };

        var service = new WhatsAppNotificationService(
            new StubHttpClientFactory(handler),
            new TestOptionsMonitor<WhatsAppOptions>(opts),
            NullLogger<WhatsAppNotificationService>.Instance);

        var result = await service.SendGuestWelcomeNotificationAsync(
            guestPhone: "9876543210",
            guestFullName: "Priya Nair",
            propertyName: "Lotus PG",
            roomOrBedNumber: "202-B");

        Assert.True(result.Success);
        using var doc = JsonDocument.Parse(handler.Requests[0].Body);
        var components = doc.RootElement.GetProperty("template").GetProperty("components");
        Assert.Equal(1, components.GetArrayLength());
        Assert.Equal("body", components[0].GetProperty("type").GetString());
        Assert.Equal("202-B", components[0].GetProperty("parameters")[2].GetProperty("text").GetString());
    }

    [Fact]
    public async Task OnboardManualAsync_IsNonBlocking_AndReturnsWarningWhenWhatsAppFails()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var tenant = new TestTenantContext { IsAuthenticated = false };

        var tempRoot = Path.Combine(Path.GetTempPath(), $"pgms-wa-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);

        try
        {
            await using var db = new AppDbContext(dbOptions, tenant);
            await db.Database.EnsureCreatedAsync();

            var owner = new User
            {
                FullName = "Owner One",
                Email = "owner@pgtest.local",
                Phone = "+919000000101",
                PasswordHash = "hash",
                Role = UserRole.PgOwner,
                IsActive = true
            };
            db.Users.Add(owner);
            await db.SaveChangesAsync();

            tenant.IsAuthenticated = true;
            tenant.CurrentUserId = owner.Id;
            tenant.EffectiveOwnerId = owner.Id;
            tenant.CurrentRole = UserRole.PgOwner;

            var prop = new PgProperty
            {
                OwnerId = owner.Id,
                PropertyCode = "EMERALD01",
                Name = "Emerald Residency",
                Address = "100 Main Rd",
                City = "Bengaluru",
                PgType = "Co-living"
            };
            db.PgProperties.Add(prop);
            await db.SaveChangesAsync();

            var floor = new Floor { PgOwnerId = owner.Id, PropertyId = prop.Id, Level = 1, Label = "Floor 1" };
            db.Floors.Add(floor);
            await db.SaveChangesAsync();

            var unit = new Unit
            {
                PgOwnerId = owner.Id,
                PropertyId = prop.Id,
                FloorId = floor.Id,
                Type = UnitType.Room,
                Name = "101",
                HasBeds = true,
                SecurityDeposit = 5000m
            };
            db.Units.Add(unit);
            await db.SaveChangesAsync();

            var bed = new Bed
            {
                PgOwnerId = owner.Id,
                PropertyId = prop.Id,
                UnitId = unit.Id,
                BedLabel = "A",
                MonthlyRent = 9000m,
                Status = BedStatus.Vacant
            };
            db.Beds.Add(bed);
            await db.SaveChangesAsync();

            // Simulate Meta API returning 400 Bad Request
            var metaErrorJson = """{"error":{"message":"Invalid parameter","type":"OAuthException","code":100}}""";
            var failingHandler = new RecordingHttpMessageHandler((_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent(metaErrorJson, Encoding.UTF8, "application/json")
                }));

            var waOpts = new WhatsAppOptions
            {
                Provider = "MetaCloud",
                Enabled = true,
                ApiVersion = "v21.0",
                PhoneNumberId = "1456631387541304",
                AccessToken = "token",
                WelcomeTemplateName = "pg_guest_welcome_onboarding",
                TemplateLanguage = "en",
                SimulateWhenDisabled = false
            };

            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = "Test_Signing_Secret_Key_For_Unit_Tests_2026!" })
                .Build();
            var onbOpts = new OnboardingOptions
            {
                FileSigningSecret = "UnitTest_File_Signing_Secret_Key_123456!",
                PrivateStorageRoot = Path.Combine(tempRoot, "private")
            };
            var env = new TestWebHostEnvironment(tempRoot);

            var httpFactory = new StubHttpClientFactory(failingHandler);
            var waOptsMonitor = new TestOptionsMonitor<WhatsAppOptions>(waOpts);
            var metaWa = new MetaWhatsAppService(httpFactory, waOptsMonitor, NullLogger<MetaWhatsAppService>.Instance);
            var waNotif = new WhatsAppNotificationService(httpFactory, waOptsMonitor, NullLogger<WhatsAppNotificationService>.Instance);
            var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
            var cf = new CashfreeService(httpFactory, Options.Create(new CashfreeOptions()), new PropertySecretProtector(new EphemeralDataProtectionProvider()));
            var recorder = new OnlinePaymentRecorder(db, rent, metaWa, NullLogger<OnlinePaymentRecorder>.Instance);

            var svc = new GuestOnboardingService(
                db,
                rent,
                cf,
                metaWa,
                waNotif,
                new PrivateFileStorageService(env, Options.Create(onbOpts), config),
                new PublicPaymentTokenService(env, Options.Create(onbOpts), config),
                recorder,
                waOptsMonitor,
                new TestOptionsMonitor<OnboardingOptions>(onbOpts),
                env,
                config,
                NullLogger<GuestOnboardingService>.Instance);

            var result = await svc.OnboardManualAsync(
                new ManualGuestOnboardingRequest(
                    BedId: bed.Id,
                    FullName: "Vikram Rao",
                    WhatsAppNumber: "9876543210",
                    CheckInDate: DateOnly.FromDateTime(DateTime.UtcNow),
                    AgreedMonthlyRent: 9000m,
                    SecurityDepositAmount: 5000m,
                    InitialPaymentOption: InitialPaymentOption.RentAndDeposit,
                    ManualPaymentMode: OnboardingManualPaymentMode.Cash),
                "http://localhost:3000");

            // Registration must succeed without rolling back
            Assert.NotNull(result.Stay);
            Assert.Equal("Vikram Rao", result.Stay.GuestName);
            Assert.Equal(BedStatus.Occupied, (await db.Beds.AsNoTracking().FirstAsync(b => b.Id == bed.Id)).Status);

            // Warning flag is returned cleanly
            Assert.True(result.WhatsAppNotificationWarning);
            Assert.NotNull(result.WhatsAppWarningMessage);
            Assert.Contains("Meta WhatsApp API error 400", result.WhatsAppWarningMessage);
            Assert.NotNull(result.WhatsAppDispatch);
            Assert.False(result.WhatsAppDispatch!.Success);

            // Failed welcome communication log recorded
            var log = await db.CommunicationLogs.AsNoTracking().FirstOrDefaultAsync(l => l.GuestId == result.Stay.GuestUserId);
            Assert.NotNull(log);
            Assert.Equal(CommunicationType.Welcome, log!.Type);
            Assert.Equal(CommunicationStatus.Failed, log.Status);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task NotificationsController_TestWhatsApp_SupportsDefaultAndIntegrationTestTemplates_AndRequiresManagerOrAdminRole()
    {
        var authAttr = typeof(NotificationsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Single();
        Assert.Equal("SuperAdmin,PgOwner,PgManager", authAttr.Roles);

        var handler = new RecordingHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"wamid.ctrl1"}]}""", Encoding.UTF8, "application/json")
            }));

        var opts = new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "token",
            WelcomeTemplateName = "pg_guest_welcome_onboarding",
            TemplateLanguage = "en"
        };

        var svc = new WhatsAppNotificationService(
            new StubHttpClientFactory(handler),
            new TestOptionsMonitor<WhatsAppOptions>(opts),
            NullLogger<WhatsAppNotificationService>.Instance);
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        await using var db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options,
            new TestTenantContext());

        var ctrl = new NotificationsController(db, new TestTenantContext(), svc, new TestOptionsMonitor<WhatsAppOptions>(opts));

        var res1 = await ctrl.TestWhatsApp(new SendWhatsAppTemplateTestRequest(Phone: "9876543210"), CancellationToken.None);
        var dto1 = Assert.IsType<WhatsAppTestNotificationResultDto>(Assert.IsType<OkObjectResult>(res1.Result).Value);
        Assert.True(dto1.Success);
        Assert.False(dto1.Warning);
        Assert.Equal("pg_guest_welcome_onboarding", dto1.TemplateName);
        Assert.Equal("en", dto1.LanguageCode);

        var res2 = await ctrl.TestWhatsApp(
            new SendWhatsAppTemplateTestRequest(Phone: "9876543210", TemplateName: "3p_direct_integration_test_template", LanguageCode: "en_US"),
            CancellationToken.None);
        var dto2 = Assert.IsType<WhatsAppTestNotificationResultDto>(Assert.IsType<OkObjectResult>(res2.Result).Value);
        Assert.True(dto2.Success);
        Assert.Equal("3p_direct_integration_test_template", dto2.TemplateName);
        Assert.Equal("en_US", dto2.LanguageCode);

        // Second request (3p_direct_integration_test_template) should have no body components by default
        using var doc2 = JsonDocument.Parse(handler.Requests[1].Body);
        Assert.False(doc2.RootElement.GetProperty("template").TryGetProperty("components", out _));
    }

    [Fact]
    public async Task GuestsController_GetGuest_ReturnsCompleteDetails_AndHandlesNullOptionalFields_WithTenantIsolation()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var tenant = new TestTenantContext { IsAuthenticated = false };

        await using var db = new AppDbContext(dbOptions, tenant);
        await db.Database.EnsureCreatedAsync();

        var owner1 = new User { FullName = "Owner 1", Email = "o1@test.local", Phone = "+919000000011", PasswordHash = "h", Role = UserRole.PgOwner, IsActive = true };
        var owner2 = new User { FullName = "Owner 2", Email = "o2@test.local", Phone = "+919000000012", PasswordHash = "h", Role = UserRole.PgOwner, IsActive = true };
        db.Users.AddRange(owner1, owner2);
        await db.SaveChangesAsync();

        var prop = new PgProperty { OwnerId = owner1.Id, PropertyCode = "PROP1", Name = "Horizon PG", Address = "Addr", City = "City", PgType = "Co-living" };
        db.PgProperties.Add(prop);
        await db.SaveChangesAsync();

        var floor = new Floor { PgOwnerId = owner1.Id, PropertyId = prop.Id, Level = 1, Label = "Floor 1" };
        db.Floors.Add(floor);
        await db.SaveChangesAsync();

        var unit = new Unit { PgOwnerId = owner1.Id, PropertyId = prop.Id, FloorId = floor.Id, Type = UnitType.Room, Name = "204", HasBeds = true, SecurityDeposit = 8000m };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        var bed = new Bed { PgOwnerId = owner1.Id, PropertyId = prop.Id, UnitId = unit.Id, BedLabel = "A", MonthlyRent = 7500m, Status = BedStatus.Occupied };
        db.Beds.Add(bed);
        await db.SaveChangesAsync();

        var guest = new User
        {
            FullName = "Ananya Singh",
            Email = null,
            Phone = "9876543210",
            PasswordHash = "h",
            Role = UserRole.Guest,
            ParentOwnerId = owner1.Id,
            PropertyId = prop.Id,
            DateOfBirth = new DateOnly(2000, 5, 14),
            IsActive = true
        };
        db.Users.Add(guest);
        await db.SaveChangesAsync();

        var stay = new GuestStay
        {
            PgOwnerId = owner1.Id,
            PropertyId = prop.Id,
            GuestUserId = guest.Id,
            BedId = bed.Id,
            CheckInDate = new DateOnly(2026, 12, 14),
            AgreedMonthlyRent = 7500m,
            DepositPaid = 8000m,
            Gender = "Female",
            OccupationOrCollege = "Software Engineer",
            PermanentAddress = "Lucknow, UP",
            StayStatus = GuestStayStatus.Active,
            IsActive = true
        };
        db.GuestStays.Add(stay);
        await db.SaveChangesAsync();

        tenant.IsAuthenticated = true;
        tenant.CurrentRole = UserRole.PgOwner;
        tenant.CurrentUserId = owner1.Id;
        tenant.EffectiveOwnerId = owner1.Id;

        var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
        var httpFactory = new StubHttpClientFactory(new RecordingHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
        var waOptsMonitor = new TestOptionsMonitor<WhatsAppOptions>(new WhatsAppOptions { Enabled = false });
        var wa = new MetaWhatsAppService(httpFactory, waOptsMonitor, NullLogger<MetaWhatsAppService>.Instance);
        var waNotif = new WhatsAppNotificationService(httpFactory, waOptsMonitor, NullLogger<WhatsAppNotificationService>.Instance);
        var cf = new CashfreeService(httpFactory, Options.Create(new CashfreeOptions()), new PropertySecretProtector(new EphemeralDataProtectionProvider()));
        var recorder = new OnlinePaymentRecorder(db, rent, wa, NullLogger<OnlinePaymentRecorder>.Instance);
        var paymentService = new OnboardingPaymentService(db, cf, wa, NullLogger<OnboardingPaymentService>.Instance);
        var checkInService = new GuestCheckInService(db, tenant, paymentService, waNotif, NullLogger<GuestCheckInService>.Instance);
        var fileStorage = new PrivateFileStorageService(new TestWebHostEnvironment(Path.GetTempPath()), Options.Create(new OnboardingOptions { FileSigningSecret = "TestSecretKey_12345678901234567890!", PrivateStorageRoot = Path.GetTempPath() }), new ConfigurationBuilder().Build());

        var ctrl = new GuestsController(db, tenant, checkInService, fileStorage);

        var res = await ctrl.GetGuest(guest.Id);
        var dto = Assert.IsType<GuestDetailDto>(Assert.IsType<OkObjectResult>(res.Result).Value);
        Assert.Equal("Ananya Singh", dto.FullName);
        Assert.Equal(string.Empty, dto.Email);
        Assert.Equal("Horizon PG", dto.PropertyName);
        Assert.NotNull(dto.ActiveStay);
        Assert.Equal("204", dto.ActiveStay!.RoomNumber);
        Assert.Equal("A", dto.ActiveStay.BedLabel);
        Assert.Equal("Female", dto.ActiveStay.Gender);
        Assert.Equal("Software Engineer", dto.ActiveStay.OccupationOrCollege);

        // Tenant isolation: Owner 2 cannot view Owner 1's guest
        tenant.CurrentUserId = owner2.Id;
        tenant.EffectiveOwnerId = owner2.Id;
        var forbidRes = await ctrl.GetGuest(guest.Id);
        Assert.IsType<ForbidResult>(forbidRes.Result);
    }

    [Fact]
    public async Task SendGuestWelcomeNotificationAsync_OmitsComponents_WhenWelcomeTemplateIs3pDirectIntegrationTestTemplateOrHelloWorld()
    {
        var handler = new RecordingHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"wamid.3p"}]}""", Encoding.UTF8, "application/json")
            }));

        var opts = new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "test_access_token",
            WelcomeTemplateName = "3p_direct_integration_test_template",
            TemplateLanguage = "en_US"
        };

        var service = new WhatsAppNotificationService(
            new StubHttpClientFactory(handler),
            new TestOptionsMonitor<WhatsAppOptions>(opts),
            NullLogger<WhatsAppNotificationService>.Instance);

        var result = await service.SendGuestWelcomeNotificationAsync(
            guestPhone: "9876543210",
            guestFullName: "Rohan Sharma",
            propertyName: "Prince Paying Guest",
            roomOrBedNumber: "401-B",
            portalTokenOrSlug: "some-slug");

        Assert.True(result.Success);
        Assert.Single(handler.Requests);
        using var doc = JsonDocument.Parse(handler.Requests[0].Body);
        var template = doc.RootElement.GetProperty("template");
        Assert.Equal("3p_direct_integration_test_template", template.GetProperty("name").GetString());
        Assert.Equal("en_US", template.GetProperty("language").GetProperty("code").GetString());
        Assert.False(template.TryGetProperty("components", out _));

        // hello_world also omits components even if body/button parameters are passed
        var helloResult = await service.SendTemplateMessageAsync(
            "9876543210",
            "hello_world",
            languageCode: null,
            bodyParameters: new[] { "ignored" },
            buttonUrlParameter: "ignored");
        Assert.True(helloResult.Success);
        using var helloDoc = JsonDocument.Parse(handler.Requests[1].Body);
        var helloTemplate = helloDoc.RootElement.GetProperty("template");
        Assert.Equal("hello_world", helloTemplate.GetProperty("name").GetString());
        Assert.Equal("en_US", helloTemplate.GetProperty("language").GetProperty("code").GetString());
        Assert.False(helloTemplate.TryGetProperty("components", out _));
    }

    [Fact]
    public async Task OnboardManualAsync_CreatesGuestInvoiceCashfreeOrder_AndKeepsWhatsAppNonBlocking()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var tenant = new TestTenantContext { IsAuthenticated = false };

        await using var db = new AppDbContext(dbOptions, tenant);
        await db.Database.EnsureCreatedAsync();

        var owner = new User { FullName = "Owner CF", Email = "ocf@test.local", Phone = "+919000000021", PasswordHash = "h", Role = UserRole.PgOwner, IsActive = true };
        db.Users.Add(owner);
        await db.SaveChangesAsync();

        var prop = new PgProperty { OwnerId = owner.Id, PropertyCode = "PROPCF", Name = "Emerald PG", Address = "Addr", City = "Bengaluru", PgType = "Co-living" };
        db.PgProperties.Add(prop);
        await db.SaveChangesAsync();

        var floor = new Floor { PgOwnerId = owner.Id, PropertyId = prop.Id, Level = 1, Label = "Floor 1" };
        db.Floors.Add(floor);
        await db.SaveChangesAsync();

        var unit = new Unit { PgOwnerId = owner.Id, PropertyId = prop.Id, FloorId = floor.Id, Type = UnitType.Room, Name = "301", HasBeds = true, SecurityDeposit = 5000m };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        var bed = new Bed { PgOwnerId = owner.Id, PropertyId = prop.Id, UnitId = unit.Id, BedLabel = "1", MonthlyRent = 9000m, Status = BedStatus.Vacant };
        db.Beds.Add(bed);
        await db.SaveChangesAsync();

        tenant.IsAuthenticated = true;
        tenant.CurrentRole = UserRole.PgOwner;
        tenant.CurrentUserId = owner.Id;
        tenant.EffectiveOwnerId = owner.Id;

        var handler = new RecordingHttpMessageHandler((req, _) =>
        {
            var url = req.RequestUri?.ToString() ?? string.Empty;
            if (url.Contains("sandbox.cashfree.com/pg/orders", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"order_id":"INV_1_1700000000_abcd","cf_order_id":"cf_ord_999","payment_session_id":"session_test_12345","order_status":"ACTIVE"}""", Encoding.UTF8, "application/json")
                });
            }

            if (url.Contains("graph.facebook.com", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = new StringContent("""{"error":{"message":"Template paused for review"}}""", Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var httpFactory = new StubHttpClientFactory(handler);
        var waOptsMonitor = new TestOptionsMonitor<WhatsAppOptions>(new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "token",
            WelcomeTemplateName = "3p_direct_integration_test_template",
            TemplateLanguage = "en_US"
        });
        var onboardingOpts = new OnboardingOptions
        {
            FileSigningSecret = "TestSecretKey_12345678901234567890!",
            PrivateStorageRoot = Path.GetTempPath()
        };
        var onboardingOptsMonitor = new TestOptionsMonitor<OnboardingOptions>(onboardingOpts);
        var onboardingOptsWrapper = Options.Create(onboardingOpts);
        var cashfreeOpts = Options.Create(new CashfreeOptions
        {
            Environment = "SANDBOX",
            AppId = "TEST_APP_ID",
            SecretKey = "TEST_SECRET_KEY",
            ApiVersion = "2023-08-01",
            AllowSimulatedOrders = false
        });

        var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
        var cf = new CashfreeService(httpFactory, cashfreeOpts, new PropertySecretProtector(new EphemeralDataProtectionProvider()));
        var wa = new MetaWhatsAppService(httpFactory, waOptsMonitor, NullLogger<MetaWhatsAppService>.Instance);
        var waNotif = new WhatsAppNotificationService(httpFactory, waOptsMonitor, NullLogger<WhatsAppNotificationService>.Instance);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["FRONTEND_URL"] = "http://localhost:3000" }).Build();
        var fileStorage = new PrivateFileStorageService(new TestWebHostEnvironment(Path.GetTempPath()), onboardingOptsWrapper, config);
        var tokenService = new PublicPaymentTokenService(new TestWebHostEnvironment(Path.GetTempPath()), onboardingOptsWrapper, config);
        var recorder = new OnlinePaymentRecorder(db, rent, wa, NullLogger<OnlinePaymentRecorder>.Instance);

        var onboardingSvc = new GuestOnboardingService(
            db, rent, cf, wa, waNotif, fileStorage, tokenService, recorder,
            waOptsMonitor, onboardingOptsMonitor, new TestWebHostEnvironment(Path.GetTempPath()), config,
            NullLogger<GuestOnboardingService>.Instance);

        var result = await onboardingSvc.OnboardManualAsync(
            new ManualGuestOnboardingRequest(
                BedId: bed.Id,
                FullName: "Kiran Rao",
                WhatsAppNumber: "9876543210",
                Email: "kiran@example.com",
                CheckInDate: new DateOnly(2026, 12, 15),
                AgreedMonthlyRent: 9000m,
                SecurityDepositAmount: 5000m,
                InitialPaymentOption: InitialPaymentOption.RentAndDeposit),
            "http://localhost:3000");

        Assert.NotNull(result.InitialInvoice);
        Assert.Equal(InvoiceStatus.Unpaid, result.InitialInvoice!.Status);
        Assert.Equal("session_test_12345", result.InitialInvoice.CashfreePaymentSessionId);
        Assert.NotNull(result.Cashfree);
        Assert.Equal("session_test_12345", result.Cashfree!.PaymentSessionId);
        Assert.NotNull(result.WhatsappStatus);
        Assert.False(result.WhatsappStatus!.Sent);
        Assert.False(string.IsNullOrWhiteSpace(result.WhatsappStatus.Error));

        var savedBed = await db.Beds.SingleAsync(b => b.Id == bed.Id);
        Assert.Equal(BedStatus.Occupied, savedBed.Status);

        var savedInvoice = await db.RentInvoices.SingleAsync(i => i.Id == result.InitialInvoice.Id);
        Assert.Equal("session_test_12345", savedInvoice.CashfreePaymentSessionId);
        Assert.False(string.IsNullOrWhiteSpace(savedInvoice.GatewayOrderId));

        Assert.Contains(handler.Requests, r => r.Url.Contains("sandbox.cashfree.com/pg/orders"));
        var cfReq = handler.Requests.First(r => r.Url.Contains("sandbox.cashfree.com/pg/orders"));
        using var cfDoc = JsonDocument.Parse(cfReq.Body);
        Assert.Contains("http://localhost:3000/payment-status?order_id=", cfDoc.RootElement.GetProperty("order_meta").GetProperty("return_url").GetString());
    }

    [Fact]
    public async Task PaymentsController_And_PublicController_VerifyCashfreeAndServeNumericInvoiceId()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var tenant = new TestTenantContext { IsAuthenticated = false };

        await using var db = new AppDbContext(dbOptions, tenant);
        await db.Database.EnsureCreatedAsync();

        var owner = new User { FullName = "Owner Pay", Email = "op@test.local", Phone = "+919000000031", PasswordHash = "h", Role = UserRole.PgOwner, IsActive = true };
        db.Users.Add(owner);
        await db.SaveChangesAsync();

        var prop = new PgProperty { OwnerId = owner.Id, PropertyCode = "PROPPAY", Name = "Lotus PG", Address = "Addr", City = "Pune", PgType = "Co-living" };
        db.PgProperties.Add(prop);
        await db.SaveChangesAsync();

        var floor = new Floor { PgOwnerId = owner.Id, PropertyId = prop.Id, Level = 1, Label = "Floor 1" };
        db.Floors.Add(floor);
        await db.SaveChangesAsync();

        var unit = new Unit { PgOwnerId = owner.Id, PropertyId = prop.Id, FloorId = floor.Id, Type = UnitType.Room, Name = "102", HasBeds = true, SecurityDeposit = 4000m };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        var bed = new Bed { PgOwnerId = owner.Id, PropertyId = prop.Id, UnitId = unit.Id, BedLabel = "B", MonthlyRent = 8000m, Status = BedStatus.Occupied };
        db.Beds.Add(bed);
        await db.SaveChangesAsync();

        var guest = new User { FullName = "Meera Nair", Email = "meera@test.local", Phone = "919876543211", PasswordHash = "h", Role = UserRole.Guest, ParentOwnerId = owner.Id, PropertyId = prop.Id, IsActive = true };
        db.Users.Add(guest);
        await db.SaveChangesAsync();

        var stay = new GuestStay { PgOwnerId = owner.Id, PropertyId = prop.Id, GuestUserId = guest.Id, BedId = bed.Id, CheckInDate = new DateOnly(2026, 12, 15), AgreedMonthlyRent = 8000m, DepositPaid = 4000m, StayStatus = GuestStayStatus.Active, IsActive = true };
        db.GuestStays.Add(stay);
        await db.SaveChangesAsync();

        var invoice = new RentInvoice
        {
            PgOwnerId = owner.Id,
            PropertyId = prop.Id,
            StayId = stay.Id,
            BillingMonth = "2026-12",
            BaseRent = 8000m,
            OtherCharges = 4000m,
            TotalAmount = 12000m,
            AmountPaid = 0m,
            Status = InvoiceStatus.Unpaid,
            DueDate = new DateOnly(2026, 12, 20),
            GatewayOrderId = "INV_1_1700000001_aa11",
            CashfreePaymentSessionId = "session_public_777"
        };
        db.RentInvoices.Add(invoice);
        await db.SaveChangesAsync();

        var handler = new RecordingHttpMessageHandler((req, _) =>
        {
            var url = req.RequestUri?.ToString() ?? string.Empty;
            if (req.Method == HttpMethod.Get && url.Contains("/pg/orders/INV_1_1700000001_aa11/payments"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""[{"cf_payment_id":"cf_pay_555","payment_status":"SUCCESS","payment_amount":12000,"payment_group":"upi"}]""", Encoding.UTF8, "application/json")
                });
            }

            if (req.Method == HttpMethod.Get && url.Contains("/pg/orders/INV_1_1700000001_aa11"))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"order_id":"INV_1_1700000001_aa11","cf_order_id":"cf_ord_555","order_status":"PAID","order_amount":12000}""", Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
        });

        var httpFactory = new StubHttpClientFactory(handler);
        var waOptsMonitor = new TestOptionsMonitor<WhatsAppOptions>(new WhatsAppOptions { Enabled = false });
        var onboardingOpts = new OnboardingOptions
        {
            FileSigningSecret = "TestSecretKey_12345678901234567890!",
            PrivateStorageRoot = Path.GetTempPath()
        };
        var onboardingOptsMonitor = new TestOptionsMonitor<OnboardingOptions>(onboardingOpts);
        var onboardingOptsWrapper = Options.Create(onboardingOpts);
        var cashfreeOpts = Options.Create(new CashfreeOptions
        {
            Environment = "SANDBOX",
            AppId = "TEST_APP_ID",
            SecretKey = "TEST_SECRET_KEY",
            ApiVersion = "2023-08-01",
            AllowSimulatedOrders = false
        });

        var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
        var cf = new CashfreeService(httpFactory, cashfreeOpts, new PropertySecretProtector(new EphemeralDataProtectionProvider()));
        var wa = new MetaWhatsAppService(httpFactory, waOptsMonitor, NullLogger<MetaWhatsAppService>.Instance);
        var waNotif = new WhatsAppNotificationService(httpFactory, waOptsMonitor, NullLogger<WhatsAppNotificationService>.Instance);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["FRONTEND_URL"] = "http://localhost:3000" }).Build();
        var fileStorage = new PrivateFileStorageService(new TestWebHostEnvironment(Path.GetTempPath()), onboardingOptsWrapper, config);
        var tokenService = new PublicPaymentTokenService(new TestWebHostEnvironment(Path.GetTempPath()), onboardingOptsWrapper, config);
        var recorder = new OnlinePaymentRecorder(db, rent, wa, NullLogger<OnlinePaymentRecorder>.Instance);

        var onboardingSvc = new GuestOnboardingService(
            db, rent, cf, wa, waNotif, fileStorage, tokenService, recorder,
            waOptsMonitor, onboardingOptsMonitor, new TestWebHostEnvironment(Path.GetTempPath()), config,
            NullLogger<GuestOnboardingService>.Instance);

        var publicCtrl = new PublicController(db, onboardingSvc, cf, recorder, tokenService, wa, new TestWebHostEnvironment(Path.GetTempPath()));
        var publicRes = await publicCtrl.GetPublicInvoice(invoice.Id.ToString());
        var publicDto = Assert.IsType<PublicPayInvoiceDto>(Assert.IsType<OkObjectResult>(publicRes.Result).Value);
        Assert.Equal("session_public_777", publicDto.CashfreePaymentSessionId);
        Assert.Equal("sandbox", publicDto.CashfreeEnvironment);

        var paymentsCtrl = new PaymentsController(db, cf, onboardingSvc);
        var verifyRes = await paymentsCtrl.VerifyCashfreeOrderByOrderId("INV_1_1700000001_aa11", invoice.Id);
        var verifyDto = Assert.IsType<CashfreePaymentVerificationDto>(Assert.IsType<OkObjectResult>(verifyRes.Result).Value);
        Assert.Equal("paid", verifyDto.Status);
        Assert.Equal(InvoiceStatus.Paid, verifyDto.InvoiceStatus);
        Assert.Equal("Meera Nair", verifyDto.GuestName);
        Assert.Equal("Lotus PG", verifyDto.PropertyName);
        Assert.Equal("102", verifyDto.RoomNumber);

        var paidInvoice = await db.RentInvoices.IgnoreQueryFilters().SingleAsync(i => i.Id == invoice.Id);
        Assert.Equal(InvoiceStatus.Paid, paidInvoice.Status);
        Assert.Equal(12000m, paidInvoice.AmountPaid);
    }

    [Fact]
    public async Task SendRentPaymentReminderAsync_Sends5ParamsWithEnLanguageAndOptionalButton()
    {
        var handler = new RecordingHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"wamid.rem1"}]}""", Encoding.UTF8, "application/json")
            }));

        var opts = new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "test_access_token",
            RentReminderTemplateName = "pg_rent_payment_reminder",
            TemplateLanguage = "en"
        };

        var service = new WhatsAppNotificationService(
            new StubHttpClientFactory(handler),
            new TestOptionsMonitor<WhatsAppOptions>(opts),
            NullLogger<WhatsAppNotificationService>.Instance);

        var resNoBtn = await service.SendRentPaymentReminderAsync(
            guestPhone: "9876543210",
            guestFullName: "Rohan\nVerma",
            propertyName: "Horizon\tPG",
            dueAmount: 9500.00m,
            billingMonth: "2026-12",
            dueDate: new DateOnly(2026, 12, 20),
            invoiceOrPaymentSlug: null);

        Assert.True(resNoBtn.Success);
        using var doc1 = JsonDocument.Parse(handler.Requests[0].Body);
        var tpl1 = doc1.RootElement.GetProperty("template");
        Assert.Equal("pg_rent_payment_reminder", tpl1.GetProperty("name").GetString());
        Assert.Equal("en", tpl1.GetProperty("language").GetProperty("code").GetString());
        var comps1 = tpl1.GetProperty("components");
        Assert.Equal(1, comps1.GetArrayLength());
        var bodyParams1 = comps1[0].GetProperty("parameters");
        Assert.Equal(5, bodyParams1.GetArrayLength());
        Assert.Equal("RohanVerma", bodyParams1[0].GetProperty("text").GetString());
        Assert.Equal("HorizonPG", bodyParams1[1].GetProperty("text").GetString());
        Assert.Equal("9500", bodyParams1[2].GetProperty("text").GetString());
        Assert.Equal("December 2026", bodyParams1[3].GetProperty("text").GetString());
        Assert.Equal("20 Dec 2026", bodyParams1[4].GetProperty("text").GetString());

        var resWithBtn = await service.SendRentPaymentReminderAsync(
            guestPhone: "9876543210",
            guestFullName: "Rohan Verma",
            propertyName: "Horizon PG",
            dueAmount: 9500.50m,
            billingMonth: "2026-12",
            dueDate: new DateOnly(2026, 12, 20),
            invoiceOrPaymentSlug: "42");

        Assert.True(resWithBtn.Success);
        using var doc2 = JsonDocument.Parse(handler.Requests[1].Body);
        var comps2 = doc2.RootElement.GetProperty("template").GetProperty("components");
        Assert.Equal(2, comps2.GetArrayLength());
        Assert.Equal("9500.5", comps2[0].GetProperty("parameters")[2].GetProperty("text").GetString());
        Assert.Equal("button", comps2[1].GetProperty("type").GetString());
        Assert.Equal("42", comps2[1].GetProperty("parameters")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task InvoicesController_SendRentReminder_And_SendBulkReminders_EnsureCashfreeOrder_AndRecordLastReminderSentAt()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var tenant = new TestTenantContext { IsAuthenticated = false };

        await using var db = new AppDbContext(dbOptions, tenant);
        await db.Database.EnsureCreatedAsync();

        var owner = new User { FullName = "Owner Rem", Email = "orem@test.local", Phone = "+919000000041", PasswordHash = "h", Role = UserRole.PgOwner, IsActive = true };
        db.Users.Add(owner);
        await db.SaveChangesAsync();

        var prop = new PgProperty { OwnerId = owner.Id, PropertyCode = "PROPREM", Name = "Skyline PG", Address = "Addr", City = "Bengaluru", PgType = "Co-living" };
        db.PgProperties.Add(prop);
        await db.SaveChangesAsync();

        var floor = new Floor { PgOwnerId = owner.Id, PropertyId = prop.Id, Level = 1, Label = "Floor 1" };
        db.Floors.Add(floor);
        await db.SaveChangesAsync();

        var unit = new Unit { PgOwnerId = owner.Id, PropertyId = prop.Id, FloorId = floor.Id, Type = UnitType.Room, Name = "204", HasBeds = true, SecurityDeposit = 5000m };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        var bed1 = new Bed { PgOwnerId = owner.Id, PropertyId = prop.Id, UnitId = unit.Id, BedLabel = "A", MonthlyRent = 9500m, Status = BedStatus.Occupied };
        var bed2 = new Bed { PgOwnerId = owner.Id, PropertyId = prop.Id, UnitId = unit.Id, BedLabel = "B", MonthlyRent = 8500m, Status = BedStatus.Occupied };
        db.Beds.AddRange(bed1, bed2);
        await db.SaveChangesAsync();

        var guest1 = new User { FullName = "Siddharth Jain", Email = "sid@test.local", Phone = "9876543210", PasswordHash = "h", Role = UserRole.Guest, ParentOwnerId = owner.Id, PropertyId = prop.Id, IsActive = true };
        var guest2 = new User { FullName = "Neha Kulkarni", Email = "neha@test.local", Phone = "9876543219", PasswordHash = "h", Role = UserRole.Guest, ParentOwnerId = owner.Id, PropertyId = prop.Id, IsActive = true };
        db.Users.AddRange(guest1, guest2);
        await db.SaveChangesAsync();

        var stay1 = new GuestStay { PgOwnerId = owner.Id, PropertyId = prop.Id, GuestUserId = guest1.Id, BedId = bed1.Id, CheckInDate = new DateOnly(2026, 12, 1), AgreedMonthlyRent = 9500m, DepositPaid = 5000m, StayStatus = GuestStayStatus.Active, IsActive = true };
        var stay2 = new GuestStay { PgOwnerId = owner.Id, PropertyId = prop.Id, GuestUserId = guest2.Id, BedId = bed2.Id, CheckInDate = new DateOnly(2026, 12, 1), AgreedMonthlyRent = 8500m, DepositPaid = 5000m, StayStatus = GuestStayStatus.Active, IsActive = true };
        db.GuestStays.AddRange(stay1, stay2);
        await db.SaveChangesAsync();

        var inv1 = new RentInvoice
        {
            PgOwnerId = owner.Id,
            PropertyId = prop.Id,
            StayId = stay1.Id,
            BillingMonth = "2026-12",
            BaseRent = 9500m,
            TotalAmount = 9500m,
            AmountPaid = 0m,
            Status = InvoiceStatus.Unpaid,
            DueDate = new DateOnly(2026, 12, 20)
        };
        var inv2 = new RentInvoice
        {
            PgOwnerId = owner.Id,
            PropertyId = prop.Id,
            StayId = stay2.Id,
            BillingMonth = "2026-12",
            BaseRent = 8500m,
            TotalAmount = 8500m,
            AmountPaid = 0m,
            Status = InvoiceStatus.Overdue,
            DueDate = new DateOnly(2026, 12, 10),
            GatewayOrderId = "INV_2_EXISTING",
            CashfreePaymentSessionId = "session_existing_2"
        };
        var invPaid = new RentInvoice
        {
            PgOwnerId = owner.Id,
            PropertyId = prop.Id,
            StayId = stay1.Id,
            BillingMonth = "2026-11",
            BaseRent = 9500m,
            TotalAmount = 9500m,
            AmountPaid = 9500m,
            Status = InvoiceStatus.Paid,
            DueDate = new DateOnly(2026, 11, 20)
        };
        db.RentInvoices.AddRange(inv1, inv2, invPaid);
        await db.SaveChangesAsync();

        tenant.IsAuthenticated = true;
        tenant.CurrentRole = UserRole.PgOwner;
        tenant.CurrentUserId = owner.Id;
        tenant.EffectiveOwnerId = owner.Id;

        var cfCreateCalls = 0;
        var handler = new RecordingHttpMessageHandler((req, _) =>
        {
            var url = req.RequestUri?.ToString() ?? string.Empty;
            if (url.Contains("sandbox.cashfree.com/pg/orders", StringComparison.OrdinalIgnoreCase))
            {
                cfCreateCalls++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"order_id":"INV_1_1700000099_beef","cf_order_id":"cf_ord_rem1","payment_session_id":"session_rem_1","order_status":"ACTIVE"}""", Encoding.UTF8, "application/json")
                });
            }

            if (url.Contains("graph.facebook.com", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"messages":[{"id":"wamid.rem_ctrl"}]}""", Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var httpFactory = new StubHttpClientFactory(handler);
        var waOptsMonitor = new TestOptionsMonitor<WhatsAppOptions>(new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "token",
            WelcomeTemplateName = "pg_guest_welcome_onboarding",
            RentReminderTemplateName = "pg_rent_payment_reminder",
            TemplateLanguage = "en"
        });
        var cashfreeOpts = Options.Create(new CashfreeOptions
        {
            Environment = "SANDBOX",
            AppId = "TEST_APP_ID",
            SecretKey = "TEST_SECRET_KEY",
            ApiVersion = "2023-08-01",
            AllowSimulatedOrders = false
        });
        var onboardingOpts = new OnboardingOptions
        {
            FileSigningSecret = "TestSecretKey_12345678901234567890!",
            PrivateStorageRoot = Path.GetTempPath()
        };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["FRONTEND_URL"] = "http://localhost:3000" }).Build();
        var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
        var cf = new CashfreeService(httpFactory, cashfreeOpts, new PropertySecretProtector(new EphemeralDataProtectionProvider()));
        var rzp = new RazorpayService(httpFactory, Options.Create(new RazorpayOptions()), new PropertySecretProtector(new EphemeralDataProtectionProvider()));
        var wa = new MetaWhatsAppService(httpFactory, waOptsMonitor, NullLogger<MetaWhatsAppService>.Instance);
        var waNotif = new WhatsAppNotificationService(httpFactory, waOptsMonitor, NullLogger<WhatsAppNotificationService>.Instance);
        var recorder = new OnlinePaymentRecorder(db, rent, wa, NullLogger<OnlinePaymentRecorder>.Instance);
        var fileStorage = new PrivateFileStorageService(new TestWebHostEnvironment(Path.GetTempPath()), Options.Create(onboardingOpts), config);

        var invCtrl = new InvoicesController(
            db, tenant, rent, rzp, cf, recorder, wa, waNotif, waOptsMonitor, fileStorage, config,
            NullLogger<InvoicesController>.Instance);

        var singleRes = await invCtrl.SendRentReminder(inv1.Id, CancellationToken.None);
        var singleDto = Assert.IsType<WhatsAppDispatchResponseDto>(Assert.IsType<OkObjectResult>(singleRes.Result).Value);
        Assert.True(singleDto.Success);
        Assert.NotNull(singleDto.LastReminderSentAt);
        Assert.Equal(1, cfCreateCalls);

        var updatedInv1 = await db.RentInvoices.SingleAsync(i => i.Id == inv1.Id);
        Assert.Equal("session_rem_1", updatedInv1.CashfreePaymentSessionId);
        Assert.False(string.IsNullOrWhiteSpace(updatedInv1.GatewayOrderId));
        Assert.NotNull(updatedInv1.LastReminderSentAt);

        var bulkRes = await invCtrl.SendBulkRentReminders(new BulkRentRemindersRequest(prop.Id), CancellationToken.None);
        var bulkDto = Assert.IsType<BulkRentReminderResultDto>(Assert.IsType<OkObjectResult>(bulkRes.Result).Value);
        Assert.Equal(2, bulkDto.TotalUnpaid);
        Assert.Equal(2, bulkDto.SentCount);
        Assert.Equal(0, bulkDto.FailedCount);
        Assert.Equal(1, cfCreateCalls); // neither inv1 (already populated) nor inv2 needed new Cashfree order
    }

    [Fact]
    public async Task CreateSelfOnboardingInviteAsync_SendsPgGuestWelcomeOnboardingWithButtonToken()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var dbOptions = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var tenant = new TestTenantContext { IsAuthenticated = false };

        await using var db = new AppDbContext(dbOptions, tenant);
        await db.Database.EnsureCreatedAsync();

        var owner = new User { FullName = "Owner Inv", Email = "oinv@test.local", Phone = "+919000000051", PasswordHash = "h", Role = UserRole.PgOwner, IsActive = true };
        db.Users.Add(owner);
        await db.SaveChangesAsync();

        var prop = new PgProperty { OwnerId = owner.Id, PropertyCode = "PROPINV", Name = "Sunrise PG", Address = "Addr", City = "Bengaluru", PgType = "Co-living" };
        db.PgProperties.Add(prop);
        await db.SaveChangesAsync();

        var floor = new Floor { PgOwnerId = owner.Id, PropertyId = prop.Id, Level = 1, Label = "Floor 1" };
        db.Floors.Add(floor);
        await db.SaveChangesAsync();

        var unit = new Unit { PgOwnerId = owner.Id, PropertyId = prop.Id, FloorId = floor.Id, Type = UnitType.Room, Name = "204", HasBeds = true, SecurityDeposit = 5000m };
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        var bed = new Bed { PgOwnerId = owner.Id, PropertyId = prop.Id, UnitId = unit.Id, BedLabel = "A", MonthlyRent = 9500m, Status = BedStatus.Vacant };
        db.Beds.Add(bed);
        await db.SaveChangesAsync();

        tenant.IsAuthenticated = true;
        tenant.CurrentRole = UserRole.PgOwner;
        tenant.CurrentUserId = owner.Id;
        tenant.EffectiveOwnerId = owner.Id;

        var handler = new RecordingHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"messages":[{"id":"wamid.invite1"}]}""", Encoding.UTF8, "application/json")
            }));

        var httpFactory = new StubHttpClientFactory(handler);
        var waOptsMonitor = new TestOptionsMonitor<WhatsAppOptions>(new WhatsAppOptions
        {
            Provider = "MetaCloud",
            Enabled = true,
            ApiVersion = "v21.0",
            PhoneNumberId = "1456631387541304",
            AccessToken = "token",
            WelcomeTemplateName = "pg_guest_welcome_onboarding",
            TemplateLanguage = "en",
            WelcomeTemplateIncludePortalButton = true
        });
        var onboardingOpts = new OnboardingOptions
        {
            FileSigningSecret = "TestSecretKey_12345678901234567890!",
            PrivateStorageRoot = Path.GetTempPath()
        };
        var onboardingOptsWrapper = Options.Create(onboardingOpts);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["FRONTEND_URL"] = "http://localhost:3000" }).Build();

        var rent = new RentCalculationService(db, Options.Create(new BillingOptions()));
        var cf = new CashfreeService(httpFactory, Options.Create(new CashfreeOptions()), new PropertySecretProtector(new EphemeralDataProtectionProvider()));
        var wa = new MetaWhatsAppService(httpFactory, waOptsMonitor, NullLogger<MetaWhatsAppService>.Instance);
        var waNotif = new WhatsAppNotificationService(httpFactory, waOptsMonitor, NullLogger<WhatsAppNotificationService>.Instance);
        var fileStorage = new PrivateFileStorageService(new TestWebHostEnvironment(Path.GetTempPath()), onboardingOptsWrapper, config);
        var tokenService = new PublicPaymentTokenService(new TestWebHostEnvironment(Path.GetTempPath()), onboardingOptsWrapper, config);
        var recorder = new OnlinePaymentRecorder(db, rent, wa, NullLogger<OnlinePaymentRecorder>.Instance);

        var svc = new GuestOnboardingService(
            db, rent, cf, wa, waNotif, fileStorage, tokenService, recorder,
            waOptsMonitor, new TestOptionsMonitor<OnboardingOptions>(onboardingOpts),
            new TestWebHostEnvironment(Path.GetTempPath()), config,
            NullLogger<GuestOnboardingService>.Instance);

        var inviteDto = await svc.CreateSelfOnboardingInviteAsync(
            new CreateGuestOnboardingInviteRequest(
                BedId: bed.Id,
                GuestName: "Rahul",
                WhatsAppNumber: "8416965093",
                CheckInDate: new DateOnly(2026, 12, 16),
                AgreedMonthlyRent: 9500m,
                SecurityDepositAmount: 5000m),
            "http://localhost:3000",
            owner.Id);

        Assert.NotNull(inviteDto.WhatsAppDispatch);
        Assert.True(inviteDto.WhatsAppDispatch!.Success);
        Assert.Equal("MetaCloudApi", inviteDto.WhatsAppDispatch.Provider);

        Assert.Single(handler.Requests);
        using var doc = JsonDocument.Parse(handler.Requests[0].Body);
        var tpl = doc.RootElement.GetProperty("template");
        Assert.Equal("pg_guest_welcome_onboarding", tpl.GetProperty("name").GetString());
        Assert.Equal("en", tpl.GetProperty("language").GetProperty("code").GetString());
        var comps = tpl.GetProperty("components");
        Assert.Equal(2, comps.GetArrayLength());
        Assert.Equal("Rahul", comps[0].GetProperty("parameters")[0].GetProperty("text").GetString());
        Assert.Equal("Sunrise PG", comps[0].GetProperty("parameters")[1].GetProperty("text").GetString());
        Assert.Equal("Room 204 - Bed A", comps[0].GetProperty("parameters")[2].GetProperty("text").GetString());
        Assert.Equal("button", comps[1].GetProperty("type").GetString());
        Assert.Equal("url", comps[1].GetProperty("sub_type").GetString());
        Assert.Equal("0", comps[1].GetProperty("index").GetString());
        var tokenSuffix = inviteDto.OnboardingUrl.Split('/').Last();
        Assert.Equal(tokenSuffix, comps[1].GetProperty("parameters")[0].GetProperty("text").GetString());
    }
}
