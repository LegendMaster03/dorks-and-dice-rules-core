namespace RulesCore.Content;

/// <summary>Structural graph validation and deterministic topological order.
/// Edges point from a node to a dependency; the returned order is
/// dependents before dependencies. This assigns no mechanical precedence.</summary>
internal static class NativeDefinitionGraph
{
    internal static bool TryOrder<T>(
        IReadOnlyDictionary<string, IReadOnlyList<T>> definitions,
        Func<T, string> dependencyId, out IReadOnlyList<string> order)
    {
        order = [];
        var indegree = definitions.Keys.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
        foreach (var dependencies in definitions.Values)
            foreach (var dependency in dependencies)
            {
                var id = dependencyId(dependency);
                if (!indegree.TryGetValue(id, out var count)) return false;
                indegree[id] = count + 1;
            }

        var ready = new SortedSet<string>(indegree.Where(p => p.Value == 0).Select(p => p.Key),
            StringComparer.Ordinal);
        var sorted = new List<string>(definitions.Count);
        while (ready.Count > 0)
        {
            var id = ready.Min!;
            ready.Remove(id);
            sorted.Add(id);
            foreach (var dependency in definitions[id])
            {
                var next = dependencyId(dependency);
                if (--indegree[next] == 0) ready.Add(next);
            }
        }
        if (sorted.Count != definitions.Count) return false;
        order = sorted.AsReadOnly();
        return true;
    }
}
