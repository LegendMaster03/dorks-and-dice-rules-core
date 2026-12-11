using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Source-neutral matching of an already active canonical component against
// one verified roll. An activation owner supplies its bound target/source;
// this kernel does not verify possession, timing, payment or consume state.
internal enum NativeTraitRollWindow { Attack, AbilityCheck, SavingThrow }
internal enum NativeTraitRollRestriction { Any, Target, PhysicalAbility, SourceOccurrence }
internal sealed record NativeTraitRollComponent(NativeRollMode Mode,
    NativeTraitRollWindow Window, NativeTraitRollRestriction Restriction)
{
    internal bool Matches(NativeTraitRollWindow window, string? ability, string? target,
        string? sourceOccurrence, string? restrictedTarget, string? restrictedSource) =>
        Window == window && (Restriction switch
        {
            NativeTraitRollRestriction.Any => true,
            NativeTraitRollRestriction.Target => !string.IsNullOrWhiteSpace(restrictedTarget) &&
                target == restrictedTarget,
            NativeTraitRollRestriction.PhysicalAbility => ability is "strength" or "dexterity",
            NativeTraitRollRestriction.SourceOccurrence => !string.IsNullOrWhiteSpace(restrictedSource) &&
                sourceOccurrence == restrictedSource,
            _ => false
        });
}

internal static class NativeTraitRollMode
{
    internal static bool Supports(string id) => id is "trait.equipment.sap" or
        "trait.equipment.vex" or "trait.equipment.concussive-blow" or "trait.equipment.focused-strike";

    internal static bool TryRead(NativeCatalogSnapshot? catalog, string id,
        [NotNullWhen(true)] out NativeTraitRollComponent? component)
    {
        component = null;
        if (!Supports(id) || catalog is null || !catalog.TryGetById(id, out var trait) ||
            !NativeTraitDefinitionCatalog.IsTrait(trait) ||
            trait.Definition.EnumerateObject().Count(p => p.Name == "rollModeEffect") != 1 ||
            !trait.Definition.TryGetProperty("rollModeEffect", out var value) ||
            value.ValueKind != JsonValueKind.Object ||
            value.EnumerateObject().Count() != 4 ||
            value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 4)
            return false;
        string? Read(string key) => value.TryGetProperty(key, out var field) &&
            field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        if (Read("consumption") != "next-matching-roll") return false;
        var shape = (Read("mode"), Read("window"), Read("restriction"));
        component = id switch
        {
            "trait.equipment.sap" when shape == ("disadvantage", "attack", "any") =>
                new(NativeRollMode.Disadvantage, NativeTraitRollWindow.Attack, NativeTraitRollRestriction.Any),
            "trait.equipment.vex" when shape == ("advantage", "attack", "target") =>
                new(NativeRollMode.Advantage, NativeTraitRollWindow.Attack, NativeTraitRollRestriction.Target),
            "trait.equipment.concussive-blow" when shape == ("disadvantage", "ability-check", "physical-ability") =>
                new(NativeRollMode.Disadvantage, NativeTraitRollWindow.AbilityCheck, NativeTraitRollRestriction.PhysicalAbility),
            "trait.equipment.focused-strike" when shape == ("advantage", "attack", "source-occurrence") =>
                new(NativeRollMode.Advantage, NativeTraitRollWindow.Attack, NativeTraitRollRestriction.SourceOccurrence),
            _ => null
        };
        return component is not null;
    }
}


/// <summary>One active non-equipment occurrence already established in the
/// actual timed-effect owner. Source identity and activation remain distinct
/// from the canonical trait. No synthetic weapon, use receipt or acquisition.</summary>
public sealed record NativeActiveTraitRollObservation(string TraitId,
    NativeEffectTimingOccurrence Occurrence, NativeEffectTimingObservation Timing,
    string? RestrictedTargetId = null, string? RestrictedSourceOccurrenceId = null);

public sealed record NativeActiveTraitRollScope(string RulesetId, string Fingerprint,
    string EffectOwnerId, long EffectRevision, NativeEquipmentTimedUseRequest Roll);

public sealed record NativeActiveTraitRollEvidence(NativeActiveTraitRollScope Scope,
    IReadOnlyList<NativeActiveTraitRollObservation> Occurrences,
    string? ActualRollSourceOccurrenceId = null);

/// <summary>Extension of the existing timed-effect owner, not a separate
/// authority or ledger. Restore the complete current active non-equipment
/// subset, including verified absence, at the same actual owner/revision.
/// Verify source grants, activation/payment, duration, bound restrictions,
/// and actual roll source occurrence (including non-equipment attacks).
/// The existing atomic receiving operation commits all consumed and expired
/// occurrence IDs, including these, with the exact roll receipt.</summary>
public interface INativeActiveTraitRollAuthority : INativeEquipmentTimedUseAuthority
{
    NativeActiveTraitRollEvidence? LoadActiveTraitRoll(NativeActiveTraitRollScope scope);
}

