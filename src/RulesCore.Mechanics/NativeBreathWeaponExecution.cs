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
    NativeBreathWeaponProfile Profile, NativeCombatExecutionEnvelope Envelope,
    string? CreatureDefinitionId = null);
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
    // Owner-loaded complete read dependencies for actual geometry, save inputs,
    // and retained source/target evidence; not caller-specified revisions.
    IReadOnlyList<NativeCombatExecutionRevision>? LoadBreathWeaponDeliveryReads(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request);
    bool CanReceiveBreathWeaponDeliveryAtomically(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request,
        NativeCombatTargetExecutionPlan candidate);
}

public sealed record NativeBreathWeaponCompletionRequest(NativeBreathWeaponDelivery Delivery,
    NativeCombatParentCompletionRequest Completion);

public interface INativeBreathWeaponCompletionAuthority : INativeCombatParentCompletionAuthority
{
    // Verify the retained paid activation and complete frozen geometry/target
    // membership, actual save and damage receipts for every delivery child,
    // and exact closed history; no new attack opportunity or use expenditure.
    bool AuthorizesBreathWeaponCompletion(NativeCatalogSnapshot catalog,
        NativeCombatEventState events, NativeBreathWeaponCompletionRequest request);
    bool CanReceiveBreathWeaponCompletionAtomically(NativeCatalogSnapshot catalog,
        NativeCombatEventState events, NativeBreathWeaponCompletionRequest request,
        NativeCombatParentCompletionPlan candidate);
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
        var candidate = StageActivation(catalog, actor, events, request, profile, resource,
            basis.ResourceOwnerId, basis.ResourceRevision, basis.ReadRevisions, authority, authority);
        if (candidate.Status != "ready-for-owner-commit") return candidate;
        return authority.CanReceiveBreathWeaponActivationAtomically(catalog, actor, events, request, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Attack slot, use and activation receipt must commit together.");
    }

    // Shared payment composition; the source-specific adapters establish
    // the actual acquired profile, eligibility and payment kind first.
    internal static NativeBreathWeaponActivationPlan StageActivation(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeBreathWeaponActivationRequest request,
        NativeBreathWeaponProfile profile, NativeResource resource, string resourceOwnerId, long resourceRevision,
        IReadOnlyList<NativeCombatExecutionRevision> reads, INativeCombatActivityAuthority activityAuthority,
        INativeCombatEventAuthority eventAuthority, string? creatureDefinitionId = null)
    {
        NativeBreathWeaponActivationPlan Fail(string status, string reason) => new(status, Reason: reason);
        var payment = request.Payment;
        var cp = request.Checkpoint;
        if (resource.Current is not int balance)
            return Fail("invalid-input", "Actual current resource balance required.");
        var spend = NativeResourceResolution.Spend(resource, balance, 1);
        if (spend.Status != "resolved") return Fail(spend.Status, "Breath Weapon use unavailable.");
        var paid = NativeCombatCommitmentResolution.Plan(actor, events, payment, cp, activityAuthority, eventAuthority);
        if (paid.Status != "resolved" || paid.Activity is not { } next || paid.Events is not { } advanced)
            return Fail(paid.Status, paid.Reason ?? "Activity payment rejected.");
        var revisions = new List<NativeCombatExecutionRevision>
        {
            new("activity", actor.ActorId, actor.Revision, next.Revision),
            new("events", events.EncounterId, events.Revision, advanced.Revision),
            new("resource", resourceOwnerId, resourceRevision, resourceRevision + 1)
        };
        foreach (var read in reads.Concat(paid.AttackCapacityReadRevisions ?? []))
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
        return new("ready-for-owner-commit", next, advanced, spend,
            new(request, profile, envelope, creatureDefinitionId));
    }

    private static bool ValidDelivery(NativeCatalogSnapshot catalog, NativeCombatEventState events,
        NativeBreathWeaponDelivery delivery)
    {
        if (delivery is not { Commitment: { } commitment, Targets: { Count: > 0 and <= 100 } targets } ||
            commitment.Profile is not { } profile || !NativeSaveDamageReceiving.Valid(profile.Damage) ||
            commitment.Envelope is not { } envelope ||
            commitment.Activation is not { Payment: { } payment,
                Checkpoint: { Operation: NativeCombatEventOperation.Provisional } activation } ||
            (commitment.CreatureDefinitionId is null
                ? payment.Kind != NativeCombatActivityKind.ReplaceAttack || payment.Payment != NativeCombatPayment.AttackSlot
                : !Id(commitment.CreatureDefinitionId) || payment.Kind != NativeCombatActivityKind.Action ||
                    payment.Payment != NativeCombatPayment.PrimaryAction) ||
            envelope.RulesetId != catalog.RulesetId || envelope.Fingerprint != catalog.Fingerprint ||
            envelope.EncounterId != events.EncounterId || envelope.ActorId != payment.ActorId ||
            envelope.SourceId != profile.GrantId || envelope.SourceId != payment.SourceId ||
            envelope.ActivityId != payment.EventId || envelope.OperationId != payment.EventId ||
            envelope.CheckpointId != activation.CommandId ||
            envelope.NewReceiptIds is not { Count: 3 } receiptIds ||
            !receiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(
                new[] { payment.EventId, activation.CommandId, activation.EvidenceId! }) ||
            targets.Any(t => t is null || !Id(t.TargetId) || !Id(t.ActivityId) || !Id(t.SaveEventId)) ||
            targets.Select(t => t.TargetId).Distinct(StringComparer.Ordinal).Count() != targets.Count ||
            targets.SelectMany(t => new[] { t.ActivityId, t.SaveEventId }).Distinct(StringComparer.Ordinal).Count() != 2 * targets.Count ||
            targets.Any(t => receiptIds.Contains(t.ActivityId, StringComparer.Ordinal) ||
                receiptIds.Contains(t.SaveEventId, StringComparer.Ordinal)))
            return false;
        return true;
    }

