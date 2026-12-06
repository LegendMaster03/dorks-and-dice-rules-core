using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeReadyResolutionTests
{
    private sealed class Authority(bool allow = true, bool receive = true, bool allowMagic = true) :
        INativeReadyExecutionAuthority, INativeReadyPreparationExecutionAuthority, INativeReadyMaintenanceLossAuthority,
        INativeReadyOrdinaryCompletionAuthority
    {
        public bool AuthorizesOrdinaryCompletion(NativeCatalogSnapshot c, NativeReadyExecutionState s,
            NativeReadyOrdinaryCompletionRequest r) => allow;
        public bool CanReceiveOrdinaryCompletionAtomically(NativeCatalogSnapshot c, NativeReadyExecutionState s,
            NativeReadyOrdinaryCompletionRequest r, NativeReadyExecutionPlan p) => receive;
        public bool Authorizes(NativeReadyState s, NativeCombatActivityState a, NativeReadyCommand c) => allow;
        public bool Authorizes(NativeCombatActivityState s, NativeCombatActivityCommand c) => allow;
        public bool Authorizes(NativeEffectTimingOccurrence o, NativeEffectTimingObservation e) => allow;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => allow;
        public bool Authorizes(NativeCombatEventState s, NativeCombatEventCommand c) => allow;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent e) => allowMagic;
        public bool Authorizes(NativeCatalogSnapshot c, NativeReadyExecutionState s, long revision,
            NativeReadyExecutionRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeReadyExecutionState s, long revision,
            NativeReadyExecutionRequest r, NativeReadyExecutionPlan p) => receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeReadyState s, NativeCombatActivityState a,
            NativeCombatEventState e, NativeReadyPreparationExecutionRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeReadyState s, NativeCombatActivityState a,
            NativeCombatEventState e, NativeReadyPreparationExecutionRequest r, NativeReadyExecutionPlan p) => receive;
        public bool Authorizes(NativeCatalogSnapshot c, NativeReadyExecutionState s,
            NativeReadyMaintenanceLossRequest r) => allow;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeReadyExecutionState s,
            NativeReadyMaintenanceLossRequest r, NativeReadyExecutionPlan p) => receive;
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

    private static NativeReadyState Ready() =>
        Assert.IsType<NativeReadyState>(NativeReadyResolution.Initialize("encounter", "actor").State);
    private static NativeCombatActivityState Activity(string policy = NativeActionBudgetExperiment.Independent)
    {
        var a = Assert.IsType<NativeCombatActivityState>(
            NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State);
        return Boundary(a, true);
    }
    private static NativeCombatActivityState Boundary(NativeCombatActivityState a, bool start)
    {
        var r = NativeCombatActivityResolution.Plan(a, new("boundary-" + a.Revision, a.Revision,
            a.EncounterId, a.ActorId, start ? "turn-" + a.Revision : a.TurnId, "initiative",
            start ? NativeCombatActivityKind.StartTurn : NativeCombatActivityKind.EndTurn), new Authority());
        Assert.Equal("resolved", r.Status);
        return Assert.IsType<NativeCombatActivityState>(r.State);
    }
    private static NativeReadyPreparation Preparation(NativeReadyActivityKind kind = NativeReadyActivityKind.Action) =>
        new("prepare", "ready", "selected-activity", kind, "observable-trigger",
            new("actor", "original-next-start", NativeEffectBoundaryPhase.Start), 10m,
            kind == NativeReadyActivityKind.Spell ? new("cast", "pending-payload", "hold-concentration") : null);
    private static NativeReadyCommand Prepare(NativeReadyState s, NativeCombatActivityState a,
        NativeReadyPreparation p) => new(p.Id, s.Revision, a.Revision, NativeReadyOperation.Prepare, p);
    private static NativeReadyCommand Command(NativeReadyState s, NativeCombatActivityState a,
        NativeReadyOperation operation, NativeEffectCriterionState deadline = NativeEffectCriterionState.Unsatisfied,
        NativeEffectCriterionState concentration = NativeEffectCriterionState.Unsatisfied)
    {
        var id = "event-" + s.Revision;
        var facts = new List<NativeEffectCriterionFact>
        {
            new("ready-next-start", deadline, "boundary-evidence", s.Preparation!.Deadline)
        };
        if (s.Preparation.HeldSpell is not null)
            facts.Add(new("ready-concentration", concentration, "concentration-evidence"));
        return new(id, s.Revision, a.Revision, operation,
            Timing: new(s.EncounterId, id, 11m, facts),
            TriggerEventId: operation is NativeReadyOperation.Execute or NativeReadyOperation.Decline ? "trigger" : null);
    }
    private static NativeReadyPlan Apply(NativeReadyState s, NativeCombatActivityState a, NativeReadyCommand c)
    {
        var r = NativeReadyResolution.Plan(s, a, c, new Authority());
        Assert.Equal("resolved", r.Status);
        Assert.NotNull(r.State);
        Assert.NotNull(r.ActivityState);
        return r;
    }
    private static void Reject(NativeReadyState s, NativeCombatActivityState a, NativeReadyCommand c,
        string status, bool allow = true)
    {
        var r = NativeReadyResolution.Plan(s, a, c, new Authority(allow));
        Assert.Equal(status, r.Status);
        Assert.Null(r.State);
        Assert.Null(r.ActivityState);
        Assert.Null(r.Execution);
        Assert.Null(r.MagicHandoff);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeReadyActivityKind.Action)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeReadyActivityKind.BonusActivity)]
    public void PrepareDeclineAndOffTurnReleaseHaveSeparateResourceCosts(string policy, NativeReadyActivityKind kind)
    {
        var s = Ready();
        var a = Activity(policy);
        var p = Apply(s, a, Prepare(s, a, Preparation(kind)));
        s = p.State!; a = p.ActivityState!;
        Assert.False(a.PrimaryActionAvailable);
        Assert.True(a.Budget.BonusActionAvailable);
        Assert.True(a.Budget.ReactionAvailable);
        Reject(s, a, Prepare(s, a, Preparation(kind)), "unavailable");
        a = Boundary(a, false);
        var declined = Apply(s, a, Command(s, a, NativeReadyOperation.Decline));
        s = declined.State!;
        Assert.NotNull(s.Preparation);
        Assert.Equal(a, declined.ActivityState);
        var release = Apply(s, a, Command(s, a, NativeReadyOperation.Execute));
        Assert.Null(release.State!.Preparation);
        Assert.False(release.ActivityState!.Budget.ReactionAvailable);
        Assert.Equal(kind, release.Execution!.Kind);
        Assert.Equal("selected-activity", release.Execution.ActivityId);
        Assert.Equal("trigger", release.Execution.TriggerEventId);
        Assert.Empty(release.ActivityState.AttackSequences);
    }

    [Fact]
    public void ExpirationUsesOriginalNextStartAndNeverRefundsPreparation()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation()));
        s = p.State!; a = p.ActivityState!;
        Reject(s, a, Command(s, a, NativeReadyOperation.Expire), "invalid-timing");
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute, NativeEffectCriterionState.Satisfied), "expired");
        var expired = Apply(s, a, Command(s, a, NativeReadyOperation.Expire, NativeEffectCriterionState.Satisfied));
        Assert.Null(expired.State!.Preparation);
        Assert.Equal(a, expired.ActivityState);
        Assert.False(expired.ActivityState!.PrimaryActionAvailable);
    }

    [Fact]
    public void PreparedMovementUsesApplicableSpeedNotAnotherOrdinaryMoveAllowance()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation(NativeReadyActivityKind.Movement)));
        s = p.State!; a = Boundary(p.ActivityState!, false);
        var move = Command(s, a, NativeReadyOperation.Execute) with { MovementCost = 30, ApplicableSpeed = 30 };
        Reject(s, a, move with { MovementCost = 35 }, "ineligible");
        var release = Apply(s, a, move);
        Assert.Equal(30m, release.Execution!.MovementCost);
        Assert.Equal(0m, release.ActivityState!.MovementSpent);
        Assert.False(release.ActivityState.Budget.ReactionAvailable);
    }

    [Fact]
    public void HeldSpellRefersToExistingCastAndPayloadAndLossDoesNotSpendReaction()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation(NativeReadyActivityKind.Spell)));
        Assert.Equal(NativeReadyMagicHandoffKind.EstablishHeldPayload, p.MagicHandoff!.Kind);
        Assert.Equal("cast", p.MagicHandoff.CastEventId);
        s = p.State!; a = p.ActivityState!;
        var release = Apply(s, a, Command(s, a, NativeReadyOperation.Execute));
        Assert.Equal(NativeReadyMagicHandoffKind.ReleaseHeldPayload, release.MagicHandoff!.Kind);
        Assert.Equal("pending-payload", release.MagicHandoff.PendingOccurrenceId);
        Assert.False(release.ActivityState!.Budget.ReactionAvailable);
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute,
            concentration: NativeEffectCriterionState.Satisfied), "expired");
        var lost = Apply(s, a, Command(s, a, NativeReadyOperation.Expire,
            concentration: NativeEffectCriterionState.Satisfied));
        Assert.Equal(NativeReadyMagicHandoffKind.EndHeldPayload, lost.MagicHandoff!.Kind);
        Assert.Equal(a, lost.ActivityState);
        Assert.Null(lost.State!.Preparation);
    }

    [Fact]
    public void UnavailableReactionUnverifiedTriggerAndUnknownDeadlineFailClosed()
    {
        var s = Ready(); var a = Activity();
        var p = Apply(s, a, Prepare(s, a, Preparation()));
        s = p.State!; a = p.ActivityState!;
        var c = Command(s, a, NativeReadyOperation.Execute);
        Reject(s, a, c, "unauthorized", false);
        Reject(s, a, c with { ExpectedActivityRevision = 0 }, "stale-revision");
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute, NativeEffectCriterionState.Unknown), "evidence-required");
        var used = NativeCombatActivityResolution.Plan(a, new("other-reaction", a.Revision, a.EncounterId,
            a.ActorId, a.TurnId, "other", NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction), new Authority());
        a = Assert.IsType<NativeCombatActivityState>(used.State);
        Reject(s, a, Command(s, a, NativeReadyOperation.Execute), "unavailable");
    }

    [Fact]
    public void FullTurnAndOffTurnPreparationAreNotOrdinaryReadyPermissions()
    {
        var s = Ready(); var a = Activity();
        Reject(s, a, Prepare(s, a, Preparation(NativeReadyActivityKind.FullTurnAction)), "unsupported-policy");
        a = Boundary(a, false);
        Reject(s, a, Prepare(s, a, Preparation()), "invalid-timing");
    }
    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void ActualReadySpellReleaseReceivesReactionAndPendingPayloadTogether(string policy)
    {
        var c = Catalog();
        var a = Activity(policy);
        var s = Ready();
        var prepared = Apply(s, a, Prepare(s, a, Preparation(NativeReadyActivityKind.Spell)));
        s = prepared.State!;
        a = Boundary(prepared.ActivityState!, false);
        var pending = new NativeMagicEffectOccurrence("pending-payload", "spell.effect", "spell", "source-occurrence",
            "cast", "actor", [], 2, 2, NativeMagicEffectPhase.Pending, 0, null,
            [new("hold-concentration", NativeMagicMaintenanceKind.Concentration, "actor", "maintain")],
            null, null, [], new("observable-trigger", "actor", "payload", "reaction"), "actor");
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [pending], [], []);
        var e = new NativeCombatEventState("encounter", 1,
            [new(new("trigger", "other", "movement", NativeCombatEventKind.Activity, "opening"), NativeCombatEventPhase.Before)]);
        var current = new NativeReadyExecutionState(s, a, e, magic);
        var release = Command(s, a, NativeReadyOperation.Execute);
        var opening = new NativeCombatEventCommand("open-ready", e.Revision, "encounter",
            NativeCombatEventOperation.Open, release.EventId,
            new(release.EventId, "actor", "ready", NativeCombatEventKind.Reaction, "ready-trigger",
                NativeCombatTriggerKind.Event, "trigger", NativeCombatEventPhase.Before, "trigger-fact", release.EventId));
        var request = new NativeReadyExecutionRequest(new(c.RulesetId, c.Fingerprint, "effects", 4, []),
            release, opening, magic.Revision,
            new("activate", magic.Revision, NativeMagicLifecycleEventKind.Trigger, magic.Tick, "actor", "ready-release",
                TargetId: pending.Id, ActionReceiptId: release.EventId, ActionType: "reaction",
                ObservableKind: "observable-trigger", EvidenceId: release.EventId));
        NativeReadyExecutionPlan Plan(NativeReadyExecutionRequest r, Authority? authority = null,
            NativeReadyExecutionState? state = null) =>
            NativeReadyExecutionReceiving.Plan(c, state ?? current, 4, r, authority ?? new());
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Null(result.Ready!.State!.Preparation);
        Assert.False(result.Ready.ActivityState!.Budget.ReactionAvailable);
        Assert.Equal(policy == NativeActionBudgetExperiment.Independent, result.Ready.ActivityState.Budget.BonusActionAvailable);
        Assert.Equal("selected-activity", result.Ready.Execution!.ActivityId);
        Assert.Equal("payload", result.Payload!.PayloadId);
        Assert.Equal(2, result.Payload.PaidTier);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Assert.Single(result.Magic!.Occurrences).Phase);
        Assert.Equal(release.EventId, Assert.Single(result.Magic.Receipts).ConsumedActionId);
        Assert.Equal(2, result.Events!.Stack.Count);
        Assert.Equal(NativeCombatEventKind.Reaction, result.Events.Stack[^1].Opening.Kind);
        Assert.Equal(new[] { release.EventId, "open-ready", "activate" }, result.Envelope!.NewReceiptIds);
        foreach (var historical in new[] { "opening", "trigger-fact", pending.Id,
            "hold-concentration", "payload" })
        {
            void Reject(NativeReadyExecutionRequest invalid)
            {
                var rejected = Plan(invalid);
                Assert.Equal("duplicate-event", rejected.Status);
                Assert.Null(rejected.Envelope);
                Assert.Null(rejected.Ready);
                Assert.Null(rejected.Events);
                Assert.Null(rejected.Magic);
                Assert.Null(rejected.Payload);
                Assert.Null(rejected.Effects);
            }
            Reject(request with { Opening = opening with { CommandId = historical } });
            Reject(request with { TriggerPayload = request.TriggerPayload! with { EventId = historical } });
        }
        Assert.Equal("receiver-required", Plan(request with { TriggerPayload = null }).Status);
        Assert.Equal("invalid-input", Plan(request with { TriggerPayload = request.TriggerPayload! with {
            ActionReceiptId = "other-reaction" } }).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(allowMagic: false)).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedMagicRevision = 1 }).Status);
        var denied = Plan(request, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Ready);
        Assert.Null(denied.Events);
        Assert.Null(denied.Magic);
        Assert.Null(denied.Payload);
        Assert.True(a.Budget.ReactionAvailable);
        Assert.NotNull(s.Preparation);
        Assert.Equal(NativeMagicEffectPhase.Pending, pending.Phase);
        Assert.Equal("invalid-input", Plan(request, state: new(result.Ready.State!, result.Ready.ActivityState!,
            result.Events!, result.Magic!)).Status);
    }


    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeReadyActivityKind.Action)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeReadyActivityKind.Action)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeReadyActivityKind.BonusActivity)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeReadyActivityKind.BonusActivity)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeReadyActivityKind.Movement)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeReadyActivityKind.Movement)]
    public void ActualOrdinaryReadyPreparationAndReleaseReceiveSeparatePaidCheckpoints(
        string policy, NativeReadyActivityKind kind)
    {
        var c = Catalog();
        var a = Activity(policy);
        var s = Ready();
        var e = NativeCombatEventResolution.Initialize("encounter").State!;
        void Advance(NativeCombatEventCommand command)
        {
            var result = NativeCombatEventResolution.Plan(e, command, new Authority());
            Assert.Equal("resolved", result.Status);
            e = result.State!;
        }
        Advance(new("open-prep", e.Revision, "encounter", NativeCombatEventOperation.Open, "prepare",
            new("prepare", "actor", "ready", NativeCombatEventKind.Activity, "prep-opening")));
        var p = Preparation(kind);
        var request = new NativeReadyPreparationExecutionRequest(c.RulesetId, c.Fingerprint, Prepare(s, a, p),
            new("settle-prep", e.Revision, "encounter", NativeCombatEventOperation.Resolve, "prepare",
                EvidenceId: "prep-settled", Outcome: NativeCombatEventOutcome.Completed));
        NativeReadyExecutionPlan Plan(NativeReadyPreparationExecutionRequest r, Authority? authority = null) =>
            NativeReadyExecutionReceiving.PlanPreparation(c, s, a, e, r, authority ?? new());
        Assert.Equal("stale-revision", Plan(request with {
            Prepare = request.Prepare with { ExpectedActivityRevision = a.Revision + 1 } }).Status);
        Assert.Equal("invalid-input", Plan(request with {
            Checkpoint = request.Checkpoint with { EvidenceId = "selected-activity" } }).Status);
        Assert.Equal("duplicate-event", Plan(request with {
            Checkpoint = request.Checkpoint with { EvidenceId = "prep-opening" } }).Status);
        Assert.Equal("receiver-required", Plan(request with {
            Prepare = Prepare(s, a, Preparation(NativeReadyActivityKind.Spell)) }).Status);
        Assert.Equal("unsupported-policy", Plan(request with {
            Prepare = Prepare(s, a, Preparation(NativeReadyActivityKind.FullTurnAction)) }).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(allow: false)).Status);
        var denied = Plan(request, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Envelope);
        Assert.Null(denied.Ready);
        Assert.Null(denied.Events);
        Assert.True(a.PrimaryActionAvailable);
        Assert.Null(s.Preparation);
        var prepared = Plan(request);
        Assert.Equal("ready-for-owner-commit", prepared.Status);
        Assert.Equal(p, prepared.Ready!.State!.Preparation);
        Assert.Null(prepared.Ready.Execution);
        Assert.Null(prepared.Payload);
        Assert.False(prepared.Ready.ActivityState!.PrimaryActionAvailable);
        Assert.True(prepared.Ready.ActivityState.Budget.ReactionAvailable);
        Assert.Equal(new[] { "prepare", "settle-prep", "prep-settled" }, prepared.Envelope!.NewReceiptIds);
        s = prepared.Ready.State!; a = prepared.Ready.ActivityState!; e = prepared.Events!;
        Assert.Equal("stale-revision", Plan(request).Status);
        Advance(new("close-prep", e.Revision, "encounter", NativeCombatEventOperation.Close, "prepare",
            EvidenceId: "prep-closed"));
        a = Boundary(a, false);
        Advance(new("open-trigger", e.Revision, "encounter", NativeCombatEventOperation.Open, "trigger",
            new("trigger", "other", "movement", NativeCombatEventKind.Activity, "trigger-opening")));
        var release = Command(s, a, NativeReadyOperation.Execute);
        if (kind == NativeReadyActivityKind.Movement)
            release = release with { MovementCost = 20, ApplicableSpeed = 30 };
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var current = new NativeReadyExecutionState(s, a, e, magic);
        var released = NativeReadyExecutionReceiving.Plan(c, current, 4,
            new(new(c.RulesetId, c.Fingerprint, "effects", 4, []), release,
                new("open-ready", e.Revision, "encounter", NativeCombatEventOperation.Open, release.EventId,
                    new(release.EventId, "actor", "ready", NativeCombatEventKind.Reaction, "ready-trigger",
                        NativeCombatTriggerKind.Event, "trigger", NativeCombatEventPhase.Before, "trigger-fact", release.EventId)),
                magic.Revision, UnmodifiedSpeed: kind == NativeReadyActivityKind.Movement ? 30m : null), new Authority());
        Assert.Equal("ready-for-owner-commit", released.Status);
        Assert.Null(released.Ready!.State!.Preparation);
        Assert.Equal(kind, released.Ready.Execution!.Kind);
        Assert.Equal("selected-activity", released.Ready.Execution.ActivityId);
        Assert.False(released.Ready.ActivityState!.Budget.ReactionAvailable);
        Assert.False(released.Ready.ActivityState.PrimaryActionAvailable);
        Assert.Empty(released.Ready.ActivityState.AttackSequences);
        Assert.Equal(0m, released.Ready.ActivityState.MovementSpent);
        Assert.Equal(magic, released.Magic);
        Assert.Equal(2, released.Events!.Stack.Count);

        // Receive the already paid and actually settled ordinary payload,
        // with no second preparation, Reaction, or movement expenditure.
        var paid = new NativeReadyExecutionState(released.Ready.State!, released.Ready.ActivityState!,
            released.Events!, released.Magic!);
        var completion = new NativeReadyOrdinaryCompletionRequest(c.RulesetId, c.Fingerprint,
            paid.Ready.Revision, paid.Activity.Revision, paid.Magic.Revision, p,
            released.Ready.Execution!, released.Envelope!, "payload-disposition", NativeCombatEventOutcome.Completed,
            new("payload-checkpoint", paid.Events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                release.EventId, EvidenceId: "payload-result", Outcome: NativeCombatEventOutcome.Completed));
        NativeReadyExecutionPlan Complete(NativeReadyOrdinaryCompletionRequest r, Authority? authority = null) =>
            NativeReadyExecutionReceiving.PlanOrdinaryCompletion(c, paid, r, authority ?? new());
        Assert.Equal("duplicate-event", Complete(completion with {
            Checkpoint = completion.Checkpoint with { EvidenceId = "trigger-opening" } }).Status);
        Assert.Equal("invalid-input", Complete(completion with {
            PaidRelease = released.Envelope! with { NewReceiptIds = ["open-ready"] } }).Status);
        Assert.Equal("unauthorized", Complete(completion, new Authority(allow: false)).Status);
        var refused = Complete(completion, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Envelope);
        Assert.Null(refused.Events);
        var settled = Complete(completion);
        Assert.Equal("ready-for-owner-commit", settled.Status);
        Assert.Equal(new[] { "payload-checkpoint", "payload-result" }, settled.Envelope!.NewReceiptIds);
        Assert.All(settled.Envelope.Revisions.Where(r => r.Domain != "events"),
            r => Assert.Equal(r.ExpectedRevision, r.CandidateRevision));
        var terminal = paid with { Events = settled.Events! };
        var closed = NativeReadyExecutionReceiving.PlanOrdinaryCompletion(c, terminal, completion with {
            Checkpoint = new("close-payload", terminal.Events.Revision, "encounter", NativeCombatEventOperation.Close,
                release.EventId, EvidenceId: "payload-closure") }, new Authority());
        Assert.Equal("ready-for-owner-commit", closed.Status);
        Assert.Equal(NativeCombatEventOutcome.Completed, closed.ClosedEvent!.Outcome);
        Assert.Single(closed.Events!.Stack);
        Assert.True(closed.Events.Stack[0].NeedsReevaluation);
    }


    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeMagicLifecycleEventKind.Damage, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeMagicLifecycleEventKind.Damage, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeMagicLifecycleEventKind.Condition, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeMagicLifecycleEventKind.Condition, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeMagicLifecycleEventKind.VoluntaryEnd, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeMagicLifecycleEventKind.VoluntaryEnd, true)]
    public void ActualHeldReadyMaintenanceLossReceivesLiveOrHistoricalTerminationWithoutRepayment(
        string policy, NativeMagicLifecycleEventKind kind, bool historical)
    {
        var c = Catalog();
        var a = Activity(policy);
        var prepared = Apply(Ready(), a, Prepare(Ready(), a, Preparation(NativeReadyActivityKind.Spell)));
        var s = prepared.State!;
        a = prepared.ActivityState!;
        var pending = new NativeMagicEffectOccurrence("pending-payload", "spell.effect", "spell", "source-occurrence",
            "cast", "actor", [], 2, 2, NativeMagicEffectPhase.Pending, 0, null,
            [new("hold-concentration", NativeMagicMaintenanceKind.Concentration, "actor", "maintain")],
            null, null, [], new("observable-trigger", "actor", "payload", "reaction"), "actor");
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [pending], [], []);
        var termination = new NativeMagicLifecycleEvent("magic-end", magic.Revision, kind, magic.Tick, "actor", "loss-policy",
            TargetId: pending.Id, Disposition: kind == NativeMagicLifecycleEventKind.VoluntaryEnd ? null : NativeMagicDisposition.Terminate,
            MaintenanceId: "hold-concentration", EvidenceId: "concentration-evidence");
        if (historical)
        {
            var committed = NativeMagicalPersistence.Plan(magic, termination, new Authority());
            Assert.Equal("resolved", committed.Status);
            magic = committed.Snapshot!;
        }
        var events = new NativeCombatEventState("encounter", 2,
            [new(new("originating-event", "other", "source", NativeCombatEventKind.Activity, "opening"),
                NativeCombatEventPhase.During, ProvisionalEvidenceId: "originating-roll")]);
        var current = new NativeReadyExecutionState(s, a, events, magic);
        var request = new NativeReadyMaintenanceLossRequest(c.RulesetId, c.Fingerprint, events.Revision, magic.Revision,
            Command(s, a, NativeReadyOperation.Expire, concentration: NativeEffectCriterionState.Satisfied), termination);
        NativeReadyExecutionPlan Plan(NativeReadyMaintenanceLossRequest r, Authority? authority = null) =>
            NativeReadyExecutionReceiving.PlanMaintenanceLoss(c, current, r, authority ?? new());
        Assert.Equal("invalid-timing", Plan(request with {
            Expire = Command(s, a, NativeReadyOperation.Expire) }).Status);
        Assert.Equal("invalid-timing", Plan(request with {
            Expire = Command(s, a, NativeReadyOperation.Expire, NativeEffectCriterionState.Satisfied,
                NativeEffectCriterionState.Satisfied) }).Status);
        Assert.Equal("invalid-input", Plan(request with {
            Termination = termination with { MaintenanceId = "unrelated" } }).Status);
        Assert.Equal("stale-revision", Plan(request with { ExpectedMagicRevision = magic.Revision + 1 }).Status);
        Assert.Equal("unauthorized", Plan(request, new Authority(allowMagic: false)).Status);
        if (historical)
            Assert.Equal("invalid-input", Plan(request with {
                Termination = termination with { PolicyId = "changed" } }).Status);
        var denied = Plan(request, new Authority(receive: false));
        Assert.Equal("owner-transaction-unavailable", denied.Status);
        Assert.Null(denied.Ready);
        Assert.Null(denied.Magic);
        Assert.Null(denied.Envelope);
        var result = Plan(request);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Null(result.Ready!.State!.Preparation);
        Assert.Equal(a, result.Ready.ActivityState);
        Assert.False(result.Ready.ActivityState!.PrimaryActionAvailable);
        Assert.True(result.Ready.ActivityState.Budget.ReactionAvailable);
        Assert.Null(result.Events);
        Assert.Null(result.Payload);
        Assert.Equal(NativeMagicEffectPhase.Terminated, Assert.Single(result.Magic!.Occurrences).Phase);
        Assert.Equal("magic-end", Assert.Single(result.Magic.Receipts).EventId);
        Assert.Equal(historical ? magic.Revision : magic.Revision + 1, result.Magic.Revision);
        Assert.Equal(historical ? new[] { request.Expire.EventId } : new[] { request.Expire.EventId, "magic-end" },
            result.Envelope!.NewReceiptIds);
        Assert.Equal("invalid-input", NativeReadyExecutionReceiving.PlanMaintenanceLoss(c,
            current with { Ready = result.Ready.State!, Magic = result.Magic }, request, new Authority()).Status);
    }

}
