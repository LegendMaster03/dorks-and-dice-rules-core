using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeBreathArea(string Shape, int LengthFeet, int? WidthFeet);
public sealed record NativeBreathWeaponProfile(string GrantId, NativeBreathArea Area,
    NativeSaveDamageProfile Damage, int MaximumUses);

/// <summary>Existing character and resource owner snapshots. The owner
/// verifies actual actor mapping, applicable grant, current projection and
/// exact resource binding. No new store or acquisition permission.</summary>
public sealed record NativeBreathWeaponBasis(Guid CharacterId, long CharacterRevision,
    NativeOriginConstructionResult Origin, NativeCharacterProjection Character,
    string ResourceOwnerId, long ResourceRevision, NativeResource Resource,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public sealed record NativeBreathWeaponActivationRequest(NativeCombatActivityCommand Payment,
    NativeCombatEventCommand Checkpoint);

public sealed record NativeBreathWeaponCommitment(NativeBreathWeaponActivationRequest Activation,
    NativeBreathWeaponProfile Profile, NativeCombatExecutionEnvelope Envelope);
public sealed record NativeBreathWeaponActivationPlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeResourceChange? Resource = null, NativeBreathWeaponCommitment? Commitment = null,
    string? Reason = null);

public interface INativeBreathWeaponActivationAuthority : INativeCombatActivityAuthority,
    INativeCombatEventAuthority, INativeCharacterOriginBaselineAuthority
{
    NativeBreathWeaponBasis? LoadBreathWeapon(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeBreathWeaponActivationRequest request);
    // Exact acquired, applicable occurrence; actual current stats and bound
    // use pool; no suppressed form or unpaid/replayed attack opportunity.
    bool AuthorizesBreathWeaponActivation(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeBreathWeaponActivationRequest request, NativeBreathWeaponBasis basis, NativeBreathWeaponProfile profile);
    bool CanReceiveBreathWeaponActivationAtomically(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeBreathWeaponActivationRequest request, NativeBreathWeaponActivationPlan candidate);
}

// An area owner verifies the actual geometry and complete target list.
// A target is a delivery child, not another paid attack opportunity.
public sealed record NativeBreathWeaponTarget(string TargetId, string ActivityId, string SaveEventId);
public sealed record NativeBreathWeaponDelivery(NativeBreathWeaponCommitment Commitment,
    IReadOnlyList<NativeBreathWeaponTarget> Targets);
public sealed record NativeBreathWeaponTargetRequest(NativeBreathWeaponDelivery Delivery,
    NativeCombatTargetContext Mapping, long MappingRevision, NativeVerifiedSavingThrowRequest Save,
    IReadOnlyList<int> DamageRolls, NativeCombatHealthExecutionRequest Health);

public interface INativeBreathWeaponDeliveryAuthority : INativeCombatTargetExecutionAuthority
{
    // Verify actual historical paid commitment, frozen configured area, complete
    // targets, geometry, actual dice (including the applicable shared-roll
    // policy), current continuation eligibility, and exact unconsumed delivery.
    // This cannot be inferred from a supplied candidate or spent resource.
    bool AuthorizesBreathWeaponDelivery(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request);
    bool CanReceiveBreathWeaponDeliveryAtomically(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request,
        NativeCombatTargetExecutionPlan candidate);
}

/// <summary>Bounded native Breath Weapon adapter. Activation and damage use
/// existing activity/event/resource and ordinary health owners. No cast, spell
/// slot, attack roll, concentration grant or new effect ledger is manufactured.</summary>
public static class NativeBreathWeaponExecution
{
    private const string TraitId = "trait.breath-weapon";
    private static bool Id(string? value) => NativeCreatureAdvancement.Id(value);

    // Exact currently supported authored grammar; changes to a mechanical
    // field are not silently executed under the old procedure.
    private const string Mechanics = """
    {
      "activation":{"action":"attack","replaces":"one-attack","timing":"on-your-turn"},
      "uses":{"value":"proficiency-bonus","recharge":"long-rest"},
      "savingThrow":{"ability":"dexterity","dc":"8 + proficiency-bonus + constitution-modifier","onSuccess":"half-damage"},
      "damage":{"typeFrom":"selected-dragonborn-leaf","progression":[
        {"characterLevel":1,"dice":"1d10"},{"characterLevel":5,"dice":"2d10"},
        {"characterLevel":11,"dice":"3d10"},{"characterLevel":17,"dice":"4d10"}]},
      "areaFrom":"selected-dragonborn-family-or-leaf",
      "originBindings":{"damageType":{"lookup":"leaf","sourceField":"damageType"},
        "area":{"lookup":"nearest","sourceField":"breathWeaponArea"}}
    }
    """;

