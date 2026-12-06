using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatTurnBoundaryResolutionTests
{
    private sealed class Authority(bool allowBoundary = true, bool allowEffects = true,
        bool allowActivity = true, bool allowMagic = true, bool receive = true, bool allowConditions = true) :
        INativeCombatBoundaryExecutionAuthority, INativeCombatEventAuthority, INativeConditionOccurrenceAuthority,
        INativeCombatAttackActionCompletionAuthority
    {
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand command, NativeConditionOccurrencePlan p) => allowConditions;
        public bool Authorizes(NativeCombatActivityState a, NativeReadyState r, NativeDelayState d, NativeTurnBoundaryCommand c) => allowBoundary;
        public bool Authorizes(NativeCombatActivityState a, NativeCombatActivityCommand c) => allowActivity;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => true;
        public bool AuthorizesAttackActionCompletion(NativeCombatActivityState a, NativeCombatEventState e,
            NativeCombatAttackActionCompletionRequest r) => allowBoundary;
        public bool CanReceiveAttackActionCompletionAtomically(NativeCombatActivityState a, NativeCombatEventState e,
            NativeCombatAttackActionCompletionRequest r, NativeCombatAttackActionCompletionPlan p) => receive;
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

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Block)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Block)]
    public void OrdinaryAttackSequenceAndDefensivePosturesReceiveThroughLogicalBoundaries(
        string policy, NativeDelayInitiativeMode mode)
    {
        var catalog = Catalog();
        var authority = new Authority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var r = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var d = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic",
            0, 0, [], [], []);
        long scheduleRevision = 0;
        var claimed = new HashSet<string>(StringComparer.Ordinal);

        // In-memory candidate receiving only; the real owner must perform
        // authenticated receipt claims and atomically recheck the read set.
        NativeCombatBoundaryExecutionRequest BoundaryRequest(string turn, NativeEffectBoundaryPhase phase) =>
            new(catalog.RulesetId, catalog.Fingerprint, mode, "schedule", scheduleRevision,
                events.Revision, "effects", 0, magic.Revision,
                Command(a, r, d, new("actor", turn, phase), turn + ":" + phase));

        NativeCombatBoundaryExecutionPlan BoundaryPlan(NativeCombatBoundaryExecutionRequest request,
            Authority? verifier = null) => NativeCombatBoundaryExecution.Plan(catalog,
                new(a, r, d, events, magic), scheduleRevision, 0, request, verifier ?? authority);

        void Boundary(string turn, NativeEffectBoundaryPhase phase)
        {
            var request = BoundaryRequest(turn, phase);
            var denied = BoundaryPlan(request, new Authority(receive: false));
            Assert.Equal("owner-transaction-unavailable", denied.Status);
            Assert.Null(denied.Envelope);
            Assert.Null(denied.Boundary);
            Assert.Null(denied.Magic);
            var candidate = BoundaryPlan(request);
            Assert.Equal("ready-for-owner-commit", candidate.Status);
            var envelope = Assert.IsType<NativeCombatExecutionEnvelope>(candidate.Envelope);
            Assert.All(envelope.NewReceiptIds, id => Assert.True(claimed.Add(id)));
            Assert.Equal(new NativeCombatExecutionRevision("events", "encounter", events.Revision, events.Revision),
                envelope.Revisions.Single(x => x.Domain == "events"));
            var next = Assert.IsType<NativeTurnBoundaryPlan>(candidate.Boundary);
            a = next.Activity!;
            r = next.Ready!;
            d = next.Delay!;
            magic = candidate.Magic!;
            scheduleRevision++;
            Assert.Equal("stale-revision", BoundaryPlan(request).Status);
        }

        NativeCombatActivityCommand Activity(string id, NativeCombatActivityKind kind,
            NativeCombatPayment payment = NativeCombatPayment.None) =>
            new(id, a.Revision, a.EncounterId, a.ActorId, a.TurnId, "source", kind, payment);

        (NativeCombatEventFrame? Frame, string ReceiptId) Event(string id, NativeCombatEventOperation operation,
            NativeCombatEventOutcome? outcome = null, NativeCombatReevaluation? reevaluation = null)
        {
            var command = new NativeCombatEventCommand("checkpoint-" + events.Revision,
                events.Revision, a.EncounterId, operation, id, EvidenceId: "evidence-" + events.Revision,
                Outcome: outcome, Reevaluation: reevaluation);
            var plan = NativeCombatEventResolution.Plan(events, command, authority);
            Assert.Equal("resolved", plan.Status);
            Assert.True(claimed.Add(command.CommandId));
            events = plan.State!;
            return (plan.ClosedEvent, command.EvidenceId!);
        }

        void Commit(NativeCombatActivityCommand activity, string? parent = null)
        {
            var reaction = activity.Payment == NativeCombatPayment.Reaction;
            var opening = new NativeCombatEventOpening(activity.EventId, activity.ActorId,
                activity.SourceId, reaction ? NativeCombatEventKind.Reaction : NativeCombatEventKind.Activity,
                "opening-" + activity.EventId, Trigger: reaction ? NativeCombatTriggerKind.Discretionary : null,
                ParentId: parent, Timing: parent is null ? null : NativeCombatEventPhase.During,
                TriggerEvidenceId: reaction ? "trigger-" + activity.EventId : null,
                ResourceAuthorizationId: reaction ? "resource-" + activity.EventId : null);
            var command = new NativeCombatEventCommand("checkpoint-" + events.Revision,
                events.Revision, a.EncounterId, NativeCombatEventOperation.Open, activity.EventId, Opening: opening);
            var plan = NativeCombatCommitmentResolution.Plan(a, events, activity, command, authority, authority);
            Assert.Equal("resolved", plan.Status);
            Assert.True(claimed.Add(activity.EventId));
            Assert.True(claimed.Add(command.CommandId));
            a = plan.Activity!;
            events = plan.Events!;
        }

        (NativeCombatEventFrame? Frame, string ReceiptId) Finish(string id, string? parent = null)
        {
            Event(id, NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed);
            var closed = Event(id, NativeCombatEventOperation.Close);
            if (parent is not null)
                Event(parent, NativeCombatEventOperation.Reevaluate, reevaluation: NativeCombatReevaluation.Continue);
            return closed;
        }

        Boundary("one", NativeEffectBoundaryPhase.Start);
        var begin = Activity("attack-action", NativeCombatActivityKind.BeginAttackAction,
            NativeCombatPayment.PrimaryAction) with { AttackCapacityGrants = [new("extra-attack", 3)] };
        Commit(begin);
        Assert.False(a.PrimaryActionAvailable);
        Assert.Equal(3, Assert.Single(a.AttackSequences).Remaining);
        var blocked = BoundaryPlan(BoundaryRequest("one", NativeEffectBoundaryPhase.End));
        Assert.Equal("invalid-timing", blocked.Status);
        Assert.Null(blocked.Envelope);
        Assert.Null(blocked.Boundary);
        Assert.Null(blocked.Magic);
        Event(begin.EventId, NativeCombatEventOperation.Provisional);

        Commit(Activity("partial", NativeCombatActivityKind.PartialDefense) with
        {
            DefenseAttackSequenceId = begin.EventId,
            DefenseDeadline = new("actor", "two", NativeEffectBoundaryPhase.Start)
        }, begin.EventId);
        Finish("partial", begin.EventId);
        Assert.Equal(NativeDefensePostureMode.Partial, a.DefensePosture!.Mode);
        Assert.Equal(3, Assert.Single(a.AttackSequences).Remaining);

        Commit(Activity("first", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId }, begin.EventId);
        var first = Finish("first", begin.EventId);
        Commit(Activity("move", NativeCombatActivityKind.Move) with { MovementCost = 10, MovementLimit = 30 },
            begin.EventId);
        Finish("move", begin.EventId);
        Commit(Activity("replacement", NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId }, begin.EventId);
        var replacement = Finish("replacement", begin.EventId);
        Assert.Equal(1, Assert.Single(a.AttackSequences).Remaining);

        // A source-authorized additional attack is not an ordinary slot.
        Commit(Activity("additional", NativeCombatActivityKind.IndividualAttack), begin.EventId);
        Finish("additional", begin.EventId);
        Assert.Equal(1, Assert.Single(a.AttackSequences).Remaining);
        // Merely closing a generic event cannot erase unresolved capacity at
        // the actual logical boundary. The source verifies all non-slot
        // constituents as dependencies; only the paid slots are counted here.
        var beforeParent = events;
        var hypothetical = NativeCombatEventResolution.Plan(events,
            new("hypothetical-resolve", events.Revision, a.EncounterId, NativeCombatEventOperation.Resolve,
                begin.EventId, EvidenceId: "hypothetical-result", Outcome: NativeCombatEventOutcome.Completed), authority);
        Assert.Equal("resolved", hypothetical.Status);
        var hypotheticalClose = NativeCombatEventResolution.Plan(hypothetical.State!,
            new("hypothetical-close", hypothetical.State!.Revision, a.EncounterId, NativeCombatEventOperation.Close,
                begin.EventId, EvidenceId: "hypothetical-closure"), authority);
        Assert.Equal("resolved", hypotheticalClose.Status);
        events = hypotheticalClose.State!;
        Assert.Equal("incomplete-procedure", BoundaryPlan(BoundaryRequest("one", NativeEffectBoundaryPhase.End)).Status);
        events = beforeParent;
        var dispositions = new NativeCombatConstituentHistory[] {
            new(["first-slot"], NativeCombatConstituentDisposition.Completed, first.Frame!.ResolutionEvidenceId!,
                "first", first.Frame, first.ReceiptId),
            new(["replacement-slot"], NativeCombatConstituentDisposition.Completed, replacement.Frame!.ResolutionEvidenceId!,
                "replacement", replacement.Frame, replacement.ReceiptId),
            new(["unused-slot"], NativeCombatConstituentDisposition.Unused, "unused-slot-disposition")
        };
        // The preceding generic close was only a rejected boundary candidate,
        // not received history. Use separate identities for actual resolution.
        NativeCombatParentCompletionRequest Parent(NativeCombatEventOperation operation) =>
            new("actor", "source", ["first-slot", "replacement-slot", "unused-slot"], dispositions,
                new("parent-checkpoint-" + events.Revision, events.Revision, a.EncounterId, operation,
                    begin.EventId, EvidenceId: "parent-evidence-" + events.Revision,
                    Outcome: operation == NativeCombatEventOperation.Resolve ? NativeCombatEventOutcome.Completed : null));
        foreach (var op in new[] { NativeCombatEventOperation.Resolve, NativeCombatEventOperation.Close })
        {
            var completed = NativeCombatAttackActionCompletion.Plan(a, events, new(a.Revision, Parent(op)), authority);
            Assert.Equal("ready-for-owner-commit", completed.Status);
            Assert.All(completed.ReceiptIds!, id => Assert.True(claimed.Add(id)));
            a = completed.Activity!;
            events = completed.Events!;
        }
        Assert.Equal(1, Assert.Single(a.AttackSequences).Remaining);
        Assert.True(Assert.Single(a.AttackSequences).Resolved);
        Assert.Equal(10m, a.MovementSpent);

        Boundary("one", NativeEffectBoundaryPhase.End);
        Assert.Empty(a.AttackSequences);
        Assert.Equal(0m, a.MovementSpent);
        Assert.Equal(NativeDefensePostureMode.Partial, a.DefensePosture!.Mode);
        Commit(Activity("off-turn-attack", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.Reaction));
        Finish("off-turn-attack");
        Assert.False(a.Budget.ReactionAvailable);
        Boundary("two", NativeEffectBoundaryPhase.Start);
        Assert.Null(a.DefensePosture);
        Assert.True(a.PrimaryActionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, a.Budget.ReactionAvailable);

        Commit(Activity("total", NativeCombatActivityKind.TotalDefense, NativeCombatPayment.PrimaryAction) with
            { DefenseDeadline = new("actor", "three", NativeEffectBoundaryPhase.Start) });
        Finish("total");
        Assert.Equal(NativeDefensePostureMode.Total, a.DefensePosture!.Mode);
        Commit(Activity("defensive-move", NativeCombatActivityKind.Move) with { MovementCost = 5, MovementLimit = 30 });
        Finish("defensive-move");
        Boundary("two", NativeEffectBoundaryPhase.End);
        var offensiveReaction = Activity("prohibited", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.Reaction);
        var refused = NativeCombatActivityResolution.Plan(a, offensiveReaction, authority);
        Assert.Equal("incompatible-activity", refused.Status);
        Assert.Null(refused.State);
        Assert.True(a.Budget.ReactionAvailable);
        Commit(Activity("defensive-reaction", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction));
        Finish("defensive-reaction");
        Assert.False(a.Budget.ReactionAvailable);
        Boundary("three", NativeEffectBoundaryPhase.Start);
        Assert.Null(a.DefensePosture);
        Assert.True(a.PrimaryActionAvailable);
        Assert.Empty(events.Stack);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Block)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Standard)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Block)]
    public void BoundaryExpiresOnlyDuePinWithoutReleasingIndependentHolds(string policy, NativeDelayInitiativeMode mode)
    {
        var catalog = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var ready = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var delay = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 0, 0, [], [], []);
        var g = new NativeGrappleState("encounter", 2, [
            new("due", "holder-a", "held", "hand", true, Pin: new("pin-a", "grapple", 54)),
            new("later", "holder-b", "held", "hand", true, Pin: new("pin-b", "grapple", 55)),
            new("ordinary", "holder-c", "held", "hand")]);
        var roots = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 3,
            [new("held", "condition.grappled", "due"), new("held", "condition.pinned", "due"),
             new("held", "condition.grappled", "later"), new("held", "condition.pinned", "later"),
             new("held", "condition.grappled", "ordinary"), new("held", "condition.prone", "independent")]);
        var current = new NativeCombatBoundaryExecutionState(a, ready, delay, events, magic, new(g, roots));
        var command = Command(a, ready, delay, new("actor", "turn", NativeEffectBoundaryPhase.Start), "boundary");
        var request = new NativeCombatBoundaryExecutionRequest(catalog.RulesetId, catalog.Fingerprint, mode,
            "schedule", 0, events.Revision, "effects", 0, magic.Revision, command, Grapples: new(2, 3));
        NativeCombatBoundaryExecutionPlan Plan(NativeCombatBoundaryExecutionRequest r, Authority? authority = null,
            NativeCombatBoundaryExecutionState? state = null) =>
            NativeCombatBoundaryExecution.Plan(catalog, state ?? current, 0, 0, r, authority ?? new());
        var early = Plan(request with { Boundary = command with { ElapsedWorldSeconds = 59.99m } });
        Assert.Equal("ready-for-owner-commit", early.Status);
        Assert.Empty(early.Pins!.ExpiredHoldIds!);
        Assert.Same(g, early.Pins.Grapples);
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal("due", Assert.Single(result.Pins!.ExpiredHoldIds!));
        var after = result.Pins.Grapples!;
        Assert.Equal(3, after.Holds.Count);
        Assert.False(after.Holds.Single(h => h.Id == "due").Pinned);
        Assert.Null(after.Holds.Single(h => h.Id == "due").Pin);
        Assert.True(after.Holds.Single(h => h.Id == "later").Pinned);
        Assert.Contains(new NativeConditionOccurrence("held", "condition.grappled", "due"), result.Pins.Conditions!.Snapshot!.Roots);
        Assert.DoesNotContain(new NativeConditionOccurrence("held", "condition.pinned", "due"), result.Pins.Conditions.Snapshot.Roots);
        Assert.Contains(new NativeConditionOccurrence("held", "condition.pinned", "later"), result.Pins.Conditions.Snapshot.Roots);
        Assert.Contains(new NativeConditionOccurrence("held", "condition.prone", "independent"), result.Pins.Conditions.Snapshot.Roots);
        Assert.Contains("boundary:pins", result.Envelope!.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("grapples", "encounter", 2, 3), result.Envelope.Revisions);
        Assert.Contains(new NativeCombatExecutionRevision("conditions", "encounter", 3, 4), result.Envelope.Revisions);
        Assert.Equal("stale-revision", Plan(request with { Grapples = new(1, 3) }).Status);
        Assert.Equal("receiver-required", Plan(request with { Grapples = null }).Status);
        Assert.Equal("evidence-required", Plan(request, state: current with { Grapples = new(
            g with { Holds = [g.Holds[0] with { Pin = null }, g.Holds[1], g.Holds[2]] }, roots) }).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(allowConditions: false)).Status);
        var denied = Plan(request, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Envelope);
        Assert.Null(denied.Pins);
        Assert.True(g.Holds[0].Pinned);
    }
}
