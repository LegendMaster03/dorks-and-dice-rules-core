using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeSwarmFormation { Cohesive, Loose }

/// <summary>Optional DM choices over shared defaults, not a member authoring
/// requirement. An explicit custom encounter may instead call ProjectSwarm.</summary>
public sealed record NativeSwarmBuildOptions(NativeSwarmFormation Formation = NativeSwarmFormation.Cohesive,
    string? FootprintSizeId = null, string? MemberAttackId = null, int? MaximumHitPoints = null);

internal static class NativeSwarmGeneration
{
    private const string RuleId = "rule.swarm-generation-preview";
    private static readonly string[] Modes = ["walk", "fly", "swim", "climb", "burrow"];

    internal static NativeSwarmCombatantPreview Project(NativeCatalogSnapshot catalog, string groupId,
        NativeEffectiveCreatureProjection member, NativeSwarmBuildOptions options, int? currentHitPoints)
    {
        NativeSwarmCombatantPreview Fail(string reason) =>
            new("unresolved", groupId, member.DefinitionId, Reason: reason);

        if (member.Status != "partial" || member.SizeId is not { } memberSize ||
            member.Values.GetValueOrDefault("hit-points.maximum") is not { Status: "resolved", Value: int hp } ||
            hp < 1 || !Enum.IsDefined(options.Formation))
            return Fail("A resolved native member definition and a valid formation are required.");
        if (!catalog.TryGetById(RuleId, out var rule) || rule?.Category != "rule" ||
            !rule.Definition.TryGetProperty("previewDefaults", out var defaults) || defaults.ValueKind != JsonValueKind.Object ||
            !Read(defaults, "hitPointMultiplier", 2, 10, out int hpMultiplier) ||
            !Read(defaults, "fullStrengthDiceMultiplier", 2, 10, out int diceMultiplier) ||
            !Read(defaults, "bloodiedNumerator", 1, 99, out int numerator) ||
            !Read(defaults, "bloodiedDenominator", 2, 100, out int denominator) || numerator >= denominator)
            return Fail("Shared Swarm generation defaults are unavailable.");

        var candidates = member.NaturalAttackProfiles?.Where(a => options.MemberAttackId is null ||
            a.ProfileId == options.MemberAttackId).ToArray() ?? [];
        if (candidates.Length != 1 || candidates[0].DamageDice is not { Count: > 0 } damage ||
            !NativeContextualAttackProfiles.ValidDamageDice(damage))
            return Fail(candidates.Length > 1 ? "Select one native member attack for the group." :
                "A resolved native member attack with ordinary damage is required.");

        string? footprint = options.FootprintSizeId ?? NextWiderFootprint(memberSize);
        if (footprint is null)
            return Fail("Select a valid group footprint.");
        var speeds = Modes.Where(m => member.Values.GetValueOrDefault("movement." + m) is
            { Status: "resolved", Value: > 0 }).ToArray();
        if (speeds.Length == 0)
            return Fail("The member has no resolved positive movement mode to use for this formation.");

        long maximum = options.MaximumHitPoints ?? (long)hp * hpMultiplier;
        if (maximum is < 2 or > 1000000)
            return Fail("Group HP resulting from the selected options is outside the supported range.");
        int threshold = (int)Math.Clamp(maximum * numerator / denominator, 1L, maximum - 1);
        var full = new List<NativeContextualDamageDice>(damage.Count);
        foreach (var component in damage)
        {
            long count = (long)component.Count * diceMultiplier;
            long modifier = component.Count == 0 && component.StaticModifier > 0
                ? (long)component.StaticModifier * diceMultiplier : component.StaticModifier;
            if (count > 100000 || modifier > int.MaxValue)
                return Fail("Generated group damage exceeds the supported range.");
            full.Add(component with { Count = (int)count, StaticModifier = (int)modifier });
        }
        bool loose = options.Formation == NativeSwarmFormation.Loose;
        var definition = new NativeSwarmDefinition(footprint, loose, loose, speeds, (int)maximum, threshold,
            candidates[0].ProfileId, full, damage);
        return NativeSwarmCombatant.Project(groupId, member, definition, currentHitPoints ?? (int)maximum);
    }

    private static string? NextWiderFootprint(string memberSize)
    {
        if (NativeCombatSize.Index(memberSize) is not int index ||
            NativeSpatialResolution.Footprint(index) is not { } member)
            return null;
        // Adjacent categories can have the same footprint (Small and Medium).
        for (int steps = 1; steps <= 3 && (long)index + steps <= int.MaxValue; steps++)
        {
            int candidate = index + steps;
            if (NativeSpatialResolution.Footprint(candidate) is { WidthFeet: <= 1000000, LengthFeet: <= 1000000 } next &&
                next.WidthFeet > member.WidthFeet && next.LengthFeet > member.LengthFeet)
                return NativeCombatSize.Id(candidate);
        }
        return null;
    }

    private static bool Read(JsonElement element, string key, int minimum, int maximum, out int number)
    {
        number = 0;
        return element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt32(out number) && number >= minimum && number <= maximum;
    }
}