    internal static NativeBreathWeaponProfile? ReadProfile(NativeCatalogSnapshot catalog,
        NativeBreathWeaponBasis basis, INativeCharacterOriginBaselineAuthority authority)
    {
        if (basis.CharacterId == Guid.Empty || basis.CharacterRevision < 0 ||
            basis.Character is not { Status: "resolved" or "partial" } character ||
            character.RulesetId != catalog.RulesetId || character.Fingerprint != catalog.Fingerprint ||
            !NativeConfiguredOriginTrait.TryReadCommitted(catalog, basis.Origin, TraitId,
                ["damageType", "area"], basis.CharacterId.ToString("D"), authority, out var grant) ||
            grant is null || grant.EffectiveValue is not { ValueKind: JsonValueKind.Object } payload ||
            grant.Parameters!["damageType"] is not { ValueKind: JsonValueKind.String } damageType ||
            !Id(damageType.GetString()) ||
            grant.Parameters["area"] is not { ValueKind: JsonValueKind.Object } area ||
            character.Values.GetValueOrDefault("advancement.total-level") is not { Status: "resolved", Value: int level } ||
            character.Values.GetValueOrDefault("proficiency.bonus") is not { Status: "resolved", Value: int proficiency } ||
            character.Values.GetValueOrDefault("ability.constitution.modifier") is not { Status: "resolved", Value: int constitution } ||
            level is < 1 or > 1000 || proficiency is < 1 or > 1000000)
            return null;
        using var expected = JsonDocument.Parse(Mechanics);
        var terms = expected.RootElement;
        if (payload.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != payload.EnumerateObject().Count() ||
            payload.EnumerateObject().Any(p => p.Name is not ("id" or "name" or "description") &&
                !terms.TryGetProperty(p.Name, out _)) ||
            terms.EnumerateObject().Any(p => !payload.TryGetProperty(p.Name, out var actual) ||
                !JsonElement.DeepEquals(p.Value, actual)))
            return null;

        NativeBreathArea? shape = null;
        if (area.TryGetProperty("shape", out var kind) && kind.ValueKind == JsonValueKind.String &&
            area.TryGetProperty("lengthFeet", out var length) && length.TryGetInt32(out int feet))
        {
            if (kind.GetString() == "cone" && feet == 15 && area.EnumerateObject().Count() == 2)
                shape = new("cone", feet, null);
            if (kind.GetString() == "line" && feet == 30 && area.EnumerateObject().Count() == 3 &&
                area.TryGetProperty("widthFeet", out var width) && width.TryGetInt32(out int w) && w == 5)
                shape = new("line", feet, w);
        }
        long dc = 8L + proficiency + constitution;
        if (shape is null || dc is < 0 or > 1000000) return null;
        return new(grant.Id, shape, new("dexterity", (int)dc, damageType.GetString()!,
            level >= 17 ? 4 : level >= 11 ? 3 : level >= 5 ? 2 : 1, 10), proficiency);
    }

