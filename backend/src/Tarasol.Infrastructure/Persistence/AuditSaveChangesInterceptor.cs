using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.ValueGeneration;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Common;
using Tarasol.Domain.Entities.Audit;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Ops;
using Tarasol.Domain.Entities.Reports;

namespace Tarasol.Infrastructure.Persistence;

public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private static readonly SequentialGuidValueGenerator SequentialGuidGenerator = new();

    private static readonly JsonSerializerOptions AuditJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    };

    private static readonly HashSet<Type> ImmutableAuditTypes =
    [
        typeof(AuditLog),
        typeof(LoginLog),
        typeof(AttachmentAccessLog),
        typeof(DocumentPrintLog)
    ];

    private static readonly HashSet<Type> ExcludedAuditTypes =
    [
        typeof(AuditLog),
        typeof(LoginLog),
        typeof(AttachmentAccessLog),
        typeof(DocumentPrintLog),
        typeof(OutboxMessage),
        typeof(NotificationItem),
        typeof(ScheduledJobRun),
        typeof(CorrespondenceReadReceipt),
        typeof(CorrespondenceHistoryEntry)
    ];

    private static readonly HashSet<string> SensitivePropertyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Password",
        "PasswordHash",
        "PasswordSalt",
        "InitialPassword",
        "TemporaryPassword",
        "CurrentPassword",
        "NewPassword",
        "SigningPin",
        "SigningPinHash",
        "SigningPinSalt",
        "TemporarySigningPin",
        "CurrentPin",
        "NewPin",
        "EncryptedPrivateKeyBlob",
        "PrivateKey",
        "RefreshToken",
        "RefreshTokenHash",
        "AccessToken",
        "SessionTokenJti",
        "SignatureHmac",
        "SigningKey",
        "MasterKey",
        "QrHmacSecret",
        "ClientSecret",
        "ApiKey"
    };

    private static readonly string[] SensitiveJsonKeyFragments =
    [
        "password", "pin", "privatekey", "secret", "token", "authorization",
        "apikey", "connectionstring", "signingkey", "masterkey", "signaturehmac", "pfx"
    ];

    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;

    public AuditSaveChangesInterceptor(IServerClock clock, ICurrentUserService currentUser)
    {
        _clock = clock;
        _currentUser = currentUser;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        AppendAuditEntries(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        AppendAuditEntries(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void AppendAuditEntries(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var userId = _currentUser.IsAuthenticated ? _currentUser.UserId : null;
        var username = _currentUser.IsAuthenticated ? _currentUser.Username : "system";
        var sessionId = _currentUser.IsAuthenticated ? _currentUser.SessionId : null;
        var ipAddress = _currentUser.IpAddress;
        var correlationId = Activity.Current?.Id;

        var auditEntries = new List<AuditLog>();

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State is EntityState.Detached or EntityState.Unchanged)
            {
                continue;
            }

            if (entry.State is EntityState.Modified or EntityState.Deleted &&
                ImmutableAuditTypes.Contains(entry.Entity.GetType()))
            {
                throw new InvalidOperationException("سجلات التدقيق والأمان للقراءة فقط (Append-Only) ولا يمكن تعديلها أو حذفها.");
            }

            if (entry.State == EntityState.Added)
            {
                var idProp = entry.Properties.FirstOrDefault(p =>
                    p.Metadata.IsPrimaryKey() &&
                    p.Metadata.ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAdd &&
                    p.Metadata.ClrType == typeof(Guid));
                if (idProp is not null && (idProp.IsTemporary || idProp.CurrentValue is not Guid g || g == Guid.Empty))
                {
                    idProp.CurrentValue = SequentialGuidGenerator.Next(entry);
                    idProp.IsTemporary = false;
                }
            }

            if (entry.Entity is AuditableEntity auditable)
            {
                if (entry.State == EntityState.Added && auditable.CreatedAtUtc == default)
                {
                    auditable.MarkCreated(utcNow, userId);
                }
                else if (entry.State == EntityState.Modified)
                {
                    auditable.MarkUpdated(utcNow, userId);
                }
            }

            var entityType = entry.Entity.GetType();
            if (ExcludedAuditTypes.Contains(entityType))
            {
                continue;
            }

            var (actionType, oldJson, newJson) = BuildDiff(entry);
            if (actionType is null)
            {
                continue;
            }

            var keyProp = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey());
            var entityId = keyProp?.CurrentValue?.ToString();

            auditEntries.Add(new AuditLog(
                utcNow,
                userId,
                username,
                sessionId,
                ipAddress,
                actionType,
                entityType.Name,
                entityId,
                oldJson,
                newJson,
                correlationId));
        }

        if (auditEntries.Count > 0)
        {
            context.Set<AuditLog>().AddRange(auditEntries);
        }
    }

    private static (string? ActionType, string? OldJson, string? NewJson) BuildDiff(EntityEntry entry)
    {
        switch (entry.State)
        {
            case EntityState.Added:
                var addedDict = new Dictionary<string, object?>();
                foreach (var prop in entry.Properties)
                {
                    if (prop.Metadata.IsShadowProperty() || prop.Metadata.Name == nameof(AuditableEntity.RowVersion))
                    {
                        continue;
                    }

                    addedDict[prop.Metadata.Name] = RedactIfSensitive(prop.Metadata.Name, prop.CurrentValue);
                }

                return ("Create", null, JsonSerializer.Serialize(addedDict, AuditJsonOptions));

            case EntityState.Deleted:
                var deletedDict = new Dictionary<string, object?>();
                foreach (var prop in entry.Properties)
                {
                    if (prop.Metadata.IsShadowProperty() || prop.Metadata.Name == nameof(AuditableEntity.RowVersion))
                    {
                        continue;
                    }

                    deletedDict[prop.Metadata.Name] = RedactIfSensitive(prop.Metadata.Name, prop.OriginalValue);
                }

                return ("HardDelete", JsonSerializer.Serialize(deletedDict, AuditJsonOptions), null);

            case EntityState.Modified:
                var oldDict = new Dictionary<string, object?>();
                var newDict = new Dictionary<string, object?>();
                var softDeleted = false;

                foreach (var prop in entry.Properties)
                {
                    if (!prop.IsModified || prop.Metadata.Name == nameof(AuditableEntity.RowVersion))
                    {
                        continue;
                    }

                    var name = prop.Metadata.Name;
                    if (name == nameof(AuditableEntity.IsDeleted) && prop.CurrentValue is true && prop.OriginalValue is false)
                    {
                        softDeleted = true;
                    }

                    oldDict[name] = RedactIfSensitive(name, prop.OriginalValue);
                    newDict[name] = RedactIfSensitive(name, prop.CurrentValue);
                }

                if (oldDict.Count == 0)
                {
                    return (null, null, null);
                }

                return (softDeleted ? "SoftDelete" : "Update",
                    JsonSerializer.Serialize(oldDict, AuditJsonOptions),
                    JsonSerializer.Serialize(newDict, AuditJsonOptions));

            default:
                return (null, null, null);
        }
    }

    private static object? RedactIfSensitive(string propertyName, object? value)
    {
        if (value is null) return null;
        if (SensitivePropertyNames.Contains(propertyName)) return "[REDACTED]";
        if (value is string s)
        {
            if (propertyName.EndsWith("Json", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(s))
            {
                return RedactSensitiveJson(s);
            }
            return Logging.SensitiveDataRedactingEnricher.SanitizeString(s);
        }
        return value;
    }

    public static string RedactSensitiveJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return json;
        try
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(json);
            if (node is null) return json;
            RedactJsonNode(node);
            return node.ToJsonString(AuditJsonOptions);
        }
        catch (JsonException)
        {
            return Logging.SensitiveDataRedactingEnricher.SanitizeString(json);
        }
    }

    private static void RedactJsonNode(System.Text.Json.Nodes.JsonNode? node)
    {
        if (node is System.Text.Json.Nodes.JsonObject obj)
        {
            foreach (var key in obj.Select(kv => kv.Key).ToList())
            {
                var lower = key.ToLowerInvariant();
                if (SensitiveJsonKeyFragments.Any(f => lower.Contains(f, StringComparison.Ordinal)))
                {
                    if (obj[key] is not null)
                    {
                        obj[key] = "[REDACTED]";
                    }
                }
                else
                {
                    RedactJsonNode(obj[key]);
                }
            }
        }
        else if (node is System.Text.Json.Nodes.JsonArray arr)
        {
            foreach (var item in arr)
            {
                RedactJsonNode(item);
            }
        }
    }
}
