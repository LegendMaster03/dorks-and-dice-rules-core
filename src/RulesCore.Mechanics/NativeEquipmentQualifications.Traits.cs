using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>A derived reference projection, not an authorization to execute effects.</summary>
public sealed record NativeEquipmentTrainingProfile(
    NativeEquipmentCoverage Coverage, NativeTraitInheritanceResult Traits);

public sealed partial class NativeEquipmentQualifications
{
    /// <summary>Resolve training and the catalog-derived trait progression
    /// together. No caller-supplied handling or material facts are accepted.</summary>
    public NativeEquipmentTrainingProfile DescribeTraining(
        NativeEquipmentQualificationProjection projection, string equipmentId)
    {
        var coverage = Covers(projection, equipmentId);
        var traits = coverage.Status == "resolved"
            ? ResolveEquipmentTraits(equipmentId, coverage.TrainingLevel,
                new Dictionary<string, bool>(StringComparer.Ordinal))
            : new NativeTraitInheritanceResult("unresolved", [], coverage.Issues);
        return new(coverage, traits);
    }

    // One traversal for qualification coverage and trait sourcing. A validated
    // snapshot has an acyclic graph; the visited set deduplicates shared ancestors.
    private HashSet<string>? ResolveDirectGroupClosure(string typeId)
    {
        if (!catalog.TryGetById(typeId, out var type) ||
            type?.Category != "equipment-type" ||
            !TryArray(type.Definition, "groupIds", out var memberships) ||
            CategoryOf(typeId) is not { } category)
            return null;

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        return Visit(memberships) ? visited : null;

        bool Visit(JsonElement references)
        {
            foreach (var reference in references.EnumerateArray())
            {
                if (reference.ValueKind != JsonValueKind.String ||
                    reference.GetString() is not { } id || !ValidId(id))
                    return false;
                if (visited.Contains(id)) continue;
                if (!visiting.Add(id) || !catalog.TryGetById(id, out var group) ||
                    group?.Category != "equipment-group" || CategoryOf(id) != category)
                    return false;
                if (group.Definition.TryGetProperty("parentGroupIds", out var parents) &&
                    (parents.ValueKind != JsonValueKind.Array || !Visit(parents)))
                    return false;
                visiting.Remove(id);
                visited.Add(id);
            }
            return true;
        }
    }

    /// <summary>Trusted mechanics composition boundary. Project direct grants
    /// from the selected type, each ancestor group once, and the linked item
    /// definition if supplied. Additional verified sources represent the actual
    /// item properties, material and configuration, not user assertions.
    /// Training must already be authoritatively resolved; canonical trait links
    /// are read from the same immutable native catalog.
    /// No public API accepts this method's inputs as evidence of entitlement.</summary>
    internal NativeTraitInheritanceResult ResolveEquipmentTraits(
        string equipmentId, int? trainingLevel,
        IReadOnlyDictionary<string, bool> verifiedFacts,
        IReadOnlyList<NativeTraitGrantSource>? additionalVerifiedSources = null)
    {
        if (!ValidId(equipmentId) || !catalog.TryGetById(equipmentId, out var entity) ||
            entity is null || entity.Category is not ("equipment-type" or "item"))
            return Fail("unknown-equipment-type", equipmentId ?? "equipment");
        var typeId = entity.Category == "item"
            ? Text(entity.Definition, "equipmentTypeId") : entity.Id;
        if (typeId is null || !catalog.TryGetById(typeId, out var type) ||
            type is null || ResolveDirectGroupClosure(typeId) is not { } groups)
            return Fail("unresolved-equipment-group", equipmentId);

        var definitions = new List<NativeTraitInheritanceDefinition>();
        foreach (var trait in EquipmentOfKind("trait").Where(trait =>
            NativeTraitDefinitionCatalog.SupportsDirectGrantTarget(catalog, trait)))
        {
            if (!NativeTraitGrantCatalog.TryReadGrants(trait.Definition, out var grants))
                return Fail("invalid-trait-grants", trait.Id);
            definitions.Add(new(trait.Id, grants));
        }

        var sources = new List<NativeTraitGrantSource>();
        if (!Add(type)) return Fail("invalid-equipment-trait-grants", type.Id);
        foreach (var id in groups.OrderBy(id => id, StringComparer.Ordinal))
            if (!catalog.TryGetById(id, out var group) || group is null || !Add(group))
                return Fail("invalid-equipment-trait-grants", id);
        if (entity.Category == "item" && !Add(entity))
            return Fail("invalid-equipment-trait-grants", entity.Id);

        sources.AddRange(additionalVerifiedSources ?? []);
        return NativeTraitInheritance.Resolve(definitions, sources, trainingLevel, verifiedFacts);

        bool Add(NativeRuleEntity source)
        {
            if (!NativeTraitGrantCatalog.TryReadGrants(source.Definition, out var grants))
                return false;
            if (grants.Count > 0)
                sources.Add(new(source.Id, source.Id, grants));
            return true;
        }

        static NativeTraitInheritanceResult Fail(string code, string path) =>
            new("unresolved", [], [new(code, path, "Equipment trait sources are not fully resolved.")]);
    }
}
