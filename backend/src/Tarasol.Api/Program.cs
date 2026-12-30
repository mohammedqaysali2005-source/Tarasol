using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Formatting.Compact;
using Tarasol.Api.Health;
using Tarasol.Api.Hubs;
using Tarasol.Api.Middleware;
using Tarasol.Api.Security;
using Tarasol.Api.Services;
using Tarasol.Application;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Infrastructure;
using Tarasol.Infrastructure.Logging;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithMachineName()
        .Enrich.With<SensitiveDataRedactingEnricher>()
        .WriteTo.Console()
        .WriteTo.File(
            formatter: new RedactingCompactJsonFormatter(),
            path: "logs/tarasol-.log",
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 30);
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, HttpCurrentUserService>();
builder.Services.AddSingleton<SignalRConnectionRegistry>();
builder.Services.AddSingleton<INotificationBroadcaster, SignalRNotificationBroadcaster>();
builder.Services.AddApplicationServices();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new()
    {
        Title = "Tarasol API",
        Version = "v1",
        Description = "منظومة تراسل للمراسلات الإدارية والأرشفة الإلكترونية — نظام تراسل للمراسلات الإدارية"
    });
    options.CustomSchemaIds(type => type.DeclaringType is not null
        ? $"{type.DeclaringType.Name}_{type.Name}"
        : type.Name);
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "أدخل رمز JWT: Bearer {token}"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});
builder.Services.AddSignalR();

builder.Services.AddInfrastructureServices(builder.Configuration);

builder.Services.AddSingleton<Microsoft.Extensions.Options.IValidateOptions<ProductionSecurityCheckOptions>>(sp =>
    new ProductionSecurityOptionsValidator(
        sp.GetRequiredService<IConfiguration>(),
        sp.GetRequiredService<IHostEnvironment>()));
