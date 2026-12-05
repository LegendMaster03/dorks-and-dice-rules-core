using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMountedResolutionTests
{
    private sealed class Authority(bool allow = true) : INativeMountedAuthority
    {
        public bool Authorizes(NativeMountedState s, NativeCombatActivityState a, NativeMountedCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
    }
    private static NativeCombatActivityState Activity(string actor)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", actor, NativeActionBudgetExperiment.Independent).State!;
        return NativeCombatActivityResolution.Plan(a, new("start", a.Revision, a.EncounterId, actor,
            "turn", "initiative", NativeCombatActivityKind.StartTurn), new Authority()).State!;
    }
    private static NativeMountedCommand Mount(NativeMountedState s, NativeCombatActivityState a, NativeMountType type,
        string mountSize = "size.huge") => new("mount-event", s.Revision, a.Revision, a.ActorId, "mount-source",
            NativeMountedOperation.Mount, "relation", "mount", type, new("size.medium", mountSize, 30, 30));
    private static NativeMountedPlan Apply(NativeMountedState s, NativeCombatActivityState a, NativeMountedCommand c)
    {
        var r = NativeMountedResolution.Plan(s, a, c, new Authority());
        Assert.Equal("resolved", r.Status);
        return r;
    }

    [Theory]
    [InlineData(NativeMountType.Controlled)]
    [InlineData(NativeMountType.Independent)]
    [InlineData(NativeMountType.Unwilling)]
    public void MountAndDismountUseHalfSpeedAndPreserveType(NativeMountType type)
    {
        var s = NativeMountedResolution.Initialize("encounter"); var a = Activity("rider");
        var r = Apply(s, a, Mount(s, a, type));
        Assert.Equal(type, Assert.Single(r.State!.Relationships).Type);
        Assert.Equal(15m, r.ActivityState!.MovementSpent);
        s = r.State; a = r.ActivityState;
        var dismount = new NativeMountedCommand("dismount", s.Revision, a.Revision, a.ActorId, "mount-source",
            NativeMountedOperation.Dismount, "relation", Movement: new("size.medium", "size.huge", 30, 30));
        r = Apply(s, a, dismount);
        Assert.Empty(r.State!.Relationships);
        Assert.Equal(30m, r.ActivityState!.MovementSpent);
        Assert.False(Assert.Single(r.Removed!).FallProne);
    }

    [Fact]
    public void OrdinarySizeLimitsAndScopeExceptionsAreDistinct()
    {
        var s = NativeMountedResolution.Initialize("encounter"); var a = Activity("rider");
        Assert.Equal("resolved", NativeMountedResolution.Plan(s, a, Mount(s, a, NativeMountType.Controlled, "size.large"), new Authority()).Status);
        var unwilling = Mount(s, a, NativeMountType.Unwilling, "size.large");
        Assert.Equal("ineligible", NativeMountedResolution.Plan(s, a, unwilling, new Authority()).Status);
        Assert.Equal("resolved", NativeMountedResolution.Plan(s, a, unwilling with { VerifiedSizeException = true }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeMountedResolution.Plan(s, a, unwilling, new Authority(false)).Status);
        Assert.Equal("stale-revision", NativeMountedResolution.Plan(s, a, unwilling with { ExpectedRevision = 1 }, new Authority()).Status);
    }

    [Theory]
    [InlineData(true, false, 10)]
    [InlineData(true, true, 5)]
    [InlineData(false, false, 5)]
    public void TraversalUsesActualBodyLocationAndClimbException(bool conscious, bool climb, int cost)
    {
        var s = new NativeMountedState("encounter", 0, [new("relation", "rider", "mount", NativeMountType.Unwilling, "back")]);
        var a = Activity("rider");
        var r = Apply(s, a, new("traverse", 0, a.Revision, "rider", "mount-source",
            NativeMountedOperation.Traverse, "relation", Movement: new("size.medium", "size.huge", 30, 30, 5, conscious, climb),
            BodyLocationId: "shoulder"));
        Assert.Equal((decimal)cost, r.ActivityState!.MovementSpent);
        Assert.Equal("shoulder", Assert.Single(r.State!.Relationships).BodyLocationId);
    }

    [Fact]
    public void ShakeOffIncludesEveryUnwantedRiderAndLeavesCooperativeRiders()
    {
        var s = new NativeMountedState("encounter", 0,
            [new("one", "rider-a", "mount", NativeMountType.Unwilling),
             new("two", "rider-b", "mount", NativeMountType.Unwilling),
             new("three", "rider-c", "mount", NativeMountType.Independent)]);
        var a = Activity("mount");
        var c = new NativeMountedCommand("shake", 0, a.Revision, "mount", "shake-source",
            NativeMountedOperation.ShakeOff, MountProficiencyModifier: 4, MountStrengthModifier: 3,
            Saves: [new("one", "save-a", NativeShakeOffAbility.Strength, 14, false, false),
                new("two", "save-b", NativeShakeOffAbility.Dexterity, 15, true, true)]);
        var r = Apply(s, a, c);
        Assert.Equal(15, r.ShakeOffDc);
        Assert.Equal(2, r.State!.Relationships.Count);
        var removal = Assert.Single(r.Removed!);
        Assert.Equal("rider-a", removal.RiderId);
        Assert.True(removal.FallProne);
        Assert.True(removal.EvaluateFalling);
        Assert.False(r.ActivityState!.Budget.BonusActionAvailable);
        Assert.True(r.ActivityState.PrimaryActionAvailable);
        Assert.Equal("invalid-input", NativeMountedResolution.Plan(s, a, c with { Saves = [c.Saves![0]] }, new Authority()).Status);
        Assert.Equal("invalid-input", NativeMountedResolution.Plan(s, a, c with
            { Saves = [c.Saves![0], c.Saves[1] with { BracingAdvantageGranted = false }] }, new Authority()).Status);
        var substituted = Apply(s, a, c with { UseActionInsteadOfBonus = true });
        Assert.True(substituted.ActivityState!.Budget.BonusActionAvailable);
        Assert.False(substituted.ActivityState.PrimaryActionAvailable);
    }

    [Fact]
    public void MountedCyclesAndDuplicateRiderAreRejected()
    {
        var s = new NativeMountedState("encounter", 0, [new("old", "mount", "rider", NativeMountType.Controlled)]);
        var a = Activity("rider");
        Assert.Equal("invalid-input", NativeMountedResolution.Plan(s, a, Mount(s, a, NativeMountType.Controlled), new Authority()).Status);
        s = s with { Relationships = [new("old", "rider", "another", NativeMountType.Independent)] };
        Assert.Equal("unavailable", NativeMountedResolution.Plan(s, a, Mount(s, a, NativeMountType.Controlled), new Authority()).Status);
    }

    private sealed class EventAuthority(bool allowEvent = true) : INativeMountedEventAuthority
    {
        public bool Authorizes(NativeMountedState s, NativeCombatActivityState a, NativeMountedCommand c) => true;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowEvent;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeBraceState s, NativeCombatActivityState a, NativeBraceCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence s, NativeEffectTimingObservation o) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeMountedState s, NativeCombatActivityState a,
            NativeCombatEventState e, NativeMountedEventRequest r) => true;
    }
    private static NativeCatalogSnapshot Catalog()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "conditions.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }
    private static NativeCombatEventState Event(NativeMountedCommand c) =>
        new("encounter", 3, [new(new(c.EventId, c.ActorId, c.SourceId, NativeCombatEventKind.Activity, "opening"),
            NativeCombatEventPhase.Before)]);
    private static NativeCombatEventCommand Complete(NativeMountedCommand c) =>
        new("complete", 3, "encounter", NativeCombatEventOperation.Resolve, c.EventId,
            EvidenceId: "settled", Outcome: NativeCombatEventOutcome.Completed);

    [Fact]
    public void MountedMovementCommitsOnlyAtCurrentReevaluatedEvent()
    {
        var catalog = Catalog();
        var s = NativeMountedResolution.Initialize("encounter");
        var a = Activity("rider");
        var c = Mount(s, a, NativeMountType.Unwilling);
        var e = Event(c);
        var r = new NativeMountedEventRequest(c, Complete(c), []);
        var result = NativeMountedEventSettlement.Plan(catalog, s, a, e, r, new EventAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(15m, result.Mounted!.ActivityState!.MovementSpent);
        Assert.Single(result.Mounted.State!.Relationships);
        Assert.Equal(NativeCombatEventPhase.After, result.Events!.Stack[^1].Phase);
        Assert.Empty(s.Relationships);
        Assert.Empty(result.Conditions!);
        var suspended = e with { Stack = [e.Stack[0] with { NeedsReevaluation = true }] };
        Assert.Equal("reevaluation-required", NativeMountedEventSettlement.Plan(catalog, s, a, suspended,
            r, new EventAuthority()).Status);
        var denied = NativeMountedEventSettlement.Plan(catalog, s, a, e, r, new EventAuthority(false));
        Assert.Equal("unauthorized", denied.Status);
        Assert.Null(denied.Mounted);
        Assert.Null(denied.Events);
    }

    [Fact]
    public void ShakeOffResolvesActualRiderDiceAndLiveBraceWithoutInventingTotals()
    {
        var catalog = Catalog();
        var s = new NativeMountedState("encounter", 0,
            [new("one", "rider-a", "mount", NativeMountType.Unwilling),
             new("two", "rider-b", "mount", NativeMountType.Unwilling),
             new("three", "rider-c", "mount", NativeMountType.Independent)]);
        var a = Activity("mount");
        var c = new NativeMountedCommand("shake", 0, a.Revision, "mount", "shake-source",
            NativeMountedOperation.ShakeOff, MountProficiencyModifier: 4, MountStrengthModifier: 3);
        var first = Activity("rider-a");
        var second = Activity("rider-b");
        var b1 = NativeBraceResolution.Initialize("encounter", "rider-a");
        var b2 = new NativeBraceState("encounter", "rider-b", 1, new("brace", "brace-source",
            "mount", NativeBraceSupportKind.Creature, 0,
            new("rider-b", "next-turn", NativeEffectBoundaryPhase.Start)));
        var observation = new NativeBraceCommand("observe", 1, second.Revision, "brace-source",
            NativeBraceOperation.Observe, Observation: new("encounter", "observe", 1,
                [new("brace-next-start", NativeEffectCriterionState.Unsatisfied, "boundary", b2.Occurrence!.Deadline),
                 new("brace-left-support", NativeEffectCriterionState.Unsatisfied, "position"),
                 new("brace-incapacitated", NativeEffectCriterionState.Unsatisfied, "condition")]));
        NativeVerifiedSavingThrowRequest Save(string actor, string ability, int? die, int? secondDie,
            bool advantage, IReadOnlyList<string>? conditions = null) =>
            new("encounter", "save-" + actor, actor, c.SourceId, catalog.RulesetId, catalog.Fingerprint,
                ability, 15, new(ability, 0, 0, false, NativeProficiencyPlaytest.PolicyId, []),
                die, secondDie, false, conditions ?? [], AdvantageGranted: advantage);
        var r = new NativeMountedEventRequest(c, Complete(c),
            [new("one", Save("rider-a", "strength", 14, null, false), b1, first),
             new("two", Save("rider-b", "dexterity", 9, 15, true), b2, second, observation)]);
        var result = NativeMountedEventSettlement.Plan(catalog, s, a, Event(c), r, new EventAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(15, result.Mounted!.ShakeOffDc);
        Assert.Equal(2, result.Mounted.State!.Relationships.Count);
        Assert.Equal("rider-a", Assert.Single(result.Mounted.Removed!).RiderId);
        Assert.True(Assert.Single(result.Mounted.Removed!).EvaluateFalling);
        Assert.Equal(new NativeConditionOccurrenceChange(new("rider-a", "condition.prone", "shake"), true),
            Assert.Single(result.Conditions!));
        Assert.Equal("brace", Assert.Single(result.Braces!).Occurrence!.Id);
        Assert.False(result.Mounted.ActivityState!.Budget.BonusActionAvailable);
        Assert.True(result.Mounted.ActivityState.PrimaryActionAvailable);
        Assert.Equal("invalid-input", NativeMountedEventSettlement.Plan(catalog, s, a, Event(c),
            r with { Saves = [r.Saves[0], r.Saves[1] with { Save = r.Saves[1].Save with
                { AdvantageGranted = false } }] }, new EventAuthority()).Status);
        Assert.Equal("invalid-input", NativeMountedEventSettlement.Plan(catalog, s, a, Event(c),
            r with { Saves = [r.Saves[0]] }, new EventAuthority()).Status);
        var automatic = r with { Saves = [r.Saves[0] with
            { Save = Save("rider-a", "strength", null, null, false, ["condition.paralyzed"]) }, r.Saves[1]] };
        result = NativeMountedEventSettlement.Plan(catalog, s, a, Event(c), automatic, new EventAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal("rider-a", Assert.Single(result.Mounted!.Removed!).RiderId);
    }
}
