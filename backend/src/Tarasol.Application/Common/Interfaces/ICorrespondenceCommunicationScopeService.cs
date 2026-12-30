namespace Tarasol.Application.Common.Interfaces;

public sealed record AllowedNotifyPeerDto(
    Guid UserId,
    string FullNameAr,
    string DepartmentNameAr,
    string RelationLabelAr);

public sealed record ScopedNotificationResultDto(
    Guid NoteId,
    Guid NotificationId,
    Guid TargetUserId,
    string TargetNameAr,
    DateTimeOffset SentAtUtc,
    string MessageAr);

public interface ICorrespondenceCommunicationScopeService
{
    Task<IReadOnlyList<AllowedNotifyPeerDto>> GetAllowedPeersAsync(
        Guid correspondenceId,
        Guid currentUserId,
        CancellationToken cancellationToken = default);

    Task<ScopedNotificationResultDto> SendScopedPeerNotificationAsync(
        Guid correspondenceId,
        Guid actorUserId,
        Guid targetUserId,
        Guid? relatedRoutingId,
        string messageAr,
        CancellationToken cancellationToken = default);
}
