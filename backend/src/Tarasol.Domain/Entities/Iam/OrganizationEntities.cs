using Tarasol.Domain.Common;

namespace Tarasol.Domain.Entities.Iam;

public class Department : AuditableEntity
{
    private readonly List<Department> _childDepartments = [];
    private readonly List<Section> _sections = [];
    private readonly List<Employee> _employees = [];

    protected Department() { }

    public Department(
        string code,
        string nameAr,
        Guid? parentDepartmentId = null,
        int displayOrder = 0,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        ParentDepartmentId = parentDepartmentId;
        DisplayOrder = displayOrder;
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string NameNormalized { get; private set; } = string.Empty;
    public Guid? ParentDepartmentId { get; private set; }
    public Guid? ManagerEmployeeId { get; private set; }
    public int DisplayOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    public Department? ParentDepartment { get; private set; }
    public IReadOnlyCollection<Department> ChildDepartments => _childDepartments;
    public IReadOnlyCollection<Section> Sections => _sections;
    public IReadOnlyCollection<Employee> Employees => _employees;

    public void UpdateDetails(string nameAr, Guid? parentDepartmentId, Guid? managerEmployeeId, int displayOrder, bool isActive, DateTime utcNow, Guid? actorUserId)
    {
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        ParentDepartmentId = parentDepartmentId;
        ManagerEmployeeId = managerEmployeeId;
        DisplayOrder = displayOrder;
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }

    public void SetManager(Guid? managerEmployeeId, DateTime utcNow, Guid? actorUserId)
    {
        ManagerEmployeeId = managerEmployeeId;
        MarkUpdated(utcNow, actorUserId);
    }
}

public class Section : AuditableEntity
{
    private readonly List<Employee> _employees = [];

    protected Section() { }

    public Section(
        Guid departmentId,
        string code,
        string nameAr,
        int displayOrder = 0,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        DepartmentId = departmentId;
        Code = code.Trim().ToUpperInvariant();
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        DisplayOrder = displayOrder;
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public Guid DepartmentId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string NameAr { get; private set; } = string.Empty;
    public string NameNormalized { get; private set; } = string.Empty;
    public Guid? HeadEmployeeId { get; private set; }
    public int DisplayOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    public Department Department { get; private set; } = null!;
    public IReadOnlyCollection<Employee> Employees => _employees;

    public void UpdateDetails(string nameAr, Guid? headEmployeeId, int displayOrder, bool isActive, DateTime utcNow, Guid? actorUserId)
    {
        NameAr = nameAr.Trim();
        NameNormalized = ArabicTextNormalizer.Normalize(NameAr);
        HeadEmployeeId = headEmployeeId;
        DisplayOrder = displayOrder;
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }

    public void UpdateDetails(Guid departmentId, string nameAr, Guid? headEmployeeId, int displayOrder, bool isActive, DateTime utcNow, Guid? actorUserId)
    {
        DepartmentId = departmentId;
        UpdateDetails(nameAr, headEmployeeId, displayOrder, isActive, utcNow, actorUserId);
    }
}

public class Employee : AuditableEntity
{
    protected Employee() { }

    public Employee(
        string employeeNumber,
        string fullNameAr,
        string jobTitleAr,
        Guid departmentId,
        Guid? sectionId = null,
        string? phone = null,
        string? email = null,
        DateTime? nowUtc = null,
        Guid? actorUserId = null)
    {
        EmployeeNumber = employeeNumber.Trim().ToUpperInvariant();
        FullNameAr = fullNameAr.Trim();
        FullNameNormalized = ArabicTextNormalizer.Normalize(FullNameAr);
        JobTitleAr = jobTitleAr.Trim();
        DepartmentId = departmentId;
        SectionId = sectionId;
        Phone = phone?.Trim();
        Email = email?.Trim();
        IsActive = true;
        if (nowUtc.HasValue)
        {
            MarkCreated(nowUtc.Value, actorUserId);
        }
    }

    public string EmployeeNumber { get; private set; } = string.Empty;
    public string FullNameAr { get; private set; } = string.Empty;
    public string FullNameNormalized { get; private set; } = string.Empty;
    public string JobTitleAr { get; private set; } = string.Empty;
    public Guid DepartmentId { get; private set; }
    public Guid? SectionId { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public bool IsActive { get; private set; } = true;

    public Department Department { get; private set; } = null!;
    public Section? Section { get; private set; }
    public User? User { get; private set; }

    public void UpdateProfile(string fullNameAr, string jobTitleAr, Guid departmentId, Guid? sectionId, string? phone, string? email, bool isActive, DateTime utcNow, Guid? actorUserId)
    {
        FullNameAr = fullNameAr.Trim();
        FullNameNormalized = ArabicTextNormalizer.Normalize(FullNameAr);
        JobTitleAr = jobTitleAr.Trim();
        DepartmentId = departmentId;
        SectionId = sectionId;
        Phone = phone?.Trim();
        Email = email?.Trim();
        IsActive = isActive;
        MarkUpdated(utcNow, actorUserId);
    }
}
