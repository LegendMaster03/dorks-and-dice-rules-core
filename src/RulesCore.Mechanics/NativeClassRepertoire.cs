using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One recorded learned selection, not evidence of source ownership.</summary>
public sealed record NativeLearnedSpellSelection(string OccurrenceId, string SpellId);

public sealed record NativeLearnedSpellChoiceResult(string SpellId, string Status, string? Reason = null);

public sealed record NativeClassRepertoirePreview(
    string ClassId, string OccurrenceId, string Status, string? KnowledgePolicy,
    int? MaximumAccessLevel, int? CantripLimit, int? LeveledSpellLimit,
    IReadOnlyList<NativeSpellAccessResult> EligibleCandidates,
    IReadOnlyList<NativeSpellAccessResult> GrantedSpells,
    IReadOnlyList<NativeLearnedSpellChoiceResult> RecordedSelections,
    string? Reason = null);

/// <summary>
/// Canonical class-authored repertoire and learned-selection evaluation.
/// A caller can preview choices, but cannot supply a repertoire, access tier,
/// methods, learned limits, or an authoritative campaign rule via this contract.
/// The owning host must independently establish actual saved advancement and
/// any acquisition/replacement event. This bounded slice supports class-level
/// repertoires; feature-specific and externally hosted lists remain unresolved.
/// </summary>
public static class NativeClassRepertoire
{
    public static NativeClassRepertoirePreview Project(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request, NativeCharacterProjection character,
        NativeAdvancement track, IReadOnlyList<NativeLearnedSpellSelection> selections) =>
        ProjectWithVerifiedMethods(catalog, request, character, track, selections, []);

