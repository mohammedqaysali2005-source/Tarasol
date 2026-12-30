namespace Tarasol.Domain.Enums;

public enum CorrespondenceDirection : byte
{
    Inbound = 1,
    Outbound = 2,
    Internal = 3
}

public enum CorrespondenceStatus : byte
{
    Registered = 1,
    UnderStudy = 2,
    Routed = 3,
    Replied = 4,
    Delivered = 5,
    Settled = 6,
    Archived = 7,
    Closed = 8
}

public enum PriorityLevel : byte
{
    Normal = 1,
    Important = 2,
    Urgent = 3,
    VeryUrgent = 4
}

public enum SecrecyLevel : byte
{
    Public = 1,
    Restricted = 2,
    Secret = 3,
    TopSecret = 4
}

public enum RlsScopeLevel : byte
{
    SectionOnly = 1,
    Department = 2,
    DepartmentAndChildren = 3,
    AuthorityWide = 4
}

public enum PermissionTab : byte
{
    Inbox = 0,
    DraftsAndReply = 1,
    Routing = 2,
    Archive = 3,
    Reports = 4,
    DirectoryAndLookups = 5
}

public enum PermissionAction : byte
{
    Read = 0,
    Create = 1,
    Edit = 2,
    Delete = 3,
    Export = 4,
    Sign = 5
}

public enum RoutingActionType : byte
{
    Forward = 1,
    ReferForOpinion = 2,
    ReturnForRevision = 3,
    CcCopy = 4,
    Reassign = 5
}

public enum RoutingMode : byte
{
    ExclusiveTransfer = 1,
    SharedNeedsReply = 2,
    SharedForInfo = 3,
    ReturnToSender = 4,
    InternalAssignment = 5
}

public enum RoutingStatus : byte
{
    PendingReceipt = 1,
    Received = 2,
    InProgress = 3,
    Completed = 4,
    Returned = 5,
    Escalated = 6,
    ArchivedCopy = 7
}

public enum ChangeRequestType : byte
{
    UserCreate = 1,
    UserUpdate = 2,
    UserRoleChange = 3,
    UserDeactivate = 4,
    PermissionOverride = 5,
    OrgUnitChange = 6,
    SystemConfigChange = 7,
    EmergencyBreakGlass = 8
}

public enum ChangeRequestStatus : byte
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4
}

public enum AttachmentScanMode : byte
{
    SinglePage = 1,
    MultiPage = 2,
    BatchStaging = 3,
    DigitalUpload = 4
}

public enum PrintType : byte
{
    CoverSheet = 1,
    BarcodeLabel = 2,
    OfficialLetter = 3,
    ExternalReceipt = 4,
    ReportPdf = 5,
    ReportExcel = 6,
    ReportWord = 7
}

public enum SignatureCertificateStatus : byte
{
    PendingSetup = 0,
    Active = 1,
    Locked = 2,
    Suspended = 3,
    Revoked = 4
}

public enum DigitalSignatureStatus : byte
{
    Valid = 1,
    RevokedByReissue = 2
}

public enum RecipientRole : byte
{
    PrimaryOriginal = 1,
    CcCopy = 2
}
