using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/setup")]
public sealed class SetupController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IServerClock _clock;
    private readonly IHijriClockService _hijriClock;
    private readonly TarasolDbSeeder _coreSeeder;
    private readonly DemoDataSeeder _demoSeeder;
    private readonly IFiscalSequenceManager _sequenceManager;

    public SetupController(
        TarasolDbContext db,
        IPasswordHasher passwordHasher,
        IServerClock clock,
        IHijriClockService hijriClock,
        TarasolDbSeeder coreSeeder,
        DemoDataSeeder demoSeeder,
        IFiscalSequenceManager sequenceManager)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _clock = clock;
        _hijriClock = hijriClock;
        _coreSeeder = coreSeeder;
        _demoSeeder = demoSeeder;
        _sequenceManager = sequenceManager;
    }

    public sealed record SetupStatusDto(
        bool IsInitialized,
        short CurrentHijriYear,
        string TodayHijriDate,
        DateTimeOffset ServerUtcNow,
        string AuthorityNameAr);

    public sealed record InitializeSystemRequest(
        string AuthorityNameAr,
        string? AuthorityShortNameAr,
        string? CountryAr,
        string? LogoBase64,
        string? DepartmentCode,
        string DepartmentNameAr,
        string AdminFullNameAr,
        string AdminEmployeeNumber,
        string AdminUsername,
        string AdminPassword,
        string? JobTitleAr = "مدير تقنية المعلومات وأمن النظام",
        bool InstallStarterTemplates = true);

    public sealed record InitializeSystemResponse(
        bool Initialized,
        Guid AdminUserId,
        string Username,
        short ActiveHijriYear);

    [HttpGet("status")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(SetupStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SetupStatusDto>> GetStatus(CancellationToken cancellationToken)
    {
        var isInitialized = await _db.Users.AsNoTracking().AnyAsync(cancellationToken);
        var (activeYear, todayHijri, nowOffset, _) = await _hijriClock.GetCalendarContextAsync(cancellationToken);
        var authName = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "Authority.NameAr")
            .Select(s => s.Value)
            .FirstOrDefaultAsync(cancellationToken) ?? "منظومة تراسل";

        return Ok(new SetupStatusDto(isInitialized, activeYear, todayHijri, nowOffset, authName));
    }

    [HttpPost("initialize")]
    [AllowAnonymous]
    [EnableRateLimiting("setup-init")]
    [ProducesResponseType(typeof(InitializeSystemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<InitializeSystemResponse>> Initialize(
        [FromBody] InitializeSystemRequest req,
        CancellationToken cancellationToken)
    {
        if (await _db.Users.AsNoTracking().AnyAsync(cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://tarasol.local/errors/SYSTEM_ALREADY_INITIALIZED",
                Title = "النظام مهيأ مسبقاً",
                Status = StatusCodes.Status409Conflict,
                Detail = "تعذر تشغيل معالج التأسيس الأول لأن النظام يحتوي بالفعل على حساب مسؤول."
            });
        }

        if (string.IsNullOrWhiteSpace(req.AuthorityNameAr) || req.AuthorityNameAr.Trim().Length > 200)
        {
            throw new DomainRuleException("BR-SETUP-LEN", "اسم الجهة مطلوب ويجب أن لا يتجاوز 200 حرف.");
        }
        if ((req.AuthorityShortNameAr?.Trim().Length ?? 0) > 80 || (req.CountryAr?.Trim().Length ?? 0) > 100)
        {
            throw new DomainRuleException("BR-SETUP-LEN", "الاسم المختصر أو اسم الدولة يتجاوز الحد الأقصى المسموح.");
        }
        if (string.IsNullOrWhiteSpace(req.DepartmentNameAr) || req.DepartmentNameAr.Trim().Length > 150 || (req.DepartmentCode?.Trim().Length ?? 0) > 40)
        {
            throw new DomainRuleException("BR-SETUP-LEN", "بيانات الإدارة غير صالحة أو تتجاوز الحد الأقصى للطول.");
        }
        if (string.IsNullOrWhiteSpace(req.AdminFullNameAr) || req.AdminFullNameAr.Trim().Length > 150 ||
            string.IsNullOrWhiteSpace(req.AdminEmployeeNumber) || req.AdminEmployeeNumber.Trim().Length > 40 ||
            (req.JobTitleAr?.Trim().Length ?? 0) > 120)
        {
            throw new DomainRuleException("BR-SETUP-LEN", "بيانات الموظف المسؤول غير صالحة أو تتجاوز الحد الأقصى للطول.");
        }
        if (string.IsNullOrWhiteSpace(req.AdminUsername) || req.AdminUsername.Trim().Length > 80)
        {
            throw new DomainRuleException("BR-SETUP-USER", "اسم المستخدم غير صالح (يجب أن لا يتجاوز 80 حرفاً).");
        }
        if (req.AdminUsername.Trim().All(char.IsDigit))
        {
            throw new DomainRuleException("BR-SETUP-USER-NUMERIC", "لا يمكن أن يتكون اسم مستخدم المسؤول من أرقام فقط؛ أضف حرفاً واحداً على الأقل.");
        }

        PasswordComplexityPolicy.EnsureValid(req.AdminPassword, PasswordComplexityPolicy.DefaultMinLength);

        string? validatedLogoBase64 = null;
        if (!string.IsNullOrWhiteSpace(req.LogoBase64))
        {
            validatedLogoBase64 = ValidateSetupLogoBase64(req.LogoBase64.Trim());
        }

        // Ensure Core Bootstrap (30 Permissions, 28 ReportDefinitions, ItSystemAdmin Role, Current Year & Sequences)
        await _coreSeeder.SeedAsync(cancellationToken);

        var utcNow = _clock.UtcNow.UtcDateTime;
        var activeYear = await _db.FiscalHijriYears
            .AsNoTracking()
            .Where(y => y.IsActive && !y.IsClosed)
            .Select(y => y.HijriYear)
            .FirstOrDefaultAsync(cancellationToken);
        await _sequenceManager.EnsureYearSequencesAsync(activeYear, cancellationToken);

        Guid createdAdminId = Guid.Empty;
        string createdUsername = string.Empty;

        try
        {
            var strategy = _db.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                _db.ChangeTracker.Clear();
                await using var tx = await _db.Database.BeginTransactionAsync(cancellationToken);

                if (await _db.Users.AnyAsync(cancellationToken))
                {
                    throw new DomainRuleException("SYSTEM_ALREADY_INITIALIZED", "تمت تهيئة النظام بالفعل في طلب متزامن.");
                }

            await UpsertSettingAsync("Authority.NameAr", "Branding", req.AuthorityNameAr.Trim(), utcNow, cancellationToken);
            var shortName = string.IsNullOrWhiteSpace(req.AuthorityShortNameAr) ? "تراسل" : req.AuthorityShortNameAr.Trim();
            var country = string.IsNullOrWhiteSpace(req.CountryAr) ? "منظومة الإدارة الإلكترونية" : req.CountryAr.Trim();
            await UpsertSettingAsync("Authority.ShortNameAr", "Branding", shortName, utcNow, cancellationToken);
            await UpsertSettingAsync("Authority.CountryAr", "Branding", country, utcNow, cancellationToken);

            var branding = await _db.AuthorityBrandings.FirstOrDefaultAsync(b => b.Code == "DEFAULT", cancellationToken);
            if (branding is null)
            {
                branding = new Domain.Entities.Config.AuthorityBranding(
                    country,
                    req.AuthorityNameAr.Trim(),
                    shortName,
                    "الإدارة العامة للشؤون الإدارية",
                    utcNow,
                    null);
                _db.AuthorityBrandings.Add(branding);
            }
            else
            {
                branding.UpdateDetails(
                    country,
                    branding.MinistryHeaderLineAr,
                    req.AuthorityNameAr.Trim(),
                    shortName,
                    branding.SubUnitHeaderAr,
                    branding.CountryHeaderEn,
                    branding.MinistryHeaderEn,
                    branding.AuthorityNameEn,
                    branding.LeftHeaderTemplateAr,
                    branding.FooterAddressLineAr,
                    branding.FooterContactLineAr,
                    branding.WatermarkPatternTemplate,
                    branding.PrimaryColorHex,
                    branding.DeepColorHex,
                    branding.AccentGoldHex,
                    branding.LogoHeightMm,
                    branding.WatermarkLogoOpacity,
                    branding.ShowWatermarkLogo,
                    branding.ShowEmblemInLetterhead,
                    branding.ShowDividerLine,
                    utcNow,
                    null);
            }

            var brandingJson = JsonSerializer.Serialize(new
            {
                officialNameAr = req.AuthorityNameAr.Trim(),
                shortNameAr = shortName,
                countryAr = country,
                headerSubtitleAr = "منظومة المراسلات الإدارية والأرشفة الإلكترونية",
                footerAr = $"وثيقة رسمية صادرة من {req.AuthorityNameAr.Trim()}"
            });
            await UpsertSettingAsync("AuthorityBranding", "Branding", brandingJson, utcNow, cancellationToken);

            // M8-B05: persist uploaded setup logo onto unified AppData\Vault\_branding path (avoiding SystemSettings 2000-char truncation)
            if (!string.IsNullOrWhiteSpace(validatedLogoBase64))
            {
                var commaIdx = validatedLogoBase64.IndexOf(',');
                var headerPart = commaIdx > 0 ? validatedLogoBase64[..commaIdx] : string.Empty;
                var b64Part = commaIdx > 0 ? validatedLogoBase64[(commaIdx + 1)..] : validatedLogoBase64;
                var isSvg = headerPart.Contains("svg", StringComparison.OrdinalIgnoreCase);
                var ext = isSvg ? ".svg" : ".png";
                var mime = isSvg ? "image/svg+xml" : "image/png";
                var logoBytes = Convert.FromBase64String(b64Part);
                var configuredVault = HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Vault:RootPath"];
                var vaultRoot = string.IsNullOrWhiteSpace(configuredVault)
                    ? Path.Combine(AppContext.BaseDirectory, "AppData", "Vault")
                    : Path.GetFullPath(configuredVault);
                var brandingDir = Path.Combine(vaultRoot, "_branding");
                Directory.CreateDirectory(brandingDir);
                var logoPath = Path.Combine(brandingDir, $"authority-logo-{Guid.NewGuid():N}{ext}");
                await System.IO.File.WriteAllBytesAsync(logoPath, logoBytes, cancellationToken);
                var etag = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(logoBytes))[..16];
                branding.SetCustomLogo(logoPath, mime, etag, utcNow, null);
            }

            var adminRole = await _db.RoleTemplates.FirstAsync(r => r.Code == RoleCodes.ItSystemAdmin, cancellationToken);

            var depCode = string.IsNullOrWhiteSpace(req.DepartmentCode) ? "DEP-IT" : req.DepartmentCode.Trim().ToUpperInvariant();
            var dept = new Department(depCode, req.DepartmentNameAr.Trim(), null, 1, utcNow);
            _db.Departments.Add(dept);
            await _db.SaveChangesAsync(cancellationToken);

            var sec = new Section(dept.Id, $"{depCode}-01", "أمن المعلومات وإدارة النظام", 1, utcNow);
            _db.Sections.Add(sec);
            await _db.SaveChangesAsync(cancellationToken);

            var emp = new Employee(
                req.AdminEmployeeNumber,
                req.AdminFullNameAr,
                string.IsNullOrWhiteSpace(req.JobTitleAr) ? "مدير تقنية المعلومات" : req.JobTitleAr.Trim(),
                dept.Id,
                sec.Id,
                null,
                null,
                utcNow);
            _db.Employees.Add(emp);
            await _db.SaveChangesAsync(cancellationToken);

            var (hash, salt) = _passwordHasher.HashPassword(req.AdminPassword);
            var user = new User(
                emp.Id,
                req.AdminUsername,
                hash,
                salt,
                adminRole.Id,
                RlsScopeLevel.AuthorityWide,
                SecrecyLevel.TopSecret,
                isAdminAppAllowed: true,
                mustChangePassword: false,
                excludeFromInboxes: true,
                utcNow);
            _db.Users.Add(user);
            await _db.SaveChangesAsync(cancellationToken);

            _db.PasswordHistories.Add(new PasswordHistory(user.Id, hash, salt, utcNow));
            _db.UserYearAccess.Add(new UserYearAccess(user.Id, activeYear, canRead: true, canRegister: false, utcNow));

            _db.AuditLogs.Add(new AuditLog(
                utcNow,
                user.Id,
                user.Username,
                null,
                HttpContext.Connection.RemoteIpAddress?.ToString(),
                "FirstRunSetup",
                nameof(Tarasol.Domain.Entities.Iam.User),
                user.Id.ToString(),
                null,
                JsonSerializer.Serialize(new { req.AuthorityNameAr, dept.Code, user.Username }),
                summaryAr: $"إتمام معالج التأسيس الأول للمؤسسة ({req.AuthorityNameAr}) وتعيين مسؤول النظام {user.Username}"));

            await _db.SaveChangesAsync(cancellationToken);

            // M1-B13: install starter templates inside the same DB transaction so first-run setup is atomic
            if (req.InstallStarterTemplates)
            {
                await _demoSeeder.InstallStarterTemplatesAsync(user.Id, cancellationToken);
            }

            await tx.CommitAsync(cancellationToken);

                createdAdminId = user.Id;
                createdUsername = user.Username;
            });
        }
        catch (DomainRuleException dre) when (dre.RuleCode == "SYSTEM_ALREADY_INITIALIZED")
        {
            return Conflict(new ProblemDetails
            {
                Type = "https://tarasol.local/errors/SYSTEM_ALREADY_INITIALIZED",
                Title = "النظام مهيأ مسبقاً",
                Status = StatusCodes.Status409Conflict,
                Detail = dre.Message
            });
        }

        return Ok(new InitializeSystemResponse(true, createdAdminId, createdUsername, activeYear));
    }

    private static string ValidateSetupLogoBase64(string raw)
    {
        string? mime = null;
        var base64Part = raw;
        if (raw.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var commaIdx = raw.IndexOf(',');
            if (commaIdx < 0)
            {
                throw new Domain.Exceptions.DomainRuleException("LOGO_INVALID_DATA_URI", "تنسيق شعار التأسيس غير صالح.");
            }
            var header = raw[5..commaIdx];
            var semiIdx = header.IndexOf(';');
            mime = semiIdx >= 0 ? header[..semiIdx] : header;
            base64Part = raw[(commaIdx + 1)..];
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64Part);
        }
        catch (FormatException)
        {
            throw new Domain.Exceptions.DomainRuleException("LOGO_INVALID_BASE64", "ترميز Base64 للشعار غير صالح.");
        }

        var effectiveMime = mime;
        if (string.IsNullOrWhiteSpace(effectiveMime))
        {
            effectiveMime = bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 ? "image/png" : "image/svg+xml";
        }

        var (_, normalizedMime, _) = Infrastructure.Services.AuthorityBrandingService.ValidateLogoBytes(bytes, null, effectiveMime);
        return $"data:{normalizedMime};base64,{Convert.ToBase64String(bytes)}";
    }

    private async Task UpsertSettingAsync(string key, string category, string value, DateTime utcNow, CancellationToken ct)
    {
        var existing = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (existing is not null)
        {
            existing.UpdateValue(value, utcNow, Guid.Empty);
        }
        else
        {
            _db.SystemSettings.Add(new SystemSetting(key, category, value, "string", key, false, true, utcNow));
        }
    }
}
