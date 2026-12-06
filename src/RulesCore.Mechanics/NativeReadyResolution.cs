namespace RulesCore.Mechanics;

public enum NativeReadyActivityKind { Action, BonusActivity, Movement, Spell, FullTurnAction }
public enum NativeReadyOperation { Prepare, Decline, Execute, Expire }
public enum NativeReadyMagicHandoffKind { EstablishHeldPayload, ReleaseHeldPayload, EndHeldPayload }

/// <summary>References the actual cast and pending magical occurrence; not a
/// second spell resource store. Payment and concentration must be verified
/// through the existing casting and magical persistence lifecycles.</summary>
public sealed record NativeReadyHeldSpell(string CastEventId, string PendingOccurrenceId,
    string ConcentrationRequirementId);

public sealed record NativeReadyPreparation(string Id, string SourceId, string ActivityId,
    NativeReadyActivityKind Kind, string TriggerDefinitionId, NativeEffectBoundary Deadline,
    decimal ActivatedAtSeconds, NativeReadyHeldSpell? HeldSpell = null);

public sealed record NativeReadyState(string EncounterId, string ActorId, long Revision,
    NativeReadyPreparation? Preparation = null);

public sealed record NativeReadyCommand(string EventId, long ExpectedRevision,
    long ExpectedActivityRevision, NativeReadyOperation Operation,
    NativeReadyPreparation? Preparation = null,
    NativeEffectTimingObservation? Timing = null,
    string? TriggerEventId = null, string? GrantedActionId = null,
    decimal? MovementCost = null, decimal? ApplicableSpeed = null);

/// <summary>Host verifies one recognizable trigger, original next-start
/// deadline, exact source/eligibility and live state, event identity/non-replay,
/// additional costs, movement path/speed, and actual cast/payment/maintenance
/// evidence. Recheck conditions and prerequisites at release. Commit all
/// resource, event, payload and state plans together or none.</summary>
public interface INativeReadyAuthority : INativeCombatActivityAuthority, INativeEffectTimingAuthority
{
    bool Authorizes(NativeReadyState state, NativeCombatActivityState activity, NativeReadyCommand command);
}

public sealed record NativeReadyExecution(string PreparationId, string ActivityId,
    NativeReadyActivityKind Kind, string TriggerEventId, decimal? MovementCost);

public sealed record NativeReadyMagicHandoff(NativeReadyMagicHandoffKind Kind,
    string CastEventId, string PendingOccurrenceId, string ConcentrationRequirementId);

public sealed record NativeReadyPlan(string Status, NativeReadyState? State = null,
    NativeCombatActivityState? ActivityState = null, NativeReadyExecution? Execution = null,
    NativeReadyMagicHandoff? MagicHandoff = null, string? Reason = null);

/// <summary>Ordinary one-preparation Ready procedure. No initiative changes,
/// default exceptions, additional Attack Action payment or spell recasting.</summary>
public static class NativeReadyResolution
{
    internal const string DeadlineCriterion = "ready-next-start";
    private const string ConcentrationCriterion = "ready-concentration";
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static NativeReadyPlan Fail(string status, string reason) => new(status, Reason: reason);

    public static NativeReadyPlan Initialize(string encounterId, string actorId) =>
        Id(encounterId) && Id(actorId) ? new("resolved", new(encounterId, actorId, 0)) :
        Fail("invalid-input", "Encounter and actor identity required.");

    internal static bool ValidPreparation(NativeReadyPreparation p, string actorId) =>
        Id(p.Id) && Id(p.SourceId) && Id(p.ActivityId) && Id(p.TriggerDefinitionId) &&
        Enum.IsDefined(p.Kind) && p.ActivatedAtSeconds >= 0 &&
        p.Deadline is { } d && d.ActorId == actorId && Id(d.OccurrenceId) &&
        d.Phase == NativeEffectBoundaryPhase.Start &&
        (p.Kind == NativeReadyActivityKind.Spell
            ? p.HeldSpell is { } h && Id(h.CastEventId) && Id(h.PendingOccurrenceId) &&
                Id(h.ConcentrationRequirementId)
            : p.HeldSpell is null);

    private static NativeEffectTimingOccurrence TimingOccurrence(NativeReadyState state, NativeReadyPreparation p)
    {
        var criteria = new List<NativeEffectTerminationCriterion>
        {
            new(DeadlineCriterion, NativeEffectCriterionKind.TurnBoundary, Boundary: p.Deadline)
        };
        if (p.HeldSpell is { } h)
            criteria.Add(new(ConcentrationCriterion, NativeEffectCriterionKind.MaintenanceFailure,
                RequirementId: h.ConcentrationRequirementId));
        return new(p.Id, state.EncounterId, p.SourceId, p.Id, state.ActorId, p.Id,
            p.ActivatedAtSeconds, Array.AsReadOnly(criteria.ToArray()));
    }

    private static NativeReadyMagicHandoff? Handoff(NativeReadyPreparation p, NativeReadyMagicHandoffKind kind) =>
        p.HeldSpell is { } h ? new(kind, h.CastEventId, h.PendingOccurrenceId, h.ConcentrationRequirementId) : null;

