using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tarasol.Application.Common.Interfaces;
using Tarasol.Domain.Constants;
using Tarasol.Domain.Entities.Core;
using Tarasol.Domain.Entities.Iam;
using Tarasol.Domain.Enums;
using Tarasol.Infrastructure.Persistence;
using Xunit;

namespace Tarasol.Integration.Tests;

[CollectionDefinition("AuthSecurityWebApp")]
public sealed class AuthSecurityWebAppCollection : ICollectionFixture<TarasolApiWebAppFactory>
{
}

public sealed class TarasolApiWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly string AuthTestConnectionString = IntegrationTestDatabase.CreateConnectionString("Auth");

    public const string SeedPassword = "Tarasol@Test2026!";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:DefaultConnection", AuthTestConnectionString);
        builder.UseSetting("Database:AutoInitializeOnStartup", "false");
        builder.UseSetting("Seed:BootstrapPassword", SeedPassword);
        builder.UseSetting("Jwt:Issuer", "Tarasol.Api");
        builder.UseSetting("Jwt:Audience", "Tarasol.Clients");
        builder.UseSetting("Jwt:SigningKey", "Tarasol_Integration_Test_SigningKey_AtLeast32Bytes_2026!!");
        builder.UseSetting("Jwt:AccessTokenMinutes", "15");
        builder.UseSetting("Jwt:RefreshTokenHours", "8");
        builder.UseSetting("RateLimiting:LoginPerMinute", "500");
        builder.UseSetting("RateLimiting:RefreshPerMinute", "500");
        builder.UseSetting("RateLimiting:SetupPerMinute", "100");
        builder.UseSetting("RateLimiting:VerifyPerMinute", "500");
    }

    public async Task InitializeAsync()
    {
        await IntegrationTestDatabase.DropDatabaseAsync(AuthTestConnectionString);

        // Accessing Services triggers host build before initializing DB
        using var scope = Services.CreateScope();
        await SqlDatabaseBootstrap.EnsureDatabaseInitializedAsync(scope.ServiceProvider, seedDemoData: true);
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await IntegrationTestDatabase.DropDatabaseAsync(AuthTestConnectionString);
    }
}

[Collection("AuthSecurityWebApp")]
public sealed class AuthAndSecurityPhase4Tests
{
    private readonly TarasolApiWebAppFactory _factory;

    public AuthAndSecurityPhase4Tests(TarasolApiWebAppFactory factory)
    {
        _factory = factory;
    }

