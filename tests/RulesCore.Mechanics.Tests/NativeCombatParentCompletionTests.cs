using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCombatParentCompletionTests
{
    private sealed class Authority : INativeCombatAttackActionCompletionAuthority,
        INativeCombatParentCompletionAuthority, INativeGrantedReactionCommitmentAuthority,
        INativeOffensiveCompletionAuthority, INativeCombatTimedReactionCommitmentAuthority, INativeCombatHealthExecutionAuthority
    {
        public NativeCombatHealthExecutionRequest? ExpectedNestedEffect { get; set; }
        public HashSet<string> EffectClaims { get; } = [];
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedCombatAttackRequest r) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeVerifiedSavingThrowRequest r) => false;
        public bool Authorizes(NativeHealthState h, NativeHealthCommand r) => true;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeVerifiedDamageRequest r) =>
            ExpectedNestedEffect?.Damage?.Damage == r;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicConcentrationDamageEvidence r) => false;
        public bool Authorizes(NativeMagicLifecycleSnapshot s, NativeMagicLifecycleEvent r) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeCombatRecoveryRequest r, NativeHealthResult p) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeHealthState h, NativeMagicLifecycleSnapshot m,
            NativeCombatHealthSettlementRequest r, NativeVerifiedDamagePlan p) => ExpectedNestedEffect?.Damage == r;
        public bool Authorizes(NativeGrappleState s, NativeCombatActivityState a, NativeGrappleCommand r) => false;
        public bool Authorizes(NativePhysicalContestRequest r) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s,
            NativeConditionOccurrenceCommand r, NativeConditionOccurrencePlan p) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s, NativeMagicLifecycleSnapshot m,
            NativeConditionMagicRequest r, NativeConditionOccurrencePlan p) => false;
        public bool Authorizes(NativeCatalogSnapshot c, NativeConditionOccurrenceSnapshot s, NativeMagicLifecycleSnapshot m,
            NativeGrappleState g, IReadOnlyList<NativeCombatActivityState> a, NativeConditionRelationshipRequest r) => false;
        public bool CanReceiveAtomically(NativeCatalogSnapshot c, NativeCombatHealthExecutionState s,
            NativeCombatHealthExecutionRequest r, NativeCombatHealthExecutionPlan p) =>
            Receive && ExpectedNestedEffect == r && p.Envelope!.NewReceiptIds.All(id => !EffectClaims.Contains(id));
        public bool Receive { get; set; } = true;
        public bool GrantAvailable { get; set; } = true;
        public IReadOnlyList<NativeCombatConstituentHistory>? History { get; set; }
        public bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeOffensiveCompletionExecutionRequest request) =>
            History is not null && request.Dispositions is not null && History.SequenceEqual(request.Dispositions);
        public bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, NativeOffensiveCompletionExecutionRequest request,
            NativeOffensiveCompletionExecutionPlan candidate) => Receive;
        public bool Authorizes(NativeEffectTimingOccurrence occurrence, NativeEffectTimingObservation evidence) => true;
        public bool Authorizes(NativeEquipmentTimedUseRequest request) => true;
        public bool AuthorizesReaction(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, long effectRevision, NativeCombatTimedReactionCommitmentRequest request) => true;
        public bool CanReceiveReactionAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
            NativeCombatEventState events, long effectRevision, NativeCombatTimedReactionCommitmentRequest request,
            NativeCombatTimedActivityPlan candidate) => Receive;
        public bool Authorizes(NativeCombatActivityState activity, NativeCombatActivityCommand command) => true;
        public bool Authorizes(NativeCombatEventState events, NativeCombatEventCommand command) => true;
        public bool AuthorizesGrantedReaction(NativeCombatActivityState activity, NativeCombatActivityCommand command) =>
            GrantAvailable && command.GrantedReactionId == "specific-grant" && command.SourceId == "specific-response";
        public bool CanReceiveGrantedReactionAtomically(NativeCombatActivityState activity,
            NativeCombatEventState events, NativeCombatActivityCommand commitment,
            NativeCombatEventCommand checkpoint, NativeCombatCommitmentPlan candidate) => Receive;
        public bool AuthorizesParentCompletion(NativeCombatEventState events,
            NativeCombatParentCompletionRequest request) =>
            History is not null && History.SequenceEqual(request.Constituents);
        public bool CanReceiveParentCompletionAtomically(NativeCombatEventState events,
            NativeCombatParentCompletionRequest request, NativeCombatParentCompletionPlan candidate) => Receive;
        public bool AuthorizesAttackActionCompletion(NativeCombatActivityState activity,
            NativeCombatEventState events, NativeCombatAttackActionCompletionRequest request) =>
            AuthorizesParentCompletion(events, request.History);
        public bool CanReceiveAttackActionCompletionAtomically(NativeCombatActivityState activity,
            NativeCombatEventState events, NativeCombatAttackActionCompletionRequest request,
            NativeCombatAttackActionCompletionPlan candidate) => Receive;
    }

    private static NativeCombatEventCommand Checkpoint(NativeCombatEventState s, string id,
        NativeCombatEventOperation operation, NativeCombatEventOutcome? outcome = null,
        NativeCombatReevaluation? reevaluation = null) =>
        new("command-" + s.Revision, s.Revision, s.EncounterId, operation, id,
            EvidenceId: operation == NativeCombatEventOperation.Open ? null : "evidence-" + s.Revision,
            Outcome: outcome, Reevaluation: reevaluation);

    private static NativeCombatEventState Open(NativeCombatEventState s,
        NativeCombatEventOpening opening, Authority auth) =>
        Advance(s, Checkpoint(s, opening.ActivityId, NativeCombatEventOperation.Open) with { Opening = opening }, auth);

    private static NativeCombatEventState Advance(NativeCombatEventState s, NativeCombatEventCommand cp, Authority auth)
    {
        var plan = NativeCombatEventResolution.Plan(s, cp, auth);
        Assert.Equal("resolved", plan.Status);
        return Assert.IsType<NativeCombatEventState>(plan.State);
    }

    private static NativeCombatEventOpening Opening(string id, string source, string? parent = null) =>
        new(id, "actor", source, NativeCombatEventKind.Activity, "open-" + id,
            ParentId: parent, Timing: parent is null ? null : NativeCombatEventPhase.During);

    private static NativeCombatActivityCommand Activity(NativeCombatActivityState s, string id,
        NativeCombatActivityKind kind, NativeCombatPayment payment, string source = "ordinary") =>
        new(id, s.Revision, s.EncounterId, s.ActorId, s.TurnId, source, kind, payment);

    private static (NativeCombatEventState, NativeCombatEventFrame, string) Close(
        NativeCombatEventState s, string id, Authority auth)
    {
        var cp = Checkpoint(s, id, NativeCombatEventOperation.Close);
        var result = NativeCombatEventResolution.Plan(s, cp, auth);
        Assert.Equal("resolved", result.Status);
        return (Assert.IsType<NativeCombatEventState>(result.State),
            Assert.IsType<NativeCombatEventFrame>(result.ClosedEvent), cp.EvidenceId!);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void OrdinaryPaidSequencePreservesCompletedAndCancelledAttemptsAndUnusedCapacity(string policy)
    {
        var auth = new Authority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = NativeCombatActivityResolution.Plan(a, Activity(a, "start", NativeCombatActivityKind.StartTurn,
            NativeCombatPayment.None) with { TurnId = "turn" }, auth).State!;
        var s = Open(NativeCombatEventResolution.Initialize("encounter").State!, Opening("parent", "ordinary"), auth);
        var pay = Activity(a, "parent", NativeCombatActivityKind.BeginAttackAction, NativeCombatPayment.PrimaryAction)
            with { AttackCapacityGrants = [new("extra-attack", 3)] };
        var begun = NativeCombatCommitmentResolution.Plan(a, s, pay,
            Checkpoint(s, "parent", NativeCombatEventOperation.Provisional), auth, auth);
        Assert.Equal("resolved", begun.Status);
        a = begun.Activity!;
        s = begun.Events!;
        Assert.False(a.PrimaryActionAvailable);

        s = Open(s, Opening("first", "sword", "parent"), auth);
        var paid = NativeCombatCommitmentResolution.Plan(a, s,
            Activity(a, "first", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot, "sword")
                with { AttackSequenceId = "parent" },
            Checkpoint(s, "first", NativeCombatEventOperation.Provisional), auth, auth);
        Assert.Equal("resolved", paid.Status);
        a = paid.Activity!;
        s = Advance(paid.Events!, Checkpoint(paid.Events!, "first", NativeCombatEventOperation.Resolve,
            NativeCombatEventOutcome.Completed), auth);
        var (afterFirst, first, firstClosure) = Close(s, "first", auth);
        s = Advance(afterFirst, Checkpoint(afterFirst, "parent", NativeCombatEventOperation.Reevaluate,
            reevaluation: NativeCombatReevaluation.Modify), auth);

        // Ordinary selection is flexible; a different eligible source is
        // allowed. This child is cancelled before its own slot commitment.
        s = Open(s, Opening("second", "bow", "parent"), auth);
        s = Advance(s, Checkpoint(s, "second", NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Cancelled), auth);
        var (afterSecond, second, secondClosure) = Close(s, "second", auth);
        s = Advance(afterSecond, Checkpoint(afterSecond, "parent", NativeCombatEventOperation.Reevaluate,
            reevaluation: NativeCombatReevaluation.Continue), auth);
        Assert.Equal(2, Assert.Single(a.AttackSequences).Remaining);
        var histories = new NativeCombatConstituentHistory[] {
            new(["slot-1"], NativeCombatConstituentDisposition.Completed, first.ResolutionEvidenceId!,
                "first", first, firstClosure),
            new(["slot-2"], NativeCombatConstituentDisposition.Cancelled, second.ResolutionEvidenceId!,
                ClosedEvent: second, ClosureReceiptId: secondClosure),
            new(["slot-3"], NativeCombatConstituentDisposition.Unused, "unused-3")
        };
        auth.History = histories;
        var history = new NativeCombatParentCompletionRequest("actor", "ordinary", ["slot-1", "slot-2", "slot-3"],
            histories, Checkpoint(s, "parent", NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed));
        var request = new NativeCombatAttackActionCompletionRequest(a.Revision, history);

        var omitted = NativeCombatAttackActionCompletion.Plan(a, s,
            request with { History = history with { Constituents = histories.Take(2).ToArray() } }, auth);
        Assert.Equal("invalid-input", omitted.Status);
        Assert.Null(omitted.Activity);
        var aliased = NativeCombatAttackActionCompletion.Plan(a, s,
            request with { History = history with { Constituents = [histories[0], histories[1],
                histories[2] with { DispositionReceiptId = firstClosure }] } }, auth);
        Assert.Equal("invalid-input", aliased.Status);
        Assert.Null(aliased.Events);
        Assert.Equal("invalid-input", NativeCombatAttackActionCompletion.Plan(a, s, request with
        { History = history with { Checkpoint = history.Checkpoint with { EvidenceId = first.ResolutionEvidenceId } } }, auth).Status);
        Assert.Equal("stale-revision", NativeCombatAttackActionCompletion.Plan(a, s,
            request with { ExpectedActivityRevision = a.Revision - 1 }, auth).Status);
        auth.Receive = false;
        var refused = NativeCombatAttackActionCompletion.Plan(a, s, request, auth);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Activity);
        Assert.Null(refused.Events);
        Assert.Null(refused.ReceiptIds);
        auth.Receive = true;
        var resolved = NativeCombatAttackActionCompletion.Plan(a, s, request, auth);
        Assert.Equal("ready-for-owner-commit", resolved.Status);
        var next = resolved.Activity!;
        Assert.True(Assert.Single(next.AttackSequences).Resolved);
        Assert.Equal(2, Assert.Single(next.AttackSequences).Remaining);
        Assert.Equal(a.Budget, next.Budget);
        Assert.False(next.PrimaryActionAvailable);
        Assert.Equal("unavailable", NativeCombatActivityResolution.Plan(next,
            Activity(next, "late", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.AttackSlot)
                with { AttackSequenceId = "parent" }, auth).Status);
        Assert.Equal("stale-revision", NativeCombatAttackActionCompletion.Plan(next, resolved.Events!, request, auth).Status);
        var close = NativeCombatAttackActionCompletion.Plan(next, resolved.Events!, new(next.Revision,
            history with { Checkpoint = Checkpoint(resolved.Events!, "parent", NativeCombatEventOperation.Close) }), auth);
        Assert.Equal("ready-for-owner-commit", close.Status);
        Assert.Same(next, close.Activity);
        Assert.Empty(close.Events!.Stack);
        Assert.Equal(NativeCombatEventOutcome.Completed, close.ClosedEvent!.Outcome);
    }

    [Theory]
    [InlineData(NativeCombatReevaluation.Delay, NativeCombatEventOutcome.Delayed, NativeCombatConstituentDisposition.Delayed)]
    [InlineData(NativeCombatReevaluation.Fail, NativeCombatEventOutcome.Failed, NativeCombatConstituentDisposition.Failed)]
    [InlineData(NativeCombatReevaluation.Cancel, NativeCombatEventOutcome.Cancelled, NativeCombatConstituentDisposition.IneligibleAfterCommitment)]
    public void ParentCanSettleActualInterruptedChildWithoutConvertingItToMiss(
        NativeCombatReevaluation reevaluation, NativeCombatEventOutcome outcome, NativeCombatConstituentDisposition disposition)
    {
        var auth = new Authority();
        var s = Open(NativeCombatEventResolution.Initialize("encounter").State!, Opening("parent", "source"), auth);
        s = Advance(s, Checkpoint(s, "parent", NativeCombatEventOperation.Provisional), auth);
        s = Open(s, Opening("child", "source", "parent"), auth);
        s = Advance(s, Checkpoint(s, "child", NativeCombatEventOperation.Provisional), auth);
        var reaction = new NativeCombatEventOpening("interrupt", "other", "reaction",
            NativeCombatEventKind.Reaction, "interrupt-opening", NativeCombatTriggerKind.Event,
            "child", NativeCombatEventPhase.During, "trigger", "ordinary-payment");
        s = Open(s, reaction, auth);
        s = Advance(s, Checkpoint(s, "interrupt", NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed), auth);
        var (afterReaction, _, _) = Close(s, "interrupt", auth);
        s = Advance(afterReaction, Checkpoint(afterReaction, "child", NativeCombatEventOperation.Reevaluate,
            reevaluation: reevaluation), auth);
        var (afterChild, child, closure) = Close(s, "child", auth);
        var histories = new NativeCombatConstituentHistory[] {
            new(["opportunity"], disposition, child.ResolutionEvidenceId!, "child", child, closure),
            new(["remaining"], NativeCombatConstituentDisposition.Unused, "actual-unused")
        };
        auth.History = histories;
        var request = new NativeCombatParentCompletionRequest("actor", "source", ["opportunity", "remaining"],
            histories, Checkpoint(afterChild, "parent", NativeCombatEventOperation.Reevaluate, reevaluation: reevaluation));
        var result = NativeCombatParentCompletion.Plan(afterChild, request, auth);
        Assert.Equal("ready-for-owner-commit", result.Status);
        Assert.Equal(outcome, result.Events!.Stack[^1].Outcome);
        Assert.Null(result.ClosedEvent);
        var final = NativeCombatParentCompletion.Plan(result.Events, request with {
            Checkpoint = Checkpoint(result.Events, "parent", NativeCombatEventOperation.Close) }, auth);
        Assert.Equal("ready-for-owner-commit", final.Status);
        Assert.Equal(outcome, final.ClosedEvent!.Outcome);
        Assert.Empty(final.Events!.Stack);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void AdditionalReactionUsesExactIndependentGrantAndDoesNotRefreshOrdinaryBudget(string policy)
    {
        var auth = new Authority();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var s = Open(NativeCombatEventResolution.Initialize("encounter").State!, Opening("trigger-parent", "trigger"), auth);
        var ordinary = new NativeCombatEventOpening("ordinary-reaction", "actor", "ordinary",
            NativeCombatEventKind.Reaction, "ordinary-opening", NativeCombatTriggerKind.Event,
            "trigger-parent", NativeCombatEventPhase.Before, "trigger-evidence", "ordinary-payment");
        var paid = NativeCombatCommitmentResolution.Plan(a, s,
            Activity(a, ordinary.ActivityId, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction),
            Checkpoint(s, ordinary.ActivityId, NativeCombatEventOperation.Open) with { Opening = ordinary }, auth, auth);
        Assert.Equal("resolved", paid.Status);
        a = paid.Activity!;
        s = paid.Events!;
        Assert.False(a.Budget.ReactionAvailable);
        var extra = new NativeCombatEventOpening("extra-reaction", "actor", "specific-response",
            NativeCombatEventKind.Reaction, "extra-opening", NativeCombatTriggerKind.Event,
            ordinary.ActivityId, NativeCombatEventPhase.Before, "extra-trigger", "specific-grant");
        var pay = Activity(a, extra.ActivityId, NativeCombatActivityKind.Reaction,
            NativeCombatPayment.GrantedReaction, "specific-response") with { GrantedReactionId = "specific-grant" };
        var cp = Checkpoint(s, extra.ActivityId, NativeCombatEventOperation.Open) with { Opening = extra };
        Assert.Equal("invalid-input", NativeCombatCommitmentResolution.Plan(a, s, pay,
            cp with { Opening = extra with { ResourceAuthorizationId = "different-grant" } }, auth, auth).Status);
        auth.Receive = false;
        var refused = NativeCombatCommitmentResolution.Plan(a, s, pay, cp, auth, auth);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Activity);
        Assert.Null(refused.Events);
        Assert.Null(refused.ConsumedGrantedReactionId);
        auth.Receive = true;
        var accepted = NativeCombatCommitmentResolution.Plan(a, s, pay, cp, auth, auth);
        Assert.Equal("resolved", accepted.Status);
        Assert.Equal("specific-grant", accepted.ConsumedGrantedReactionId);
        Assert.Equal(a.Budget, accepted.Activity!.Budget);
        // Simulate the actual external owner consuming the verified grant.
        auth.GrantAvailable = false;
        Assert.Equal("unauthorized", NativeCombatCommitmentResolution.Plan(a, s, pay, cp, auth, auth).Status);
        var resolved = Advance(accepted.Events!, Checkpoint(accepted.Events!, extra.ActivityId,
            NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed), auth);
        var (closed, _, _) = Close(resolved, extra.ActivityId, auth);
        Assert.True(closed.Stack[^1].NeedsReevaluation);
        Assert.Equal(a.Budget, accepted.Activity.Budget);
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

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void PaidOffensiveParentCancellationPreservesActualGrantAndBlocksUnissuedTarget(string policy)
    {
        var auth = new Authority();
        var catalog = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        a = NativeCombatActivityResolution.Plan(a, Activity(a, "start", NativeCombatActivityKind.StartTurn,
            NativeCombatPayment.None) with { TurnId = "turn" }, auth).State!;
        var s = Open(NativeCombatEventResolution.Initialize("encounter").State!, Opening("parent", "source"), auth);
        var begun = NativeCombatCommitmentResolution.Plan(a, s,
            Activity(a, "parent", NativeCombatActivityKind.FullTurnAction, NativeCombatPayment.PrimaryAction, "source")
                with { OffensiveDeclaration = new(NativeOffensiveFullTurnKind.WhirlwindAttack, ["target-a", "target-b"]) },
            Checkpoint(s, "parent", NativeCombatEventOperation.Provisional), auth, auth);
        Assert.Equal("resolved", begun.Status);
        a = begun.Activity!;
        s = Open(begun.Events!, Opening("child", "source", "parent"), auth);
        var attempted = NativeCombatCommitmentResolution.Plan(a, s,
            Activity(a, "child", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.None, "source")
                with { OffensiveProcedureId = "parent", OffensiveTargetId = "target-a" },
            Checkpoint(s, "child", NativeCombatEventOperation.Provisional), auth, auth);
        Assert.Equal("resolved", attempted.Status);
        a = attempted.Activity!;
        s = Advance(attempted.Events!, Checkpoint(attempted.Events!, "child", NativeCombatEventOperation.Resolve,
            NativeCombatEventOutcome.Completed), auth);
        var (interrupted, child, closure) = Close(s, "child", auth);
        var history = new NativeCombatConstituentHistory[] {
            new(["target-a"], NativeCombatConstituentDisposition.Completed, child.ResolutionEvidenceId!,
                "child", child, closure),
            new(["target-b"], NativeCombatConstituentDisposition.Unused, "unused-target-b")
        };
        auth.History = history;
        var request = new NativeOffensiveCompletionExecutionRequest(catalog.RulesetId, catalog.Fingerprint,
            a.Revision, "parent", [new(attempted.OffensiveAttack!, child, closure)],
            Checkpoint(interrupted, "parent", NativeCombatEventOperation.Reevaluate,
                reevaluation: NativeCombatReevaluation.Cancel), history);
        Assert.Equal("invalid-input", NativeOffensiveExecution.PlanCompletion(catalog, a, interrupted,
            request with { Dispositions = history.Take(1).ToArray() }, auth).Status);
        auth.Receive = false;
        var refused = NativeOffensiveExecution.PlanCompletion(catalog, a, interrupted, request, auth);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Activity);
        Assert.Null(refused.Events);
        auth.Receive = true;
        var result = NativeOffensiveExecution.PlanCompletion(catalog, a, interrupted, request, auth);
        Assert.Equal("ready-for-owner-commit", result.Status);
        var next = result.Activity!;
        Assert.True(next.OffensiveFullTurn!.Resolved);
        Assert.False(next.PrimaryActionAvailable);
        Assert.Equal(a.Budget, next.Budget);
        Assert.Equal("unavailable", NativeCombatActivityResolution.Plan(next,
            Activity(next, "late", NativeCombatActivityKind.IndividualAttack, NativeCombatPayment.None, "source")
                with { OffensiveProcedureId = "parent", OffensiveTargetId = "target-b" }, auth).Status);
        var closed = NativeOffensiveExecution.PlanCompletion(catalog, next, result.Events!,
            request with { ExpectedActorRevision = next.Revision, Checkpoint = Checkpoint(result.Events!, "parent",
                NativeCombatEventOperation.Close) }, auth);
        Assert.Equal("ready-for-owner-commit", closed.Status);
        Assert.Empty(closed.Events!.Stack);
        Assert.Equal(NativeCombatEventOutcome.Cancelled, closed.ClosedEvent!.Outcome);
    }

    [Theory]
    [InlineData(NativeActionBudgetExperiment.Independent)]
    [InlineData(NativeActionBudgetExperiment.SharedEndTurn)]
    public void SharedTimedReactionReceivesOrdinaryAndIndependentlyGrantedPayment(string policy)
    {
        var auth = new Authority();
        var catalog = Catalog();
        var a = NativeCombatActivityResolution.Initialize("encounter", "actor", policy).State!;
        var s = Open(NativeCombatEventResolution.Initialize("encounter").State!, Opening("trigger", "source"), auth);
        var scope = new NativeCombatTimedActivityScope(catalog.RulesetId, catalog.Fingerprint, "effects", 4, []);
        var ordinary = new NativeCombatEventOpening("ordinary", "actor", "ordinary",
            NativeCombatEventKind.Reaction, "ordinary-opening", NativeCombatTriggerKind.Event,
            "trigger", NativeCombatEventPhase.Before, "trigger-evidence", "ordinary-payment");
        var pay = Activity(a, ordinary.ActivityId, NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction);
        var cp = Checkpoint(s, ordinary.ActivityId, NativeCombatEventOperation.Open) with { Opening = ordinary };
        var request = new NativeCombatTimedReactionCommitmentRequest(scope, pay, cp);
        Assert.Equal("duplicate-event", NativeCombatTimedActivity.PlanReaction(catalog, a, s, 4,
            request with { Checkpoint = cp with { CommandId = "open-trigger" } }, auth).Status);
        Assert.Equal("stale-revision", NativeCombatTimedActivity.PlanReaction(catalog, a, s, 5, request, auth).Status);
        auth.Receive = false;
        var refused = NativeCombatTimedActivity.PlanReaction(catalog, a, s, 4, request, auth);
        Assert.Equal("owner-transaction-unavailable", refused.Status);
        Assert.Null(refused.Envelope);
        Assert.Null(refused.Activity);
        auth.Receive = true;
        var paid = NativeCombatTimedActivity.PlanReaction(catalog, a, s, 4, request, auth);
        Assert.Equal("ready-for-owner-commit", paid.Status);
        Assert.False(paid.Activity!.Budget.ReactionAvailable);
        Assert.Empty(paid.Effects!.ConsumedOccurrenceIds!);
        a = paid.Activity;
        s = paid.Events!;
        var extra = new NativeCombatEventOpening("extra", "actor", "specific-response",
            NativeCombatEventKind.Reaction, "extra-opening", NativeCombatTriggerKind.Event,
            ordinary.ActivityId, NativeCombatEventPhase.Before, "extra-trigger", "specific-grant");
        var granted = Activity(a, extra.ActivityId, NativeCombatActivityKind.Reaction, NativeCombatPayment.GrantedReaction,
            "specific-response") with { GrantedReactionId = "specific-grant" };
        var extraRequest = new NativeCombatTimedReactionCommitmentRequest(scope, granted,
            Checkpoint(s, extra.ActivityId, NativeCombatEventOperation.Open) with { Opening = extra });
        var next = NativeCombatTimedActivity.PlanReaction(catalog, a, s, 4, extraRequest, auth);
        Assert.Equal("ready-for-owner-commit", next.Status);
        Assert.Equal("specific-grant", next.ConsumedGrantedReactionId);
        Assert.Equal(a.Budget, next.Activity!.Budget);
        Assert.Equal(new[] { "extra", extraRequest.Checkpoint.CommandId }, next.Envelope!.NewReceiptIds);
        auth.GrantAvailable = false;
        Assert.Equal("unauthorized", NativeCombatTimedActivity.PlanReaction(catalog, a, s, 4, extraRequest, auth).Status);
        a = next.Activity!;
        s = next.Events!;
        s = Advance(s, Checkpoint(s, "extra", NativeCombatEventOperation.Provisional), auth);
        // The additional Reaction's actual source effect is received before
        // the outer Reaction reevaluates. The fixture owner supplies this
        // exact effect; this does not author a generic damaging Reaction.
        s = Open(s, Opening("extra-effect", "specific-response", "extra"), auth);
        var target = NativeCombatActivityResolution.Initialize("encounter", "recipient", policy).State!;
        var health = new NativeHealthState("recipient-health", 5, 30, 20, null, false, false, []);
        var magic = new NativeMagicLifecycleSnapshot(catalog.RulesetId, catalog.Fingerprint, "magic", 2, 1, [], [], []);
        var conditions = new NativeConditionOccurrenceSnapshot("encounter", catalog.RulesetId, catalog.Fingerprint, 0, []);
        var holds = NativeGrappleResolution.Initialize("encounter");
        var current = new NativeCombatHealthExecutionState(health, magic, conditions, holds, s, [a, target]);
        var nested = new NativeCombatHealthExecutionRequest(
            Checkpoint(s, "extra-effect", NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed),
            magic.ScopeId, magic.Revision, conditions.Revision, holds.Revision,
            Damage: new(new("encounter", "extra-effect", "specific-response", "recipient", health.OwnerId, health.Revision,
                catalog.RulesetId, catalog.Fingerprint, NativeDamageOriginKind.Other, 5), magic.ScopeId, magic.Revision, []));
        auth.ExpectedNestedEffect = nested;
        auth.Receive = false;
        var refusedEffect = NativeCombatHealthExecution.Plan(catalog, current, nested, auth);
        Assert.Equal("owner-transaction-unavailable", refusedEffect.Status);
        Assert.Null(refusedEffect.Health);
        Assert.Null(refusedEffect.Envelope);
        auth.Receive = true;
        var received = NativeCombatHealthExecution.Plan(catalog, current, nested, auth);
        Assert.True(received.Status == "ready-for-owner-commit", received.Status + ": " + received.Reason);
        Assert.Equal(15, received.Health!.CurrentHitPoints);
        Assert.Equal(a.Revision, received.Envelope!.Revisions.Single(x => x.Domain == "activity" && x.OwnerId == a.ActorId).CandidateRevision);
        // Separate child effect and terminal checkpoint receipts must
        // never alias either of the two retained Reaction payments.
        Assert.DoesNotContain("extra", received.Envelope.NewReceiptIds);
        Assert.DoesNotContain("ordinary", received.Envelope.NewReceiptIds);
        Assert.DoesNotContain(next.Envelope!.NewReceiptIds[1], received.Envelope.NewReceiptIds);
        auth.EffectClaims.UnionWith(received.Envelope.NewReceiptIds);
        Assert.Equal("owner-transaction-unavailable", NativeCombatHealthExecution.Plan(catalog, current, nested, auth).Status);
        s = received.Events!;
        var (afterEffect, effectTerminal, effectClosure) = Close(s, "extra-effect", auth);
        Assert.Equal(NativeCombatEventOutcome.Completed, effectTerminal.Outcome);
        Assert.NotEqual(effectTerminal.ResolutionEvidenceId, effectClosure);
        Assert.True(afterEffect.Stack[^1].NeedsReevaluation);
        s = Advance(afterEffect, Checkpoint(afterEffect, "extra", NativeCombatEventOperation.Reevaluate,
            reevaluation: NativeCombatReevaluation.Continue), auth);
        s = Advance(s, Checkpoint(s, "extra", NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed), auth);
        var (afterExtra, extraTerminal, extraClosure) = Close(s, "extra", auth);
        Assert.NotNull(extraTerminal.ProvisionalEvidenceId);
        Assert.NotEqual(extraTerminal.ResolutionEvidenceId, extraClosure);
        Assert.True(afterExtra.Stack[^1].NeedsReevaluation);
        // Verify cancellation of the outer Reaction after the received
        // inner effect, separately from the authorized continuation path.
        var cancelled = Advance(afterExtra, Checkpoint(afterExtra, "ordinary", NativeCombatEventOperation.Reevaluate,
            reevaluation: NativeCombatReevaluation.Cancel), auth);
        var (afterCancellation, cancelledOuter, _) = Close(cancelled, "ordinary", auth);
        Assert.Equal(NativeCombatEventOutcome.Cancelled, cancelledOuter.Outcome);
        Assert.True(afterCancellation.Stack[^1].NeedsReevaluation);
        Assert.Equal(15, received.Health.CurrentHitPoints);
        Assert.False(a.Budget.ReactionAvailable);
        s = Advance(afterExtra, Checkpoint(afterExtra, "ordinary", NativeCombatEventOperation.Reevaluate,
            reevaluation: NativeCombatReevaluation.Continue), auth);
        s = Advance(s, Checkpoint(s, "ordinary", NativeCombatEventOperation.Provisional), auth);
        s = Advance(s, Checkpoint(s, "ordinary", NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed), auth);
        var (afterOrdinary, ordinaryTerminal, ordinaryClosure) = Close(s, "ordinary", auth);
        Assert.NotEqual(ordinaryTerminal.ResolutionEvidenceId, ordinaryClosure);
        Assert.True(afterOrdinary.Stack[^1].NeedsReevaluation);
        s = Advance(afterOrdinary, Checkpoint(afterOrdinary, "trigger", NativeCombatEventOperation.Reevaluate,
            reevaluation: NativeCombatReevaluation.Continue), auth);
        s = Advance(s, Checkpoint(s, "trigger", NativeCombatEventOperation.Provisional), auth);
        s = Advance(s, Checkpoint(s, "trigger", NativeCombatEventOperation.Resolve, NativeCombatEventOutcome.Completed), auth);
        var (finished, triggerTerminal, _) = Close(s, "trigger", auth);
        Assert.Equal(NativeCombatEventOutcome.Completed, triggerTerminal.Outcome);
        Assert.Empty(finished.Stack);
        Assert.False(a.Budget.ReactionAvailable);
        Assert.Equal(paid.Activity.Budget, a.Budget);
        Assert.Equal(15, received.Health.CurrentHitPoints);
        Assert.Contains(nested.Checkpoint.CommandId, auth.EffectClaims);
    }
}
