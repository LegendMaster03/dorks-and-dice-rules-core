using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatTurnBoundaryResolutionTests
{
    private sealed class Authority(bool allowBoundary = true, bool allowEffects = true,
        bool allowActivity = true, bool allowMagic = true, bool receive = true, bool allowConditions = true) :
        INativeCombatBoundaryExecutionAuthority, INativeCombatEventAuthority, INativeConditionOccurrenceAuthority,
        INativeCombatAttackActionCompletionAuthority, INativeCombatTargetExecutionAuthority,
        INativeCombatTimedRollAuthority, INativeContextualAttackAuthority, INativeGroupedCombatDamageAuthority,
        INativeCriticalAuthority, INativeMovementSpatialAuthority, INativePositionTimedRollAuthority,
        INativeCreatureBreathRechargeAuthority, INativeProtectiveFlamesAuthority, INativeProtectiveFlamesReadAuthority
    {
        public NativeProtectiveFlamesBasis? FlamesBasis { get; set; }
        public NativeCastingEvent? CommittedCast { get; set; }
        public NativeProtectiveFlamesOccurrence? CommittedFlames { get; set; }
        public NativeProtectiveFlamesRead? FlamesRead { get; set; }
        public HashSet<string> FlamesClaims { get; } = [];
        public bool AuthorizesBaseline(string characterId, NativeOriginProfile profile) =>
            characterId == FlamesBasis?.CharacterId.ToString("D") && FlamesBasis.Origin.Profile == profile;
        public bool AuthorizesGrant(string characterId, NativeOriginProfile profile, NativeOriginEffectiveGrant grant) =>
            AuthorizesBaseline(characterId, profile) && profile.Underlying.InherentGrants.Contains(grant);
        public NativeProtectiveFlamesBasis? LoadProtectiveFlames(NativeCatalogSnapshot catalog,
            NativeCombatEventState events, NativeProtectiveFlamesRequest request) => FlamesBasis;
        public bool AuthorizesProtectiveFlames(NativeCatalogSnapshot catalog, NativeCombatEventState events,
            NativeProtectiveFlamesRequest request, NativeProtectiveFlamesBasis basis) =>
            basis.Cast == CommittedCast && CommittedFlames is null;
        public bool CanReceiveProtectiveFlamesAtomically(NativeCatalogSnapshot catalog, NativeCombatEventState events,
            NativeProtectiveFlamesRequest request, NativeProtectiveFlamesPlan candidate) =>
            receive && candidate.Envelope!.NewReceiptIds.All(id => !FlamesClaims.Contains(id));
        public NativeProtectiveFlamesRead? LoadProtectiveFlames(string encounterId, string occurrenceId, string observationId) =>
            FlamesRead?.Occurrence == CommittedFlames ? FlamesRead : null;
        internal IReadOnlyList<NativeCreatureBreathBasis>? RechargeBases { get; set; }
        internal bool RechargeAllowed { get; set; } = true;
        internal HashSet<string> ClaimedRecharge { get; } = [];
        public bool RequiresCreatureBreathRecharge(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            NativeCombatBoundaryExecutionRequest r) => RechargeBases is not null;
        public IReadOnlyList<NativeCreatureBreathBasis>? LoadCreatureBreathRecharge(NativeCatalogSnapshot c,
            NativeCombatBoundaryExecutionState s, NativeCombatBoundaryExecutionRequest r) => RechargeBases;
        public bool AuthorizesCreatureBreathRecharge(NativeCatalogSnapshot c, NativeCombatBoundaryExecutionState s,
            NativeCombatBoundaryExecutionRequest r, NativeCreatureBreathBasis basis,
            NativeCreatureBreathRechargeDecision decision) => RechargeAllowed && !ClaimedRecharge.Contains(decision.EventId);
        internal NativePositionAttackGeometry? Geometry { get; set; }
        internal bool ReceivePositionRoll { get; set; } = true;
        public NativePositionAttackGeometry? Load(NativeCatalogSnapshot c, NativePositionAttackRequest r) => Geometry;
        internal NativePositionSaveGeometry? SaveGeometry { get; set; }
        public NativePositionSaveGeometry? LoadSaveGeometry(NativeCatalogSnapshot c, NativePositionSaveRequest r) => SaveGeometry;
        public bool CanReceivePositionRollAtomically(NativeCatalogSnapshot c, NativeCombatActivityState actor,
            NativeCombatEventState events, long revision, NativePositionTimedRollRequest r,
            NativePositionTimedRollPlan candidate) => receive && ReceivePositionRoll;
        internal NativeVerifiedCombatAttackRequest? HistoricalAttack { get; set; }
        internal bool ReceiveHealth { get; set; } = true;
        internal HashSet<string> ClaimedHealth { get; } = [];
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) =>
            HistoricalAttack is null || HistoricalAttack == r;
        public bool AuthorizesProfile(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r, NativeContextualAttackProfile p) => true;
        public bool Authorizes(NativeCriticalChainRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => true;
        public bool Authorizes(NativeEquipmentTimedUseRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long revision, NativeCombatTimedRollRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState a, NativeCombatEventState e,
            long revision, NativeCombatTimedRollRequest r, NativeCombatTimedRollPlan p) => receive;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) => true;
        public bool AuthorizesGroupedDamage(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r,
            NativeGroupedCombatDamageResult m, NativeTypedCriticalResult? p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r, NativeHealthResult p) => true;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence e) => true;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => true;
        public bool Authorizes(NativePhysicalContestRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeMagicLifecycleSnapshot m, NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a,
            NativeConditionRelationshipRequest r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext t, NativeCombatActivityState a,
            NativeCombatActivityState b, long revision, NativeCombatEventState e) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatTargetContext t, NativeCombatActivityState a,
            NativeCombatActivityState b, NativeCombatEventState e, long revision, NativeCombatSpecializedDamageRequest r) => false;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) =>
            receive && ReceiveHealth && p.Envelope!.NewReceiptIds.All(id => !ClaimedHealth.Contains(id));
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatTargetContext t,
            NativeCombatHealthExecutionState s, NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) =>
            receive && ReceiveHealth;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r, NativeCombatMovementResponseRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatActivityState r, NativeCombatEventState e,
            NativeMovementInterruptionRequest c) => true;
        public bool Authorizes(NativeCombatActivityState m, NativeCombatEventState e,
            NativeCombatActivityCommand c, NativeCombatEventCommand cp) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatEventState e,
            long revision, NativeCombatTimedMovementRequest r, decimal speed) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r) => true;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatEventState e,
            long revision, NativeCombatTimedMovementRequest r, NativeCombatTimedActivityPlan p) => receive;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatActivityState a,
            NativeCombatEventState e, long revision, NativeCombatTimedReactionRequest r, NativeCombatTimedActivityPlan p) => receive;
        public bool AuthorizesSpatial(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatEventState e,
            NativeMountedState mounted, NativeGrappleState g, NativeConditionOccurrenceSnapshot conditions,
            IReadOnlyList<NativeCombatActivityState> activities, long pos, long effects, NativeMovementSpatialRequest r) => true;
        public bool CanReceiveSpatialAtomically(NativeCatalogSnapshot c, NativeCombatActivityState m, NativeCombatEventState e,
            NativeMountedState mounted, NativeGrappleState g, NativeConditionOccurrenceSnapshot conditions,
            IReadOnlyList<NativeCombatActivityState> activities, long pos, long effects, NativeMovementSpatialRequest r,
            NativeMovementSpatialPlan p) => receive;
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
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Block, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Standard, false)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Block, false)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Standard, true)]
    [InlineData(NativeActionBudgetExperiment.Independent, NativeDelayInitiativeMode.Block, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Standard, true)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, NativeDelayInitiativeMode.Block, true)]
    public void OrdinaryAttackSequenceAndDefensivePosturesReceiveThroughLogicalBoundaries(
        string policy, NativeDelayInitiativeMode mode, bool reverse)
    {
        var catalog = Catalog();
        var authority = new Authority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var r = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var d = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic",
            0, 0, [], [], []);
        long scheduleRevision = 0, positionRevision = 0;
        var claimed = new HashSet<string>(StringComparer.Ordinal);
        var target = NativeCombatActivityResolution.Initialize("encounter", "target", policy).State!;
        var hp = new NativeHealthState("target-health", 1, 30, 30, new("temporary", 7), false, false, []);
        var grapples = NativeGrappleResolution.Initialize("encounter");
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        var mounted = new NativeMountedState("encounter", 0, []);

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

        // The same actual state flows through the scheduler boundary, timed
        // attack, mapped health, spatial movement and parent closure. Both
        // mappings and both scheduler modes use the same paid history.
        (NativeCombatEventFrame? Frame, string ReceiptId) SettleAttack(string id, string parent, bool critical)
        {
            var kind = critical ? NativeCombatAttackSourceKind.Natural : NativeCombatAttackSourceKind.Unarmed;
            var profile = new NativeContextualAttackProfile("encounter", id, "actor", "target", "source",
                "profile-" + id, critical ? NativeContextualAttackKind.Natural : NativeContextualAttackKind.OrdinaryUnarmed,
                "strength", 5, [new(critical ? "slashing" : "bludgeoning", 1, critical ? 6 : 4, 2)],
                ReachFeet: 5, FunctionalAnatomyOccurrenceIds: ["functional-limb"]);
            var attack = new NativeVerifiedCombatAttackRequest("encounter", id, "actor", "target", "source",
                catalog.RulesetId, catalog.Fingerprint, "melee", "size.small", "size.medium",
                new(NativeProficiencyPlaytest.PolicyId, [], kind, 2, 0, NativeCombatWeaponQualification.Unknown),
                critical ? 20 : 15, null, NativeDefenseProfile.Normal, new Dictionary<string, int>(),
                ContextualProfile: profile);
            var rollRequest = new NativeCombatTimedRollRequest("effects", 0, "roll-" + id,
                new("encounter", "roll-" + id, "actor", NativeEquipmentTimedUseKind.Attack, [], AttackTargetId: "target"),
                new("roll-cp-" + id, events.Revision, "encounter", NativeCombatEventOperation.Provisional, id,
                    EvidenceId: "roll-" + id), a.Revision, Attack: attack);
            NativeCombatTimedRollPlan roll;
            NativeCombatExecutionEnvelope rollEnvelope;
            if (!critical)
            {
                // Owner-loaded geometry belongs to this paid attack; keep
                // the actual composed roll for the health receiver below.
                var geometry = new NativePositionAttackGeometry("encounter", id, "actor", "target", "source",
                    "positions", positionRevision, "geometry-" + id, "selected", true, true,
                    NativeCoverDegree.ThreeQuarters, true, true, false, false, 5, 5, true,
                    [new(new("ally", "target", 5, 5, true, "ally-reach"), true, "opposite"),
                     new(new("ally-two", "target", 5, 5, true, "ally-two-reach"), true, "opposite-two")]);
                var positionedRequest = new NativePositionTimedRollRequest(rollRequest,
                    new(attack, "positions", positionRevision, "selected"));
                NativePositionTimedRollPlan Positioned(NativePositionAttackGeometry g)
                {
                    authority.Geometry = g;
                    return NativePositionTimedRoll.Plan(catalog, a, events, 0, positionedRequest, authority);
                }
                void RejectPosition(NativePositionTimedRollPlan rejected, string status)
                {
                    Assert.Equal(status, rejected.Status);
                    Assert.Null(rejected.Roll);
                    Assert.Null(rejected.Envelope);
                }
                RejectPosition(Positioned(geometry with { PositionRevision = positionRevision + 1 }), "stale-revision");
                RejectPosition(Positioned(geometry with { MeleeDistanceFeet = 6 }), "ineligible");
                RejectPosition(Positioned(geometry with { EffectiveCover = NativeCoverDegree.Total }), "total-cover");
                RejectPosition(Positioned(geometry with { EvidenceId = rollRequest.RollReceiptId }), "duplicate-event");
                authority.ReceivePositionRoll = false;
                RejectPosition(Positioned(geometry), "owner-transaction-unavailable");
                authority.ReceivePositionRoll = true;
                var perceived = Positioned(geometry with { AttackerPerceivesTarget = false, DefenderPerceivesAttacker = false });
                Assert.Equal("ready-for-owner-commit", perceived.Status);
                var perception = NativePositionDefense.Resolve(perceived.Roll!.CommittedAttack!);
                Assert.True(perception.AttackerAdvantage);
                Assert.True(perception.AttackerDisadvantage);
                var positioned = Positioned(geometry);
                Assert.True(positioned.Status == "ready-for-owner-commit", positioned.Status + ": " + positioned.Reason);
                Assert.Equal(geometry.EvidenceId, positioned.GeometryEvidenceId);
                rollEnvelope = positioned.Envelope!;
                Assert.Contains(new NativeCombatExecutionRevision("position", "positions", positionRevision, positionRevision),
                    rollEnvelope.Revisions);
                Assert.DoesNotContain(geometry.EvidenceId, rollEnvelope.NewReceiptIds);
                roll = positioned.Roll!;
                var defense = NativePositionDefense.Resolve(roll.CommittedAttack!);
                Assert.Equal(5, defense.CoverBonus);
                Assert.Equal(2, defense.FlankBonus);
                Assert.Equal(-1, roll.Attack!.RelativeSizeModifier);
                var baseline = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
                Assert.Equal(baseline.Attack!.ArmorClass + 5, roll.Attack.Attack!.ArmorClass);
                Assert.Equal(baseline.Attack.AttackTotal + 2, roll.Attack.Attack.AttackTotal);
            }
            else
            {
                roll = NativeCombatTimedRoll.Plan(catalog, a, events, 0, rollRequest, authority);
                rollEnvelope = roll.Envelope!;
            }
            Assert.Equal("ready-for-owner-commit", roll.Status);
            Assert.All(rollEnvelope.NewReceiptIds, receipt => Assert.True(claimed.Add(receipt)));
            events = roll.Events!;
            attack = roll.CommittedAttack!;
            authority.HistoricalAttack = attack;
            int amount = critical ? 11 : 5;
            var damage = new NativeVerifiedDamageRequest("encounter", "damage-" + id, "source", "target",
                hp.OwnerId, hp.Revision, catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Attack, amount,
                Attack: attack, AttackDisposition: critical ? NativeDamageAttackDisposition.ResolvedCriticalHit :
                    NativeDamageAttackDisposition.OrdinaryHit,
                CriticalEvidenceId: critical ? "critical-" + id : null,
                DamageGroups: [new(critical ? "slashing" : "bludgeoning", [amount])],
                TypedCritical: critical ? new(1, [new("slashing", [new(1, 6, [[3]])], 2, [])]) : null,
                ContextualProfileRolls: critical ? null : [[3]],
                CriticalChain: critical ? new("encounter", id, "actor", NativeCriticalRollScope.Attack,
                    false, false, 20, true, attack.CriticalThreatMinimum, [], "target") : null);
            var mapping = new NativeCombatTargetContext(catalog.RulesetId, catalog.Fingerprint, "encounter", "roster", 3,
                new("actor", reverse ? "combatant-model.complex" : "combatant-model.standard", "size.small"),
                new("target", reverse ? "combatant-model.standard" : "combatant-model.complex", "size.medium"),
                new("target", "target", NativeCombatTargetKind.Creature, NativeCombatDamageReceiverKind.OrdinaryHealth,
                    hp.OwnerId, hp.Revision));
            var state = new NativeCombatHealthExecutionState(hp, magic, conditions, grapples, events, [a, target]);
            var request = new NativeCombatHealthExecutionRequest(new("damage-cp-" + id, events.Revision,
                "encounter", NativeCombatEventOperation.Resolve, id, EvidenceId: "settled-" + id,
                Outcome: NativeCombatEventOutcome.Completed), magic.ScopeId, magic.Revision,
                conditions.Revision, grapples.Revision, Damage: new(damage, magic.ScopeId, magic.Revision, []));
            authority.ReceiveHealth = false;
            var denied = NativeCombatTargetExecution.PlanOrdinary(catalog, mapping, 3, state, request, authority);
            Assert.Equal("owner-transaction-unavailable", denied.Status);
            Assert.Null(denied.Ordinary);
            authority.ReceiveHealth = true;
            var received = NativeCombatTargetExecution.PlanOrdinary(catalog, mapping, 3, state, request, authority);
            Assert.True(received.Status == "ready-for-owner-commit", received.Status + ": " + received.Reason);
            var result = received.Ordinary!;
            Assert.All(result.Envelope!.NewReceiptIds, receipt => Assert.True(claimed.Add(receipt)));
            authority.ClaimedHealth.UnionWith(result.Envelope.NewReceiptIds);
            Assert.Null(NativeCombatTargetExecution.PlanOrdinary(catalog, mapping, 3, state, request, authority).Ordinary);
            Assert.Equal(critical ? 2 : 5, result.DamageTriggers!.TemporaryHitPointsLost);
            Assert.Equal(critical ? 9 : 0, result.DamageTriggers.OrdinaryHitPointsLost);
            hp = result.Health!;
            magic = result.Magic!;
            events = result.Events!;
            authority.HistoricalAttack = null;
            var closed = Event(id, NativeCombatEventOperation.Close);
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
        var first = SettleAttack("first", begin.EventId, critical: false);
        // Open the exact movement child without spending the path twice.
        var movement = Activity("move", NativeCombatActivityKind.Move) with { MovementCost = 10, MovementLimit = 30 };
        var openedMove = NativeCombatEventResolution.Plan(events, new("open-move", events.Revision,
            "encounter", NativeCombatEventOperation.Open, "move", new("move", "actor", "source",
                NativeCombatEventKind.Activity, "opening-move", ParentId: begin.EventId,
                Timing: NativeCombatEventPhase.During)), authority);
        Assert.Equal("resolved", openedMove.Status);
        events = openedMove.State!;
        var timed = new NativeCombatTimedMovementRequest(new(catalog.RulesetId, catalog.Fingerprint, "effects", 0, []),
            movement, new("move-cp", events.Revision, "encounter", NativeCombatEventOperation.Provisional, "move",
                EvidenceId: "path"), 30, new(NativeCombatMovementCause.OwnMovementOrAction, "path", []));
        var moved = NativeMovementSpatialExecution.Plan(catalog, a, events, mounted, grapples, conditions,
            [a, target], positionRevision, 0, new("positions", positionRevision, mounted.Revision, grapples.Revision,
                conditions.Revision, "size.medium", timed, [new("segment", 10, 10, true, [])], true, [], [], []), authority);
        Assert.True(moved.Status == "ready-for-owner-commit", moved.Status + ": " + moved.Reason);
        Assert.All(moved.Envelope!.NewReceiptIds, receipt => Assert.True(claimed.Add(receipt)));
        a = moved.Movement!.Activity!;
        events = moved.Movement.Events!;
        positionRevision++;
        Finish("move", begin.EventId);
        Commit(Activity("replacement", NativeCombatActivityKind.ReplaceAttack, NativeCombatPayment.AttackSlot)
            with { AttackSequenceId = begin.EventId }, begin.EventId);
        var replacement = Finish("replacement", begin.EventId);
        Assert.Equal(1, Assert.Single(a.AttackSequences).Remaining);

        // A source-authorized additional attack is not an ordinary slot.
        Commit(Activity("additional", NativeCombatActivityKind.IndividualAttack), begin.EventId);
        SettleAttack("additional", begin.EventId, critical: true);
        Assert.Equal(21, hp.CurrentHitPoints);
        Assert.Null(hp.TemporaryHitPoints);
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

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent, "reflex")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "reflex")]
    [InlineData(NativeActionBudgetExperiment.Independent, "fortitude")]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn, "fortitude")]
    public void ActualPositionedSaveRetainsSourceAndReadDependenciesWithoutPayment(string policy, string saveId)
    {
        var catalog = Catalog();
        var authority = new Authority();
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var opened = NativeCombatEventResolution.Plan(events,
            new("open-save", events.Revision, "encounter", NativeCombatEventOperation.Open,
                "save", new("save", "actor", "effect-source", NativeCombatEventKind.Activity, "opening")), authority);
        Assert.Equal("resolved", opened.Status);
        events = opened.State!;
        bool reflex = saveId == "reflex";
        string ability = reflex ? "dexterity" : "constitution";
        var save = new NativeVerifiedSavingThrowRequest("encounter", "save", "actor", "effect-source",
            catalog.RulesetId, catalog.Fingerprint, saveId, 16,
            new(ability, 2, 0, ExtendedSaveModifier: 1), 15, reflex ? 10 : null, false, []);
        var geometry = new NativePositionSaveGeometry("encounter", "save", "actor", "effect-source",
            "effect-event", "positions", 5, "geometry", NativeCoverDegree.ThreeQuarters, true, true, true);
        var timed = new NativeCombatTimedRollRequest("effects", 4, "roll",
            new("encounter", "roll", "actor", NativeEquipmentTimedUseKind.SavingThrow, [], Ability: ability),
            new("roll-cp", events.Revision, "encounter", NativeCombatEventOperation.Provisional,
                "save", EvidenceId: "roll"), actor.Revision, Save: save);
        var request = new NativePositionTimedRollRequest(timed, Save: new(save, "effect-event", "positions", 5));
        NativePositionTimedRollPlan Plan(NativePositionSaveGeometry? g)
        {
            authority.SaveGeometry = g;
            return NativePositionTimedRoll.Plan(catalog, actor, events, 4, request, authority);
        }
        void Reject(NativePositionSaveGeometry? g, string status)
        {
            var rejected = Plan(g);
            Assert.Equal(status, rejected.Status);
            Assert.Null(rejected.Roll);
            Assert.Null(rejected.Envelope);
        }
        Reject(null, "evidence-required");
        Reject(geometry with { PositionRevision = 6 }, "stale-revision");
        Reject(geometry with { OriginatingEffectEventId = "wrong" }, "invalid-input");
        Reject(geometry with { EffectiveCover = NativeCoverDegree.Total }, "total-cover");
        Reject(geometry with { EvidenceId = "roll" }, "duplicate-event");
        if (reflex)
            Reject(geometry with { DirectDelivery = false, EffectiveCover = NativeCoverDegree.Total }, "adjudication-required");
        authority.ReceivePositionRoll = false;
        Reject(geometry, "owner-transaction-unavailable");
        authority.ReceivePositionRoll = true;
        var result = Plan(geometry);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(geometry.EvidenceId, result.GeometryEvidenceId);
        Assert.Equal(reflex ? NativeCoverDegree.ThreeQuarters : null, result.Roll!.CommittedSave!.ProtectiveReflexCover);
        Assert.Equal(reflex ? NativeRollMode.Disadvantage : NativeRollMode.Normal, result.Roll.Save!.Mode);
        Assert.Equal(reflex ? 8 : 3, result.Roll.Save.Modifier);
        Assert.Equal(18, result.Roll.Save.Total);
        Assert.True(result.Roll.Save.Succeeded);
        Assert.Equal(new[] { "roll", "roll-cp" }, result.Envelope!.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("position", "positions", 5, 5), result.Envelope.Revisions);
        Assert.Contains(new NativeCombatExecutionRevision("activity", actor.ActorId, actor.Revision, actor.Revision),
            result.Envelope.Revisions);
        Assert.Equal("roll", result.Roll.Events!.Stack[^1].ProvisionalEvidenceId);
        events = result.Roll.Events;
        var terminal = NativeCombatEventResolution.Plan(events,
            new("save-finish", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "save", EvidenceId: "save-result", Outcome: NativeCombatEventOutcome.Completed), authority);
        Assert.Equal("resolved", terminal.Status);
        var closed = NativeCombatEventResolution.Plan(terminal.State!,
            new("save-close", terminal.State!.Revision, "encounter", NativeCombatEventOperation.Close,
                "save", EvidenceId: "save-closed"), authority);
        Assert.Equal("resolved", closed.Status);
        Assert.Empty(closed.State!.Stack);
        Assert.Equal("stale-revision", Plan(geometry).Status);
        // The actual originating effect owns any subsequent consequence;
        // the save neither pays an activity nor independently applies damage.
        Assert.False(actor.Budget.OnTurn);
        Assert.True(actor.Budget.ReactionAvailable);
    }


    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 1)]
    [InlineData(6, 1)]
    public void ExpendedCreatureBreathRechargesOnlyAtActualOriginalStart(int roll, int expected)
    {
        using var f = new NativeCreatureBreathFixture();
        var c = f.Catalog;
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        var ready = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var delay = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        var magic = new NativeMagicLifecycleSnapshot(c.RulesetId, c.Fingerprint, "magic", 2, 1, [], [], []);
        var state = new NativeCombatBoundaryExecutionState(a, ready, delay, events, magic);
        var boundary = new NativeEffectBoundary("actor", "original-turn", NativeEffectBoundaryPhase.Start);
        var command = Command(a, ready, delay, boundary, "start");
        var basis = f.Basis(0);
        var owner = new Authority { RechargeBases = [basis] };
        var decision = new NativeCreatureBreathRechargeDecision(basis.TraitId, "actual-recharge-roll", roll);
        var request = new NativeCombatBoundaryExecutionRequest(c.RulesetId, c.Fingerprint,
            NativeDelayInitiativeMode.Standard, "schedule", 3, events.Revision, "effects", 4, magic.Revision,
            command, BreathRecharge: new(boundary.OccurrenceId, [decision]));
        NativeCombatBoundaryExecutionPlan Plan(NativeCombatBoundaryExecutionRequest r, Authority? authority = null) =>
            NativeCombatBoundaryExecution.Plan(c, state, 3, 4, r, authority ?? owner);
        Assert.Equal("recharge-evidence-required", Plan(request with { BreathRecharge = null }).Status);
        Assert.Equal("recharge-evidence-required", Plan(request with {
            BreathRecharge = request.BreathRecharge! with { Decisions = [decision with { Roll = 7 }] } }).Status);
        Assert.Equal("recharge-evidence-required", Plan(request with {
            BreathRecharge = request.BreathRecharge! with { Decisions = [] } }).Status);
        owner.RechargeBases = [f.Basis(1)];
        Assert.Equal("recharge-evidence-required", Plan(request).Status);
        var full = Plan(request with { BreathRecharge = request.BreathRecharge! with { Decisions = [] } });
        Assert.Equal("ready-for-owner-commit", full.Status);
        Assert.Empty(full.BreathRechargeOutcomes!);
        owner.RechargeBases = [basis];
        owner.RechargeAllowed = false;
        Assert.Equal("unauthorized", Plan(request).Status);
        owner.RechargeAllowed = true;
        var blocked = Plan(request, new Authority(receive: false) { RechargeBases = [basis] });
        Assert.Equal("owner-transaction-unavailable", blocked.Status);
        Assert.Null(blocked.BreathRechargeOutcomes);
        var result = Plan(request);
        Assert.True(result.Status == "ready-for-owner-commit", result.Status + ": " + result.Reason);
        var outcome = Assert.Single(result.BreathRechargeOutcomes!);
        Assert.Equal(expected, outcome.Change.Current);
        Assert.Equal(0, outcome.Before.Current);
        Assert.Contains(decision.EventId, result.Envelope!.NewReceiptIds);
        Assert.Contains(new NativeCombatExecutionRevision("resource", basis.ResourceOwnerId, 8, 8 + expected),
            result.Envelope.Revisions);
        Assert.Contains(new NativeCombatExecutionRevision("creature-state", basis.CreatureOccurrenceId, 7, 7),
            result.Envelope.Revisions);
        owner.ClaimedRecharge.Add(decision.EventId);
        Assert.Equal("unauthorized", Plan(request).Status);
        // The same receiving adapter is called by the actual scheduler at
        // Delay's destination. Its due set must not manufacture a second roll.
        var destination = request with { Boundary = command with { DelayOperation = NativeDelayOperation.DestinationStart } };
        Assert.Equal("recharge-evidence-required",
            NativeCreatureBreathRechargeReceiving.Receive(c, state, destination, owner).Status);
        Assert.Equal("resolved", NativeCreatureBreathRechargeReceiving.Receive(c, state,
            destination with { BreathRecharge = destination.BreathRecharge! with { Decisions = [] } }, owner).Status);
    }


    [Fact]
    public void ProtectiveFlamesUseRetainedCastAndOriginalLogicalDeadlineForEmission()
    {
        var catalog = Catalog();
        var origin = NativeOriginAbyssalPoisonPricingTests.Direct(catalog, "infernal");
        Assert.Equal(NativeOriginConstructionStatus.Authorized, origin.Status);
        var grant = Assert.Single(origin.Profile!.Underlying.InherentGrants,
            g => g.Identity.MechanicalDefinitionId == "trait.flames-of-phlegethos");
        var character = Guid.NewGuid();
        var identity = new NativeCastingIdentity("actor", "cast", catalog.RulesetId, catalog.Fingerprint,
            "spell-grant", "spell-source", "spell.fire-bolt", "creature", NativeCastingMethod.Component,
            0, 0, "target", "encounter", NativeCastingPaymentRoute.AtWill);
        var context = new NativeCastingContext(identity, "spell-source", "charisma", 0, 0,
            new("action", 1, 0));
        // Owner-retained completed casting fixture. No production spell
        // grant is established by this test and no hit is required to wreathe.
        var cast = new NativeCastingEvent(context, NativeCastingEventState.Completed, 5, "paid-action", null);
        var effect = new NativeCompletedMagicCast(catalog.RulesetId, catalog.Fingerprint, "cast", "actor",
            identity.GrantId, identity.OccurrenceId, identity.SpellId, "effect.fire-bolt.srd52.creature.v1",
            0, 0, 5, null, 3, 5, 13);
        var deadline = new NativeEffectBoundary("actor", "next", NativeEffectBoundaryPhase.End);
        var read = new NativeCombatExecutionRevision("character", character.ToString("D"), 7, 7);
        var schedule = new NativeCombatExecutionRevision("schedule", "schedule", 3, 3);
        var basis = new NativeProtectiveFlamesBasis(character, 7, origin, cast, effect, deadline,
            "schedule", 3, "effects", 4, [read, schedule]);
        var owner = new Authority { FlamesBasis = basis };
        var events = NativeCombatEventResolution.Initialize("encounter").State!;
        events = NativeCombatEventResolution.Plan(events, new("open-cast", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "cast", Opening: new("cast", "actor", "spell-source",
                NativeCombatEventKind.Activity, "cast-opening")), owner).State!;
        events = NativeCombatEventResolution.Plan(events, new("complete-cast", events.Revision, "encounter",
            NativeCombatEventOperation.Resolve, "cast", EvidenceId: "completed-cast",
            Outcome: NativeCombatEventOutcome.Completed), owner).State!;
        events = NativeCombatEventResolution.Plan(events, new("open-flames", events.Revision, "encounter",
            NativeCombatEventOperation.Open, "flames", Opening: new("flames", "actor", grant.Id,
                NativeCombatEventKind.TriggeredEffect, "flames-opening", NativeCombatTriggerKind.Event,
                "cast", NativeCombatEventPhase.After, "cast")), owner).State!;
        var request = new NativeProtectiveFlamesRequest("cast", "flames-occurrence", 20,
            new("resolve-flames", events.Revision, "encounter", NativeCombatEventOperation.Resolve,
                "flames", EvidenceId: "flames-evidence", Outcome: NativeCombatEventOutcome.Completed));
        NativeProtectiveFlamesPlan Activate() => NativeProtectiveFlames.Plan(catalog, events, request, owner);
        Assert.Null(Activate().Occurrence);
        owner.CommittedCast = cast;
        owner.FlamesBasis = basis with { NextEnd = deadline with { Phase = NativeEffectBoundaryPhase.Start } };
        Assert.Null(Activate().Occurrence);
        owner.FlamesBasis = basis with { ReadRevisions = [read] };
        Assert.Null(Activate().Occurrence);
        owner.FlamesBasis = basis with { Cast = cast with { State = NativeCastingEventState.Interrupted } };
        Assert.Null(Activate().Occurrence);
        owner.FlamesBasis = basis;
        var staged = Activate();
        Assert.True(staged.Status == "ready-for-owner-commit", staged.Status + ": " + staged.Reason);
        var occurrence = staged.Occurrence!;
        Assert.Equal(deadline, Assert.Single(occurrence.Timing.Criteria).Boundary);
        Assert.Equal(new NativeTraitLightEmission("flames-occurrence", "actor", 30, 30), staged.Light);
        Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "effects", 4, 5), staged.Envelope!.Revisions);
        Assert.DoesNotContain(staged.Envelope.Revisions, x => x.Domain is "activity" or "resource");
        Assert.Null(NativeProtectiveFlames.Plan(catalog, events, request,
            new Authority(receive: false) { FlamesBasis = basis, CommittedCast = cast }).Occurrence);
        var before = new NativeEffectTimingObservation("encounter", "observation", 25,
            [new(NativeProtectiveFlames.Deadline, NativeEffectCriterionState.Unsatisfied, "before-end", deadline)]);
        var effectRead = new NativeCombatExecutionRevision("timed-effects", "effects", 5, 5);
        var lightRead = new NativeProtectiveFlamesRead(occurrence, origin, 7, "effects", 5, before,
            [read, effectRead, schedule]);
        owner.FlamesRead = lightRead;
        NativeProtectiveFlamesLightResult Light() => NativeProtectiveFlames.ReadLight(catalog,
            "encounter", occurrence.Timing.Id, "observation", owner);
        Assert.Null(Light().Light);
        owner.CommittedFlames = occurrence;
        owner.FlamesClaims.UnionWith(staged.Envelope.NewReceiptIds);
        Assert.Null(Activate().Occurrence);
        Assert.Equal(staged.Light, Light().Light);
        owner.FlamesRead = lightRead with { Observation = before with { Facts = [] } };
        Assert.Equal("unresolved", Light().Status);
        owner.FlamesRead = lightRead with { Observation = before with { Facts =
            [new(NativeProtectiveFlames.Deadline, NativeEffectCriterionState.Satisfied, "wrong-end",
                deadline with { OccurrenceId = "destination" })] } };
        Assert.Equal("unresolved", Light().Status);
        var due = new NativeEffectCriterionFact(NativeProtectiveFlames.Deadline,
            NativeEffectCriterionState.Satisfied, "actual-next-end", deadline);
        owner.FlamesRead = lightRead with { Observation = before with { Facts = [due] } };
        Assert.Equal("expired", Light().Status);
        Assert.Null(Light().Light);
        // Existing boundary transaction processes the retained exact
        // occurrence at the next End; neither a new scheduler nor a timer.
        var actor = NativeCombatActivityResolution.Initialize("encounter", "actor", NativeActionBudgetExperiment.Independent).State!;
        actor = Advance(actor, "next-start", NativeCombatActivityKind.StartTurn, turn: "next");
        var ready = NativeReadyResolution.Initialize("encounter", "actor").State!;
        var delay = NativeDelayResolution.Initialize("encounter", "actor").State!;
        var command = Command(actor, ready, delay, deadline, "next-end",
            effects: [new(occurrence.Timing, [due])]);
        var expired = Apply(actor, ready, delay, command);
        Assert.Equal("terminate", Assert.Single(expired.Effects!).Timing.Status);
        Reject(actor, ready, delay, command with { Effects = [new(occurrence.Timing, [])] }, "evidence-required");
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var closedEvents = NativeCombatEventResolution.Initialize("encounter").State!;
        var state = new NativeCombatBoundaryExecutionState(actor, ready, delay, closedEvents, magic);
        var boundary = new NativeCombatBoundaryExecutionRequest(catalog.RulesetId, catalog.Fingerprint,
            NativeDelayInitiativeMode.Standard, "schedule", 3, closedEvents.Revision, "effects", 5, magic.Revision, command);
        var plan = NativeCombatBoundaryExecution.Plan(catalog, state, 3, 5, boundary, owner);
        Assert.Equal("ready-for-owner-commit", plan.Status);
        Assert.Equal("terminate", Assert.Single(plan.Boundary!.Effects!).Timing.Status);
        Assert.Contains(new NativeCombatExecutionRevision("timed-effects", "effects", 5, 6), plan.Envelope!.Revisions);
    }

}
