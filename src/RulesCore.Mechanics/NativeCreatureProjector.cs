using System.Collections.Frozen;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Non-executable preliminary creature facts. Source-shaped abilities and text
/// are never represented as successfully translated native combat effects.
/// </summary>
public sealed record NativeCreatureProjection(
    string RulesetId,
    string Fingerprint,
    string EntityId,
    string Status,
    IReadOnlyDictionary<string, NativeNumeric> Values,
    IReadOnlyList<NativeIssue> Issues,
    string? ChallengeRating = null);

/// <summary>An editable level suggestion, never a separate creature identity.</summary>
public sealed record NativeCreatureLevelPreset(string Id, string Name, int TotalLevel,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition =
        System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? SizeId = null);

public sealed class NativeCreatureProjector(NativeCatalogSnapshot catalog)
{
    public NativeEffectiveCreatureProjection ProjectEffective(NativeEffectiveCreatureRequest request) =>
        NativeEffectiveCreature.Resolve(catalog, request);

    /// <summary>Preview a catalog definition at an authored creature level. The
    /// result neither authorizes a live individual nor mutates any state.</summary>
    public NativeEffectiveCreatureProjection ProjectAtLevel(string entityId, int level, bool includeAdvanced = false, string? impairedComponent = null,
        string? sizeOverride = null) =>
        NativeEffectiveCreature.Resolve(catalog, new(catalog.RulesetId, catalog.Fingerprint,
            entityId, entityId, [], CreatureLevel: level), definitionPreview: true, includeAdvanced: includeAdvanced,
            previewImpairedComponent: impairedComponent, previewSizeOverride: sizeOverride);

    /// <summary>Alternative encounter procedure, never combined with the
    /// Advanced definition preview. One native member profile supplies the
    /// anatomy and attack inputs; the DM supplies the formation.</summary>
    public NativeSwarmCombatantPreview ProjectSwarm(string groupId, string memberId, int memberLevel,
        NativeSwarmDefinition definition, int currentHitPoints)
    {
        var member = ProjectAtLevel(memberId, memberLevel);
        return NativeSwarmCombatant.Project(groupId, member, definition, currentHitPoints);
    }

    /// <summary>Generate a Swarm without a separate creature entry or
    /// hand-authored group stats. Preview only, like ProjectAtLevel.</summary>
    public NativeSwarmCombatantPreview GenerateSwarm(string groupId, string memberId, int memberLevel,
        NativeSwarmBuildOptions? options = null, int? currentHitPoints = null) =>
        NativeSwarmGeneration.Project(catalog, groupId, ProjectAtLevel(memberId, memberLevel),
            options ?? new(), currentHitPoints);

    private sealed record SwarmPreset(string MemberId, string FootprintSizeId, int MaximumHitPoints);