    private async Task<AuthLoginResponse> LoginAsAsync(HttpClient client, string username, string password, string clientApp = "DesktopWpf")
    {
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest(username, password, clientApp, "TestHost"));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, $"login failed for {username}: {await resp.Content.ReadAsStringAsync()}");
        var data = await resp.Content.ReadFromJsonAsync<AuthLoginResponse>();
        data.Should().NotBeNull();
        return data!;
    }

    [Fact]
    public async Task Login_Should_Accept_TextUsername_And_Reject_NumericId_With_Unified_Error()
    {
        var client = _factory.CreateClient();

        var ok = await LoginAsAsync(client, "admin.sys1", TarasolApiWebAppFactory.SeedPassword, "AdminWeb");
        ok.User.Username.Should().Be("admin.sys1");
        ok.User.RoleCode.Should().Be(RoleCodes.ItSystemAdmin);
        ok.User.EffectivePermissions.Should().HaveCount(31);
        ok.User.EffectivePermissions.Should().Contain("Correspondence.Sign");

        // Numeric employee ID or bad credentials must return identical unified 401 message
        var numericResp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("0001", TarasolApiWebAppFactory.SeedPassword, "DesktopWpf"));
        var wrongPwdResp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("admin.sys1", "WrongPass#999", "AdminWeb"));
        var unknownUserResp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("nonexistent.user", "WrongPass#999", "DesktopWpf"));

        numericResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        wrongPwdResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        unknownUserResp.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var bodyNumeric = await numericResp.Content.ReadAsStringAsync();
        var bodyWrongPwd = await wrongPwdResp.Content.ReadAsStringAsync();
        var bodyUnknown = await unknownUserResp.Content.ReadAsStringAsync();
        bodyNumeric.Should().Be(bodyUnknown);
        bodyWrongPwd.Should().Be(bodyUnknown);
        bodyNumeric.Should().Contain("بيانات الدخول غير صحيحة");

        // Reset failed login counter for admin.sys1 so other tests are clean
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var u = await db.Users.FirstAsync(x => x.Username == "admin.sys1");
        u.Unlock(DateTime.UtcNow, u.Id);
        await db.SaveChangesAsync();

        // LoginLogs must record both failed and successful attempts
        var logged = await db.LoginLogs.CountAsync(l => l.UsernameAttempted == "0001" && !l.Succeeded);
        logged.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task AdminWeb_Portal_Login_Should_Reject_NonAdmin_Employee_With_403()
    {
        var client = _factory.CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("clerk.inbox", TarasolApiWebAppFactory.SeedPassword, "AdminWeb"));
        resp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task BruteForce_Should_Lockout_Account_After_5_Failed_Attempts_Returning_423()
    {
        var client = _factory.CreateClient();

        // Attempt 1..4 fail with 401
        for (var i = 0; i < 4; i++)
        {
            var r = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("audit.officer", $"BadPwd!{i}", "DesktopWpf"));
            r.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        // Attempt 5 triggers 15-minute lockout => 423 Locked
        var fifth = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("audit.officer", "BadPwd!5", "DesktopWpf"));
        ((int)fifth.StatusCode).Should().Be(423);

        // Even the CORRECT password is blocked with 423 during lockout
        var correctDuringLock = await client.PostAsJsonAsync("/api/auth/login", new AuthLoginRequest("audit.officer", TarasolApiWebAppFactory.SeedPassword, "DesktopWpf"));
        ((int)correctDuringLock.StatusCode).Should().Be(423);

        // Unlock cleanup
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var user = await db.Users.FirstAsync(u => u.Username == "audit.officer");
        user.Unlock(DateTime.UtcNow, user.Id);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task RefreshToken_Rotation_And_Logout_Revocation_Should_Invalidate_Tokens_Immediately()
    {
        var client = _factory.CreateClient();
        var login = await LoginAsAsync(client, "admin.sys2", TarasolApiWebAppFactory.SeedPassword, "AdminWeb");

        // 1. Access /api/auth/me works
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        var me1 = await client.GetAsync("/api/auth/me");
        me1.StatusCode.Should().Be(HttpStatusCode.OK);

        // 2. Refresh issues new pair & invalidates old refresh token
        var refResp = await client.PostAsJsonAsync("/api/auth/refresh", new AuthRefreshRequest(login.RefreshToken));
        refResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = await refResp.Content.ReadFromJsonAsync<AuthLoginResponse>();
        rotated!.RefreshToken.Should().NotBe(login.RefreshToken);

        // Replay old rotated refresh token triggers Reuse Detection (M1-S03) and revokes the entire session
        var replayOldRefresh = await client.PostAsJsonAsync("/api/auth/refresh", new AuthRefreshRequest(login.RefreshToken));
        replayOldRefresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rotated.AccessToken);
        var meAfterReplay = await client.GetAsync("/api/auth/me");
        meAfterReplay.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 3. Fresh login + explicit Logout immediately revokes active JWT via SessionValidationMiddleware
        client.DefaultRequestHeaders.Authorization = null;
        var freshLogin = await LoginAsAsync(client, "admin.sys2", TarasolApiWebAppFactory.SeedPassword, "AdminWeb");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", freshLogin.AccessToken);
        var logoutResp = await client.PostAsync("/api/auth/logout", null);
        logoutResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var meAfterLogout = await client.GetAsync("/api/auth/me");
        meAfterLogout.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ItAdminOnly_Policy_Should_Reject_Regular_Employees_With_403()
    {
        var adminClient = _factory.CreateClient();
        var adminLogin = await LoginAsAsync(adminClient, "admin.sys1", TarasolApiWebAppFactory.SeedPassword, "AdminWeb");
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminLogin.AccessToken);
        var okAdmin = await adminClient.GetAsync("/api/admin/roles");
        okAdmin.StatusCode.Should().Be(HttpStatusCode.OK);

        var empClient = _factory.CreateClient();
        var empLogin = await LoginAsAsync(empClient, "chairman", TarasolApiWebAppFactory.SeedPassword, "DesktopWpf");
        empClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", empLogin.AccessToken);
        var forbiddenEmp = await empClient.GetAsync("/api/admin/roles");
        forbiddenEmp.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ChangePassword_Should_Enforce_Complexity_5PasswordHistory_And_MustChangePassword_Gate()
    {
        Guid tempUserId;
        var username = $"temp.pwd.{Random.Shared.Next(100, 999)}";
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var dept = await db.Departments.FirstAsync();
            var role = await db.RoleTemplates.FirstAsync(r => r.Code == RoleCodes.RegistryClerk);

            var emp = new Employee($"EMP-T-{Random.Shared.Next(1000, 9999)}", "موظف اختبار كلمة المرور", "موظف", dept.Id, null, null, null, DateTime.UtcNow);
            db.Employees.Add(emp);
            await db.SaveChangesAsync();

            var (h, s) = hasher.HashPassword("StartPass#2026!");
            var user = new User(emp.Id, username, h, s, role.Id, RlsScopeLevel.Department, SecrecyLevel.Public, false, mustChangePassword: true, excludeFromInboxes: false, DateTime.UtcNow);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            db.PasswordHistories.Add(new PasswordHistory(user.Id, h, s, DateTime.UtcNow));
            await db.SaveChangesAsync();
            tempUserId = user.Id;
        }

        var client = _factory.CreateClient();
        var login = await LoginAsAsync(client, username, "StartPass#2026!", "DesktopWpf");
        login.User.MustChangePassword.Should().BeTrue();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);

        // Hitting non-allowlisted endpoint while MustChangePassword == true must return 403 BR-MUST-CHANGE-PASSWORD
        var blocked = await client.GetAsync("/api/admin/roles");
        blocked.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await blocked.Content.ReadAsStringAsync()).Should().Contain("BR-MUST-CHANGE-PASSWORD");

        // Weak password fails with 422 DomainRuleException
        var weak = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest("StartPass#2026!", "weak"));
        weak.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Reuse current/history password fails with 422 DomainRuleException
        var reuseCurrent = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest("StartPass#2026!", "StartPass#2026!"));
        reuseCurrent.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        // Change through 5 distinct passwords, verify 6th attempt reusing the first fails
        var passwords = new[]
        {
            "SecondPass#2026!",
            "ThirdPass#2026!",
            "FourthPass#2026!",
            "FifthPass#2026!",
            "SixthPass#2026!"
        };
        var current = "StartPass#2026!";
        foreach (var next in passwords)
        {
            var cp = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(current, next));
            cp.StatusCode.Should().Be(HttpStatusCode.NoContent);
            current = next;
        }

        var meAfter = await client.GetAsync("/api/auth/me");
        var meDto = await meAfter.Content.ReadFromJsonAsync<CurrentUserProfileDto>();
        meDto!.MustChangePassword.Should().BeFalse();

        // Trying to reuse one of the last 5 passwords (ThirdPass#2026!) must be rejected
        var reuseHistory = await client.PostAsJsonAsync("/api/auth/change-password", new ChangePasswordRequest(current, "ThirdPass#2026!"));
        reuseHistory.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await reuseHistory.Content.ReadAsStringAsync()).Should().Contain("BR-PWD-REUSE");

        tempUserId.Should().NotBeEmpty();
    }

    [Fact]
    public async Task EffectivePermissionResolver_Should_Honor_Grant_And_Deny_UserOverrides()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var resolver = scope.ServiceProvider.GetRequiredService<IEffectivePermissionResolver>();

        var clerk = await db.Users.FirstAsync(u => u.Username == "clerk.inbox");
        var inboxRead = await db.Permissions.FirstAsync(p => p.Code == "Inbox.Read");
        var archiveDelete = await db.Permissions.FirstAsync(p => p.Code == "Archive.Delete");

        // Baseline: clerk has Inbox.Read via role, lacks Archive.Delete
        (await resolver.HasPermissionAsync(clerk.Id, "Inbox.Read")).Should().BeTrue();
        (await resolver.HasPermissionAsync(clerk.Id, "Archive.Delete")).Should().BeFalse();

        // Add Deny override for Inbox.Read & Grant override for Archive.Delete
        db.UserPermissionOverrides.AddRange(
            new UserPermissionOverride(clerk.Id, inboxRead.Id, isGranted: false, "حجب مؤقت للتحقق", clerk.Id, DateTime.UtcNow),
            new UserPermissionOverride(clerk.Id, archiveDelete.Id, isGranted: true, "تفويض استثنائي", clerk.Id, DateTime.UtcNow));
        await db.SaveChangesAsync();

        (await resolver.HasPermissionAsync(clerk.Id, "Inbox.Read")).Should().BeFalse();
        (await resolver.HasPermissionAsync(clerk.Id, "Archive.Delete")).Should().BeTrue();
    }

    [Fact]
    public async Task CorrespondenceVisibilityFilter_Should_Enforce_4LevelRls_Clearance_And_Years()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TarasolDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IServerClock>();

        var parentDept = await db.Departments.FirstAsync(d => d.Code == "DEP-ADM");
        var otherDept = await db.Departments.FirstAsync(d => d.Code == "DEP-FIN");
        var sec1 = await db.Sections.FirstAsync(s => s.Code == "SEC-ADM-01");
        var sec2 = await db.Sections.FirstAsync(s => s.Code == "SEC-ADM-02");

        // Create child department under DEP-ADM
        var childDept = new Department("DEP-ADM-SUB", "إدارة فرعية للوثائق", parentDept.Id, 99, DateTime.UtcNow);
        db.Departments.Add(childDept);
        await db.SaveChangesAsync();

        var regUser = await db.Users.FirstAsync(u => u.Username == "clerk.inbox");

        var cSec1 = new Correspondence("IN-1448-R1", 7001, 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "شأن قسم 1 عام", null, null, null, null, null, DateTime.UtcNow, "1448-01-01", PriorityLevel.Normal, SecrecyLevel.Public, parentDept.Id, sec1.Id, null, Guid.NewGuid(), null, null, false);
        var cSec2 = new Correspondence("IN-1448-R2", 7002, 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "شأن قسم 2 عام", null, null, null, null, null, DateTime.UtcNow, "1448-01-01", PriorityLevel.Normal, SecrecyLevel.Public, parentDept.Id, sec2.Id, null, Guid.NewGuid(), null, null, false);
        var cChild = new Correspondence("IN-1448-R3", 7003, 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "شأن إدارة فرعية", null, null, null, null, null, DateTime.UtcNow, "1448-01-01", PriorityLevel.Normal, SecrecyLevel.Public, childDept.Id, null, null, Guid.NewGuid(), null, null, false);
        var cTopSecret = new Correspondence("IN-1448-R4", 7004, 1448, CorrespondenceDirection.Inbound, "قرار", "داخلي", "وثيقة سرية للغاية", null, null, null, null, null, DateTime.UtcNow, "1448-01-01", PriorityLevel.VeryUrgent, SecrecyLevel.TopSecret, parentDept.Id, sec1.Id, null, Guid.NewGuid(), null, null, false);
        var cOtherDept = new Correspondence("IN-1448-R5", 7005, 1448, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "شأن الإدارة الأخرى", null, null, null, null, null, DateTime.UtcNow, "1448-01-01", PriorityLevel.Normal, SecrecyLevel.Public, otherDept.Id, null, null, Guid.NewGuid(), null, null, false);
        var cYear1445Denied = new Correspondence("IN-1445-R6", 7006, 1445, CorrespondenceDirection.Inbound, "خطاب", "خارجي", "أرشيف سنة غير مخولة", null, null, null, null, null, DateTime.UtcNow, "1445-01-01", PriorityLevel.Normal, SecrecyLevel.Public, parentDept.Id, sec1.Id, null, Guid.NewGuid(), null, null, false);

        db.Correspondences.AddRange(cSec1, cSec2, cChild, cTopSecret, cOtherDept, cYear1445Denied);
        await db.SaveChangesAsync();

        // Level 1 (SectionOnly) on SEC-ADM-01 with Secrecy=Restricted(2): sees cSec1 ONLY (not cSec2, not cChild, not cTopSecret, not cOtherDept, not cYear1445)
        var lvl1Filter = new Tarasol.Infrastructure.Security.CorrespondenceVisibilityFilter(db, new TestUserContext(regUser.Id, parentDept.Id, sec1.Id, 1, 2));
        var lvl1Ids = await (await lvl1Filter.ApplyVisibilityFilterAsync(db.Correspondences.AsNoTracking())).Select(c => c.RegistryNumber).ToListAsync();
        lvl1Ids.Should().Contain("IN-1448-R1").And.NotContain(["IN-1448-R2", "IN-1448-R3", "IN-1448-R4", "IN-1448-R5", "IN-1445-R6"]);

        // Level 2 (Department) on DEP-ADM with Secrecy=Restricted(2): sees cSec1 + cSec2, still excludes cChild, cTopSecret, cOtherDept
        var lvl2Filter = new Tarasol.Infrastructure.Security.CorrespondenceVisibilityFilter(db, new TestUserContext(regUser.Id, parentDept.Id, sec1.Id, 2, 2));
        var lvl2Ids = await (await lvl2Filter.ApplyVisibilityFilterAsync(db.Correspondences.AsNoTracking())).Select(c => c.RegistryNumber).ToListAsync();
        lvl2Ids.Should().Contain(["IN-1448-R1", "IN-1448-R2"]).And.NotContain(["IN-1448-R3", "IN-1448-R4", "IN-1448-R5", "IN-1445-R6"]);

        // Level 3 (DepartmentAndChildren) with Secrecy=TopSecret(4): sees cSec1, cSec2, cChild, cTopSecret; still excludes cOtherDept and unauthorized year 1445
        var lvl3Filter = new Tarasol.Infrastructure.Security.CorrespondenceVisibilityFilter(db, new TestUserContext(regUser.Id, parentDept.Id, sec1.Id, 3, 4));
        var lvl3Ids = await (await lvl3Filter.ApplyVisibilityFilterAsync(db.Correspondences.AsNoTracking())).Select(c => c.RegistryNumber).ToListAsync();
        lvl3Ids.Should().Contain(["IN-1448-R1", "IN-1448-R2", "IN-1448-R3", "IN-1448-R4"]).And.NotContain(["IN-1448-R5", "IN-1445-R6"]);

        // Level 4 (AuthorityWide) with Secrecy=TopSecret(4): sees all 1448 including cOtherDept, still excludes unauthorized year 1445
        var lvl4Filter = new Tarasol.Infrastructure.Security.CorrespondenceVisibilityFilter(db, new TestUserContext(regUser.Id, parentDept.Id, sec1.Id, 4, 4));
        var lvl4Ids = await (await lvl4Filter.ApplyVisibilityFilterAsync(db.Correspondences.AsNoTracking())).Select(c => c.RegistryNumber).ToListAsync();
        lvl4Ids.Should().Contain(["IN-1448-R1", "IN-1448-R2", "IN-1448-R3", "IN-1448-R4", "IN-1448-R5"]).And.NotContain("IN-1445-R6");
    }

    private sealed class TestUserContext(Guid userId, Guid deptId, Guid secId, byte rlsScope, byte clearance) : ICurrentUserService
    {
        public Guid? UserId => userId;
        public Guid? SessionId => Guid.NewGuid();
        public Guid? EmployeeId => null;
        public Guid? DepartmentId => deptId;
        public Guid? SectionId => secId;
        public string? Username => "rls.tester";
        public string? RoleCode => RoleCodes.DepartmentManager;
        public bool IsAdminApp => false;
        public byte RlsScopeLevel => rlsScope;
        public byte ClearanceLevel => clearance;
        public bool MustChangePassword => false;
        public string? IpAddress => "127.0.0.1";
        public bool IsAuthenticated => true;
    }
}
