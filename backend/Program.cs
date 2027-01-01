using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PgManagement.Api.Data;
using PgManagement.Api.Middleware;
using PgManagement.Api.Services;

var builder = WebApplication.CreateBuilder(args);

var renderPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(renderPort) && int.TryParse(renderPort.Trim(), out var parsedPort))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{parsedPort}");
}

if (builder.Environment.IsProduction())
{
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        options.UseUtcTimestamp = true;
    });
}
else
{
    var logsDirectory = Path.Combine(builder.Environment.ContentRootPath, "logs");
    Directory.CreateDirectory(logsDirectory);
    builder.Logging.AddProvider(new FileLoggerProvider(logsDirectory));
}

builder.Configuration.AddJsonFile(
    $"appsettings.{builder.Environment.EnvironmentName}.local.json",
    optional: true,
    reloadOnChange: true);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddOpenApi();

builder.Services.Configure<BillingOptions>(builder.Configuration.GetSection(BillingOptions.SectionName));
builder.Services.Configure<RazorpayOptions>(builder.Configuration.GetSection(RazorpayOptions.SectionName));
builder.Services.Configure<CashfreeOptions>(builder.Configuration.GetSection(CashfreeOptions.SectionName));
builder.Services.PostConfigure<CashfreeOptions>(options =>
{
    var env = builder.Configuration["CASHFREE_ENV"];
    if (!string.IsNullOrWhiteSpace(env))
    {
        options.Environment = env.Trim();
    }

    var appId = builder.Configuration["CASHFREE_APP_ID"];
    if (!string.IsNullOrWhiteSpace(appId))
    {
        options.AppId = appId.Trim();
    }

    var secretKey = builder.Configuration["CASHFREE_SECRET_KEY"];
    if (!string.IsNullOrWhiteSpace(secretKey))
    {
        options.SecretKey = secretKey.Trim();
    }

    var webhookSecret = builder.Configuration["CASHFREE_WEBHOOK_SECRET"];
    if (!string.IsNullOrWhiteSpace(webhookSecret))
    {
        options.WebhookSecret = webhookSecret.Trim();
    }

    var frontendUrl = builder.Configuration["FRONTEND_URL"]?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(frontendUrl))
    {
        var baseUrl = frontendUrl.TrimEnd('/');
        options.ReturnUrl = $"{baseUrl}/payment-status?order_id={{order_id}}";
        options.LinkReturnUrl = $"{baseUrl}/payments/cashfree-link/return?link_id={{link_id}}";
    }
});
builder.Services.Configure<WhatsAppOptions>(builder.Configuration.GetSection(WhatsAppOptions.SectionName));
builder.Services.PostConfigure<WhatsAppOptions>(options =>
{
    var provider = builder.Configuration["WHATSAPP_PROVIDER"];
    if (!string.IsNullOrWhiteSpace(provider))
    {
        options.Provider = provider.Trim();
    }

    if (bool.TryParse(builder.Configuration["WHATSAPP_ENABLED"], out var enabled))
    {
        options.Enabled = enabled;
    }

    var apiVersion = builder.Configuration["WHATSAPP_API_VERSION"];
    if (!string.IsNullOrWhiteSpace(apiVersion))
    {
        options.ApiVersion = apiVersion.Trim();
    }

    var phoneNumberId = builder.Configuration["WHATSAPP_PHONE_NUMBER_ID"];
    if (!string.IsNullOrWhiteSpace(phoneNumberId))
    {
        options.PhoneNumberId = phoneNumberId.Trim();
    }

    var accessToken = builder.Configuration["WHATSAPP_ACCESS_TOKEN"];
    if (!string.IsNullOrWhiteSpace(accessToken))
    {
        options.AccessToken = accessToken.Trim();
    }

    var welcomeTemplate = builder.Configuration["WHATSAPP_WELCOME_TEMPLATE_NAME"];
    if (!string.IsNullOrWhiteSpace(welcomeTemplate))
    {
        options.WelcomeTemplateName = welcomeTemplate.Trim();
    }

    var rentReminderTemplate = builder.Configuration["WHATSAPP_PAYMENT_REMINDER_TEMPLATE_NAME"]
        ?? builder.Configuration["WHATSAPP_RENT_REMINDER_TEMPLATE_NAME"];
    if (!string.IsNullOrWhiteSpace(rentReminderTemplate))
    {
        options.RentReminderTemplateName = rentReminderTemplate.Trim();
    }

    var templateLanguage = builder.Configuration["WHATSAPP_TEMPLATE_LANGUAGE"];
    if (!string.IsNullOrWhiteSpace(templateLanguage))
    {
        options.TemplateLanguage = templateLanguage.Trim();
    }

    if (bool.TryParse(builder.Configuration["WHATSAPP_WELCOME_INCLUDE_BUTTON"], out var welcomeBtn))
    {
        options.WelcomeTemplateIncludePortalButton = welcomeBtn;
    }

    if (bool.TryParse(builder.Configuration["WHATSAPP_PAYMENT_REMINDER_INCLUDE_BUTTON"], out var reminderBtn))
    {
        options.PaymentReminderTemplateIncludePortalButton = reminderBtn;
    }
});
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.Configure<NotificationWorkerOptions>(builder.Configuration.GetSection(NotificationWorkerOptions.SectionName));
builder.Services.Configure<OnboardingOptions>(builder.Configuration.GetSection(OnboardingOptions.SectionName));

