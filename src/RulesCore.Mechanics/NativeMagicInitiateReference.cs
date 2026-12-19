using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeMagicInitiateSource(string SourceId, IReadOnlyList<string> CantripIds,
    IReadOnlyList<string> LevelOneSpellIds);

public sealed record NativeMagicInitiateSelection(string SourceId, string CastingAbility,
    string FirstCantripId, string SecondCantripId, string LevelOneSpellId);

public interface INativeMagicInitiateSelectionAuthority
{
    // Verify actual character ownership, current revision, and exact selection
    // source to be committed with the general feat opportunity by its owner.
    bool Authorizes(NativeRecipientFeatScope scope, NativeMagicInitiateSelection selection);
}

public sealed record NativeMagicInitiateSelectionResult(string Status,
    NativeRecipientFeatScope? Scope = null, NativeMagicInitiateSelection? Selection = null);

/// <summary>Read-only selection policy. No acquisition, caster class, grant, or casting payment.</summary>
public static class NativeMagicInitiateReference
{
    private static readonly string[] Sources = ["class.cleric", "class.druid", "class.wizard"];

    public static IReadOnlyList<NativeMagicInitiateSource> ListSources(NativeCatalogSnapshot catalog)
    {
        if (catalog.RulesetId != "first-party-001") return [];
        var candidates = new List<NativeMagicInitiateSource>();
        foreach (var id in Sources)
        {
            if (!catalog.TryGetById(id, out var record) || record?.Category != "class" ||
                record.Definition.TryGetProperty("selectable", out var selectable) && selectable.ValueKind == JsonValueKind.False ||
                !record.Definition.TryGetProperty("definition", out var definition) ||
                definition.ValueKind != JsonValueKind.Object ||
                !definition.TryGetProperty("magicInitiateEligible", out var optIn) ||
                optIn.ValueKind != JsonValueKind.True ||
                !definition.TryGetProperty("spellcasting", out var casting) ||
                casting.ValueKind != JsonValueKind.Object ||
                !casting.TryGetProperty("repertoire", out var repertoire) ||
                repertoire.ValueKind != JsonValueKind.String || repertoire.GetString() != "explicit" ||
                !casting.TryGetProperty("spellIds", out var ids) ||
                ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() is < 3 or > 4096)
                continue;
            var cantrips = new List<string>();
            var levelOne = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            bool valid = true;
            foreach (var slot in ids.EnumerateArray())
            {
                if (slot.ValueKind != JsonValueKind.String ||
                    slot.GetString() is not { Length: > 0 and <= 256 } spellId ||
                    !seen.Add(spellId) ||
                    NativeSpellCompatibility.Read(catalog, spellId).Facts is not { } spell)
                {
                    valid = false;
                    break;
                }
                if (spell.Level == 0) cantrips.Add(spellId);
                if (spell.Level == 1) levelOne.Add(spellId);
            }
            if (valid && cantrips.Count >= 2 && levelOne.Count >= 1)
                candidates.Add(new(id, cantrips.AsReadOnly(), levelOne.AsReadOnly()));
        }
        return candidates.AsReadOnly();
    }

    public static NativeMagicInitiateSelectionResult Validate(NativeCatalogSnapshot catalog,
        NativeRecipientFeatScope scope, NativeMagicInitiateSelection selection,
        INativeMagicInitiateSelectionAuthority authority)
    {
        if (scope is null || selection is null || authority is null ||
            scope.OwnerId == Guid.Empty || scope.CharacterId == Guid.Empty || scope.CharacterRevision < 0 ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint)
            return new("invalid-input");
        if (selection.CastingAbility is not ("intelligence" or "wisdom" or "charisma") ||
            selection.FirstCantripId == selection.SecondCantripId ||
            ListSources(catalog).SingleOrDefault(s => s.SourceId == selection.SourceId) is not { } source ||
            !source.CantripIds.Contains(selection.FirstCantripId, StringComparer.Ordinal) ||
            !source.CantripIds.Contains(selection.SecondCantripId, StringComparer.Ordinal) ||
            !source.LevelOneSpellIds.Contains(selection.LevelOneSpellId, StringComparer.Ordinal))
            return new("ineligible");
        return authority.Authorizes(scope, selection)
            ? new("eligible", scope, selection) : new("unauthorized");
    }
}