    /// <summary>Named encounter preset, not a new monster definition. This
    /// bridge may use a fixed member's exact static attack; it never invents
    /// native levels or upgrades the source attack to executing authority.</summary>
    public NativeSwarmCombatantPreview ProjectSwarmPreset(string presetId, int? currentHitPoints = null)
    {
        NativeSwarmCombatantPreview Fail(string reason) => new("unresolved", presetId, "", Reason: reason);
        if (!catalog.TryGetById(presetId, out var item) || item?.Category != "creatureSwarmPreset" ||
            !item.Definition.TryGetProperty("definition", out var body) || body.ValueKind != JsonValueKind.Object)
            return Fail("Swarm encounter preset unavailable.");
        SwarmPreset? preset;
        try
        {
            preset = body.Deserialize<SwarmPreset>(new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
            });
        }
        catch (JsonException) { return Fail("Invalid Swarm encounter preset."); }
        if (preset?.MemberId is not { Length: > 0 and <= 160 } memberId ||
            NativeCombatSize.Index(preset.FootprintSizeId) is null ||
            !catalog.TryGetById(memberId, out var record) || record?.Category != "monster" ||
            !TryObject(record.Definition, "definition", out var memberBody) ||
            NativeCreatureLevelProgression.HasProgression(memberBody) ||
            TryObject(memberBody, "type", out var type) && type.TryGetProperty("swarmSize", out _))
            return Fail("A standalone fixed member is required.");
        var member = ProjectEffective(new(catalog.RulesetId, catalog.Fingerprint, memberId, memberId, []));
        return NativeSwarmGeneration.Project(catalog, presetId, member, new(NativeSwarmFormation.Loose,
            FootprintSizeId: preset.FootprintSizeId, MaximumHitPoints: preset.MaximumHitPoints), currentHitPoints);
    }

    public (int Minimum, int Maximum)? AuthoredLevelRange(string entityId) =>
        catalog.TryGetById(entityId, out var entity) && entity?.Category == "monster" &&
        TryObject(entity.Definition, "definition", out var body) && NativeCreatureLevelProgression.HasProgression(body) &&
        ReadNumber(body, "minimumLevel") is int minimum && ReadNumber(body, "maximumLevel") is int maximum &&
        minimum >= 1 && maximum >= minimum && maximum <= 1000 ? (minimum, maximum) : null;

    public int? DefaultPreviewLevel(string entityId) =>
        catalog.TryGetById(entityId, out var entity) && entity?.Category == "monster" &&
        TryObject(entity.Definition, "definition", out var body) &&
        body.TryGetProperty("defaultPresetId", out var key) && key.ValueKind == JsonValueKind.String &&
        key.GetString() is { } presetId ? ListLevelPresets(entityId).SingleOrDefault(p => p.Id == presetId)?.TotalLevel : null;

    public IReadOnlyList<NativeCreatureLevelPreset> ListLevelPresets(string entityId)
    {
        if (!catalog.TryGetById(entityId, out var entity) || entity?.Category != "monster" ||
            !TryObject(entity.Definition, "definition", out var body) ||
            !body.TryGetProperty("presetSetId", out var reference) || reference.ValueKind != JsonValueKind.String ||
            reference.GetString() is not { } id || !catalog.TryGetById(id, out var set) ||
            set?.Category != "creaturePresetSet" || !set.Definition.TryGetProperty("presets", out var presets) ||
            presets.ValueKind != JsonValueKind.Array || presets.GetArrayLength() > 20 ||
            AuthoredLevelRange(entityId) is not { } range) return [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<NativeCreatureLevelPreset>();
        foreach (var row in presets.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object ||
                !row.TryGetProperty("id", out var key) || key.ValueKind != JsonValueKind.String ||
                key.GetString() is not { Length: > 0 and <= 80 } presetId || !seen.Add(presetId) ||
                !row.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                name.GetString() is not { Length: > 0 and <= 160 } label ||
                !row.TryGetProperty("totalLevel", out var level) || level.ValueKind != JsonValueKind.Number ||
                !level.TryGetInt32(out var total) || total < range.Minimum || total > range.Maximum)
                return [];
            string? sizeId = null;
            if (row.TryGetProperty("sizeId", out var size))
            {
                if (size.ValueKind != JsonValueKind.String ||
                    NativeCombatSize.Index(sizeId = size.GetString()) is null) return [];
            }
            list.Add(new(presetId, label, total, sizeId));
        }
        return list.AsReadOnly();
    }

    /// <summary>Read an established foundation from the trusted individual owner.
    /// Not a public client projection input or permission to create an individual.</summary>
    public NativeCreatureFoundationReadResult ProjectOwnerLoadedFoundation(
        NativeCreatureFoundationScope scope, INativeCreatureFoundationReadAuthority authority) =>
        NativeCreatureFoundation.Project(catalog, scope, authority);

    /// <summary>Resolve authored progression from actual earned source evidence.
    /// The existing owner verifies application and current state; this is a read only.</summary>
    public NativeCreatureAdvancementReadResult ProjectOwnerLoadedAdvancement(
        NativeCreatureFoundationScope scope, INativeCreatureAdvancementReadAuthority authority) =>
        NativeCreatureAdvancement.Project(catalog, scope, authority);

    public NativeCreatureProjection Project(string entityId)
    {
        var values = new SortedDictionary<string, NativeNumeric>(StringComparer.Ordinal);
        var issues = new List<NativeIssue>();
        string? challengeRating = null;
        if (!catalog.TryGetById(entityId, out var record) || record?.Category != "monster")
        {
            issues.Add(new("native-monster-unavailable", entityId, "Monster identity unavailable."));
            return Result("unavailable");
        }
        if (!TryObject(record.Definition, "definition", out var definition))
        {
            issues.Add(new("stat-block-unconverted", entityId, "Native typed stats unavailable."));
            return Result("unsupported");
        }
        var abilities = NativeCreatureStatblockReader.SourceAbilityScores(definition);
        foreach (var ability in NativeCreatureStatblockReader.AbilityNames)
        {
            if (abilities.TryGetValue(ability, out var score))
            {
                values[$"ability.{ability}.score"] = new("resolved", score);
                values[$"ability.{ability}.modifier"] = new("resolved",
                    NativeStatisticArithmetic.AbilityModifier(score));
            }
            else issues.Add(new("ability-unconverted", $"{entityId}.{ability}",
                "Source ability is absent or not normalized."));
        }
        if (NativeCreatureStatblockReader.NormalArmor(definition) is int normal)
            values["ac.normal"] = new("resolved", normal);
        else issues.Add(new("defense-unconverted", entityId,
            "Normal AC is not a single numeric value."));
        // Normal AC alone cannot be decomposed into Touch and Flat-Footed contributions.
        values["ac.touch"] = new("unsupported", null, "Typed defenses are required.");
        values["ac.flat-footed"] = new("unsupported", null, "Typed defenses are required.");
        if (TryObject(definition, "hp", out var hitPoints) &&
            ReadNumber(hitPoints, "average") is int hp)
            values["hit-points.maximum"] = new("resolved", hp);
        else issues.Add(new("hit-points-unconverted", entityId, "Source HP is not normalized."));
        if (TryObject(definition, "speed", out var speeds))
            foreach (var move in speeds.EnumerateObject())
                if (move.Value.ValueKind == JsonValueKind.Number && move.Value.TryGetInt32(out var feet))
                    values[$"movement.{move.Name}"] = new("resolved", feet);
        // CR is preserved as a source-defined string (including fractional CR); it
        // is informational and must not be mistaken for a native proficiency rule.
        challengeRating = NativeCreatureStatblockReader.SourceChallengeText(definition);

        // The 2024 source initiative proficiency multiplier is *not* an
        // initiative modifier. Falling back to Dexterity would silently discard
        // the explicit initiative bonus and produce incorrect encounter order.
        if (definition.TryGetProperty("initiative", out var initiative))
        {
            if (initiative.ValueKind == JsonValueKind.Number && initiative.TryGetInt32(out var direct))
                values["initiative"] = new("resolved", direct);
            else if (initiative.ValueKind == JsonValueKind.Object &&
                     ReadNumber(initiative, "bonus") is int explicitBonus)
                values["initiative"] = new("resolved", explicitBonus);
            else
            {
                values["initiative"] = new("unsupported", null,
                    "Declared source initiative profile has no approved native computation.");
                issues.Add(new("initiative-profile-unconverted", entityId,
                    "Explicit source initiative proficiency must not be ignored."));
            }
        }
        else if (values.TryGetValue("ability.dexterity.modifier", out var dex) &&
                 dex.Value is int dexModifier)
            values["initiative"] = new("resolved", dexModifier);
        // Attacks, traits, defenses, spell effects and source authorization remain explicit.
        issues.Add(new("source-conversion-required", entityId,
            "Imported/source-shaped monster content has not passed versioned mechanics conversion."));
        return Result("partial");

        NativeCreatureProjection Result(string status) =>
            new(catalog.RulesetId, catalog.Fingerprint, entityId, status,
                values.ToFrozenDictionary(StringComparer.Ordinal), issues.ToArray(),
                challengeRating);
    }

    private static bool TryObject(JsonElement parent, string name, out JsonElement result)
    {
        result = default;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out result) &&
            result.ValueKind == JsonValueKind.Object;
    }
    private static int? ReadNumber(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : null;
}