    public static NativeReadyPlan Plan(NativeReadyState state, NativeCombatActivityState activity,
        NativeReadyCommand command, INativeReadyAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        var c = command;
        if (!Id(state.EncounterId) || !Id(state.ActorId) || !Id(c.EventId) ||
            state.Revision is < 0 or long.MaxValue || activity.Revision < 0 ||
            activity.EncounterId != state.EncounterId || activity.ActorId != state.ActorId ||
            activity.Budget is null || !Enum.IsDefined(c.Operation) ||
            (state.Preparation is { } existing && !ValidPreparation(existing, state.ActorId)) ||
            ((c.Operation == NativeReadyOperation.Prepare) != (c.Preparation is not null)) ||
            ((c.Operation != NativeReadyOperation.Prepare) != (c.Timing is not null)) ||
            ((c.Operation is NativeReadyOperation.Decline or NativeReadyOperation.Execute) != Id(c.TriggerEventId)) ||
            (c.TriggerEventId is not null && !Id(c.TriggerEventId)) ||
            (c.GrantedActionId is not null && (c.Operation != NativeReadyOperation.Prepare || !Id(c.GrantedActionId))) ||
            (c.Operation != NativeReadyOperation.Execute && (c.MovementCost is not null || c.ApplicableSpeed is not null)))
            return Fail("invalid-input", "Invalid Ready state or command.");
        if (state.Revision != c.ExpectedRevision || activity.Revision != c.ExpectedActivityRevision)
            return Fail("stale-revision", "Ready or activity state changed.");
        if (!authority.Authorizes(state, activity, c))
            return Fail("unauthorized", "The exact preparation, trigger, timing or settlement was not verified.");

        NativeReadyPlan Commit(NativeReadyPreparation? preparation, NativeCombatActivityState nextActivity,
            NativeReadyExecution? execution = null, NativeReadyMagicHandoff? magic = null) =>
            new("resolved", state with { Revision = state.Revision + 1, Preparation = preparation },
                nextActivity, execution, magic);

        NativeCombatActivityPlan Pay(NativeCombatActivityKind kind, NativeCombatPayment payment, string source) =>
            NativeCombatActivityResolution.Plan(activity, new(c.EventId, activity.Revision,
                state.EncounterId, state.ActorId, activity.TurnId, source, kind, payment,
                GrantedActionId: c.GrantedActionId), authority);

        if (c.Operation == NativeReadyOperation.Prepare)
        {
            var p = c.Preparation!;
            if (!ValidPreparation(p, state.ActorId) || p.Id != c.EventId ||
                p.Deadline.OccurrenceId == activity.TurnId)
                return Fail("invalid-input", "Preparation needs its exact identity and future start boundary.");
            if (p.Kind == NativeReadyActivityKind.FullTurnAction)
                return Fail("unsupported-policy", "Full-Turn preparation requires an explicitly implemented exception.");
            if (state.Preparation is not null)
                return Fail("unavailable", "An ordinary preparation already exists.");
            var payment = Pay(NativeCombatActivityKind.Action, c.GrantedActionId is null
                ? NativeCombatPayment.PrimaryAction : NativeCombatPayment.GrantedAction, p.SourceId);
            if (payment.Status != "resolved" || payment.State is not { } paid)
                return Fail(payment.Status, payment.Reason ?? "Preparation Action unavailable.");
            return Commit(p, paid, magic: Handoff(p, NativeReadyMagicHandoffKind.EstablishHeldPayload));
        }

        if (state.Preparation is not { } prepared)
            return Fail("unavailable", "No live preparation.");
        if (c.Timing!.EventId != c.EventId)
            return Fail("invalid-input", "Timing evidence must refer to this exact Ready operation.");
        var timing = NativeEffectTiming.Evaluate(TimingOccurrence(state, prepared), c.Timing, authority);
        if (timing.Status is not ("retain" or "terminate"))
            return Fail(timing.Status, timing.Reason ?? "Expiration or maintenance evidence is unresolved.");

        if (c.Operation == NativeReadyOperation.Expire)
            return timing.Status == "terminate"
                ? Commit(null, activity, magic: Handoff(prepared, NativeReadyMagicHandoffKind.EndHeldPayload))
                : Fail("invalid-timing", "No verified expiration or failed maintenance.");
        if (timing.Status == "terminate")
            return Fail("expired", "Settle expiration or maintenance loss before any release.");

        if (c.Operation == NativeReadyOperation.Decline)
            return Commit(prepared, activity);

        if (prepared.Kind == NativeReadyActivityKind.Movement)
        {
            if (c.MovementCost is not > 0 || c.ApplicableSpeed is not > 0 ||
                c.MovementCost.Value > c.ApplicableSpeed.Value)
                return Fail("ineligible", "Prepared movement must fit the applicable Speed.");
        }
        else if (c.MovementCost is not null || c.ApplicableSpeed is not null)
            return Fail("invalid-input", "Movement facts apply only to prepared movement.");

        var reaction = Pay(NativeCombatActivityKind.Reaction, NativeCombatPayment.Reaction, prepared.SourceId);
        if (reaction.Status != "resolved" || reaction.State is not { } reacted)
            return Fail(reaction.Status, reaction.Reason ?? "Release Reaction unavailable.");
        // The host executes the exact authorized payload as part of the
        // Reaction, not a second Action or a new ordinary movement budget.
        return Commit(null, reacted, new(prepared.Id, prepared.ActivityId, prepared.Kind,
            c.TriggerEventId!, c.MovementCost), Handoff(prepared, NativeReadyMagicHandoffKind.ReleaseHeldPayload));
    }
}
