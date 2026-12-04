namespace RulesCore.Mechanics;

/// <summary>One direct trait grant. Conditions are positive facts evaluated by
/// the owning mechanics, not new physical rules or a client-supplied entitlement.</summary>
public sealed record NativeTraitGrant(string TraitId, int RequiredTrainingLevel = 0,
    IReadOnlyList<string>? RequiredFactIds = null);

/// <summary>Inheritance links for a canonical trait. Its mechanical effect is
/// defined by the owning system, not duplicated in this projection.</summary>
public sealed record NativeTraitInheritanceDefinition(string TraitId,
    IReadOnlyList<NativeTraitGrant> TraitGrants);

/// <summary>Direct grants from an independently verified source occurrence.
/// Equipment groups, types, properties, materials and modifications use this
/// same contract. The caller resolves group ancestry and source authority.</summary>
public sealed record NativeTraitGrantSource(string SourceId, string OccurrenceId,
    IReadOnlyList<NativeTraitGrant> TraitGrants);

/// <summary>One alternative route to a trait. Its gates are conjunctive;
/// distinct routes to the same trait are alternatives, never additional copies.</summary>
public sealed record NativeTraitGrantRoute(string SourceId, string OccurrenceId,
    string RootTraitId, int RequiredTrainingLevel, IReadOnlyList<string> RequiredFactIds,
    string Status);

public sealed record NativeResolvedTrait(string TraitId, string Status,
    IReadOnlyList<NativeTraitGrantRoute> Routes);

public sealed record NativeTraitInheritanceResult(string Status,
    IReadOnlyList<NativeResolvedTrait> Traits, IReadOnlyList<NativeIssue> Issues);

/// <summary>Pure, context-sensitive projection of direct and transitive trait
/// grants. Does not award training, verify source ownership, change items,
/// evaluate physical facts or execute any trait effect.</summary>
public static class NativeTraitInheritance
{
    public static NativeTraitInheritanceResult Resolve(
        IReadOnlyList<NativeTraitInheritanceDefinition> definitions,
        IReadOnlyList<NativeTraitGrantSource> sources,
        int? trainingLevel,
        IReadOnlyDictionary<string, bool> verifiedFacts)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(verifiedFacts);

        if (trainingLevel is < 0)
            return Invalid("invalid-trait-training-level", "trainingLevel",
                "Training level must be nonnegative or unresolved.");

        var byId = new Dictionary<string, NativeTraitInheritanceDefinition>(StringComparer.Ordinal);
        foreach (var definition in definitions)
            if (definition is null || !ValidId(definition.TraitId) ||
                definition.TraitGrants is null || !byId.TryAdd(definition.TraitId, definition))
                return Invalid("invalid-trait-definition", "definitions",
                    "Trait identities must be nonempty and unique, with explicit direct grants.");

        foreach (var definition in definitions)
            if (!ValidGrants(definition.TraitGrants))
                return Invalid("invalid-trait-grant", definition.TraitId,
                    "Grants must reference known traits with nonnegative training levels and valid fact identities.");

        foreach (var source in sources)
            if (source is null || !ValidId(source.SourceId) || !ValidId(source.OccurrenceId) ||
                source.TraitGrants is null || !ValidGrants(source.TraitGrants))
                return Invalid("invalid-trait-source", "sources",
                    "Each verified source occurrence must supply valid direct grants.");

        // Topological traversal validates the entire graph, including currently
        // unselected or locked traits. Repeated edges are harmless and cycles fail closed.
        var indegree = byId.Keys.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        foreach (var definition in definitions)
            foreach (var grant in definition.TraitGrants)
                indegree[grant.TraitId]++;
        var ready = new SortedSet<string>(indegree.Where(p => p.Value == 0).Select(p => p.Key),
            StringComparer.Ordinal);
        var order = new List<string>(byId.Count);
        while (ready.Count > 0)
        {
            var id = ready.Min!;
            ready.Remove(id);
            order.Add(id);
            foreach (var grant in byId[id].TraitGrants)
                if (--indegree[grant.TraitId] == 0) ready.Add(grant.TraitId);
        }
        if (order.Count != byId.Count)
            return Invalid("cyclic-trait-inheritance", "definitions",
                "Trait inheritance must be acyclic.");

        var routes = byId.Keys.ToDictionary(id => id, _ => new List<NativeTraitGrantRoute>(),
            StringComparer.Ordinal);
        foreach (var source in sources.OrderBy(s => s.SourceId, StringComparer.Ordinal)
            .ThenBy(s => s.OccurrenceId, StringComparer.Ordinal))
            foreach (var grant in source.TraitGrants)
                Add(grant.TraitId, source.SourceId, source.OccurrenceId, grant.TraitId,
                    grant.RequiredTrainingLevel, grant.RequiredFactIds ?? []);

        foreach (var id in order)
            foreach (var route in routes[id])
                foreach (var grant in byId[id].TraitGrants)
                    Add(grant.TraitId, route.SourceId, route.OccurrenceId, route.RootTraitId,
                        Math.Max(route.RequiredTrainingLevel, grant.RequiredTrainingLevel),
                        route.RequiredFactIds.Concat(grant.RequiredFactIds ?? []));

        var result = routes.Where(p => p.Value.Count > 0)
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new NativeResolvedTrait(p.Key, Aggregate(p.Value),
                p.Value.OrderBy(r => r.RequiredTrainingLevel)
                    .ThenBy(r => r.SourceId, StringComparer.Ordinal)
                    .ThenBy(r => r.OccurrenceId, StringComparer.Ordinal)
                    .ThenBy(r => r.RootTraitId, StringComparer.Ordinal).ToArray()))
            .ToArray();
        return new("resolved", result, []);

        bool ValidGrants(IReadOnlyList<NativeTraitGrant> grants) =>
            grants.All(g => g is not null && ValidId(g.TraitId) &&
                byId.ContainsKey(g.TraitId) && g.RequiredTrainingLevel >= 0 &&
                (g.RequiredFactIds ?? []).All(ValidId));

        void Add(string traitId, string sourceId, string occurrenceId, string rootTraitId,
            int requiredLevel, IEnumerable<string> requiredFacts)
        {
            var facts = requiredFacts.Distinct(StringComparer.Ordinal)
                .OrderBy(f => f, StringComparer.Ordinal).ToArray();
            var target = routes[traitId];
            if (target.Any(r => r.SourceId == sourceId && r.OccurrenceId == occurrenceId &&
                r.RootTraitId == rootTraitId && r.RequiredTrainingLevel == requiredLevel &&
                r.RequiredFactIds.SequenceEqual(facts, StringComparer.Ordinal)))
                return;
            var status = facts.Any(f => verifiedFacts.TryGetValue(f, out var value) && !value)
                ? "inapplicable"
                : trainingLevel is { } level && level < requiredLevel ? "locked"
                : (requiredLevel > 0 && trainingLevel is null) ||
                  facts.Any(f => !verifiedFacts.ContainsKey(f)) ? "unresolved"
                : "available";
            target.Add(new(sourceId, occurrenceId, rootTraitId, requiredLevel, facts, status));
        }
    }

    private static string Aggregate(IReadOnlyList<NativeTraitGrantRoute> routes) =>
        routes.Any(r => r.Status == "available") ? "available" :
        routes.Any(r => r.Status == "unresolved") ? "unresolved" :
        routes.Any(r => r.Status == "locked") ? "locked" : "inapplicable";

    private static bool ValidId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value == value.Trim();

    private static NativeTraitInheritanceResult Invalid(string code, string path, string detail) =>
        new("unresolved", [], [new(code, path, detail)]);
}
