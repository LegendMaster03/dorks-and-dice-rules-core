using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Read-only attack classification from the selected native spell
/// reference. An attack profile is not permission to cast or an effect plan.</summary>
public sealed record NativeOrdinarySpellAttackProfile(string Status, string? Delivery = null, string? Reason = null)
{
    internal static NativeOrdinarySpellAttackProfile Read(NativeCatalogSnapshot catalog, string spellId)
    {
        if (!catalog.TryGetById(spellId, out var spell) || spell?.Category != "spell")
            return new("unresolved", Reason: "Spell reference unavailable.");
        var definition = spell.Definition;
        if (!definition.TryGetProperty("spellAttack", out var attacks))
            return definition.TryGetProperty("savingThrow", out _)
                ? new("saving-throw") : new("no-attack-profile");
        // Do not infer a physical weapon replacement, mixed attack/save
        // procedure or ability override from text or spell name.
        if (attacks.ValueKind != JsonValueKind.Array || attacks.GetArrayLength() != 1 ||
            attacks[0].ValueKind != JsonValueKind.String || definition.TryGetProperty("savingThrow", out _))
            return new("unresolved", Reason: "Mixed or unsupported attack profile.");
        return attacks[0].GetString() switch
        {
            "M" => new("attack", "melee"),
            "R" => new("attack", "ranged"),
            _ => new("unresolved", Reason: "Unsupported spell attack classification.")
        };
    }
}
