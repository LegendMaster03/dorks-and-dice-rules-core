using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCreatureBreathTarget(string TargetId, NativeVerifiedSavingThrowRequest Save,
    NativeCombatDamageGroup? DamageDefenses = null, IReadOnlyList<int>? GeneralReduction = null,
    decimal? ClearPushFeet = null, bool BlockedBySolidObstruction = false,
    NativeCreatureBreathControlEvidence? ControlEvidence = null);

public sealed record NativeCreatureBreathRequest(string EncounterId, string EventId, string AreaPlacementId,
    string AbilityId, NativeEffectiveCreatureRequest Creature, string ActionReceiptId,
    string UsageOccurrenceId, long UsageRevision, int PreviouslySpent,
    IReadOnlyList<int> DamageRolls, IReadOnlyList<NativeCreatureBreathTarget> Targets,
    decimal? ControlActivatedAtSeconds = null);

public interface INativeCreatureBreathAuthority : INativeSavingThrowAuthority
{
    // The encounter owner must verify the live creature/level and applicable
    // capability, action receipt, exact area and complete roster, shared use
    // revision/non-replay, and all recipient defenses, rolls and push evidence.
    // This contract never authorizes a client-provided state snapshot.
    bool AuthorizesBreath(NativeCatalogSnapshot catalog, NativeCreatureBreathRequest request,
        NativeCreatureLevelAbility ability);
}

public sealed record NativeCreatureBreathTargetPlan(string TargetId, NativeVerifiedSavingThrowResult Save,
    NativeGroupedCombatDamageResult? Damage = null, NativeSpatialDisplacementResult? Displacement = null,
    NativeCreatureBreathControlPlan? Control = null);

public sealed record NativeCreatureBreathPlan(string Status,
    IReadOnlyList<NativeCreatureBreathTargetPlan>? Targets = null, string? UsageGroupId = null,
    int? NextSpent = null, int? LingeringDamageDieFaces = null, string? Reason = null);

