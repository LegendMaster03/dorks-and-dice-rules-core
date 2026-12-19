using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeGrapplerFeatTests
{
    private sealed class Owner(NativeCatalogSnapshot catalog, NativeRecipientFeatEvidence evidence)
        : INativeGrapplerFeatAuthority, INativeGrappleAuthority
    {
        public bool BindActor { get; set; } = true;
        public NativeRecipientFeatEvidence? Load(NativeRecipientFeatScope scope) =>
            scope == evidence.Scope ? evidence : null;
        public bool AuthorizesAcquisition(NativeRecipientFeatEvidence s, NativeRecipientFeatCommand c) => false;
        public bool AuthorizesGrapplerThrow(NativeRecipientFeatScope s, NativeGrappleState state,
            NativeCombatActivityState activity, NativeGrappleCommand c, NativeGrappleHold hold) =>
            BindActor && s == evidence.Scope && c.ActorId == "holder";
        public NativeGrappleCapabilityGrant? LoadCapability(NativeGrappleState state,
            NativeCombatActivityState a, NativeGrappleCommand c) =>
            NativeGrapplerFeat.LoadThrowCapability(catalog, evidence.Scope, state, a, c, this);
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest c) => true;
    }

    [Fact]
    public void EarnedFeatGrantsExactOrdinaryThrowThroughExistingGrapplePayment()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(Path.Combine(dir.FullName, "data", "rulesets"), "first-party-001"));
        var scope = new NativeRecipientFeatScope(Guid.NewGuid(), Guid.NewGuid(), 1, catalog.RulesetId, catalog.Fingerprint);
        const string opportunity = "general-feat:character-level:4";
        var evidence = new NativeRecipientFeatEvidence(scope,
            [new("earned", "feat.grappler", opportunity, NativeGeneralFeatProgression.RuleId, 1)], ["earned"], [opportunity]);
        var owner = new Owner(catalog, evidence);
        var emptyOwner = new Owner(catalog, evidence with { ActiveReceipts = [], AcceptedEventIds = [], ConsumedOpportunityIds = [] });
        var state = new NativeGrappleState("scene", 0,
            [new("selected", "holder", "target", "left-hand"), new("unrelated", "ally", "target", "hand")]);
        var a = NativeCombatActivityResolution.Initialize("scene", "holder", NativeActionBudgetExperiment.Independent).State!;
        a = NativeCombatActivityResolution.Plan(a, new("start", a.Revision, "scene", "holder", "turn", "initiative", NativeCombatActivityKind.StartTurn), owner).State!;
        a = NativeCombatActivityResolution.Plan(a, new("seq", a.Revision, "scene", "holder", a.TurnId, "attack", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction), owner).State!;
        var c = new NativeGrappleCommand("toss", state.Revision, a.Revision, "holder", "target", "feat.grappler",
            NativeGrappleOperation.Throw, "selected", AttackSequenceId: "seq", ThrowDistance: 5,
            Contest: new("scene", "contest", "feat.grappler", NativePhysicalContestKind.Grapple,
                new("holder", "size.medium", 18, 0, 0, 0, 0), new("target", "size.medium", 10, 0, 0, 0, 0)));
        Assert.Null(owner.LoadCapability(state, a, c with { Operation = NativeGrappleOperation.Pin }));
        Assert.Null(owner.LoadCapability(state, a, c with { HoldId = "unrelated" }));
        Assert.Null(owner.LoadCapability(state, a, c with { ExpectedRevision = 1 }));
        var weapon = new NativeGrappleWeaponBinding("weapon", 0, "profile", "trait.equipment.wrap", ["left-hand"]);
        Assert.Null(owner.LoadCapability(state with { Holds = [state.Holds[0] with { LimbId = null, Weapon = weapon }, state.Holds[1]] }, a, c));
        Assert.Equal("ineligible", NativeGrappleResolution.Plan(state, a, c, emptyOwner).Status);
        owner.BindActor = false;
        Assert.Equal("ineligible", NativeGrappleResolution.Plan(state, a, c, owner).Status);
        owner.BindActor = true;
        var result = NativeGrappleResolution.Plan(state, a, c, owner);
        Assert.Equal("resolved", result.Status);
        Assert.True(result.Succeeded);
        Assert.Equal("unrelated", Assert.Single(result.State!.Holds).Id);
        Assert.Equal(5m, result.Position!.Distance);
        Assert.Contains(result.Conditions!, x => x is { ConditionId: "condition.prone", Add: true });
        Assert.Equal(0, result.ActivityState!.AttackSequences[0].Remaining);
    }
}
