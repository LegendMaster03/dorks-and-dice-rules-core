using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeConditionOccurrenceResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeConditionOccurrenceAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeConditionOccurrenceSnapshot snapshot,
            NativeConditionOccurrenceCommand command, NativeConditionOccurrencePlan candidate) => allow;
    }
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog not found.");
    }
    private static NativeConditionOccurrenceSnapshot State(NativeCatalogSnapshot catalog,
        params NativeConditionOccurrence[] roots) =>
        new("encounter", catalog.RulesetId, catalog.Fingerprint, 0, roots);
    private static NativeConditionOccurrence O(string id, string source) => new("target", "condition." + id, source);
    private static NativeConditionOccurrencePlan Apply(NativeCatalogSnapshot catalog,
        NativeConditionOccurrenceSnapshot state, params NativeConditionOccurrenceChange[] changes)
    {
        var result = NativeConditionOccurrenceResolution.Plan(catalog, state,
            new("event-" + state.Revision, state.ScopeId, state.Revision, changes), new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.NotNull(result.Snapshot);
        return result;
    }
    [Fact]
    public void HealthConditionsExpandAndRecoveryRetainsProneAndIndependentSources()
    {
        var catalog = Catalog();
        var s = State(catalog, O("helpless", "spell"));
        var result = Apply(catalog, s, NativeConditionOccurrenceChange.From(
            new NativeHealthConditionChange("target", "condition.unconscious", "hp", true)));
        Assert.Equal(2, result.Snapshot!.Roots.Count);
        Assert.Contains(result.Contributions!, x => x.Root == O("unconscious", "hp") &&
            x.EffectiveConditionId == "condition.incapacitated");
        Assert.Equal("drop-held-objects", Assert.Single(result.OnApply!).EventKind);
        Assert.Equal(new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp"),
            Assert.Single(result.ConcentrationEnds!));
        result = Apply(catalog, result.Snapshot, NativeConditionOccurrenceChange.From(
            new NativeHealthConditionChange("target", "condition.unconscious", "hp", false)));
        Assert.Contains(O("prone", "hp"), result.Snapshot!.Roots);
        Assert.Contains(O("helpless", "spell"), result.Snapshot.Roots);
        Assert.DoesNotContain(result.Contributions!, x => x.EffectiveConditionId == "condition.incapacitated");
        Assert.Empty(result.OnApply!);
        Assert.Empty(result.ConcentrationEnds!);
        Assert.Single(s.Roots);
    }
    [Fact]
    public void PinRequiresIndependentLinkedGrappleAndEscapePreservesOtherHolds()
    {
        var catalog = Catalog();
        var s = State(catalog, O("grappled", "hold-a"), O("grappled", "hold-b"));
        var missing = NativeConditionOccurrenceResolution.Plan(catalog, s,
            new("bad-pin", s.ScopeId, 0, [new(O("pinned", "hold-c"), true)]), new Authority());
        Assert.Equal("adjudication-required", missing.Status);
        Assert.Null(missing.Snapshot);
        var result = Apply(catalog, s, NativeConditionOccurrenceChange.From(
            new NativeGrappleConditionChange("target", "condition.pinned", "hold-a", true)));
        Assert.Contains(result.Contributions!, x => x.Root == O("pinned", "hold-a") &&
            x.EffectiveConditionId == "condition.grappled");
        Assert.DoesNotContain(result.Contributions!, x => x.EffectiveConditionId == "condition.helpless");
        var orphan = NativeConditionOccurrenceResolution.Plan(catalog, result.Snapshot!,
            new("orphan", s.ScopeId, 1, [new(O("grappled", "hold-a"), false)]), new Authority());
        Assert.Equal("adjudication-required", orphan.Status);
        result = Apply(catalog, result.Snapshot!, new NativeConditionOccurrenceChange(O("pinned", "hold-a"), false));
        Assert.Equal(2, result.Snapshot!.Roots.Count);
        result = Apply(catalog, result.Snapshot, new NativeConditionOccurrenceChange(O("grappled", "hold-a"), false));
        Assert.Equal(O("grappled", "hold-b"), Assert.Single(result.Snapshot!.Roots));
    }

    private sealed class GrappleAttackAuthority(bool allow = true) : INativeCombatAttackAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => allow;
    }

    [Fact]
    public void AttackRelativeGrappleAndPinUseAllIndependentHoldSourcesWithoutStacking()
    {
        var c = Catalog();
        var roots = State(c, O("grappled", "a"), O("pinned", "a"),
            O("grappled", "b"), O("pinned", "b"));
        var g = new NativeGrappleState("encounter", 0,
            [new("a", "holder-a", "target", "hand", true), new("b", "holder-b", "target", "hand", true)]);
        var armor = new Dictionary<string, int> { ["armor"] = 2, ["dexterity"] = 3, ["dodge"] = 2 };
        NativeVerifiedCombatAttackRequest Attack(string attacker, string defender,
            NativeGrappleState holds, NativeConditionOccurrenceSnapshot conditions)
        {
            IReadOnlyList<string> Ids(string who) => conditions.Roots.Where(x => x.TargetId == who)
                .Select(x => x.ConditionId).Distinct().ToArray();
            return new("encounter", "attack", attacker, defender, "weapon", c.RulesetId, c.Fingerprint,
                "melee", "size.medium", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon, 3, 0,
                    NativeCombatWeaponQualification.Proficient),
                12, holds.Holds.Any(h => h.HeldId == attacker && h.HolderId != defender) ? 10 : null,
                NativeDefenseProfile.Normal, armor, Ids(attacker), Ids(defender),
                GrappleScope: new(holds, conditions));
        }
        NativeVerifiedCombatAttackResult Resolve(NativeVerifiedCombatAttackRequest r, bool allow = true) =>
            NativeVerifiedCombatAttack.Resolve(c, r, new GrappleAttackAuthority(allow));
        foreach (var other in new[] { "holder-a", "holder-b", "outsider" })
        {
            var outgoing = Resolve(Attack("target", other, g, roots));
            Assert.Equal("resolved", outgoing.Status);
            Assert.Equal(NativeRollMode.Disadvantage, outgoing.Attack!.RollMode);
            Assert.Equal(10, outgoing.Attack.NaturalDie);
            var incoming = Resolve(Attack(other, "target", g, roots));
            Assert.Equal("resolved", incoming.Status);
            Assert.Equal(8, incoming.Attack!.ArmorClass); // 10 + armor 2 - Pin 4, no positive Dex/dodge
        }
        var oneHold = g with { Revision = 1, Holds = [g.Holds[0]] };
        var oneRoot = Apply(c, roots, new NativeConditionOccurrenceChange(O("pinned", "b"), false),
            new NativeConditionOccurrenceChange(O("grappled", "b"), false)).Snapshot!;
        Assert.Equal(17, Resolve(Attack("holder-a", "target", oneHold, oneRoot)).Attack!.ArmorClass);
        Assert.Equal(NativeRollMode.Normal, Resolve(Attack("target", "holder-a", oneHold, oneRoot)).Attack!.RollMode);
        Assert.Equal(8, Resolve(Attack("holder-b", "target", oneHold, oneRoot)).Attack!.ArmorClass);
        var mixed = g with { Holds = [g.Holds[0], g.Holds[1] with { Pinned = false }] };
        var mixedRoots = Apply(c, roots, new NativeConditionOccurrenceChange(O("pinned", "b"), false)).Snapshot!;
        Assert.Equal(12, Resolve(Attack("holder-a", "target", mixed, mixedRoots)).Attack!.ArmorClass);
        Assert.Equal(8, Resolve(Attack("holder-b", "target", mixed, mixedRoots)).Attack!.ArmorClass);
        var request = Attack("holder-a", "target", g, roots);
        Assert.Equal("evidence-required", Resolve(request with { GrappleScope = null }).Status);
        Assert.Equal("inconsistent-hold-evidence", Resolve(request with { DefenderConditionIds = ["condition.grappled"] }).Status);
        Assert.Equal("inconsistent-hold-evidence", Resolve(request with { GrappleScope = new(oneHold, roots) }).Status);
        Assert.Equal("invalid-input", Resolve(request with { DefenderFacts = new(Qualifiers:
            new Dictionary<string, string> { ["attackerRelationToGrappler"] = "grappler" }) }).Status);
        Assert.Equal("unauthorized", Resolve(request, false).Status);
        var negative = request with { DefenderContributions = new Dictionary<string, int> {
            ["armor"] = 2, ["dexterity"] = -2, ["dodge"] = 2 } };
        Assert.Equal(6, Resolve(negative).Attack!.ArmorClass);
        var touch = request with { DefenseProfile = NativeDefenseProfile.Touch };
        Assert.Equal(6, Resolve(touch).Attack!.ArmorClass);
        var cancelled = Attack("target", "holder-a", g, roots) with { AdvantageGranted = true, SecondDie = null };
        Assert.Equal(NativeRollMode.Normal, Resolve(cancelled).Attack!.RollMode);
        // Merely holding a creature imposes no Grappled condition on its holder.
        Assert.Equal(NativeRollMode.Normal, Resolve(request).Attack!.RollMode);
    }

    [Fact]
    public void HeldDazedAndNauseatedPreserveTheirDifferentMaintenanceRules()
    {
        var catalog = Catalog();
        var s = State(catalog);
        var result = Apply(catalog, s, new NativeConditionOccurrenceChange(O("held", "spell"), true), new(O("dazed", "effect"), true));
        Assert.Empty(result.ConcentrationEnds!);
        Assert.Contains(result.Contributions!, x => x.EffectiveConditionId == "condition.helpless");
        Assert.DoesNotContain(result.Contributions!, x => x.EffectiveConditionId == "condition.incapacitated");
        result = Apply(catalog, result.Snapshot!, new NativeConditionOccurrenceChange(O("nauseated", "nausea"), true));
        Assert.Equal("condition.nauseated", Assert.Single(result.ConcentrationEnds!).ConditionId);
    }
    [Fact]
    public void ExactRemovalDuplicateStaleAndUnauthorizedPlansWithholdAllCandidates()
    {
        var catalog = Catalog();
        var s = State(catalog, O("prone", "trip"));
        var c = new NativeConditionOccurrenceCommand("event", s.ScopeId, 0, [new(O("prone", "trip"), false)]);
        var denied = NativeConditionOccurrenceResolution.Plan(catalog, s, c, new Authority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Snapshot);
        Assert.Null(denied.Contributions);
        Assert.Null(denied.OnApply);
        Assert.Null(denied.ConcentrationEnds);
        Assert.Equal("stale-revision", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { ExpectedRevision = 1 }, new Authority()).Status);
        Assert.Equal("ineligible", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("prone", "other"), false)] }, new Authority()).Status);
        Assert.Equal("duplicate", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("prone", "trip"), true)] }, new Authority()).Status);
        Assert.Equal("adjudication-required", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("panicked", "fear"), true)] }, new Authority()).Status);
        Assert.Equal("adjudication-required", NativeConditionOccurrenceResolution.Plan(catalog, s,
            c with { Changes = [new(O("exhaustion", "fatigue"), true)] }, new Authority()).Status);
    }

    private sealed class MagicAuthority(bool allowMagic = true, bool allowComposition = true) : INativeConditionMagicAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => allowMagic;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => allowComposition;
    }

    private static NativeMagicEffectOccurrence Effect(string id, string maintainer,
        NativeMagicEffectPhase phase = NativeMagicEffectPhase.Active) =>
        new(id, "spell.fixture", "source", "grant", "create-" + id, maintainer, ["recipient"],
            2, 2, phase, 0, 10,
            [new("commitment", NativeMagicMaintenanceKind.Concentration, maintainer, "maintenance")],
            null, null, phase == NativeMagicEffectPhase.Suppressed ? [new("suppression", null)] : []);

    private static NativeMagicLifecycleSnapshot Magic(NativeCatalogSnapshot c) =>
        new(c.RulesetId, c.Fingerprint, "magic", 3, 1,
            [Effect("a", "target"), Effect("b", "target", NativeMagicEffectPhase.Suppressed),
                Effect("other", "other-actor")], [], []);

    [Fact]
    public void UnconsciousTerminatesAllExactMaintainedOccurrencesAndPreservesOtherActors()
    {
        var catalog = Catalog();
        var s = State(catalog);
        var m = Magic(catalog);
        var change = NativeConditionOccurrenceChange.From(
            new NativeHealthConditionChange("target", "condition.unconscious", "hp", true));
        var cause = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var r = new NativeConditionMagicRequest(new("condition-event", s.ScopeId, 0, [change]), m.ScopeId, 3,
            [new("end-a", "evidence-a", "a", "commitment", cause),
                new("end-b", "evidence-b", "b", "commitment", cause)]);
        var result = NativeConditionMagicSettlement.Plan(catalog, s, m, r, new MagicAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Contains(result.Conditions!.Contributions!, x => x.EffectiveConditionId == "condition.incapacitated");
        Assert.Equal("drop-held-objects", Assert.Single(result.Conditions.OnApply!).EventKind);
        Assert.Equal(5L, result.Magic!.Revision);
        Assert.Equal(2, result.Magic.Receipts.Count);
        Assert.All(result.Magic.Occurrences.Where(x => x.Id != "other"),
            x => Assert.Equal(NativeMagicEffectPhase.Terminated, x.Phase));
        Assert.Equal(NativeMagicEffectPhase.Active, result.Magic.Occurrences.Single(x => x.Id == "other").Phase);
        Assert.Empty(s.Roots);
        Assert.Equal(NativeMagicEffectPhase.Active, m.Occurrences[0].Phase);
        var incomplete = NativeConditionMagicSettlement.Plan(catalog, s, m,
            r with { Terminations = [r.Terminations[0]] }, new MagicAuthority());
        Assert.Equal("adjudication-required", incomplete.Status);
        Assert.Null(incomplete.Conditions);
        Assert.Null(incomplete.Magic);
        var denied = NativeConditionMagicSettlement.Plan(catalog, s, m, r, new MagicAuthority(allowMagic: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Magic);
        Assert.Equal("invalid-input", NativeConditionMagicSettlement.Plan(catalog, s, m,
            r with { Terminations = [r.Terminations[0], r.Terminations[1] with { MaintenanceId = "wrong" }] },
            new MagicAuthority()).Status);
        Assert.Equal("stale-revision", NativeConditionMagicSettlement.Plan(catalog, s, m,
            r with { ExpectedMagicRevision = 2 }, new MagicAuthority()).Status);
    }

    [Fact]
    public void HeldAndDazedDoNotTerminateConcentrationAndRecoveryDoesNotRestoreIt()
    {
        var catalog = Catalog();
        var s = State(catalog);
        var m = Magic(catalog);
        var r = new NativeConditionMagicRequest(new("condition-event", s.ScopeId, 0,
            [new(O("held", "spell"), true), new(O("dazed", "effect"), true)]), m.ScopeId, 3, []);
        var result = NativeConditionMagicSettlement.Plan(catalog, s, m, r, new MagicAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Same(m, result.Magic);
        Assert.Empty(result.Conditions!.ConcentrationEnds!);
        Assert.Equal("unauthorized", NativeConditionMagicSettlement.Plan(catalog, s, m,
            r, new MagicAuthority(allowComposition: false)).Status);
        var ended = m with { Occurrences = m.Occurrences.Select(x => x.Id == "other" ? x :
            x with { Phase = NativeMagicEffectPhase.Terminated, Suppressions = [], EndReason = "Condition" }).ToArray() };
        s = State(catalog, O("unconscious", "hp"));
        r = new(new("recover", s.ScopeId, 0, [new(O("unconscious", "hp"), false)]), m.ScopeId, 3, []);
        result = NativeConditionMagicSettlement.Plan(catalog, s, ended, r, new MagicAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Contains(O("prone", "hp"), result.Conditions!.Snapshot!.Roots);
        Assert.Same(ended, result.Magic);
    }

    private sealed class RelationshipAuthority(bool allowBreak = true) : INativeConditionRelationshipAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => allowBreak;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => false;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
    }

    [Fact]
    public void IncapacitatedHolderBreaksOnlyOutgoingHoldsAndSettlesMagicWithoutPayment()
    {
        var catalog = Catalog();
        var h = new NativeGrappleState("encounter", 2,
            [new("hold-a", "target", "b", "left", true), new("hold-b", "target", "c", "right"),
                new("reciprocal", "b", "target", "hand")]);
        var s = State(catalog, new("b", "condition.grappled", "hold-a"),
            new("b", "condition.pinned", "hold-a"), new("c", "condition.grappled", "hold-b"),
            new("target", "condition.grappled", "reciprocal"));
        var m = Magic(catalog);
        var activity = NativeCombatActivityResolution.Initialize("encounter", "target",
            NativeActionBudgetExperiment.Independent).State!;
        var root = O("unconscious", "hp");
        var cause = new NativeConditionContribution(root, "condition.incapacitated");
        var end = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var cm = new NativeConditionMagicRequest(new("condition", "encounter", 0,
            [new(root, true), new(new("b", "condition.pinned", "hold-a"), false),
                new(new("b", "condition.grappled", "hold-a"), false),
                new(new("c", "condition.grappled", "hold-b"), false)]), m.ScopeId, m.Revision,
            [new("end-a", "evidence-a", "a", "commitment", end),
                new("end-b", "evidence-b", "b", "commitment", end)]);
        var r = new NativeConditionRelationshipRequest(cm, 2,
            [new("break-a", "hold-a", cause), new("break-b", "hold-b", cause)]);
        var result = NativeConditionRelationshipSettlement.Plan(catalog, s, m, h, [activity], r,
            new RelationshipAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal("reciprocal", Assert.Single(result.Grapples!.Holds).Id);
        Assert.Equal(4L, result.Grapples.Revision);
        Assert.Contains(O("grappled", "reciprocal"), result.Conditions!.Snapshot!.Roots);
        Assert.DoesNotContain(result.Conditions.Snapshot.Roots, x => x.SourceOccurrenceId is "hold-a" or "hold-b");
        Assert.Equal(2, result.Magic!.Receipts.Count);
        Assert.Equal(2, result.BreakReceiptIds!.Count);
        Assert.Equal(3, h.Holds.Count);
        Assert.Equal(4, s.Roots.Count);
        var denied = NativeConditionRelationshipSettlement.Plan(catalog, s, m, h, [activity], r,
            new RelationshipAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Magic);
        Assert.Equal("adjudication-required", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [activity], r with { Breaks = [r.Breaks[0]] }, new RelationshipAuthority()).Status);
        Assert.Equal("invalid-input", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [activity], r with { Breaks = [r.Breaks[0], r.Breaks[1] with { EventId = "end-a" }] },
            new RelationshipAuthority()).Status);
        Assert.Equal("stale-revision", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [activity], r with { ExpectedGrappleRevision = 1 }, new RelationshipAuthority()).Status);
    }

    [Fact]
    public void DazedHolderDoesNotAutomaticallyBreakAndUnrelatedRemovalIsRejected()
    {
        var catalog = Catalog();
        var h = new NativeGrappleState("encounter", 0, [new("hold", "target", "b", "hand")]);
        var s = State(catalog, new NativeConditionOccurrence("b", "condition.grappled", "hold"));
        var m = Magic(catalog);
        var cm = new NativeConditionMagicRequest(new("condition", "encounter", 0,
            [new(O("dazed", "effect"), true)]), m.ScopeId, m.Revision, []);
        var r = new NativeConditionRelationshipRequest(cm, 0, []);
        var result = NativeConditionRelationshipSettlement.Plan(catalog, s, m, h, [], r, new RelationshipAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Same(h, result.Grapples);
        Assert.Same(m, result.Magic);
        var bad = r with { ConditionMagic = cm with { Conditions = cm.Conditions with
            { Changes = [new(O("dazed", "effect"), true), new(new("b", "condition.grappled", "hold"), false)] } } };
        Assert.Equal("invalid-input", NativeConditionRelationshipSettlement.Plan(catalog, s, m, h,
            [], bad, new RelationshipAuthority()).Status);
    }

    private sealed class DisplacementAuthority(bool allowBreak = true, bool allowEvent = true) :
        INativeForcedDisplacementAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            NativeCombatEventState e, IReadOnlyList<NativeCombatActivityState> a,
            NativeForcedDisplacementRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeGrappleState g, NativeCombatActivityState a, NativeGrappleCommand c) => allowBreak;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => false;
        public bool Authorizes(NativePhysicalContestRequest c) => false;
        public bool Authorizes(NativeCombatEventState e, NativeCombatEventCommand c) => allowEvent;
    }

    [Fact]
    public void ForcedDisplacementBreaksOnlyExactOutOfReachHoldsWithoutMovementPayment()
    {
        var c = Catalog();
        var g = new NativeGrappleState("encounter", 2,
            [new("pin", "a", "target", "left", true),
             new("keep", "b", "target", "hand"),
             new("outgoing", "target", "a", "hand"),
             new("unrelated", "b", "c", "other")]);
        var s = State(c, O("grappled", "pin"), O("pinned", "pin"), O("grappled", "keep"),
            new("a", "condition.grappled", "outgoing"), new("c", "condition.grappled", "unrelated"));
        var e = new NativeCombatEventState("encounter", 4,
            [new(new("displace", "pusher", "shove", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "approach")]);
        var a = NativeCombatActivityResolution.Initialize("encounter", "a", NativeActionBudgetExperiment.Independent).State!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", NativeActionBudgetExperiment.Independent).State!;
        var r = new NativeForcedDisplacementRequest("encounter", "displace", "pusher", "shove", "target", "path",
            10, 5, true, 2, 0,
            [new("pin", 5, 5, 10, 5, "reach-pin", "break-pin"),
             new("keep", 5, 10, 10, 10, "reach-keep"),
             new("outgoing", 5, 5, 10, 5, "reach-outgoing", "break-outgoing")],
            new("complete", 4, "encounter", NativeCombatEventOperation.Resolve, "displace",
                EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed), "conditions");
        var result = NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target], r, new DisplacementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(5m, result.Position!.Distance);
        Assert.Equal(NativeCombatMovementCause.ForcedDisplacement, result.Position.Cause);
        Assert.True(result.StoppedByObstruction);
        Assert.Equal(4L, result.Grapples!.Revision);
        Assert.Equal(new[] { "keep", "unrelated" }, result.Grapples.Holds.Select(x => x.Id).ToArray());
        Assert.Equal(2, result.Conditions!.Snapshot!.Roots.Count);
        Assert.Contains(O("grappled", "keep"), result.Conditions.Snapshot.Roots);
        Assert.Empty(result.Conditions.OnApply!);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal(2, result.BreakReceiptIds!.Count);
        Assert.Equal(4, g.Holds.Count);
        Assert.Equal(5, s.Roots.Count);
        Assert.Equal(0m, target.MovementSpent);
        var denied = NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target], r,
            new DisplacementAuthority(allowEvent: false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Position);
        Assert.Null(denied.Events);
        Assert.Equal("adjudication-required", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target],
            r with { HoldReach = [r.HoldReach[0], r.HoldReach[1]] }, new DisplacementAuthority()).Status);
        Assert.Equal("invalid-input", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target],
            r with { ClearDistance = 0 }, new DisplacementAuthority()).Status);
        Assert.Equal("unauthorized", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target],
            r, new DisplacementAuthority(allowBreak: false)).Status);
        foreach (var reserved in new[] { "displace", "complete", "path", "opening", "approach",
            "pin", "keep", "outgoing", "unrelated", "reach-pin", "reach-keep", "reach-outgoing" })
        {
            void Reject(NativeForcedDisplacementRequest request)
            {
                var rejected = NativeForcedDisplacementSettlement.Plan(c, g, s, e, [a, target],
                    request, new DisplacementAuthority());
                Assert.Equal("invalid-input", rejected.Status);
                Assert.Null(rejected.Grapples);
                Assert.Null(rejected.Conditions);
                Assert.Null(rejected.Position);
                Assert.Null(rejected.Events);
                Assert.Null(rejected.BreakReceiptIds);
            }
            Reject(r with { ConditionEventId = reserved });
            Reject(r with { HoldReach = [r.HoldReach[0] with { BreakEventId = reserved },
                r.HoldReach[1], r.HoldReach[2]] });
        }
    }

    [Fact]
    public void BlockedDisplacementWithinReachPreservesRelationshipsAndConditions()
    {
        var c = Catalog();
        var g = new NativeGrappleState("encounter", 0, [new("hold", "a", "target", "hand")]);
        var s = State(c, O("grappled", "hold"));
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("displace", "pusher", "shove", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var r = new NativeForcedDisplacementRequest("encounter", "displace", "pusher", "shove", "target", "path",
            5, 0, true, 0, 0, [new("hold", 5, 5, 5, 5, "reach")],
            new("complete", 1, "encounter", NativeCombatEventOperation.Resolve, "displace",
                EvidenceId: "path", Outcome: NativeCombatEventOutcome.Completed));
        var result = NativeForcedDisplacementSettlement.Plan(c, g, s, e, [], r, new DisplacementAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(0m, result.Position!.Distance);
        Assert.Same(g, result.Grapples);
        Assert.Null(result.Conditions);
        Assert.Empty(result.BreakReceiptIds!);
        Assert.Equal("stale-revision", NativeForcedDisplacementSettlement.Plan(c, g, s, e, [],
            r with { ExpectedConditionRevision = 1 }, new DisplacementAuthority()).Status);
    }

    internal class ExecutionAuthority(bool receive = true, bool allowEvent = true,
        bool allowBreak = true, bool allowMapping = true, bool allowTargetReceive = true,
        bool allowActivity = false, bool allowCoup = true) : INativeMovementAttackExecutionAuthority, INativeCoupDeGraceHealthExecutionAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCoupDeGraceRequest r) => allowCoup;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r) => allowCoup;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence r) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r,
            NativeHealthResult p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => allowBreak;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand r) => allowActivity;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand r) => allowEvent;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) => receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, long rev, NativeCombatEventState e) => allowMapping;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatHealthExecutionState s, NativeCombatHealthExecutionRequest r,
            NativeCombatHealthExecutionPlan p) => allowTargetReceive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext context,
            NativeCombatActivityState a, NativeCombatActivityState b, NativeCombatEventState e,
            long revision, NativeCombatSpecializedDamageRequest r) => allowMapping;
        public virtual bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeMovementAttackSettlementRequest r) => true;
        public virtual bool Authorizes(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeMovementAttackExecutionRequest r) => true;
        public virtual bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeMovementAttackExecutionRequest r, NativeMovementAttackExecutionPlan p) => receive;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, false, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true, true)]
    public void HealthExecutionReceivesZeroConditionMagicAndHoldsAsOneCandidate(string policy, bool reverse, bool saveSucceeded)
    {
        var c = Catalog();
        var h = new NativeHealthState("health-owner", 5, 30, 5, new("temporary-grant", 3), false, false, []);
        var m = Magic(c);
        var g = new NativeGrappleState("encounter", 2,
            [new("hold", "target", "b", "hand", true), new("incoming", "b", "target", "hand")]);
        var s = State(c, new("b", "condition.grappled", "hold"), new("b", "condition.pinned", "hold"),
            O("grappled", "incoming"), O("helpless", "spell"));
        var actor = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var e = new NativeCombatEventState("encounter", 4,
            [new(new("attack", "attacker", "weapon", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "hit")]);
        var attacker = NativeCombatActivityResolution.Initialize("encounter", "attacker", policy).State!;
        var holder = NativeCombatActivityResolution.Initialize("encounter", "b", policy).State!;
        var healer = NativeCombatActivityResolution.Initialize("encounter", "healer", policy).State!;
        var current = new NativeCombatHealthExecutionState(h, m, s, g, e, [actor, attacker, holder, healer]);
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "attacker", "target", "weapon",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        // Keep the actual damage-driven maintenance check and subsequent
        // condition-driven terminations in the same accepted owner history.
        // The explicit check policy is a fixture, not a new universal rule.
        var checkPolicy = new NativeMagicConcentrationDamagePolicy("fixture-rule", "constitution",
            "fixture-actual-hp-lost", 2, 10, null);
        var evidence = new NativeMagicConcentrationDamageEvidence("maintenance-damage", "save-evidence",
            "a", "commitment", "target", "damage", 8, checkPolicy, "save", "constitution", 10, saveSucceeded);
        var maintenanceSave = new NativeVerifiedSavingThrowRequest("encounter", "save", "target", checkPolicy.RuleId,
            c.RulesetId, c.Fingerprint, "constitution", 10,
            new("constitution", 1, 0, false, NativeProficiencyPlaytest.PolicyId, []),
            saveSucceeded ? 9 : 8, null, false, []);
        var check = new NativeCombatConcentrationCheck(NativeCombatDamageBasis.TemporaryAndOrdinaryHpLost, evidence, maintenanceSave);
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "target", h.OwnerId, h.Revision, c.RulesetId,
                c.Fingerprint, NativeDamageOriginKind.Attack, 11, Attack: attack,
                AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), m.ScopeId, m.Revision, [check],
            OrdinaryZeroPolicyId: NativeHealthResolution.OrdinaryDeathSavePolicy, ZeroConditionOccurrenceId: "hp");
        var root = O("unconscious", "hp");
        var end = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var endA = new NativeConditionMagicTermination("end-a", "evidence-a", "a", "commitment", end);
        var endB = new NativeConditionMagicTermination("end-b", "evidence-b", "b", "commitment", end);
        var consequences = new NativeConditionRelationshipRequest(
            new(new("condition", s.ScopeId, s.Revision, [new(root, true),
                new(new("b", "condition.grappled", "hold"), false),
                new(new("b", "condition.pinned", "hold"), false)]), m.ScopeId, m.Revision,
                saveSucceeded ? [endA, endB] : [endB]),
            g.Revision, [new("break", "hold", new(root, "condition.incapacitated"))]);
        var r = new NativeCombatHealthExecutionRequest(
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, s.Revision, g.Revision, Damage: damage, Consequences: consequences);
        NativeCombatantBinding Binding(string id) =>
            new(id, (id == "target") == reverse ? "combatant-model.standard" : "combatant-model.complex", "size.medium");
        NativeCombatHealthExecutionPlan Plan(NativeCombatHealthExecutionRequest request,
            ExecutionAuthority? authority = null, NativeCombatHealthExecutionState? state = null)
        {
            var before = state ?? current;
            var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
                Binding(before.Events.Stack[^1].Opening.ActorId), Binding("target"),
                new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                    before.Health.OwnerId, before.Health.Revision));
            var mapped = NativeCombatTargetExecution.PlanOrdinary(c, context, 4, before, request, authority ?? new());
            return mapped.Ordinary ?? new(mapped.Status, Reason: mapped.Reason);
        }
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(0, result.Health!.CurrentHitPoints);
        Assert.Null(result.Health.TemporaryHitPoints);
        Assert.False(result.Health.Dead);
        Assert.Contains(root, result.Conditions!.Snapshot!.Roots);
        Assert.Contains(O("helpless", "spell"), result.Conditions.Snapshot.Roots);
        Assert.Equal("drop-held-objects", Assert.Single(result.Conditions.OnApply!).EventKind);
        Assert.Equal("incoming", Assert.Single(result.Grapples!.Holds).Id);
        Assert.Equal(NativeMagicEffectPhase.Active, result.Magic!.Occurrences.Single(x => x.Id == "other").Phase);
        Assert.All(result.Magic.Occurrences.Where(x => x.Id != "other"),
            x => Assert.Equal(NativeMagicEffectPhase.Terminated, x.Phase));
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Equal("attack", result.Envelope!.ActivityId);
        Assert.Equal("damage", result.Envelope.OperationId);
        Assert.Equal("attacker", result.Envelope.ActorId);
        Assert.Equal("target", result.Envelope.TargetId);
        Assert.Equal(c.Fingerprint, result.Envelope.Fingerprint);
        Assert.Equal(saveSucceeded
            ? new[] { "damage", "checkpoint", "maintenance-damage", "save", "condition", "end-a", "end-b", "break" }
            : new[] { "damage", "checkpoint", "maintenance-damage", "save", "condition", "end-b", "break" },
            result.Envelope.NewReceiptIds);
        Assert.Equal(saveSucceeded ? "Condition" : "Damage", result.Magic.Occurrences.Single(x => x.Id == "a").EndReason);
        Assert.Equal("Condition", result.Magic.Occurrences.Single(x => x.Id == "b").EndReason);
        Assert.Contains(new NativeCombatExecutionRevision("target-mapping", "roster", 4, 4), result.Envelope.Revisions);
        Assert.Equal(new NativeCombatExecutionRevision("health", h.OwnerId, h.Revision, result.Health.Revision),
            result.Envelope.Revisions.Single(x => x.Domain == "health"));
        Assert.Equal(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
            result.Envelope.Revisions.Single(x => x.Domain == "activity" && x.OwnerId == actor.ActorId));

        void Rejected(string expected, NativeCombatHealthExecutionPlan rejected)
        {
            Assert.Equal(expected, rejected.Status);
            Assert.Null(rejected.Envelope);
            Assert.Null(rejected.Health);
            Assert.Null(rejected.Magic);
            Assert.Null(rejected.Conditions);
            Assert.Null(rejected.Grapples);
            Assert.Null(rejected.Events);
        }
        Rejected("adjudication-required", Plan(r with { Consequences = null }));
        Rejected("owner-transaction-unavailable", Plan(r, new ExecutionAuthority(receive: false)));
        Rejected("owner-transaction-unavailable", Plan(r, new ExecutionAuthority(allowTargetReceive: false)));
        Rejected("invalid-input", Plan(r with { Damage = damage with {
            Concentration = [check with { Evidence = evidence with { SaveSucceeded = !saveSucceeded } }] } }));
        Rejected("unauthorized", Plan(r, new ExecutionAuthority(allowEvent: false)));
        Rejected("unauthorized", Plan(r, new ExecutionAuthority(allowBreak: false)));
        Rejected("stale-revision", Plan(r with { ExpectedConditionRevision = 1 }));
        Rejected("invalid-input", Plan(r with { Checkpoint = r.Checkpoint with { CommandId = "end-b" } }));
        Rejected("invalid-input", Plan(r with { Checkpoint = r.Checkpoint with { CommandId = "attack" } }));
        Rejected("invalid-input", Plan(r with { Consequences = consequences with {
            ConditionMagic = consequences.ConditionMagic with {
                Conditions = consequences.ConditionMagic.Conditions with { Changes =
                    [.. consequences.ConditionMagic.Conditions.Changes, new(O("prone", "unrelated"), true)] }
            } } }));
        Rejected("adjudication-required", Plan(r with { Consequences = consequences with {
            ConditionMagic = consequences.ConditionMagic with { Terminations = saveSucceeded ? [endB] : [endA, endB] }
        } }));
        Rejected("stale-revision", Plan(r, state: current with { Health = result.Health }));
        Assert.Equal(5, h.CurrentHitPoints);
        Assert.Equal(3, h.TemporaryHitPoints!.Remaining);
        Assert.Equal(2, g.Holds.Count);
        Assert.Equal(4, s.Roots.Count);
        Assert.Equal(NativeMagicEffectPhase.Active, m.Occurrences[0].Phase);
        Assert.Equal(NativeCombatEventPhase.During, e.Stack[^1].Phase);

        // Carry the accepted zero-HP candidate into subsequent operations.
        // Scheduler receipt eligibility is supplied by this test owner;
        // this does not implement an authoritative scheduler or persistence.
        var received = new NativeCombatHealthExecutionState(result.Health!, result.Magic!,
            result.Conditions.Snapshot!, result.Grapples!, result.Events!, current.Activities);
        var claims = result.Envelope.NewReceiptIds.ToHashSet(StringComparer.Ordinal);
        var receiver = new ExecutionAuthority();
        void Advance(NativeCombatEventCommand command)
        {
            var planned = NativeCombatEventResolution.Plan(received.Events, command, receiver);
            Assert.Equal("resolved", planned.Status);
            Assert.True(claims.Add(command.CommandId));
            received = received with { Events = planned.State! };
        }
        void Close(string id) => Advance(new("close-" + id, received.Events.Revision, "encounter",
            NativeCombatEventOperation.Close, id, EvidenceId: "closed-" + id));
        void Open(string id, string actorId, string source) =>
            Advance(new("open-" + id, received.Events.Revision, "encounter", NativeCombatEventOperation.Open,
                id, new(id, actorId, source, NativeCombatEventKind.Activity, "opening-" + id)));
        NativeCombatHealthExecutionRequest Recovery(string id, NativeHealthOperation operation,
            int amount = 0, int? face = null, bool recover = false)
        {
            var command = new NativeHealthCommand(id, received.Health.Revision, operation, amount,
                DeathSavePolicyId: face is null ? null : NativeHealthResolution.OrdinaryDeathSavePolicy,
                DeathSaveNaturalFace: face, DeathSaveTotal: face);
            var recovery = new NativeCombatRecoveryRequest("encounter", "target", received.Health.OwnerId,
                "recovery-source", c.RulesetId, c.Fingerprint, command, "hp",
                face is null ? null : new("target", "start-" + id, NativeEffectBoundaryPhase.Start),
                face is null ? null : "boundary-" + id);
            return new(new("resolve-" + id, received.Events.Revision, "encounter",
                    NativeCombatEventOperation.Resolve, id, EvidenceId: "outcome-" + id,
                    Outcome: NativeCombatEventOutcome.Completed),
                received.Magic.ScopeId, received.Magic.Revision, received.Conditions.Revision,
                received.Grapples.Revision, Recovery: recovery,
                Consequences: recover ? new(new(new("remove-hp-" + id, received.Conditions.ScopeId,
                    received.Conditions.Revision, [new(root, false)]), received.Magic.ScopeId,
                    received.Magic.Revision, []), received.Grapples.Revision, []) : null);
        }
        void Receive(NativeCombatHealthExecutionRequest request)
        {
            var before = received;
            var denied = Plan(request, new ExecutionAuthority(receive: false), before);
            Rejected("owner-transaction-unavailable", denied);
            var accepted = Plan(request, receiver, before);
            Assert.Equal("ready-for-owner-commit", accepted.Status);
            Assert.All(accepted.Envelope!.NewReceiptIds, id => Assert.True(claims.Add(id)));
            Assert.Contains(new NativeCombatExecutionRevision("target-mapping", "roster", 4, 4), accepted.Envelope.Revisions);
            received = new(accepted.Health!, accepted.Magic!, accepted.Conditions?.Snapshot ?? before.Conditions,
                accepted.Grapples!, accepted.Events!, before.Activities);
            Assert.Equal("stale-revision", Plan(request, receiver, received).Status);
            Close(request.Checkpoint.ActivityId);
        }

        Close("attack");
        for (var index = 1; index <= 3; index++)
        {
            var id = "death-save-" + index;
            Open(id, "target", "recovery-source");
            var save = Recovery(id, NativeHealthOperation.DeathSave, face: 12);
            Assert.True(claims.Add(save.Recovery!.BoundaryReceiptId!));
            var wrongActor = received with { Events = received.Events with { Stack =
                [received.Events.Stack[^1] with { Opening = received.Events.Stack[^1].Opening with { ActorId = "other" } }] } };
            Rejected("invalid-input", Plan(save, receiver, wrongActor));
            Rejected("invalid-input", Plan(save with { Recovery = save.Recovery with { ZeroConditionOccurrenceId = "missing" } },
                receiver, received));
            Rejected("invalid-input", Plan(save with { Checkpoint = save.Checkpoint with
                { CommandId = save.Recovery.BoundaryReceiptId! } }, receiver, received));
            Receive(save);
            Assert.Equal(index == 3, received.Health.StableAtZero);
            Assert.Equal(index == 3 ? 0 : index, received.Health.DeathSaveSuccesses);
            Assert.Contains(root, received.Conditions.Roots);
        }

        Open("renewed-damage", "attacker", "weapon");
        var renewed = new NativeCombatHealthExecutionRequest(new("resolve-renewed-damage", received.Events.Revision,
            "encounter", NativeCombatEventOperation.Resolve, "renewed-damage", EvidenceId: "renewed-outcome",
            Outcome: NativeCombatEventOutcome.Completed), received.Magic.ScopeId, received.Magic.Revision,
            received.Conditions.Revision, received.Grapples.Revision,
            Damage: new(new("encounter", "renewed-damage", "weapon", "target", received.Health.OwnerId,
                received.Health.Revision, c.RulesetId, c.Fingerprint, NativeDamageOriginKind.Other, 2),
                received.Magic.ScopeId, received.Magic.Revision, [],
                AtZero: new("renewed-failure", NativeHealthResolution.OrdinaryDeathSavePolicy, false)));
        Receive(renewed);
        Assert.False(received.Health.StableAtZero);
        Assert.Equal(1, received.Health.DeathSaveFailures);
        Assert.Contains(root, received.Conditions.Roots);

        Open("stabilize", "healer", "recovery-source");
        Receive(Recovery("stabilize", NativeHealthOperation.Stabilize));
        Assert.True(received.Health.StableAtZero);
        Assert.Equal(0, received.Health.DeathSaveFailures);
        Assert.Contains(root, received.Conditions.Roots);

        Open("heal", "healer", "recovery-source");
        Receive(Recovery("heal", NativeHealthOperation.Heal, 4, recover: true));
        Assert.Equal(4, received.Health.CurrentHitPoints);
        Assert.False(received.Health.StableAtZero);
        Assert.DoesNotContain(root, received.Conditions.Roots);
        Assert.Contains(O("prone", "hp"), received.Conditions.Roots);
        Assert.Contains(O("helpless", "spell"), received.Conditions.Roots);
        Assert.Equal("incoming", Assert.Single(received.Grapples.Holds).Id);
        Assert.All(received.Magic.Occurrences.Where(x => x.Id != "other"),
            x => Assert.Equal(NativeMagicEffectPhase.Terminated, x.Phase));
        Assert.Equal(NativeMagicEffectPhase.Active, received.Magic.Occurrences.Single(x => x.Id == "other").Phase);
        Assert.Equal(saveSucceeded ? "Condition" : "Damage", received.Magic.Occurrences.Single(x => x.Id == "a").EndReason);
        Assert.Equal(saveSucceeded ? new[] { "maintenance-damage", "end-a", "end-b" } :
            new[] { "maintenance-damage", "end-b" }, received.Magic.Receipts.Select(x => x.EventId));
        Assert.Empty(received.Events.Stack);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    public void HealthExecutionComposesDamageAndConditionMaintenanceAgainstOneMagicScope(string policy, bool saveSucceeded)
    {
        var c = Catalog();
        var health = new NativeHealthState("health-owner", 5, 30, 5, new("temporary", 3), false, false, []);
        var magic = Magic(c);
        var conditions = State(c);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var events = new NativeCombatEventState("encounter", 1,
            [new(new("damage", "attacker", "weapon", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.Before)]);
        var actor = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var current = new NativeCombatHealthExecutionState(health, magic, conditions, grapples, events, [actor]);

        // Explicit fixture policy; this does not select the general
        // concentration damage basis or mandate a check when reaching zero.
        var checkPolicy = new NativeMagicConcentrationDamagePolicy("fixture-rule", "constitution",
            "fixture-actual-hp-lost", 2, 10, null);
        var evidence = new NativeMagicConcentrationDamageEvidence("maintenance-damage", "save-evidence",
            "a", "commitment", "target", "damage", 8, checkPolicy, "save", "constitution", 10, saveSucceeded);
        var save = new NativeVerifiedSavingThrowRequest("encounter", "save", "target", checkPolicy.RuleId,
            c.RulesetId, c.Fingerprint, "constitution", 10,
            new("constitution", 1, 0, false, NativeProficiencyPlaytest.PolicyId, []),
            saveSucceeded ? 9 : 8, null, false, []);
        var check = new NativeCombatConcentrationCheck(NativeCombatDamageBasis.TemporaryAndOrdinaryHpLost, evidence, save);
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "target", health.OwnerId, health.Revision, c.RulesetId,
                c.Fingerprint, NativeDamageOriginKind.Other, 22, DamageModificationPercent: 50),
            magic.ScopeId, magic.Revision, [check],
            OrdinaryZeroPolicyId: NativeHealthResolution.OrdinaryDeathSavePolicy, ZeroConditionOccurrenceId: "hp");
        var root = O("unconscious", "hp");
        var cause = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var endA = new NativeConditionMagicTermination("end-a", "condition-a", "a", "commitment", cause);
        var endB = new NativeConditionMagicTermination("end-b", "condition-b", "b", "commitment", cause);
        var cm = new NativeConditionMagicRequest(new("condition", conditions.ScopeId, conditions.Revision,
            [new(root, true)]), magic.ScopeId, magic.Revision, saveSucceeded ? [endA, endB] : [endB]);
        var request = new NativeCombatHealthExecutionRequest(new("complete", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "damage", EvidenceId: "settlement",
            Outcome: NativeCombatEventOutcome.Completed), magic.ScopeId, magic.Revision, conditions.Revision,
            grapples.Revision, Damage: damage, Consequences: new(cm, grapples.Revision, []));
        NativeCombatHealthExecutionPlan Plan(NativeCombatHealthExecutionRequest r, ExecutionAuthority? verifier = null) =>
            NativeCombatHealthExecution.Plan(c, current, r, verifier ?? new());
        void Reject(string status, NativeCombatHealthExecutionPlan plan)
        {
            Assert.Equal(status, plan.Status);
            Assert.Null(plan.Envelope);
            Assert.Null(plan.Health);
            Assert.Null(plan.Magic);
            Assert.Null(plan.Conditions);
            Assert.Null(plan.Grapples);
            Assert.Null(plan.Events);
        }
        var opposite = cm with { Terminations = saveSucceeded ? [endB] : [endA, endB] };
        Reject("adjudication-required", Plan(request with
            { Consequences = request.Consequences! with { ConditionMagic = opposite } }));
        Reject("invalid-input", Plan(request with { Damage = damage with
            { Concentration = [check with { Evidence = evidence with { Damage = 11 } }] } }));
        Reject("invalid-input", Plan(request with { Damage = damage with
            { Concentration = [check with { Evidence = evidence with { SaveSucceeded = !saveSucceeded } }] } }));
        Reject("invalid-input", Plan(request with { Consequences = request.Consequences! with
            { ConditionMagic = cm with { Terminations = [.. cm.Terminations.Take(cm.Terminations.Count - 1),
                endB with { EventId = "save" }] } } }));
        Reject("invalid-input", Plan(request with { Consequences = request.Consequences! with
            { ConditionMagic = cm with { ExpectedMagicRevision = magic.Revision + 1 } } }));
        Reject("owner-transaction-unavailable", Plan(request, new ExecutionAuthority(receive: false)));
        var accepted = Plan(request);
        Assert.Equal("ready-for-owner-commit", accepted.Status);
        Assert.Equal(11, accepted.Mitigation!.FinalDamage);
        Assert.Equal(0, accepted.Health!.CurrentHitPoints);
        Assert.Null(accepted.Health.TemporaryHitPoints);
        Assert.Contains(root, accepted.Conditions!.Snapshot!.Roots);
        Assert.Equal(magic.Revision + (saveSucceeded ? 3 : 2), accepted.Magic!.Revision);
        Assert.Equal(saveSucceeded ? "Condition" : "Damage", accepted.Magic.Occurrences.Single(x => x.Id == "a").EndReason);
        Assert.Equal("Condition", accepted.Magic.Occurrences.Single(x => x.Id == "b").EndReason);
        Assert.Equal(NativeMagicEffectPhase.Active, accepted.Magic.Occurrences.Single(x => x.Id == "other").Phase);
        Assert.Equal(saveSucceeded ? new[] { "maintenance-damage", "end-a", "end-b" } :
            new[] { "maintenance-damage", "end-b" }, accepted.Magic.Receipts.Select(x => x.EventId));
        Assert.Equal(saveSucceeded ? new[] { "damage", "complete", "maintenance-damage", "save", "condition", "end-a", "end-b" } :
            new[] { "damage", "complete", "maintenance-damage", "save", "condition", "end-b" },
            accepted.Envelope!.NewReceiptIds);
        Assert.Equal(new NativeCombatExecutionRevision("magic", magic.ScopeId, magic.Revision, accepted.Magic.Revision),
            accepted.Envelope.Revisions.Single(x => x.Domain == "magic"));
        Assert.Equal(NativeCombatEventPhase.After, accepted.Events!.Stack[^1].Phase);
        Assert.Equal(5, health.CurrentHitPoints);
        Assert.Equal(3, health.TemporaryHitPoints!.Remaining);
        Assert.Empty(magic.Receipts);
        Assert.Empty(conditions.Roots);
    }

    [Fact]
    public void HealthExecutionRecoveryPreservesIndependentSourcesAndPersistentProne()
    {
        var c = Catalog();
        var h = new NativeHealthState("health-owner", 5, 30, 0, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var s = State(c, O("unconscious", "hp"), O("helpless", "spell"));
        var g = NativeGrappleResolution.Initialize("encounter");
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("heal", "healer", "healing-source", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var current = new NativeCombatHealthExecutionState(h, m, s, g, e, []);
        var recovery = new NativeCombatRecoveryRequest("encounter", "target", h.OwnerId, "healing-source",
            c.RulesetId, c.Fingerprint, new("heal", h.Revision, NativeHealthOperation.Heal, 4), "hp");
        var cm = new NativeConditionMagicRequest(new("condition", s.ScopeId, s.Revision,
            [new(O("unconscious", "hp"), false)]), m.ScopeId, m.Revision, []);
        var r = new NativeCombatHealthExecutionRequest(new("checkpoint", e.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "heal", EvidenceId: "healed",
            Outcome: NativeCombatEventOutcome.Completed), m.ScopeId, m.Revision, s.Revision, g.Revision,
            Recovery: recovery, Consequences: new(cm, g.Revision, []));
        var result = NativeCombatHealthExecution.Plan(c, current, r, new ExecutionAuthority());
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(4, result.Health!.CurrentHitPoints);
        Assert.Contains(O("prone", "hp"), result.Conditions!.Snapshot!.Roots);
        Assert.Contains(O("helpless", "spell"), result.Conditions.Snapshot.Roots);
        Assert.DoesNotContain(O("unconscious", "hp"), result.Conditions.Snapshot.Roots);
        Assert.Same(m, result.Magic);
        Assert.Same(g, result.Grapples);
        Assert.Equal("healer", result.Envelope!.ActorId);
        Assert.Equal("target", result.Envelope.TargetId);
        var wrong = NativeCombatHealthExecution.Plan(c, current, r with { Consequences = r.Consequences! with {
            ConditionMagic = cm with { Conditions = cm.Conditions with { Changes = [new(O("helpless", "spell"), false)] } }
        } }, new ExecutionAuthority());
        Assert.Equal("invalid-input", wrong.Status);
        Assert.Null(wrong.Health);
        Assert.Null(wrong.Envelope);
        Assert.Equal(0, h.CurrentHitPoints);
        Assert.Contains(O("unconscious", "hp"), s.Roots);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void MixedCombatantsReceiveOrdinaryDamageThroughTheSameHealthAndEventContract(string policy, bool reverse)
    {
        var c = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "a", policy).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "b", policy).State!;
        var h = new NativeHealthState("b-health", 5, 30, 20, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var s = State(c);
        var g = NativeGrappleResolution.Initialize("encounter");
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("attack", "a", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.During,
                ProvisionalEvidenceId: "hit")]);
        var state = new NativeCombatHealthExecutionState(h, m, s, g, e, [a, b]);
        // A huge/above-named Standard and a Medium Complex combatant use
        // the same shared encounter without a classification-derived grant.
        var standard = "combatant-model.standard";
        var complex = "combatant-model.complex";
        var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("a", reverse ? complex : standard, reverse ? "size.medium" : "size.index.6"),
            new("b", reverse ? standard : complex, reverse ? "size.index.6" : "size.medium"),
            new("b", "b", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, h.OwnerId, h.Revision));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "a", "b", "weapon",
            c.RulesetId, c.Fingerprint, "melee", context.Actor.SizeId, context.TargetCombatant.SizeId,
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                50, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "weapon", "b", h.OwnerId, h.Revision, c.RulesetId, c.Fingerprint,
                NativeDamageOriginKind.Attack, 8, Attack: attack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
            m.ScopeId, m.Revision, []);
        var request = new NativeCombatHealthExecutionRequest(
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, s.Revision, g.Revision, Damage: damage);
        NativeCombatTargetExecutionPlan Plan(NativeCombatTargetContext ctx, ExecutionAuthority? authority = null,
            long rev = 4) => NativeCombatTargetExecution.PlanOrdinary(c, ctx, rev, state, request, authority ?? new());
        var result = Plan(context);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(12, result.Ordinary!.Health!.CurrentHitPoints);
        Assert.Equal("b", result.Ordinary.Envelope!.TargetId);
        Assert.Equal(new NativeCombatExecutionRevision("target-mapping", "roster", 4, 4),
            result.Ordinary.Envelope.Revisions.Single(x => x.Domain == "target-mapping"));
        Assert.Equal(NativeCombatEventPhase.After, result.Ordinary.Events!.Stack[^1].Phase);
        Assert.Null(result.Specialized);
        Assert.Equal(20, h.CurrentHitPoints);
        Assert.Equal("stale-revision", Plan(context, rev: 5).Status);
        Assert.Equal("unauthorized", Plan(context, new ExecutionAuthority(allowMapping: false)).Status);
        var denied = Plan(context, new ExecutionAuthority(allowTargetReceive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Ordinary);
        Assert.Equal("invalid-input", Plan(context with { Target = context.Target with { TargetId = "component" } }).Status);
        var alternative = context with { Target = context.Target with {
            ReceiverKind = NativeCombatDamageReceiverKind.SourceSpecific, ProcedureId = "authored-vitality"
        } };
        var unavailable = Plan(alternative);
        Assert.Equal("receiver-required", unavailable.Status);
        Assert.Null(unavailable.Ordinary);
        Assert.Null(unavailable.Specialized);
        Assert.Equal(NativeCombatEventPhase.During, e.Stack[^1].Phase);
    }

    [Fact]
    public void ComponentDamageHandoffPreservesExactTargetAndDoesNotAdvanceOrInventVitality()
    {
        var c = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "a", NativeActionBudgetExperiment.Independent).State!;
        var b = NativeCombatActivityResolution.Initialize("encounter", "b", NativeActionBudgetExperiment.Independent).State!;
        var e = new NativeCombatEventState("encounter", 2,
            [new(new("attack", "a", "weapon", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.During,
                ProvisionalEvidenceId: "hit")]);
        var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("a", "combatant-model.standard", "size.medium"),
            new("b", "combatant-model.complex", "size.medium"),
            new("device", "b", NativeCombatTargetKind.Component, NativeCombatDamageReceiverKind.SourceSpecific,
                "device-owner", 7, "authored-device-receiver"));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "a", "device", "weapon",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var request = new NativeCombatSpecializedDamageRequest("damage", "weapon", "device",
            new(c.RulesetId, c.Fingerprint, 20, 50, [3]),
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed), attack);
        NativeCombatTargetExecutionPlan Plan(NativeCombatSpecializedDamageRequest r,
            NativeCombatTargetContext? ctx = null, long rev = 7, ExecutionAuthority? authority = null) =>
            NativeCombatTargetExecution.PrepareSpecializedDamage(c, ctx ?? context, 4, a, b, e, rev, r, authority ?? new());
        var result = Plan(request);
        Assert.Equal("receiver-required", result.Status);
        Assert.Null(result.Ordinary);
        Assert.Equal(7, result.Specialized!.Mitigation.FinalDamage);
        Assert.Null(result.Specialized.Mitigation.ProposedHitPoints);
        Assert.Equal("device", result.Specialized.Context.Target.TargetId);
        Assert.Equal("b", result.Specialized.Context.Target.CombatantId);
        Assert.Equal("authored-device-receiver", result.Specialized.Context.Target.ProcedureId);
        Assert.Equal(new NativeCombatExecutionRevision("specialized-receiver", "device-owner", 7, 7),
            result.Specialized.ReadDependencies.Single(x => x.Domain == "specialized-receiver"));
        Assert.All(result.Specialized.ReadDependencies, x => Assert.Equal(x.ExpectedRevision, x.CandidateRevision));
        Assert.Equal("invalid-input", Plan(request with { Attack = attack with { DefenderId = "b" } }).Status);
        Assert.Equal("invalid-input", Plan(request with { Damage = request.Damage with {
            CurrentHitPoints = 4, MaximumHitPoints = 10 } }).Status);
        var rounded = Plan(request with { Damage = request.Damage with { IncomingDamage = 3 } });
        Assert.Equal("receiver-required", rounded.Status);
        Assert.Equal(0, rounded.Specialized!.Mitigation.FinalDamage);
        Assert.Equal("critical-resolution-required", Plan(request with { Attack = attack with { FirstDie = 20 } }).Status);
        Assert.Equal("stale-revision", Plan(request, rev: 8).Status);
        Assert.Null(Plan(request, authority: new ExecutionAuthority(allowMapping: false)).Specialized);
        Assert.Equal("invalid-input", Plan(request, context with { Target = context.Target with {
            ReceiverKind = NativeCombatDamageReceiverKind.OrdinaryHealth, ProcedureId = null } }).Status);
        Assert.Equal("invalid-input", Plan(request, context with { Target = context.Target with { ProcedureId = null } }).Status);
        Assert.Equal(NativeCombatEventPhase.During, e.Stack[^1].Phase);
        Assert.Equal(2, e.Revision);
    }

    // Test-only in-memory receiving fixture. No production ledger or state
    // owner is created. Track exact committed receipts/roll and grant to
    // exercise the actual authority boundary rather than a permissive stub.
    private sealed class EncounterAuthority() : ExecutionAuthority(allowActivity: true),
        INativeCombatTimedActivityAuthority, INativeCombatTimedRollAuthority
    {
        public NativeMovementAttackGrant? Issued { get; set; }
        public NativeVerifiedCombatAttackRequest? CommittedAttack { get; set; }
        public string? RollReceipt { get; set; }
        public bool GrantConsumed { get; set; }
        public bool AllowFinalReceive { get; set; } = true;
        public bool AllowMovementReceive { get; set; } = true;
        public NativeHealthState? ReceivedHealth { get; set; }
        public NativeConditionOccurrenceSnapshot? ReceivedConditions { get; set; }
        public HashSet<string> Receipts { get; } = new(StringComparer.Ordinal);
        public void Receive(NativeCombatExecutionEnvelope envelope)
        {
            Assert.All(envelope.NewReceiptIds, id => Assert.DoesNotContain(id, Receipts));
            foreach (var id in envelope.NewReceiptIds) Receipts.Add(id);
        }
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatMovementResponseRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeMovementInterruptionRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatEventState e,
            NativeCombatActivityCommand c, NativeCombatEventCommand cp) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, decimal speed) =>
            ReceivedHealth is { CurrentHitPoints: > 0 } && ReceivedConditions is { } conditions &&
            !conditions.Roots.Any(root => root.TargetId == m.ActorId && root.ConditionId == "condition.unconscious");
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r) => Issued is null;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, NativeCombatTimedActivityPlan p) =>
            AllowMovementReceive && p.Envelope!.NewReceiptIds.All(id => !Receipts.Contains(id));
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r, NativeCombatTimedActivityPlan p) =>
            p.Envelope!.NewReceiptIds.All(id => !Receipts.Contains(id));
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r) =>
            Issued is not null && !GrantConsumed && CommittedAttack is null;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) =>
            p.Envelope!.NewReceiptIds.All(id => !Receipts.Contains(id));
        public override bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatActivityState b,
            NativeCombatEventState e, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeMovementAttackSettlementRequest r) =>
            !GrantConsumed && Issued == r.Grant && CommittedAttack == r.Attack;
        public override bool Authorizes(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeMovementAttackExecutionRequest r) =>
            !GrantConsumed && Issued == r.Attack.Grant && CommittedAttack == r.Attack.Attack &&
            RollReceipt == r.RollReceiptId && Receipts.Contains(r.RollReceiptId);
        public override bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeMovementAttackExecutionRequest r, NativeMovementAttackExecutionPlan p) =>
            AllowFinalReceive && !GrantConsumed && p.ConsumedGrant == Issued &&
            p.Health!.Envelope!.NewReceiptIds.All(id => !Receipts.Contains(id));
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    public void MixedEncounterMovementReactionTimedRollHitAndContinuation(string policy, bool zero)
    {
        var c = Catalog();
        var authority = new EncounterAuthority();
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mover", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter",
            "mover", "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var reactor = NativeCombatActivityResolution.Initialize("encounter", "reactor", policy).State!;
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        void Advance(NativeCombatEventCommand command)
        {
            var next = NativeCombatEventResolution.Plan(e, command, authority);
            Assert.Equal("resolved", next.Status);
            e = next.State!;
        }
        Advance(new("open-move", e.Revision, "encounter", NativeCombatEventOperation.Open, "move",
            new("move", "mover", "movement", NativeCombatEventKind.Activity, "path")));
        var response = new NativeCombatMovementResponseRequest("encounter", "move", "reach", "reach-evidence",
            NativeCombatMovementResponseKind.OrdinaryOpportunityAttack, NativeCombatMovementCause.OwnMovementOrAction,
            true, false, true, true, false);
        var pay = new NativeCombatActivityCommand("reaction", reactor.Revision, "encounter", "reactor",
            reactor.TurnId, "opportunity", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var opening = new NativeCombatEventCommand("open-reaction", e.Revision, "encounter",
            NativeCombatEventOperation.Open, "reaction", new("reaction", "reactor", "opportunity",
                NativeCombatEventKind.Reaction, response.CheckpointId, NativeCombatTriggerKind.Event,
                "move", NativeCombatEventPhase.Before, response.EvidenceId, "resource"));
        var deadline = new NativeEffectBoundary("mover", "next", NativeEffectBoundaryPhase.Start);
        var sapUse = new NativeEquipmentMasteryUse(Guid.NewGuid(), "mover", "previous", "trait.equipment.sap",
            "sap-event", "weapon", 1, "origin", true, true);
        var sap = new NativeEquipmentTimedOccurrence(sapUse, NativeEquipmentMasteryEffect.NextAttackDisadvantage,
            "reactor", null, null, new("sap", "encounter", sapUse.TraitId, sapUse.EventId, "reactor", sapUse.EventId,
                0, [new("mastery-deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)]));
        NativeEquipmentTimedObservation Observe(string id) =>
            new(sap, new("encounter", id, 6, [new("mastery-deadline", NativeEffectCriterionState.Unsatisfied, "boundary", deadline)]));
        var scope = new NativeCombatTimedActivityScope(c.RulesetId, c.Fingerprint, "effects", 4, [Observe("reaction")]);
        var responsePlan = NativeCombatTimedActivity.PlanMovementReaction(c, mover, reactor, e, 4,
            new(scope, new(response, mover.Revision, pay, opening)), authority);
        Assert.Equal("ready-for-owner-commit", responsePlan.Status);
        Assert.Empty(responsePlan.Effects!.ConsumedOccurrenceIds!);
        authority.Receive(responsePlan.Envelope!);
        authority.Issued = responsePlan.OrdinaryAttack;
        reactor = responsePlan.Activity!;
        e = responsePlan.Events!;
        Assert.False(reactor.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, reactor.Budget.BonusActionAvailable);
        Advance(new("reaction-provisional", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
            "reaction", EvidenceId: "grant-ready"));
        Advance(new("open-attack", e.Revision, "encounter", NativeCombatEventOperation.Open, "attack",
            new("attack", "reactor", "opportunity", NativeCombatEventKind.Activity, "grant-ready",
                ParentId: "reaction", Timing: NativeCombatEventPhase.During)));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "attack", "reactor", "mover", "opportunity",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                4, 0, NativeCombatWeaponQualification.Proficient), 17, 12, NativeDefenseProfile.Normal,
            new Dictionary<string, int>());
        var rollRequest = new NativeCombatTimedRollRequest("effects", 4, "roll",
            new("encounter", "roll", "reactor", NativeEquipmentTimedUseKind.Attack, [Observe("roll")],
                AttackTargetId: "mover", HoldingId: "weapon"),
            new("roll-checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "attack", EvidenceId: "roll"), reactor.Revision, Attack: attack);
        var roll = NativeCombatTimedRoll.Plan(c, reactor, e, 4, rollRequest, authority);
        Assert.Equal("ready-for-owner-commit", roll.Status);
        Assert.Equal("sap", Assert.Single(roll.Effects!.ConsumedOccurrenceIds!));
        Assert.Equal(12, roll.Attack!.Attack!.NaturalDie);
        Assert.True(roll.Attack.Attack.Hit);
        authority.Receive(roll.Envelope!);
        authority.CommittedAttack = roll.CommittedAttack;
        authority.RollReceipt = "roll";
        e = roll.Events!;
        var h = new NativeHealthState("mover-health", 5, 30, zero ? 5 : 20, null, false, false, []);
        var m = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = State(c);
        var g = NativeGrappleResolution.Initialize("encounter");
        var current = new NativeCombatHealthExecutionState(h, m, conditions, g, e, [mover, reactor]);
        var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("reactor", "combatant-model.standard", "size.medium"),
            new("mover", "combatant-model.complex", "size.medium"),
            new("mover", "mover", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, h.OwnerId, h.Revision));
        var damage = new NativeCombatHealthSettlementRequest(
            new("encounter", "damage", "opportunity", "mover", h.OwnerId, h.Revision, c.RulesetId,
                c.Fingerprint, NativeDamageOriginKind.Attack, 8, Attack: roll.CommittedAttack,
                AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit), m.ScopeId, m.Revision, [],
            OrdinaryZeroPolicyId: zero ? NativeHealthResolution.OrdinaryDeathSavePolicy : null,
            ZeroConditionOccurrenceId: zero ? "hp" : null);
        var condition = new NativeConditionOccurrence("mover", "condition.unconscious", "hp");
        NativeConditionRelationshipRequest? consequences = zero ? new(
            new(new("condition", conditions.ScopeId, conditions.Revision, [new(condition, true)]),
                m.ScopeId, m.Revision, []), g.Revision, []) : null;
        var request = new NativeMovementAttackExecutionRequest(context, 4,
            new(authority.Issued!, reactor.Revision, mover.Revision, roll.CommittedAttack!,
                new("attack-completed", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "attack",
                    EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed), damage),
            "roll", consequences);
        NativeMovementAttackExecutionPlan Hit(NativeMovementAttackExecutionRequest r) =>
            NativeMovementAttackExecution.PlanHit(c, current, 4, r, authority);
        Assert.Equal("invalid-timing", Hit(request with { RollReceiptId = "wrong" }).Status);
        if (zero)
            Assert.Equal("adjudication-required", Hit(request with { Consequences = null }).Status);
        authority.AllowFinalReceive = false;
        var rejected = Hit(request);
        Assert.Equal("owner-transaction-unavailable", rejected.Status);
        Assert.Null(rejected.Health);
        Assert.Null(rejected.ConsumedGrant);
        Assert.False(authority.GrantConsumed);
        authority.AllowFinalReceive = true;
        var hit = Hit(request);
        Assert.Equal("ready-for-owner-commit", hit.Status);
        Assert.Equal(zero ? 0 : 12, hit.Health!.Health!.CurrentHitPoints);
        Assert.Equal(authority.Issued, hit.ConsumedGrant);
        Assert.DoesNotContain("roll", hit.Health.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("reaction", hit.Health.Envelope.NewReceiptIds);
        if (zero) Assert.Contains(condition, hit.Health.Conditions!.Snapshot!.Roots);
        authority.Receive(hit.Health.Envelope);
        authority.GrantConsumed = true;
        authority.ReceivedHealth = hit.Health.Health!;
        authority.ReceivedConditions = hit.Health.Conditions?.Snapshot ?? conditions;
        e = hit.Health.Events!;
        Assert.Equal("unauthorized", Hit(request).Status);
        Advance(new("close-attack", e.Revision, "encounter", NativeCombatEventOperation.Close, "attack",
            EvidenceId: "close-evidence"));
        Assert.True(e.Stack[^1].NeedsReevaluation);
        Advance(new("reevaluate-reaction", e.Revision, "encounter", NativeCombatEventOperation.Reevaluate, "reaction",
            EvidenceId: "hit-settled", Reevaluation: NativeCombatReevaluation.Continue));
        Advance(new("resolve-reaction", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "reaction",
            EvidenceId: "reaction-outcome", Outcome: NativeCombatEventOutcome.Completed));
        Advance(new("close-reaction", e.Revision, "encounter", NativeCombatEventOperation.Close, "reaction",
            EvidenceId: "close-evidence"));
        var move = new NativeCombatActivityCommand("move", mover.Revision, "encounter", "mover", "turn",
            "movement", NativeCombatActivityKind.Move, MovementCost: 5, MovementLimit: 30);
        NativeCombatTimedActivityPlan ContinueMove() => NativeCombatTimedActivity.PlanMovement(c, mover, e, 5,
            new(scope with { ExpectedEffectRevision = 5, Effects = [] }, move,
                new("move-commit", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "move", EvidenceId: "segment"),
                30, new(NativeCombatMovementCause.OwnMovementOrAction, "segment", [])), authority);
        Assert.Equal("reevaluation-required", ContinueMove().Status);
        Advance(new("reevaluate-move", e.Revision, "encounter", NativeCombatEventOperation.Reevaluate, "move",
            EvidenceId: zero ? "incapacitated" : "path-reverified",
            Reevaluation: zero ? NativeCombatReevaluation.Cancel : NativeCombatReevaluation.Continue));
        if (zero)
            Assert.Equal("invalid-timing", ContinueMove().Status);
        else
        {
            authority.AllowMovementReceive = false;
            var rejectedMove = ContinueMove();
            Assert.Equal("owner-transaction-unavailable", rejectedMove.Status);
            Assert.Null(rejectedMove.Envelope);
            Assert.Null(rejectedMove.Activity);
            Assert.Null(rejectedMove.Events);
            Assert.Null(rejectedMove.Effects);
            Assert.Equal(0m, mover.MovementSpent);
            Assert.False(reactor.Budget.ReactionAvailable);
            Assert.True(authority.GrantConsumed);
            authority.AllowMovementReceive = true;
            var continued = ContinueMove();
            Assert.Equal("ready-for-owner-commit", continued.Status);
            Assert.Equal(5m, continued.Activity!.MovementSpent);
            authority.Receive(continued.Envelope!);
            mover = continued.Activity!;
            e = continued.Events!;
            Assert.Equal("stale-revision", ContinueMove().Status);
            Advance(new("resolve-move", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "move",
                EvidenceId: "moved", Outcome: NativeCombatEventOutcome.Completed));
        }
        Assert.Equal(zero ? NativeCombatEventOutcome.Cancelled : NativeCombatEventOutcome.Completed,
            e.Stack[^1].Outcome);
        Advance(new("close-move", e.Revision, "encounter", NativeCombatEventOperation.Close, "move",
            EvidenceId: "close-evidence"));
        Assert.Empty(e.Stack);
        Assert.False(reactor.Budget.ReactionAvailable);
        Assert.True(authority.GrantConsumed);
        Assert.Equal(zero ? 0 : 12, authority.ReceivedHealth!.CurrentHitPoints);
        Assert.Equal(zero, authority.ReceivedConditions!.Roots.Contains(condition));
        Assert.Equal(zero ? 0m : 5m, mover.MovementSpent);
    }
    private sealed class OffensiveExecutionAuthority() : ExecutionAuthority(allowActivity: true),
        INativeOffensiveMissExecutionAuthority, INativeOffensiveCompletionAuthority, INativeCombatTimedRollAuthority
    {
        public bool Receive { get; set; } = true;
        public NativeOffensiveAttackGrant? Issued { get; set; }
        public NativeVerifiedCombatAttackRequest? Historical { get; set; }
        public string HistoricalReceipt { get; set; } = "roll";
        public bool Consumed { get; set; }
        public List<NativeOffensiveCompletedConstituent> ClosedConstituents { get; } = [];
        public HashSet<string> CompletedCheckpoints { get; } = new(StringComparer.Ordinal);
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeOffensiveCompletionExecutionRequest r) =>
            !CompletedCheckpoints.Contains(r.Checkpoint.CommandId) && r.Constituents.SequenceEqual(ClosedConstituents);
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeOffensiveCompletionExecutionRequest r, NativeOffensiveCompletionExecutionPlan p) => Receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeOffensiveCommitmentExecutionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            NativeOffensiveCommitmentExecutionRequest r, NativeOffensiveCommitmentExecutionPlan p) => Receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeOffensiveHitExecutionRequest r) =>
            !Consumed && Issued == r.Grant && Historical == r.Health.Damage?.Damage.Attack && r.RollReceiptId == HistoricalReceipt;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeOffensiveHitExecutionRequest r, NativeOffensiveHitExecutionPlan p) => Receive && !Consumed;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeOffensiveMissExecutionRequest r) =>
            !Consumed && Issued == r.Grant && Historical == r.Attack && r.RollReceiptId == HistoricalReceipt;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, NativeOffensiveMissExecutionRequest r,
            NativeOffensiveMissExecutionPlan p) => Receive && !Consumed;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long revision, NativeCombatTimedRollRequest r) => Issued == r.Attack?.OffensiveGrant && !Consumed;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long revision, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => Receive;
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOffensiveFullTurnKind.Charge, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOffensiveFullTurnKind.Charge, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOffensiveFullTurnKind.WhirlwindAttack, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOffensiveFullTurnKind.WhirlwindAttack, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOffensiveFullTurnKind.Charge, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOffensiveFullTurnKind.Charge, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeOffensiveFullTurnKind.WhirlwindAttack, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeOffensiveFullTurnKind.WhirlwindAttack, true)]
    public void OffensiveFullTurnCommitsOneConstituentAndReceivesHistoricalOutcomeWithoutSecondPayment(
        string policy, NativeOffensiveFullTurnKind kind, bool miss)
    {
        var c = Catalog();
        var auth = new OffensiveExecutionAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), auth).State!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        void Advance(NativeCombatEventCommand command)
        {
            var result = NativeCombatEventResolution.Plan(e, command, auth);
            Assert.Equal("resolved", result.Status);
            e = result.State!;
        }
        Advance(new("open-procedure", e.Revision, "encounter", NativeCombatEventOperation.Open, "procedure",
            new("procedure", "actor", "technique", NativeCombatEventKind.Activity, "opening")));
        var charge = kind == NativeOffensiveFullTurnKind.Charge;
        var declaration = new NativeOffensiveFullTurnDeclaration(kind, charge ? ["target"] : ["target", "other"],
            charge ? 30m : null, charge ? new("actor", "next", NativeEffectBoundaryPhase.Start) : null);
        var begin = new NativeCombatActivityCommand("procedure", actor.Revision, "encounter", "actor", "turn",
            "technique", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction,
            OffensiveDeclaration: declaration);
        NativeOffensiveCommitmentExecutionPlan Commit(NativeCombatActivityCommand command, string receipt) =>
            NativeOffensiveExecution.Commit(c, actor, e, new(c.RulesetId, c.Fingerprint, command,
                new("cp-" + receipt, e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    command.EventId, EvidenceId: receipt)), auth);
        var paid = Commit(begin, "paid");
        Assert.Equal("ready-for-owner-commit", paid.Status);
        actor = paid.Activity!; e = paid.Events!;
        Assert.False(actor.PrimaryActionAvailable);
        Assert.Empty(actor.AttackSequences);
        if (charge)
        {
            Advance(new("open-approach", e.Revision, "encounter", NativeCombatEventOperation.Open, "approach",
                new("approach", "actor", "technique", NativeCombatEventKind.Activity, "approach-fact",
                    ParentId: "procedure", Timing: NativeCombatEventPhase.During)));
            var move = new NativeCombatActivityCommand("approach", actor.Revision, "encounter", "actor", "turn",
                "technique", NativeCombatActivityKind.Move, MovementCost: 20, MovementLimit: 60,
                OffensiveProcedureId: "procedure", ChargeApproach: new(20, true, true));
            var moved = NativeCombatCommitmentResolution.Plan(actor, e, move,
                new("move-cp", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "approach",
                    EvidenceId: "moved"), auth, auth);
            Assert.Equal("resolved", moved.Status);
            actor = moved.Activity!; e = moved.Events!;
            Advance(new("resolve-approach", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "approach",
                EvidenceId: "approach-settled", Outcome: NativeCombatEventOutcome.Completed));
            Advance(new("close-approach", e.Revision, "encounter", NativeCombatEventOperation.Close, "approach",
                EvidenceId: "closed"));
            Advance(new("recheck", e.Revision, "encounter", NativeCombatEventOperation.Reevaluate, "procedure",
                EvidenceId: "approach-verified", Reevaluation: NativeCombatReevaluation.Continue));
            Assert.NotNull(actor.ChargeExposure);
        }
        Advance(new("open-child", e.Revision, "encounter", NativeCombatEventOperation.Open, "child",
            new("child", "actor", "technique", NativeCombatEventKind.Activity, "target-fact",
                ParentId: "procedure", Timing: NativeCombatEventPhase.During)));
        var child = new NativeCombatActivityCommand("child", actor.Revision, "encounter", "actor", "turn",
            "technique", NativeCombatActivityKind.IndividualAttack, OffensiveProcedureId: "procedure",
            OffensiveTargetId: "target");
        var committed = Commit(child, "child-paid");
        Assert.Equal("ready-for-owner-commit", committed.Status);
        actor = committed.Activity!; e = committed.Events!;
        auth.Issued = committed.Grant;
        var firstGrant = auth.Issued!;
        Assert.Equal(kind, firstGrant.Kind);
        Assert.Equal("target", Assert.Single(actor.OffensiveFullTurn!.AttemptedTargetIds));
        var attack = new NativeVerifiedCombatAttackRequest("encounter", "child", "actor", "target", "technique",
            c.RulesetId, c.Fingerprint, "melee", "size.medium", "size.medium",
            new(NativeProficiencyPlaytest.PolicyId, [], NativeCombatAttackSourceKind.Weapon,
                3, 0, NativeCombatWeaponQualification.Proficient), miss ? 2 : 15, null, NativeDefenseProfile.Normal,
            new Dictionary<string, int>(), OffensiveGrant: auth.Issued);
        var roll = NativeCombatTimedRoll.Plan(c, actor, e, 4, new("effects", 4, "roll",
            new("encounter", "roll", "actor", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target"),
            new("roll-cp", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "child", EvidenceId: "roll"),
            actor.Revision, Attack: attack), auth);
        Assert.Equal("ready-for-owner-commit", roll.Status);
        auth.Historical = roll.CommittedAttack;
        e = roll.Events!;
        var h = new NativeHealthState("owner", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var g = NativeGrappleResolution.Initialize("encounter");
        var conditions = State(c);
        var current = new NativeCombatHealthExecutionState(h, magic, conditions, g, e, [actor, target]);
        var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                h.OwnerId, h.Revision));
        var missRequest = new NativeOffensiveMissExecutionRequest(context, 4, actor.Revision, target.Revision,
            auth.Issued, "roll", roll.CommittedAttack!,
            new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed));
        NativeOffensiveMissExecutionPlan Miss(NativeOffensiveMissExecutionRequest r) =>
            NativeOffensiveExecution.PlanMiss(c, actor, target, e, 4, r, auth);
        if (miss)
        {
            Assert.Equal("invalid-timing", Miss(missRequest with { RollReceiptId = "wrong" }).Status);
            Assert.Equal("stale-revision", Miss(missRequest with { ExpectedTargetRevision = target.Revision + 1 }).Status);
            Assert.Equal("invalid-input", Miss(missRequest with {
                Resolution = missRequest.Resolution with { EvidenceId = "roll" } }).Status);
            Assert.Equal("unauthorized", Miss(missRequest with {
                Attack = missRequest.Attack with { FirstDie = 15 } }).Status);
            auth.Receive = false;
            var refused = Miss(missRequest);
            Assert.Equal("owner-transaction-unavailable", refused.Status);
            Assert.Null(refused.Envelope);
            Assert.Null(refused.Events);
            Assert.Null(refused.ConsumedGrant);
            Assert.Null(refused.Attack);
            auth.Receive = true;
            var settled = Miss(missRequest);
            Assert.Equal("ready-for-owner-commit", settled.Status);
            Assert.False(settled.Attack!.Attack!.Hit);
            Assert.Equal(auth.Issued, settled.ConsumedGrant);
            Assert.Equal(new[] { "settled", "complete" }, settled.Envelope!.NewReceiptIds);
            Assert.All(settled.Envelope.Revisions.Where(x => x.Domain != "events"),
                x => Assert.Equal(x.ExpectedRevision, x.CandidateRevision));
            Assert.Equal(NativeCombatEventOutcome.Completed, settled.Events!.Stack[^1].Outcome);
            Assert.Empty(actor.AttackSequences);
            Assert.False(actor.PrimaryActionAvailable);
            auth.Consumed = true;
            Assert.Equal("unauthorized", Miss(missRequest).Status);
            e = settled.Events!;
        }
        else
        {
            Assert.Equal("invalid-input", Miss(missRequest).Status);
            var damage = new NativeCombatHealthSettlementRequest(
                new("encounter", "damage", "technique", "target", h.OwnerId, h.Revision, c.RulesetId, c.Fingerprint,
                    NativeDamageOriginKind.Attack, 8, Attack: roll.CommittedAttack, AttackDisposition: NativeDamageAttackDisposition.OrdinaryHit),
                magic.ScopeId, magic.Revision, []);
            var request = new NativeOffensiveHitExecutionRequest(context, 4, actor.Revision, auth.Issued, "roll",
                new(new("complete", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                    EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed), magic.ScopeId, magic.Revision,
                    conditions.Revision, g.Revision, Damage: damage));
            NativeOffensiveHitExecutionPlan Hit(NativeOffensiveHitExecutionRequest r) =>
                NativeOffensiveExecution.PlanHit(c, current, 4, r, auth);
            Assert.Equal("invalid-timing", Hit(request with { RollReceiptId = "wrong" }).Status);
            auth.Receive = false;
            var rejected = Hit(request);
            Assert.Equal("owner-transaction-unavailable", rejected.Status);
            Assert.Null(rejected.Health);
            Assert.Null(rejected.ConsumedGrant);
            auth.Receive = true;
            var result = Hit(request);
            Assert.Equal("ready-for-owner-commit", result.Status);
            Assert.Equal(12, result.Health!.Health!.CurrentHitPoints);
            Assert.Equal(auth.Issued, result.ConsumedGrant);
            Assert.DoesNotContain("roll", result.Health.Envelope!.NewReceiptIds);
            Assert.Empty(actor.AttackSequences);
            Assert.False(actor.PrimaryActionAvailable);
            auth.Consumed = true;
            Assert.Equal("unauthorized", Hit(request).Status);
            e = result.Health.Events!;
        }

        void CloseConstituent(NativeOffensiveAttackGrant grant, string closure)
        {
            var result = NativeCombatEventResolution.Plan(e, new(closure, e.Revision, "encounter",
                NativeCombatEventOperation.Close, grant.EventId, EvidenceId: closure + "-evidence"), auth);
            Assert.Equal("resolved", result.Status);
            Assert.NotNull(result.ClosedEvent);
            auth.ClosedConstituents.Add(new(grant, result.ClosedEvent!, closure));
            e = result.State!;
            Assert.True(e.Stack[^1].NeedsReevaluation);
        }
        void ReevaluateParent(string id) => Advance(new(id, e.Revision, "encounter",
            NativeCombatEventOperation.Reevaluate, "procedure", EvidenceId: id + "-evidence",
            Reevaluation: NativeCombatReevaluation.Continue));
        CloseConstituent(firstGrant, "close-child");
        NativeOffensiveCompletionExecutionRequest CompletionRequest(bool close = false) =>
            new(c.RulesetId, c.Fingerprint, actor.Revision, "procedure", auth.ClosedConstituents.ToArray(),
                new(close ? "close-parent" : "complete-parent", e.Revision, "encounter",
                    close ? NativeCombatEventOperation.Close : NativeCombatEventOperation.Resolve, "procedure",
                    EvidenceId: close ? "parent-closed" : "parent-settled",
                    Outcome: close ? null : NativeCombatEventOutcome.Completed));
        NativeOffensiveCompletionExecutionPlan Complete(NativeOffensiveCompletionExecutionRequest r) =>
            NativeOffensiveExecution.PlanCompletion(c, actor, e, r, auth);
        Assert.Equal("reevaluation-required", Complete(CompletionRequest()).Status);
        ReevaluateParent("recheck-first");
        if (!charge)
        {
            Assert.Equal("incomplete-procedure", Complete(CompletionRequest()).Status);
            var other = NativeCombatActivityResolution.Initialize("encounter", "other", policy).State!;
            Advance(new("open-other", e.Revision, "encounter", NativeCombatEventOperation.Open, "child-other",
                new("child-other", "actor", "technique", NativeCombatEventKind.Activity, "other-target-fact",
                    ParentId: "procedure", Timing: NativeCombatEventPhase.During)));
            var nextChild = Commit(child with { EventId = "child-other", ExpectedRevision = actor.Revision,
                OffensiveTargetId = "other" }, "other-paid");
            Assert.Equal("ready-for-owner-commit", nextChild.Status);
            actor = nextChild.Activity!; e = nextChild.Events!;
            auth.Issued = nextChild.Grant;
            auth.Consumed = false;
            auth.HistoricalReceipt = "roll-other";
            var otherAttack = attack with { EventId = "child-other", DefenderId = "other",
                FirstDie = 2, OffensiveGrant = auth.Issued };
            var otherRoll = NativeCombatTimedRoll.Plan(c, actor, e, 4, new("effects", 4, "roll-other",
                new("encounter", "roll-other", "actor", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "other"),
                new("roll-other-cp", e.Revision, "encounter", NativeCombatEventOperation.Provisional,
                    "child-other", EvidenceId: "roll-other"), actor.Revision, Attack: otherAttack), auth);
            Assert.Equal("ready-for-owner-commit", otherRoll.Status);
            auth.Historical = otherRoll.CommittedAttack;
            e = otherRoll.Events!;
            var otherContext = context with {
                TargetCombatant = new("other", "combatant-model.standard", "size.medium"),
                Target = new("other", "other", NativeCombatTargetKind.Creature,
                    NativeCombatDamageReceiverKind.OrdinaryHealth, "other-health", 0)
            };
            var otherMiss = NativeOffensiveExecution.PlanMiss(c, actor, other, e, 4,
                new(otherContext, 4, actor.Revision, other.Revision, auth.Issued!, "roll-other",
                    otherRoll.CommittedAttack!,
                    new("complete-other", e.Revision, "encounter", NativeCombatEventOperation.Resolve,
                        "child-other", EvidenceId: "other-settled", Outcome: NativeCombatEventOutcome.Completed)), auth);
            Assert.Equal("ready-for-owner-commit", otherMiss.Status);
            e = otherMiss.Events!;
            auth.Consumed = true;
            CloseConstituent(auth.Issued!, "close-other");
            ReevaluateParent("recheck-other");
        }
        var finish = CompletionRequest();
        Assert.Equal("invalid-input", Complete(finish with { Constituents = [] }).Status);
        Assert.Equal("invalid-input", Complete(finish with {
            Checkpoint = finish.Checkpoint with { EvidenceId = "close-child" } }).Status);
        Assert.Equal("stale-revision", Complete(finish with { ExpectedActorRevision = actor.Revision + 1 }).Status);
        auth.Receive = false;
        var refusedFinish = Complete(finish);
        Assert.Equal("owner-transaction-unavailable", refusedFinish.Status);
        Assert.Null(refusedFinish.Envelope);
        Assert.Null(refusedFinish.Events);
        Assert.Null(refusedFinish.ClosedEvent);
        auth.Receive = true;
        var completed = Complete(finish);
        Assert.Equal("ready-for-owner-commit", completed.Status);
        Assert.Equal(NativeCombatEventPhase.After, completed.Events!.Stack[^1].Phase);
        Assert.Null(completed.ClosedEvent);
        Assert.Equal(new[] { "parent-settled", "complete-parent" }, completed.Envelope!.NewReceiptIds);
        Assert.Equal(actor.Revision, completed.Envelope.Revisions.Single(x => x.Domain == "activity").CandidateRevision);
        auth.CompletedCheckpoints.Add(finish.Checkpoint.CommandId);
        Assert.Equal("unauthorized", Complete(finish).Status);
        e = completed.Events!;
        var close = CompletionRequest(close: true);
        auth.Receive = false;
        Assert.Null(Complete(close).ClosedEvent);
        auth.Receive = true;
        var closed = Complete(close);
        Assert.Equal("ready-for-owner-commit", closed.Status);
        Assert.Equal("procedure", closed.ClosedEvent!.Opening.ActivityId);
        Assert.Empty(closed.Events!.Stack);
        Assert.False(actor.PrimaryActionAvailable);
        Assert.NotNull(actor.FullTurnAllowed);
        if (charge) Assert.NotNull(actor.ChargeExposure);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    public void CoupDeGraceReceivesExactFortitudeDirectZeroAndDependentState(string policy, bool success)
    {
        var c = Catalog();
        var authority = new OffensiveExecutionAuthority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        actor = NativeCombatActivityResolution.Plan(actor, new("start", actor.Revision, "encounter", "actor",
            "turn", "initiative", NativeCombatActivityKind.StartTurn), authority).State!;
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        void Advance(NativeCombatEventCommand command)
        {
            var result = NativeCombatEventResolution.Plan(e, command, authority);
            Assert.Equal("resolved", result.Status);
            e = result.State!;
        }
        Advance(new("open-procedure", e.Revision, "encounter", NativeCombatEventOperation.Open, "procedure",
            new("procedure", "actor", "coup", NativeCombatEventKind.Activity, "opening")));
        var paid = NativeOffensiveExecution.Commit(c, actor, e,
            new(c.RulesetId, c.Fingerprint, new("procedure", actor.Revision, "encounter", "actor", "turn",
                "coup", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction,
                OffensiveDeclaration: new(NativeOffensiveFullTurnKind.CoupDeGrace, ["target"])),
                new("pay", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "procedure",
                    EvidenceId: "paid")), authority);
        Assert.Equal("ready-for-owner-commit", paid.Status);
        actor = paid.Activity!; e = paid.Events!;
        Advance(new("open-child", e.Revision, "encounter", NativeCombatEventOperation.Open, "child",
            new("child", "actor", "coup", NativeCombatEventKind.Activity, "helpless",
                ParentId: "procedure", Timing: NativeCombatEventPhase.During)));
        var child = NativeOffensiveExecution.Commit(c, actor, e,
            new(c.RulesetId, c.Fingerprint, new("child", actor.Revision, "encounter", "actor", "turn",
                "coup", NativeCombatActivityKind.IndividualAttack, OffensiveProcedureId: "procedure",
                OffensiveTargetId: "target"),
                new("child-cp", e.Revision, "encounter", NativeCombatEventOperation.Provisional, "child",
                    EvidenceId: "critical")), authority);
        Assert.Equal("ready-for-owner-commit", child.Status);
        actor = child.Activity!; e = child.Events!;
        var grant = child.Grant!;
        var h = new NativeHealthState("owner", 5, 30, 25, null, false, false, []);
        var m = Magic(c);
        var g = new NativeGrappleState("encounter", 2, [new("hold", "target", "b", "hand", true)]);
        var s = State(c, new("b", "condition.grappled", "hold"), new("b", "condition.pinned", "hold"),
            O("helpless", "spell"));
        var current = new NativeCombatHealthExecutionState(h, m, s, g, e, [actor, target]);
        var hit = new NativeVerifiedDamageRequest("encounter", "damage", "coup", "target", h.OwnerId,
            h.Revision, c.RulesetId, c.Fingerprint, NativeDamageOriginKind.AutomaticCriticalAttack, 12,
            DamageModificationPercent: 50, ApplicableDamageReduction: [1],
            AttackDisposition: NativeDamageAttackDisposition.ResolvedCriticalHit, CriticalEvidenceId: "critical",
            AutomaticCriticalGrant: grant);
        var save = new NativeVerifiedSavingThrowRequest("encounter", "fortitude", "target", "coup",
            c.RulesetId, c.Fingerprint, "fortitude", 15,
            new("constitution", 2, 0, ExtendedSaveModifier: 2), success ? 11 : 10, null, false, []);
        var coup = new NativeCoupDeGraceRequest(hit, ZeroConsequenceEventId: success ? null : "direct-zero",
            VerifiedSave: save);
        var damage = new NativeCombatHealthSettlementRequest(hit, m.ScopeId, m.Revision, [],
            OrdinaryZeroPolicyId: success ? null : NativeHealthResolution.OrdinaryDeathSavePolicy,
            ZeroConditionOccurrenceId: success ? null : "hp");
        var root = O("unconscious", "hp");
        var end = new NativeConditionConcentrationEnd("target", "condition.incapacitated", "hp");
        var consequences = success ? null : new NativeConditionRelationshipRequest(
            new(new("condition", s.ScopeId, s.Revision, [new(root, true),
                new(new("b", "condition.grappled", "hold"), false),
                new(new("b", "condition.pinned", "hold"), false)]), m.ScopeId, m.Revision,
                [new("end-a", "evidence-a", "a", "commitment", end),
                 new("end-b", "evidence-b", "b", "commitment", end)]),
            g.Revision, [new("break", "hold", new(root, "condition.incapacitated"))]);
        var r = new NativeCombatHealthExecutionRequest(
            new("checkpoint", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "child",
                EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed),
            m.ScopeId, m.Revision, s.Revision, g.Revision, Damage: damage, Consequences: consequences, CoupDeGrace: coup);
        var context = new NativeCombatTargetContext(c.RulesetId, c.Fingerprint, "encounter", "roster", 4,
            new("actor", "combatant-model.standard", "size.medium"), new("target", "combatant-model.complex", "size.medium"),
            new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                h.OwnerId, h.Revision));
        NativeCombatTargetExecutionPlan Plan(NativeCombatHealthExecutionRequest req,
            ExecutionAuthority? verifier = null) =>
            NativeCombatTargetExecution.PlanOrdinary(c, context, 4, current, req, verifier ?? authority);
        var result = Plan(r);
        Assert.Equal("ready-for-owner-commit", result.Status);
        var p = result.Ordinary!;
        Assert.Equal(15, p.CoupDeGrace!.FortitudeDc);
        Assert.Equal(success, p.CoupDeGrace.FortitudeSucceeded);
        Assert.Equal(5, p.Mitigation!.FinalDamage);
        Assert.Equal(5, p.CoupDeGrace.Damage!.Health!.HitPointsLost);
        Assert.Equal(success ? 20 : 0, p.Health!.CurrentHitPoints);
        Assert.Equal(success ? 6L : 7L, p.Health.Revision);
        Assert.False(p.Health.Dead);
        Assert.Contains("fortitude", p.Envelope!.NewReceiptIds);
        Assert.DoesNotContain("critical", p.Envelope.NewReceiptIds);
        Assert.DoesNotContain("child", p.Envelope.NewReceiptIds);
        if (!success)
        {
            Assert.Contains("direct-zero", p.Envelope.NewReceiptIds);
            Assert.Contains(root, p.Conditions!.Snapshot!.Roots);
            Assert.Empty(p.Grapples!.Holds);
            Assert.All(p.Magic!.Occurrences.Where(x => x.Id != "other"),
                x => Assert.Equal(NativeMagicEffectPhase.Terminated, x.Phase));
        }
        else
        {
            Assert.Null(p.Conditions);
            Assert.Single(p.Grapples!.Holds);
            Assert.Equal(m, p.Magic);
        }
        Assert.Equal("adjudication-required", Plan(r with { CoupDeGrace = null }).Status);
        Assert.Equal("invalid-input", Plan(r with { CoupDeGrace = coup with { VerifiedSave = save with { Dc = 14 } } }).Status);
        Assert.Equal("invalid-input", Plan(r with { CoupDeGrace = coup with { VerifiedSave = save with { EventId = "damage" } } }).Status);
        Assert.Equal("unauthorized", Plan(r, new ExecutionAuthority(allowCoup: false)).Status);
        var denied = Plan(r, new ExecutionAuthority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Ordinary);
        if (!success) Assert.Equal("adjudication-required", Plan(r with { Consequences = null }).Status);
        Assert.Equal(25, h.CurrentHitPoints);
        Assert.False(actor.PrimaryActionAvailable);
        Assert.Empty(actor.AttackSequences);
        Assert.Equal(NativeCombatEventPhase.After, p.Events!.Stack[^1].Phase);
    }

}
