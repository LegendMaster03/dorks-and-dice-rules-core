using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// The existing activity owner pays the declared procedure and the existing
// child receivers resolve each constituent. This bounded pattern does not
// authorize a source, target, attack slot, trigger, delivery or consequence.
internal sealed record NativeTraitTechniquePattern(string? Activity, bool BonusAction,
    int MinimumSteps, int MaximumSteps, string TargetPolicy,
    NativeEquipmentTechniqueStepKind StepKind, int VerifiedOrdinaryOpportunities)
{
    internal bool MatchesTargets(IReadOnlyList<string> targets) =>
        targets.Count >= MinimumSteps && targets.Count <= MaximumSteps &&
        (TargetPolicy switch
        {
            "same" => targets.Distinct(StringComparer.Ordinal).Count() == 1,
            "distinct" => targets.Distinct(StringComparer.Ordinal).Count() == targets.Count,
            "any" => true,
            _ => false
        });

    internal bool MatchesDeclaration(NativeEquipmentTechniqueCandidate candidate) =>
        candidate.RequiredActivity == Activity && candidate.RequiresBonusAction == BonusAction &&
        candidate.Steps is { } steps && steps.All(s => s is not null && s.Kind == StepKind) &&
        MatchesTargets(steps.Select(s => s.TargetId).ToArray()) &&
        (VerifiedOrdinaryOpportunities == 0 ? candidate.OrdinaryAttackCommitment is null :
            candidate.OrdinaryAttackCommitment is { Verified: true, OpportunityIds: { } ids } &&
            ids.Count == VerifiedOrdinaryOpportunities &&
            ids.Distinct(StringComparer.Ordinal).Count() == ids.Count);
}

internal static class NativeTraitTechniquePatterns
{
    internal static bool TryRead(NativeCatalogSnapshot catalog, string traitId,
        [NotNullWhen(true)] out NativeTraitTechniquePattern? pattern)
    {
        pattern = null;
        if (!catalog.TryGetById(traitId, out var definition) ||
            !NativeTraitDefinitionCatalog.IsTrait(definition) ||
            definition.Definition.EnumerateObject().Count(p => p.Name == "techniquePattern") != 1 ||
            !definition.Definition.TryGetProperty("techniquePattern", out var value) ||
            value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 7 ||
            value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 7)
            return false;
        string? Text(string name) => value.TryGetProperty(name, out var p) &&
            p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        int? Integer(string name) => value.TryGetProperty(name, out var p) &&
            p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) ? n : null;
        if (!value.TryGetProperty("bonusAction", out var bonus) ||
            bonus.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
        var shape = (Text("activity"), bonus.GetBoolean(), Integer("minimumSteps"),
            Integer("maximumSteps"), Text("targetPolicy"), Text("stepKind"),
            Integer("verifiedOrdinaryOpportunities"));
        // Each reviewed native definition admits its exact established
        // shape; no arbitrary combination of payments and children.
        pattern = traitId switch
        {
            "trait.equipment.concentrated-shot" when shape == ("replace-two-ordinary-attacks", false, 1, 1, "any", "attack", 2) =>
                new("replace-two-ordinary-attacks", false, 1, 1, "any", NativeEquipmentTechniqueStepKind.Attack, 2),
            "trait.equipment.suppressive-shot" when shape == ("replace-attack", false, 1, 1, "any", "attack", 1) =>
                new("replace-attack", false, 1, 1, "any", NativeEquipmentTechniqueStepKind.Attack, 1),
            "trait.equipment.battery-strike" when shape == ("replace-attack", true, 2, 2, "same", "attack", 0) =>
                new("replace-attack", true, 2, 2, "same", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.flurry" when shape == ("replace-attack", true, 3, 3, "any", "attack", 0) =>
                new("replace-attack", true, 3, 3, "any", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.hail-of-ammunition" when shape == ("action", false, 1, 3, "distinct", "attack", 0) =>
                new("action", false, 1, 3, "distinct", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.piercing-shot" when shape == ("replace-attack", false, 1, 2, "distinct", "attack", 0) =>
                new("replace-attack", false, 1, 2, "distinct", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.whirling-strike" when shape == ("action", false, 1, 3, "distinct", "attack", 0) =>
                new("action", false, 1, 3, "distinct", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.shockwave" when shape == ("action", false, 1, 3, "distinct", "displacement-contest", 0) =>
                new("action", false, 1, 3, "distinct", NativeEquipmentTechniqueStepKind.DisplacementContest, 0),
            "trait.equipment.sweeping-trip" when shape == ("action", false, 1, 3, "distinct", "trip-contest", 0) =>
                new("action", false, 1, 3, "distinct", NativeEquipmentTechniqueStepKind.TripContest, 0),
            "trait.equipment.hamstring" when shape == ("replace-attack", false, 1, 1, "any", "attack", 0) =>
                new("replace-attack", false, 1, 1, "any", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.reeling-blow" when shape == ("replace-attack", false, 1, 1, "any", "attack", 0) =>
                new("replace-attack", false, 1, 1, "any", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.skewer" when shape == ("replace-attack", false, 1, 1, "any", "attack", 0) =>
                new("replace-attack", false, 1, 1, "any", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.shield-slam" when shape == ("replace-attack", false, 1, 1, "any", "attack", 0) =>
                new("replace-attack", false, 1, 1, "any", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.wrap" when shape == ("replace-attack", false, 1, 1, "any", "weapon-grapple-contest", 0) =>
                new("replace-attack", false, 1, 1, "any", NativeEquipmentTechniqueStepKind.WeaponGrappleContest, 0),
            "trait.equipment.cleave" when shape == ("triggered", false, 1, 1, "any", "attack", 0) =>
                new(null, false, 1, 1, "any", NativeEquipmentTechniqueStepKind.Attack, 0),
            "trait.equipment.heavy-cleave" when shape == ("triggered", false, 1, 1, "any", "excess-damage-transfer-attack", 0) =>
                new(null, false, 1, 1, "any", NativeEquipmentTechniqueStepKind.ExcessDamageTransferAttack, 0),
            _ => null
        };
        return pattern is not null;
    }
}
