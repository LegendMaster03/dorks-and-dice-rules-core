using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Non-equipment adjustments are already selected and scoped by their
// actual source owners (including their own stacking/exception rules).
// Timed equipment retains its existing source-specific receiving. Other
// owner-verified active canonical Speed traits use the same component reducer.
public enum NativeMovementSpeedOperation { Add, Multiply, Cap }
public sealed record NativeMovementSpeedAdjustment(string SourceId, string OccurrenceId,
    NativeMovementSpeedOperation Operation, decimal Value);
public sealed record NativeMovementSpeedRequest(string EncounterId, string ActorId, string EventId,
    string MovementModeId, long ExpectedActivityRevision, NativeCombatTimedActivityScope Scope,
    decimal BaseSpeed, IReadOnlyList<NativeMovementSpeedAdjustment> Adjustments,
    IReadOnlyList<string> EffectiveConditionIds, NativeEffectContext? ConditionFacts = null,
    int? ExhaustionLevel = null,
    IReadOnlyList<NativeMovementSpeedTraitOccurrence>? TraitSpeedEffects = null);
internal sealed record NativeMovementSpeedPlan(string Status, decimal? EffectiveSpeed = null,
    decimal? BeforeTimedSpeed = null, NativeEquipmentTimedUsePlan? Timed = null, string? Reason = null,
    IReadOnlyList<NativeCombatExecutionRevision>? TraitReadRevisions = null);
public interface INativeMovementSpeedAuthority : INativeEquipmentTimedUseAuthority
{
    // Verify actual movement-mode base Speed; every applicable source,
    // occurrence, adjustment, hard cap, condition identity and level,
    // source-relative predicate, live equipment effects and revision. No
    // duplicate condition/mastery modifiers in the ordinary adjustments.
    // TraitSpeedEffects are complete owner-verified active non-equipment
    // occurrences, not an assertion of permission to acquire or use mastery.
    // Verify their identity, duration, applicability and source revisions.
    // The query is a read dependency, not an independent movement grant.
    bool AuthorizesSpeed(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        long effectRevision, NativeMovementSpeedRequest request);
}

