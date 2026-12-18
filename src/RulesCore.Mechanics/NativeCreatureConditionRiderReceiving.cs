using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One exact decision for every triggered rider. Suppression is
/// independently verified by the condition owner (e.g. actual immunity);
/// a successful save is not interchangeable with suppression.</summary>
public sealed record NativeCreatureConditionRiderDecision(string RiderId, string EventId,
    NativeVerifiedSavingThrowRequest? Save = null, bool Suppressed = false);
public sealed record NativeCreatureConditionRiderRequest(string AttackEventId,
    IReadOnlyList<NativeCreatureConditionRiderDecision> Decisions);
public sealed record NativeCreatureConditionRiderBasis(string AttackEventId,
    NativeEffectiveCreatureProjection Creature, IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);
public sealed record NativeCreatureConditionRiderOutcome(string RiderId, string EventId,
    string Status, NativeConditionOccurrence? Root = null, int? DurationRounds = null,
    NativeVerifiedSavingThrowResult? Save = null);

/// <summary>Extension of the existing health/attack/condition transaction.
/// Independently identify attacks requiring typed rider coverage (including
/// when omitted), restore the exact verified attack occurrence projection
/// and dependency revisions, verify target immunity/suppression, rolls and
/// source timing. The actual owner schedules expiry from authored duration
/// and applies the root, on-apply and linked consequences atomically. No
/// separate timer, condition ledger or alternate state authority.</summary>
public interface INativeCreatureConditionRiderAuthority : INativeCombatHealthExecutionAuthority, INativeSavingThrowAuthority
{
    bool RequiresCreatureRiders(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeCombatHealthExecutionRequest request);
    NativeCreatureConditionRiderBasis? LoadCreatureRiderBasis(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeCombatHealthExecutionRequest request);
    bool AuthorizesRiderDecision(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeCombatHealthExecutionRequest request, NativeCreatureAttackConditionRider rider,
        NativeCreatureConditionRiderDecision decision);
}

internal sealed record NativeCreatureConditionRiderReceivingResult(string Status,
    IReadOnlyList<NativeConditionOccurrenceChange>? Changes = null, IReadOnlyList<string>? ReceiptIds = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null,
    IReadOnlyList<NativeCreatureConditionRiderOutcome>? Outcomes = null, string? Reason = null);

