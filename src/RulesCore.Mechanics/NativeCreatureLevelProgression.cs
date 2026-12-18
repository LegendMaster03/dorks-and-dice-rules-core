using System.Text.Json;
using System.Text.Json.Serialization;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Definition content, not an activity receipt or authority to spend resources.</summary>
public sealed record NativeCreatureLevelAbility(string Id, string Shape, int LengthFeet, int? WidthFeet,
    string SaveId, int SaveDc, string UsageGroupId, int UsesPerEncounter,
    string? DamageTypeId = null, int? DamageDice = null, int? DamageDieFaces = null,
    int? PushFeet = null, int? LingeringDamageDieFaces = null, string ExecutionStatus = "not-integrated",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NativeCreatureBreathControl? Control = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? MaximumTargets = null);

/// <summary>A failed-save control definition for table use and verified receiving.
/// Exact application and expiry require the relevant encounter and effect owners.</summary>
public sealed record NativeCreatureBreathControl(string Kind, string Name, string OnFailedSave);

/// <summary>Optional data only. Standard projection never applies component state.</summary>
public sealed record NativeCreatureAdvancedComponent(string Id, string FunctionId,
    string MovementMode, int ImpairedSpeedPercent);

/// <summary>Authored tabletop guidance, not a live effect or grant.</summary>
public sealed record NativeCreatureReferenceTrait(string Id, string Name, string Description);

internal sealed record NativeCreatureLevelInputs(JsonElement Profile, IReadOnlyList<string> FunctionalAnatomy,
    IReadOnlyList<NativeCreatureLevelAbility> Abilities,
    IReadOnlyList<NativeCreatureAdvancedComponent> AdvancedComponents,
    IReadOnlyList<NativeCreatureTypeMembership>? TypeMemberships = null,
    IReadOnlyList<NativeCreatureReferenceTrait>? ReferenceTraits = null);

/// <summary>Level selects each fragment's local snapshot, then the shared static
/// compositor resolves the graph. It owns neither derived statistics nor earned
/// individual advancement. Only authored catalog records can supply fragments.</summary>
internal static class NativeCreatureLevelProgression
{
    private sealed record Fragment(string Layer, string[] ParentIds, Change[] Changes);
    private sealed record Change(int Level, Characteristic[] Set, Key[]? Remove = null, string[]? ClearSections = null);
    private sealed record Characteristic(string Section, string? Key, JsonElement Value);
    private sealed record Key(string Section, string? Id);
    private sealed record AbilityInput(string Shape, int LengthFeet, string SaveId, string UsageGroupId,
        int UsesPerEncounter, int? WidthFeet = null, string? DamageTypeId = null, int? DamageDice = null,
        int? DamageDieFaces = null, int? PushFeet = null, int? LingeringDamageDieFaces = null,
        NativeCreatureBreathControl? Control = null, int? MaximumTargets = null);
    private sealed record ComponentInput(string FunctionId, string MovementMode, int ImpairedSpeedPercent);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static readonly HashSet<string> Maps = new(StringComparer.Ordinal)
    { "abilityScores", "movementSpeeds", "defenseContributions", "baseSaves", "senses", "skills", "competencies" };
    private static readonly HashSet<string> Scalars = new(StringComparer.Ordinal)
    { "sizeId", "creatureTypeId", "baseAttackBonus", "proficiencyBonus", "proficientSaves",
      "resources", "damageDefenses", "innateSpells", "attackDamageRiders", "attackConditionRiders", "regeneration" };
    private static readonly HashSet<string> Lists = new(StringComparer.Ordinal) { "hitDice", "naturalAttacks" };

    internal static bool HasProgression(JsonElement body) => body.TryGetProperty("progressionId", out _);

