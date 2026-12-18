using System.Text.Json;

namespace RulesCore.Content;

public sealed record NativeCreatureTypeMembership(string TypeId, IReadOnlyList<string> SourceIds);

/// <summary>Resolved authored membership only. No inference from mechanical
/// Type ancestry, statistical defaults, physiology or eligibility rules.</summary>
public sealed record NativeCreatureClassificationResult(
    IReadOnlyList<NativeCreatureTypeMembership> Memberships, IReadOnlyList<string> Errors)
{
    public bool Resolved => Errors.Count == 0;
}

/// <summary>First pass of static native creature definition composition.
/// The caller supplies the canonical taxonomy and the Family/Creature
/// fragments, with Family parent edges only. Classification is a keyed set
/// of positive membership declarations. Removal and clear are branch-local.
/// The subsequent mechanical pass selects Type defaults only from the final
/// membership; it must not resurrect an excluded Type via a Family path.
/// This is not a persisted schema, external-source parser or acquisition rule.</summary>
public static class NativeCreatureClassification
{
    public const string Section = "creatureTypeIds";

    public static NativeCreatureClassificationResult Resolve(
        IReadOnlyList<NativeCreatureDefinitionFragment> definitions,
        string targetId, IReadOnlySet<string> knownTypeIds)
    {
        NativeCreatureClassificationResult Fail(string error) => new([], [error]);
        if (definitions is null || knownTypeIds is null)
            return Fail("Classification definitions and canonical taxonomy are required.");
        // Keep canonical identity ordinal even when the supplied set uses
        // a different comparer. Do not normalize unknown IDs into known ones.
        var taxonomy = knownTypeIds.ToHashSet(StringComparer.Ordinal);
        bool Known(string? id) => id is not null && taxonomy.Contains(id) &&
            id.StartsWith("creature-type.", StringComparison.Ordinal) &&
            id.Length > "creature-type.".Length && id == id.Trim();

        if (taxonomy.Any(id => !Known(id)))
            return Fail("Invalid canonical creature Type identity.");

        var classification = new List<NativeCreatureDefinitionFragment>();
        foreach (var definition in definitions)
        {
            if (definition is null || definition.Layer is not
                (NativeCreatureDefinitionLayer.Family or NativeCreatureDefinitionLayer.Creature) ||
                definition.Characteristics is null || definition.ParentIds is null ||
                definition.Characteristics.Any(c => c is null || c.Identity is null) ||
                (definition.Remove ?? []).Any(k => k is null))
                return Fail("Classification pass accepts only Family and Creature fragments with Family parents.");

            var members = definition.Characteristics.Where(c => c.Identity.Section == Section).ToArray();
            var removals = (definition.Remove ?? []).Where(k => k.Section == Section).ToArray();
            if (members.Any(c => !Known(c.Identity.Key) || c.Value.ValueKind != JsonValueKind.True) ||
                removals.Any(k => !Known(k.Key)))
                return Fail("Invalid creature Type membership or removal: " + definition.Id);

            classification.Add(definition with
            {
                Characteristics = members,
                Remove = removals,
                ClearSections = (definition.ClearSections ?? []).Where(s => s == Section).ToArray()
            });
        }

        var composed = NativeCreatureDefinitionComposition.Resolve(classification, targetId);
        if (!composed.Resolved)
            return new([], composed.Errors.Concat(composed.Conflicts.Select(c =>
                "Unresolved creature Type membership: " + c.Identity.Key)).ToArray());

        return new(Array.AsReadOnly(composed.Values.Select(v =>
            new NativeCreatureTypeMembership(v.Identity.Key!, v.Candidate.SourceIds)).ToArray()), []);
    }
}
