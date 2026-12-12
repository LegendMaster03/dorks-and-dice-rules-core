using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Source-neutral matching of an already active canonical component against
// one verified roll. An activation owner supplies its bound target/source;
// this kernel does not verify possession, timing, payment or consume state.
internal enum NativeTraitRollWindow { Attack, AbilityCheck, SavingThrow }
internal enum NativeTraitRollRestriction { Any, Target, PhysicalAbility, SourceOccurrence }
internal sealed record NativeTraitRollComponent(NativeRollMode Mode,
    NativeTraitRollWindow Window, NativeTraitRollRestriction Restriction)
{
    internal bool Matches(NativeTraitRollWindow window, string? ability, string? target,
        string? sourceOccurrence, string? restrictedTarget, string? restrictedSource) =>
        Window == window && (Restriction switch
        {
            NativeTraitRollRestriction.Any => true,
            NativeTraitRollRestriction.Target => !string.IsNullOrWhiteSpace(restrictedTarget) &&
                target == restrictedTarget,
            NativeTraitRollRestriction.PhysicalAbility => ability is "strength" or "dexterity",
            NativeTraitRollRestriction.SourceOccurrence => !string.IsNullOrWhiteSpace(restrictedSource) &&
                sourceOccurrence == restrictedSource,
            _ => false
        });
}

internal static class NativeTraitRollMode
{
    internal static bool Supports(string id) => id is "trait.equipment.sap" or
        "trait.equipment.vex" or "trait.equipment.concussive-blow" or "trait.equipment.focused-strike";

    internal static bool TryRead(NativeCatalogSnapshot? catalog, string id,
        [NotNullWhen(true)] out NativeTraitRollComponent? component)
    {
        component = null;
        if (!Supports(id) || catalog is null || !catalog.TryGetById(id, out var trait) ||
            !NativeTraitDefinitionCatalog.IsTrait(trait) ||
            trait.Definition.EnumerateObject().Count(p => p.Name == "rollModeEffect") != 1 ||
            !trait.Definition.TryGetProperty("rollModeEffect", out var value) ||
            value.ValueKind != JsonValueKind.Object ||
            value.EnumerateObject().Count() != 4 ||
            value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != 4)
            return false;
        string? Read(string key) => value.TryGetProperty(key, out var field) &&
            field.ValueKind == JsonValueKind.String ? field.GetString() : null;
        if (Read("consumption") != "next-matching-roll") return false;
        var shape = (Read("mode"), Read("window"), Read("restriction"));
        component = id switch
        {
            "trait.equipment.sap" when shape == ("disadvantage", "attack", "any") =>
                new(NativeRollMode.Disadvantage, NativeTraitRollWindow.Attack, NativeTraitRollRestriction.Any),
            "trait.equipment.vex" when shape == ("advantage", "attack", "target") =>
                new(NativeRollMode.Advantage, NativeTraitRollWindow.Attack, NativeTraitRollRestriction.Target),
            "trait.equipment.concussive-blow" when shape == ("disadvantage", "ability-check", "physical-ability") =>
                new(NativeRollMode.Disadvantage, NativeTraitRollWindow.AbilityCheck, NativeTraitRollRestriction.PhysicalAbility),
            "trait.equipment.focused-strike" when shape == ("advantage", "attack", "source-occurrence") =>
                new(NativeRollMode.Advantage, NativeTraitRollWindow.Attack, NativeTraitRollRestriction.SourceOccurrence),
            _ => null
        };
        return component is not null;
    }
}
