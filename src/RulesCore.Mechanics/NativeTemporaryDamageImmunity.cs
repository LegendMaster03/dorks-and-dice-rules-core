using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Source-qualified timed immunity payload retained by the existing
/// effect owner alongside its ordinary timing occurrence. Possession alone
/// never creates this occurrence. No condition immunity is implied.</summary>
public sealed record NativeTimedDamageImmunity(Guid CharacterId, string GrantId, string DamageTypeId,
    NativeEffectTimingOccurrence Timing);

public sealed record NativeTemporaryImmunityBasis(Guid CharacterId, long CharacterRevision,
    NativeOriginConstructionResult Origin, NativeCharacterProjection Projection,
    string ResourceOwnerId, long ResourceRevision, NativeResource Resource,
    string EffectOwnerId, long EffectRevision, IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public sealed record NativeTemporaryImmunityActivationRequest(NativeCombatActivityCommand Payment,
    NativeCombatEventCommand Checkpoint, string EffectOccurrenceId, decimal ActivatedAtSeconds);

public sealed record NativeTemporaryImmunityActivationPlan(string Status,
    NativeCombatExecutionEnvelope? Envelope = null, NativeCombatActivityState? Activity = null,
    NativeCombatEventState? Events = null, NativeResourceChange? Resource = null,
    NativeTimedDamageImmunity? Occurrence = null, string? Reason = null);

public interface INativeTemporaryImmunityActivationAuthority : INativeCombatActivityAuthority,
    INativeCombatEventAuthority, INativeCharacterOriginBaselineAuthority
{
    NativeTemporaryImmunityBasis? LoadTemporaryImmunity(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeTemporaryImmunityActivationRequest request);
    // Existing owners verify the actual actor, applicable unsuppressed grant,
    // resource binding, clock, complete live occurrences and non-replay.
    bool AuthorizesTemporaryImmunityActivation(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeTemporaryImmunityActivationRequest request, NativeTemporaryImmunityBasis basis);
    // The actual resource, activity, event and effect owners must commit
    // the candidate and all receipts together. This predicate does not write.
    bool CanReceiveTemporaryImmunityAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeTemporaryImmunityActivationRequest request,
        NativeTemporaryImmunityActivationPlan candidate);
}

public sealed record NativeTimedDamageImmunityEvidence(NativeTimedDamageImmunity Occurrence,
    NativeOriginConstructionResult Origin, NativeEffectTimingObservation Observation);

