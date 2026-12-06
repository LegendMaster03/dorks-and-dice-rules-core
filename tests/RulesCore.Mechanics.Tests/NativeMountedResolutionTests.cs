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
    private static NativeCombatActivityState Activity(string actor, string policy = NativeActionBudgetExperiment.Independent)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", actor, policy).State!;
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

    private sealed class EventAuthority(bool allowEvent = true) : INativeMountedExecutionAuthority, INativeMountedSupportLossAuthority
    {
        public bool AuthorizesSupportLoss(NativeCatalogSnapshot c, NativeMountedState m, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a, long position,
            NativeMountedSupportLossRequest r) => allowEvent;
        public bool CanReceiveSupportLossAtomically(NativeCatalogSnapshot c, NativeMountedState m, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot s, IReadOnlyList<NativeCombatActivityState> a, long position,
            NativeMountedSupportLossRequest r, NativeMountedSupportLossPlan p) => Receive;
        public bool Authorizes(NativeMountedState s, NativeCombatActivityState a, NativeMountedCommand c) => true;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allowEvent;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeBraceState s, NativeCombatActivityState a, NativeBraceCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence s, NativeEffectTimingObservation o) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeMountedState s, NativeCombatActivityState a,
            NativeCombatEventState e, NativeMountedEventRequest r) => true;
        public bool Receive { get; set; } = true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext m, NativeCombatActivityState a,
            NativeCombatActivityState b, long revision, NativeCombatEventState e) => true;
        public bool Authorizes(NativeGrappleState g, NativeCombatActivityState a, NativeGrappleCommand r) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool AuthorizesExecution(NativeCatalogSnapshot c, NativeMountedState m, NativeCombatActivityState a,
            NativeCombatEventState e, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            IReadOnlyList<NativeCombatActivityState> activities, long revision, NativeMountedExecutionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeMountedState m, NativeCombatActivityState a,
            NativeCombatEventState e, NativeGrappleState g, NativeConditionOccurrenceSnapshot s,
            IReadOnlyList<NativeCombatActivityState> activities, long revision, NativeMountedExecutionRequest r,
            NativeMountedExecutionPlan p) => Receive;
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

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ShakeOffResolvesActualRiderDiceAndLiveBraceWithoutInventingTotals(string policy)
    {
        var catalog = Catalog();
        var s = new NativeMountedState("encounter", 0,
            [new("one", "rider-a", "mount", NativeMountType.Unwilling),
             new("two", "rider-b", "mount", NativeMountType.Unwilling),
             new("three", "rider-c", "mount", NativeMountType.Independent)]);
        var a = Activity("mount", policy);
        var c = new NativeMountedCommand("shake", 0, a.Revision, "mount", "shake-source",
            NativeMountedOperation.ShakeOff, MountProficiencyModifier: 4, MountStrengthModifier: 3);
        var first = Activity("rider-a", policy);
        var second = Activity("rider-b", policy);
        var b1 = NativeBraceResolution.Initialize("encounter", "rider-a");
        var unbraced = NativeBraceResolution.Initialize("encounter", "rider-b");
        var activated = NativeBraceResolution.Plan(unbraced, second,
            new("brace", unbraced.Revision, second.Revision, "brace-source", NativeBraceOperation.Activate,
                new("mount", NativeBraceSupportKind.Creature, 30, 30, 0,
                    new("rider-b", "next-turn", NativeEffectBoundaryPhase.Start), "size.medium", "size.huge")),
            new EventAuthority());
        Assert.Equal("resolved", activated.Status);
        var b2 = activated.State!;
        second = activated.ActivityState!;
        Assert.Equal(15m, second.MovementSpent);
        var observation = new NativeBraceCommand("observe", b2.Revision, second.Revision, "brace-source",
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
        foreach (var reserved in new[] { "shake", "complete", "opening", "settled", "one", "two", "three", "brace" })
        {
            var alias = NativeMountedEventSettlement.Plan(catalog, s, a, Event(c),
                r with { Saves = [r.Saves[0] with { Save = r.Saves[0].Save with { EventId = reserved } }, r.Saves[1]] },
                new EventAuthority());
            Assert.Equal("invalid-input", alias.Status);
            Assert.Null(alias.Mounted);
            Assert.Null(alias.Braces);
            Assert.Null(alias.Conditions);
            Assert.Null(alias.Events);
            var observationAlias = NativeMountedEventSettlement.Plan(catalog, s, a, Event(c),
                r with { Saves = [r.Saves[0], r.Saves[1] with
                    { BraceObservation = observation with { EventId = reserved } }] }, new EventAuthority());
            Assert.Equal("invalid-input", observationAlias.Status);
            Assert.Null(observationAlias.Braces);
            Assert.Null(observationAlias.Events);
        }
        var automatic = r with { Saves = [r.Saves[0] with
            { Save = Save("rider-a", "strength", null, null, false, ["condition.paralyzed"]) }, r.Saves[1]] };
        result = NativeMountedEventSettlement.Plan(catalog, s, a, Event(c), automatic, new EventAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal("rider-a", Assert.Single(result.Mounted!.Removed!).RiderId);

        var authority = new EventAuthority();
        var third = Activity("rider-c", policy);
        var g = NativeGrappleResolution.Initialize("encounter");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        NativeCombatTargetContext Map(string rider) => new(catalog.RulesetId, catalog.Fingerprint, "encounter", "mapping", 4,
            new("mount", "combatant-model.complex", "size.huge"),
            new(rider, "combatant-model.standard", "size.medium"),
            new(rider, rider, NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, rider, 0));
        var path = new NativeMountedPositionEvidence("position-owner", 5,
            [new("rider-a", "one", "path", true, NativeCombatMovementCause.ForcedDisplacement, "fall-evaluated")], []);
        var request = new NativeMountedExecutionRequest(r, [Map("rider-a"), Map("rider-b")], 0, 0, path, "prone-receipt");
        NativeMountedExecutionPlan Execute(NativeMountedExecutionRequest input) =>
            NativeMountedExecution.Plan(catalog, s, a, Event(c), g, conditions, [a, first, second, third], 4, input, authority);
        var settled = Execute(request);
        Assert.Equal("ready-for-owner-commit", settled.Status);
        Assert.Equal(new NativeConditionOccurrence("rider-a", "condition.prone", "shake"),
            Assert.Single(settled.Conditions!.Snapshot!.Roots));
        Assert.Equal("brace", Assert.Single(settled.Mounted!.Braces!).Occurrence!.Id);
        Assert.Contains("three", settled.Mounted.Mounted!.State!.Relationships.Select(x => x.Id));
        Assert.Contains(settled.Envelope!.Revisions, x => x == new NativeCombatExecutionRevision("position", "position-owner", 5, 6));
        Assert.Contains(settled.Envelope.Revisions, x => x.Domain == "activity" && x.OwnerId == "rider-a" &&
            x.ExpectedRevision == x.CandidateRevision);
        Assert.Equal("receiver-required", Execute(request with { Position = null }).Status);
        var failedBraceSave = r with { Saves = [r.Saves[0], r.Saves[1] with
            { Save = Save("rider-b", "dexterity", 9, 10, true) }] };
        var bothFall = path with { Paths = [path.Paths[0],
            new("rider-b", "two", "path-b", true, NativeCombatMovementCause.ForcedDisplacement, "fall-b")] };
        var unresolvedDeparture = Execute(request with { Event = failedBraceSave, Position = bothFall });
        Assert.Equal("receiver-required", unresolvedDeparture.Status);
        Assert.Null(unresolvedDeparture.Envelope);
        Assert.Null(unresolvedDeparture.Mounted);
        Assert.Null(unresolvedDeparture.Conditions);
        Assert.Null(unresolvedDeparture.Position);
        var departure = new NativeMountedBraceDeparture("rider-b", "two", "mount", "path-b",
            new("depart-brace", b2.Revision + 1, second.Revision, "brace-source", NativeBraceOperation.Observe,
                Observation: new("encounter", "depart-brace", 1,
                    [new("brace-next-start", NativeEffectCriterionState.Unsatisfied, "boundary", b2.Occurrence!.Deadline),
                     new("brace-left-support", NativeEffectCriterionState.Satisfied, "path-b"),
                     new("brace-incapacitated", NativeEffectCriterionState.Unsatisfied, "condition")])));
        var withDeparture = request with { Event = failedBraceSave, Position = bothFall, BraceDepartures = [departure] };
        var departed = Execute(withDeparture);
        Assert.Equal("ready-for-owner-commit", departed.Status);
        Assert.Null(Assert.Single(departed.Mounted!.Braces!).Occurrence);
        Assert.Equal(2, departed.Conditions!.Snapshot!.Roots.Count);
        Assert.Contains("depart-brace", departed.Envelope!.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("brace", "rider-b", b2.Revision, b2.Revision + 2),
            departed.Envelope.Revisions);
        Assert.Equal("stale-revision", Execute(withDeparture with { BraceDepartures = [
            departure with { Observation = departure.Observation with { ExpectedRevision = b2.Revision } }] }).Status);
        Assert.Equal("invalid-input", Execute(withDeparture with { BraceDepartures = [
            departure with { SupportId = "other" }] }).Status);
        Assert.Equal("invalid-input", Execute(withDeparture with { BraceDepartures = [
            departure with { PathEvidenceId = "other" }] }).Status);
        Assert.Equal("receiver-required", Execute(request with { BraceDepartures = [departure] }).Status);
        authority.Receive = false;
        var deniedDeparture = Execute(withDeparture);
        Assert.Equal("owner-transaction-unavailable", deniedDeparture.Status);
        Assert.Null(deniedDeparture.Mounted);
        Assert.Null(deniedDeparture.Envelope);
        authority.Receive = true;
        Assert.Equal(15m, second.MovementSpent);
        Assert.NotNull(b2.Occurrence);
        Assert.True(a.Budget.BonusActionAvailable);
        Assert.Equal("invalid-input", Execute(request with { Mappings = [Map("rider-a")] }).Status);
        Assert.Equal("invalid-input", Execute(request with { ConditionEventId = null }).Status);
        Assert.Equal("duplicate-event", Execute(request with { Position = path with {
            Paths = [path.Paths[0] with { FallingReceiptId = "save-rider-a" }] } }).Status);
        authority.Receive = false;
        var denied = Execute(request);
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Mounted);
        Assert.Null(denied.Position);
        Assert.Null(denied.Conditions);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void MountTraverseDismountReceiveActualPathAndSpendOnlyRiderMovement(string policy)
    {
        var catalog = Catalog();
        var a = Activity("rider", policy);
        var b = Activity("mount", policy);
        var held = NativeCombatActivityResolution.Initialize("encounter", "held", policy).State!;
        var g = new NativeGrappleState("encounter", 0, [new("hold", "rider", "held", "hand")]);
        var s = NativeMountedResolution.Initialize("encounter");
        var root = new NativeConditionOccurrence("held", "condition.grappled", "hold");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, [root]);
        long positionRevision = 7;
        var claims = new HashSet<string>(StringComparer.Ordinal);
        var authority = new EventAuthority();
        var mapping = new NativeCombatTargetContext(catalog.RulesetId, catalog.Fingerprint, "encounter", "mapping", 4,
            new("rider", "combatant-model.standard", "size.medium"), new("mount", "combatant-model.complex", "size.huge"),
            new("mount", "mount", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth, "mount", 0));
        var events = new NativeCombatEventState("encounter", 0, []);
        NativeMountedExecutionPlan Execute(NativeMountedCommand command, bool breakHold = false)
        {
            var prefix = command.EventId;
            var opened = NativeCombatEventResolution.Plan(events,
                new(prefix + "-open", events.Revision, "encounter", NativeCombatEventOperation.Open, prefix,
                    Opening: new(prefix, command.ActorId, command.SourceId, NativeCombatEventKind.Activity, prefix + "-opening")),
                authority);
            Assert.Equal("resolved", opened.Status);
            events = opened.State!;
            var checkpoint = new NativeCombatEventCommand(prefix + "-complete", events.Revision, "encounter",
                NativeCombatEventOperation.Resolve, prefix, EvidenceId: prefix + "-settled",
                Outcome: NativeCombatEventOutcome.Completed);
            // Exact path evidence: the held creature remains stationary;
            // the rider's own traversal exits the originating hold's reach.
            var reach = g.Holds.Count == 0 ? Array.Empty<NativeDisplacementHoldReach>() :
                new[] { new NativeDisplacementHoldReach("hold", 5, 5, breakHold ? 10 : 5, 5,
                    prefix + "-reach", breakHold ? prefix + "-break" : null) };
            var position = new NativeMountedPositionEvidence("position-owner", positionRevision,
                [new("rider", "relation", prefix + "-path", true, NativeCombatMovementCause.OwnMovementOrAction)],
                reach, breakHold ? prefix + "-reach-condition" : null);
            var r = new NativeMountedExecutionRequest(new(command, checkpoint, []), [mapping],
                conditions.Revision, g.Revision, position);
            NativeMountedExecutionPlan Plan(NativeMountedExecutionRequest request) =>
                NativeMountedExecution.Plan(catalog, s, a, events, g, conditions, [a, b, held], 4, request, authority);
            if (reach.Length != 0)
                Assert.Equal("adjudication-required", Plan(r with { Position = position with { HoldReach = [] } }).Status);
            authority.Receive = false;
            var denied = Plan(r);
            Assert.Equal("owner-transaction-unavailable", denied.Status);
            Assert.Null(denied.Envelope);
            Assert.Null(denied.Mounted);
            Assert.Null(denied.Grapples);
            Assert.Null(denied.ReachConditions);
            Assert.Null(denied.Position);
            authority.Receive = true;
            var result = Plan(r);
            Assert.Equal("ready-for-owner-commit", result.Status);
            Assert.All(result.Envelope!.NewReceiptIds, id => Assert.True(claims.Add(id)));
            Assert.Contains(result.Envelope.Revisions, x => x == new NativeCombatExecutionRevision(
                "position", "position-owner", positionRevision, positionRevision + 1));
            Assert.Contains(result.Envelope.Revisions, x => x == new NativeCombatExecutionRevision(
                "activity", held.ActorId, held.Revision, held.Revision));
            positionRevision++;
            g = result.Grapples!;
            conditions = result.ReachConditions?.Snapshot ?? result.Conditions?.Snapshot ?? conditions;
            events = result.Mounted!.Events!;
            Assert.Equal("stale-revision", Plan(r).Status);
            var closed = NativeCombatEventResolution.Plan(events,
                new(prefix + "-close", events.Revision, "encounter", NativeCombatEventOperation.Close, prefix,
                    EvidenceId: prefix + "-close-evidence"), authority);
            Assert.Equal("resolved", closed.Status);
            events = closed.State!;
            return result;
        }
        var mount = Execute(Mount(s, a, NativeMountType.Unwilling) with { BodyLocationId = "back" });
        Assert.Equal("ready-for-owner-commit", mount.Status);
        a = mount.Mounted!.Mounted!.ActivityState!;
        s = mount.Mounted.Mounted.State!;
        Assert.Equal(15m, a.MovementSpent);
        Assert.Equal(root, Assert.Single(conditions.Roots));
        Assert.Equal("hold", Assert.Single(g.Holds).Id);
        var traversed = Execute(new("traverse", s.Revision, a.Revision, "rider", "mount-source",
            NativeMountedOperation.Traverse, "relation", Movement: new("size.medium", "size.huge", 30, 45, 5),
            BodyLocationId: "shoulder"), breakHold: true);
        Assert.Equal("ready-for-owner-commit", traversed.Status);
        a = traversed.Mounted!.Mounted!.ActivityState!;
        s = traversed.Mounted.Mounted.State!;
        Assert.Equal(25m, a.MovementSpent);
        Assert.Equal("shoulder", Assert.Single(s.Relationships).BodyLocationId);
        Assert.Empty(g.Holds);
        Assert.Empty(conditions.Roots);
        Assert.Contains("traverse-break", traversed.Envelope!.NewReceiptIds);
        Assert.Contains("traverse-reach-condition", traversed.Envelope.NewReceiptIds);
        // Branch from the actual received traversal. The source owner
        // observes support loss; no generic fall damage or completed landing
        // is fabricated from movement or mount classification.
        var support = new NativeMountedSupportLossRequest("encounter", "support-receive", "support-source",
            "traverse", "traverse-path", "position-owner", positionRevision, s.Revision, g.Revision,
            conditions.Revision, ["rider", "mount"], ["rider"],
            [new("relation", "rider", "mount", "support-path", true, true,
                PendingConsequence: new("authored-landing", "support-occurrence"))], []);
        NativeMountedSupportLossPlan Support(NativeMountedSupportLossRequest r) =>
            NativeMountedSupportLoss.Plan(catalog, s, g, conditions, [a, b, held], positionRevision, r, authority);
        var handoff = Support(support);
        Assert.Equal("receiver-required", handoff.Status);
        var fall = Assert.Single(handoff.PendingConsequences!);
        Assert.Equal("relation", fall.RelationshipId);
        Assert.Equal("traverse", fall.TransitionEventId);
        Assert.Equal(positionRevision, fall.ExpectedPositionRevision);
        Assert.Equal(g.Revision, fall.ExpectedGrappleRevision);
        Assert.Null(handoff.Mounted);
        Assert.Null(handoff.NewReceiptIds);
        Assert.Equal("stale-revision", Support(support with { ExpectedPositionRevision = positionRevision - 1 }).Status);
        Assert.Equal("evidence-required", Support(support with { Observations = [] }).Status);
        Assert.Equal(25m, a.MovementSpent);
        Assert.Empty(g.Holds);
        // The ordinary voluntary Dismount remains a separate valid branch.
        var dismounted = Execute(new("dismount", s.Revision, a.Revision, "rider", "mount-source",
            NativeMountedOperation.Dismount, "relation", Movement: new("size.medium", "size.huge", 30, 45)));
        Assert.Equal("ready-for-owner-commit", dismounted.Status);
        Assert.Empty(dismounted.Mounted!.Mounted!.State!.Relationships);
        Assert.Equal(40m, dismounted.Mounted.Mounted.ActivityState!.MovementSpent);
        Assert.Equal(0m, b.MovementSpent);
        Assert.Equal(0m, held.MovementSpent);
        Assert.Equal(10, positionRevision);
        Assert.Empty(events.Stack);
        Assert.Null(dismounted.Conditions);
    }
}
