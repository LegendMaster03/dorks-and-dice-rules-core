using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>A host-resolved source entitlement, not a public request or an
/// entitlement issuer. Its producer must verify ownership and canonical scope.
/// SpellIds is the resolved repertoire (including any applicable learned choices).
/// </summary>
public sealed record NativeSpellGrantScope(string RulesetId, string Fingerprint,
    string GrantId, string SourceId,
    string OccurrenceId, int MaximumAccessLevel, string CastingAbility,
    IReadOnlyList<string> SpellIds, IReadOnlyList<NativeCastingMethod> Methods);

public sealed record NativeSpellAccessResult(string Status, string SpellId,
    string? GrantId, string? SourceId, string? OccurrenceId,
    string? CastingAbility, NativeSpellFacts? Facts,
    IReadOnlyList<NativeCastingMethod> CompatibleMethods, string? Reason = null,
    bool Executable = false);

/// <summary>Read-only evaluator of already scoped grants. Does not authenticate
/// arbitrary input, learn spells, authorize payment, or execute magic.
/// </summary>
public static class NativeSpellAccess
{
    public static NativeSpellAccessResult Evaluate(NativeCatalogSnapshot catalog,
        NativeSpellGrantScope grant, string spellId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(grant);
        NativeSpellAccessResult Result(string status, NativeSpellFacts? facts = null,
            IReadOnlyList<NativeCastingMethod>? methods = null, string? reason = null) =>
            new(status, spellId, grant.GrantId, grant.SourceId, grant.OccurrenceId,
                grant.CastingAbility, facts, methods ?? [], reason);

        if (grant.RulesetId != catalog.RulesetId || grant.Fingerprint != catalog.Fingerprint)
            return Result("unresolved", reason: "ruleset-version-mismatch");
        if (!Id(grant.GrantId) || !Id(grant.SourceId) || !Id(grant.OccurrenceId) ||
            grant.MaximumAccessLevel is < 0 or > 9 ||
            grant.CastingAbility is not ("strength" or "dexterity" or "constitution"
                or "intelligence" or "wisdom" or "charisma") ||
            grant.SpellIds is null || grant.SpellIds.Count > 4096 ||
            grant.SpellIds.Any(x => !Id(x)) ||
            grant.Methods is null || grant.Methods.Count is < 1 or > 5 ||
            grant.Methods.Any(x => !Enum.IsDefined(x)) ||
            grant.Methods.Distinct().Count() != grant.Methods.Count ||
            grant.Methods.All(x => x == NativeCastingMethod.Ritual))
            return Result("unresolved", reason: "spell-grant-invalid");

        if (!catalog.TryGetById(grant.SourceId, out var source) || source is null)
            return Result("unresolved", reason: "spell-grant-source-unavailable");
        var read = NativeSpellCompatibility.Read(catalog, spellId);
        if (read.Facts is not { } facts)
            return Result("unresolved", reason: read.Reason);
        if (!grant.SpellIds.Contains(spellId, StringComparer.Ordinal))
            return Result("ineligible", facts, reason: "spell-outside-grant");
        if (facts.Level > grant.MaximumAccessLevel)
            return Result("ineligible", facts, reason: "spell-access-level");
        var compatible = grant.Methods.Where(m => m != NativeCastingMethod.Ritual &&
            NativeSpellCompatibility.Evaluate(facts, m).Status == "compatible").ToList();
        if (grant.Methods.Contains(NativeCastingMethod.Ritual) &&
            compatible.Any(primary => NativeSpellCompatibility.Evaluate(
                facts, NativeCastingMethod.Ritual, primary).Status == "compatible"))
            compatible.Add(NativeCastingMethod.Ritual);
        return compatible.Count == 0
            ? Result("ineligible", facts, reason: "no-compatible-authorized-method")
            : Result("eligible", facts, compatible);
    }

    private static bool Id(string? value) =>
        value is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(value);
}
