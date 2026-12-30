using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Infrastructure.Storage;

public sealed class EncryptedFileVaultService : IFileVaultService
{
    private static readonly byte[] VaultHeaderMagic = "TRSV"u8.ToArray(); // Tarasol Vault v1
    private readonly byte _currentKeyVersionId;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const long MaxDefaultFileBytes = 25L * 1024 * 1024;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".png", ".jpg", ".jpeg", ".tif", ".tiff"
    };

    private readonly string _vaultRootPath;
    private readonly byte[] _masterKey;
    private readonly byte[]? _previousMasterKey;
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly Microsoft.Extensions.Hosting.IHostEnvironment _environment;

    public EncryptedFileVaultService(
        IConfiguration configuration,
        TarasolDbContext db,
        IServerClock clock,
        Microsoft.Extensions.Hosting.IHostEnvironment environment)
    {
        _db = db;
        _clock = clock;
        _environment = environment;

        var configuredRoot = configuration["Vault:RootPath"];
        _vaultRootPath = string.IsNullOrWhiteSpace(configuredRoot)
            ? Path.Combine(AppContext.BaseDirectory, "AppData", "Vault")
            : configuredRoot;
        Directory.CreateDirectory(_vaultRootPath);

        var configuredVersion = configuration["Vault:CurrentKeyVersionId"];
        _currentKeyVersionId = byte.TryParse(configuredVersion, out var kv) && kv > 0 ? kv : (byte)1;

        var previousBase64 = configuration["Vault:PreviousMasterKeyBase64"];
        if (!string.IsNullOrWhiteSpace(previousBase64))
        {
            var prevBytes = Convert.FromBase64String(previousBase64);
            if (prevBytes.Length != 32)
            {
                throw new InvalidOperationException("Vault:PreviousMasterKeyBase64 must decode to exactly 32 bytes.");
            }
            _previousMasterKey = prevBytes;
        }

        var base64Key = configuration["Vault:MasterKeyBase64"];
        if (!string.IsNullOrWhiteSpace(base64Key))
        {
            _masterKey = Convert.FromBase64String(base64Key);
            if (_masterKey.Length != 32)
            {
                throw new InvalidOperationException("Vault:MasterKeyBase64 must decode to exactly 32 bytes (256-bit AES key).");
            }
        }
        else if (Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsDevelopment(_environment)
            || Microsoft.Extensions.Hosting.HostEnvironmentEnvExtensions.IsEnvironment(_environment, "IntegrationTesting"))
        {
            var passphrase = configuration["Vault:DevPassphrase"] ?? "Tarasol_Local_Vault_Dev_Key_Material_2026";
            _masterKey = SHA256.HashData(Encoding.UTF8.GetBytes(passphrase));
        }
        else
        {
            throw new InvalidOperationException("Vault:MasterKeyBase64 must be configured as a valid 32-byte Base64 key in non-development environments.");
        }
    }

    public async Task<StoredFileResult> SaveEncryptedAsync(
        Stream content,
        string originalFileName,
        string contentType,
        short hijriYear,
        int hijriMonth,
        Guid attachmentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (string.IsNullOrWhiteSpace(originalFileName))
        {
            throw new DomainRuleException("BR-FILE-NAME", "اسم الملف مطلوب.");
        }

        var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            if (ext is ".doc" or ".docx" or ".rtf" or ".odt")
            {
                throw new DomainRuleException(
                    "BR-FILE-EXT",
                    "ملفات Word لا تُعرض مباشرة داخل النظام حفاظاً على أمان الوثيقة؛ يرجى تحويل الملف إلى صيغة PDF أولاً ثم رفعه. الامتدادات المسموحة: PDF, PNG, JPG, TIF.");
            }
            throw new DomainRuleException("BR-FILE-EXT", $"امتداد الملف ({ext}) غير مسموح به. الامتدادات المسموحة: PDF, PNG, JPG, TIF.");
        }

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, cancellationToken);
        var plainBytes = ms.ToArray();

        if (plainBytes.Length == 0)
        {
            throw new DomainRuleException("BR-FILE-EMPTY", "لا يمكن حفظ ملف فارغ (0 بايت).");
        }

        if (plainBytes.Length > MaxDefaultFileBytes)
        {
            throw new DomainRuleException("BR-FILE-SIZE", "تجاوز حجم الملف الحد الأقصى المسموح به (25 ميجابايت).");
        }

        ValidateMagicBytes(plainBytes, ext);

        var sha256Hex = Convert.ToHexString(SHA256.HashData(plainBytes));
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using (var aes = new AesGcm(_masterKey, TagSize))
        {
            var aad = Encoding.UTF8.GetBytes($"{attachmentId:N}|{sha256Hex}");
            aes.Encrypt(nonce, plainBytes, ciphertext, tag, aad);
        }

        var relativePath = Path.Combine(hijriYear.ToString(), $"{hijriMonth:D2}", $"{attachmentId:N}.trsv");
        var fullPath = ResolveSafePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using (var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await fs.WriteAsync(VaultHeaderMagic, cancellationToken);
            fs.WriteByte(_currentKeyVersionId);
            await fs.WriteAsync(nonce, cancellationToken);
            await fs.WriteAsync(tag, cancellationToken);
            await fs.WriteAsync(ciphertext, cancellationToken);
        }

        return new StoredFileResult(
            relativePath.Replace('\\', '/'),
            sha256Hex,
            plainBytes.LongLength,
            $"v{_currentKeyVersionId}");
    }

    public async Task<Stream> OpenDecryptedStreamAsync(
        string storagePath,
        string expectedSha256,
        Guid attachmentId,
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storagePath);
        if (!File.Exists(fullPath))
        {
            await RecordTamperAlertAsync(attachmentId, actorUserId, storagePath, "الملف المشفر مفقود من الخزنة.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "تعذر التحقق من وجود الملف في الخزنة الأمنية.");
        }

        var encryptedPayload = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        var headerSize = VaultHeaderMagic.Length + 1 + NonceSize + TagSize;

        if (encryptedPayload.Length <= headerSize ||
            !encryptedPayload.AsSpan(0, VaultHeaderMagic.Length).SequenceEqual(VaultHeaderMagic))
        {
            await RecordTamperAlertAsync(attachmentId, actorUserId, storagePath, "تلف أو تلاعب في ترويسة التشفير TRSV.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "تم رصد تلف أو تعديل غير مصرح به في الملف (FILE_TAMPER_DETECTED).");
        }

        byte[] plainBytes;
        try
        {
            plainBytes = DecryptPayloadSync(encryptedPayload, attachmentId, expectedSha256);
        }
        catch (CryptographicException)
        {
            await RecordTamperAlertAsync(attachmentId, actorUserId, storagePath, "فشل التحقق من وسم التوثيق AES-GCM للمرفق.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "تم رصد عبث بمحتوى المرفق المشفر (FILE_TAMPER_DETECTED).");
        }

        var actualSha = Convert.ToHexString(SHA256.HashData(plainBytes));
        if (!string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            await RecordTamperAlertAsync(attachmentId, actorUserId, storagePath, $"عدم تطابق بصمة SHA-256 للملف {attachmentId}.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "عدم تطابق البصمة الرقمية للملف (FILE_TAMPER_DETECTED).");
        }

        return new MemoryStream(plainBytes, writable: false);
    }

    private byte[] DecryptPayloadSync(byte[] encryptedPayload, Guid attachmentId, string expectedSha256)
    {
        var keyVersion = encryptedPayload[VaultHeaderMagic.Length];
        var offset = VaultHeaderMagic.Length + 1;
        var nonce = encryptedPayload.AsSpan(offset, NonceSize);
        offset += NonceSize;
        var tag = encryptedPayload.AsSpan(offset, TagSize);
        offset += TagSize;
        var ciphertext = encryptedPayload.AsSpan(offset);
        var plainBytes = new byte[ciphertext.Length];

        var aad = Encoding.UTF8.GetBytes($"{attachmentId:N}|{expectedSha256.ToUpperInvariant()}");
        var keyToUse = keyVersion == _currentKeyVersionId ? _masterKey : (_previousMasterKey ?? _masterKey);
        try
        {
            using var aes = new AesGcm(keyToUse, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plainBytes, aad);
            return plainBytes;
        }
        catch (CryptographicException) when (_previousMasterKey is not null && !ReferenceEquals(keyToUse, _previousMasterKey))
        {
            using var prevAes = new AesGcm(_previousMasterKey, TagSize);
            prevAes.Decrypt(nonce, ciphertext, tag, plainBytes, aad);
            return plainBytes;
        }
    }

    public Task DeletePhysicalIfTempAsync(string tempPath, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(tempPath))
        {
            var resolved = ResolveSafePath(tempPath);
            if (File.Exists(resolved))
            {
                File.Delete(resolved);
            }
        }

        return Task.CompletedTask;
    }

    public async Task<StoredFileResult> SaveAuxiliaryEncryptedAsync(
        byte[] plainBytes,
        string relativeFolder,
        string fileKey,
        CancellationToken cancellationToken = default)
    {
        if (plainBytes is null || plainBytes.Length == 0)
        {
            throw new DomainRuleException("BR-FILE-EMPTY", "محتوى الملف المساعد فارغ.");
        }

        var itemId = Guid.NewGuid();
        var sha256Hex = Convert.ToHexString(SHA256.HashData(plainBytes));
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var ciphertext = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using (var aes = new AesGcm(_masterKey, TagSize))
        {
            var aad = Encoding.UTF8.GetBytes($"{fileKey}|{sha256Hex}");
            aes.Encrypt(nonce, plainBytes, ciphertext, tag, aad);
        }

        var safeFolder = relativeFolder.Trim('/', '\\', '.');
        if (string.IsNullOrWhiteSpace(safeFolder) || safeFolder.Contains("..", StringComparison.Ordinal) ||
            safeFolder.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
        {
            throw new DomainRuleException("BR-PATH-TRAVERSAL", "اسم مجلد التخزين المساعد غير صالح أمنياً.");
        }

        if (string.IsNullOrWhiteSpace(fileKey) || fileKey.Contains("..", StringComparison.Ordinal) ||
            fileKey.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
        {
            throw new DomainRuleException("BR-PATH-TRAVERSAL", "معرّف الملف المساعد غير صالح أمنياً.");
        }

        var relativePath = Path.Combine(safeFolder, $"{fileKey}_{itemId:N}.trsv").Replace('\\', '/');
        var fullPath = ResolveSafePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using (var fs = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await fs.WriteAsync(VaultHeaderMagic, cancellationToken);
            fs.WriteByte(_currentKeyVersionId);
            await fs.WriteAsync(nonce, cancellationToken);
            await fs.WriteAsync(tag, cancellationToken);
            await fs.WriteAsync(ciphertext, cancellationToken);
        }

        return new StoredFileResult(relativePath, sha256Hex, plainBytes.LongLength, $"v{_currentKeyVersionId}");
    }

    public async Task<byte[]> ReadAuxiliaryDecryptedAsync(
        string storagePath,
        string expectedSha256,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolveSafePath(storagePath);
        if (!File.Exists(fullPath))
        {
            await RecordTamperAlertAsync(Guid.Empty, Guid.Empty, storagePath, "ملف التوقيع/الختم المساعد مفقود من الخزنة.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "الملف المشفر غير موجود في الخزنة الأمنية.");
        }

        var encryptedPayload = await File.ReadAllBytesAsync(fullPath, cancellationToken);
        var headerSize = VaultHeaderMagic.Length + 1 + NonceSize + TagSize;
        if (encryptedPayload.Length <= headerSize ||
            !encryptedPayload.AsSpan(0, VaultHeaderMagic.Length).SequenceEqual(VaultHeaderMagic))
        {
            await RecordTamperAlertAsync(Guid.Empty, Guid.Empty, storagePath, "تلف في ترويسة ملف التوقيع/الختم المساعد.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "ترويسة ملف التوقيع/الختم في الخزنة غير صالحة.");
        }

        var fileName = Path.GetFileNameWithoutExtension(storagePath);
        var keyPrefix = fileName.Contains('_') ? fileName[..fileName.LastIndexOf('_')] : fileName;
        byte[] plainBytes;
        try
        {
            plainBytes = DecryptAuxiliarySync(encryptedPayload, keyPrefix, expectedSha256);
        }
        catch (CryptographicException)
        {
            await RecordTamperAlertAsync(Guid.Empty, Guid.Empty, storagePath, "فشل التحقق من وسم التوثيق AES-GCM للملف المساعد.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "تم رصد عبث بمحتوى ملف التوقيع/الختم المشفر (FILE_TAMPER_DETECTED).");
        }

        var actualSha = Convert.ToHexString(SHA256.HashData(plainBytes));
        if (!string.Equals(actualSha, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            await RecordTamperAlertAsync(Guid.Empty, Guid.Empty, storagePath, "عدم تطابق بصمة SHA-256 لملف التوقيع/الختم المساعد.", cancellationToken);
            throw new DomainRuleException("FILE_TAMPER_DETECTED", "بصمة ملف التوقيع أو الختم لا تطابق المسجل.");
        }

        return plainBytes;
    }

    private byte[] DecryptAuxiliarySync(byte[] encryptedPayload, string keyPrefix, string expectedSha256)
    {
        var keyVersion = encryptedPayload[VaultHeaderMagic.Length];
        var offset = VaultHeaderMagic.Length + 1;
        var nonce = encryptedPayload.AsSpan(offset, NonceSize);
        offset += NonceSize;
        var tag = encryptedPayload.AsSpan(offset, TagSize);
        offset += TagSize;
        var ciphertext = encryptedPayload.AsSpan(offset);
        var plainBytes = new byte[ciphertext.Length];

        var aad = Encoding.UTF8.GetBytes($"{keyPrefix}|{expectedSha256.ToUpperInvariant()}");
        var keyToUse = keyVersion == _currentKeyVersionId ? _masterKey : (_previousMasterKey ?? _masterKey);
        try
        {
            using var aes = new AesGcm(keyToUse, TagSize);
            aes.Decrypt(nonce, ciphertext, tag, plainBytes, aad);
            return plainBytes;
        }
        catch (CryptographicException) when (_previousMasterKey is not null && !ReferenceEquals(keyToUse, _previousMasterKey))
        {
            using var prevAes = new AesGcm(_previousMasterKey, TagSize);
            prevAes.Decrypt(nonce, ciphertext, tag, plainBytes, aad);
            return plainBytes;
        }
    }

    public string ResolveSafePath(string relativeOrVaultPath)
    {
        if (string.IsNullOrWhiteSpace(relativeOrVaultPath) || Path.IsPathRooted(relativeOrVaultPath) ||
            relativeOrVaultPath.Contains('\0') || relativeOrVaultPath.Contains(':'))
        {
            throw new DomainRuleException("BR-PATH-TRAVERSAL", "مسار الملف غير صالح أمنياً.");
        }

        var sanitized = relativeOrVaultPath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        var rootFull = Path.GetFullPath(_vaultRootPath);
        var rootWithSep = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;
        var combined = Path.GetFullPath(Path.Combine(rootFull, sanitized));
        if (!combined.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainRuleException("BR-PATH-TRAVERSAL", "مسار الملف غير صالح أمنياً.");
        }

        return combined;
    }

    public static void ValidateMagicBytes(ReadOnlySpan<byte> bytes, string extension)
    {
        if (bytes.Length < 4)
        {
            throw new DomainRuleException("BR-FILE-MAGIC", "حجم ترويسة الملف غير صالح.");
        }

        var valid = extension switch
        {
            ".pdf" => bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46, // %PDF
            ".png" => bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
            ".jpg" or ".jpeg" => bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            ".tif" or ".tiff" => (bytes[0] == 0x49 && bytes[1] == 0x49 && bytes[2] == 0x2A && bytes[3] == 0x00) ||
                                 (bytes[0] == 0x4D && bytes[1] == 0x4D && bytes[2] == 0x00 && bytes[3] == 0x2A),
            _ => false
        };

        if (!valid)
        {
            throw new DomainRuleException("BR-FILE-MAGIC", $"محتوى الملف لا يطابق الصيغة الحقيقية للامتداد ({extension}).");
        }
    }

    private async Task RecordTamperAlertAsync(Guid attachmentId, Guid actorUserId, string path, string reason, CancellationToken ct)
    {
        var utcNow = _clock.UtcNow.UtcDateTime;
        _db.AuditLogs.Add(new AuditLog(
            utcNow,
            actorUserId == Guid.Empty ? null : actorUserId,
            null,
            null,
            null,
            "TamperAlert",
            "Attachment",
            attachmentId.ToString(),
            null,
            System.Text.Json.JsonSerializer.Serialize(new { path, reason }),
            null,
            $"تنبيه أمني: {reason}"));

        _db.OutboxMessages.Add(new OutboxMessage(
            utcNow,
            "SecurityTamperAlert",
            System.Text.Json.JsonSerializer.Serialize(new { attachmentId, reason })));

        await _db.SaveChangesAsync(ct);
    }
}
