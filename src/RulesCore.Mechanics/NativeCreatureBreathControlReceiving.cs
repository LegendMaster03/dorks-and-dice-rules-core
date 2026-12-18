using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCreatureBreathControlEvidence(
    string? EffectOccurrenceId = null, NativeEffectBoundary? TargetNextEnd = null, bool Suppressed = false);

/// <summary>Verify exact current recipient, suppression/immunity, unused
/// occurrence and the recipient's next logical end against the encounter.
/// The host must be able to receive the resulting effect and shared breath
/// spend atomically with all its required on-apply and lifecycle changes.</summary>
public interface INativeCreatureBreathControlAuthority : INativeCreatureBreathAuthority
{
    bool AuthorizesControlTarget(NativeCatalogSnapshot catalog, NativeCreatureBreathRequest request,
        NativeCreatureLevelAbility ability, NativeCreatureBreathTarget target, NativeCreatureBreathControlEvidence evidence);
}

/// <summary>Scoped roll grant for the owner of a later verified attack. It
/// does not affect other roll channels or create an attack authorization.</summary>
public sealed record NativeBreathControlRollGrant(NativeRollMode Mode, NativeCombatAttackSourceKind SourceKind, string AbilityId)
{
    public bool AppliesTo(NativeCombatAttackSourceKind verifiedSourceKind, string verifiedAbilityId) =>
        SourceKind == verifiedSourceKind && AbilityId == verifiedAbilityId;
}

public sealed record NativeCreatureBreathControlPlan(string Status,
    NativeEffectTimingOccurrence? Timing = null, NativeConditionOccurrenceChange? Condition = null,
    NativeMovementSpeedAdjustment? Speed = null, NativeBreathControlRollGrant? Roll = null);

internal static class NativeCreatureBreathControlReceiving
{
    internal static bool TryPlan(NativeCatalogSnapshot catalog, NativeCreatureBreathRequest request,
        NativeCreatureLevelAbility ability, NativeCreatureBreathTarget target, INativeCreatureBreathControlAuthority authority,
        out NativeCreatureBreathControlPlan? plan)
    {
        plan = null;
        if (target.ControlEvidence is not { } evidence || request.ControlActivatedAtSeconds is not decimal activated ||
            ability.Control is not { } effect)
            return false;
        if (evidence.Suppressed)
        {
            if (evidence.EffectOccurrenceId is not null || evidence.TargetNextEnd is not null ||
                !authority.AuthorizesControlTarget(catalog, request, ability, target, evidence)) return false;
            plan = new("suppressed");
            return true;
        }
        if (!Id(evidence.EffectOccurrenceId) || evidence.EffectOccurrenceId == request.EventId ||
            evidence.EffectOccurrenceId == request.ActionReceiptId || evidence.EffectOccurrenceId == request.UsageOccurrenceId ||
            evidence.TargetNextEnd is not { Phase: NativeEffectBoundaryPhase.End } deadline ||
            deadline.ActorId != target.TargetId || !Id(deadline.OccurrenceId) ||
            !authority.AuthorizesControlTarget(catalog, request, ability, target, evidence))
            return false;

        string occurrenceId = evidence.EffectOccurrenceId!;
        string sourceId = "creature-ability." + ability.Id;
        var criteria = new List<NativeEffectTerminationCriterion>
        {
            new("target-next-end", NativeEffectCriterionKind.TurnBoundary, Boundary: deadline)
        };
        if (effect.Kind == "sleep")
        {
            criteria.Add(new("damage-wakes", NativeEffectCriterionKind.Condition, RequirementId: "recipient-takes-damage"));
            criteria.Add(new("action-wakes", NativeEffectCriterionKind.ExplicitTermination, RequirementId: "adjacent-creature-wakes-with-action"));
        }
        var timing = new NativeEffectTimingOccurrence(occurrenceId, request.EncounterId, sourceId,
            request.EventId, target.TargetId, request.EventId, activated, criteria.AsReadOnly());
        string? conditionId = effect.Kind switch
        {
            "sleep" => "condition.unconscious",
            "paralyze" => "condition.paralyzed",
            _ => null
        };
        if (conditionId is not null && (!catalog.TryGetById(conditionId, out var condition) ||
            condition?.Category != "condition")) return false;
        plan = effect.Kind switch
        {
            "sleep" or "paralyze" => new("planned", timing,
                Condition: new(new(target.TargetId, conditionId!, occurrenceId), Add: true)),
            "slow" => new("planned", timing,
                Speed: new(sourceId, occurrenceId, NativeMovementSpeedOperation.Multiply, 0.5m)),
            "weaken" => new("planned", timing,
                Roll: new(NativeRollMode.Disadvantage, NativeCombatAttackSourceKind.Weapon, "strength")),
            _ => null
        };
        return plan is not null;
    }

    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
}
