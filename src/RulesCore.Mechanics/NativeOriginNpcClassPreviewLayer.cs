using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Catalog-backed definition preview only. This does not mint the owner
// evidence needed to acquire an NPC class or use any action in an encounter.
internal sealed record NativeOriginNpcClassPreviewLayer(NativeCreatureStatisticInputs? Statistics,
    IReadOnlyDictionary<string, int>? SkillModifiers)
{
    internal const string Warrior = "creature-advancement.origin-npc-warrior";

    internal static bool TryRead(NativeCatalogSnapshot catalog, NativeOriginNpcClassSelection choice,
        out NativeOriginNpcClassPreviewLayer? layer)
    {
        layer = null;
        if (choice.ClassId != Warrior || choice.ClassLevel < 1 ||
            NativeCreatureAdvancement.Read(catalog, choice.ClassId) is not
                { Authority: NativeCreatureAdvancementAuthorityKind.IndependentCreature } native ||
            native.Eligibility is { Count: > 0 } ||
            choice.ClassLevel > native.Progression[^1].Milestone)
            return false;
        var row = native.Progression.Last(r => r.Milestone <= choice.ClassLevel);
        // Do not silently ignore unsupported class rule families in a preview.
        if (row is { Foundation: not null } or { CapabilityRules: not null } or { AttackCapacity: not null }
            or { SkillProficiencies: not null } or { SkillModifiers: not null } or { CompetencyRanks: not null })
            return false;
        if (!NativeCreatureAdvancement.TryProjectStatisticLayer(choice.ClassId, "npc-class-preview:" + choice.ClassId,
                row, inheritedFaces: null, out var stats))
            return false;
        IReadOnlyDictionary<string, int>? modifiers = null;
        if (choice.TalentTraitId is not null)
        {
            if (native.ElectiveOpportunities?.Any(o => o.MinimumMilestone <= choice.ClassLevel &&
                    o.OptionIds.Contains(choice.TalentTraitId, StringComparer.Ordinal)) != true ||
                native.ElectiveOptions?.SingleOrDefault(o => o.Id == choice.TalentTraitId) is not
                    { PrerequisiteOptionIds: null, Repeatable: false } option ||
                option.Contribution is not { SkillModifiers: { } authored } ||
                option.Contribution != new NativeCreatureAdvancementRow(1, SkillModifiers: authored) ||
                !catalog.TryGetById(choice.TalentTraitId, out var trait) || trait?.Category != "trait" ||
                !trait.Definition.TryGetProperty("skillBonuses", out var bonuses) ||
                bonuses.ValueKind != JsonValueKind.Object || bonuses.EnumerateObject().Count() != authored.Count ||
                !authored.All(p => bonuses.TryGetProperty(p.Key, out var value) &&
                    value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) && n == p.Value))
                return false;
            modifiers = authored;
        }
        layer = new(stats, modifiers);
        return true;
    }
}