builder.Services.AddOptions<ProductionSecurityCheckOptions>().ValidateOnStart();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<Microsoft.Extensions.Options.IOptions<JwtSettings>>((options, jwtOpts) =>
    {
        var settings = jwtOpts.Value;
        if (string.IsNullOrWhiteSpace(settings.SigningKey) || Encoding.UTF8.GetByteCount(settings.SigningKey) < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be configured and at least 32 bytes long.");
        }

        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(15),
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, TarasolAuthorizationPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["http://localhost:3000", "http://localhost:5173"];
builder.Services.AddCors(options =>
{
    options.AddPolicy("AdminPortalCors", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders(
                "X-Tarasol-Original-Sha256",
                "X-Tarasol-Delivered-Sha256",
                "X-Tarasol-Trace-Event",
                "X-Tarasol-Forensic-Code",
                "Content-Disposition")
            .AllowCredentials();
    });
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Server=(localdb)\\MSSQLLocalDB;Database=TarasolDb;Trusted_Connection=True;TrustServerCertificate=True;";

var isTestingEnv = builder.Environment.IsEnvironment("IntegrationTesting");
var loginPermit = builder.Configuration.GetValue<int?>("RateLimiting:LoginPerMinute") ?? (isTestingEnv ? 500 : 15);
var refreshPermit = builder.Configuration.GetValue<int?>("RateLimiting:RefreshPerMinute") ?? (isTestingEnv ? 500 : 30);
var setupPermit = builder.Configuration.GetValue<int?>("RateLimiting:SetupPerMinute") ?? (isTestingEnv ? 100 : 5);
var verifyPermit = builder.Configuration.GetValue<int?>("RateLimiting:VerifyPerMinute") ?? (isTestingEnv ? 500 : 20);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.ContentType = "application/problem+json; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            """{"status":429,"title":"طلبات كثيرة جداً","detail":"تم تجاوز الحد المسموح من الطلبات. يرجى الانتظار قليلاً والمحاولة مجدداً.","ruleCode":"RATE_LIMIT_EXCEEDED"}""",
            token);
    };

    static string PartitionByIp(HttpContext ctx)
        => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    options.AddPolicy("auth-login", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(PartitionByIp(ctx), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, loginPermit),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy("auth-refresh", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(PartitionByIp(ctx), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, refreshPermit),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy("setup-init", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(PartitionByIp(ctx), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, setupPermit),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy("sig-verify", ctx =>
        RateLimitPartition.GetFixedWindowLimiter(PartitionByIp(ctx), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, verifyPermit),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

builder.Services.AddHealthChecks()
    .AddSqlServer(connectionString, name: "sqlserver")
    .AddCheck<FileVaultHealthCheck>("filevault");

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Loopback (127.0.0.1 / ::1) is trusted by default for local IIS URL Rewrite / ARR reverse proxy.
    var extraProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>();
    if (extraProxies is { Length: > 0 })
    {
        foreach (var proxy in extraProxies)
        {
            if (System.Net.IPAddress.TryParse(proxy, out var ip))
            {
                options.KnownProxies.Add(ip);
            }
        }
    }
});

var app = builder.Build();

var seedDemoRequested = args.Contains("--seed-demo", StringComparer.OrdinalIgnoreCase);
var seedRequested = args.Contains("--seed", StringComparer.OrdinalIgnoreCase) || seedDemoRequested;

if (seedDemoRequested && !app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("IntegrationTesting"))
{
    throw new InvalidOperationException("The --seed-demo switch is strictly forbidden outside Development/IntegrationTesting environments.");
}

if (seedRequested || app.Configuration.GetValue<bool>("Database:AutoInitializeOnStartup"))
{
    using var scope = app.Services.CreateScope();
    await SqlDatabaseBootstrap.EnsureDatabaseInitializedAsync(
        scope.ServiceProvider,
        seedDemoData: seedDemoRequested);
    if (seedRequested)
    {
        return;
    }
}

app.Use((context, next) =>
{
    // IIS ARR sets X-ARR-SSL for terminated HTTPS connections without setting X-Forwarded-Proto by default.
    // Promote X-ARR-SSL -> X-Forwarded-Proto strictly for loopback requests so UseForwardedHeaders sets Request.IsHttps.
    if (!context.Request.Headers.ContainsKey("X-Forwarded-Proto") &&
        context.Request.Headers.ContainsKey("X-ARR-SSL") &&
        context.Connection.RemoteIpAddress is { } remoteIp &&
        System.Net.IPAddress.IsLoopback(remoteIp))
    {
        context.Request.Headers["X-Forwarded-Proto"] = "https";
    }
    return next();
});
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseCors("AdminPortalCors");
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseMiddleware<SessionValidationMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHub<NotificationsHub>("/hubs/notifications");
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = FileVaultHealthCheck.WriteJsonHealthResponseAsync
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    ResponseWriter = FileVaultHealthCheck.WriteJsonHealthResponseAsync
});

if (args.Contains("--export-openapi", StringComparer.OrdinalIgnoreCase))
{
    var idx = Array.FindIndex(args, a => string.Equals(a, "--export-openapi", StringComparison.OrdinalIgnoreCase));
    var outPath = idx >= 0 && idx + 1 < args.Length
        ? args[idx + 1]
        : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "contracts", "openapi.json"));
    var swaggerProvider = app.Services.GetRequiredService<Swashbuckle.AspNetCore.Swagger.ISwaggerProvider>();
    var doc = swaggerProvider.GetSwagger("v1");
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
    using var sw = new StreamWriter(outPath, false, System.Text.Encoding.UTF8);
    var jsonWriter = new Microsoft.OpenApi.Writers.OpenApiJsonWriter(sw);
    doc.SerializeAsV3(jsonWriter);
    return;
}

app.Run();

public sealed class ProductionSecurityCheckOptions { }

public sealed class ProductionSecurityOptionsValidator : Microsoft.Extensions.Options.IValidateOptions<ProductionSecurityCheckOptions>
{
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;

    public ProductionSecurityOptionsValidator(IConfiguration configuration, IHostEnvironment environment)
    {
        _configuration = configuration;
        _environment = environment;
    }

    public Microsoft.Extensions.Options.ValidateOptionsResult Validate(string? name, ProductionSecurityCheckOptions options)
    {
        if (_environment.IsDevelopment() || _environment.IsEnvironment("IntegrationTesting"))
        {
            return Microsoft.Extensions.Options.ValidateOptionsResult.Success;
        }

        var errors = new List<string>();
        var jwtKey = _configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
        {
            errors.Add("Jwt:SigningKey must be configured (>= 32 bytes) in non-development environments.");
        }

        var vaultKey = _configuration["Vault:MasterKeyBase64"];
        if (string.IsNullOrWhiteSpace(vaultKey))
        {
            errors.Add("Vault:MasterKeyBase64 (32-byte Base64 AES key) must be configured in non-development environments.");
        }
        else
        {
            try
            {
                if (Convert.FromBase64String(vaultKey).Length != 32)
                {
                    errors.Add("Vault:MasterKeyBase64 must decode to exactly 32 bytes.");
                }
            }
            catch (FormatException)
            {
                errors.Add("Vault:MasterKeyBase64 must be a valid Base64 string.");
            }
        }

        var qrSecret = _configuration["Security:QrHmacSecret"];
        if (string.IsNullOrWhiteSpace(qrSecret))
        {
            errors.Add("Security:QrHmacSecret must be configured in non-development environments.");
        }

        return errors.Count > 0
            ? Microsoft.Extensions.Options.ValidateOptionsResult.Fail(errors)
            : Microsoft.Extensions.Options.ValidateOptionsResult.Success;
    }
}

public partial class Program;