internal static class NativeCreatureConditionRiderReceiving
{
    internal static NativeCreatureConditionRiderReceivingResult Receive(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeCombatHealthExecutionRequest request,
        NativeCombatDamageTriggers? triggers, INativeCombatHealthExecutionAuthority authority)
    {
        NativeCreatureConditionRiderReceivingResult Fail(string status, string reason) => new(status, Reason: reason);
        var owner = authority as INativeCreatureConditionRiderAuthority;
        bool required = owner?.RequiresCreatureRiders(catalog, current, request) == true;
        var submitted = request.CreatureRiders;
        if (!required && submitted is null) return new("resolved");
        if (!required || owner is null)
            return Fail("unauthorized", "Existing owner did not authorize typed rider receiving.");
        if (submitted is null || request.Damage?.Damage is not { Attack: { ContextualProfile: { } profile } attack } damage ||
            profile.Kind != NativeContextualAttackKind.Natural || attack.EventId != submitted.AttackEventId ||
            triggers is null || request.CoupDeGrace is not null ||
            submitted.Decisions is not { Count: <= 100 } decisions ||
            decisions.Any(d => d is null || !NativeCreatureAdvancement.Id(d.RiderId) || !NativeCreatureAdvancement.Id(d.EventId)) ||
            decisions.Select(d => d.RiderId).Distinct(StringComparer.Ordinal).Count() != decisions.Count)
            return Fail("creature-rider-evidence-required", "Exact originating natural hit and complete rider decisions required.");
        if (owner.LoadCreatureRiderBasis(catalog, current, request) is not { Creature: { Status: "partial" } creature } basis ||
            basis.AttackEventId != attack.EventId || creature.RulesetId != catalog.RulesetId ||
            creature.Fingerprint != catalog.Fingerprint ||
            creature.OccurrenceId != attack.Training.ProjectedProgression?.IndividualOccurrenceId ||
            creature.NaturalAttackProfiles?.SingleOrDefault(p => p.ProfileId == profile.ProfileOccurrenceId)?.Matches(profile) != true ||
            creature.CapabilityFacts?.CompleteCategories.Contains(NativeCreatureCapabilityKind.AttackConditionRider) != true ||
            creature.AttackConditionRiders is not { } riders ||
            basis.ReadRevisions is not { Count: > 0 and <= 1000 } reads ||
            reads.Any(r => r is null || !NativeCreatureAdvancement.Id(r.Domain) ||
                !NativeCreatureAdvancement.Id(r.OwnerId) || r.ExpectedRevision < 0 || r.CandidateRevision != r.ExpectedRevision) ||
            reads.Select(r => (r.Domain, r.OwnerId)).Distinct().Count() != reads.Count ||
            !reads.Any(r => r.Domain == "creature-state" && r.OwnerId == creature.OccurrenceId))
            return Fail("unresolved-creature-rider", "Complete actual attack projection and dependency read set required.");
        var due = new List<NativeCreatureAttackConditionRider>();
        foreach (var rider in riders.Where(r => r.AttackProfileId == profile.ProfileOccurrenceId &&
            (r.Trigger == "successful-hit" ? triggers.SuccessfulHit : triggers.DamagingHit)))
        {
            var size = rider.EligibleTargetSize(attack.AttackerSizeId, attack.DefenderSizeId);
            if (size is null)
                return Fail("unresolved-creature-rider", "Relative rider eligibility requires both verified effective sizes.");
            if (size.Value) due.Add(rider);
        }
        if (!due.Select(r => r.Id).ToHashSet(StringComparer.Ordinal).SetEquals(decisions.Select(d => d.RiderId)))
            return Fail("creature-rider-evidence-required", "Every triggered rider needs exactly one decision; unrelated riders are prohibited.");
        var changes = new List<NativeConditionOccurrenceChange>();
        var receipts = new List<string>();
        var outcomes = new List<NativeCreatureConditionRiderOutcome>();
        foreach (var rider in due)
        {
            var decision = decisions.Single(d => d.RiderId == rider.Id);
            if (!owner.AuthorizesRiderDecision(catalog, current, request, rider, decision))
                return Fail("unauthorized", "Exact rider applicability, suppression or save and duration not verified.");
            receipts.Add(decision.EventId);
            if (decision.Suppressed)
            {
                if (decision.Save is not null)
                    return Fail("invalid-input", "Suppressed rider cannot also supply a save.");
                outcomes.Add(new(rider.Id, decision.EventId, "suppressed"));
                continue;
            }
            if (decision.Save is not { } save || save.EncounterId != damage.EncounterId ||
                save.ActorId != damage.TargetId || save.SourceId != decision.EventId ||
                save.SaveId != rider.SaveId || save.Dc != rider.SaveDc ||
                !NativeCreatureAdvancement.Id(save.EventId))
                return Fail("creature-rider-evidence-required", "Exact target save against the authored effective DC required.");
            var result = NativeVerifiedSavingThrow.Resolve(catalog, save, owner);
            if (result.Status != "resolved" || result.Succeeded is not bool succeeded)
                return Fail(result.Status, result.Reason ?? "Rider save unresolved.");
            receipts.Add(save.EventId);
            if (succeeded) outcomes.Add(new(rider.Id, decision.EventId, "saved", Save: result));
            else
            {
                var root = new NativeConditionOccurrence(damage.TargetId, rider.ConditionId, decision.EventId);
                changes.Add(new(root, true));
                outcomes.Add(new(rider.Id, decision.EventId, "applied", root, rider.DurationRounds, result));
            }
        }
        return new("resolved", changes.AsReadOnly(), receipts.AsReadOnly(), reads, outcomes.AsReadOnly());
    }
}
