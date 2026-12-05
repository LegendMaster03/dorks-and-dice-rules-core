using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatTurnBoundaryResolutionTests
{
    private sealed class Authority(bool allowBoundary = true, bool allowEffects = true,
        bool allowActivity = true, bool allowMagic = true, bool receive = true) : INativeCombatBoundaryExecutionAuthority
    {
        public bool Authorizes(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d, NativeTurnBoundaryCommand c) => allowBoundary;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allowActivity;
        public bool Authorizes(NativeReadyState r, NativeCombatActivityState a, NativeReadyCommand c) => true;
        public bool Authorizes(NativeDelayState d, NativeCombatActivityState a, NativeDelayCommand c) => true;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allowEffects;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => allowMagic;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r) => allowBoundary;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            long schedule, long effects, NativeCombatBoundaryExecutionRequest r, NativeCombatBoundaryExecutionPlan p) => receive;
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
    private static NativeCombatActivityState Advance(NativeCombatActivityState a, string id,
        NativeCombatActivityKind kind, NativeCombatPayment payment = NativeCombatPayment.None, string? turn = null)
    {
        var result = NativeCombatActivityResolution.Plan(a,
            new(id, a.Revision, a.EncounterId, a.ActorId, turn ?? a.TurnId, "source", kind, payment), new Authority());
        Assert.Equal("resolved", result.Status);
        return Assert.IsType<NativeCombatActivityState>(result.State);
    }
    private static NativeTurnBoundaryCommand Command(NativeCombatActivityState a, NativeReadyState r,
        NativeDelayState d, NativeEffectBoundary b, string id, NativeDelayOperation? op = null,
        IReadOnlyList<NativeTurnBoundaryEffect>? effects = null) =>
        new(id, a.EncounterId, "initiative", b, 60, a.Revision, r.Revision, d.Revision, effects ?? [], op);
    private static NativeTurnBoundaryEffect Effect(string id, NativeEffectBoundary b) =>
        new(new(id, "encounter", "source", "source-" + id, "target", "activation-" + id, 1,
            [new("deadline", NativeEffectCriterionKind.TurnBoundary, Boundary: b)]),
            [new("deadline", NativeEffectCriterionState.Satisfied, "boundary-evidence", b)]);
    private static NativeTurnBoundaryPlan Apply(NativeCombatActivityState a, NativeReadyState r,
        NativeDelayState d, NativeTurnBoundaryCommand c)
    {
        var result = NativeCombatTurnBoundaryResolution.Plan(a, r, d, c, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.NotNull(result.Activity);
        Assert.NotNull(result.Ready);
        Assert.NotNull(result.Delay);
        return result;
    }
    private static void Reject(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d,
        NativeTurnBoundaryCommand c, string status, Authority? authority = null)
    {
        var result = NativeCombatTurnBoundaryResolution.Plan(a, r, d, c, authority ?? new());
        Assert.Equal(status, result.Status);
        Assert.Null(result.Activity);
        Assert.Null(result.Ready);
        Assert.Null(result.Delay);
        Assert.Null(result.Effects);
        Assert.Null(result.MagicHandoff);
        Assert.Null(result.EffectReceiptId);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, true)]
    public void OriginalDelayDeadlineExpiresReadyAndEffectsWithoutRefreshing(string policy, bool block)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = Advance(a, "previous-start", NativeCombatActivityKind.StartTurn, turn: "previous");
        var r = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var d = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var start = new NativeEffectBoundary("actor", "original", NativeEffectBoundaryPhase.Start);
        var p = new NativeReadyPreparation("prepare", "ready", "spell", NativeReadyActivityKind.Spell,
            "trigger", start, 10, new("cast", "held-spell", "concentration"));
        var prepared = NativeReadyResolution.Plan(r, a, new(p.Id, r.Revision, a.Revision,
            NativeReadyOperation.Prepare, p), new Authority());
        Assert.Equal("resolved", prepared.Status);
        r = prepared.State!;
        a = Advance(prepared.ActivityState!, "previous-end", NativeCombatActivityKind.EndTurn);
        a = Advance(a, "spent", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var declaration = new NativeDelayDeclaration(block ? NativeDelayInitiativeMode.Block : NativeDelayInitiativeMode.Standard,
            new("p1", "original", 2, 1, block ? "group" : null), new("p2", "destination", 2, 3, block ? "group" : null));
        var declared = NativeDelayResolution.Plan(d, a, new("delay", d.Revision, a.Revision,
            NativeDelayOperation.Declare, declaration), new Authority());
        Assert.Equal("resolved", declared.Status);
        d = declared.State!;
        var due = Effect("due", start);
        var other = start with { OccurrenceId = "future" };
        var retained = Effect("retained", other) with
            { Facts = [new("deadline", NativeEffectCriterionState.Unsatisfied, "not-due", other)] };
        var c = Command(a, r, d, start, "original-start", NativeDelayOperation.OriginalStart, [due, retained]);
        Reject(a, r, d, c with { DelayOperation = null }, "invalid-timing");
        Reject(a, r, d, c with { Effects = [due with { Facts = [] }] }, "evidence-required");
        var result = Apply(a, r, d, c);
        // Compose the actual pending magical occurrence and due effects
        // with the original (not destination) logical boundary.
        var catalog = Catalog();
        var pending = new NativeMagicEffectOccurrence("held-spell", "spell.effect", "spell", "source-occurrence",
            "cast", "actor", [], 1, 1, NativeMagicEffectPhase.Pending, 0, null,
            [new("concentration", NativeMagicMaintenanceKind.Concentration, "actor", "maintain")],
            null, null, [], new("trigger", "actor", "payload"), "actor");
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 2, 1,
            [pending], [], []);
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var current = new NativeCombatBoundaryExecutionState(a, r, d, events, magic);
        var request = new NativeCombatBoundaryExecutionRequest(catalog.RulesetId, catalog.Fingerprint, declaration.Mode,
            "schedule", 3, events.Revision, "effects", 4, magic.Revision, c,
            new("held-expiry", magic.Revision, NativeMagicLifecycleEventKind.Expire, magic.Tick, "actor",
                "ready-deadline", TargetId: pending.Id, EvidenceId: c.EventId));
        NativeCombatBoundaryExecutionPlan Plan(NativeCombatBoundaryExecutionRequest req, Authority? verifier = null,
            NativeCombatBoundaryExecutionState? state = null) =>
            NativeCombatBoundaryExecution.Plan(catalog, state ?? current, 3, 4, req, verifier ?? new());
        var composed = Plan(request);
        Assert.Equal("ready-for-owner-commit", composed.Status);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Assert.Single(composed.Magic!.Occurrences).Phase);
        Assert.Equal("held-expiry", Assert.Single(composed.Magic.Receipts).EventId);
        Assert.Equal(result.Activity, composed.Boundary!.Activity);
        Assert.Null(composed.Boundary.Ready!.Preparation);
        Assert.Equal(new NativeCombatExecutionRevision("timed-effects", "effects", 4, 5),
            composed.Envelope!.Revisions.Single(x => x.Domain == "timed-effects"));
        Assert.Equal(new NativeCombatExecutionRevision("schedule", "schedule", 3, 3),
            composed.Envelope.Revisions.Single(x => x.Domain == "schedule"));
        Assert.Contains("original-start:effects", composed.Envelope.NewReceiptIds);
        Assert.Contains("original-start:ready", composed.Envelope.NewReceiptIds);
        Assert.Contains("held-expiry", composed.Envelope.NewReceiptIds);
        Assert.Equal("receiver-required", Plan(request with { EndHeldPayload = null }).Status);
        Assert.Equal("invalid-input", Plan(request with { EndHeldPayload = request.EndHeldPayload! with {
            TargetId = "other" } }).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(allowMagic: false)).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedScheduleRevision = 2 }).Status);
        var rejected = Plan(request, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", rejected.Status);
        Assert.Null(rejected.Envelope);
        Assert.Null(rejected.Boundary);
        Assert.Null(rejected.Magic);
        Assert.Equal(NativeMagicEffectPhase.Pending, pending.Phase);
        Assert.NotNull(r.Preparation);
        Assert.Equal(a, result.Activity);
        Assert.False(result.Activity!.Budget.ReactionAvailable);
        Assert.Null(result.Ready!.Preparation);
        Assert.Equal(NativeReadyMagicHandoffKind.EndHeldPayload, result.MagicHandoff!.Kind);
        Assert.Equal("held-spell", result.MagicHandoff.PendingOccurrenceId);
        Assert.Equal("terminate", result.Effects![0].Timing.Status);
        Assert.Equal("retain", result.Effects[1].Timing.Status);
        Assert.Equal(result.EffectReceiptId, result.Delay!.Occurrence!.OriginalStartReceipt);
        r = result.Ready!; d = result.Delay!;
        Reject(a, r, d, c, "stale-revision");
        Reject(a, r, d, Command(a, r, d, start, "repeat", NativeDelayOperation.OriginalStart), "invalid-timing");
        // Continue from the accepted composed candidate, not the isolated
        // boundary planner. This fixture simulates owner receiving; it does
        // not establish a production scheduler or persistent transaction.
        var accepted = new NativeCombatBoundaryExecutionState(composed.Boundary.Activity!,
            composed.Boundary.Ready!, composed.Boundary.Delay!, current.Events, composed.Magic!);
        long scheduleRevision = 4;
        const long effectRevision = 5;
        var claimedReceipts = new HashSet<string>(composed.Envelope!.NewReceiptIds, StringComparer.Ordinal);

        NativeCombatBoundaryExecutionRequest NextRequest(NativeEffectBoundary boundary, string id,
            NativeDelayOperation operation) => request with
        {
            ExpectedScheduleRevision = scheduleRevision,
            ExpectedEffectRevision = effectRevision,
            ExpectedMagicRevision = accepted.Magic.Revision,
            Boundary = Command(accepted.Activity, accepted.Ready, accepted.Delay, boundary, id, operation),
            EndHeldPayload = null
        };

        NativeCombatBoundaryExecutionPlan Receive(NativeCombatBoundaryExecutionRequest next, Authority? verifier = null) =>
            NativeCombatBoundaryExecution.Plan(catalog, accepted, scheduleRevision, effectRevision, next, verifier ?? new());

        void RejectComposed(NativeCombatBoundaryExecutionRequest next, string status, Authority? verifier = null)
        {
            var denied = Receive(next, verifier);
            Assert.Equal(status, denied.Status);
            Assert.Null(denied.Envelope);
            Assert.Null(denied.Boundary);
            Assert.Null(denied.Magic);
        }

        NativeTurnBoundaryPlan ReceiveNext(NativeCombatBoundaryExecutionRequest next)
        {
            RejectComposed(next, "owner-transaction-unavailable", new Authority(receive: false));
            var candidate = Receive(next);
            Assert.Equal("ready-for-owner-commit", candidate.Status);
            var envelope = Assert.IsType<NativeCombatExecutionEnvelope>(candidate.Envelope);
            var boundaryPlan = Assert.IsType<NativeTurnBoundaryPlan>(candidate.Boundary);
            Assert.Equal(new NativeCombatExecutionRevision("schedule", "schedule", scheduleRevision, scheduleRevision),
                envelope.Revisions.Single(x => x.Domain == "schedule"));
            Assert.Equal(new NativeCombatExecutionRevision("timed-effects", "effects", effectRevision, effectRevision),
                envelope.Revisions.Single(x => x.Domain == "timed-effects"));
            Assert.Contains(next.Boundary.EventId, envelope.NewReceiptIds);
            Assert.Contains(boundaryPlan.EffectReceiptId!, envelope.NewReceiptIds);
            Assert.All(envelope.NewReceiptIds, id => Assert.True(claimedReceipts.Add(id)));
            Assert.Null(boundaryPlan.MagicHandoff);
            Assert.Equal(accepted.Magic, candidate.Magic);
            accepted = new(boundaryPlan.Activity!, boundaryPlan.Ready!, boundaryPlan.Delay!,
                accepted.Events, candidate.Magic!);
            scheduleRevision++;
            RejectComposed(next, "stale-revision");
            return boundaryPlan;
        }

        var dest = start with { OccurrenceId = "destination" };
        RejectComposed(request, "stale-revision");
        RejectComposed(NextRequest(dest, "premature-destination", NativeDelayOperation.DestinationStart),
            "effects-pending");
        var originalEnd = NextRequest(start with { Phase = NativeEffectBoundaryPhase.End },
            "original-end", NativeDelayOperation.OriginalEnd);
        RejectComposed(originalEnd with { InitiativeMode = block ? NativeDelayInitiativeMode.Standard :
            NativeDelayInitiativeMode.Block }, "invalid-input");
        result = ReceiveNext(originalEnd);
        Assert.Equal(a, result.Activity);
        Assert.False(result.Activity!.Budget.ReactionAvailable);
        Assert.Equal(result.EffectReceiptId, result.Delay!.Occurrence!.OriginalEndReceipt);

        result = ReceiveNext(NextRequest(dest, "destination-start", NativeDelayOperation.DestinationStart));
        a = result.Activity!;
        Assert.True(a.PrimaryActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, a.Budget.ReactionAvailable);
        result = ReceiveNext(NextRequest(dest with { Phase = NativeEffectBoundaryPhase.End },
            "destination-end", NativeDelayOperation.DestinationEnd));
        Assert.True(result.Activity!.Budget.ReactionAvailable);
        Assert.True(result.Delay!.Occurrence!.DestinationEnded);
        Assert.Null(accepted.Ready.Preparation);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Assert.Single(accepted.Magic.Occurrences).Phase);
        Assert.Equal("held-expiry", Assert.Single(accepted.Magic.Receipts).EventId);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void OrdinaryBoundaryExpiresPostureAndRejectsIncompleteCandidates(string policy)
    {
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = Advance(a, "start", NativeCombatActivityKind.StartTurn, turn: "one");
        var r = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var d = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var b = new NativeEffectBoundary("actor", "two", NativeEffectBoundaryPhase.Start);
        var posture = NativeCombatActivityResolution.Plan(a, new("posture", a.Revision, a.EncounterId,
            a.ActorId, a.TurnId, "defense", NativeCombatActivityKind.TotalDefense,
            NativeCombatPayment.PrimaryAction, DefenseDeadline: b), new Authority());
        Assert.Equal("resolved", posture.Status);
        a = Advance(posture.State!, "end", NativeCombatActivityKind.EndTurn);
        a = Advance(a, "spent", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var effect = Effect("effect", b);
        var c = Command(a, r, d, b, "next", effects: [effect]);
        Reject(a, r, d, c, "unauthorized", new(allowBoundary: false));
        Reject(a, r, d, c, "unauthorized", new(allowEffects: false));
        Reject(a, r, d, c, "unauthorized", new(allowActivity: false));
        Reject(a, r, d, c with { Effects = [effect, effect] }, "invalid-input");
        Reject(a, r, d, c with { ExpectedReadyRevision = 1 }, "stale-revision");
        Assert.NotNull(a.DefensePosture);
        Assert.False(a.Budget.ReactionAvailable);
        var result = Apply(a, r, d, c);
        Assert.Null(result.Activity!.DefensePosture);
        Assert.Equal(a.Revision + 2, result.Activity.Revision);
        Assert.True(result.Activity.PrimaryActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, result.Activity.Budget.ReactionAvailable);
        Assert.Equal("effect", Assert.Single(result.Effects!).Occurrence.Id);
    }
}