    // Only the independently authorized spell-state path may supply source
    // grant occurrences. The ordinary preview does not infer them from choices.
    internal static NativeClassRepertoirePreview ProjectWithVerifiedMethods(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request, NativeCharacterProjection character,
        NativeAdvancement track, IReadOnlyList<NativeLearnedSpellSelection> selections,
        IReadOnlyList<NativeCastingMethodGrantOccurrence> grants, int verifiedBonusLeveledSpells = 0, int verifiedBonusCantrips = 0)
    {
        NativeClassRepertoirePreview Fail(string reason) =>
            new(track.ClassId, track.OccurrenceId, "unresolved", null, null, null, null,
                [], [], [], reason);
        if (character.Status == "invalid" || request.RulesetId != catalog.RulesetId ||
            request.Fingerprint != catalog.Fingerprint ||
            character.RulesetId != catalog.RulesetId || character.Fingerprint != catalog.Fingerprint ||
            !character.Values.TryGetValue("advancement.total-level", out var total) ||
            total.Status != "resolved" || total.Value is not >= 1 ||
            request.Advancements.Count(t => t.OccurrenceId == track.OccurrenceId) != 1 ||
            !request.Advancements.Contains(track) || track.Level is < 1 or > 20)
            return Fail("class-advancement-unresolved");
        if (!catalog.TryGetById(track.ClassId, out var entity) || entity is null ||
            entity.Category != "class" ||
            !entity.Definition.TryGetProperty("definition", out var definition) ||
            definition.ValueKind != JsonValueKind.Object ||
            !definition.TryGetProperty("spellcasting", out var casting) ||
            casting.ValueKind != JsonValueKind.Object)
            return Fail("class-repertoire-unavailable");
        var status = Text(definition, "rulesStatus");
        if (status is not null &&
            (status.Contains("gated", StringComparison.OrdinalIgnoreCase) ||
             status.Contains("legacy", StringComparison.OrdinalIgnoreCase)))
            return Fail("class-repertoire-not-active");
        if (Text(casting, "ability") is not ("strength" or "dexterity" or "constitution"
            or "intelligence" or "wisdom" or "charisma") ||
            Text(casting, "knowledge") is not ("known" or "full-list") ||
            Text(casting, "repertoire") is not ("explicit" or "method-compatible") ||
            !definition.TryGetProperty("progression", out var progression) ||
            progression.ValueKind != JsonValueKind.Array ||
            !casting.TryGetProperty("methods", out var methodArray) ||
            methodArray.ValueKind != JsonValueKind.Array ||
            methodArray.GetArrayLength() > 5)
            return Fail("class-repertoire-definition-invalid");

        var methods = new List<NativeCastingMethod>();
        if (!ReadMethods(methodArray, methods))
            return Fail("class-repertoire-method-invalid");
        var allowedSources = new HashSet<string>(StringComparer.Ordinal);
        if (casting.TryGetProperty("methodGrantSources", out var allowed))
        {
            if (allowed.ValueKind != JsonValueKind.Array || allowed.GetArrayLength() is < 1 or > 128)
                return Fail("class-method-source-definition-invalid");
            foreach (var source in allowed.EnumerateArray())
                if (source.ValueKind != JsonValueKind.String ||
                    source.GetString() is not { Length: > 0 and <= 160 } id ||
                    !allowedSources.Add(id))
                    return Fail("class-method-source-definition-invalid");
        }
        var groups = new HashSet<string>(StringComparer.Ordinal);
        var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var grant in grants)
        {
            if (grant.TargetClassId != track.ClassId || grant.TargetOccurrenceId != track.OccurrenceId ||
                grant.GrantedAtClassLevel < 1 || grant.GrantedAtClassLevel > track.Level ||
                !allowedSources.Contains(grant.SourceId) || !sources.Add(grant.SourceId) ||
                !catalog.TryGetById(grant.SourceId, out var source) || source is null ||
                !source.Definition.TryGetProperty("castingMethodGrant", out var authored) ||
                authored.ValueKind != JsonValueKind.Object ||
                Text(authored, "targetClassId") != track.ClassId ||
                Number(authored, "minimumClassLevel") is not int minimum ||
                minimum < 1 || minimum > grant.GrantedAtClassLevel ||
                !authored.TryGetProperty("methods", out var additions) ||
                additions.ValueKind != JsonValueKind.Array ||
                additions.GetArrayLength() is < 1 or > 5)
                return Fail("class-method-source-unresolved");
            if (authored.TryGetProperty("exclusiveGroup", out var group))
            {
                if (group.ValueKind != JsonValueKind.String ||
                    group.GetString() is not { Length: > 0 and <= 160 } key || !groups.Add(key))
                    return Fail("class-method-source-conflict");
            }
            var extra = new List<NativeCastingMethod>();
            if (!ReadMethods(additions, extra)) return Fail("class-repertoire-method-invalid");
            foreach (var method in extra)
                if (!methods.Contains(method)) methods.Add(method);
        }
        if (methods.Count == 0 || methods.All(m => m == NativeCastingMethod.Ritual))
            return Fail("class-repertoire-primary-method-required");
        var row = progression.EnumerateArray()
            .Where(r => Number(r, "level") == track.Level).Take(2).ToArray();
        if (row.Length != 1 ||
            Number(row[0], "maximumSpellAccessLevel") is not int tier || tier is < 0 or > 9)
            return Fail("class-repertoire-progression-unresolved");
        var knowledge = Text(casting, "knowledge")!;
        int? cantrips = Number(row[0], "ordinaryCantripsKnown");
        int? spells = Number(row[0], "ordinarySpellsKnown");
        // Full-list grants are explicit; no daily subset. Known progression
        // must specify separate cantrip and leveled limits.
        if (knowledge == "known" &&
            (cantrips is not (>= 0 and <= 4096) || spells is not (>= 0 and <= 4096)))
            return Fail("class-repertoire-limits-unresolved");

