using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Exact level-gated innate range term, not a detection or
/// visibility result, and not permission to see magical darkness.</summary>
public sealed record NativeAcquiredDarkvisionTerm(int StandaloneRangeFeet,
    int AddedRangeFeet, int RequiredCharacterLevel);

public sealed record NativePersonalDarkvisionScope(Guid CharacterId, long CharacterRevision,
    string RulesetId, string Fingerprint);

/// <summary>The existing character owner restores complete applicable
/// innate base range (excluding this canonical extension and all temporary
/// magical vision), selected acquired grants, and any applicable Origin
/// occurrence of the same canonical extension. Zero means verified absence.
/// The owner verifies form, suppression and exact source provenance. The
/// current level comes from the owner-restored character projection.</summary>
public sealed record NativePersonalDarkvisionEvidence(NativePersonalDarkvisionScope Scope,
    NativeCharacterProjection Projection, int OtherInnateRangeFeet,
    IReadOnlyList<string> ApplicableAcquiredGrantIds,
    IReadOnlyList<string> OtherApplicableExtensionGrantIds,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public interface INativePersonalDarkvisionReadAuthority
{
    NativePersonalDarkvisionEvidence? Load(NativePersonalDarkvisionScope scope);
}

public sealed record NativePersonalDarkvisionResult(string Status, int? RangeFeet = null,
    IReadOnlyList<string>? ActiveGrantIds = null, IReadOnlyList<string>? PendingGrantIds = null,
    NativeOriginDarkvisionProjector.SunlightSensitivity? RequiredSunlightSensitivity = null,
    IReadOnlyList<NativeCombatExecutionRevision>? ReadRevisions = null);

internal static class NativePassiveDarkvisionTrait
{
    internal const string TraitId = "trait.cavernous-sight";

    internal static bool TryRead(JsonElement value, [NotNullWhen(true)] out NativeAcquiredDarkvisionTerm? term)
    {
        term = null;
        if (value.ValueKind != JsonValueKind.Object ||
            value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                value.EnumerateObject().Count() ||
            !value.EnumerateObject().All(p => p.Name is "id" or "name" or "description" or
                "sense" or "rangeFeet" or "addToExistingDarkvisionFeet" or "requiredCharacterLevel" or "stacking") ||
            !value.TryGetProperty("sense", out var sense) || sense.ValueKind != JsonValueKind.String ||
            sense.GetString() != "darkvision" ||
            !value.TryGetProperty("stacking", out var stacking) || stacking.ValueKind != JsonValueKind.String ||
            stacking.GetString() != "once-per-feature")
            return false;
        static int? Positive(JsonElement payload, string field) =>
            payload.TryGetProperty(field, out var p) && p.ValueKind == JsonValueKind.Number &&
            p.TryGetInt32(out var n) && n is > 0 and <= 1_000_000 ? n : null;
        if (Positive(value, "rangeFeet") is not int range ||
            Positive(value, "addToExistingDarkvisionFeet") is not int added ||
            Positive(value, "requiredCharacterLevel") is not int level)
            return false;
        term = new(range, added, level);
        return true;
    }

    internal static int? Compose(int baseRange, NativeAcquiredDarkvisionTerm? active)
    {
        if (baseRange is < 0 or > 1_000_000) return null;
        long total = baseRange == 0 ? active?.StandaloneRangeFeet ?? 0 :
            (long)baseRange + (active?.AddedRangeFeet ?? 0);
        return total is >= 0 and <= 1_000_000 ? (int)total : null;
    }

    internal static NativePersonalDarkvisionResult ReadPersonal(NativeCatalogSnapshot catalog,
        NativePersonalDarkvisionScope scope, INativePersonalDarkvisionReadAuthority authority)
    {
        if (scope is null || scope.CharacterId == Guid.Empty || scope.CharacterRevision < 0 ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            authority.Load(scope) is not { } evidence || evidence.Scope != scope ||
            !NativeAcquiredPassiveTraits.TryReadPersonal(catalog, scope.CharacterId,
                scope.CharacterRevision, evidence.Projection, out var possessed) ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(scope.CharacterId,
                scope.CharacterRevision, evidence.ReadRevisions) ||
            evidence.Projection.Values.GetValueOrDefault("advancement.total-level") is not
                { Status: "resolved", Value: int level } || level <= 0 ||
            evidence.ApplicableAcquiredGrantIds is not { Count: <= 100 } acquired ||
            evidence.OtherApplicableExtensionGrantIds is not { Count: <= 1 } other ||
            acquired.Distinct(StringComparer.Ordinal).Count() != acquired.Count ||
            other.Any(id => !NativeCreatureAdvancement.Id(id) || possessed.Any(g => g.GrantId == id)) ||
            acquired.Any(id => !possessed.Any(g => g.GrantId == id && g.Darkvision is not null)) ||
            !NativeOriginDarkvisionProjector.TryReadSensitivityRule(catalog, out var threshold, out var drawbackId))
            return new("unresolved");

        NativeAcquiredDarkvisionTerm? term = null;
        var applicable = acquired.Concat(other).ToArray();
        if (applicable.Length != 0 &&
            (!catalog.TryGetById(TraitId, out var definition) ||
             !NativeTraitDefinitionCatalog.IsTrait(definition) ||
             !definition.Definition.TryGetProperty("trait", out var effect) || !TryRead(effect, out term)))
            return new("unresolved");

        // A nonrepeatable canonical term contributes once; preserve all
        // verified source identities. Do not count a temporary vision range
        // as an innate baseline or manufacture an additional drawback gene.
        bool active = term is not null && level >= term.RequiredCharacterLevel;
        if (Compose(evidence.OtherInnateRangeFeet, active ? term : null) is not int range)
            return new("unresolved");
        NativeOriginDarkvisionProjector.SunlightSensitivity? sensitivity = null;
        if (range > threshold &&
            !NativeOriginDarkvisionProjector.TryReadSunlightSensitivity(catalog, drawbackId, out sensitivity))
            return new("unresolved");
        return new("resolved", range, active ? applicable : [], active ? [] : applicable,
            sensitivity, evidence.ReadRevisions.ToArray());
    }
}
