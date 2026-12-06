using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMovementSpatialExecutionTests
{
    private sealed class Authority(bool receive = true, bool allowSpatial = true) : INativeMovementSpatialAuthority, INativeMovementSpeedAuthority
    {
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => true;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand c) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool AuthorizesSpeed(NativeCatalogSnapshot c, NativeCombatActivityState a, long revision,
            NativeMovementSpeedRequest r) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatMovementResponseRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r,
            NativeCombatEventState e, NativeMovementInterruptionRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatEventState e,
            NativeCombatActivityCommand c, NativeCombatEventCommand cp) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, decimal speed) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m,
            NativeCombatEventState e, long revision, NativeCombatTimedMovementRequest r, NativeCombatTimedActivityPlan p) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r, NativeCombatTimedActivityPlan p) => true;
        public bool AuthorizesSpatial(NativeCatalogSnapshot c, NativeCombatActivityState mover,
            NativeCombatEventState e, NativeMountedState mounted, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
            long pos, long effects, NativeMovementSpatialRequest r) => allowSpatial;
        public bool CanReceiveSpatialAtomically(NativeCatalogSnapshot c, NativeCombatActivityState mover,
            NativeCombatEventState e, NativeMountedState mounted, NativeGrappleState g,
            NativeConditionOccurrenceSnapshot conditions, IReadOnlyList<NativeCombatActivityState> activities,
            long pos, long effects, NativeMovementSpatialRequest r, NativeMovementSpatialPlan candidate) => receive;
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

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ActualMixedTerrainAndCarriedPathsCommitOnceWithIndependentHoldConsequences(string policy)
    {
        var c = Catalog();
        var auth = new Authority();
        var mover = NativeCombatActivityResolution.Initialize("encounter", "mount", policy).State!;
        mover = NativeCombatActivityResolution.Plan(mover, new("start", mover.Revision, "encounter",
            "mount", "turn", "initiative", NativeCombatActivityKind.StartTurn), auth).State!;
        var activities = new[] { mover }.Concat(new[] { "rider", "nested", "outside" }.Select(id =>
            NativeCombatActivityResolution.Initialize("encounter", id, policy).State!)).ToArray();
        var mounted = new NativeMountedState("encounter", 4, [
            new("carrying", "rider", "mount", NativeMountType.Controlled),
            new("nested-carrying", "nested", "rider", NativeMountType.Independent)]);
        var g = new NativeGrappleState("encounter", 2, [
            new("retained", "mount", "rider", "hand"),
            new("break", "rider", "outside", "hand", true, Pin: new("pin", "grapple", 1)),
            new("other", "outside", "nested", "hand")]);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", c.RulesetId, c.Fingerprint, 3, [
            new("rider", "condition.grappled", "retained"),
            new("outside", "condition.grappled", "break"), new("outside", "condition.pinned", "break"),
            new("nested", "condition.grappled", "other")]);
        var events = new NativeCombatEventState("encounter", 1, [
            new(new("move", "mount", "movement", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var timed = new NativeCombatTimedMovementRequest(new(c.RulesetId, c.Fingerprint, "effects", 5, []),
            new("move", mover.Revision, "encounter", "mount", "turn", "movement",
                NativeCombatActivityKind.Move, MovementCost: 22, MovementLimit: 30),
            new("commit", 1, "encounter", NativeCombatEventOperation.Provisional, "move", EvidenceId: "path"),
            30, new(NativeCombatMovementCause.OwnMovementOrAction, "path", []));
        var segments = new NativeMovementSegment[] {
            new("open-path", 2, 2, true, []),
            new("constricted-path", 5, 5, true, ["rubble", "mud"], new("size.large", true),
                [new("outside", "size.medium", NativeSpatialOccupant.Willing, true)]) };
        var carried = new NativeCarriedMovementPath[] {
            new("carrying", "rider", "mount", "rider-path", true),
            new("nested-carrying", "nested", "rider", "nested-path", true) };
        var reach = new NativeDisplacementHoldReach[] {
            new("retained", 5, 5, 5, 5, "reach-a"),
            new("break", 5, 5, 10, 5, "reach-b", "break-receipt"),
            new("other", 5, 5, 5, 5, "reach-c") };
        var request = new NativeMovementSpatialRequest("positions", 8, 4, 2, 3, "size.huge", timed,
            segments, true, [], carried, reach, "condition-removal");
        NativeMovementSpatialPlan Plan(NativeMovementSpatialRequest r, Authority? authority = null,
            NativeCombatEventState? current = null) => NativeMovementSpatialExecution.Plan(c, mover,
                current ?? events, mounted, g, conditions, activities, 8, 5, r, authority ?? auth);
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(7m, result.DistanceFeet);
        Assert.Equal(22m, result.MovementCost);
        Assert.Equal(22m, result.Movement!.Activity!.MovementSpent);
        Assert.Equal(mover.Budget, result.Movement.Activity.Budget);
        Assert.Equal(new[] { "retained", "other" }, result.Grapples!.Holds.Select(h => h.Id));
        Assert.DoesNotContain(result.Conditions!.Snapshot!.Roots, x => x.SourceOccurrenceId == "break");
        Assert.Contains("break-receipt", result.Envelope!.NewReceiptIds);
        Assert.Contains("condition-removal", result.Envelope.NewReceiptIds);
        Assert.Equal(2, result.CarriedPaths!.Count);
        Assert.All(activities.Skip(1), a => Assert.Contains(new NativeCombatExecutionRevision("activity",
            a.ActorId, a.Revision, a.Revision), result.Envelope.Revisions));
        Assert.Contains(new NativeCombatExecutionRevision("mounted", "encounter", 4, 4), result.Envelope.Revisions);
        Assert.Equal("invalid-input", Plan(request with { TimedMovement = timed with {
            Movement = timed.Movement with { MovementCost = 27 } } }).Status);
        Assert.Equal("evidence-required", Plan(request with { CarriedPaths = [carried[0]] }).Status);
        Assert.Equal("adjudication-required", Plan(request with { HoldReach = [reach[0], reach[1]] }).Status);
        Assert.Equal("ineligible", Plan(request with { Segments = [
            segments[0], segments[1] with { Squeeze = new("size.medium", true) }] }).Status);
        Assert.Equal("ineligible", Plan(request with { EndOccupants = [
            new("outside", "size.huge", true)] }).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedPositionRevision = 7 }).Status);
        Assert.Equal("reevaluation-required", Plan(request, current: events with { Stack = [
            events.Stack[0] with { NeedsReevaluation = true }] }).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(allowSpatial: false)).Status);
        var denied = Plan(request, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Movement);
        Assert.Null(denied.Grapples);
        Assert.Null(denied.Conditions);
        Assert.Null(denied.Envelope);
        Assert.Equal(0m, mover.MovementSpent);
        Assert.Equal(3, g.Holds.Count);

        // Compose the same actual mixed-terrain commitment using the
        // structured Speed receiver. The cap modifies the ceiling, not cost.
        var structured = new NativeMovementSpeedRequest("encounter", "mount", "path", "movement.walk",
            mover.Revision, timed.Scope, 30, [
                new("feature.speed-bonus", "bonus", NativeMovementSpeedOperation.Add, 10),
                new("feature.speed-cap", "cap", NativeMovementSpeedOperation.Cap, 25)
            ], []);
        var adjusted = timed with { StructuredSpeed = structured, Movement = timed.Movement with { MovementLimit = 25 } };
        var composed = Plan(request with { TimedMovement = adjusted });
        Assert.Equal("ready-for-owner-commit", composed.Status);
        Assert.Equal(25m, composed.Movement!.Effects!.Speed);
        Assert.Equal(22m, composed.Movement.Activity!.MovementSpent);
        Assert.Equal("invalid-input", Plan(request with { TimedMovement = adjusted with {
            Movement = adjusted.Movement with { MovementLimit = 30 } } }).Status);
        Assert.Equal("stale-revision", Plan(request with { TimedMovement = adjusted with {
            StructuredSpeed = structured with { ExpectedActivityRevision = mover.Revision - 1 } } }).Status);
        Assert.Equal("invalid-input", Plan(request with { TimedMovement = adjusted with {
            StructuredSpeed = structured with { EventId = "different-path" } } }).Status);
        var lateRefusal = Plan(request with { TimedMovement = adjusted }, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", lateRefusal.Status);
        Assert.Null(lateRefusal.Envelope);
        Assert.Null(lateRefusal.Movement);
        Assert.Equal(0m, mover.MovementSpent);
    }
}
