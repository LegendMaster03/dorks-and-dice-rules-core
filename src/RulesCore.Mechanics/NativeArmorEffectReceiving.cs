using RulesCore.Content;

namespace RulesCore.Mechanics;

// A current owner-authorized character snapshot, including verified absence
// of worn armor when Holding is null. Not an API DTO or proof of ownership.
// The owner must bind the complete training, holding revision, size,
// donning state and absence of additional suits to this character revision.
internal sealed record NativeVerifiedArmorState(string CharacterId, long CharacterRevision,
    NativeEquipmentQualificationProjection Training, NativeVerifiedArmorHolding? Holding);

internal sealed record NativeCharacterArmorBindingResult(string Status,
    NativeOrdinaryArmorEffectProfile? Effects = null, NativeCharacterProjection? Character = null);

internal static class NativeArmorEffectReceiving
{
    internal static NativeCharacterArmorBindingResult ResolveState(
        NativeCatalogSnapshot catalog, NativeVerifiedArmorState state)
    {
        if (state is null || string.IsNullOrWhiteSpace(state.CharacterId) ||
            state.CharacterRevision < 0 || state.Training is not { Status: "resolved" } training ||
            training.RulesetId != catalog.RulesetId || training.Fingerprint != catalog.Fingerprint)
            return new("unresolved-armor-authority");
        if (state.Holding is null) return new("resolved");
        var effects = new NativeEquipmentQualifications(catalog)
            .ResolveVerifiedOrdinaryArmor(training, state.Holding);
        return effects.Status == "resolved" ? new("resolved", effects) : new(effects.Status);
    }

    // A zero placeholder is harmless; a previously composed positive armor
    // contribution (including ambiguous external armor) is not. Do not stack
    // or overwrite an independent grant without a separate composition rule.
    internal static bool ExcludesWornArmor(IReadOnlyDictionary<string, int>? parts) =>
        parts is not null && parts.GetValueOrDefault("armor") == 0 &&
        parts.GetValueOrDefault("armor-avoidance") == 0;

    internal static NativeCharacterArmorBindingResult ResolveCharacter(
        NativeCatalogSnapshot catalog, NativeCharacterRequest request, NativeVerifiedArmorState state)
    {
        if (request is null || request.RulesetId != catalog.RulesetId ||
            request.Fingerprint != catalog.Fingerprint || !ExcludesWornArmor(request.DefenseContributions) ||
            request.InventoryOccurrences is null)
            return new("unresolved-armor-primary");
        var resolved = ResolveState(catalog, state);
        if (resolved.Status != "resolved") return resolved;
        var inventory = NativeInventoryResolver.Project(catalog, request.InventoryOccurrences);
        if (inventory.Status == "invalid") return new("invalid-armor-inventory");
        var byId = inventory.Items.ToDictionary(i => i.OccurrenceId, StringComparer.Ordinal);
        var equipped = request.InventoryOccurrences.Where(i => i.IsEquipped).ToArray();
        // Unknown or unlinked equipped items can not certify absence of armor.
        if (equipped.Any(i => !byId.TryGetValue(i.OccurrenceId, out var item) ||
            item.EquipmentCategory is not ("weapon" or "shield" or "tool" or "armor") ||
            (item.Status != "resolved" && !(item.EquipmentCategory == "armor" &&
                inventory.Issues.Where(issue => issue.Path == i.OccurrenceId).All(issue => issue.Code == "item-weight-unresolved")))))
            return new("unresolved-equipped-item");
        var suits = equipped.Where(i => byId[i.OccurrenceId].EquipmentCategory == "armor").ToArray();
        if (state.Holding is null ? suits.Length != 0 :
            suits.Length != 1 || suits[0].OccurrenceId != state.Holding.HoldingId ||
            suits[0].DefinitionId != state.Holding.Definition.DefinitionId ||
            suits[0].Quantity != 1 || !suits[0].IsCarried || suits[0].IsAttuned || suits[0].ContainerOccurrenceId is not null ||
            byId[suits[0].OccurrenceId].ArmorManufacturedSizeIndex != state.Holding.ManufacturedSizeIndex)
            return new("unresolved-armor-inventory-binding");
        return resolved;
    }

    internal static int SkillPenalty(NativeOrdinaryArmorEffectProfile? armor, string skillId) =>
        armor?.AffectedSkillIds?.Contains(skillId, StringComparer.Ordinal) == true
            ? armor.ArmorCheckPenalty ?? 0 : 0;

    internal static int AttackPenalty(NativeOrdinaryArmorEffectProfile? armor,
        NativeCombatAttackSourceKind kind) =>
        kind is NativeCombatAttackSourceKind.Weapon or NativeCombatAttackSourceKind.Spell
            ? armor?.AttackRollAdjustment ?? 0 : 0;

    // An actual leaf Skill check uses the existing roll-mode reducer. Its
    // numeric total has already received ACP in the character projector.
    // A composite with mixed affected and unaffected components needs the
    // actual activity context; do not assign a blanket extra penalty.
    internal static NativeConditionRollMode ResolveSkillRoll(NativeCatalogSnapshot catalog,
        NativeOrdinaryArmorEffectProfile? armor, string skillId, string ability,
        IReadOnlyList<string> conditionIds, NativeEffectContext? facts,
        bool advantageGranted, bool disadvantageGranted)
    {
        if (!catalog.TryGetById(skillId, out var skill) || skill?.Category != "skill")
            return new("invalid-input", null, [new("unknown-skill", skillId, "Native Skill identity required.")]);
        bool affected = armor?.AffectedSkillDisadvantage == true &&
            armor.AffectedSkillIds?.Contains(skillId, StringComparer.Ordinal) == true;
        if (armor?.AffectedSkillDisadvantage == true &&
            skill.Definition.TryGetProperty("childSkills", out var children))
        {
            if (children.ValueKind != System.Text.Json.JsonValueKind.Array)
                return CompositeUnresolved();
            var flags = new List<bool>();
            foreach (var child in children.EnumerateArray())
            {
                if (child.ValueKind != System.Text.Json.JsonValueKind.String ||
                    child.GetString() is not { } id ||
                    !catalog.TryGetById(id, out var component) || component?.Category != "skill" ||
                    component.Definition.TryGetProperty("childSkills", out _))
                    return CompositeUnresolved();
                flags.Add(armor.AffectedSkillIds?.Contains(id, StringComparer.Ordinal) == true);
            }
            if (flags.Count == 0 || flags.Any(x => x) && flags.Any(x => !x))
                return CompositeUnresolved();
            affected = flags.All(x => x);
        }

        NativeConditionRollMode CompositeUnresolved() => new("unresolved", null,
            [new("armor-composite-roll-context-required", skillId,
                "Mixed or unresolved composite armor restrictions require the actual activity Skill.")]);
        return NativeConditionEffects.RollModeWithVerifiedGrants(catalog, conditionIds,
            new("ability-check", "affected-creature", ability), facts,
            advantageGranted, disadvantageGranted || affected);
    }
}
