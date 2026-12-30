using FluentAssertions;
using NSubstitute;
using Tarasol.Desktop.Wpf.Api;
using Tarasol.Desktop.Wpf.Services;
using Tarasol.Desktop.Wpf.ViewModels;
using Xunit;

namespace Tarasol.Desktop.Tests;

[Collection("WpfAppCollection")]
public sealed class Phase02LookupAndAtomicTests
{
    [Fact]
    public async Task CorrespondenceCard_Loads_Classification_SourceType_And_LockReason_Lookups_Dynamically()
    {
        var api = Substitute.For<ITarasolApiClient>();
        var deptId = Guid.NewGuid();
        api.GetDepartmentsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DepartmentDto>>([new DepartmentDto(deptId, "DEP-1", "الإدارة", null, [])]));
        api.GetEmployeesAsync(Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<EmployeeDto>>([]));
        api.GetExternalEntitiesAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ExternalEntityDto>>([]));
        api.GetLookupsAsync(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<LookupItemDto>>([
                new LookupItemDto(Guid.NewGuid(), "Classification", "CLS-1", "وثيقة إدارية مخصصة", 1),
                new LookupItemDto(Guid.NewGuid(), "SourceType", "SRC-1", "مصدر مخصص من الإدارة", 1),
                new LookupItemDto(Guid.NewGuid(), "LockReason", "LCK-1", "قفل لمراجعة القيادة", 1)
            ]));

        var session = new SessionContext();
        session.SetLoginSession(new AuthLoginResponse(
            "jwt", "ref", DateTimeOffset.UtcNow.AddMinutes(15), DateTimeOffset.UtcNow.AddHours(8),
            new CurrentUserProfileDto(
                Guid.NewGuid(), Guid.NewGuid(), "u1", "موظف", "باحث", deptId, "الإدارة", null, null,
                "RegistryClerk", "موظف قيد", false, 4, 4, false, [1448], ["Inbox.Create"], DateTimeOffset.UtcNow, "1448-07-08")));

        var vm = new CorrespondenceCardViewModel(api, session);
        await vm.InitializeCreateAsync(CorrespondenceDirection.Inbound);

        vm.ClassificationOptions.Should().Contain("وثيقة إدارية مخصصة");
        vm.ClassificationOptions.Should().NotContain("مصدر مخصص من الإدارة");
        vm.SourceTypeOptions.Should().Equal(["مصدر مخصص من الإدارة"]);
        vm.LockReasonOptions.Should().Equal(["قفل لمراجعة القيادة"]);
    }
}
