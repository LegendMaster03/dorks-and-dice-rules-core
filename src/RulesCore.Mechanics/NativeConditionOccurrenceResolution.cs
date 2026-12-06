using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// The existing owner retains independent roots and their source timing.
public sealed record NativeConditionOccurrence(string TargetId, string ConditionId, string SourceOccurrenceId);
public sealed record NativeConditionOccurrenceChange(NativeConditionOccurrence Occurrence, bool Add)
{
    public static NativeConditionOccurrenceChange From(NativeGrappleConditionChange c) =>
        new(new(c.TargetId, c.ConditionId, c.SourceOccurrenceId), c.Add);
    public static NativeConditionOccurrenceChange From(NativeHealthConditionChange c) =>
        new(new(c.TargetId, c.ConditionId, c.SourceOccurrenceId), c.Add);
}
public sealed record NativeConditionOccurrenceSnapshot(string ScopeId, string RulesetId, string Fingerprint,
    long Revision, IReadOnlyList<NativeConditionOccurrence> Roots);
public sealed record NativeConditionOccurrenceCommand(string EventId, string ScopeId, long ExpectedRevision,
    IReadOnlyList<NativeConditionOccurrenceChange> Changes);
public sealed record NativeConditionContribution(NativeConditionOccurrence Root, string EffectiveConditionId);
public sealed record NativeConditionOnApply(NativeConditionOccurrence Root, string ConditionId, string EventKind);
public sealed record NativeConditionConcentrationEnd(string TargetId, string ConditionId, string SourceOccurrenceId);
public interface INativeConditionOccurrenceAuthority
{
    /// <summary>Verify exact live roots, source, target, timing, immunity,
    /// suppression, independent hold relation, eligibility and ending trigger,
    /// complete coverage and event uniqueness. Commit actual on-apply,
    /// maintenance and other owning transitions with this candidate or none.</summary>
    bool Authorizes(NativeCatalogSnapshot catalog, NativeConditionOccurrenceSnapshot snapshot,
        NativeConditionOccurrenceCommand command, NativeConditionOccurrencePlan candidate);
}
public sealed record NativeConditionOccurrencePlan(string Status,
    NativeConditionOccurrenceSnapshot? Snapshot = null,
    IReadOnlyList<NativeConditionContribution>? Contributions = null,
    IReadOnlyList<NativeConditionOnApply>? OnApply = null,
    IReadOnlyList<NativeConditionConcentrationEnd>? ConcentrationEnds = null, string? Reason = null);

