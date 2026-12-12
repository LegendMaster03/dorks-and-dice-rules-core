using System.Text.Json;

namespace RulesCore.Content;

public enum NativeCreatureDefinitionLayer { Type, Family, Creature }

/// <summary>A schema-owned characteristic identity. Scalar fields have no key;
/// keyed collections identify entries by their existing mechanical identity.</summary>
public sealed record NativeCreatureCharacteristicKey(string Section, string? Key = null);
public sealed record NativeCreatureCharacteristic(NativeCreatureCharacteristicKey Identity, JsonElement Value);

/// <summary>Static declarations only, not an acquisition, advancement or runtime
/// effect contract. Omitted identities inherit. JSON null is an explicit unknown.
/// A clear removes inherited section entries; local definitions may then add entries.</summary>
public sealed record NativeCreatureDefinitionFragment(
    string Id, NativeCreatureDefinitionLayer Layer, IReadOnlyList<string> ParentIds,
    IReadOnlyList<NativeCreatureCharacteristic> Characteristics,
    IReadOnlyList<NativeCreatureCharacteristicKey>? Remove = null,
    IReadOnlyList<string>? ClearSections = null);

public sealed record NativeCreatureCharacteristicCandidate(JsonElement Value,
    NativeCreatureDefinitionLayer Layer, IReadOnlyList<string> SourceIds);
public sealed record NativeCreatureResolvedCharacteristic(NativeCreatureCharacteristicKey Identity,
    NativeCreatureCharacteristicCandidate Candidate);
public sealed record NativeCreatureCharacteristicConflict(NativeCreatureCharacteristicKey Identity,
    IReadOnlyList<NativeCreatureCharacteristicCandidate> Candidates);
public sealed record NativeCreatureCompositionResult(
    IReadOnlyList<NativeCreatureResolvedCharacteristic> Values,
    IReadOnlyList<NativeCreatureCharacteristicConflict> Conflicts,
    IReadOnlyList<string> Errors)
{
    public bool Resolved => Errors.Count == 0 && Conflicts.Count == 0;
}

/// <summary>Pure static composition. The caller owns canonical field/key mapping,
/// coverage, classification selection and mechanical validation. No statistics
/// are calculated here. Parent values are composed after branch-local operations;
/// distinct peer values are never resolved by traversal order.</summary>
public static class NativeCreatureDefinitionComposition
{
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value == value.Trim();
    private static bool Valid(NativeCreatureCharacteristicKey? key) =>
        key is not null && Id(key.Section) && (key.Key is null || Id(key.Key));

