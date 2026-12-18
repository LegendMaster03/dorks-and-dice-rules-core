namespace RulesCore.Mechanics;

[Flags]
public enum NativeCombatTurnActivity
{
    None = 0, Action = 1, BonusAction = 2, Reaction = 4, Movement = 8,
    ObjectInteraction = 16, FreeActivity = 32,
    All = Action | BonusAction | Reaction | Movement | ObjectInteraction | FreeActivity
}

public enum NativeCombatActivityKind
{
    StartTurn, EndTurn, Action, BonusActivity, Reaction, BeginAttackAction,
    IndividualAttack, ReplaceAttack, FullTurnAction, Move, Dash, ObjectInteraction, FreeActivity, Disengage,
    PartialDefense, TotalDefense, ExpireDefense, ExpireChargeExposure, LegendaryAction
}

public enum NativeCombatPayment
{
    None, PrimaryAction, BonusAction, Reaction, AttackSlot, ObjectInteraction, GrantedAction, GrantedReaction, LegendaryAction
}

/// <summary>Remaining records unspent opportunities, not fabricated attacks.
/// Resolved prevents allocating an opportunity after parent resolution.
/// InitialCapacity is absent only on older owner snapshots; their original
/// paid declaration must be loaded by the owner at completion.</summary>
public sealed record NativeCombatAttackSequence(string Id, int Remaining, bool Attempted = false,
    int? InitialCapacity = null, bool Resolved = false);

public enum NativeDefensePostureMode { Partial, Total }
public sealed record NativeDefensePosture(string Id, string SourceId, NativeDefensePostureMode Mode,
    NativeEffectBoundary Deadline);

/// <summary>A verified applicable Extra Attack occurrence. An ordinary grant
/// supplies total capacity; an explicitly cumulative grant supplies its
/// authored additional attack count, not another total.</summary>
public sealed record NativeCombatAttackCapacityGrant(string OccurrenceId, int Count, bool Cumulative = false);

public sealed record NativeCombatAttackCapacityResult(string Status, int? Capacity = null, string? Reason = null);

/// <summary>One combatant, one encounter policy. The owning host stores this
/// snapshot and the event receipts, not Rules Core.</summary>
public sealed record NativeCombatActivityState(string EncounterId, string ActorId, long Revision,
    NativeActionBudgetState Budget, string? TurnId, bool PrimaryActionAvailable,
    bool ObjectInteractionAvailable, decimal MovementSpent, int DashCount,
    NativeCombatTurnActivity Activities, NativeCombatTurnActivity? FullTurnAllowed,
    IReadOnlyList<NativeCombatAttackSequence> AttackSequences, bool Disengaged = false,
    NativeDefensePosture? DefensePosture = null, bool AttackAttemptedThisTurn = false,
    NativeOffensiveFullTurnOccurrence? OffensiveFullTurn = null, NativeChargeExposure? ChargeExposure = null,
    NativeLegendaryActionPool? LegendaryActions = null);

/// <summary>Exact authorized activity and payment, not a client entitlement.
/// AttackCapacityGrants are the verified applicable occurrences for this
/// Attack Action; the resolver composes ordinary and cumulative grants. MovementLimit
/// is the current effective ceiling (including applicable Dash credits);
/// MovementCost is movement expenditure, not necessarily distance traveled.
/// A granted Action requires an independently tracked, atomically consumed grant.
/// A None-paid individual attack requires its own exact source authorization.
/// Exact ordinary opportunity IDs on an AttackSlot replacement identify one
/// or two currently eligible, unspent opportunities in that Attack Action.
/// The authority verifies their source, membership and non-replay; the
/// activity state only owns the existing remaining capacity.
/// </summary>
public sealed record NativeCombatActivityCommand(string EventId, long ExpectedRevision,
    string EncounterId, string ActorId, string? TurnId, string SourceId,
    NativeCombatActivityKind Kind, NativeCombatPayment Payment = NativeCombatPayment.None,
    string? AttackSequenceId = null, IReadOnlyList<NativeCombatAttackCapacityGrant>? AttackCapacityGrants = null,
    decimal MovementCost = 0, decimal MovementLimit = 0,
    string? GrantedActionId = null,
    NativeCombatTurnActivity FullTurnAllowed =
        NativeCombatTurnActivity.ObjectInteraction | NativeCombatTurnActivity.FreeActivity,
    NativeEffectBoundary? DefenseDeadline = null, string? DefenseAttackSequenceId = null,
    NativeOffensiveFullTurnDeclaration? OffensiveDeclaration = null,
    string? OffensiveProcedureId = null, string? OffensiveTargetId = null,
    NativeChargeApproach? ChargeApproach = null, NativeEffectBoundary? ChargeExposureDeadline = null,
    IReadOnlyList<string>? AttackOpportunityIds = null, string? GrantedReactionId = null,
    NativeLegendaryActionSpend? LegendarySpend = null);

