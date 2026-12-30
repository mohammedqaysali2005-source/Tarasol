namespace Tarasol.Domain.Common;

/// <summary>
/// كيان أساس للسجلات غير القابلة للتعديل أو الحذف (Append-Only).
/// </summary>
public abstract class AppendOnlyEntity
{
    public Guid Id { get; protected set; } = SequentialGuid.New();
}
