using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Tarasol.Api.Security;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Domain.Exceptions;
using Tarasol.Infrastructure.Persistence;

namespace Tarasol.Api.Controllers;

[ApiController]
[Route("api/admin/employees")]
[Authorize(Policy = AuthPolicyNames.ItAdminOnly)]
public sealed class AdminEmployeesController : ControllerBase
{
    private readonly TarasolDbContext _db;
    private readonly IServerClock _clock;
    private readonly ICurrentUserService _currentUser;

    public AdminEmployeesController(TarasolDbContext db, IServerClock clock, ICurrentUserService currentUser)
    {
        _db = db;
        _clock = clock;
        _currentUser = currentUser;
    }

    public sealed record AdminEmployeeDto(
        Guid Id,
        string EmployeeNumber,
        string FullNameAr,
        string JobTitleAr,
        Guid DepartmentId,
        string DepartmentNameAr,
        Guid? SectionId,
        string? SectionNameAr,
        string? Phone,
        string? Email,
        bool IsActive,
        bool HasUserAccount,
        int OpenReferralsCount);

    public sealed record CreateEmployeeRequest(
        string EmployeeNumber,
        string FullNameAr,
        string JobTitleAr,
        Guid DepartmentId,
        Guid? SectionId = null,
        string? Phone = null,
        string? Email = null);

    public sealed record UpdateEmployeeRequest(
        string FullNameAr,
        string JobTitleAr,
        Guid DepartmentId,
        Guid? SectionId = null,
        string? Phone = null,
        string? Email = null,
        bool IsActive = true);

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<AdminEmployeeDto>>> List(CancellationToken cancellationToken)
        => Ok(await QueryEmployeesAsync(cancellationToken));

    private async Task<List<AdminEmployeeDto>> QueryEmployeesAsync(CancellationToken cancellationToken)
        => await _db.Employees
            .AsNoTracking()
            .OrderBy(e => e.FullNameAr)
            .Select(e => new AdminEmployeeDto(
                e.Id,
                e.EmployeeNumber,
                e.FullNameAr,
                e.JobTitleAr,
                e.DepartmentId,
                e.Department.NameAr,
                e.SectionId,
                e.Section != null ? e.Section.NameAr : null,
                e.Phone,
                e.Email,
                e.IsActive,
                e.User != null && !e.User.IsDeleted && e.User.IsActive,
                _db.CorrespondenceRoutings.Count(r => !r.IsDeleted && r.ToEmployeeId == e.Id && r.Status != RoutingStatus.Completed)))
            .ToListAsync(cancellationToken);

    [HttpPost]
    public async Task<ActionResult<AdminEmployeeDto>> Create([FromBody] CreateEmployeeRequest req, CancellationToken cancellationToken)
    {
        var num = req.EmployeeNumber.Trim().ToUpperInvariant();
        if (await _db.Employees.AnyAsync(e => e.EmployeeNumber == num, cancellationToken))
        {
            throw new DomainRuleException("BR-EMP-DUP", $"يوجد موظف مسجل بنفس الرقم الوظيفي ({num}).");
        }

        if (!await _db.Departments.AnyAsync(d => d.Id == req.DepartmentId, cancellationToken))
        {
            throw new NotFoundException(nameof(Department), req.DepartmentId);
        }

        var emp = new Employee(
            num,
            req.FullNameAr,
            req.JobTitleAr,
            req.DepartmentId,
            req.SectionId,
            req.Phone,
            req.Email,
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId);

        _db.Employees.Add(emp);
        await _db.SaveChangesAsync(cancellationToken);

        var dto = (await QueryEmployeesAsync(cancellationToken)).First(x => x.Id == emp.Id);
        return CreatedAtAction(nameof(List), dto);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateEmployeeRequest req, CancellationToken cancellationToken)
    {
        var emp = await _db.Employees.FirstOrDefaultAsync(e => e.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Employee), id);

        if (emp.IsActive && !req.IsActive)
        {
            var hasActiveUser = await _db.Users.AnyAsync(u => u.EmployeeId == id && u.IsActive, cancellationToken);
            if (hasActiveUser)
            {
                throw new DomainRuleException("BR-07", "لا يمكن تعطيل الموظف لارتباطه بحساب مستخدم نشط — يرجى تعطيل الحساب أولاً.");
            }
            var openReferrals = await _db.CorrespondenceRoutings.CountAsync(
                r => r.ToEmployeeId == id && r.Status != RoutingStatus.Completed, cancellationToken);
            if (openReferrals > 0)
            {
                throw new DomainRuleException("BR-07", $"لا يمكن تعطيل الموظف لوجود ({openReferrals}) إحالة مفتوحة بعهدته.");
            }
            var openAssigned = await _db.Correspondences.CountAsync(
                c => c.AssignedEmployeeId == id && !c.IsSettled && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed,
                cancellationToken);
            if (openAssigned > 0)
            {
                throw new DomainRuleException("BR-07", $"لا يمكن تعطيل الموظف لوجود ({openAssigned}) معاملة غير مسددة مسندة إليه.");
            }
        }

        emp.UpdateProfile(
            req.FullNameAr,
            req.JobTitleAr,
            req.DepartmentId,
            req.SectionId,
            req.Phone,
            req.Email,
            req.IsActive,
            _clock.UtcNow.UtcDateTime,
            _currentUser.UserId);

        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpPost("{id:guid}/archive")]
    public async Task<IActionResult> Archive(Guid id, CancellationToken cancellationToken)
    {
        var emp = await _db.Employees.FirstOrDefaultAsync(e => e.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Employee), id);

        var hasActiveUser = await _db.Users.AnyAsync(u => u.EmployeeId == id && u.IsActive, cancellationToken);
        if (hasActiveUser)
        {
            throw new DomainRuleException("BR-07", "لا يمكن أرشفة الموظف لارتباطه بحساب مستخدم نشط — يرجى تجميد أو تعطيل الحساب أولاً.");
        }

        var openReferrals = await _db.CorrespondenceRoutings.CountAsync(
            r => r.ToEmployeeId == id && r.Status != RoutingStatus.Completed,
            cancellationToken);
        if (openReferrals > 0)
        {
            throw new DomainRuleException("BR-07", $"لا يمكن أرشفة الموظف لوجود ({openReferrals}) إحالة مفتوحة بعهدته.");
        }

        var openAssigned = await _db.Correspondences.CountAsync(
            c => c.AssignedEmployeeId == id && !c.IsSettled && c.Status != CorrespondenceStatus.Archived && c.Status != CorrespondenceStatus.Closed,
            cancellationToken);
        if (openAssigned > 0)
        {
            throw new DomainRuleException("BR-07", $"لا يمكن أرشفة الموظف لوجود ({openAssigned}) معاملة غير مسددة مسندة إليه.");
        }

        var utcNow = _clock.UtcNow.UtcDateTime;
        var actorId = _currentUser.UserId ?? Guid.Empty;
        emp.UpdateProfile(emp.FullNameAr, emp.JobTitleAr, emp.DepartmentId, emp.SectionId, emp.Phone, emp.Email, false, utcNow, actorId);
        emp.SoftDelete(utcNow, actorId);

        await _db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
