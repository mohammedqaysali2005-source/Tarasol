using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Config;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;
using Tarasol.Infrastructure.Reporting;

namespace Tarasol.Infrastructure.Services;

public sealed class AuthorityBrandingService : IAuthorityBrandingService
{
    private const long MaxLogoBytes = 2 * 1024 * 1024;
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly HashSet<string> AllowedSvgElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "svg", "g", "path", "circle", "ellipse", "rect", "line", "polyline", "polygon",
        "defs", "linearGradient", "radialGradient", "stop", "clipPath", "title", "desc"
    };

    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;
    private readonly INotificationBroadcaster _broadcaster;
    private readonly string _brandingDir;

    public AuthorityBrandingService(
        TarasolDbContext db,
        IServerClock clock,
        ICurrentUserService currentUser,
        INotificationBroadcaster broadcaster,
        IConfiguration configuration)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
        _broadcaster = broadcaster;

        var configuredRoot = configuration["Vault:RootPath"];
        var vaultRoot = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(AppContext.BaseDirectory, "AppData", "Vault")
            : Path.GetFullPath(configuredRoot);
        _brandingDir = Path.Combine(vaultRoot, "_branding");
        Directory.CreateDirectory(_brandingDir);
    }

    public async Task<AuthorityBrandingDto> GetBrandingAsync(CancellationToken cancellationToken = default)
    {
        var entity = await GetOrCreateEntityAsync(track: false, cancellationToken);
        return ToDto(entity);
    }

    public async Task<BrandingLogoResult> GetLogoAsync(CancellationToken cancellationToken = default)
    {
        var entity = await GetOrCreateEntityAsync(track: false, cancellationToken);
        if (!string.IsNullOrWhiteSpace(entity.LogoStoragePath) && File.Exists(entity.LogoStoragePath))
        {
            var bytes = await File.ReadAllBytesAsync(entity.LogoStoragePath, cancellationToken);
            var mime = string.IsNullOrWhiteSpace(entity.LogoMimeType) ? "image/png" : entity.LogoMimeType;
            var etag = string.IsNullOrWhiteSpace(entity.LogoETag) ? ComputeSha256Short(bytes) : entity.LogoETag;
            return new BrandingLogoResult(bytes, mime, etag, true);
        }

        var defaultBytes = QuestPdfResourceRegistry.EmblemBytes;
        return new BrandingLogoResult(defaultBytes, "image/png", "default-official-logo", false);
    }

    public async Task<AuthorityBrandingDto> UpdateBrandingAsync(UpdateAuthorityBrandingRequest request, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var entity = await GetOrCreateEntityAsync(track: true, cancellationToken);

        entity.UpdateDetails(
            request.CountryHeaderLine1,
            request.MinistryHeaderLineAr,
            request.AuthorityNameAr,
            request.AuthorityShortNameAr,
            request.SubUnitHeaderAr,
            request.CountryHeaderEn,
            request.MinistryHeaderEn,
            request.AuthorityNameEn,
            request.LeftHeaderTemplateAr,
            request.FooterAddressLineAr,
            request.FooterContactLineAr,
            request.WatermarkPatternTemplate,
            request.PrimaryColorHex,
            request.DeepColorHex,
            request.AccentGoldHex,
            request.LogoHeightMm,
            request.WatermarkLogoOpacity,
            request.ShowWatermarkLogo,
            request.ShowEmblemInLetterhead,
            request.ShowDividerLine,
            now,
            actorId);

        await SyncSettingAsync("Authority.CountryAr", entity.CountryHeaderLine1, now, actorId, cancellationToken);
        await SyncSettingAsync("Authority.NameAr", entity.AuthorityNameAr, now, actorId, cancellationToken);
        await SyncSettingAsync("Authority.ShortNameAr", entity.AuthorityShortNameAr, now, actorId, cancellationToken);

        await _db.SaveChangesAsync(cancellationToken);
        await _broadcaster.BroadcastToAllAsync("BrandingUpdated", ToDto(entity), cancellationToken);
        return ToDto(entity);
    }

    public async Task<AuthorityBrandingDto> ResetBrandingAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var entity = await GetOrCreateEntityAsync(track: true, cancellationToken);
        var oldPath = entity.LogoStoragePath;

        entity.ResetToDefaults(now, actorId);
        await SyncSettingAsync("Authority.CountryAr", entity.CountryHeaderLine1, now, actorId, cancellationToken);
        await SyncSettingAsync("Authority.NameAr", entity.AuthorityNameAr, now, actorId, cancellationToken);
        await SyncSettingAsync("Authority.ShortNameAr", entity.AuthorityShortNameAr, now, actorId, cancellationToken);

        _db.AuditLogs.Add(new AuditLog(
            now,
            _currentUser.UserId,
            _currentUser.Username ?? "system",
            _currentUser.SessionId,
            _currentUser.IpAddress,
            "Branding.ResetToDefaults",
            nameof(AuthorityBranding),
            entity.Id.ToString(),
            null,
            null,
            null,
            "استعادة الهوية والترويسة الرسمية والشعار إلى القيم الافتراضية المعتمدة"));

        await _db.SaveChangesAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(oldPath) && File.Exists(oldPath))
        {
            try { File.Delete(oldPath); } catch { /* ignore cleanup race */ }
        }

        await _broadcaster.BroadcastToAllAsync("BrandingUpdated", ToDto(entity), cancellationToken);
        return ToDto(entity);
    }

    public async Task<AuthorityBrandingDto> UploadLogoAsync(Stream content, string fileName, string contentType, CancellationToken cancellationToken = default)
    {
        if (content is null)
            throw new DomainRuleException("LOGO_EMPTY", "يرجى اختيار ملف شعار صالح.");

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, cancellationToken);
        var bytes = ms.ToArray();

        if (bytes.Length == 0)
            throw new DomainRuleException("LOGO_EMPTY", "ملف الشعار فارغ.");
        if (bytes.Length > MaxLogoBytes)
            throw new DomainRuleException("LOGO_TOO_LARGE", "حجم ملف الشعار يتجاوز الحد المسموح (2 ميجابايت).");

        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        var (normalizedExt, normalizedMime, validatedBytes) = ValidateLogoBytes(bytes, ext, contentType);
        bytes = validatedBytes;

        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var entity = await GetOrCreateEntityAsync(track: true, cancellationToken);

        var oldPath = entity.LogoStoragePath;
        var targetName = $"logo-{Guid.NewGuid():N}{normalizedExt}";
        var targetPath = Path.Combine(_brandingDir, targetName);
        var tempPath = targetPath + ".tmp";
        await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken);
        File.Move(tempPath, targetPath, overwrite: true);

        var etag = ComputeSha256Short(bytes);
        entity.SetCustomLogo(targetPath, normalizedMime, etag, now, actorId);

        _db.AuditLogs.Add(new AuditLog(
            now,
            _currentUser.UserId,
            _currentUser.Username ?? "system",
            _currentUser.SessionId,
            _currentUser.IpAddress,
            "Branding.LogoUploaded",
            nameof(AuthorityBranding),
            entity.Id.ToString(),
            null,
            null,
            null,
            $"رفع شعار مؤسسي جديد ({normalizedMime}, {bytes.Length} bytes)"));

        await _db.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(oldPath) && File.Exists(oldPath))
        {
            try { File.Delete(oldPath); } catch { /* ignore cleanup race */ }
        }

        await _broadcaster.BroadcastToAllAsync("BrandingUpdated", ToDto(entity), cancellationToken);
        return ToDto(entity);
    }

    public async Task<AuthorityBrandingDto> ResetLogoAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        var entity = await GetOrCreateEntityAsync(track: true, cancellationToken);

        var oldPath = entity.LogoStoragePath;
        entity.ClearCustomLogo(now, actorId);

        _db.AuditLogs.Add(new AuditLog(
            now,
            _currentUser.UserId,
            _currentUser.Username ?? "system",
            _currentUser.SessionId,
            _currentUser.IpAddress,
            "Branding.LogoReset",
            nameof(AuthorityBranding),
            entity.Id.ToString(),
            null,
            null,
            null,
            "إعادة تعيين شعار الجهة إلى الشعار الافتراضي"));

        await _db.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(oldPath) && File.Exists(oldPath))
        {
            try { File.Delete(oldPath); } catch { /* ignore cleanup race */ }
        }

        await _broadcaster.BroadcastToAllAsync("BrandingUpdated", ToDto(entity), cancellationToken);
        return ToDto(entity);
    }

    private async Task<AuthorityBranding> GetOrCreateEntityAsync(bool track, CancellationToken cancellationToken)
    {
        var query = track ? _db.AuthorityBrandings : _db.AuthorityBrandings.AsNoTracking();
        var existing = await query.FirstOrDefaultAsync(x => x.Code == "DEFAULT", cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        // Fall back to SystemSettings if bootstrap row not yet materialized
        var settings = await _db.SystemSettings.AsNoTracking()
            .Where(s => s.Key == "Authority.CountryAr" || s.Key == "Authority.NameAr" || s.Key == "Authority.ShortNameAr")
            .ToDictionaryAsync(s => s.Key, s => s.Value, cancellationToken);

        var country = settings.GetValueOrDefault("Authority.CountryAr") ?? OfficialBrandingDefaults.CountryHeaderLine1;
        var name = settings.GetValueOrDefault("Authority.NameAr") ?? OfficialBrandingDefaults.AuthorityNameAr;
        var shortName = settings.GetValueOrDefault("Authority.ShortNameAr") ?? OfficialBrandingDefaults.AuthorityShortNameAr;

        var created = new AuthorityBranding(country, name, shortName, OfficialBrandingDefaults.SubUnitHeaderAr, _clock.UtcNow.UtcDateTime, _currentUser.UserId);
        if (track)
        {
            _db.AuthorityBrandings.Add(created);
            await _db.SaveChangesAsync(cancellationToken);
        }

        return created;
    }

    private async Task SyncSettingAsync(string key, string value, DateTime now, Guid actorId, CancellationToken ct)
    {
        var setting = await _db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
        {
            _db.SystemSettings.Add(new SystemSetting(key, "Branding", value, "string", key, false, true, now, actorId));
        }
        else
        {
            setting.UpdateValue(value, now, actorId);
        }
    }

    private static string ComputeSha256Short(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant();

    public static (string Ext, string Mime, byte[] Bytes) ValidateLogoBytes(byte[] bytes, string? fileExt, string? contentType)
    {
        if (bytes is null || bytes.Length == 0)
            throw new DomainRuleException("LOGO_EMPTY", "ملف الشعار فارغ.");
        if (bytes.Length > MaxLogoBytes)
            throw new DomainRuleException("LOGO_TOO_LARGE", "حجم ملف الشعار يتجاوز الحد المسموح (2 ميجابايت).");

        var ext = (fileExt ?? string.Empty).ToLowerInvariant();
        var mime = (contentType ?? string.Empty).Trim().ToLowerInvariant();

        var isPngExt = ext == ".png";
        var isSvgExt = ext == ".svg";
        var isPngMime = mime == "image/png";
        var isSvgMime = mime == "image/svg+xml";

        if ((isPngExt && isSvgMime) || (isSvgExt && isPngMime))
            throw new DomainRuleException("LOGO_MIME_MISMATCH", "نوع ملف الشعار لا يطابق امتداده.");

        if (isPngExt || (string.IsNullOrEmpty(ext) && isPngMime))
        {
            if (bytes.Length < PngHeader.Length || !bytes.AsSpan(0, PngHeader.Length).SequenceEqual(PngHeader))
                throw new DomainRuleException("LOGO_INVALID_PNG", "ملف PNG غير صالح.");
            return (".png", "image/png", bytes);
        }

        if (isSvgExt || (string.IsNullOrEmpty(ext) && isSvgMime))
        {
            ValidateSafeSvgXml(bytes);
            return (".svg", "image/svg+xml", bytes);
        }

        throw new DomainRuleException("LOGO_UNSUPPORTED_TYPE", "صيغ الشعار المدعومة هي PNG أو SVG فقط.");
    }

    public static void ValidateSafeSvgXml(byte[] bytes)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxLogoBytes,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true
        };

        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            using var reader = XmlReader.Create(ms, settings);
            var rootChecked = false;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.DocumentType || reader.NodeType == XmlNodeType.EntityReference)
                {
                    throw new DomainRuleException("LOGO_INVALID_SVG", "ملف SVG يحتوي على تعريفات XML غير آمنة.");
                }

                if (reader.NodeType == XmlNodeType.Element)
                {
                    var localName = reader.LocalName;
                    if (!rootChecked)
                    {
                        if (!string.Equals(localName, "svg", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new DomainRuleException("LOGO_INVALID_SVG", "ملف SVG يجب أن يبدأ بعنصر svg.");
                        }
                        rootChecked = true;
                    }

                    if (!AllowedSvgElements.Contains(localName))
                    {
                        throw new DomainRuleException("LOGO_INVALID_SVG", $"ملف SVG يحتوي على عنصر غير مسموح أمنياً ({localName}).");
                    }

                    if (reader.HasAttributes)
                    {
                        while (reader.MoveToNextAttribute())
                        {
                            var attrName = reader.Name;
                            var attrValue = reader.Value ?? string.Empty;
                            if (attrName.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                            {
                                throw new DomainRuleException("LOGO_INVALID_SVG", "ملف SVG يحتوي على معالج أحداث غير آمن.");
                            }

                            var lowerVal = attrValue.ToLowerInvariant();
                            if (lowerVal.Contains("javascript:", StringComparison.Ordinal) ||
                                lowerVal.Contains("vbscript:", StringComparison.Ordinal) ||
                                lowerVal.Contains("data:", StringComparison.Ordinal) ||
                                lowerVal.Contains("expression(", StringComparison.Ordinal))
                            {
                                throw new DomainRuleException("LOGO_INVALID_SVG", "ملف SVG يحتوي على رابط أو تنسيق غير آمن.");
                            }

                            if ((attrName.Contains("href", StringComparison.OrdinalIgnoreCase) || attrName.Equals("src", StringComparison.OrdinalIgnoreCase)) &&
                                !attrValue.TrimStart().StartsWith('#'))
                            {
                                throw new DomainRuleException("LOGO_INVALID_SVG", "يُمنع وجود روابط خارجية داخل ملف SVG.");
                            }

                            if ((lowerVal.Contains("http://", StringComparison.Ordinal) || lowerVal.Contains("https://", StringComparison.Ordinal)) &&
                                !attrName.StartsWith("xmlns", StringComparison.OrdinalIgnoreCase))
                            {
                                throw new DomainRuleException("LOGO_INVALID_SVG", "يُمنع تضمين مراجع خارجية داخل ملف SVG.");
                            }
                        }
                        reader.MoveToElement();
                    }
                }
            }

            if (!rootChecked)
            {
                throw new DomainRuleException("LOGO_INVALID_SVG", "ملف SVG غير صالح أو فارغ.");
            }
        }
        catch (XmlException)
        {
            throw new DomainRuleException("LOGO_INVALID_SVG", "بنية ملف SVG غير صالحة أمنياً.");
        }
    }

    private static AuthorityBrandingDto ToDto(AuthorityBranding e) => new(
        e.CountryHeaderLine1,
        e.AuthorityNameAr,
        e.AuthorityShortNameAr,
        e.SubUnitHeaderAr,
        e.LeftHeaderTemplateAr,
        e.FooterAddressLineAr,
        e.FooterContactLineAr,
        e.WatermarkPatternTemplate,
        e.PrimaryColorHex,
        e.DeepColorHex,
        e.AccentGoldHex,
        e.ShowEmblemInLetterhead,
        e.ShowDividerLine,
        !string.IsNullOrWhiteSpace(e.LogoStoragePath) && File.Exists(e.LogoStoragePath),
        e.LogoMimeType,
        string.IsNullOrWhiteSpace(e.LogoETag) ? "default-official-logo" : e.LogoETag,
        "/api/directory/branding/logo",
        e.MinistryHeaderLineAr,
        e.CountryHeaderEn,
        e.MinistryHeaderEn,
        e.AuthorityNameEn,
        e.LogoHeightMm,
        e.WatermarkLogoOpacity,
        e.ShowWatermarkLogo);
}