public sealed record NativeTimedDamageDefenseRead(string EffectOwnerId, long EffectRevision,
    IReadOnlyList<NativeTimedDamageImmunityEvidence> ApplicableOccurrences,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

/// <summary>Extension of the current damage/effect owners. Require complete
/// coverage independently of a submitted damage group. Authorize the actual
/// retained paid activation and current applicability, including suppression,
/// bypass, exact clock, and complete revision set. No second timed-effect store.</summary>
public interface INativePersonalTimedDamageDefenseAuthority : INativePersonalTraitDamageAuthority,
    INativeCharacterOriginBaselineAuthority, INativeEffectTimingAuthority
{
    bool RequiresTimedDamageDefense(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request);
    NativeTimedDamageDefenseRead? LoadTimedDamageDefense(NativeCatalogSnapshot catalog,
        NativePersonalTraitDamageEvidence evidence);
    bool AuthorizesTimedDamageDefense(NativeCatalogSnapshot catalog, NativePersonalTraitDamageEvidence evidence,
        NativeTimedDamageDefenseRead read, NativeTimedDamageImmunityEvidence occurrence);
}

internal sealed record NativeTimedDamageDefenseResult(string Status,
    IReadOnlyList<NativeCreatureDamageDefense>? Defenses = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Reads = null, string? Reason = null);

/// <summary>Bounded canonical Temporary Damage Immunity receiving. Retain
/// the ordinary lower resistance grant; its effective mitigation is replaced
/// by the existing absolute immunity endpoint while the timed effect applies.</summary>
public static class NativeTemporaryDamageImmunity
{
    private const string TraitId = "trait.temporary-damage-immunity";
    private const string DurationId = "duration";
    private const string Mechanics = """
        {"requiredCharacterLevel":5,"activation":{"action":"action"},"duration":{"minutes":1},
         "uses":{"value":1,"recharge":"long-rest"},
         "damageResistanceOverride":{"percent":100,"damageTypeFrom":"selected-dragonborn-leaf",
           "stacking":"replace-lower-same-type"},"doesNotGrantConditionImmunity":true,
         "originBindings":{"damageType":{"lookup":"leaf","sourceField":"damageType"}}}
        """;
    private static bool Id(string? id) => NativeCreatureAdvancement.Id(id);

    private static (string GrantId, string Type)? Read(NativeCatalogSnapshot catalog, Guid characterId,
        NativeOriginConstructionResult origin, NativeCharacterProjection projection,
        INativeCharacterOriginBaselineAuthority authority)
    {
        if (characterId == Guid.Empty ||
            projection is not { Status: "partial" or "resolved" } ||
            projection.RulesetId != catalog.RulesetId || projection.Fingerprint != catalog.Fingerprint ||
            projection.Values.GetValueOrDefault("advancement.total-level") is not { Status: "resolved", Value: int level } ||
            level < 5 ||
            !NativeConfiguredOriginTrait.TryReadCommitted(catalog, origin, TraitId, ["damageType"],
                characterId.ToString("D"), authority, out var grant) || grant is null ||
            grant.EffectiveValue is not { ValueKind: JsonValueKind.Object } payload ||
            grant.Parameters!["damageType"] is not { ValueKind: JsonValueKind.String } type ||
            !Id(type.GetString()))
            return null;
        using var expected = JsonDocument.Parse(Mechanics);
        var terms = expected.RootElement;
        if (payload.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != payload.EnumerateObject().Count() ||
            payload.EnumerateObject().Any(p => p.Name is not ("id" or "name" or "description") &&
                !terms.TryGetProperty(p.Name, out _)) ||
            terms.EnumerateObject().Any(p => !payload.TryGetProperty(p.Name, out var actual) ||
                !JsonElement.DeepEquals(p.Value, actual)))
            return null;
        return (grant.Id, type.GetString()!);
    }

    public static NativeTemporaryImmunityActivationPlan PlanActivation(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeTemporaryImmunityActivationRequest request,
        INativeTemporaryImmunityActivationAuthority authority)
    {
        NativeTemporaryImmunityActivationPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request is not { Payment: { Kind: NativeCombatActivityKind.Action, Payment: NativeCombatPayment.PrimaryAction } pay,
                Checkpoint: { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } cp } ||
            pay.AttackSequenceId is not null || pay.AttackOpportunityIds is not null || pay.GrantedActionId is not null ||
            pay.GrantedReactionId is not null || pay.OffensiveProcedureId is not null ||
            !Id(pay.EventId) || !Id(pay.SourceId) || !Id(request.EffectOccurrenceId) ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            cp.ActivityId != pay.EventId || pay.ActorId != actor.ActorId || pay.TurnId != actor.TurnId ||
            !actor.Budget.OnTurn || request.ActivatedAtSeconds < 0 ||
            events.Stack is not { Count: 1 } stack ||
            stack[0] is not { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false } frame ||
            frame.Opening.ActivityId != pay.EventId || frame.Opening.ActorId != pay.ActorId ||
            frame.Opening.SourceId != pay.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity ||
            !NativeCombatEventResolution.FreshCheckpointReceipts(events, cp.CommandId, cp.EvidenceId!, request.EffectOccurrenceId))
            return Fail("invalid-input", "Exact independent on-turn Action, final checkpoint and new effect identity required.");
        if (pay.ExpectedRevision != actor.Revision || cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current activity and event required.");
        if (authority.LoadTemporaryImmunity(catalog, actor, events, request) is not { } basis ||
            Read(catalog, basis.CharacterId, basis.Origin, basis.Projection, authority) is not { } profile ||
            profile.GrantId != pay.SourceId || !Id(basis.ResourceOwnerId) || !Id(basis.EffectOwnerId) ||
            basis.ResourceRevision is < 0 or long.MaxValue || basis.EffectRevision is < 0 or long.MaxValue ||
            basis.Resource is not { Maximum: 1, Current: int balance, Recovery: "long-rest", SpellLevel: null } ||
            !Id(basis.Resource.Id) ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(basis.CharacterId, basis.CharacterRevision, basis.ReadRevisions) ||
            !authority.AuthorizesTemporaryImmunityActivation(catalog, actor, events, request, basis))
            return Fail("unauthorized", "Applicable level-gated configured trait, owned use and effect scope required.");
        var spend = NativeResourceResolution.Spend(basis.Resource, balance, 1);
        if (spend.Status != "resolved") return Fail(spend.Status, "Immunity use unavailable.");
        var paid = NativeCombatCommitmentResolution.Plan(actor, events, pay, cp, authority, authority);
        if (paid.Status != "resolved" || paid.Activity is not { } next || paid.Events is not { } advanced)
            return Fail(paid.Status, paid.Reason ?? "Action payment rejected.");

        var revisions = new List<NativeCombatExecutionRevision>
        {
            new("activity", actor.ActorId, actor.Revision, next.Revision),
            new("events", events.EncounterId, events.Revision, advanced.Revision),
            new("resource", basis.ResourceOwnerId, basis.ResourceRevision, basis.ResourceRevision + 1),
            new("timed-effects", basis.EffectOwnerId, basis.EffectRevision, basis.EffectRevision + 1)
        };
        foreach (var read in basis.ReadRevisions.Concat(paid.AttackCapacityReadRevisions ?? []))
        {
            var prior = revisions.SingleOrDefault(r => r.Domain == read.Domain && r.OwnerId == read.OwnerId);
            if (read.ExpectedRevision != read.CandidateRevision ||
                prior is not null && prior.ExpectedRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Source dependencies conflict with activation.");
            if (prior is null) revisions.Add(read);
        }
        var timing = new NativeEffectTimingOccurrence(request.EffectOccurrenceId, actor.EncounterId,
            TraitId, profile.GrantId, actor.ActorId, pay.EventId, request.ActivatedAtSeconds,
            [new(DurationId, NativeEffectCriterionKind.FixedTime, 60)]);
        var occurrence = new NativeTimedDamageImmunity(basis.CharacterId, profile.GrantId, profile.Type, timing);
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint, actor.EncounterId,
            actor.ActorId, actor.ActorId, pay.SourceId, pay.EventId, pay.EventId, cp.CommandId,
            Array.AsReadOnly(new[] { pay.EventId, cp.CommandId, cp.EvidenceId!, timing.Id }),
            Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeTemporaryImmunityActivationPlan("ready-for-owner-commit", envelope, next, advanced,
            spend, occurrence);
        return authority.CanReceiveTemporaryImmunityAtomically(catalog, actor, events, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Action, use, occurrence and event require one owner transaction.");
    }

    internal static NativeTimedDamageDefenseResult Receive(NativeCatalogSnapshot catalog,
        NativePersonalTraitDamageEvidence evidence, INativePersonalTimedDamageDefenseAuthority owner)
    {
        NativeTimedDamageDefenseResult Fail(string reason) => new("unresolved-timed-defense", Reason: reason);
        if (owner.LoadTimedDamageDefense(catalog, evidence) is not { } read ||
            !Id(read.EffectOwnerId) || read.EffectRevision < 0 ||
            read.ApplicableOccurrences is not { Count: <= 100 } occurrences ||
            occurrences.Any(o => o?.Occurrence?.Timing is null) ||
            occurrences.Select(o => o.Occurrence.Timing.Id).Distinct(StringComparer.Ordinal).Count() != occurrences.Count ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(evidence.CharacterId,
                evidence.CharacterRevision, read.ReadRevisions) ||
            !read.ReadRevisions.Any(r => r.Domain == "timed-effects" && r.OwnerId == read.EffectOwnerId &&
                r.ExpectedRevision == read.EffectRevision))
            return Fail("Complete owner-loaded current timed damage defense scope required.");
        var defenses = new List<NativeCreatureDamageDefense>();
        foreach (var item in occurrences)
        {
            var occurrence = item.Occurrence;
            var timing = occurrence.Timing;
            if (occurrence.CharacterId != evidence.CharacterId ||
                Read(catalog, evidence.CharacterId, item.Origin, evidence.Projection, owner) is not { } source ||
                occurrence.GrantId != source.GrantId || occurrence.DamageTypeId != source.Type ||
                timing.SourceId != TraitId || timing.SourceOccurrenceId != source.GrantId ||
                timing.ScopeId != evidence.Request.EncounterId || timing.TargetId != evidence.Request.TargetId ||
                timing.Combination != NativeEffectTerminationCombination.Any ||
                timing.Criteria is not { Count: 1 } criteria ||
                criteria[0] != new NativeEffectTerminationCriterion(DurationId, NativeEffectCriterionKind.FixedTime, 60) ||
                item.Observation is not { } observation || observation.ScopeId != timing.ScopeId ||
                observation.EventId != evidence.Request.EventId || timing.ActivationEventId == observation.EventId ||
                !owner.AuthorizesTimedDamageDefense(catalog, evidence, read, item))
                return Fail("Exact committed, applicable and source-bound timed immunity required.");
            var result = NativeEffectTiming.Evaluate(timing, observation, owner);
            if (result.Status is not ("retain" or "terminate"))
                return Fail(result.Reason ?? "Timed immunity clock unresolved.");
            if (result.Status == "retain" && !defenses.Any(d => d.Id == occurrence.GrantId))
                defenses.Add(new(occurrence.GrantId, source.Type, "immunity"));
        }
        return new("resolved", defenses.AsReadOnly(), read.ReadRevisions);
    }
}
