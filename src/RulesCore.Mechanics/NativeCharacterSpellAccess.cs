using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeClassSpellAccessPreview(string ClassId, string OccurrenceId,
    string CastingAbility, int MaximumOrdinaryAccessLevel, int OrdinaryCantripsKnown,
    int OrdinarySpellsKnown, string RepertoireStatus, string? ResourceId,
    NativeResource? IndependentCastingResource = null);

public sealed record NativeInnateSpellAccessPreview(
    NativeOriginInnateSpellProgressionProjector.Spell Entitlement,
    string CanonicalSpellId, NativeSpellFactResult Reference);

public sealed record NativeSpellcastingPreview(
    NativeCharacterSpellAccessPreview Access, NativeCharacterOrdinaryCastingPreview Ordinary,
    bool OriginIncluded, bool PreviewOnly = true);

public sealed record NativeCharacterSpellAccessPreview(string RulesetId, string Fingerprint,
    string Status, IReadOnlyList<NativeClassSpellAccessPreview> ClassProfiles,
    IReadOnlyList<NativeSpellAccessResult> FixedClassSpells,
    IReadOnlyList<NativeInnateSpellAccessPreview> InnateSpells,
    IReadOnlyList<string> UnresolvedReasons,
    bool PreviewOnly = true,
    IReadOnlyList<NativeClassRepertoirePreview>? ClassRepertoires = null);

/// <summary>
/// Bounded read-only projection from existing native advancement and Origin
/// evaluators. The host must supply the actual owned character and authorized
/// Origin; neither this calculation nor a catalog match authenticates ownership.
/// No learned spell acquisition, current balance initialization, or casting.
/// </summary>
public static class NativeCharacterSpellAccess
{
    public static NativeCharacterSpellAccessPreview Project(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request, NativeOriginConstructionResult? origin = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        return FromProjection(catalog, request,
            new NativeCharacterProjector(catalog).Project(request), origin);
    }

    /// <summary>Combined read-only calculation; input is a hypothetical
    /// character unless the owning host separately verifies it.</summary>
    public static NativeSpellcastingPreview ProjectCasting(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request, NativeOrdinaryCastingProfile? profile,
        int? highTierMask = null, NativeOriginConstructionResult? origin = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        var character = new NativeCharacterProjector(catalog).Project(request, cancellationToken);
        return new(FromProjection(catalog, request, character, origin),
            NativeCharacterOrdinaryCasting.FromProjection(catalog, request, character,
                profile, highTierMask), origin is not null);
    }

    /// <summary>In-process adapter for an already evaluated, matching character.
    /// The host owns validation of the request/projection pairing. No client
    /// endpoint accepts an arbitrary projection as entitlement evidence.</summary>
    public static NativeCharacterSpellAccessPreview FromProjection(
        NativeCatalogSnapshot catalog, NativeCharacterRequest request,
        NativeCharacterProjection character, NativeOriginConstructionResult? origin) =>
        FromVerifiedProjection(catalog, request, character, origin, []);

    internal static NativeCharacterSpellAccessPreview ProjectWithVerifiedMethods(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request, IReadOnlyList<NativeCastingMethodGrantOccurrence> grants,
        IReadOnlyList<NativeSpellAcquisitionGrantOccurrence>? additional = null) =>
        FromVerifiedProjection(catalog, request, new NativeCharacterProjector(catalog).Project(request), null, grants, additional);

    /// <summary>Trusted in-process adapter for independently verified earned
    /// method sources; not a public character input or acquisition authority.</summary>
    public static NativeCharacterSpellAccessPreview FromVerifiedProjection(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request, NativeCharacterProjection character, NativeOriginConstructionResult? origin,
        IReadOnlyList<NativeCastingMethodGrantOccurrence> grants,
        IReadOnlyList<NativeSpellAcquisitionGrantOccurrence>? additional = null)
    {
        var classes = new List<NativeClassSpellAccessPreview>();
        var fixedSpells = new List<NativeSpellAccessResult>();
        var innate = new List<NativeInnateSpellAccessPreview>();
        var reasons = new List<string>();
        var repertoires = new List<NativeClassRepertoirePreview>();
        NativeCharacterSpellAccessPreview Finish(string status) =>
            new(catalog.RulesetId, catalog.Fingerprint, status,
                classes.ToArray(), fixedSpells.ToArray(), innate.ToArray(),
                reasons.Distinct(StringComparer.Ordinal).ToArray(), ClassRepertoires: repertoires.ToArray());

        if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
            character.Status == "invalid" ||
            character.RulesetId != catalog.RulesetId || character.Fingerprint != catalog.Fingerprint ||
            !character.Values.TryGetValue("advancement.total-level", out var level) ||
            level.Status != "resolved" || level.Value is not >= 0)
        {
            reasons.Add("character-advancement-unresolved");
            return Finish("unresolved");
        }

        var selections = request.LearnedSpellSelections ?? [];
        if (selections.Count > 4096 || selections.Any(s => s is null ||
            string.IsNullOrWhiteSpace(s.OccurrenceId) || s.OccurrenceId.Length > 160 ||
            string.IsNullOrWhiteSpace(s.SpellId) || s.SpellId.Length > 160 ||
            !s.SpellId.StartsWith("spell.", StringComparison.Ordinal)))
        {
            reasons.Add("learned-spell-selections-invalid");
            return Finish("unresolved");
        }
        if (selections.Any(s => !request.Advancements.Any(a => a.OccurrenceId == s.OccurrenceId)))
            reasons.Add("learned-spell-source-unavailable");

