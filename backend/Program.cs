using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PgManagement.Api.Data;
using PgManagement.Api.Middleware;
using PgManagement.Api.Services;

var builder = WebApplication.CreateBuilder(args);

var logsDirectory = Path.Combine(builder.Environment.ContentRootPath, "logs");
Directory.CreateDirectory(logsDirectory);
builder.Logging.AddProvider(new FileLoggerProvider(logsDirectory));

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
builder.Services.Configure<WhatsAppOptions>(builder.Configuration.GetSection(WhatsAppOptions.SectionName));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.SectionName));
builder.Services.Configure<NotificationWorkerOptions>(builder.Configuration.GetSection(NotificationWorkerOptions.SectionName));

builder.Services.AddHttpClient("Razorpay");
builder.Services.AddHttpClient("Cashfree");
builder.Services.AddHttpClient("MetaWhatsApp");

builder.Services.AddScoped<TenantContextService>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContextService>());
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IGuestCheckInService, GuestCheckInService>();
builder.Services.AddScoped<IRentCalculationService, RentCalculationService>();
builder.Services.AddScoped<IRazorpayService, RazorpayService>();
builder.Services.AddScoped<ICashfreeService, CashfreeService>();
builder.Services.AddScoped<IOnboardingPaymentService, OnboardingPaymentService>();
builder.Services.AddScoped<IGuestOnboardingService, GuestOnboardingService>();
builder.Services.AddScoped<IOnlinePaymentRecorder, OnlinePaymentRecorder>();
builder.Services.AddScoped<IWhatsAppService, MetaWhatsAppService>();
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddScoped<ICommunicationService, CommunicationService>();

builder.Services.AddHostedService<MonthlyBillingHostedService>();
builder.Services.AddHostedService<DailyNotificationHostedService>();

var connectionString = ResolvePostgresConnectionString(builder.Configuration);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

var jwtSection = builder.Configuration.GetSection("Jwt");
var jwtKey = jwtSection["Key"];
var jwtIssuer = jwtSection["Issuer"];
var jwtAudience = jwtSection["Audience"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException("Jwt:Key must be configured with at least 32 bytes using a secret manager or environment variable.");
}
if (string.IsNullOrWhiteSpace(jwtIssuer) || string.IsNullOrWhiteSpace(jwtAudience))
{
    throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience must both be configured.");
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
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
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
                    .Select(u => new { u.TokenVersion, u.IsActive })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (currentUser is null || !currentUser.IsActive || currentUser.TokenVersion != tokenVersion)
                {
                    context.Fail("Session has been logged out or revoked.");
                }
            }
        };
    });

builder.Services.AddAuthorization();

var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>())
    .Concat((builder.Configuration["FRONTEND_URL"] ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .Select(origin => origin.TrimEnd('/'))
    .Where(origin => !string.IsNullOrWhiteSpace(origin))
    .Distinct(StringComparer.OrdinalIgnoreCase)
    .ToArray();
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
        else if (builder.Environment.IsDevelopment())
        {
            policy.WithOrigins("http://localhost:3000", "http://localhost:5173")
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            throw new InvalidOperationException("Cors:AllowedOrigins or FRONTEND_URL must contain at least one trusted frontend origin outside Development.");
        }
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else
{
    app.UseHttpsRedirection();
}

app.UseCors("DefaultCors");

app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

app.MapControllers();

if (!EF.IsDesignTime)
{
    using var scope = app.Services.CreateScope();
    await DbSeeder.SeedAsync(scope.ServiceProvider);
}

app.Run();

static string ResolvePostgresConnectionString(IConfiguration configuration)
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

        return $"Host={uri.Host};Port={port};Database={database};Username={username};Password={password};SSL Mode=Require;Trust Server Certificate=true";
    }

    return raw;
}
