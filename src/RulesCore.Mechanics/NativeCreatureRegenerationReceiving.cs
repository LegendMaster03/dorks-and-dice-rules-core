using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCreatureRegenerationDecision(string CapabilityId, string EventId, bool Suppressed = false);
public sealed record NativeCreatureRegenerationRequest(string BoundaryOccurrenceId, long ExpectedHealthRevision,
    IReadOnlyList<NativeCreatureRegenerationDecision> Decisions);

/// <summary>Actual mapped individual and canonical ordinary/advancement/roster
/// projection from the existing owner, with the full current read set.
/// The actor mapping and completeness are independently verified by the
/// scheduler/individual owner; this is not client intent.</summary>
public sealed record NativeCreatureRegenerationBasis(string ActorId,
    NativeCompanionIndividualEvidence Individual, NativeEffectiveCreatureProjection Creature,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public sealed record NativeCreatureRegenerationOutcome(string CapabilityId, string EventId,
    string Status, int HitPointsRestored = 0);

/// <summary>Extension of the existing scheduler, effect and health owners.
/// Identify whether canonical regeneration receiving is required even if
/// omitted; load exact current projection, damage history and balances.
/// Verify the authored suppressing-damage window and other applicable
/// suppression/costs, mapping, boundary and receipt non-replay. The existing
/// boundary atomic gate commits all candidates, not this read interface.</summary>
public interface INativeCreatureRegenerationAuthority : INativeCombatBoundaryExecutionAuthority,
    INativeCombatRecoveryAuthority
{
    bool RequiresRegeneration(NativeCatalogSnapshot catalog, NativeCombatBoundaryExecutionState state,
        NativeCombatBoundaryExecutionRequest request);
    NativeCreatureRegenerationBasis? LoadRegeneration(NativeCatalogSnapshot catalog, NativeCombatBoundaryExecutionState state,
        NativeCombatBoundaryExecutionRequest request);
    bool AuthorizesRegenerationDecision(NativeCatalogSnapshot catalog, NativeCombatBoundaryExecutionState state,
        NativeCombatBoundaryExecutionRequest request, NativeCreatureRegenerationProfile profile,
        NativeCreatureRegenerationDecision decision);
}

internal sealed record NativeCreatureRegenerationResult(string Status, NativeHealthState? Health = null,
    IReadOnlyList<NativeCreatureRegenerationOutcome>? Outcomes = null,
    IReadOnlyList<string>? ReceiptIds = null, IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null,
    string? Reason = null);

internal static class NativeCreatureRegenerationReceiving
{
    internal static NativeCreatureRegenerationResult Receive(NativeCatalogSnapshot catalog,
        NativeCombatBoundaryExecutionState state, NativeCombatBoundaryExecutionRequest request,
        INativeCombatBoundaryExecutionAuthority authority)
    {
        NativeCreatureRegenerationResult Fail(string status, string reason) => new(status, Reason: reason);
        var owner = authority as INativeCreatureRegenerationAuthority;
        bool required = owner?.RequiresRegeneration(catalog, state, request) == true;
        var submitted = request.Regeneration;
        if (!required && submitted is null) return new("resolved");
        if (!required || owner is null) return Fail("unauthorized", "Existing boundary owner did not verify regeneration receiving.");
        var command = request.Boundary;
        var boundary = command.Boundary;
        if (submitted is null || submitted.BoundaryOccurrenceId != boundary.OccurrenceId ||
            submitted.ExpectedHealthRevision < 0 || submitted.Decisions is not { Count: <= 100 } decisions ||
            decisions.Any(d => d is null || !NativeCreatureAdvancement.Id(d.CapabilityId) || !NativeCreatureAdvancement.Id(d.EventId)) ||
            decisions.Select(d => d.CapabilityId).Distinct(StringComparer.Ordinal).Count() != decisions.Count)
            return Fail("regeneration-evidence-required", "Exact boundary and complete regeneration decisions required.");
        if (owner.LoadRegeneration(catalog, state, request) is not { Individual: { } individual, Creature: { } creature } basis ||
            basis.ActorId != boundary.ActorId || individual.Projection is not { } input ||
            individual.Health is not { } health || individual.StateRevision < 0 ||
            input.RulesetId != catalog.RulesetId || input.Fingerprint != catalog.Fingerprint ||
            creature.RulesetId != catalog.RulesetId || creature.Fingerprint != catalog.Fingerprint ||
            health.Revision != submitted.ExpectedHealthRevision)
            return Fail("stale-revision", "Exact mapped current individual and health snapshot required.");
        if (!NativeCreatureEntitlementSettlement.Matches(input, health, individual.Resources, creature) ||
            creature.Regeneration is not { } profiles || !NativeCreatureRegeneration.Valid(profiles) ||
            creature.CapabilityFacts?.CompleteCategories.Contains(NativeCreatureCapabilityKind.Regeneration) != true ||
            basis.ReadRevisions is not { Count: > 0 and <= 1000 } reads ||
            reads.Any(r => r is null || !NativeCreatureAdvancement.Id(r.Domain) || !NativeCreatureAdvancement.Id(r.OwnerId) ||
                r.ExpectedRevision < 0 || r.CandidateRevision != r.ExpectedRevision || r.Domain == "health" && r.OwnerId == health.OwnerId) ||
            reads.Select(r => (r.Domain, r.OwnerId)).Distinct().Count() != reads.Count ||
            !reads.Any(r => r.Domain == "creature-state" && r.OwnerId == input.OccurrenceId && r.ExpectedRevision == individual.StateRevision))
            return Fail("unresolved-regeneration", "Actual complete native regeneration and individual read dependencies required.");
        // Delay's original boundaries retain recurrence processing. Its
        // destination opens/closes the action budget, not another recurrence.
        bool original = command.DelayOperation is not (NativeDelayOperation.DestinationStart or NativeDelayOperation.DestinationEnd);
        string phase = boundary.Phase == NativeEffectBoundaryPhase.Start ? "start" : "end";
        var due = original && !health.Dead && health.CurrentHitPoints < health.MaximumHitPoints
            ? profiles.Where(p => p.Boundary == phase && health.CurrentHitPoints >= p.MinimumCurrentHitPoints).ToArray() : [];
        if (!due.Select(p => p.Id).ToHashSet(StringComparer.Ordinal).SetEquals(decisions.Select(d => d.CapabilityId)))
            return Fail("regeneration-evidence-required", "Each due regeneration requires one decision, with no extra recurrence.");
        if (decisions.Count(d => !d.Suppressed) > 1)
            return Fail("adjudication-required", "Multiple effective regeneration profiles require explicit stacking policy.");
        var receipts = new List<string>();
        var outcomes = new List<NativeCreatureRegenerationOutcome>();
        NativeHealthState? candidate = null;
        foreach (var profile in due)
        {
            var decision = decisions.Single(d => d.CapabilityId == profile.Id);
            if (decision.EventId == command.EventId || decision.EventId == boundary.OccurrenceId ||
                !owner.AuthorizesRegenerationDecision(catalog, state, request, profile, decision))
                return Fail("unauthorized", "Exact applicability, suppression history and fresh receipt required.");
            receipts.Add(decision.EventId);
            if (decision.Suppressed)
            {
                outcomes.Add(new(profile.Id, decision.EventId, "suppressed"));
                continue;
            }
            var recovery = new NativeCombatRecoveryRequest(command.EncounterId, boundary.ActorId, health.OwnerId,
                profile.Id, catalog.RulesetId, catalog.Fingerprint,
                new(decision.EventId, health.Revision, NativeHealthOperation.Heal, profile.Amount));
            var settled = NativeCombatRecoverySettlement.Plan(catalog, health, recovery, owner);
            if (settled.Status != "resolved" || settled.Health?.State is not { } next || settled.Condition is not null)
                return Fail(settled.Status == "resolved" ? "receiver-required" : settled.Status,
                    settled.Reason ?? "Ordinary positive-HP regeneration rejected.");
            candidate = next;
            outcomes.Add(new(profile.Id, decision.EventId, "healed", next.CurrentHitPoints - health.CurrentHitPoints));
        }
        return new("resolved", candidate, outcomes.AsReadOnly(), receipts.AsReadOnly(),
            Array.AsReadOnly(reads.Append(new NativeCombatExecutionRevision("health", health.OwnerId,
                health.Revision, candidate?.Revision ?? health.Revision)).ToArray()));
    }
}