internal static class NativeActiveTraitRollReceiving
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;

    internal static NativeEquipmentTimedUsePlan Plan(NativeCatalogSnapshot catalog,
        string effectOwnerId, long revision, NativeEquipmentTimedUseRequest request,
        INativeEquipmentTimedUseAuthority authority)
    {
        var ordinary = NativeEquipmentTimedUse.Plan(request, authority, catalog);
        if (ordinary.Status != "resolved" || authority is not INativeActiveTraitRollAuthority owner)
            return ordinary;
        NativeEquipmentTimedUsePlan Fail(string status, string reason) => new(status, Reason: reason);
        if (!Id(effectOwnerId) || revision is < 0 or long.MaxValue ||
            request.Kind is not (NativeEquipmentTimedUseKind.Attack or
                NativeEquipmentTimedUseKind.AbilityCheck or NativeEquipmentTimedUseKind.SavingThrow))
            return Fail("invalid-input", "Exact current roll and existing effect owner required.");
        var scope = new NativeActiveTraitRollScope(catalog.RulesetId, catalog.Fingerprint,
            effectOwnerId, revision, request);
        if (owner.LoadActiveTraitRoll(scope) is not { } evidence || evidence.Scope != scope ||
            evidence.Occurrences is not { Count: <= 100 } occurrences ||
            (evidence.ActualRollSourceOccurrenceId is not null &&
                (!Id(evidence.ActualRollSourceOccurrenceId) || request.Kind != NativeEquipmentTimedUseKind.Attack)) ||
            occurrences.Any(x => x is null || x.Occurrence is null || x.Timing is null ||
                !Id(x.TraitId) || !Id(x.Occurrence.Id)) ||
            occurrences.Select(x => x.Occurrence.Id).Distinct(StringComparer.Ordinal).Count() != occurrences.Count ||
            occurrences.Any(x => request.Effects.Any(e => e.Occurrence.Timing.Id == x.Occurrence.Id)))
            return Fail("active-trait-roll-evidence-required", "Exact complete owner-restored active trait observations required.");

        var consumed = ordinary.ConsumedOccurrenceIds!.ToList();
        var expired = ordinary.ExpiredOccurrenceIds!.ToList();
        bool advantage = ordinary.Advantage, disadvantage = ordinary.Disadvantage;
        var window = request.Kind switch
        {
            NativeEquipmentTimedUseKind.Attack => NativeTraitRollWindow.Attack,
            NativeEquipmentTimedUseKind.AbilityCheck => NativeTraitRollWindow.AbilityCheck,
            _ => NativeTraitRollWindow.SavingThrow
        };
        foreach (var entry in occurrences)
        {
            var effect = entry.Occurrence;
            if (!NativeTraitRollMode.TryRead(catalog, entry.TraitId, out var component) ||
                effect.ScopeId != request.EncounterId || effect.TargetId != request.ActorId ||
                entry.Timing.ScopeId != request.EncounterId || entry.Timing.EventId != request.EventId ||
                (component.Restriction == NativeTraitRollRestriction.Target
                    ? !Id(entry.RestrictedTargetId) : entry.RestrictedTargetId is not null) ||
                (component.Restriction == NativeTraitRollRestriction.SourceOccurrence
                    ? !Id(entry.RestrictedSourceOccurrenceId) : entry.RestrictedSourceOccurrenceId is not null))
                return Fail("active-trait-roll-evidence-required", "Canonical component, exact recipient and bound restrictions required.");
            var timing = NativeEffectTiming.Evaluate(effect, entry.Timing, authority);
            if (timing.Status == "terminate")
            {
                expired.Add(effect.Id);
                continue;
            }
            if (timing.Status != "retain")
                return Fail(timing.Status, timing.Reason ?? "Active trait timing unresolved.");
            if (component.Window == window && component.Restriction == NativeTraitRollRestriction.SourceOccurrence &&
                evidence.ActualRollSourceOccurrenceId is null)
                return Fail("active-trait-roll-evidence-required", "Actual roll source occurrence must be verified.");
            if (!component.Matches(window, request.Ability, request.AttackTargetId,
                    evidence.ActualRollSourceOccurrenceId, entry.RestrictedTargetId,
                    entry.RestrictedSourceOccurrenceId))
                continue;
            advantage |= component.Mode == NativeRollMode.Advantage;
            disadvantage |= component.Mode == NativeRollMode.Disadvantage;
            consumed.Add(effect.Id);
        }
        return ordinary with { Advantage = advantage, Disadvantage = disadvantage,
            ConsumedOccurrenceIds = Array.AsReadOnly(consumed.ToArray()),
            ExpiredOccurrenceIds = Array.AsReadOnly(expired.ToArray()),
            ActiveTraitRollOccurrences = Array.AsReadOnly(occurrences.ToArray()) };
    }

    internal static IEnumerable<string> ObservedIds(NativeCombatTimedActivityScope scope,
        NativeEquipmentTimedUsePlan plan) =>
        scope.Effects.Select(x => x.Occurrence.Timing.Id)
            .Concat((plan.ActiveTraitRollOccurrences ?? []).Select(x => x.Occurrence.Id));
}
