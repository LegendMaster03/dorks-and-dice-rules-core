using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Catalog-backed definition preview only. This does not mint the owner
// evidence needed to acquire an NPC class or use any action in an encounter.
internal sealed record NativeOriginNpcClassPreviewLayer(NativeCreatureLevelInputs Foundation,
    IReadOnlyDictionary<string, int>? SkillModifiers)
{
    internal const string Warrior = "creature-advancement.origin-npc-warrior";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static bool TryRead(NativeCatalogSnapshot catalog, NativeOriginNpcClassSelection choice, int level,
        out NativeOriginNpcClassPreviewLayer? layer)
    {
        layer = null;
        if (choice.ClassId != Warrior || level < 1 ||
            NativeCreatureAdvancement.Read(catalog, choice.ClassId, originNpcPreview: true) is not
                { Authority: NativeCreatureAdvancementAuthorityKind.IndependentCreature } native ||
            native.Eligibility is { Count: > 0 })
            return false;
        // An Origin-built NPC uses the class as its sole numerical foundation,
        // not an ordinary creature foundation plus an advancement contribution.
        var row = native.Progression.SingleOrDefault(r => r.Milestone == level);
        if (row?.Foundation is not { AbilityScores: { Count: 6 }, HitDice: { } dice,
                BaseAttackBonus: not null, ProficiencyBonus: not null, BaseSaves: not null } f ||
            row != new NativeCreatureAdvancementRow(level, Foundation: f) ||
            dice.Sum(d => d.Count) != level ||
            NativeCreatureAdvancement.ProjectFoundationPools(choice.ClassId, dice) is not { } pools)
            return false;
        var profile = JsonSerializer.SerializeToElement(new
        {
            f.AbilityScores, f.BaseAttackBonus, f.ProficiencyBonus, f.BaseSaves, f.ProficientSaves,
            f.DefenseContributions, HitDice = pools, Resources = Array.Empty<NativeResource>()
        }, Json);
        IReadOnlyDictionary<string, int>? modifiers = null;
        if (choice.TalentTraitId is not null)
        {
            if (native.ElectiveOpportunities?.Any(o => o.MinimumMilestone <= level &&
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
        layer = new(new(profile, [], [], []), modifiers);
        return true;
    }
}
