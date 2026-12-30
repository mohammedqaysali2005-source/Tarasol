using FluentAssertions;
using Tarasol.Domain.Exceptions;
using Tarasol.Domain.Services;
using Xunit;

namespace Tarasol.Domain.Tests;

public sealed class CorrespondenceCommunicationPolicyTests
{
    [Fact]
    public void ComputeAllowedPeerIds_Should_Allow_DirectAndInitialAssignors_And_Reject_UnrelatedManagers()
    {
        var mgrA = Guid.NewGuid();
        var mgrB = Guid.NewGuid();
        var mgrC = Guid.NewGuid();
        var itAdmin = Guid.NewGuid();

        var empA = Guid.NewGuid();
        var empB = Guid.NewGuid();
        var empC = Guid.NewGuid();

        var deptA = Guid.NewGuid();
        var deptB = Guid.NewGuid();
        var deptC = Guid.NewGuid();

        var empMap = new Dictionary<Guid, Guid>
        {
            [empA] = mgrA,
            [empB] = mgrB,
            [empC] = mgrC
        };
        var deptMgrMap = new Dictionary<Guid, Guid>
        {
            [deptA] = mgrA,
            [deptB] = mgrB,
            [deptC] = mgrC
        };
        var eligibleUsers = new HashSet<Guid> { mgrA, mgrB, mgrC }; // itAdmin excluded (ExcludeFromInboxes)

        var hops = new[]
        {
            new ScopedRoutingHop(Guid.NewGuid(), 1, mgrA, deptA, deptB, empB)
        };

        var peersForB = CorrespondenceCommunicationPolicy.ComputeAllowedPeerIds(
            mgrB, empB, deptB, true, mgrA, hops, empMap, deptMgrMap, eligibleUsers);

        peersForB.Select(p => p.UserId).Should().Contain(mgrA);
        peersForB.Select(p => p.UserId).Should().NotContain(mgrC);
        peersForB.Select(p => p.UserId).Should().NotContain(itAdmin);

        var actUnrelated = () => CorrespondenceCommunicationPolicy.EnsurePeerAllowed(
            mgrC, peersForB.Select(p => p.UserId).ToHashSet());
        actUnrelated.Should().Throw<DomainRuleException>()
            .Which.RuleCode.Should().Be("BR-COMM-SCOPE");
    }
}
