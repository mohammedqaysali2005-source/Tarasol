using Tarasol.Application.Common.Interfaces;

namespace Tarasol.Infrastructure.Services;

public sealed class SystemCurrentUserService : ICurrentUserService
{
    public Guid? UserId => null;
    public Guid? SessionId => null;
    public Guid? EmployeeId => null;
    public Guid? DepartmentId => null;
    public Guid? SectionId => null;
    public string? Username => "system";
    public string? RoleCode => "System";
    public bool IsAdminApp => false;
    public byte RlsScopeLevel => 4;
    public byte ClearanceLevel => 4;
    public bool MustChangePassword => false;
    public string? IpAddress => "127.0.0.1";
    public bool IsAuthenticated => false;
    public string? ForensicTraceCode => "TR-SYS0-0";
}