/// <summary>Source-specific receiving contract, not a new condition store.
/// Conditional inheritance, leveled conditions and source-specific effect
/// execution remain with specialized authorized procedures.</summary>
public static class NativeConditionOccurrenceResolution
{
    private const int Limit = 10000;
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256;
    private static bool Valid(NativeConditionOccurrence? o) => o is not null &&
        Id(o.TargetId) && Id(o.ConditionId) && Id(o.SourceOccurrenceId);
    private static NativeConditionOccurrencePlan Fail(string status, string reason) => new(status, Reason: reason);
    private static string? ReadString(JsonElement b, string key) =>
        b.ValueKind == JsonValueKind.Object && b.TryGetProperty(key, out var v) &&
        v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool ReadIds(JsonElement body, string key, out string[] ids)
    {
        ids = [];
        if (!body.TryGetProperty(key, out var values)) return true;
        if (values.ValueKind != JsonValueKind.Array || values.GetArrayLength() > 100 ||
            values.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.String || !Id(x.GetString()))) return false;
        ids = values.EnumerateArray().Select(x => x.GetString()!).ToArray();
        return ids.Distinct(StringComparer.Ordinal).Count() == ids.Length;
    }
    private sealed record Definition(string[] Children, string[] Persists, string[] OnApply,
        bool EndsConcentration, bool RequiresLinkedGrapple);
    private static Definition? Load(NativeCatalogSnapshot catalog, string id)
    {
        if (!catalog.TryGetById(id, out var entry) || entry is null || entry.Category != "condition") return null;
        var b = entry.Definition;
        if (b.TryGetProperty("derivedConditions", out _) ||
            !ReadIds(b, "appliesConditions", out var children) ||
            !ReadIds(b, "persistsAfterEnding", out var persists) ||
            persists.Any(x => !children.Contains(x, StringComparer.Ordinal))) return null;
        bool requires = false;
        if (b.TryGetProperty("requiresConditions", out var required))
        {
            if (id != "condition.pinned" || required.ValueKind != JsonValueKind.Array ||
                required.GetArrayLength() != 1) return null;
            var q = required[0];
            if (ReadString(q, "condition") != "condition.grappled" ||
                ReadString(q, "sourceRelation") != "same-pinner" ||
                !q.TryGetProperty("mustBeIndependentlyActive", out var independent) ||
                independent.ValueKind != JsonValueKind.True) return null;
            requires = true;
        }
        var events = new List<string>();
        if (b.TryGetProperty("onApply", out var onApply))
        {
            if (onApply.ValueKind != JsonValueKind.Array) return null;
            foreach (var item in onApply.EnumerateArray())
            {
                if (ReadString(item, "event") != "drop-held-objects") return null;
                events.Add("drop-held-objects");
            }
        }
        if (!b.TryGetProperty("effects", out var effects) || effects.ValueKind != JsonValueKind.Array) return null;
        bool end = false;
        foreach (var effect in effects.EnumerateArray())
        {
            if (effect.ValueKind != JsonValueKind.Object) return null;
            if (ReadString(effect, "type") != "concentration") continue;
            if (ReadString(effect, "operation") != "end" || effect.TryGetProperty("when", out _)) return null;
            end = true;
        }
        return new(children, persists, events.Distinct(StringComparer.Ordinal).ToArray(), end, requires);
    }

    public static NativeConditionOccurrencePlan Plan(NativeCatalogSnapshot catalog,
        NativeConditionOccurrenceSnapshot snapshot, NativeConditionOccurrenceCommand command,
        INativeConditionOccurrenceAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        if (snapshot.RulesetId != catalog.RulesetId || snapshot.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (!Id(snapshot.ScopeId) || command.ScopeId != snapshot.ScopeId || !Id(command.EventId) ||
            snapshot.Revision is < 0 or long.MaxValue || snapshot.Roots is null ||
            snapshot.Roots.Count > Limit || snapshot.Roots.Any(x => !Valid(x)) ||
            snapshot.Roots.Distinct().Count() != snapshot.Roots.Count || command.Changes is null ||
            command.Changes.Count is < 1 or > Limit || command.Changes.Any(x => x is null || !Valid(x.Occurrence)) ||
            command.Changes.Select(x => x.Occurrence).Distinct().Count() != command.Changes.Count)
            return Fail("invalid-input", "Exact distinct root applications and changes required.");
        if (snapshot.Revision != command.ExpectedRevision)
            return Fail("stale-revision", "Condition occurrence state changed.");

        var definitions = new Dictionary<string, Definition>(StringComparer.Ordinal);
        Definition? Get(string id)
        {
            if (definitions.TryGetValue(id, out var existing)) return existing;
            var definition = Load(catalog, id);
            if (definition is not null) definitions[id] = definition;
            return definition;
        }
        bool Expand(NativeConditionOccurrence root, string id, HashSet<string> visiting,
            HashSet<NativeConditionContribution> output)
        {
            if (visiting.Count >= 100 || !visiting.Add(id) || Get(id) is not { } d) return false;
            if (output.Add(new(root, id)))
            {
                if (output.Count > Limit) return false;
                foreach (var child in d.Children)
                    if (!Expand(root, child, visiting, output)) return false;
            }
            visiting.Remove(id);
            return true;
        }
        bool Project(HashSet<NativeConditionOccurrence> roots, HashSet<NativeConditionContribution> output)
        {
            foreach (var root in roots)
            {
                if (Get(root.ConditionId) is not { } d ||
                    d.RequiresLinkedGrapple && !roots.Contains(root with { ConditionId = "condition.grappled" }) ||
                    !Expand(root, root.ConditionId, new(StringComparer.Ordinal), output)) return false;
            }
            return true;
        }

        var roots = snapshot.Roots.ToHashSet();
        var before = new HashSet<NativeConditionContribution>();
        if (!Project(roots, before))
            return Fail("adjudication-required", "Existing conditions require supported inheritance and linked roots.");
        var retained = new HashSet<NativeConditionOccurrence>();
        foreach (var change in command.Changes)
        {
            var o = change.Occurrence;
            if (Get(o.ConditionId) is not { } d)
                return Fail("adjudication-required", "Condition requires a specialized receiving procedure.");
            if (change.Add)
            {
                if (!roots.Add(o)) return Fail("duplicate", "Independent application already exists.");
            }
            else
            {
                if (!roots.Remove(o)) return Fail("ineligible", "Exact independent application not found.");
                foreach (var child in d.Persists) retained.Add(o with { ConditionId = child });
            }
        }
        if (command.Changes.Any(x => !x.Add && retained.Contains(x.Occurrence)))
            return Fail("adjudication-required", "Persistent child requires a separate eligible ending event.");
        roots.UnionWith(retained);
        var after = new HashSet<NativeConditionContribution>();
        if (roots.Count > Limit || !Project(roots, after))
            return Fail("adjudication-required", "Resulting inheritance or linked prerequisite unresolved.");
        var applied = new List<NativeConditionOnApply>();
        var concentration = new List<NativeConditionConcentrationEnd>();
        foreach (var contribution in after.Except(before).Where(x => !retained.Contains(x.Root)))
        {
            var d = definitions[contribution.EffectiveConditionId];
            foreach (var kind in d.OnApply)
                applied.Add(new(contribution.Root, contribution.EffectiveConditionId, kind));
            if (d.EndsConcentration)
                concentration.Add(new(contribution.Root.TargetId, contribution.EffectiveConditionId,
                    contribution.Root.SourceOccurrenceId));
        }
        var next = snapshot with { Revision = snapshot.Revision + 1, Roots = Array.AsReadOnly(roots
            .OrderBy(x => x.TargetId, StringComparer.Ordinal).ThenBy(x => x.ConditionId, StringComparer.Ordinal)
            .ThenBy(x => x.SourceOccurrenceId, StringComparer.Ordinal).ToArray()) };
        var plan = new NativeConditionOccurrencePlan("resolved", next,
            Array.AsReadOnly(after.OrderBy(x => x.Root.TargetId, StringComparer.Ordinal)
                .ThenBy(x => x.EffectiveConditionId, StringComparer.Ordinal)
                .ThenBy(x => x.Root.SourceOccurrenceId, StringComparer.Ordinal)
                .ThenBy(x => x.Root.ConditionId, StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(applied.OrderBy(x => x.Root.TargetId, StringComparer.Ordinal)
                .ThenBy(x => x.ConditionId, StringComparer.Ordinal).ThenBy(x => x.Root.SourceOccurrenceId, StringComparer.Ordinal)
                .ThenBy(x => x.Root.ConditionId, StringComparer.Ordinal).ThenBy(x => x.EventKind, StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(concentration.Distinct().OrderBy(x => x.TargetId, StringComparer.Ordinal)
                .ThenBy(x => x.ConditionId, StringComparer.Ordinal).ThenBy(x => x.SourceOccurrenceId, StringComparer.Ordinal).ToArray()));
        return authority.Authorizes(catalog, snapshot, command, plan) ? plan :
            Fail("unauthorized", "Exact condition and dependent consequences not verified.");
    }
}