    public static NativeCreatureCompositionResult Resolve(
        IReadOnlyList<NativeCreatureDefinitionFragment> definitions, string targetId)
    {
        NativeCreatureCompositionResult Fail(string error) => new([], [], [error]);
        if (definitions is null || !Id(targetId)) return Fail("Invalid definition graph or target.");
        var byId = new Dictionary<string, NativeCreatureDefinitionFragment>(StringComparer.Ordinal);
        foreach (var node in definitions)
        {
            if (node is null || !Id(node.Id) || !Enum.IsDefined(node.Layer) ||
                node.ParentIds is null || node.Characteristics is null ||
                node.ParentIds.Any(p => !Id(p)) ||
                node.ParentIds.Distinct(StringComparer.Ordinal).Count() != node.ParentIds.Count ||
                node.Characteristics.Any(c => c is null || !Valid(c.Identity) ||
                    c.Value.ValueKind == JsonValueKind.Undefined) ||
                node.Characteristics.Select(c => c.Identity).Distinct().Count() != node.Characteristics.Count ||
                (node.Remove ?? []).Any(k => !Valid(k)) ||
                (node.Remove ?? []).Distinct().Count() != (node.Remove ?? []).Count ||
                (node.ClearSections ?? []).Any(s => !Id(s)) ||
                (node.ClearSections ?? []).Distinct(StringComparer.Ordinal).Count() != (node.ClearSections ?? []).Count ||
                node.Characteristics.Any(c => (node.Remove ?? []).Contains(c.Identity)) ||
                !byId.TryAdd(node.Id, node))
                return Fail("Invalid or duplicate declaration in creature definition: " + node?.Id);
        }
        if (!byId.ContainsKey(targetId)) return Fail("Unknown creature definition: " + targetId);
        foreach (var node in byId.Values.OrderBy(n => n.Id, StringComparer.Ordinal))
            foreach (var parentId in node.ParentIds)
                if (!byId.TryGetValue(parentId, out var parent) ||
                    parent.Layer == NativeCreatureDefinitionLayer.Creature ||
                    (int)parent.Layer > (int)node.Layer)
                    return Fail("Invalid parent: " + node.Id + " -> " + parentId);

        var graph = byId.ToDictionary(p => p.Key, p => p.Value.ParentIds, StringComparer.Ordinal);
        if (!NativeDefinitionGraph.TryOrder(graph, id => id, out var order))
            return Fail("Cyclic creature definition inheritance.");

        var resolved = new Dictionary<string,
            Dictionary<NativeCreatureCharacteristicKey, List<NativeCreatureCharacteristicCandidate>>>(StringComparer.Ordinal);
        foreach (var id in order.Reverse())
        {
            var node = byId[id];
            var values = new Dictionary<NativeCreatureCharacteristicKey, List<NativeCreatureCharacteristicCandidate>>();
            // Resolve peer branches within each immediate parent layer first.
            // A Family retaining a Type value is still a peer of another
            // Family that replaces that value. Do not erase their conflict
            // merely because the original declarations have different layers.
            var familyValues = new Dictionary<NativeCreatureCharacteristicKey, List<NativeCreatureCharacteristicCandidate>>();
            foreach (var parent in node.ParentIds.Order(StringComparer.Ordinal))
            {
                var destination = byId[parent].Layer == NativeCreatureDefinitionLayer.Family
                    ? familyValues : values;
                foreach (var entry in resolved[parent])
                    foreach (var candidate in entry.Value)
                        AddPeer(destination, entry.Key, candidate);
            }
            foreach (var entry in familyValues)
            {
                // An actual Family declaration outranks direct Type defaults,
                // but an inherited Type-only value does not acquire higher
                // precedence simply by passing through a Family. Preserve
                // all unresolved candidates of the peer Family branches.
                if (entry.Value.Any(c => c.Layer == NativeCreatureDefinitionLayer.Family))
                    values[entry.Key] = entry.Value;
                else
                    foreach (var candidate in entry.Value)
                        AddPeer(values, entry.Key, candidate);
            }
            foreach (var section in node.ClearSections ?? [])
                foreach (var key in values.Keys.Where(k => k.Section == section).ToArray())
                    values.Remove(key);
            foreach (var key in node.Remove ?? []) values.Remove(key);
            foreach (var local in node.Characteristics)
                values[local.Identity] = [new(local.Value.Clone(), node.Layer, Array.AsReadOnly(new[] { id }))];
            resolved.Add(id, values);
        }

        var effective = resolved[targetId].OrderBy(p => p.Key.Section, StringComparer.Ordinal)
            .ThenBy(p => p.Key.Key, StringComparer.Ordinal).ToArray();
        return new(
            Array.AsReadOnly(effective.Where(p => p.Value.Count == 1)
                .Select(p => new NativeCreatureResolvedCharacteristic(p.Key, p.Value[0])).ToArray()),
            Array.AsReadOnly(effective.Where(p => p.Value.Count > 1)
                .Select(p => new NativeCreatureCharacteristicConflict(p.Key, Array.AsReadOnly(p.Value.ToArray()))).ToArray()),
            []);
    }

    private static void AddPeer(
        Dictionary<NativeCreatureCharacteristicKey, List<NativeCreatureCharacteristicCandidate>> values,
        NativeCreatureCharacteristicKey key, NativeCreatureCharacteristicCandidate candidate)
    {
        if (!values.TryGetValue(key, out var candidates))
        {
            values.Add(key, [candidate]);
            return;
        }
        var equivalent = candidates.FindIndex(c => JsonElement.DeepEquals(c.Value, candidate.Value));
        if (equivalent < 0)
        {
            candidates.Add(candidate);
            return;
        }
        var old = candidates[equivalent];
        candidates[equivalent] = old with
        {
            Layer = (int)old.Layer >= (int)candidate.Layer ? old.Layer : candidate.Layer,
            SourceIds = Array.AsReadOnly(old.SourceIds.Concat(candidate.SourceIds)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray())
        };
    }
}