public interface INativeCombatActivityAuthority
{
    /// <summary>Verify actor, current snapshot and policy, event identity and
    /// non-replay, source occurrence, eligibility, timing/trigger, restrictions,
    /// capacity and movement facts, and all additional grants/costs.
    /// The host commits the replacement, receipts and associated effects or
    /// resource changes together using compare-and-swap. No public authority.</summary>
    bool Authorizes(NativeCombatActivityState state, NativeCombatActivityCommand command);
}

/// <summary>Additional Reaction grants are independently owned. An ordinary
/// activity authority alone may not authorize this new payment path.
/// Verify the exact existing source, grant occurrence, scope, remaining
/// uses and applicable restrictions. The owner consumes that grant once
/// together with the activity and event receipts; no ordinary budget refresh.</summary>
public interface INativeGrantedReactionActivityAuthority : INativeCombatActivityAuthority
{
    bool AuthorizesGrantedReaction(NativeCombatActivityState state, NativeCombatActivityCommand command);
}

public sealed record NativeCombatActivityPlan(string Status,
    NativeCombatActivityState? State = null, string? Reason = null,
    NativeOffensiveAttackGrant? OffensiveAttack = null, string? ConsumedGrantedReactionId = null,
    IReadOnlyList<NativeCombatExecutionRevision>? AttackCapacityReadRevisions = null);

/// <summary>Bounded resource settlement for verified activities. Does not
/// generate permissions, order initiative, resolve effects, or decide refunds.</summary>
public static class NativeCombatActivityResolution
{
    private const int Bound = 1_000_000;
    private const int MaxSequences = 100;
    private const NativeCombatTurnActivity DefaultFullTurnAllowed =
        NativeCombatTurnActivity.ObjectInteraction | NativeCombatTurnActivity.FreeActivity;

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256;
    private static bool FlagsValid(NativeCombatTurnActivity value) =>
        (value & ~NativeCombatTurnActivity.All) == 0;
    private static NativeCombatActivityPlan Fail(string status, string reason) => new(status, Reason: reason);

    // Initialization is a candidate only; the host verifies encounter creation,
    // identity, and the same selected policy for every combatant.
    public static NativeCombatActivityPlan Initialize(string encounterId, string actorId, string policyId,
        int? legendaryActionCapacity = null)
    {
        if (!Id(encounterId) || !Id(actorId))
            return Fail("invalid-input", "Encounter and combatant identity are required.");
        if (legendaryActionCapacity is <= 0 or > Bound)
            return Fail("invalid-input", "A verified Legendary Action capacity must be positive and supported.");
        var budget = NativeActionBudgetExperiment.Resolve(policyId, NativeActionBudgetExperiment.Initialize);
        if (budget.State is not { } initial || budget.Status != "resolved")
            return Fail(budget.Status, budget.Reason ?? "Invalid resource policy.");
        return new("resolved", new(encounterId, actorId, 0, initial, null, false, false,
            0, 0, NativeCombatTurnActivity.None, null, Array.Empty<NativeCombatAttackSequence>(),
            LegendaryActions: legendaryActionCapacity is int capacity ? new(capacity, capacity) : null));
    }