builder.Services.AddHttpClient("Razorpay");
builder.Services.AddHttpClient("Cashfree");
builder.Services.AddHttpClient("MetaWhatsApp");

builder.Services.AddScoped<TenantContextService>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContextService>());
builder.Services.AddScoped<IPropertySetupService, PropertySetupService>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IGuestCheckInService, GuestCheckInService>();
builder.Services.AddScoped<IRentCalculationService, RentCalculationService>();
builder.Services.AddScoped<IRazorpayService, RazorpayService>();
builder.Services.AddScoped<ICashfreeService, CashfreeService>();
builder.Services.AddScoped<IOnboardingPaymentService, OnboardingPaymentService>();
builder.Services.AddSingleton<IPrivateFileStorageService, PrivateFileStorageService>();
builder.Services.AddSingleton<IPublicPaymentTokenService, PublicPaymentTokenService>();
builder.Services.AddSingleton<IInvoicePdfService, InvoicePdfService>();
builder.Services.AddScoped<IInvoiceReceiptService, InvoiceReceiptService>();

var configuredDpKeyPath = builder.Configuration["DataProtection:KeyPath"];
var effectiveDpKeyPath = !string.IsNullOrWhiteSpace(configuredDpKeyPath)
    ? Path.GetFullPath(Path.IsPathRooted(configuredDpKeyPath)
        ? configuredDpKeyPath
        : Path.Combine(builder.Environment.ContentRootPath, configuredDpKeyPath))
    : Path.Combine(builder.Environment.ContentRootPath, "App_Data", "dp-keys");

var dpBuilder = builder.Services.AddDataProtection()
    .SetApplicationName("PgManagement.Api");
if (!EF.IsDesignTime)
{
    Directory.CreateDirectory(effectiveDpKeyPath);
    dpBuilder.PersistKeysToFileSystem(new DirectoryInfo(effectiveDpKeyPath));
}
builder.Services.AddSingleton<IPropertySecretProtector, PropertySecretProtector>();
builder.Services.AddScoped<IGuestOnboardingService, GuestOnboardingService>();
builder.Services.AddScoped<IOnlinePaymentRecorder, OnlinePaymentRecorder>();
builder.Services.AddScoped<IWhatsAppService, MetaWhatsAppService>();
builder.Services.AddScoped<IWhatsAppNotificationService, WhatsAppNotificationService>();
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddScoped<ICommunicationService, CommunicationService>();

builder.Services.AddHostedService<MonthlyBillingHostedService>();
builder.Services.AddHostedService<DailyNotificationHostedService>();
builder.Services.AddHostedService<OnboardingHoldExpiryHostedService>();

