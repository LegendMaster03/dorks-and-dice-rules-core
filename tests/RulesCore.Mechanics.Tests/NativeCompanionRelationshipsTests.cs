using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCompanionRelationshipsTests
{
    private static NativeCompanionEntitlement Entitlement(string id, NativeCompanionEligibility rule,
        bool access = true) => new("owner", id, "feature." + id, NativeCompanionIntegration.Specialized, rule, access);

    private static NativeCompanionRelationship Relationship(string id, NativeCompanionDeployment deployment) =>
        new("owner", id, "monster.owl", "individual." + id, NativeCompanionPersistence.Bonded, deployment, ["a"]);

    [Fact]
    public void OrdinaryCreatureRequiresEligibleAccessAndNoCompanionSpecificDefinition()
    {
        var facts = new NativeCompanionCreatureFacts("monster.owl", "beast", "tiny", 0m, 1);
        var rule = new NativeCompanionEligibility(Types: ["beast"], MaximumChallengeRating: 0.25m);
        Assert.False(NativeCompanionRelationships.HasAccess("owner", facts, []));
        Assert.False(NativeCompanionRelationships.HasAccess("owner", facts, [Entitlement("a", rule, false)]));
        Assert.True(NativeCompanionRelationships.HasAccess("owner", facts, [Entitlement("a", rule)]));
    }

    [Fact]
    public void PeerInvocationsRetainIndependentEligibilityRegardlessOfOrder()
    {
        var facts = new NativeCompanionCreatureFacts("monster.owl", "beast");
        var a = Entitlement("a", new(Types: ["beast"]));
        var b = Entitlement("b", new(Types: ["fiend"]));
        var c = Entitlement("c", new(DefinitionIds: ["monster.owl"]), false);
        var d = Entitlement("d", new(MaximumHitDice: 2));
        var first = NativeCompanionRelationships.EvaluateInvocations("owner", facts, [a,b,c,d]);
        var reversed = NativeCompanionRelationships.EvaluateInvocations("owner", facts, [d,c,b,a]);
        Assert.Equal(first.ToArray(), reversed.ToArray());
        Assert.Equal(new[] { NativeCompanionEligibilityStatus.Eligible, NativeCompanionEligibilityStatus.Ineligible,
            NativeCompanionEligibilityStatus.Eligible, NativeCompanionEligibilityStatus.Unresolved },
            first.Select(x => x.Status).ToArray());
        Assert.True(NativeCompanionRelationships.HasAccess("owner", facts, [d,c,b,a]));
    }

    [Fact]
    public void UnknownCapabilityIsNotProofOfAbsence()
    {
        var facts = new NativeCompanionCreatureFacts("monster.owl");
        var rule = new NativeCompanionEligibility(ProhibitedCapabilities: ["special"]);
        Assert.Equal(NativeCompanionEligibilityStatus.Unresolved, NativeCompanionRelationships.Evaluate(rule, facts));
        Assert.Equal(NativeCompanionEligibilityStatus.Eligible,
            NativeCompanionRelationships.Evaluate(rule, facts with { Capabilities = new HashSet<string>() }));
        Assert.Equal(NativeCompanionEligibilityStatus.Ineligible,
            NativeCompanionRelationships.Evaluate(rule, facts with { Capabilities = new HashSet<string> { "special" } }));
    }

    [Fact]
    public void CapacityIsCharacterWideAndDismissedBondStillCounts()
    {
        var capacity = NativeCompanionRelationships.ResolveCapacity("owner", []);
        var first = Relationship("a", NativeCompanionDeployment.Dismissed);
        var second = Relationship("b", NativeCompanionDeployment.Deployed);
        Assert.Equal("resolved", NativeCompanionRelationships.CheckCapacity("owner", [first], [], capacity));
        Assert.Equal("capacity-exceeded", NativeCompanionRelationships.CheckCapacity("owner", [first, second], ["b"], capacity));
        var expanded = NativeCompanionRelationships.ResolveCapacity("owner",
            [new("owner", "verified-capacity", new(2, 1, 1))]);
        Assert.Equal("resolved", NativeCompanionRelationships.CheckCapacity("owner", [first, second], ["b"], expanded));
        Assert.Equal("capacity-exceeded", NativeCompanionRelationships.CheckCapacity("owner",
            [first with { Deployment = NativeCompanionDeployment.Deployed }, second], ["b"], expanded));
        Assert.Equal("invalid-input", NativeCompanionRelationships.CheckCapacity("owner", [first], ["a"], expanded));
    }

    [Fact]
    public void CapacityConflictsAndDuplicateCreatureOccurrencesFailClosed()
    {
        var a = new NativeCompanionCapacityGrant("owner", "a", new(2, 2, 1));
        var b = new NativeCompanionCapacityGrant("owner", "b", new(3, 2, 1));
        Assert.Equal("unresolved-capacity-composition", NativeCompanionRelationships.ResolveCapacity("owner", [a,b]).Status);
        var capacity = NativeCompanionRelationships.ResolveCapacity("owner", [a]);
        var first = Relationship("a", NativeCompanionDeployment.Deployed);
        var second = Relationship("b", NativeCompanionDeployment.Deployed);
        Assert.Equal("invalid-input", NativeCompanionRelationships.CheckCapacity("owner",
            [first, second with { CreatureOccurrenceId = first.CreatureOccurrenceId }], [], capacity));
        Assert.Equal("capacity-exceeded", NativeCompanionRelationships.CheckCapacity("owner",
            [first, second], ["a","b"], capacity));
    }
}
