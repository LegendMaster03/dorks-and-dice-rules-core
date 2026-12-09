using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCompanionLifecycleTests
{
    private sealed class Authority(bool allowed = true) : INativeCompanionLifecycleAuthority, INativeCompanionInvocationAttachmentAuthority
    {
        public bool Authorizes(NativeCompanionRelationshipState state, NativeCompanionLifecycleCommand command,
            NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> entitlements,
            IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants) => allowed;
        public bool Authorizes(NativeCompanionRelationshipState state, NativeCompanionInvocationAttachmentCommand command,
            NativeCompanionCreatureFacts facts, IReadOnlyList<NativeCompanionEntitlement> entitlements,
            IReadOnlyList<NativeCompanionCapacityGrant> capacityGrants) => allowed;
    }

    private static readonly NativeCompanionCreatureFacts Facts = new("monster.owl", "beast");
    private static readonly NativeCompanionEntitlement Entitlement = new("owner", "invocation", "feature.test",
        NativeCompanionIntegration.Specialized, new(Types: ["beast"]), true,
        ProcedureIds: ["bond", "dismiss", "return", "withdraw", "deploy", "restore", "replace", "release"]);

    private static NativeCompanionLifecycleCommand Command(NativeCompanionRelationshipState state,
        NativeCompanionLifecycleOperation operation, string id, NativeCompanionRelationship? proposed = null,
        string relationshipId = "bond-1") =>
        new("event-" + state.Revision, state.Revision, state.CharacterId, relationshipId,
            new(id, "invocation", operation, NativeCompanionPersistence.Bonded), proposed);

    private static NativeCompanionRelationship NewRelationship(string id = "bond-1") =>
        new("owner", id, "monster.owl", "creature." + id, NativeCompanionPersistence.Bonded,
            NativeCompanionDeployment.Deployed, ["invocation"]);

    private static NativeCompanionLifecyclePlan Plan(NativeCompanionRelationshipState state,
        NativeCompanionLifecycleCommand command, bool authorized = true) =>
        NativeCompanionLifecycle.Plan(state, command, Facts, [Entitlement], [], new Authority(authorized));

    private static NativeCompanionRelationshipState Apply(NativeCompanionRelationshipState state,
        NativeCompanionLifecycleCommand command)
    {
        var result = Plan(state, command);
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCompanionRelationshipState>(result.State);
    }

    [Fact]
    public void BondDismissReturnWithdrawDeployPreserveIndividualIdentityAndCapacity()
    {
        var s = new NativeCompanionRelationshipState("owner", 0, []);
        s = Apply(s, Command(s, NativeCompanionLifecycleOperation.Bond, "bond", NewRelationship()));
        var initial = Assert.Single(s.Maintained);
        s = Apply(s, Command(s, NativeCompanionLifecycleOperation.Dismiss, "dismiss"));
        Assert.Equal(initial with { Deployment = NativeCompanionDeployment.Dismissed }, Assert.Single(s.Maintained));
        var other = NewRelationship("bond-2");
        Assert.Equal("capacity-exceeded", Plan(s, Command(s, NativeCompanionLifecycleOperation.Bond,
            "bond", other, other.RelationshipId)).Status);
        s = Apply(s, Command(s, NativeCompanionLifecycleOperation.Return, "return"));
        Assert.Equal(initial, Assert.Single(s.Maintained));
        s = Apply(s, Command(s, NativeCompanionLifecycleOperation.Withdraw, "withdraw"));
        s = Apply(s, Command(s, NativeCompanionLifecycleOperation.Deploy, "deploy"));
        Assert.Equal(initial, Assert.Single(s.Maintained));
        s = Apply(s, Command(s, NativeCompanionLifecycleOperation.Release, "release"));
        Assert.Empty(s.Maintained);
    }

    [Fact]
    public void UnapprovedOrStaleOperationsHaveNoCandidate()
    {
        var s = new NativeCompanionRelationshipState("owner", 0, [NewRelationship()]);
        var dismiss = Command(s, NativeCompanionLifecycleOperation.Dismiss, "dismiss");
        Assert.Null(Plan(s, dismiss, false).State);
        Assert.Equal("unauthorized", Plan(s, dismiss, false).Status);
        Assert.Equal("stale-revision", Plan(s, dismiss with { ExpectedRevision = 1 }).Status);
        Assert.Equal("unauthorized", Plan(s, dismiss with { Procedure = dismiss.Procedure with { Id = "unknown" } }).Status);
        Assert.Equal("integration-required", Plan(s, Command(s, NativeCompanionLifecycleOperation.Replace, "replace")).Status);
        Assert.Equal("integration-required", Plan(s, Command(s, NativeCompanionLifecycleOperation.Restore, "restore")).Status);
        Assert.Equal(NewRelationship().CreatureOccurrenceId, Assert.Single(s.Maintained).CreatureOccurrenceId);
    }

    [Fact]
    public void LaterInvocationAttachesWithoutDuplicatingCreatureOrGrantingCapacity()
    {
        var relationship = NewRelationship();
        var state = new NativeCompanionRelationshipState("owner", 0, [relationship]);
        var peer = Entitlement with { OccurrenceId = "other", SourceId = "feature.other", EstablishesAccess = false };
        var command = new NativeCompanionInvocationAttachmentCommand("attach", 0, "owner", "bond-1", ["other"]);
        var plan = NativeCompanionInvocationAttachment.Plan(state, command, Facts,
            [Entitlement, peer], [], new Authority());
        Assert.Equal("resolved", plan.Status);
        var next = Assert.Single(Assert.IsType<NativeCompanionRelationshipState>(plan.State).Maintained);
        Assert.Equal(relationship.CreatureOccurrenceId, next.CreatureOccurrenceId);
        Assert.Equal(relationship.RelationshipId, next.RelationshipId);
        Assert.Equal(new[] { "invocation", "other" }, next.InvocationOccurrenceIds.ToArray());
        Assert.Equal("unauthorized", NativeCompanionInvocationAttachment.Plan(state, command, Facts,
            [Entitlement, peer with { Eligibility = new(Types: ["fiend"]) }], [], new Authority()).Status);
        Assert.Equal("unauthorized", NativeCompanionInvocationAttachment.Plan(state, command, Facts,
            [Entitlement, peer], [], new Authority(false)).Status);
    }
}