var connectionString = ResolvePostgresConnectionString(builder.Configuration, builder.Environment);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"];
if (string.IsNullOrWhiteSpace(jwtKey))
{
    if (!EF.IsDesignTime)
    {
        throw new InvalidOperationException("Jwt:Key is missing from configuration.");
    }
    jwtKey = "DesignTime_Placeholder_JwtSigningKey_DoNotUseInRuntime_2026!";
}

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidAudience = jwtSection["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name,
            ClockSkew = TimeSpan.Zero
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userIdRaw = context.Principal?.FindFirstValue("UserId")
                    ?? context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var tvRaw = context.Principal?.FindFirstValue("tv");

                if (!int.TryParse(userIdRaw, out var userId) ||
                    !int.TryParse(tvRaw, out var tokenVersion))
                {
                    context.Fail("Session has been logged out or revoked.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var currentUser = await db.Users
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.TokenVersion, u.IsActive, u.LastActivityAtUtc })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (currentUser is null || !currentUser.IsActive || currentUser.TokenVersion != tokenVersion)
                {
                    context.Fail("Session has been logged out or revoked.");
                    return;
                }

                var utcNow = DateTime.UtcNow;
                if (currentUser.LastActivityAtUtc.HasValue &&
                    utcNow - currentUser.LastActivityAtUtc.Value > TimeSpan.FromMinutes(10))
                {
                    context.Fail("Session expired due to 10 minutes of inactivity.");
                    return;
                }

                if (!currentUser.LastActivityAtUtc.HasValue ||
                    utcNow - currentUser.LastActivityAtUtc.Value > TimeSpan.FromSeconds(30))
                {
                    await db.Users
                        .IgnoreQueryFilters()
                        .Where(u => u.Id == userId)
                        .ExecuteUpdateAsync(
                            s => s.SetProperty(u => u.LastActivityAtUtc, utcNow),
                            context.HttpContext.RequestAborted);
                }
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddProblemDetails();
builder.Services.AddHealthChecks()
    .AddCheck<PostgresHealthCheck>("postgres");

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/problem+json";
        await context.HttpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Type = "https://tools.ietf.org/html/rfc6585#section-4",
            Title = "Too Many Requests",
            Status = StatusCodes.Status429TooManyRequests,
            Detail = "Rate limit exceeded. Please wait a minute before retrying.",
            Instance = context.HttpContext.Request.Path
        }, cancellationToken);
    };

    options.AddPolicy("AuthStrict", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var partitionKey = $"{ip}:{httpContext.Request.Path}";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });

    options.AddPolicy("PublicPay", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var partitionKey = $"{ip}:{httpContext.Request.Path}";
        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0
            });
    });
});

var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
    .Concat((builder.Configuration["FRONTEND_URL"] ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .Select(origin => origin.TrimEnd('/'))
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();

if (builder.Environment.IsProduction() && allowedOrigins.Length == 0 && !EF.IsDesignTime)
{
    throw new InvalidOperationException(
        "CORS origins must be configured in Production via FRONTEND_URL or Cors:AllowedOrigins.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultCors", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.AllowAnyOrigin()
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        }
    });
});

var app = builder.Build();

app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseExceptionHandler(exceptionApp =>
    {
        exceptionApp.Run(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1",
                Title = "An unexpected error occurred.",
                Status = StatusCodes.Status500InternalServerError,
                Instance = context.Request.Path
            });
        });
    });
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseRouting();
app.UseCors("DefaultCors");
app.UseRateLimiter();

app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready");
app.MapControllers();

if (!EF.IsDesignTime)
{
    _ = app.Services.GetRequiredService<IPrivateFileStorageService>();
    _ = app.Services.GetRequiredService<IPublicPaymentTokenService>();

    try
    {
        using var scope = app.Services.CreateScope();
        await DbSeeder.SeedAsync(scope.ServiceProvider);
    }
    catch (Exception ex)
    {
        app.Logger.LogCritical(ex, "Fatal error during database migration/seeding on startup.");
        throw;
    }
}

app.Run();

static string ResolvePostgresConnectionString(IConfiguration configuration, IHostEnvironment environment)
{
    var raw = configuration["DATABASE_URL"];
    if (string.IsNullOrWhiteSpace(raw))
    {
        raw = configuration.GetConnectionString("DefaultConnection");
    }

    if (string.IsNullOrWhiteSpace(raw))
    {
        throw new InvalidOperationException(
            "PostgreSQL connection string is missing. Set ConnectionStrings__DefaultConnection or DATABASE_URL.");
    }

    if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
        raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
    {
        var uri = new Uri(raw);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');
        var port = uri.Port > 0 ? uri.Port : 5432;

        var trustServerCertificate =
            ParseOptionalBool(configuration["Database:TrustServerCertificate"]) ??
            ParseOptionalBool(configuration["PG_TRUST_SERVER_CERTIFICATE"]) ??
            !environment.IsProduction();

        var csb = new Npgsql.NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = port,
            Database = database,
            Username = username,
            Password = password,
            SslMode = Npgsql.SslMode.Require
        };

        return trustServerCertificate
            ? $"{csb.ConnectionString};Trust Server Certificate=true"
            : csb.ConnectionString;
    }

    return raw;
}

static bool? ParseOptionalBool(string? value) =>
    bool.TryParse(value?.Trim(), out var parsed) ? parsed : null;