        // Only explicitly authored native repertoires are evaluated.
        // The separate Pact Magic profile retains its independent resource.
        foreach (var track in request.Advancements)
        {
            if (!catalog.TryGetById(track.ClassId, out var entity) || entity is null ||
                entity.Category != "class" ||
                !entity.Definition.TryGetProperty("definition", out var definition) ||
                definition.ValueKind != JsonValueKind.Object)
            {
                reasons.Add("spell-class-source-unavailable:" + track.ClassId);
                continue;
            }
            if (definition.TryGetProperty("spellcasting", out _))
            {
                var capacity = NativeEarnedSpellAcquisitionGrants.BonusCapacity(catalog, track, additional ?? []);
                var repertoire = NativeClassRepertoire.ProjectWithVerifiedMethods(catalog, request, character,
                    track, selections, grants.Where(g => g.TargetOccurrenceId == track.OccurrenceId).ToArray(),
                    capacity?.Spells ?? -1, capacity?.Cantrips ?? -1);
                repertoires.Add(repertoire);
                if (repertoire.Status != "resolved")
                    reasons.Add(repertoire.Reason ?? "class-repertoire-selections-unresolved:" + track.OccurrenceId);
            }
            else if (selections.Any(s => s.OccurrenceId == track.OccurrenceId))
                reasons.Add("learned-spell-repertoire-unavailable:" + track.OccurrenceId);
            if (track.ClassId != "class.warlock")
            {
                if (!definition.TryGetProperty("spellcasting", out _) &&
                    definition.TryGetProperty("spellcastingAbility", out _))
                    reasons.Add("spell-class-profile-unsupported:" + track.ClassId);
                continue;
            }

            if (!character.FeatureIds.Contains("class-feature.warlock.pact-magic", StringComparer.Ordinal) ||
                !definition.TryGetProperty("spellcastingAbility", out var ability) ||
                ability.ValueKind != JsonValueKind.String || ability.GetString() != "charisma" ||
                !definition.TryGetProperty("progression", out var rows) ||
                rows.ValueKind != JsonValueKind.Array)
            {
                reasons.Add("pact-magic-profile-unresolved");
                continue;
            }
            var current = rows.EnumerateArray().Where(row => Number(row, "level") == track.Level)
                .Take(2).ToArray();
            var pact = character.Resources.Where(resource => resource.Id == "resource.pact-magic")
                .Take(2).ToArray();
            if (current.Length != 1 || pact.Length != 1 ||
                Number(current[0], "ordinaryCantripsKnown") is not int cantrips || cantrips < 0 ||
                Number(current[0], "ordinarySpellsKnown") is not int spells || spells < 0 ||
                Number(current[0], "pactSlotLevel") is not int tier || tier is < 1 or > 5 ||
                pact[0].SpellLevel != tier || pact[0].Maximum <= 0)
            {
                reasons.Add("pact-magic-progression-unresolved");
                continue;
            }
            classes.Add(new(track.ClassId, track.OccurrenceId, "charisma", tier,
                cantrips, spells, repertoires.SingleOrDefault(r => r.OccurrenceId == track.OccurrenceId)?.Status
                    ?? "host-repertoire-unresolved", pact[0].Id, pact[0]));
            if (pact[0].Current is null)
                reasons.Add("pact-magic-saved-balance-unresolved");
            if (!repertoires.Any(r => r.OccurrenceId == track.OccurrenceId && r.Status == "resolved"))
                reasons.Add("warlock-host-repertoire-unresolved");

            // The selected native feature explicitly grants this one cantrip
            // independently of learned cantrip choices. The fixed grant is
            // read-only; host edition and beam resolution are still external.
            const string blastFeature = "class-feature.warlock.eldritch-blast";
            if (character.FeatureIds.Contains(blastFeature, StringComparer.Ordinal))
            {
                var grant = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
                    track.OccurrenceId + ":" + blastFeature, blastFeature, track.OccurrenceId,
                    0, "charisma", ["spell.eldritch-blast"], [NativeCastingMethod.Component]);
                var access = NativeSpellAccess.Evaluate(catalog, grant, "spell.eldritch-blast");
                fixedSpells.Add(access);
                if (access.Status != "eligible")
                    reasons.Add("warlock-eldritch-blast-reference-unresolved");
            }

        }

        if (origin is not null)
        {
            var course = NativeOriginInnateSpellProgressionProjector.ForCharacter(catalog, origin, character);
            if (course.Status is not ("resolved" or "none"))
                reasons.AddRange(course.UnresolvedReasons);
            else
                foreach (var spell in course.Spells)
                {
                    // Match the established Origin convention (unprefixed
                    // native spell suffix). Never resolve by display name.
                    var id = spell.SpellId.StartsWith("spell.", StringComparison.Ordinal)
                        ? spell.SpellId : "spell." + spell.SpellId;
                    var reference = NativeSpellCompatibility.Read(catalog, id);
                    innate.Add(new(spell, id, reference));
                    if (reference.Status != "resolved")
                        reasons.Add("origin-spell-reference-unavailable:" + spell.GrantId);
                }
        }
        // Origin grants retain actual locked/free/at-will/slot/habitat facts.
        // They are not flattened into ordinary Component Casting permissions.
        return Finish(reasons.Count > 0 ? "partial" : "resolved");
    }

    private static int? Number(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
        field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var number) ? number : null;
}
