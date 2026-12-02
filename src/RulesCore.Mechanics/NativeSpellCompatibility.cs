using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Intrinsic reference facts only. These do not establish a native casting
/// grant, material substitution, target validity, or executable spell effect.
/// </summary>
public sealed record NativeSpellFacts(string SpellId,
    [property: System.Text.Json.Serialization.JsonIgnore] string SourcePath, int Level,
    bool Verbal, bool Somatic, bool Material, bool Ritual,
    bool HasInscriptionCompatibleTime);

public sealed record NativeSpellFactResult(string Status, NativeSpellFacts? Facts,
    string? Reason = null);

public enum NativeCastingMethod { Component, Vocal, Inscribed, Material, Ritual }

public sealed record NativeCastingCompatibility(string Status, string? Reason = null);

public static class NativeSpellCompatibility
{
    public static NativeSpellFactResult Read(NativeCatalogSnapshot catalog, string spellId)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(spellId) || spellId.Length > 160 ||
            !catalog.TryGetById(spellId, out var spell) || spell is null ||
            spell.Category != "spell")
            return new("unresolved", null, "spell-reference-unavailable");
        var d = spell.Definition;
        if (d.ValueKind != JsonValueKind.Object ||
            !d.TryGetProperty("level", out var level) || level.ValueKind != JsonValueKind.Number ||
            !level.TryGetInt32(out var tier) || tier is < 0 or > 9 ||
            !d.TryGetProperty("components", out var components) ||
            components.ValueKind != JsonValueKind.Object ||
            !d.TryGetProperty("time", out var times) || times.ValueKind != JsonValueKind.Array ||
            times.GetArrayLength() is < 1 or > 16)
            return new("unresolved", null, "spell-facts-incomplete");

        // Reject unknown component vocabularies rather than silently omitting
        // requirements. Material identity/cost/substitution belongs to execution.
        bool v = false, s = false, m = false;
        var componentKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in components.EnumerateObject())
        {
            if (!componentKeys.Add(p.Name))
                return new("unresolved", null, "spell-components-invalid");
            switch (p.Name)
            {
                case "v" when p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                    v = p.Value.GetBoolean(); break;
                case "s" when p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                    s = p.Value.GetBoolean(); break;
                case "m" when p.Value.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(p.Value.GetString()):
                case "m" when p.Value.ValueKind == JsonValueKind.Object &&
                    p.Value.TryGetProperty("text", out var materialText) &&
                    materialText.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(materialText.GetString()):
                    m = true; break;
                default:
                    return new("unresolved", null, "spell-components-unsupported");
            }
        }
        bool inscriptionTime = false;
        foreach (var time in times.EnumerateArray())
        {
            if (time.ValueKind != JsonValueKind.Object ||
                !time.TryGetProperty("number", out var count) ||
                count.ValueKind != JsonValueKind.Number || !count.TryGetInt32(out var n) || n <= 0 ||
                !time.TryGetProperty("unit", out var unit) || unit.ValueKind != JsonValueKind.String)
                return new("unresolved", null, "spell-time-invalid");
            switch (unit.GetString())
            {
                case "action": case "minute": case "hour": case "day":
                    inscriptionTime = true; break;
                case "bonus": case "reaction":
                    break;
                default:
                    return new("unresolved", null, "spell-time-unsupported");
            }
        }
        bool ritual = false;
        if (d.TryGetProperty("meta", out var meta))
        {
            if (meta.ValueKind != JsonValueKind.Object)
                return new("unresolved", null, "spell-ritual-invalid");
            if (meta.TryGetProperty("ritual", out var flag))
            {
                if (flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return new("unresolved", null, "spell-ritual-invalid");
                ritual = flag.GetBoolean();
            }
        }
        if (d.TryGetProperty("ritual", out var directRitual))
        {
            if (directRitual.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                (meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty("ritual", out _) &&
                 directRitual.GetBoolean() != ritual))
                return new("unresolved", null, "spell-ritual-invalid");
            ritual = directRitual.GetBoolean();
        }
        return new("resolved", new(spell.Id, spell.SourcePath, tier, v, s, m, ritual, inscriptionTime));
    }

    /// <summary>Static predicate, never a grant or an executable casting decision.
    /// Ritual compatibility composes with a named compatible primary method.</summary>
    public static NativeCastingCompatibility Evaluate(NativeSpellFacts facts,
        NativeCastingMethod method, NativeCastingMethod? primary = null)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Level is < 0 or > 9 || !Enum.IsDefined(method))
            return new("unresolved", "spell-or-method-invalid");
        if (method == NativeCastingMethod.Ritual)
        {
            if (!facts.Ritual) return new("incompatible", "not-a-ritual-spell");
            if (primary is null || primary == NativeCastingMethod.Ritual)
                return new("unresolved", "ritual-primary-method-required");
            return Evaluate(facts, primary.Value);
        }
        if (primary is not null) return new("unresolved", "unexpected-primary-method");
        bool compatible = method switch
        {
            NativeCastingMethod.Component => true,
            NativeCastingMethod.Vocal => facts.Verbal && !facts.Material,
            NativeCastingMethod.Inscribed => facts.Somatic && facts.HasInscriptionCompatibleTime,
            NativeCastingMethod.Material => facts.Material,
            _ => false
        };
        return compatible ? new("compatible") : new("incompatible", "intrinsic-requirements");
    }
}
