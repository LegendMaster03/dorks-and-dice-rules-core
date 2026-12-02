using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeCharacterOrdinaryCastingPreview(
    string Status, int? EffectiveLevel, NativeOrdinaryCastingResources? Ordinary,
    string? Reason = null, bool PreviewOnly = true);

/// <summary>Resolve standard progression from explicit canonical class data,
/// not from caller-provided contributions or character level. No active ordinary
/// casting class is implied by the availability of this evaluator.</summary>
public static class NativeCharacterOrdinaryCasting
{
    public static NativeCharacterOrdinaryCastingPreview Project(NativeCatalogSnapshot catalog,
        NativeCharacterRequest request, NativeOrdinaryCastingProfile? profile,
        int? highTierMask = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(request);
        return FromProjection(catalog, request,
            new NativeCharacterProjector(catalog).Project(request), profile, highTierMask);
    }

    // The caller must use the same evaluated advancement context. This is
    // deliberately not a public host API accepting arbitrary projections.
    internal static NativeCharacterOrdinaryCastingPreview FromProjection(
        NativeCatalogSnapshot catalog, NativeCharacterRequest request,
        NativeCharacterProjection character, NativeOrdinaryCastingProfile? profile,
        int? highTierMask)
    {
        NativeCharacterOrdinaryCastingPreview Fail(string reason, int? level = null) =>
            new("unresolved", level, null, reason);
        if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
            character.Status == "invalid" ||
            character.RulesetId != catalog.RulesetId || character.Fingerprint != catalog.Fingerprint ||
            !character.Values.TryGetValue("advancement.total-level", out var total) ||
            total.Status != "resolved" || total.Value is not >= 0)
            return Fail("character-advancement-unresolved");

        var tracks = new List<NativeStandardSpellResources.Track>();
        var ordinaryRows = new List<JsonElement>();
        foreach (var track in request.Advancements)
        {
            if (!catalog.TryGetById(track.ClassId, out var entity) || entity is null ||
                entity.Category != "class" ||
                !entity.Definition.TryGetProperty("definition", out var d) ||
                d.ValueKind != JsonValueKind.Object)
                return Fail("casting-class-unavailable:" + track.ClassId);
            if (d.TryGetProperty("rulesStatus", out var rulesStatus) &&
                rulesStatus.ValueKind == JsonValueKind.String &&
                rulesStatus.GetString() is { } status &&
                (status.Contains("gated", StringComparison.OrdinalIgnoreCase) ||
                 status.Contains("legacy", StringComparison.OrdinalIgnoreCase)))
                return Fail("casting-class-not-active:" + track.ClassId);
            if (!d.TryGetProperty("standardCastingContribution", out var contribution))
            {
                // The selected Warlock explicitly has Pact Magic rather than
                // a standard pool. Other sources require a canonical policy.
                if (track.ClassId == "class.warlock" &&
                    character.FeatureIds.Contains("class-feature.warlock.pact-magic", StringComparer.Ordinal) &&
                    character.Resources.Any(r => r.Id == "resource.pact-magic"))
                {
                    tracks.Add(new(track.OccurrenceId, track.Level,
                        NativeStandardSpellResources.Contribution.None));
                    continue;
                }
                return Fail("standard-casting-contribution-unresolved:" + track.ClassId);
            }
            var policy = contribution.ValueKind == JsonValueKind.String
                ? contribution.GetString() switch
                {
                    "full" => NativeStandardSpellResources.Contribution.Full,
                    "half-up" => NativeStandardSpellResources.Contribution.HalfUp,
                    "half-down" => NativeStandardSpellResources.Contribution.HalfDown,
                    "third-down" => NativeStandardSpellResources.Contribution.ThirdDown,
                    "none" => NativeStandardSpellResources.Contribution.None,
                    _ => (NativeStandardSpellResources.Contribution?)null
                } : null;
            if (policy is null)
                return Fail("standard-casting-contribution-unsupported:" + track.ClassId);
            tracks.Add(new(track.OccurrenceId, track.Level, policy.Value));
            if (policy == NativeStandardSpellResources.Contribution.None) continue;
            if (!d.TryGetProperty("progression", out var progression) ||
                progression.ValueKind != JsonValueKind.Array)
                return Fail("casting-progression-unavailable:" + track.ClassId);
            var rows = progression.EnumerateArray().Where(row =>
                Number(row, "level") == track.Level).Take(2).ToArray();
            if (rows.Length != 1)
                return Fail("casting-progression-unresolved:" + track.ClassId);
            ordinaryRows.Add(rows[0]);
        }

        var effective = tracks.Count == 0
            ? NativeStandardSpellResources.Progression(0)
            : NativeStandardSpellResources.Combine(tracks);
        if (effective is null) return Fail("standard-casting-progression-unresolved");

        // A single contributing track follows its own authored single-class
        // schedule, even when the character has noncontributing class levels.
        // Require an explicit mapping for schedules different from the
        // combined contribution. Never reinterpret irregular pools.
        if (ordinaryRows.Count == 1)
        {
            var row = ordinaryRows[0];
            if (row.TryGetProperty("standardCastingEffectiveLevel", out _))
            {
                if (Number(row, "standardCastingEffectiveLevel") is not int single ||
                    NativeStandardSpellResources.Progression(single) is not { } mapped)
                    return Fail("single-class-casting-schedule-unresolved");
                effective = mapped;
            }
            if (!row.TryGetProperty("spellSlotsBySpellLevel", out var slots) ||
                slots.ValueKind != JsonValueKind.Array || slots.GetArrayLength() > 9)
                return Fail("single-class-casting-schedule-unresolved");
            var counts = new List<int>();
            foreach (var entry in slots.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Number ||
                    !entry.TryGetInt32(out int count) || count < 0)
                    return Fail("single-class-casting-schedule-invalid");
                counts.Add(count);
            }
            while (counts.Count > 0 && counts[^1] == 0) counts.RemoveAt(counts.Count - 1);
            if (!counts.SequenceEqual(effective.SlotsByTier))
                return Fail("irregular-casting-schedule-unresolved");
        }
        if (profile is null)
        {
            // No standard resource entitlement requires no selection. Do not
            // treat a missing saved profile as consent to switch a real pool.
            if (effective.EffectiveLevel != 0)
                return Fail("ordinary-casting-profile-unselected", effective.EffectiveLevel);
            profile = NativeOrdinaryCastingResourceProjection.DefaultForNewProfile;
        }
        var projected = NativeOrdinaryCastingResourceProjection.Project(
            effective.EffectiveLevel, profile.Value, request.CurrentResources, highTierMask);
        return new(projected.Status, effective.EffectiveLevel, projected, projected.Reason);
    }

    private static int? Number(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
        field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out var n) ? n : null;
}