/// <summary>Verified candidate only. The encounter owner must atomically receive
/// action/use changes, health, positions and any area occurrence under the same
/// revision. No host endpoint or alternative persistent combat store.</summary>
public static class NativeCreatureBreathResolution
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;

    public static NativeCreatureBreathPlan Plan(NativeCatalogSnapshot catalog, NativeCreatureBreathRequest r,
        INativeCreatureBreathAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(r);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeCreatureBreathPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (r.Creature is not { } creature || !Id(r.EncounterId) || !Id(r.EventId) ||
            !Id(r.AreaPlacementId) || !Id(r.AbilityId) || !Id(r.ActionReceiptId) ||
            !Id(r.UsageOccurrenceId) || r.UsageRevision is < 0 or long.MaxValue || r.PreviouslySpent < 0 ||
            r.DamageRolls is null || r.Targets is null || r.Targets.Count > 100 ||
            r.Targets.Any(x => x is null || !Id(x.TargetId) || x.TargetId == creature.OccurrenceId) ||
            r.Targets.Select(t => t.TargetId).Distinct(StringComparer.Ordinal).Count() != r.Targets.Count)
            return Fail("invalid-input", "Exact paid activity, area, use revision and distinct current targets required.");

        var projection = new NativeCreatureProjector(catalog).ProjectEffective(creature);
        var ability = projection.LevelAbilities?.SingleOrDefault(a => a.Id == r.AbilityId);
        if (projection.Status != "partial" || ability is null)
            return Fail("unavailable", "Selected breath is not present at the verified creature level.");
        if (!authority.AuthorizesBreath(catalog, r, ability))
            return Fail("unauthorized", "Current area, capability, action and spend evidence not verified.");
        if (r.PreviouslySpent >= ability.UsesPerEncounter)
            return Fail("usage-exhausted", "The shared breath use is exhausted.");
        if (ability.MaximumTargets is int limit && r.Targets.Count > limit)
            return Fail("target-limit-exceeded", "Choose only the authored number of eligible creatures in the breath's area.");
        var controlAuthority = authority as INativeCreatureBreathControlAuthority;
        if (ability.Control is not null && controlAuthority is null)
            return Fail("not-integrated", "Control breath requires a receiver for the entire effect and its expiry.");
        if (ability.Control is null ? r.ControlActivatedAtSeconds is not null : r.ControlActivatedAtSeconds is not >= 0)
            return Fail("invalid-input", "Control breath requires the verified game-world activation clock only for control.");
        var effectIds = r.Targets.Select(t => t.ControlEvidence?.EffectOccurrenceId).OfType<string>().ToArray();
        if (effectIds.Distinct(StringComparer.Ordinal).Count() != effectIds.Length)
            return Fail("invalid-input", "Each affected recipient requires a distinct effect occurrence.");
        if (r.DamageRolls.Count != (ability.DamageDice ?? 0) ||
            r.DamageRolls.Any(roll => roll < 1 || roll > ability.DamageDieFaces))
            return Fail("invalid-input", "One exact shared damage roll for the chosen profile is required.");

        var plans = new List<NativeCreatureBreathTargetPlan>();
        foreach (var target in r.Targets)
        {
            var save = target.Save;
            if (save is null || save.EncounterId != r.EncounterId || save.EventId != r.EventId ||
                save.ActorId != target.TargetId || save.SourceId != "creature-ability." + ability.Id ||
                save.Dc != ability.SaveDc || save.SaveId != ability.SaveId ||
                (ability.PushFeet is null && (target.ClearPushFeet is not null || target.BlockedBySolidObstruction)) ||
                (ability.DamageTypeId is null && (target.DamageDefenses is not null || target.GeneralReduction is not null)) ||
                (ability.Control is null && target.ControlEvidence is not null))
                return Fail("invalid-input", "Each save and consequence must match the chosen breath and recipient.");
            var outcome = NativeVerifiedSavingThrow.Resolve(catalog, save, authority);
            if (outcome.Status != "resolved" || outcome.Succeeded is null)
                return Fail(outcome.Status, outcome.Reason ?? "Target save is not settled.");
            if (outcome.Succeeded == true)
            {
                if (target.ControlEvidence is not null)
                    return Fail("invalid-input", "Successful saves do not create a control effect.");
                plans.Add(new(target.TargetId, outcome));
                continue;
            }
            if (ability.Control is not null)
            {
                if (!NativeCreatureBreathControlReceiving.TryPlan(catalog, r, ability, target, controlAuthority!, out var control))
                    return Fail("control-evidence-required", "Require exact recipient suppression or a verified unused occurrence and expiry.");
                plans.Add(new(target.TargetId, outcome, Control: control));
            }
            else if (ability.DamageTypeId is { } element)
            {
                if (target.DamageDefenses is not { } defense || defense.DamageTypeId != element ||
                    defense.Contributions is not { Count: 0 })
                    return Fail("invalid-input", "A verified damage defense for the authored element is required.");
                var damage = NativeGroupedCombatDamage.Resolve([defense with { Contributions = r.DamageRolls }],
                    target.GeneralReduction);
                if (damage.Status != "resolved")
                    return Fail(damage.Status, damage.Reason ?? "Damage mitigation is unresolved.");
                plans.Add(new(target.TargetId, outcome, Damage: damage));
            }
            else if (ability.PushFeet is int requested && target.ClearPushFeet is decimal clear)
            {
                var push = NativeSpatialResolution.ForcedDisplacement(requested, clear, target.BlockedBySolidObstruction);
                if (push.Status != "resolved")
                    return Fail(push.Status, push.Reason ?? "Forced displacement is unresolved.");
                plans.Add(new(target.TargetId, outcome, Displacement: push));
            }
            else return Fail("invalid-input", "A verified displacement path is required on a failed save.");
        }
        return new("planned", plans.AsReadOnly(), ability.UsageGroupId, r.PreviouslySpent + 1,
            ability.LingeringDamageDieFaces);
    }
}
