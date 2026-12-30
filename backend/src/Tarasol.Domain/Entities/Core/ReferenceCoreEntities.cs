using Tarasol.Domain.Common;

namespace Tarasol.Domain.Entities.Core;

public class FiscalHijriYear : AuditableEntity
{
    protected FiscalHijriYear() { }

    public FiscalHijriYear(
        short hijriYear,
        string nameAr,
        DateOnly startDateGregorian,
        DateOnly? endDateGregorian,
        bool isActive,
        bool isClosed,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        HijriYear = hijriYear;
        NameAr = nameAr.Trim();
        StartDateGregorian = startDateGregorian;
        EndDateGregorian = endDateGregorian;
        IsActive = isActive;
        IsClosed = isClosed;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public short HijriYear { get; private set; }
    public string NameAr { get; private set; } = string.Empty;
    public DateOnly StartDateGregorian { get; private set; }
    public DateOnly? EndDateGregorian { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsClosed { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public Guid? ClosedByUserId { get; private set; }

    public void Close(DateOnly endDateGregorian, DateTime utcNow, Guid actorUserId)
    {
        IsActive = false;
        IsClosed = true;
        EndDateGregorian = endDateGregorian;
        ClosedAtUtc = utcNow;
        ClosedByUserId = actorUserId;
        MarkUpdated(utcNow, actorUserId);
    }

    public void Activate(DateTime utcNow, Guid actorUserId)
    {
        IsActive = true;
        IsClosed = false;
        MarkUpdated(utcNow, actorUserId);
    }

    public void Deactivate(DateTime utcNow, Guid actorUserId)
    {
        IsActive = false;
        MarkUpdated(utcNow, actorUserId);
    }

    public void Reopen(DateTime utcNow, Guid actorUserId)
    {
        IsClosed = false;
        EndDateGregorian = null;
        ClosedAtUtc = null;
        ClosedByUserId = null;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class ExternalEntity : AuditableEntity
{
    protected ExternalEntity() { }

    public ExternalEntity(
        string code,
        string nameAr,
        string entityTypeAr,
        string? governorateAr = null,
        string? phone = null,
        string? email = null,
        string? addressAr = null,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        EntityTypeAr = entityTypeAr.Trim();
        GovernorateAr = governorateAr?.Trim() ?? string.Empty;
        Phone = phone?.Trim();
        Email = email?.Trim();
        AddressAr = addressAr?.Trim();
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string NameNormalized { get; private set; } = string.Empty;
    public string EntityTypeAr { get; private set; } = string.Empty;
    public string GovernorateAr { get; private set; } = string.Empty;
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? AddressAr { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(string nameAr, string entityTypeAr, string? governorateAr, string? phone, string? email, string? addressAr, bool isActive, DateTime utcNow, Guid actorUserId)
    {
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        EntityTypeAr = entityTypeAr.Trim();
        GovernorateAr = governorateAr?.Trim() ?? string.Empty;
        Phone = phone?.Trim();
        Email = email?.Trim();
        AddressAr = addressAr?.Trim();
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }
}
