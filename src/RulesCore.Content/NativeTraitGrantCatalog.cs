using System.Text.Json;

namespace RulesCore.Content;

/// <summary>One direct trait grant. Conditions are positive facts evaluated by
/// the owning mechanics, not new physical rules or a client-supplied entitlement.</summary>
public sealed record NativeTraitGrant(string TraitId, int RequiredTrainingLevel = 0,
    IReadOnlyList<string>? RequiredFactIds = null);

/// <summary>Inheritance links for a canonical trait. Its mechanical effect is
/// defined by the owning system, not duplicated in this projection.</summary>
public sealed record NativeTraitInheritanceDefinition(string TraitId,
    IReadOnlyList<NativeTraitGrant> TraitGrants);

/// <summary>Shared authoring reader for direct grants on native entities.
/// A canonical trait is a normal catalog entity of kind trait, not a separate
/// persisted progression or effect registry.</summary>
public static class NativeTraitGrantCatalog
{
    public static bool TryReadGrants(JsonElement definition, out IReadOnlyList<NativeTraitGrant> grants)
    {
        grants = [];
        if (definition.ValueKind != JsonValueKind.Object) return false;
        if (!definition.TryGetProperty("traitGrants", out var authored)) return true;
        if (authored.ValueKind != JsonValueKind.Array) return false;
        var result = new List<NativeTraitGrant>();
        foreach (var entry in authored.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object ||
                entry.EnumerateObject().Any(p => p.Name is not
                    ("traitId" or "requiredTrainingLevel" or "requiredFactIds")) ||
                entry.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                    entry.EnumerateObject().Count() ||
                !entry.TryGetProperty("traitId", out var rawId) ||
                rawId.ValueKind != JsonValueKind.String ||
                rawId.GetString() is not { } traitId || !ValidId(traitId))
                return false;
            var level = 0;
            if (entry.TryGetProperty("requiredTrainingLevel", out var rawLevel) &&
                (rawLevel.ValueKind != JsonValueKind.Number || !rawLevel.TryGetInt32(out level) || level < 0))
                return false;
            var facts = new List<string>();
            if (entry.TryGetProperty("requiredFactIds", out var rawFacts))
            {
                if (rawFacts.ValueKind != JsonValueKind.Array) return false;
                foreach (var fact in rawFacts.EnumerateArray())
                {
                    if (fact.ValueKind != JsonValueKind.String ||
                        fact.GetString() is not { } factId || !ValidId(factId))
                        return false;
                    facts.Add(factId);
                }
            }
            result.Add(new(traitId, level, facts));
        }
        grants = result;
        return true;
    }

    internal static void Validate(IReadOnlyList<NativeRuleEntity> entities)
    {
        var traits = entities.Where(NativeTraitDefinitionCatalog.IsTrait)
            .ToDictionary(e => e.Id, _ => (IReadOnlyList<NativeTraitGrant>)Array.Empty<NativeTraitGrant>(),
                StringComparer.Ordinal);

        foreach (var entity in entities)
        {
            if (!TryReadGrants(entity.Definition, out var grants))
                throw Invalid(entity.Id, "Malformed trait grants.");
            if (grants.Any(g => !traits.ContainsKey(g.TraitId)))
                throw Invalid(entity.Id, "Trait grants must reference canonical trait entities.");
            if (NativeTraitDefinitionCatalog.IsTrait(entity))
                traits[entity.Id] = grants;
        }

        if (!TryOrder(traits, out _))
            throw Invalid("traits", "Trait inheritance must be acyclic.");
    }

    /// <summary>Order the existing direct-grant graph for both catalog validation
    /// and Mastery route projection. This does not resolve acquisition, training,
    /// facts, applicability or mechanical effects. Every edge participates,
    /// including repeated references and currently locked grants.</summary>
    public static bool TryOrder(
        IReadOnlyDictionary<string, IReadOnlyList<NativeTraitGrant>> definitions,
        out IReadOnlyList<string> order) =>
        NativeDefinitionGraph.TryOrder(definitions, grant => grant.TraitId, out order);

    private static bool ValidId(string id) =>
        !string.IsNullOrWhiteSpace(id) && id == id.Trim() && id.Length <= 160;

    private static NativeCatalogLoadException Invalid(string id, string message) =>
        new("invalid_trait_reference", id + ": " + message);
}
