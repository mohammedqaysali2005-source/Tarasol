using FluentAssertions;
using FluentValidation;
using MediatR;
using Tarasol.Application.Common.Behaviors;
using Tarasol.Application.Common.Exceptions;
using Tarasol.Application.Features.Correspondences;
using Tarasol.Application.Features.Routings;
using Tarasol.Domain.Enums;
using Xunit;

namespace Tarasol.Application.Tests;

public sealed class ApplicationValidationTests
{
    [Fact]
    public void CreateCorrespondenceValidator_Validates_Required_Subject_And_Department()
    {
        var validator = new CreateCorrespondenceCommandValidator();

        var bad = new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "", "", "", null, null, null, null, null,
            PriorityLevel.Normal, SecrecyLevel.Public, Guid.Empty, null, null, 0, true);
        var badRes = validator.Validate(bad);
        badRes.IsValid.Should().BeFalse();

        var good = new CreateCorrespondenceCommand(
            CorrespondenceDirection.Inbound, "معاملة إدارية", "جهة خارجية",
            "موضوع رسمي مكتمل", null, null, null, null, null,
            PriorityLevel.Normal, SecrecyLevel.Public, Guid.NewGuid(), null, null, 5, true);
        validator.Validate(good).IsValid.Should().BeTrue();
    }

    [Fact]
    public void CreateRoutingBatchValidator_Requires_NonEmpty_Targets_And_Instructions()
    {
        var validator = new CreateRoutingBatchValidator();

        var empty = new CreateRoutingBatchCommand(Guid.NewGuid(), []);
        validator.Validate(empty).IsValid.Should().BeFalse();

        var valid = new CreateRoutingBatchCommand(
            Guid.NewGuid(),
            [new RoutingTargetRequest(Guid.NewGuid(), null, null, true, RoutingActionType.Forward, "للمراجعة", 5)]);
        validator.Validate(valid).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task ValidationBehavior_Throws_ValidationException_On_Invalid_Request_And_Passes_Valid()
    {
        var validators = new IValidator<CreateRoutingBatchCommand>[] { new CreateRoutingBatchValidator() };
        var behavior = new ValidationBehavior<CreateRoutingBatchCommand, IReadOnlyList<Guid>>(validators);

        var invalidCmd = new CreateRoutingBatchCommand(Guid.Empty, []);
        var act = () => behavior.Handle(invalidCmd, () => Task.FromResult<IReadOnlyList<Guid>>([]), CancellationToken.None);
        await act.Should().ThrowAsync<ValidationException>();

        var expectedId = Guid.NewGuid();
        var validCmd = new CreateRoutingBatchCommand(
            Guid.NewGuid(),
            [new RoutingTargetRequest(Guid.NewGuid(), null, null, true, RoutingActionType.Forward, "تنفيذ", 3)]);
        var result = await behavior.Handle(validCmd, () => Task.FromResult<IReadOnlyList<Guid>>([expectedId]), CancellationToken.None);
        result.Should().Equal([expectedId]);
    }

    [Fact]
    public void Application_Exceptions_And_PagedResult_Behave_Accurately()
    {
        var id = Guid.NewGuid();
        var notFound = new NotFoundException("Correspondence", id);
        notFound.Message.Should().Contain("Correspondence").And.Contain(id.ToString());

        var forbidden = new ForbiddenAccessException("BR-06", "ممنوع");
        forbidden.RuleCode.Should().Be("BR-06");

        var locked = new AccountLockedException(900);
        locked.RetryAfterSeconds.Should().Be(900);

        var conflict = new ConcurrencyConflictException();
        conflict.Message.Should().Contain("مستخدم آخر");

        var page = new Tarasol.Application.Common.Models.PagedResult<string>(["A", "B"], 2, 10, 25);
        page.TotalPages.Should().Be(3);
        page.HasPreviousPage.Should().BeTrue();
        page.HasNextPage.Should().BeTrue();
    }
}
