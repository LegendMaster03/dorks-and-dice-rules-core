using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Historical ordinary creature damage already received by the
/// actual damage/target owners. A staged candidate alone proves nothing.</summary>
public sealed record NativeTriggeredDamageHistory(NativeCombatTargetContext Mapping,
    NativeCombatHealthExecutionPlan Settlement);

/// <summary>Actual source, logical current turn (including an off-turn
/// trigger), existing receipt history and owned recovery resource. A turn
/// limit is not a second resource pool or a refresh on the source's turn.</summary>
public sealed record NativeLifeSiphonBasis(Guid CharacterId, long CharacterRevision,
    NativeOriginConstructionResult Origin, NativeCharacterProjection Projection,
    NativeTriggeredDamageHistory Damage, string TurnOccurrenceId, string ScheduleOwnerId,
    long ScheduleRevision, string? PriorTurnUseEventId, string ResourceOwnerId,
    long ResourceRevision, NativeResource Resource,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public sealed record NativeLifeSiphonRequest(string DamageEventId, string TurnOccurrenceId,
    NativeCombatHealthExecutionRequest Recovery);

public sealed record NativeLifeSiphonPlan(string Status,
    NativeCombatHealthExecutionPlan? Recovery = null, NativeResourceChange? Resource = null,
    string? TurnOccurrenceId = null, string? GrantId = null, string? Reason = null);

public interface INativeLifeSiphonAuthority : INativeCombatHealthExecutionAuthority,
    INativeCharacterOriginBaselineAuthority
{
    // Restore the actual paid/settled damage receipt, exact source and other
    // creature attribution, current logical global turn and complete use
    // history for this grant/turn (including Delay), current HP and pool.
    // Verify actual applicability, optional election, clock, and receipt
    // uniqueness. No caller-supplied healing amount is authoritative.
    NativeLifeSiphonBasis? LoadLifeSiphon(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeLifeSiphonRequest request);
    bool AuthorizesLifeSiphon(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeLifeSiphonRequest request, NativeLifeSiphonBasis basis);
    // Atomically receive ordinary recovery, conditions/consequences, child
    // checkpoint, resource spend and exact once-per-turn use receipt through
    // existing owners. Recheck the logical turn and full read set; no new
    // persistence or turn ledger, and no second action/reaction payment.
    bool CanReceiveLifeSiphonAtomically(NativeCatalogSnapshot catalog, NativeCombatHealthExecutionState current,
        NativeLifeSiphonRequest request, NativeLifeSiphonPlan candidate);
}

/// <summary>Shared actual typed damage evidence arithmetic. General DR
/// is once per event; never infer a per-type allocation when it is unknown.</summary>
internal static class NativeTriggeredDamageAmount
{
    internal static int? Actual(NativeGroupedCombatDamageResult? result, string type)
    {
        if (result is not { Status: "resolved", Groups: { } groups, GeneralReduction: int general,
                FinalDamage: int final } || general < 0 || final < 0 ||
            groups.Any(g => g is null || g.RemainingDamage < 0) ||
            groups.Select(g => g.DamageTypeId).Distinct(StringComparer.Ordinal).Count() != groups.Count ||
            groups.Sum(g => (long)g.RemainingDamage) - general != final)
            return null;
        var amount = groups.SingleOrDefault(g => g.DamageTypeId == type)?.RemainingDamage ?? 0;
        if (amount == 0 || final == 0) return 0;
        if (general == 0) return amount;
        if (groups.All(g => g.DamageTypeId == type || g.RemainingDamage == 0)) return final;
        return null;
    }
}

/// <summary>Bounded optional post-damage trait activation through the existing
/// ordinary health/event/resource owners. Native spells, weapons and other
/// ordinary damage share the same committed evidence; no invented cast.</summary>
public static class NativeLifeSiphonExecution
{
    private const string TraitId = "trait.chthonic-life-siphon";
    private const string Mechanics = """
      {"oncePerTurn":true,"lifeSiphon":{"trigger":"deal-necrotic-damage-to-another-creature",
        "damageType":"necrotic","damageMeasured":"necrotic-damage-actually-taken","requiresPositiveDamage":true,
        "healing":{"recipient":"self","amount":"proficiency-bonus","maximum":"necrotic-damage-actually-taken",
          "obeysNormalHitPointMaximum":true}},"uses":{"value":"proficiency-bonus","recharge":"long-rest"}}
      """;
    private static bool Id(string? value) => NativeCreatureAdvancement.Id(value);

    public static NativeLifeSiphonPlan Plan(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState current, NativeLifeSiphonRequest request, INativeLifeSiphonAuthority authority)
    {
        NativeLifeSiphonPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request is not { Recovery: { Damage: null, Recovery: { } recovery,
                Checkpoint: { Operation: NativeCombatEventOperation.Resolve,
                    Outcome: NativeCombatEventOutcome.Completed } cp } } ||
            !Id(request.DamageEventId) || !Id(request.TurnOccurrenceId) ||
            current.Events.Stack is not { Count: >= 2 } stack ||
            stack[^1] is not { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false,
                Opening: { Kind: NativeCombatEventKind.TriggeredEffect, Trigger: NativeCombatTriggerKind.Event } child } ||
            stack[^2] is not { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed } parent ||
            child.ParentId != parent.Opening.ActivityId || child.Timing != NativeCombatEventPhase.After ||
            child.TriggerEvidenceId != request.DamageEventId || child.ActorId != parent.Opening.ActorId ||
            child.ActivityId != cp.ActivityId || child.ActivityId != recovery.Health.EventId ||
            child.SourceId != recovery.SourceId || child.ActorId != recovery.TargetId ||
            recovery.Health.Operation != NativeHealthOperation.Heal ||
            child.ActivityId == request.DamageEventId || cp.CommandId == request.DamageEventId ||
            !NativeCombatEventResolution.FreshCheckpointReceipts(current.Events, cp.CommandId, cp.EvidenceId!))
            return Fail("invalid-timing", "Exact optional triggered child of a completed damage event required.");
        if (authority.LoadLifeSiphon(catalog, current, request) is not { } basis ||
            basis.CharacterId == Guid.Empty ||
            basis.Projection is not { Status: "resolved" or "partial" } projection ||
            projection.RulesetId != catalog.RulesetId || projection.Fingerprint != catalog.Fingerprint ||
            projection.Values.GetValueOrDefault("proficiency.bonus") is not { Status: "resolved", Value: int proficiency } ||
            proficiency is < 1 or > 1000000 ||
            !NativeConfiguredOriginTrait.TryReadCommitted(catalog, basis.Origin, TraitId, [],
                basis.CharacterId.ToString("D"), authority, out var grant) ||
            grant is null || grant.Id != child.SourceId ||
            grant.EffectiveValue is not { ValueKind: JsonValueKind.Object } payload ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(basis.CharacterId, basis.CharacterRevision, basis.ReadRevisions) ||
            basis.TurnOccurrenceId != request.TurnOccurrenceId || !Id(basis.ScheduleOwnerId) ||
            !basis.ReadRevisions.Any(r => r.Domain == "schedule" && r.OwnerId == basis.ScheduleOwnerId &&
                r.ExpectedRevision == basis.ScheduleRevision) ||
            !Id(basis.ResourceOwnerId) || basis.ResourceRevision is < 0 or long.MaxValue ||
            basis.Resource is not { Current: int balance, Recovery: "long-rest", SpellLevel: null } ||
            basis.Resource.Maximum != proficiency || !Id(basis.Resource.Id) ||
            !authority.AuthorizesLifeSiphon(catalog, current, request, basis))
            return Fail("unauthorized", "Exact current applicable trait, logical turn, source history and pool required.");
        if (basis.PriorTurnUseEventId is not null)
            return Fail("turn-use-unavailable", "This grant has already been used during the actual turn.");
        using var expected = JsonDocument.Parse(Mechanics);
        var terms = expected.RootElement;
        if (payload.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != payload.EnumerateObject().Count() ||
            payload.EnumerateObject().Any(p => p.Name is not ("id" or "name" or "description") &&
                !terms.TryGetProperty(p.Name, out _)) ||
            terms.EnumerateObject().Any(p => !payload.TryGetProperty(p.Name, out var actual) ||
                !JsonElement.DeepEquals(p.Value, actual)))
            return Fail("unsupported", "Exact canonical life siphon grammar required.");
        if (basis.Damage is not { Mapping: { } mapping, Settlement: { Status: "ready-for-owner-commit",
                Envelope: { } origin, DamageTriggers: { DamageTaken: true }, Health: { } targetHealth,
                Events: { } priorEvents } damage } ||
            origin.RulesetId != catalog.RulesetId || origin.Fingerprint != catalog.Fingerprint ||
            origin.EncounterId != current.Events.EncounterId || origin.OperationId != request.DamageEventId ||
            !origin.NewReceiptIds.Contains(request.DamageEventId, StringComparer.Ordinal) ||
            origin.ActivityId != parent.Opening.ActivityId || origin.ActorId != child.ActorId ||
            origin.SourceId != parent.Opening.SourceId || origin.TargetId == child.ActorId ||
            priorEvents.EncounterId != current.Events.EncounterId || priorEvents.Revision >= current.Events.Revision ||
            priorEvents.Stack?.LastOrDefault() != parent ||
            mapping.RulesetId != catalog.RulesetId || mapping.Fingerprint != catalog.Fingerprint ||
            mapping.EncounterId != origin.EncounterId || mapping.Actor.CombatantId != origin.ActorId ||
            mapping.Target.TargetId != origin.TargetId || mapping.Target.Kind != NativeCombatTargetKind.Creature ||
            mapping.Target.ReceiverKind != NativeCombatDamageReceiverKind.OrdinaryHealth ||
            mapping.TargetCombatant.CombatantId == origin.ActorId ||
            mapping.Target.CombatantId != mapping.TargetCombatant.CombatantId ||
            mapping.Target.ReceiverOwnerId != targetHealth.OwnerId ||
            targetHealth.OwnerId == current.Health.OwnerId)
            return Fail("damage-evidence-required", "Actual settled damage to another ordinary creature required.");
        var actualNecrotic = NativeTriggeredDamageAmount.Actual(damage.GroupedMitigation, "necrotic");
        if (actualNecrotic is null)
            return Fail("adjudication-required", "Actual per-type damage is unresolved; do not infer an allocation of general DR.");
        if (actualNecrotic <= 0)
            return Fail("ineligible", "No positive actual Necrotic damage.");
        int healing = Math.Min(proficiency, actualNecrotic.Value);
        if (recovery.Health.Amount != healing)
            return Fail("invalid-input", "Healing must match the actual proficiency and Necrotic damage ceiling.");
        var spend = NativeResourceResolution.Spend(basis.Resource, balance, 1);
        if (spend.Status != "resolved") return Fail(spend.Status, "Life siphon use unavailable.");

        var healed = NativeCombatHealthExecution.Plan(catalog, current, request.Recovery, authority);
        if (healed.Status != "ready-for-owner-commit" || healed.Envelope is not { } envelope || healed.Health is null)
            return Fail(healed.Status, healed.Reason ?? "Ordinary recovery rejected.");
        if (envelope.NewReceiptIds.Any(id => origin.NewReceiptIds.Contains(id, StringComparer.Ordinal)))
            return Fail("duplicate-event", "Recovery receipts must not alias the historical damage receipts.");
        var revisions = envelope.Revisions.ToList();
        foreach (var read in basis.ReadRevisions)
        {
            var prior = revisions.SingleOrDefault(r => r.Domain == read.Domain && r.OwnerId == read.OwnerId);
            if (prior is null) revisions.Add(read);
            else if (prior.ExpectedRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Triggered recovery read dependencies conflict.");
        }
        var pool = new NativeCombatExecutionRevision("resource", basis.ResourceOwnerId,
            basis.ResourceRevision, basis.ResourceRevision + 1);
        var existing = revisions.FindIndex(r => r.Domain == pool.Domain && r.OwnerId == pool.OwnerId);
        if (existing < 0) revisions.Add(pool);
        else if (revisions[existing].ExpectedRevision != pool.ExpectedRevision ||
            revisions[existing].CandidateRevision != pool.ExpectedRevision)
            return Fail("stale-revision", "Triggered recovery pool dependency conflicts.");
        else revisions[existing] = pool;
        healed = healed with { Envelope = envelope with { Revisions = revisions.AsReadOnly() } };
        var candidate = new NativeLifeSiphonPlan("ready-for-owner-commit", healed, spend,
            basis.TurnOccurrenceId, grant.Id);
        return authority.CanReceiveAtomically(catalog, current, request.Recovery, healed) &&
            authority.CanReceiveLifeSiphonAtomically(catalog, current, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Recovery, use and turn receipt require one owner transaction.");
    }
}