    /// <summary>Compose already verified applicable grants, never infer
    /// entitlement from BAB, level or the presence of a source ID.</summary>
    public static NativeCombatAttackCapacityResult ResolveAttackCapacity(
        IReadOnlyList<NativeCombatAttackCapacityGrant>? grants)
    {
        if ((grants?.Count ?? 0) > Bound)
            return new("invalid-input", Reason: "Too many attack capacity grants.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var highest = 1;
        long additional = 0;
        foreach (var grant in grants ?? Array.Empty<NativeCombatAttackCapacityGrant>())
        {
            if (grant is null || !Id(grant.OccurrenceId) || grant.Count is < 1 or > Bound ||
                !seen.Add(grant.OccurrenceId))
                return new("invalid-input", Reason: "Each capacity grant needs a distinct verified occurrence and positive count.");
            if (grant.Cumulative)
                additional += grant.Count;
            else
                highest = Math.Max(highest, grant.Count);
        }
        var total = highest + additional;
        return total > Bound
            ? new("invalid-input", Reason: "Attack Action capacity exceeds the supported range.")
            : new("resolved", (int)total);
    }

    internal static bool ValidPosture(NativeDefensePosture? p, string actorId) => p is null ||
        Id(p.Id) && Id(p.SourceId) && Enum.IsDefined(p.Mode) && p.Deadline is not null &&
        p.Deadline.ActorId == actorId && Id(p.Deadline.OccurrenceId) && p.Deadline.Phase == NativeEffectBoundaryPhase.Start;

    internal static bool Valid(NativeCombatActivityState s) =>
        Id(s.EncounterId) && Id(s.ActorId) && s.Revision >= 0 && s.Revision < long.MaxValue &&
        ValidLegendaryPool(s.LegendaryActions, s.ActorId) &&
        s.Budget is not null &&
        (s.Budget.PolicyId is NativeActionBudgetExperiment.Independent or NativeActionBudgetExperiment.SharedEndTurn) &&
        (s.Budget.PolicyId != NativeActionBudgetExperiment.SharedEndTurn ||
            s.Budget.BonusActionAvailable == s.Budget.ReactionAvailable) &&
        s.MovementSpent is >= 0 and <= Bound && s.DashCount is >= 0 and <= Bound &&
        ValidPosture(s.DefensePosture, s.ActorId) &&
        NativeOffensiveFullTurn.ValidOccurrence(s.OffensiveFullTurn, s.ActorId) &&
        NativeOffensiveFullTurn.ValidExposure(s.ChargeExposure, s.ActorId) &&
        (s.OffensiveFullTurn is null || s.Budget.OnTurn && s.FullTurnAllowed is not null &&
            !s.PrimaryActionAvailable && s.AttackSequences is { Count: 0 }) && FlagsValid(s.Activities) && (s.FullTurnAllowed is null || FlagsValid(s.FullTurnAllowed.Value)) &&
        s.AttackSequences is not null && s.AttackSequences.Count <= MaxSequences &&
        s.AttackSequences.All(x => x is not null && Id(x.Id) && x.Remaining is >= 0 and <= Bound &&
            (x.InitialCapacity is null || x.InitialCapacity is >= 1 and <= Bound &&
                x.InitialCapacity >= x.Remaining && x.Attempted == (x.InitialCapacity > x.Remaining))) &&
        s.AttackSequences.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() == s.AttackSequences.Count &&
        (s.Budget.OnTurn ? Id(s.TurnId) :
            s.TurnId is null && !s.PrimaryActionAvailable && !s.ObjectInteractionAvailable &&
            s.MovementSpent == 0 && s.DashCount == 0 && s.Activities == NativeCombatTurnActivity.None &&
            s.FullTurnAllowed is null && s.AttackSequences.Count == 0 && !s.Disengaged && !s.AttackAttemptedThisTurn);

    private static bool ValidLegendaryWindow(NativeEffectBoundary? boundary, string actorId) =>
        boundary is { Phase: NativeEffectBoundaryPhase.End } && Id(boundary.ActorId) &&
        boundary.ActorId != actorId && Id(boundary.OccurrenceId);

    private static bool ValidLegendaryPool(NativeLegendaryActionPool? pool, string actorId) =>
        pool is null || pool.Capacity is > 0 and <= Bound && pool.Remaining >= 0 &&
        pool.Remaining <= pool.Capacity &&
        (pool.LastUsedWindow is null || ValidLegendaryWindow(pool.LastUsedWindow, actorId));

    public static NativeCombatActivityPlan Plan(NativeCombatActivityState state,
        NativeCombatActivityCommand command, INativeCombatActivityAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        var c = command;
        if (!Valid(state) || !Id(c.EventId) || !Id(c.SourceId) ||
            c.EncounterId != state.EncounterId || c.ActorId != state.ActorId ||
            !Enum.IsDefined(c.Kind) || !Enum.IsDefined(c.Payment) ||
            !FlagsValid(c.FullTurnAllowed) ||
            (c.Kind != NativeCombatActivityKind.FullTurnAction && c.FullTurnAllowed != DefaultFullTurnAllowed) ||
            (c.Kind != NativeCombatActivityKind.BeginAttackAction && c.AttackCapacityGrants is not null) ||
            (c.OffensiveDeclaration is not null && (c.Kind != NativeCombatActivityKind.FullTurnAction ||
                !NativeOffensiveFullTurn.ValidDeclaration(c.OffensiveDeclaration, c.ActorId) || c.FullTurnAllowed != DefaultFullTurnAllowed)) ||
            (c.OffensiveProcedureId is not null && (!Id(c.OffensiveProcedureId) ||
                c.Kind is not (NativeCombatActivityKind.IndividualAttack or NativeCombatActivityKind.Move))) ||
            (c.OffensiveTargetId is not null && (!Id(c.OffensiveTargetId) || c.Kind != NativeCombatActivityKind.IndividualAttack || c.OffensiveProcedureId is null)) ||
            (c.ChargeApproach is not null && (c.Kind != NativeCombatActivityKind.Move || c.OffensiveProcedureId is null)) ||
            (c.Kind == NativeCombatActivityKind.ExpireChargeExposure
                ? !NativeOffensiveFullTurn.DeadlineValid(c.ChargeExposureDeadline, c.ActorId) : c.ChargeExposureDeadline is not null) ||
            (c.Kind is NativeCombatActivityKind.PartialDefense or NativeCombatActivityKind.TotalDefense or NativeCombatActivityKind.ExpireDefense
                ? c.DefenseDeadline is null || c.DefenseDeadline.ActorId != c.ActorId ||
                    !Id(c.DefenseDeadline.OccurrenceId) || c.DefenseDeadline.Phase != NativeEffectBoundaryPhase.Start
                : c.DefenseDeadline is not null) ||
            (c.Kind == NativeCombatActivityKind.PartialDefense ? !Id(c.DefenseAttackSequenceId) : c.DefenseAttackSequenceId is not null) ||
            (c.Payment == NativeCombatPayment.AttackSlot ? !Id(c.AttackSequenceId) : c.AttackSequenceId is not null) ||
            (c.AttackOpportunityIds is { } opportunities &&
                (c.Kind != NativeCombatActivityKind.ReplaceAttack || c.Payment != NativeCombatPayment.AttackSlot ||
                    opportunities.Count is < 1 or > 2 || opportunities.Any(id => !Id(id) ||
                        id == c.EventId || id == c.AttackSequenceId) ||
                    opportunities.Distinct(StringComparer.Ordinal).Count() != opportunities.Count)) ||
            (c.Payment == NativeCombatPayment.GrantedAction ? !Id(c.GrantedActionId) : c.GrantedActionId is not null) ||
            (c.Payment == NativeCombatPayment.GrantedReaction
                ? !Id(c.GrantedReactionId) || c.GrantedReactionId == c.EventId
                : c.GrantedReactionId is not null) ||
            (c.Kind == NativeCombatActivityKind.LegendaryAction && c.Payment == NativeCombatPayment.LegendaryAction
                ? c.LegendarySpend is not { Cost: > 0 and <= Bound } suppliedSpend ||
                    !ValidLegendaryWindow(suppliedSpend.Window, state.ActorId) || suppliedSpend.Window.OccurrenceId == c.EventId
                : c.LegendarySpend is not null) ||
            (c.Kind == NativeCombatActivityKind.Move
                ? c.MovementCost is <= 0 or > Bound || c.MovementLimit is < 0 or > Bound
                : c.MovementCost != 0 || c.MovementLimit != 0))
            return Fail("invalid-input", "Invalid activity, owner, payment, or resource evidence.");
        if (state.Revision != c.ExpectedRevision)
            return Fail("stale-revision", "Combatant activity state changed.");
        if (!authority.Authorizes(state, c) ||
            c.Payment == NativeCombatPayment.GrantedReaction &&
            (authority is not INativeGrantedReactionActivityAuthority granted ||
                !granted.AuthorizesGrantedReaction(state, c)))
            return Fail("unauthorized", "The host did not verify the exact activity, current snapshot and applicable grant.");

        var capacityEvidence = NativeCreatureAttackCapacity.Receive(state, c, authority);
        if (capacityEvidence.Status != "resolved")
            return Fail(capacityEvidence.Status, capacityEvidence.Reason ?? "Creature advancement attack capacity rejected.");

        NativeCombatActivityPlan Commit(NativeCombatActivityState next, NativeOffensiveAttackGrant? attack = null) =>
            new("resolved", next with { Revision = state.Revision + 1,
                AttackSequences = Array.AsReadOnly(next.AttackSequences.ToArray()) }, OffensiveAttack: attack,
                ConsumedGrantedReactionId: c.GrantedReactionId,
                AttackCapacityReadRevisions: capacityEvidence.Revisions);

        // Expiration is an explicit verified logical boundary receipt, including
        // the original deadline of a delayed turn. It spends no action.
        if (c.Kind == NativeCombatActivityKind.ExpireDefense)
        {
            if (c.Payment != NativeCombatPayment.None || c.TurnId != state.TurnId ||
                state.DefensePosture is not { } posture || posture.Deadline != c.DefenseDeadline || posture.SourceId != c.SourceId)
                return Fail("invalid-timing", "The exact live posture and bound start occurrence are required.");
            return Commit(state with { DefensePosture = null });
        }
        if (c.Kind == NativeCombatActivityKind.ExpireChargeExposure)
        {
            if (c.Payment != NativeCombatPayment.None || c.TurnId != state.TurnId ||
                state.ChargeExposure is not { } exposure || exposure.Deadline != c.ChargeExposureDeadline || exposure.SourceId != c.SourceId)
                return Fail("invalid-timing", "Exact live Charge exposure and bound start occurrence required.");
            return Commit(state with { ChargeExposure = null });
        }
        if (c.Kind == NativeCombatActivityKind.StartTurn)
        {
            if (c.Payment != NativeCombatPayment.None || !Id(c.TurnId) || state.Budget.OnTurn)
                return Fail("invalid-timing", "Start a distinct authorized turn while off turn.");
            if (state.ChargeExposure?.Deadline.OccurrenceId == c.TurnId)
                return Fail("expiration-required", "Settle the bound Charge exposure before starting this turn.");
            if (state.DefensePosture?.Deadline.OccurrenceId == c.TurnId)
                return Fail("expiration-required", "Settle the bound defensive posture before starting this turn.");
            var result = NativeActionBudgetExperiment.Resolve(state.Budget.PolicyId,
                NativeActionBudgetExperiment.StartTurn, state.Budget);
            return result.Status == "resolved" && result.State is { } started
                ? Commit(state with { Budget = started, TurnId = c.TurnId,
                    PrimaryActionAvailable = true, ObjectInteractionAvailable = true,
                    LegendaryActions = state.LegendaryActions is { } refreshing
                        ? refreshing with { Remaining = refreshing.Capacity } : null })
                : Fail(result.Status, result.Reason ?? "Start turn rejected.");
        }
        if (c.TurnId != state.TurnId)
            return Fail("invalid-timing", "The activity must identify the actor's current turn, or null off turn.");
        if (c.Kind == NativeCombatActivityKind.EndTurn)
        {
            if (c.Payment != NativeCombatPayment.None || !state.Budget.OnTurn)
                return Fail("invalid-timing", "An active turn is required.");
            var result = NativeActionBudgetExperiment.Resolve(state.Budget.PolicyId,
                NativeActionBudgetExperiment.EndTurn, state.Budget);
            return result.Status == "resolved" && result.State is { } ended
                ? Commit(state with { Budget = ended, TurnId = null, PrimaryActionAvailable = false,
                    ObjectInteractionAvailable = false, MovementSpent = 0, DashCount = 0,
                    Activities = NativeCombatTurnActivity.None, FullTurnAllowed = null, Disengaged = false, AttackAttemptedThisTurn = false, OffensiveFullTurn = null,
                    AttackSequences = Array.Empty<NativeCombatAttackSequence>() })
                : Fail(result.Status, result.Reason ?? "End turn rejected.");
        }

        // A Legendary Action is neither a Reaction nor a turn. An encounter
        // owner validates the current logical window and the authored cost.
        if (c.Kind == NativeCombatActivityKind.LegendaryAction || c.Payment == NativeCombatPayment.LegendaryAction)
        {
            if (c.Kind != NativeCombatActivityKind.LegendaryAction || c.Payment != NativeCombatPayment.LegendaryAction)
                return Fail("invalid-payment", "Legendary Action payment is not interchangeable with other action types.");
            if (state.Budget.OnTurn)
                return Fail("invalid-timing", "A Legendary Action takes place after another combatant's turn.");
            var spend = c.LegendarySpend!;
            if (authority is not INativeLegendaryActionAuthority legendary ||
                !legendary.AuthorizesLegendaryAction(state, c, spend))
                return Fail("unauthorized", "The owner must verify the action, cost and open end-of-turn window.");
            if (state.LegendaryActions is not { } pool || spend.Cost > pool.Remaining)
                return Fail("unavailable", "Insufficient Legendary Action capacity.");
            if (pool.LastUsedWindow == spend.Window)
                return Fail("unavailable", "Already used a Legendary Action at this turn boundary.");
            return Commit(state with { LegendaryActions = pool with
                { Remaining = pool.Remaining - spend.Cost, LastUsedWindow = spend.Window } });
        }

        bool attackAttempt = c.Kind is NativeCombatActivityKind.IndividualAttack or NativeCombatActivityKind.ReplaceAttack;
        if (state.DefensePosture?.Mode == NativeDefensePostureMode.Total &&
            (attackAttempt || c.Kind == NativeCombatActivityKind.BeginAttackAction || c.OffensiveDeclaration is not null))
            return Fail("incompatible-activity", "Total Defense prohibits attacks and attack replacements until its deadline.");
        if (c.Kind is NativeCombatActivityKind.PartialDefense or NativeCombatActivityKind.TotalDefense)
        {
            if (!state.Budget.OnTurn || c.DefenseDeadline!.OccurrenceId == state.TurnId)
                return Fail("invalid-timing", "Defensive posture requires an active turn and future start deadline.");
            if (state.DefensePosture is not null)
                return Fail("incompatible-activity", "Defensive postures do not stack or silently replace each other.");
            if (c.Kind == NativeCombatActivityKind.PartialDefense)
            {
                var sequence = state.AttackSequences.SingleOrDefault(x => x.Id == c.DefenseAttackSequenceId);
                if (sequence is null || sequence.Resolved || sequence.Remaining == 0 || sequence.Attempted)
                    return Fail("invalid-timing", "Declare Partial Defense on an eligible Attack Action before its first attack.");
            }
            if (state.AttackAttemptedThisTurn)
                return Fail("incompatible-activity", "Defensive posture cannot be activated after an attack attempt this turn.");
        }

        bool chargeMovement = false;
        NativeOffensiveAttackGrant? offensiveAttack = null;
        if (c.OffensiveDeclaration is { } declaration &&
            (state.AttackAttemptedThisTurn || state.AttackSequences.Count != 0 ||
             declaration.Kind == NativeOffensiveFullTurnKind.Charge &&
                (declaration.ChargeDeadline!.OccurrenceId == state.TurnId || state.ChargeExposure is not null)))
            return Fail("incompatible-activity", "Earlier attack or unresolved Charge exposure prevents this commitment.");
        if (state.OffensiveFullTurn is { } offensive && (attackAttempt || c.Kind == NativeCombatActivityKind.Move))
        {
            if (offensive.Resolved)
                return Fail("unavailable", "The offensive procedure has reached its terminal outcome.");
            if (c.OffensiveProcedureId != offensive.Id || c.SourceId != offensive.SourceId)
                return Fail("incompatible-activity", "Only exact constituent activities of the committed offensive Full-Turn procedure are permitted.");
            if (c.Kind == NativeCombatActivityKind.Move)
            {
                if (offensive.Declaration.Kind != NativeOffensiveFullTurnKind.Charge || offensive.ApproachCompleted ||
                    offensive.AttemptedTargetIds.Count != 0 || c.ChargeApproach is not { } approach ||
                    !approach.DirectTowardTarget || !approach.Unobstructed ||
                    approach.DifficultTerrain && !approach.VerifiedTerrainException ||
                    approach.Distance < 10 || approach.Distance > 2 * offensive.Declaration.ChargeSpeed!.Value ||
                    c.MovementLimit != 2 * offensive.Declaration.ChargeSpeed.Value)
                    return Fail("ineligible", "Charge requires one verified direct unobstructed approach of 10 feet to twice Speed before attacking.");
                chargeMovement = true;
            }
            else
            {
                if (c.Kind != NativeCombatActivityKind.IndividualAttack || c.Payment != NativeCombatPayment.None ||
                    !Id(c.OffensiveTargetId) || !offensive.Declaration.TargetIds.Contains(c.OffensiveTargetId!, StringComparer.Ordinal) ||
                    offensive.AttemptedTargetIds.Contains(c.OffensiveTargetId!, StringComparer.Ordinal) ||
                    offensive.Declaration.Kind == NativeOffensiveFullTurnKind.Charge && !offensive.ApproachCompleted)
                    return Fail("ineligible", "Exact unused constituent attack target and completed prerequisite required.");
                offensiveAttack = new(offensive.Id, state.EncounterId, c.EventId, state.ActorId, c.OffensiveTargetId!, c.SourceId, offensive.Declaration.Kind);
            }
        }
        else if (c.OffensiveProcedureId is not null)
            return Fail("invalid-input", "No matching committed offensive Full-Turn procedure.");

        bool ActionPayment() => c.Payment is NativeCombatPayment.PrimaryAction or NativeCombatPayment.GrantedAction;
        var validPayment = c.Kind switch
        {
            NativeCombatActivityKind.Action or NativeCombatActivityKind.BeginAttackAction or
                NativeCombatActivityKind.TotalDefense => ActionPayment(),
            NativeCombatActivityKind.Disengage => ActionPayment() ||
                c.Payment == NativeCombatPayment.BonusAction &&
                NativeActivityCostTraits.Authorizes(authority, state, c,
                    NativeActivityCostTraits.Disengage, NativeCombatPayment.PrimaryAction),
            NativeCombatActivityKind.BonusActivity or NativeCombatActivityKind.Dash =>
                ActionPayment() || c.Payment == NativeCombatPayment.BonusAction,
            NativeCombatActivityKind.Reaction => c.Payment is NativeCombatPayment.Reaction or NativeCombatPayment.GrantedReaction,
            NativeCombatActivityKind.IndividualAttack => true, // narrowed below
            NativeCombatActivityKind.ReplaceAttack => c.Payment == NativeCombatPayment.AttackSlot,
            NativeCombatActivityKind.FullTurnAction => c.Payment == NativeCombatPayment.PrimaryAction,
            NativeCombatActivityKind.Move or NativeCombatActivityKind.FreeActivity or NativeCombatActivityKind.PartialDefense => c.Payment == NativeCombatPayment.None,
            NativeCombatActivityKind.ObjectInteraction => ActionPayment() || c.Payment == NativeCombatPayment.ObjectInteraction,
            _ => false
        };
        if (!validPayment || c.Kind == NativeCombatActivityKind.IndividualAttack &&
            c.Payment == NativeCombatPayment.ObjectInteraction)
            return Fail("invalid-payment", "The selected resource does not pay for this activity.");

        // Only independently authorized reactions, free activities and individual
        // attacks paid by a Reaction or their own verified grant can occur off turn.
        if (!state.Budget.OnTurn &&
            !(c.Kind is NativeCombatActivityKind.Reaction or NativeCombatActivityKind.FreeActivity ||
                c.Kind == NativeCombatActivityKind.IndividualAttack &&
                c.Payment is NativeCombatPayment.Reaction or NativeCombatPayment.GrantedReaction or NativeCombatPayment.None))
            return Fail("invalid-timing", "This activity requires the actor's turn.");

        var flags = c.Payment switch
        {
            NativeCombatPayment.PrimaryAction or NativeCombatPayment.GrantedAction => NativeCombatTurnActivity.Action,
            NativeCombatPayment.BonusAction => NativeCombatTurnActivity.BonusAction,
            NativeCombatPayment.Reaction or NativeCombatPayment.GrantedReaction => NativeCombatTurnActivity.Reaction,
            NativeCombatPayment.ObjectInteraction => NativeCombatTurnActivity.ObjectInteraction,
            NativeCombatPayment.AttackSlot => NativeCombatTurnActivity.Action,
            _ => NativeCombatTurnActivity.None
        };
        flags |= c.Kind switch
        {
            NativeCombatActivityKind.BonusActivity => NativeCombatTurnActivity.BonusAction,
            NativeCombatActivityKind.Move => NativeCombatTurnActivity.Movement,
            NativeCombatActivityKind.ObjectInteraction => NativeCombatTurnActivity.ObjectInteraction,
            NativeCombatActivityKind.FreeActivity => NativeCombatTurnActivity.FreeActivity,
            NativeCombatActivityKind.PartialDefense => NativeCombatTurnActivity.Action,
            _ => NativeCombatTurnActivity.None
        };

        if (state.Budget.OnTurn && state.FullTurnAllowed is { } allowed &&
            (flags & ~(allowed | (chargeMovement ? NativeCombatTurnActivity.Movement : NativeCombatTurnActivity.None))) != 0)
            return Fail("incompatible-activity", "The Full-Turn Action restricts this activity.");
        if (c.Kind == NativeCombatActivityKind.FullTurnAction &&
            (state.FullTurnAllowed is not null || (state.Activities & ~c.FullTurnAllowed) != 0))
            return Fail("incompatible-activity", "Earlier turn activities conflict with this Full-Turn Action.");

        var next = state;
        switch (c.Payment)
        {
            case NativeCombatPayment.PrimaryAction:
                if (!state.PrimaryActionAvailable)
                    return Fail("unavailable", "The primary Action has been spent.");
                next = next with { PrimaryActionAvailable = false };
                break;
            case NativeCombatPayment.BonusAction:
            case NativeCombatPayment.Reaction:
            {
                var result = NativeActionBudgetExperiment.Resolve(state.Budget.PolicyId,
                    c.Payment == NativeCombatPayment.BonusAction
                        ? NativeActionBudgetExperiment.UseBonusAction : NativeActionBudgetExperiment.UseReaction,
                    state.Budget);
                if (result.Status != "resolved" || result.State is not { } spent)
                    return Fail(result.Status, result.Reason ?? "Resource expenditure rejected.");
                next = next with { Budget = spent };
                break;
            }
            case NativeCombatPayment.GrantedReaction:
                // Exact independently granted resource is consumed by its
                // owner with this candidate. Neither ordinary allowance
                // changes, under either resource experiment.
                break;
            case NativeCombatPayment.ObjectInteraction:
                if (!state.ObjectInteractionAvailable)
                    return Fail("unavailable", "The ordinary object interaction has been spent.");
                next = next with { ObjectInteractionAvailable = false };
                break;
            case NativeCombatPayment.AttackSlot:
            {
                var sequence = state.AttackSequences.SingleOrDefault(x => x.Id == c.AttackSequenceId);
                int cost = c.AttackOpportunityIds?.Count ?? 1;
                if (sequence is null || sequence.Resolved || sequence.Remaining < cost)
                    return Fail("unavailable", "The selected Attack Action lacks the required eligible attacks.");
                next = next with { AttackSequences = state.AttackSequences.Select(x =>
                    x.Id == sequence.Id ? x with { Remaining = x.Remaining - cost, Attempted = true } : x).ToArray() };
                break;
            }
        }

        switch (c.Kind)
        {
            case NativeCombatActivityKind.BeginAttackAction:
            {
                if (state.AttackSequences.Count >= MaxSequences ||
                    state.AttackSequences.Any(x => x.Id == c.EventId))
                    return Fail("invalid-input", "Attack Action sequence identity or capacity limit exceeded.");
                var capacity = ResolveAttackCapacity(c.AttackCapacityGrants);
                if (capacity.Status != "resolved" || capacity.Capacity is not int total)
                    return Fail(capacity.Status, capacity.Reason ?? "Invalid attack capacity grants.");
                next = next with { AttackSequences = state.AttackSequences.Append(
                    new NativeCombatAttackSequence(c.EventId, total, InitialCapacity: total)).ToArray() };
                break;
            }
            case NativeCombatActivityKind.Move:
                if (state.MovementSpent + c.MovementCost > c.MovementLimit)
                    return Fail("unavailable", "The applicable movement allowance is insufficient.");
                next = next with { MovementSpent = state.MovementSpent + c.MovementCost };
                if (chargeMovement)
                {
                    var charge = state.OffensiveFullTurn!;
                    next = next with { OffensiveFullTurn = charge with { ApproachCompleted = true },
                        ChargeExposure = new(charge.Id, charge.SourceId, charge.Declaration.ChargeDeadline!) };
                }
                break;
            case NativeCombatActivityKind.Dash:
                if (state.DashCount == Bound)
                    return Fail("invalid-input", "Dash count limit exceeded.");
                next = next with { DashCount = state.DashCount + 1 };
                break;
            case NativeCombatActivityKind.PartialDefense:
            case NativeCombatActivityKind.TotalDefense:
                next = next with { DefensePosture = new(c.EventId, c.SourceId,
                    c.Kind == NativeCombatActivityKind.PartialDefense ? NativeDefensePostureMode.Partial : NativeDefensePostureMode.Total,
                    c.DefenseDeadline!) };
                break;
            case NativeCombatActivityKind.Disengage:
                next = next with { Disengaged = true };
                break;
            case NativeCombatActivityKind.FullTurnAction:
                next = next with { FullTurnAllowed = c.FullTurnAllowed };
                if (c.OffensiveDeclaration is { } d)
                    next = next with { OffensiveFullTurn = new(c.EventId, c.SourceId,
                        d with { TargetIds = Array.AsReadOnly(d.TargetIds.ToArray()) }, false, Array.Empty<string>()) };
                break;
        }
        if (offensiveAttack is not null)
            next = next with { OffensiveFullTurn = state.OffensiveFullTurn! with
                { AttemptedTargetIds = Array.AsReadOnly(state.OffensiveFullTurn!.AttemptedTargetIds.Append(offensiveAttack.TargetId).ToArray()) } };
        if (state.Budget.OnTurn)
            next = next with { Activities = state.Activities | flags,
                AttackAttemptedThisTurn = state.AttackAttemptedThisTurn || attackAttempt };
        return Commit(next, offensiveAttack);
    }
}