    public static NativeCombatTargetExecutionPlan PlanTarget(NativeCatalogSnapshot catalog,
        NativeCombatHealthExecutionState state, NativeBreathWeaponTargetRequest request,
        INativeBreathWeaponDeliveryAuthority authority)
    {
        NativeCombatTargetExecutionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request?.Delivery is not { } delivery || !ValidDelivery(catalog, state.Events, delivery) ||
            request.Mapping is not { Actor: { } actor, Target: { } target } ||
            request.Health is not { Checkpoint: { } checkpoint } ||
            request.Save is not { } save ||
            delivery.Commitment.Activation is not { Payment: { } payment, Checkpoint: { } activation } ||
            actor.CombatantId != payment.ActorId ||
            state.Events.Stack is not { Count: >= 2 } stack ||
            stack[^2].Opening.ActivityId != payment.EventId ||
            stack[^2].ProvisionalEvidenceId != activation.EvidenceId ||
            !delivery.Targets.Any(t => t.TargetId == target.TargetId &&
                t.ActivityId == checkpoint.ActivityId && t.SaveEventId == save.EventId) ||
            !authority.AuthorizesBreathWeaponDelivery(catalog, state, request) ||
            authority.LoadBreathWeaponDeliveryReads(catalog, state, request) is not { } reads)
            return Fail("unauthorized", "Actual committed breath, complete area targets and unconsumed target delivery required.");
        var profile = delivery.Commitment.Profile;
        var result = NativeSaveDamageReceiving.Plan(catalog, profile.Damage, payment.EventId, profile.GrantId,
            request.Mapping, request.MappingRevision, state, request.Save, request.DamageRolls, request.Health, authority, reads);
        if (result.Status != "ready-for-owner-commit") return result;
        return authority.CanReceiveBreathWeaponDeliveryAtomically(catalog, state, request, result)
            ? result : Fail("owner-transaction-unavailable", "Exact paid delivery and all save/damage consequences must commit together.");
    }

    /// <summary>Complete the ordinary area delivery after each actual target
    /// child resolves and closes. The parent's paid opportunity and use
    /// remain historical. Existing event reevaluation and After windows apply.
    /// This bounded ordinary path does not invent a disposition for interrupted,
    /// delayed, cancelled, or newly ineligible targets.</summary>
    public static NativeCombatParentCompletionPlan PlanCompletion(NativeCatalogSnapshot catalog,
        NativeCombatEventState events, NativeBreathWeaponCompletionRequest request,
        INativeBreathWeaponCompletionAuthority authority)
    {
        NativeCombatParentCompletionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (request?.Delivery is not { } delivery || !ValidDelivery(catalog, events, delivery) ||
            request.Completion is not { Checkpoint: { } cp } completion ||
            delivery.Commitment.Activation is not { Payment: { } payment, Checkpoint: { } activation } ||
            completion.ActorId != payment.ActorId || completion.SourceId != payment.SourceId ||
            cp.ActivityId != payment.EventId ||
            (cp.Operation != NativeCombatEventOperation.Close &&
                !(cp.Operation == NativeCombatEventOperation.Resolve && cp.Outcome == NativeCombatEventOutcome.Completed)) ||
            events.Stack?.LastOrDefault() is not { } frame ||
            frame.Opening.ActivityId != payment.EventId ||
            frame.ProvisionalEvidenceId != activation.EvidenceId ||
            completion.ExpectedOpportunityIds is not { } expected ||
            expected.Count != delivery.Targets.Count ||
            !expected.ToHashSet(StringComparer.Ordinal).SetEquals(delivery.Targets.Select(t => t.ActivityId)) ||
            completion.Constituents is not { } histories || histories.Count != delivery.Targets.Count)
            return Fail("invalid-input", "Exact paid area and complete closed target history required.");

        // Existing parent-completion correlation is reused for delivery child
        // identities. A child's commitment receipt is its actual committed
        // damage operation, not an additional paid Attack Action opportunity.
        foreach (var history in histories)
        {
            if (history is not { Disposition: NativeCombatConstituentDisposition.Completed,
                    OpportunityIds: { Count: 1 } ids, ClosedEvent: { Opening: { } opening } closed } ||
                ids[0] != opening.ActivityId || history.CommitmentReceiptId != opening.ActivityId ||
                opening.SourceId != payment.SourceId ||
                !delivery.Targets.Any(t => t.ActivityId == opening.ActivityId) ||
                delivery.Targets.Any(t => t.SaveEventId == history.DispositionReceiptId ||
                    t.SaveEventId == history.ClosureReceiptId || t.SaveEventId == opening.EvidenceId ||
                    t.SaveEventId == closed.ProvisionalEvidenceId || t.SaveEventId == closed.ResolutionEvidenceId ||
                    t.SaveEventId == closed.ReevaluationEvidenceId))
                return Fail("invalid-input", "Each target needs its exact committed and closed delivery child.");
        }
        if (delivery.Targets.Any(t => t.SaveEventId == cp.CommandId || t.SaveEventId == cp.EvidenceId) ||
            !authority.AuthorizesBreathWeaponCompletion(catalog, events, request))
            return Fail("unauthorized", "Complete historical area delivery, save receipts and current parent required.");
        var plan = NativeCombatParentCompletion.Plan(events, completion, authority);
        if (plan.Status != "ready-for-owner-commit") return plan;
        return authority.CanReceiveBreathWeaponCompletionAtomically(catalog, events, request, plan)
            ? plan : Fail("owner-transaction-unavailable", "Area completion must receive all exact historical target dispositions atomically.");
    }
}