/// <summary>The existing movement owner supplies current personal acquisitions,
/// the exhaustive applicable movement occurrence subset for the requested mode,
/// and its other applicable base Speed (Origin, equipment or current form).
/// Null other base means verified absence, not an unknown or missing input.
/// Other adjustments remain subject to the ordinary movement authority.</summary>
public sealed record NativePersonalTraitMovementEvidence(NativeMovementSpeedRequest Request,
    Guid CharacterId, long CharacterRevision, NativeCharacterProjection Projection,
    IReadOnlyList<string> ApplicableGrantIds, decimal? OtherBaseSpeed,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public interface INativePersonalTraitMovementAuthority : INativeMovementSpeedAuthority
{
    // Independent of the caller's choice of structured or legacy inputs.
    bool RequiresPersonalTraitMovement(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        string eventId);
    NativePersonalTraitMovementEvidence? LoadPersonalTraitMovement(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeMovementSpeedRequest request);
}

internal static class NativeMovementSpeedResolution
{
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;
    private static NativeMovementSpeedPlan Fail(string status, string reason) => new(status, Reason: reason);
    internal static NativeMovementSpeedPlan Plan(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        long effectRevision, NativeMovementSpeedRequest r, INativeMovementSpeedAuthority authority)
    {
        if (!NativeCombatActivityResolution.Valid(actor) || r.EncounterId != actor.EncounterId ||
            r.ActorId != actor.ActorId || !Id(r.EventId) || !Id(r.MovementModeId) ||
            effectRevision is < 0 or long.MaxValue || r.Scope is not { Effects: { Count: <= 4096 } } scope ||
            !Id(scope.EffectOwnerId) || r.BaseSpeed is < 0 or > 1000000 ||
            r.Adjustments is null || r.Adjustments.Count > 1000 ||
            r.Adjustments.Any(a => a is null || !Id(a.SourceId) || !Id(a.OccurrenceId) ||
                a.SourceId is "trait.equipment.slow" or "trait.equipment.hamstring" ||
                a.SourceId.StartsWith("condition.", StringComparison.Ordinal) ||
                !Enum.IsDefined(a.Operation) || (a.Operation switch {
                    NativeMovementSpeedOperation.Add => a.Value is < -1000000 or > 1000000,
                    NativeMovementSpeedOperation.Multiply => a.Value is < 0 or > 1000000,
                    _ => a.Value is < 0 or > 1000000
                })) ||
            r.Adjustments.Select(a => (a.SourceId, a.OccurrenceId, a.Operation)).Distinct().Count() != r.Adjustments.Count ||
            r.EffectiveConditionIds is null || r.EffectiveConditionIds.Count > 128 ||
            r.EffectiveConditionIds.Any(id => !Id(id)) ||
            r.EffectiveConditionIds.Distinct(StringComparer.Ordinal).Count() != r.EffectiveConditionIds.Count)
            return Fail("invalid-input", "Exact base movement mode, complete applicable source adjustments and condition scope required.");
        if (scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (r.ExpectedActivityRevision != actor.Revision || scope.ExpectedEffectRevision != effectRevision)
            return Fail("stale-revision", "Current actor or effect owner revision changed.");
        if (!authority.AuthorizesSpeed(catalog, actor, effectRevision, r))
            return Fail("unauthorized", "Actual complete Speed inputs and current source evidence not verified.");

        IReadOnlyList<NativeCombatExecutionRevision>? traitReads = null;
        if (authority is INativePersonalTraitMovementAuthority personal &&
            personal.RequiresPersonalTraitMovement(catalog, actor, r.EventId))
        {
            if (personal.LoadPersonalTraitMovement(catalog, actor, r) is not { } evidence ||
                evidence.Request != r ||
                !NativeAcquiredPassiveTraits.TryReadPersonal(catalog, evidence.CharacterId,
                    evidence.CharacterRevision, evidence.Projection, out var possessed) ||
                !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(evidence.CharacterId,
                    evidence.CharacterRevision, evidence.ReadRevisions) ||
                evidence.ApplicableGrantIds is not { Count: <= 100 } applicable ||
                applicable.Distinct(StringComparer.Ordinal).Count() != applicable.Count ||
                applicable.Any(id => !possessed.Any(g => g.GrantId == id &&
                    g.Movement is { } term && r.MovementModeId == "movement." + term.Mode)) ||
                evidence.OtherBaseSpeed is < 0 or > 1000000)
                return Fail("personal-trait-movement-required", "Exact current movement grant and applicability evidence required.");

            var bases = possessed.Where(g => applicable.Contains(g.GrantId, StringComparer.Ordinal))
                .Select(g => (decimal)g.Movement!.BaseSpeedFeet).ToList();
            if (evidence.OtherBaseSpeed is decimal other) bases.Add(other);
            if (bases.Distinct().Count() != 1 || bases[0] != r.BaseSpeed)
                return Fail("unresolved-personal-movement", "Actual compatible base Speed is required; conflicting replacements need owner resolution.");
            traitReads = evidence.ReadRevisions.ToArray();
        }

        var otherSpeedComponents = new List<NativeMovementSpeedTraitComponent>();
        var otherSpeedEffects = r.TraitSpeedEffects ?? [];
        if (otherSpeedEffects.Count > 100 ||
            otherSpeedEffects.Any(e => e is null || !Id(e.TraitId) || !Id(e.SourceId) ||
                !Id(e.OccurrenceId) || e.ReadRevisions is not { Count: > 0 and <= 100 } ||
                e.ReadRevisions.Any(v => v is null || !Id(v.Domain) || !Id(v.OwnerId) ||
                    v.ExpectedRevision < 0 || v.CandidateRevision != v.ExpectedRevision) ||
                e.ReadRevisions.Select(v => (v.Domain, v.OwnerId)).Distinct().Count() != e.ReadRevisions.Count) ||
            otherSpeedEffects.Select(e => e.OccurrenceId).Distinct(StringComparer.Ordinal).Count() !=
                otherSpeedEffects.Count ||
            otherSpeedEffects.Any(e => scope.Effects.Any(t => t?.Occurrence?.Timing?.Id == e.OccurrenceId)) ||
            r.Adjustments.Any(a => otherSpeedEffects.Any(e => e.OccurrenceId == a.OccurrenceId)))
            return Fail("invalid-input", "Distinct canonical active trait occurrences must not duplicate ordinary adjustments or timed effects.");
        foreach (var effect in otherSpeedEffects)
        {
            if (!NativeMovementSpeedTrait.TryRead(catalog, effect.TraitId, out var component))
                return Fail("unsupported", "The active Speed trait component is not supported by this receiver.");
            otherSpeedComponents.Add(component);
            var merged = NativeCombatTimedActivity.MergeMovementReads(traitReads ?? [], effect.ReadRevisions);
            if (merged is null)
                return Fail("stale-revision", "Active Speed trait dependencies disagree.");
            traitReads = merged;
        }

        var condition = NativeConditionEffects.MovementSpeedFactors(catalog,
            r.EffectiveConditionIds, r.ConditionFacts, r.ExhaustionLevel);
        if (condition.Status != "resolved")
            return Fail(condition.Status, condition.Reason ?? "Applicable condition Speed factors unresolved.");
        try
        {
            // All ordinary additive terms precede the existing strongest
            // Slow and Hamstring. Flooring before Slow is equivalent
            // because Slow is nonpositive. Other multipliers commute with
            // Hamstring and must follow all additive terms.
            decimal beforeTimed = Math.Max(0m, r.BaseSpeed + r.Adjustments.Where(a =>
                a.Operation == NativeMovementSpeedOperation.Add).Sum(a => a.Value));
            var timed = NativeEquipmentTimedUse.Plan(new(r.EncounterId, r.EventId, r.ActorId,
                NativeEquipmentTimedUseKind.Speed, scope.Effects, ApplicableSpeed: beforeTimed), authority,
                catalog, otherSpeedComponents);
            if (timed.Status != "resolved" || timed.Speed is not decimal speed ||
                timed.ConsumedOccurrenceIds is not { Count: 0 } || timed.ExpiredOccurrenceIds is null)
                return Fail(timed.Status == "resolved" ? "invalid-input" : timed.Status,
                    timed.Reason ?? "Current timed Speed evidence unresolved.");
            decimal result = condition.HardZero ? 0m : checked(speed * condition.Multiplier);
            foreach (var adjustment in r.Adjustments.Where(a => a.Operation == NativeMovementSpeedOperation.Multiply))
                result = checked(result * adjustment.Value);
            foreach (var cap in r.Adjustments.Where(a => a.Operation == NativeMovementSpeedOperation.Cap))
                result = Math.Min(result, cap.Value);
            if (result > 1000000)
                return Fail("invalid-input", "Effective Speed exceeds the supported movement range.");
            return new("resolved", result, beforeTimed, timed, TraitReadRevisions: traitReads);
        }
        catch (OverflowException)
        {
            return Fail("invalid-input", "Speed composition exceeds the supported numeric range.");
        }
    }
}

internal sealed record NativeMovementConditionSpeedFactors(string Status,
    decimal Multiplier = 1m, bool HardZero = false, string? Reason = null);

public static partial class NativeConditionEffects
{
    // Reuse the canonical condition effect reader and predicate evaluator.
    // Do not flatten a source-relative condition to an unverified modifier.
    internal static NativeMovementConditionSpeedFactors MovementSpeedFactors(NativeCatalogSnapshot catalog,
        IReadOnlyList<string> conditionIds, NativeEffectContext? facts, int? exhaustionLevel)
    {
        const string exhaustion = "condition.exhaustion";
        bool hasExhaustion = conditionIds.Contains(exhaustion, StringComparer.Ordinal);
        if (hasExhaustion ? exhaustionLevel is not (>= 1 and <= 6) : exhaustionLevel is not null)
            return new("evidence-required", Reason: "Exact current exhaustion level required only for active exhaustion.");
        var issues = new List<NativeIssue>();
        var effects = Effects(catalog, conditionIds.Where(id => id != exhaustion).ToArray(), issues).ToList();
        if (hasExhaustion)
        {
            if (!catalog.TryGetById(exhaustion, out var definition) || definition?.Category != "leveled-condition" ||
                !definition.Definition.TryGetProperty("levels", out var levels) || levels.ValueKind != JsonValueKind.Array)
                return new("unsupported", Reason: "Native exhaustion level definitions unavailable.");
            foreach (var level in levels.EnumerateArray())
            {
                if (level.ValueKind != JsonValueKind.Object || ReadInt(level, "level") is not int number ||
                    !level.TryGetProperty("effects", out var entries) || entries.ValueKind != JsonValueKind.Array)
                    return new("unsupported", Reason: "Native exhaustion effect definition unresolved.");
                if (number <= exhaustionLevel!.Value)
                    effects.AddRange(entries.EnumerateArray().Select(e => (exhaustion, e)));
            }
        }
        if (issues.Count != 0) return new("unsupported", Reason: "Native condition effect definitions unresolved.");
        decimal multiplier = 1m;
        bool hardZero = false;
        foreach (var (_, effect) in effects)
        {
            if (effect.ValueKind != JsonValueKind.Object)
                return new("unsupported", Reason: "Native condition effect definition invalid.");
            if (ReadString(effect, "type") != "speed") continue;
            bool? applies = Predicate(effect, facts);
            if (applies is null) return new("evidence-required", Reason: "Applicable condition Speed predicate unresolved.");
            if (applies == false) continue;
            if (ReadString(effect, "operation") == "set" && ReadInt(effect, "value") == 0)
                hardZero = true;
            else if (ReadString(effect, "operation") == "multiply" &&
                effect.TryGetProperty("factor", out var factor) && factor.ValueKind == JsonValueKind.Number &&
                factor.TryGetDecimal(out var value) && value is >= 0 and <= 1)
                multiplier *= value;
            else return new("unsupported", Reason: "Condition Speed operation requires its actual specialized receiver.");
        }
        return new("resolved", multiplier, hardZero);
    }
}