        if (verifiedBonusLeveledSpells is < 0 or > 4096 || verifiedBonusCantrips is < 0 or > 4096 ||
            (verifiedBonusLeveledSpells != 0 || verifiedBonusCantrips != 0) &&
            (knowledge != "known" || spells is null || cantrips is null ||
             spells > 4096 - verifiedBonusLeveledSpells || cantrips > 4096 - verifiedBonusCantrips))
            return Fail("class-repertoire-bonus-invalid");
        if (spells is int limit) spells = limit + verifiedBonusLeveledSpells;
        if (cantrips is int cantripLimit) cantrips = cantripLimit + verifiedBonusCantrips;
        var ids = new List<string>();
        if (Text(casting, "repertoire") == "explicit")
        {
            if (!casting.TryGetProperty("spellIds", out var list) ||
                list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > 4096)
                return Fail("class-repertoire-list-unresolved");
            foreach (var spell in list.EnumerateArray())
            {
                if (spell.ValueKind != JsonValueKind.String || spell.GetString() is not { Length: > 0 and <= 160 } id ||
                    !id.StartsWith("spell.", StringComparison.Ordinal) || ids.Contains(id, StringComparer.Ordinal))
                    return Fail("class-repertoire-list-invalid");
                ids.Add(id);
            }
        }
        else
        {
            // Method-derived repertoire is an explicit source authorization,
            // not a default inferred merely from possession of a method.
            for (int offset = 0; offset < 4096; offset += 100)
            {
                var page = catalog.Search(category: "spell", offset: offset, limit: 100);
                if (page.Total > 4096) return Fail("class-repertoire-catalog-bound");
                ids.AddRange(page.Items.Select(s => s.Id));
                if (offset + page.Items.Length >= page.Total) break;
            }
        }

        var scope = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
            track.OccurrenceId + ":ordinary-spellcasting", track.ClassId, track.OccurrenceId,
            tier, Text(casting, "ability")!, ids, methods);
        var evaluated = ids.Select(id => NativeSpellAccess.Evaluate(catalog, scope, id)).ToArray();
        if (evaluated.Any(result => result.Status == "unresolved"))
            return Fail("class-repertoire-reference-unresolved");
        var eligible = evaluated.Where(result => result.Status == "eligible").ToArray();
        var scoped = selections.Where(s => s.OccurrenceId == track.OccurrenceId).ToArray();
        var duplicates = scoped.GroupBy(s => s.SpellId, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var recorded = new List<NativeLearnedSpellChoiceResult>();
        var chosen = new List<NativeSpellAccessResult>();
        foreach (var selection in scoped)
        {
            var candidate = eligible.SingleOrDefault(e => e.SpellId == selection.SpellId);
            if (duplicates.Contains(selection.SpellId))
                recorded.Add(new(selection.SpellId, "unresolved", "duplicate-source-selection"));
            else if (candidate is null)
                recorded.Add(new(selection.SpellId, "ineligible", "outside-eligible-repertoire"));
            else if (knowledge == "full-list")
                recorded.Add(new(selection.SpellId, "redundant", "full-list-access"));
            else
            {
                recorded.Add(new(selection.SpellId, "eligible"));
                chosen.Add(candidate);
            }
        }
        bool overflow = knowledge == "known" &&
            (chosen.Count(s => s.Facts!.Level == 0) > cantrips ||
             chosen.Count(s => s.Facts!.Level > 0) > spells);
        if (overflow)
        {
            // Do not select an arbitrary subset from corrupted or over-limit
            // records. All learned entitlements stay unresolved until corrected.
            recorded = recorded.Select(s => s.Status == "eligible"
                ? s with { Status = "unresolved", Reason = "learned-selection-limit" } : s).ToList();
            chosen.Clear();
        }
        if (knowledge == "full-list") chosen.AddRange(eligible);
        return new(track.ClassId, track.OccurrenceId,
            recorded.Any(s => s.Status is "unresolved" or "ineligible") ? "partial" : "resolved",
            knowledge, tier, cantrips, spells, eligible, chosen.ToArray(), recorded.ToArray());
    }

    private static bool ReadMethods(JsonElement array, List<NativeCastingMethod> methods)
    {
        foreach (var method in array.EnumerateArray())
        {
            NativeCastingMethod? parsed = method.ValueKind == JsonValueKind.String
                ? method.GetString() switch
                {
                    "component" => NativeCastingMethod.Component,
                    "vocal" => NativeCastingMethod.Vocal,
                    "inscribed" => NativeCastingMethod.Inscribed,
                    "material" => NativeCastingMethod.Material,
                    "ritual" => NativeCastingMethod.Ritual,
                    _ => null
                } : null;
            if (parsed is null || methods.Contains(parsed.Value)) return false;
            methods.Add(parsed.Value);
        }
        return true;
    }

    private static string? Text(JsonElement d, string key) =>
        d.ValueKind == JsonValueKind.Object && d.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static int? Number(JsonElement d, string key) =>
        d.ValueKind == JsonValueKind.Object && d.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;
}
