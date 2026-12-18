using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Catalog-backed definition preview only. This does not mint the owner
// evidence needed to acquire an NPC class or use any action in an encounter.
internal sealed record NativeOriginNpcClassPreviewLayer(NativeCreatureLevelInputs Foundation,
    IReadOnlyDictionary<string, int>? SkillModifiers, NativeOriginNpcClassSpellPreview? Casting,
    NativeOriginNpcTalentPreview? EncounterTalent)
{
    internal const string Warrior = "creature-advancement.origin-npc-warrior";
    internal const string MagicUser = "creature-advancement.origin-npc-magic-user";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static bool TryRead(NativeCatalogSnapshot catalog, NativeOriginNpcClassSelection choice, int level,
        out NativeOriginNpcClassPreviewLayer? layer)
    {
        layer = null;
        if (choice.ClassId is not (Warrior or MagicUser) || level < 1 ||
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
        NativeOriginNpcTalentPreview? encounterTalent = null;
        if (choice.TalentTraitId is not null)
        {
            if (!catalog.TryGetById(choice.TalentTraitId, out var trait) || trait?.Category != "trait")
                return false;
            // One selected Talent. Encounter procedures are preview-only and
            // are not additive creature progression rows or live grants.
            if (trait.Definition.TryGetProperty("npcEncounterProcedure", out _))
            {
                if (choice.ClassId != Warrior ||
                    !catalog.TryGetById(choice.ClassId, out var classEntry) || classEntry is null ||
                    !classEntry.Definition.TryGetProperty("previewEncounterTalentTraitIds", out var ids) ||
                    ids.ValueKind != JsonValueKind.Array ||
                    !ids.EnumerateArray().Any(id => id.ValueKind == JsonValueKind.String &&
                        id.GetString() == choice.TalentTraitId) ||
                    !NativeOriginNpcTalentPreview.TryRead(choice.TalentTraitId, trait.Definition, out encounterTalent))
                    return false;
            }
            else
            {
                if (native.ElectiveOpportunities?.Any(o => o.MinimumMilestone <= level &&
                        o.OptionIds.Contains(choice.TalentTraitId, StringComparer.Ordinal)) != true ||
                    native.ElectiveOptions?.SingleOrDefault(o => o.Id == choice.TalentTraitId) is not
                        { PrerequisiteOptionIds: null, Repeatable: false } option)
                    return false;
                if (option.Contribution is not { SkillModifiers: { } authored } ||
                    option.Contribution != new NativeCreatureAdvancementRow(1, SkillModifiers: authored) ||
                    !trait.Definition.TryGetProperty("skillBonuses", out var bonuses) ||
                    bonuses.ValueKind != JsonValueKind.Object || bonuses.EnumerateObject().Count() != authored.Count ||
                    !authored.All(p => bonuses.TryGetProperty(p.Key, out var value) &&
                        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) && n == p.Value))
                    return false;
                modifiers = authored;
            }
        }
        NativeOriginNpcClassSpellPreview? casting = null;
        if (choice.ClassId == MagicUser)
        {
            if (!TryReadCasting(catalog, choice, level, out casting))
                return false;
        }
        else if (choice.Spells is not null)
            return false;
        layer = new(new(profile, [], [], []), modifiers, casting, encounterTalent);
        return true;
    }

    private static bool TryReadCasting(NativeCatalogSnapshot catalog, NativeOriginNpcClassSelection choice, int level,
        out NativeOriginNpcClassSpellPreview? casting)
    {
        casting = null;
        if (!catalog.TryGetById(choice.ClassId, out var definition) || definition is null ||
            !definition.Definition.TryGetProperty("previewMaximumSpellTierByLevel", out var tiers) ||
            tiers.ValueKind != JsonValueKind.Array || tiers.GetArrayLength() != 20 ||
            level is < 1 or > 20 || tiers[level - 1].ValueKind != JsonValueKind.Number ||
            !tiers[level - 1].TryGetInt32(out int maximum) || maximum is < 0 or > 9)
            return false;
        if (choice.Spells is not { } picked)
            return true;
        if (picked.CastingAbility is not ("intelligence" or "wisdom" or "charisma") ||
            picked.SpellIds is not { Count: > 0 and <= 12 } ||
            picked.SpellIds.Any(id => !NativeCreatureAdvancement.Id(id)) ||
            picked.SpellIds.Distinct(StringComparer.Ordinal).Count() != picked.SpellIds.Count)
            return false;
        // This scope is used for fact checking only. No executable class grant
        // is produced or merged into the creature's InnateSpell capabilities.
        var scope = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
            "preview-origin-npc-repertoire", choice.ClassId, choice.ClassId, maximum, picked.CastingAbility,
            picked.SpellIds, [NativeCastingMethod.Component]);
        var options = picked.SpellIds.Select(id => NativeSpellAccess.Evaluate(catalog, scope, id)).ToArray();
        if (options.Any(a => a.Status != "eligible" && a.Reason != "spell-access-level"))
            return false;
        casting = new(picked.CastingAbility, maximum, Array.AsReadOnly(options));
        return true;
    }
}
