namespace Tarasol.Domain.Common;

/// <summary>
/// الكيان الأساسي القياسي لجميع الجداول التشغيلية والتنظيمية.
/// </summary>
public abstract class AuditableEntity
{
    public Guid Id { get; protected set; } = SequentialGuid.New();
    public bool IsDeleted { get; protected set; }
    public byte[] RowVersion { get; protected set; } = [];
    public DateTimeOffset CreatedAtUtc { get; protected set; }
    public Guid? CreatedByUserId { get; protected set; }
    public DateTimeOffset? UpdatedAtUtc { get; protected set; }
    public Guid? UpdatedByUserId { get; protected set; }

    public void MarkCreated(DateTimeOffset serverUtc, Guid? actorUserId)
    {
        CreatedAtUtc = serverUtc;
        CreatedByUserId = actorUserId;
    }

    public void MarkUpdated(DateTimeOffset serverUtc, Guid? actorUserId)
    {
        UpdatedAtUtc = serverUtc;
        UpdatedByUserId = actorUserId;
    }

    public virtual void SoftDelete(DateTimeOffset serverUtc, Guid actorUserId)
    {
        IsDeleted = true;
        MarkUpdated(serverUtc, actorUserId);
    }
}