    public static NativeBreathWeaponActivationPlan PlanActivation(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeBreathWeaponActivationRequest request,
        INativeBreathWeaponActivationAuthority authority)
    {
        NativeBreathWeaponActivationPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request is not { Payment: { Kind: NativeCombatActivityKind.ReplaceAttack,
                Payment: NativeCombatPayment.AttackSlot } payment,
            Checkpoint: { Operation: NativeCombatEventOperation.Provisional } cp } ||
            payment.AttackOpportunityIds is not { Count: 1 } opportunities || !Id(opportunities[0]) ||
            !Id(payment.EventId) || !Id(payment.SourceId) || !Id(payment.AttackSequenceId) ||
            payment.GrantedActionId is not null || payment.GrantedReactionId is not null ||
            payment.OffensiveProcedureId is not null || cp.ActivityId != payment.EventId ||
            !Id(cp.CommandId) || !Id(cp.EvidenceId) ||
            new[] { payment.EventId, cp.CommandId, cp.EvidenceId! }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            events.Stack is not { Count: >= 2 } stack ||
            stack[^1] is not { Phase: NativeCombatEventPhase.Before, NeedsReevaluation: false } frame ||
            stack[^2] is not { Phase: NativeCombatEventPhase.During, NeedsReevaluation: false } parent ||
            parent.Opening.ActivityId != payment.AttackSequenceId || parent.Opening.ActorId != actor.ActorId ||
            frame.Opening.ParentId != parent.Opening.ActivityId || frame.Opening.ActivityId != payment.EventId ||
            frame.Opening.SourceId != payment.SourceId || frame.Opening.ActorId != actor.ActorId ||
            !actor.Budget.OnTurn || actor.TurnId != payment.TurnId)
            return Fail("invalid-input", "Exact ordinary unspent on-turn attack replacement required.");
        if (payment.ExpectedRevision != actor.Revision || cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current activity and event revisions required.");
        if (authority.LoadBreathWeapon(catalog, actor, events, request) is not { } basis ||
            ReadProfile(catalog, basis, authority) is not { } profile || profile.GrantId != payment.SourceId ||
            !Id(basis.ResourceOwnerId) || basis.ResourceRevision is < 0 or >= long.MaxValue - 1 ||
            basis.Resource is not { Current: int balance, Recovery: "long-rest", SpellLevel: null } resource ||
            !Id(resource.Id) || resource.Maximum != profile.MaximumUses ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(basis.CharacterId, basis.CharacterRevision, basis.ReadRevisions) ||
            !authority.AuthorizesBreathWeaponActivation(catalog, actor, events, request, basis, profile))
            return Fail("unauthorized", "Exact applicable canonical trait, current statistics and verified use pool required.");
        var spend = NativeResourceResolution.Spend(resource, balance, 1);
        if (spend.Status != "resolved") return Fail(spend.Status, "Breath Weapon use unavailable.");
        var paid = NativeCombatCommitmentResolution.Plan(actor, events, payment, cp, authority, authority);
        if (paid.Status != "resolved" || paid.Activity is not { } next || paid.Events is not { } advanced)
            return Fail(paid.Status, paid.Reason ?? "Attack replacement rejected.");
        var revisions = new List<NativeCombatExecutionRevision>
        {
            new("activity", actor.ActorId, actor.Revision, next.Revision),
            new("events", events.EncounterId, events.Revision, advanced.Revision),
            new("resource", basis.ResourceOwnerId, basis.ResourceRevision, basis.ResourceRevision + 1)
        };
        foreach (var read in basis.ReadRevisions.Concat(paid.AttackCapacityReadRevisions ?? []))
        {
            var existing = revisions.SingleOrDefault(v => v.Domain == read.Domain && v.OwnerId == read.OwnerId);
            if (read.ExpectedRevision != read.CandidateRevision ||
                existing is not null && existing.ExpectedRevision != read.ExpectedRevision)
                return Fail("stale-revision", "Source dependencies conflict with payment.");
            if (existing is null) revisions.Add(read);
        }
        var envelope = new NativeCombatExecutionEnvelope(catalog.RulesetId, catalog.Fingerprint,
            actor.EncounterId, actor.ActorId, actor.ActorId, payment.SourceId, payment.EventId,
            payment.EventId, cp.CommandId,
            Array.AsReadOnly(new[] { payment.EventId, cp.CommandId, cp.EvidenceId! }),
            Array.AsReadOnly(revisions.ToArray()));
        var candidate = new NativeBreathWeaponActivationPlan("ready-for-owner-commit", next, advanced,
            spend, new(request, profile, envelope));
        return authority.CanReceiveBreathWeaponActivationAtomically(catalog, actor, events, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Attack slot, use and activation receipt must commit together.");
    }

    public static NativeCombatTargetExecutionPlan PlanTarget(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request,
        INativeBreathWeaponDeliveryAuthority authority)
    {
        NativeCombatTargetExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request?.Delivery is not { Commitment: { } commitment, Targets: { Count: > 0 and <= 100 } targets } ||
            commitment.Profile is not { } profile || !NativeSaveDamageReceiving.Valid(profile.Damage) ||
            commitment.Envelope is not { } envelope ||
            commitment.Activation is not { Payment: { } payment, Checkpoint: { } activation } ||
            envelope.RulesetId != catalog.RulesetId || envelope.Fingerprint != catalog.Fingerprint ||
            envelope.EncounterId != state.Events.EncounterId || envelope.ActorId != payment.ActorId ||
            envelope.SourceId != profile.GrantId || envelope.SourceId != payment.SourceId ||
            envelope.ActivityId != payment.EventId || envelope.OperationId != payment.EventId ||
            envelope.CheckpointId != activation.CommandId ||
            request.Mapping?.Actor.CombatantId != payment.ActorId ||
            state.Events.Stack is not { Count: >= 2 } stack ||
            stack[^2].Opening.ActivityId != payment.EventId ||
            stack[^2].ProvisionalEvidenceId != activation.EvidenceId ||
            targets.Any(t => t is null || !Id(t.TargetId) || !Id(t.ActivityId) || !Id(t.SaveEventId)) ||
            targets.Select(t => t.TargetId).Distinct(StringComparer.Ordinal).Count() != targets.Count ||
            targets.SelectMany(t => new[] { t.ActivityId, t.SaveEventId }).Distinct(StringComparer.Ordinal).Count() != 2 * targets.Count ||
            targets.Any(t => t.ActivityId == payment.EventId || t.SaveEventId == payment.EventId) ||
            !targets.Any(t => t.TargetId == request.Mapping.Target.TargetId &&
                t.ActivityId == request.Health.Checkpoint.ActivityId && t.SaveEventId == request.Save.EventId) ||
            !authority.AuthorizesBreathWeaponDelivery(catalog, state, request))
            return Fail("unauthorized", "Actual committed breath, complete area targets and unconsumed target delivery required.");
        var result = NativeSaveDamageReceiving.Plan(catalog, profile.Damage, payment.EventId, profile.GrantId,
            request.Mapping, request.MappingRevision, state, request.Save, request.DamageRolls, request.Health, authority);
        if (result.Status != "ready-for-owner-commit") return result;
        return authority.CanReceiveBreathWeaponDeliveryAtomically(catalog, state, request, result)
            ? result : Fail("owner-transaction-unavailable", "Exact paid delivery and all save/damage consequences must commit together.");
    }
}
