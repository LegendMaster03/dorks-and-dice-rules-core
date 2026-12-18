using System.Text.Json;
using System.Text.Json.Serialization;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeOriginNpcLoadoutItem(string ItemId, string Name, int Quantity);
public sealed record NativeOriginNpcPresetResult(string Status, string PresetId, string? Name = null,
    string? OriginId = null, int? Level = null, NativeOriginNpcStatblockPreview? Preview = null,
    IReadOnlyList<NativeOriginNpcLoadoutItem>? Loadout = null, string? Tactics = null,
    IReadOnlyList<string>? Unmodeled = null, string? Reason = null, string? SuggestedBackgroundId = null)
{
    public bool LiveCombatReady => false;
}

/// <summary>Named, editable encounter recipe. No saved individual, equipment
/// holding, paid activity, or executable class spell is created.</summary>
public sealed class NativeOriginNpcPresets(NativeCatalogSnapshot catalog)
{
    private sealed record Item(string ItemId, int Quantity);
    private sealed record Preset(string DefaultOriginId, int DefaultLevel, string ClassId,
        Item[] Loadout, string Tactics, string[] Unmodeled,
        string? TalentTraitId = null, NativeOriginNpcSpellSelection? Spells = null, string? SuggestedBackgroundId = null);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public NativeOriginNpcPresetResult Preview(string presetId, string? originId = null, int? level = null)
    {
        NativeOriginNpcPresetResult Fail(string code, string reason) => new(code, presetId, Reason: reason);
        if (catalog.RulesetId != "first-party-001" || !NativeCreatureAdvancement.Id(presetId) ||
            !catalog.TryGetById(presetId, out var entry) || entry?.Category != "originNpcPreset" ||
            !entry.Definition.TryGetProperty("definition", out var data) || data.ValueKind != JsonValueKind.Object)
            return Fail("unavailable", "Origin NPC preset unavailable.");
        Preset? preset;
        try { preset = data.Deserialize<Preset>(Json); }
        catch (JsonException) { return Fail("invalid", "Invalid preset definition."); }
        if (preset is null || preset.Loadout is not { Length: <= 20 } ||
            !NativeCreatureAdvancement.Id(preset.ClassId) || !NativeCreatureAdvancement.Id(preset.DefaultOriginId) ||
            preset.DefaultLevel is < 1 or > 20 || string.IsNullOrWhiteSpace(preset.Tactics) ||
            preset.Unmodeled is not { Length: > 0 and <= 12 } ||
            preset.Unmodeled.Any(string.IsNullOrWhiteSpace))
            return Fail("invalid", "The preset does not supply complete authored NPC choices.");

        var chosen = originId ?? preset.DefaultOriginId;
        int chosenLevel = level ?? preset.DefaultLevel;
        if (chosenLevel is < 1 or > 20 ||
            !NativeCreatureAdvancement.Id(chosen) || !catalog.TryGetById(chosen, out var origin) ||
            origin?.Category is not ("species" or "ancestry"))
            return Fail("invalid", "A selected native Species or Ancestry and a level from 1 to 20 are required.");
        if (preset.SuggestedBackgroundId is { } backgroundId &&
            (!NativeCreatureAdvancement.Id(backgroundId) || !catalog.TryGetById(backgroundId, out var background) ||
                background?.Category != "background"))
            return Fail("invalid", "The suggested native Background is unavailable.");
        var kit = new List<NativeOriginNpcLoadoutItem>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        string? armorId = null;
        foreach (var item in preset.Loadout)
        {
            if (item is null || item.Quantity is < 1 or > 100 ||
                !NativeCreatureAdvancement.Id(item.ItemId) || !ids.Add(item.ItemId) ||
                !catalog.TryGetById(item.ItemId, out var definition) || definition?.Category != "item")
                return Fail("invalid", "A declared loadout item is unavailable.");
            var name = definition.Definition.TryGetProperty("name", out var rawName) &&
                rawName.ValueKind == JsonValueKind.String ? rawName.GetString() : null;
            if (string.IsNullOrWhiteSpace(name)) return Fail("invalid", "Missing loadout item name.");
            kit.Add(new(item.ItemId, name, item.Quantity));
            if (definition.Definition.TryGetProperty("inventoryCategory", out var category) &&
                category.ValueKind == JsonValueKind.String && category.GetString() == "armor")
            {
                if (armorId is not null || item.Quantity != 1)
                    return Fail("invalid", "Only one normally worn armor suit is supported.");
                armorId = item.ItemId;
            }
        }
        var selection = new NativeOriginNpcClassSelection(preset.ClassId, preset.TalentTraitId, preset.Spells);
        var proposal = new NativeOriginProposal(presetId, NativeOriginIntent.Direct,
            new("rule.creature-origination", "biological"), [], [], [],
            SelectedSpeciesId: origin.Category == "species" ? chosen : null,
            SelectedAncestryId: origin.Category == "ancestry" ? chosen : null);
        NativeOrdinaryArmorEffectProfile? armor = null;
        if (armorId is not null)
        {
            armor = new NativeEquipmentQualifications(catalog).ResolveOrdinaryArmorPhysical(armorId, armorId, 0);
            if (armor.Status != "resolved") return Fail("invalid", "Declared armor lacks native physical stats.");
        }
        var preview = new NativeOriginNpcStatblockProjector(catalog).PreviewDeclaredLoadout(chosenLevel, proposal, selection, armor);
        var displayName = entry.Definition.GetProperty("name").GetString();
        return new(preview.Statblock is null ? "unresolved" : "preview", presetId, displayName, chosen,
            chosenLevel, preview, kit.AsReadOnly(), preset.Tactics, Array.AsReadOnly(preset.Unmodeled),
            preview.Statblock is null ? string.Join("; ", preview.Reasons) : null, preset.SuggestedBackgroundId);
    }
}
