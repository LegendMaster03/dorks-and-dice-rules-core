using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Initial catalog mapping for shared size, movement and senses.
/// Static composition only; other fields remain with the ordinary reader.</summary>
internal static class NativeCreatureFamilyCatalog
{
    private static readonly string[] Sections = ["sizeId", "movementSpeeds", "senses"];
    private static string[] Ids(JsonElement record, string field)
    {
        if (!record.TryGetProperty(field, out var value)) return [];
        if (value.ValueKind != JsonValueKind.Array || value.EnumerateArray().Any(x =>
            x.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(x.GetString())))
            throw new JsonException("Invalid Family references: " + field);
        return value.EnumerateArray().Select(x => x.GetString()!).ToArray();
    }

    private static List<NativeCreatureCharacteristic> Fields(JsonElement body)
    {
        if (body.ValueKind != JsonValueKind.Object) throw new JsonException("Invalid Family definition.");
        var fields = new List<NativeCreatureCharacteristic>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in body.EnumerateObject())
        {
            if (!Sections.Contains(field.Name, StringComparer.Ordinal) || !seen.Add(field.Name))
                throw new JsonException("Unsupported or duplicate Family field: " + field.Name);
            if (field.Name == "sizeId")
            {
                if (field.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                    throw new JsonException("Invalid Family size.");
                fields.Add(new(new(field.Name), field.Value));
            }
            else
            {
                if (field.Value.ValueKind != JsonValueKind.Object)
                    throw new JsonException("Expected keyed Family field: " + field.Name);
                foreach (var item in field.Value.EnumerateObject())
                {
                    if (item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetInt32(out _))
                        throw new JsonException("Expected integer Family characteristic.");
                    fields.Add(new(new(field.Name, item.Name), item.Value));
                }
            }
        }
        return fields;
    }

    private static NativeCreatureDefinitionFragment Fragment(string id, NativeCreatureDefinitionLayer layer,
        JsonElement record, List<NativeCreatureCharacteristic> fields, string[] parents)
    {
        NativeCreatureCharacteristicKey[] remove = record.TryGetProperty("removeCharacteristics", out var removed)
            ? removed.Deserialize<NativeCreatureCharacteristicKey[]>(new JsonSerializerOptions(JsonSerializerDefaults.Web))
                ?? throw new JsonException("Invalid Family removals.")
            : [];
        var clear = Ids(record, "clearSections");
        if (remove.Any(k => k is null || !Sections.Contains(k.Section, StringComparer.Ordinal) ||
                (k.Section == "sizeId") != (k.Key is null)) ||
            clear.Any(s => !Sections.Contains(s, StringComparer.Ordinal) || s == "sizeId"))
            throw new JsonException("Invalid Family removal or clear.");
        return new(id, layer, parents, fields, remove, clear);
    }

    internal static NativeCreatureInnateProfile Compose(NativeCatalogSnapshot catalog, string id,
        JsonElement record, JsonElement body, NativeCreatureInnateProfile local)
    {
        var parents = Ids(record, "parentFamilyIds");
        if (parents.Length == 0 && !record.TryGetProperty("removeCharacteristics", out _) &&
            !record.TryGetProperty("clearSections", out _)) return local;
        var nodes = new List<NativeCreatureDefinitionFragment>();
        var pending = new Queue<string>(parents);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (pending.TryDequeue(out var parent))
        {
            if (!seen.Add(parent)) continue;
            if (!catalog.TryGetById(parent, out var entity) || entity?.Category != "monsterFamily" ||
                !entity.Definition.TryGetProperty("definition", out var definition))
                throw new JsonException("Unknown or invalid Family: " + parent);
            var ancestors = Ids(entity.Definition, "parentFamilyIds");
            nodes.Add(Fragment(parent, NativeCreatureDefinitionLayer.Family,
                entity.Definition, Fields(definition), ancestors));
            foreach (var ancestor in ancestors) pending.Enqueue(ancestor);
        }

        var fields = new List<NativeCreatureCharacteristic>();
        bool ExplicitNull(string section) =>
            body.TryGetProperty("nativeEffectiveProfile", out var profile) &&
                profile.ValueKind == JsonValueKind.Object && profile.TryGetProperty(section, out var overlay)
                ? overlay.ValueKind == JsonValueKind.Null
                : body.TryGetProperty(section, out var direct) && direct.ValueKind == JsonValueKind.Null;
        if (local.SizeId is not null || ExplicitNull("sizeId"))
            fields.Add(new(new("sizeId"), JsonSerializer.SerializeToElement(local.SizeId)));
        void AddMap(string section, IReadOnlyDictionary<string, int>? map)
        {
            if (map is not null)
                foreach (var item in map)
                    fields.Add(new(new(section, item.Key), JsonSerializer.SerializeToElement(item.Value)));
        }
        AddMap("movementSpeeds", local.MovementSpeeds);
        AddMap("senses", local.Senses);
        var target = Fragment(id, NativeCreatureDefinitionLayer.Creature, record, fields, parents);
        target = target with { ClearSections = (target.ClearSections ?? [])
            .Concat(Sections.Where(s => s != "sizeId" && ExplicitNull(s))).Distinct(StringComparer.Ordinal).ToArray() };
        nodes.Add(target);
        var result = NativeCreatureDefinitionComposition.Resolve(nodes, id);
        if (!result.Resolved)
            throw new JsonException("Unresolved Family composition: " + id + ": " +
                string.Join("; ", result.Errors.Concat(result.Conflicts.Select(c => c.Identity.ToString()))));

        bool Represented(string section) => nodes.Any(n =>
            n.Characteristics.Any(c => c.Identity.Section == section) ||
            (n.Remove ?? []).Any(k => k.Section == section) ||
            (n.ClearSections ?? []).Contains(section, StringComparer.Ordinal));
        IReadOnlyDictionary<string, int>? Map(string section, IReadOnlyDictionary<string, int>? original) =>
            ExplicitNull(section) ? null : Represented(section) ? result.Values.Where(v => v.Identity.Section == section)
                .ToDictionary(v => v.Identity.Key!, v => v.Candidate.Value.GetInt32(), StringComparer.Ordinal) : original;
        var size = result.Values.SingleOrDefault(v => v.Identity.Section == "sizeId");
        return local with
        {
            SizeId = Represented("sizeId") ? size?.Candidate.Value.GetString() : local.SizeId,
            MovementSpeeds = Map("movementSpeeds", local.MovementSpeeds),
            Senses = Map("senses", local.Senses)
        };
    }
}