    internal static bool TryResolve(NativeCatalogSnapshot catalog, JsonElement body, int level,
        out NativeCreatureLevelInputs? result, out string error, bool originFoundation = false)
    {
        result = null;
        error = "Invalid, missing or ambiguous native creature progression.";
        if (!body.TryGetProperty("minimumLevel", out var minField) || minField.ValueKind != JsonValueKind.Number ||
            !minField.TryGetInt32(out int min) || !body.TryGetProperty("maximumLevel", out var maxField) ||
            maxField.ValueKind != JsonValueKind.Number || !maxField.TryGetInt32(out int max) ||
            min < 1 || max < min || max > 1000 ||
            !body.TryGetProperty("progressionId", out var idField) || idField.ValueKind != JsonValueKind.String ||
            idField.GetString() is not { } target)
            return false;
        if (level < min || level > max)
        {
            error = "Requested level is outside the authored creature progression.";
            return false;
        }

        try
        {
            var fragments = new Dictionary<string, NativeCreatureDefinitionFragment>(StringComparer.Ordinal);
            var pending = new Queue<string>();
            var typeDefaults = new Dictionary<string, string>(StringComparer.Ordinal);
            bool KnownType(string id) => catalog.TryGetById(id, out var item) && item?.Category == "creatureType";
            if (body.TryGetProperty("typeDefaultProgressionIds", out var defaults))
            {
                if (defaults.ValueKind != JsonValueKind.Object ||
                    defaults.EnumerateObject().Count() is < 1 or > 32) return false;
                foreach (var entry in defaults.EnumerateObject())
                {
                    if (!KnownType(entry.Name) || entry.Value.ValueKind != JsonValueKind.String ||
                        entry.Value.GetString() is not { Length: > 0 and <= 160 } fragmentId ||
                        !typeDefaults.TryAdd(entry.Name, fragmentId)) return false;
                    pending.Enqueue(fragmentId);
                }
            }
            bool keyedClassification = typeDefaults.Count > 0;
            pending.Enqueue(target);
            while (pending.TryDequeue(out var id))
            {
                if (fragments.ContainsKey(id)) continue;
                if (fragments.Count >= 128 || !catalog.TryGetById(id, out var entry) ||
                    entry?.Category != "creatureProgression" ||
                    !entry.Definition.TryGetProperty("progression", out var payload)) return false;
                var f = payload.Deserialize<Fragment>(Json);
                if (f is null || f.ParentIds is null || f.Changes is null || f.Changes.Length is 0 or > 1000 ||
                    f.ParentIds.Length > 32 || f.ParentIds.Any(string.IsNullOrWhiteSpace) ||
                    !Enum.TryParse<NativeCreatureDefinitionLayer>(f.Layer, false, out var layer) ||
                    layer.ToString() != f.Layer) return false;
                var values = new Dictionary<NativeCreatureCharacteristicKey, JsonElement>();
                var removed = new HashSet<NativeCreatureCharacteristicKey>();
                var cleared = new HashSet<string>(StringComparer.Ordinal);
                int prior = 0;
                foreach (var step in f.Changes)
                {
                    if (step is null || step.Set is null || step.Level <= prior || step.Level > 1000 ||
                        step.Set.Any(x => x is null || !Valid(x.Section, x.Key)) ||
                        (step.Remove ?? []).Any(x => x is null || !Valid(x.Section, x.Id)) ||
                        (step.ClearSections ?? []).Any(x => string.IsNullOrWhiteSpace(x)) ||
                        (step.ClearSections ?? []).Distinct(StringComparer.Ordinal).Count() != (step.ClearSections ?? []).Length)
                        return false;
                    prior = step.Level;
                    var set = step.Set.Select(x => new NativeCreatureCharacteristicKey(x.Section, x.Key)).ToArray();
                    var remove = (step.Remove ?? []).Select(x => new NativeCreatureCharacteristicKey(x.Section, x.Id)).ToArray();
                    if (set.Distinct().Count() != set.Length || remove.Distinct().Count() != remove.Length ||
                        set.Intersect(remove).Any()) return false;
                    bool declaresMembership = set.Concat(remove).Any(k => k.Section == NativeCreatureClassification.Section) ||
                        (step.ClearSections ?? []).Contains(NativeCreatureClassification.Section, StringComparer.Ordinal);
                    if (declaresMembership && layer == NativeCreatureDefinitionLayer.Type) return false;
                    keyedClassification |= declaresMembership;
                    if (step.Level > level) continue;

                    foreach (var section in step.ClearSections ?? [])
                    {
                        cleared.Add(section);
                        foreach (var key in values.Keys.Where(k => k.Section == section).ToArray()) values.Remove(key);
                    }
                    foreach (var key in remove)
                    {
                        values.Remove(key);
                        removed.Add(key);
                    }
                    for (var i = 0; i < set.Length; i++)
                    {
                        values[set[i]] = step.Set[i].Value;
                        removed.Remove(set[i]);
                    }
                }
                fragments.Add(id, new(id, layer, f.ParentIds,
                    values.Select(p => new NativeCreatureCharacteristic(p.Key, p.Value)).ToArray(),
                    removed.ToArray(), cleared.ToArray()));
                foreach (var parent in f.ParentIds) pending.Enqueue(parent);
            }
            if (fragments[target].Layer != NativeCreatureDefinitionLayer.Creature) return false;
            IReadOnlyList<NativeCreatureTypeMembership>? memberships = null;
            if (keyedClassification)
            {
                if (originFoundation || !TryComposeTypeDefaults(fragments, target, typeDefaults, KnownType, out memberships, out error))
                    return false;
            }
            var composed = NativeCreatureDefinitionComposition.Resolve(fragments.Values.ToArray(), target);
            if (!composed.Resolved)
            {
                error = composed.Errors.FirstOrDefault() ?? "Competing creature progression contributions require explicit reconciliation.";
                return false;
            }
            var raw = new Dictionary<string, object?>(StringComparer.Ordinal);
            var anatomy = new List<string>();
            var abilities = new List<NativeCreatureLevelAbility>();
            var components = new List<NativeCreatureAdvancedComponent>();
            var referenceTraits = new List<NativeCreatureReferenceTrait>();
            foreach (var group in composed.Values.GroupBy(x => x.Identity.Section))
            {
                if (Scalars.Contains(group.Key)) raw[group.Key] = group.Single().Candidate.Value;
                else if (Maps.Contains(group.Key))
                    raw[group.Key] = group.ToDictionary(x => x.Identity.Key!, x => x.Candidate.Value, StringComparer.Ordinal);
                else if (Lists.Contains(group.Key))
                {
                    string keyField = group.Key == "hitDice" ? "poolId" : "id";
                    if (group.Any(x => x.Candidate.Value.ValueKind != JsonValueKind.Object ||
                        !x.Candidate.Value.TryGetProperty(keyField, out var key) || key.ValueKind != JsonValueKind.String ||
                        key.GetString() != x.Identity.Key)) return false;
                    raw[group.Key] = group.Select(x => x.Candidate.Value).ToArray();
                }
                else if (group.Key == "functionalAnatomy")
                {
                    foreach (var x in group)
                    {
                        if (x.Candidate.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                        if (x.Candidate.Value.ValueKind == JsonValueKind.True) anatomy.Add(x.Identity.Key!);
                    }
                }
                else if (group.Key == "referenceTraits")
                {
                    foreach (var x in group)
                    {
                        if (x.Candidate.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                        if (x.Candidate.Value.ValueKind == JsonValueKind.False) continue;
                        var key = x.Identity.Key!;
                        if (!catalog.TryGetById(key, out var trait) || !NativeTraitDefinitionCatalog.IsTrait(trait) ||
                            !trait.Definition.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                            string.IsNullOrWhiteSpace(name.GetString()) ||
                            !trait.Definition.TryGetProperty("description", out var text) || text.ValueKind != JsonValueKind.String ||
                            string.IsNullOrWhiteSpace(text.GetString())) return false;
                        referenceTraits.Add(new(key, name.GetString()!, text.GetString()!));
                    }
                }
                else if (group.Key.StartsWith("ability.", StringComparison.Ordinal))
                {
                    var value = JsonSerializer.SerializeToElement(group.ToDictionary(
                        x => x.Identity.Key!, x => x.Candidate.Value, StringComparer.Ordinal));
                    var input = value.Deserialize<AbilityInput>(Json);
                    if (input is null || !ValidAbility(input) ||
                        !TryAbilityDc(composed, out var dc)) return false;
                    abilities.Add(new(group.Key[8..], input.Shape, input.LengthFeet, input.WidthFeet,
                        input.SaveId, dc, input.UsageGroupId, input.UsesPerEncounter, input.DamageTypeId,
                        input.DamageDice, input.DamageDieFaces, input.PushFeet, input.LingeringDamageDieFaces,
                        Control: input.Control, MaximumTargets: input.MaximumTargets));
                }
                else
                {
                    foreach (var x in group)
                    {
                        var input = x.Candidate.Value.Deserialize<ComponentInput>(Json);
                        if (input is null || string.IsNullOrWhiteSpace(input.FunctionId) ||
                            input.MovementMode != "fly" || input.ImpairedSpeedPercent is < 1 or > 99) return false;
                        components.Add(new(x.Identity.Key!, input.FunctionId, input.MovementMode, input.ImpairedSpeedPercent));
                    }
                }
            }
            if (components.Any(c => !anatomy.Contains(c.FunctionId, StringComparer.Ordinal))) return false;
            if (abilities.GroupBy(a => a.UsageGroupId).Any(g => g.Select(a => a.UsesPerEncounter).Distinct().Count() != 1))
                return false;
            if (originFoundation)
            {
                // Physical lineage inputs come from the Origin owner, never
                // from a parallel copy in the numerical creature chassis.
                if (raw.Keys.Any(x => x is "creatureTypeId" or "sizeId" or "movementSpeeds" or "senses" or "skills" or
                    "damageDefenses" or "naturalAttacks" or "innateSpells") || anatomy.Count != 0 ||
                    abilities.Count != 0 || components.Count != 0 || referenceTraits.Count != 0)
                    return false;
            }
            else if (memberships is not null)
            {
                if (raw.ContainsKey("creatureTypeId"))
                {
                    error = "Do not combine scalar and set-based Type classification.";
                    return false;
                }
                if (memberships.Count == 1) raw["creatureTypeId"] = memberships[0].TypeId;
            }
            else if (raw.GetValueOrDefault("creatureTypeId") is not JsonElement { ValueKind: JsonValueKind.String } type ||
                type.GetString() is not { } typeId || !KnownType(typeId)) return false;
            result = new(JsonSerializer.SerializeToElement(raw), anatomy.AsReadOnly(), abilities.AsReadOnly(),
                components.AsReadOnly(), memberships, referenceTraits.Count == 0 ? null : referenceTraits.AsReadOnly());
            return true;
        }
        catch (Exception exc) when (exc is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool TryComposeTypeDefaults(Dictionary<string, NativeCreatureDefinitionFragment> fragments,
        string target, IReadOnlyDictionary<string, string> defaults, Func<string, bool> knownType,
        out IReadOnlyList<NativeCreatureTypeMembership>? members, out string error)
    {
        members = null;
        error = "Keyed Type previews use Family edges and mapped, standalone Type defaults.";
        var graph = fragments.Values.Where(f => f.Layer != NativeCreatureDefinitionLayer.Type).ToArray();
        var types = fragments.Values.Where(f => f.Layer == NativeCreatureDefinitionLayer.Type).ToArray();
        // Do not let an explicit mechanical path retain a removed Type's
        // defaults. Existing explicit Type-parent definitions (e.g. Dragon)
        // use the separate scalar path; combining both needs its own contract.
        if (graph.Any(f => f.ParentIds.Any(p => !fragments.TryGetValue(p, out var parent) ||
                parent.Layer != NativeCreatureDefinitionLayer.Family)) ||
            types.Any(t => t.ParentIds.Count != 0) ||
            defaults.Values.Any(id => !fragments.TryGetValue(id, out var node) ||
                node.Layer != NativeCreatureDefinitionLayer.Type))
            return false;
        var taxonomy = graph.SelectMany(f => f.Characteristics.Select(c => c.Identity).Concat(f.Remove ?? []))
            .Where(k => k.Section == NativeCreatureClassification.Section).Select(k => k.Key!)
            .Concat(defaults.Keys).Where(knownType).ToHashSet(StringComparer.Ordinal);
        var classified = NativeCreatureClassification.Resolve(graph, target, taxonomy);
        if (!classified.Resolved || classified.Memberships.Count == 0)
        {
            error = classified.Errors.FirstOrDefault() ?? "At least one authored Type membership is required.";
            return false;
        }
        foreach (var node in graph)
            fragments[node.Id] = node with
            {
                Characteristics = node.Characteristics.Where(c => c.Identity.Section != NativeCreatureClassification.Section).ToArray(),
                Remove = (node.Remove ?? []).Where(k => k.Section != NativeCreatureClassification.Section).ToArray(),
                ClearSections = (node.ClearSections ?? []).Where(s => s != NativeCreatureClassification.Section).ToArray()
            };
        var selected = classified.Memberships.Select(m => defaults.GetValueOrDefault(m.TypeId))
            .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        var creature = fragments[target];
        fragments[target] = creature with { ParentIds = creature.ParentIds.Concat(selected).ToArray() };
        members = classified.Memberships;
        error = "Invalid native mechanical progression after Type membership resolution.";
        return true;
    }

    private static bool Valid(string section, string? key) => !string.IsNullOrWhiteSpace(section) &&
        (Scalars.Contains(section) ? key is null
        : !string.IsNullOrWhiteSpace(key) && (Maps.Contains(section) || Lists.Contains(section) ||
            section is "functionalAnatomy" or "advancedComponents" or "referenceTraits" or NativeCreatureClassification.Section ||
            section.StartsWith("ability.", StringComparison.Ordinal) && section.Length > 8));

    private static bool ValidAbility(AbilityInput x) =>
        (x.Shape == "line" && x.WidthFeet is >= 1 and <= 200 || x.Shape == "cone" && x.WidthFeet is null) &&
        x.LengthFeet is >= 1 and <= 1000 && x.SaveId is "fortitude" or "reflex" or "will" &&
        !string.IsNullOrWhiteSpace(x.UsageGroupId) && x.UsesPerEncounter is >= 1 and <= 10 &&
        x.MaximumTargets is null or (>= 1 and <= 100) &&
        (x.DamageTypeId is "acid" or "cold" or "fire" or "lightning" or "poison" &&
            x.DamageDice is >= 1 and <= 100 && x.DamageDieFaces is >= 2 and <= 100 &&
            x.PushFeet is null && x.Control is null ||
            x.DamageTypeId is null && x.DamageDice is null && x.DamageDieFaces is null &&
            (x.PushFeet is >= 1 and <= 100 && x.Control is null ||
             x.PushFeet is null && x.Control is { Kind: "sleep" or "slow" or "weaken" or "paralyze",
                 Name.Length: > 0 and <= 80, OnFailedSave.Length: > 0 and <= 700 })) &&
        (x.LingeringDamageDieFaces is null || x.DamageTypeId is not null && x.LingeringDamageDieFaces is >= 2 and <= 100);

    private static bool TryAbilityDc(NativeCreatureCompositionResult result, out int dc)
    {
        dc = 0;
        var values = result.Values.ToDictionary(x => x.Identity, x => x.Candidate.Value);
        var proficiency = values.GetValueOrDefault(new("proficiencyBonus"));
        var constitution = values.GetValueOrDefault(new("abilityScores", "constitution"));
        if (proficiency.ValueKind != JsonValueKind.Number || !proficiency.TryGetInt32(out var pm) || pm is < 0 or > 100 ||
            constitution.ValueKind != JsonValueKind.Number || !constitution.TryGetInt32(out var con) || con is < 0 or > 100)
            return false;
        // Draft Dragon convention; not a universal DC formula or executable save policy.
        dc = 10 + pm + NativeStatisticArithmetic.AbilityModifier(con);
        return true;
    }
}
