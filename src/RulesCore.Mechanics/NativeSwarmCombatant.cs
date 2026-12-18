using System.Collections.Frozen;

namespace RulesCore.Mechanics;

/// <summary>DM-authored encounter procedure, not a flag on a member species.
/// HP and group damage are explicit encounter inputs, not a headcount formula.</summary>
public sealed record NativeSwarmDefinition(string FootprintSizeId, bool FlowThroughMemberClearance,
    bool ShareOccupiedSpace, IReadOnlyList<string> MovementModes, int MaximumHitPoints, int BloodiedAtHitPoints,
    string MemberAttackId, IReadOnlyList<NativeContextualDamageDice> FullStrengthDamage,
    IReadOnlyList<NativeContextualDamageDice> BloodiedDamage, decimal? GroupReachFeet = null);

public sealed record NativeSwarmGroupAttack(string ProfileId, string Delivery, int AttackBonus,
    IReadOnlyList<NativeContextualDamageDice> DamageDice, decimal? ReachFeet, decimal? NormalRangeFeet,
    decimal? MaximumRangeFeet);

public sealed record NativeSwarmCombatantPreview(string Status, string GroupId, string MemberDefinitionId,
    string? MemberSizeId = null, string? FootprintSizeId = null, int MaximumHitPoints = 0, int CurrentHitPoints = 0,
    string? Strength = null, int? InitiativeModifier = null, IReadOnlyDictionary<string, int>? MovementSpeeds = null,
    bool FlowThroughMemberClearance = false, bool ShareOccupiedSpace = false, NativeSwarmGroupAttack? Attack = null,
    string? Reason = null)
{
    public string CombatantType => "swarm";
}

public sealed record NativeSwarmPlacementQuery(string MovementMode, NativeSpatialFootprint OpeningClearance,
    NativeSpatialFootprint DestinationClearance, bool DestinationSharesOccupiedSpace);
public sealed record NativeSwarmAreaPreview(string Status, string? TargetGroupId = null, string? Reason = null);

/// <summary>Read-only combatant preview and deterministic procedure checks.
/// Does not commit movement, damage, state, initiative or an attack receipt.</summary>
public static class NativeSwarmCombatant
{
    private static bool Id(string? value) =>
        value is { Length: > 0 and <= 160 } && value == value.Trim() && !value.Any(char.IsControl);
    private static bool FootprintValid(NativeSpatialFootprint? footprint) =>
        footprint is { WidthFeet: > 0 and <= 1000000, LengthFeet: > 0 and <= 1000000 };

    internal sealed record MemberDamage(string Id, string Delivery, int Accuracy,
        IReadOnlyList<NativeContextualDamageDice> Dice, decimal? Reach, decimal? Near, decimal? Far);

    // Authored native attacks and exact simple static attacks share presentation,
    // not acquisition or action authority. A static result never gets a level,
    // invented ability modifier, inferred attack bonus, or unparsed rider.
    internal static IReadOnlyList<MemberDamage> MemberDamageProfiles(NativeEffectiveCreatureProjection member)
    {
        if (member.CreatureLevel is null && member.SourceCombat is { AttackCoverageComplete: true } source)
            return source.Attacks.Where(a => !a.HasUnconvertedConsequences)
                .Select(a => new MemberDamage(a.Name, a.Delivery, a.Accuracy, [a.Damage],
                    a.ReachFeet, a.NormalRangeFeet, a.MaximumRangeFeet)).ToArray();
        return (member.NaturalAttackProfiles ?? []).Select(a => (Attack: a, Accuracy:
            member.NaturalAttackAccuracy.FirstOrDefault(b => b.ProfileId == a.ProfileId)))
            .Where(a => a.Accuracy is not null).Select(a => new MemberDamage(a.Attack.ProfileId,
                a.Attack.Delivery, a.Accuracy!.Modifier, a.Attack.DamageDice, a.Attack.ReachFeet,
                a.Attack.NormalRangeFeet, a.Attack.MaximumRangeFeet)).ToArray();
    }

    internal static NativeSwarmCombatantPreview Project(string groupId, NativeEffectiveCreatureProjection member,
        NativeSwarmDefinition definition, int currentHitPoints)
    {
        NativeSwarmCombatantPreview Fail(string reason) =>
            new("unresolved", groupId, member.DefinitionId, Reason: reason);
        if (!Id(groupId) || groupId == member.OccurrenceId || member.Status != "partial" ||
            member.SizeId is not { } memberSize || definition is null ||
            NativeCombatSize.Difference(definition.FootprintSizeId, memberSize) is not >= 0 ||
            definition.MaximumHitPoints is < 2 or > 1000000 ||
            definition.BloodiedAtHitPoints < 1 || definition.BloodiedAtHitPoints >= definition.MaximumHitPoints ||
            currentHitPoints < 0 || currentHitPoints > definition.MaximumHitPoints ||
            !Id(definition.MemberAttackId) ||
            definition.MovementModes is not { Count: > 0 and <= 5 } ||
            definition.MovementModes.Distinct(StringComparer.Ordinal).Count() != definition.MovementModes.Count)
            return Fail("Invalid member, formation, group identity or shared health.");

        var speeds = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var mode in definition.MovementModes)
        {
            if (mode is not ("walk" or "fly" or "swim" or "climb" or "burrow") ||
                member.Values.GetValueOrDefault("movement." + mode) is not { Status: "resolved", Value: int speed } ||
                speed <= 0)
                return Fail("The selected member does not have that movement mode.");
            speeds.Add(mode, speed);
        }
        var matching = MemberDamageProfiles(member).Where(a => a.Id == definition.MemberAttackId).ToArray();
        var memberAttack = matching.Length == 1 ? matching[0] : null;
        var full = definition.FullStrengthDamage;
        var bloodied = definition.BloodiedDamage;
        if (memberAttack is null ||
            full is not { Count: > 0 } || bloodied is not { Count: > 0 } ||
            !NativeContextualAttackProfiles.ValidDamageDice(full) ||
            !NativeContextualAttackProfiles.ValidDamageDice(bloodied) ||
            !Weakens(full, bloodied))
            return Fail("A native member attack and an authored weaker Bloodied damage profile are required.");

        var reach = definition.GroupReachFeet ?? memberAttack.Reach;
        if (reach > 1000 || !NativeContextualAttackProfiles.ValidDeliveryRanges(memberAttack.Delivery, reach,
                memberAttack.Near, memberAttack.Far))
            return Fail("The group's authored reach is incompatible with the attack.");
        string strength = currentHitPoints == 0 ? "defeated" :
            currentHitPoints <= definition.BloodiedAtHitPoints ? "bloodied" : "full";
        var attack = currentHitPoints == 0 ? null : new NativeSwarmGroupAttack(memberAttack.Id,
            memberAttack.Delivery, memberAttack.Accuracy, Array.AsReadOnly(
                (strength == "bloodied" ? bloodied : full).ToArray()),
            reach, memberAttack.Near, memberAttack.Far);
        return new("preview", groupId, member.DefinitionId, memberSize, definition.FootprintSizeId,
            definition.MaximumHitPoints, currentHitPoints, strength, member.Values.GetValueOrDefault("initiative")?.Value,
            speeds.ToFrozenDictionary(StringComparer.Ordinal), definition.FlowThroughMemberClearance,
            definition.ShareOccupiedSpace, attack);

        static bool Weakens(IReadOnlyList<NativeContextualDamageDice> f, IReadOnlyList<NativeContextualDamageDice> b)
        {
            // The source raven and snake swarms change die faces when
            // Bloodied. Require an unchanged damage type, no higher floor
            // or ceiling, and strictly lower expected damage overall.
            if (f.Count != b.Count) return false;
            bool lower = false;
            for (int i = 0; i < f.Count; i++)
            {
                var high = f[i];
                var low = b[i];
                if (high.DamageTypeId != low.DamageTypeId || Minimum(low) > Minimum(high) ||
                    Maximum(low) > Maximum(high) || TwiceMean(low) > TwiceMean(high))
                    return false;
                lower |= TwiceMean(low) < TwiceMean(high);
            }
            return lower;

            static long Minimum(NativeContextualDamageDice d) => (long)d.Count + d.StaticModifier;
            static long Maximum(NativeContextualDamageDice d) => (long)d.Count * d.Faces + d.StaticModifier;
            static long TwiceMean(NativeContextualDamageDice d) => (long)d.Count * (d.Faces + 1) + 2L * d.StaticModifier;
        }
    }

    /// <summary>Test measured clearances, not path legality or movement cost.
    /// A member-sized opening never permits ending in a member-sized space.</summary>
    public static NativeSpatialEligibility PreviewPlacement(NativeSwarmCombatantPreview swarm, NativeSwarmPlacementQuery query)
    {
        if (swarm is not { Status: "preview", MemberSizeId: { } member, FootprintSizeId: { } group,
                MovementSpeeds: { } speeds } || query is null || !Id(query.MovementMode) ||
            !FootprintValid(query.OpeningClearance) || !FootprintValid(query.DestinationClearance) ||
            NativeSpatialResolution.Footprint(member) is not { } memberFootprint ||
            NativeSpatialResolution.Footprint(group) is not { } groupFootprint)
            return new("invalid-input", Reason: "Exact movement mode, opening and destination clearances are required.");
        if (swarm.CurrentHitPoints == 0 || !speeds.ContainsKey(query.MovementMode))
            return new("resolved", false, "No available movement for that formation or mode.");
        if (!Fits(swarm.FlowThroughMemberClearance ? memberFootprint : groupFootprint, query.OpeningClearance) ||
            !Fits(groupFootprint, query.DestinationClearance))
            return new("resolved", false, "The group cannot pass or reform in the available space.");
        return new("resolved", !query.DestinationSharesOccupiedSpace || swarm.ShareOccupiedSpace);

        static bool Fits(NativeSpatialFootprint needed, NativeSpatialFootprint clearance) =>
            needed.WidthFeet <= clearance.WidthFeet && needed.LengthFeet <= clearance.LengthFeet;
    }

    /// <summary>One candidate health owner if the area overlaps any occupied
    /// cell. Cell mapping and deduplicated effect settlement belong to the host.</summary>
    public static NativeSwarmAreaPreview PreviewAreaTarget(NativeSwarmCombatantPreview swarm,
        IReadOnlyList<string> occupiedSpaceIds, IReadOnlyList<string> areaSpaceIds)
    {
        if (swarm is not { Status: "preview" } || !Id(swarm.GroupId) ||
            occupiedSpaceIds is not { Count: > 0 and <= 4096 } ||
            areaSpaceIds is not { Count: <= 4096 } ||
            occupiedSpaceIds.Any(id => !Id(id)) || areaSpaceIds.Any(id => !Id(id)))
            return new("invalid-input", Reason: "Exact swarm footprint and area spaces are required.");
        return new("resolved", swarm.CurrentHitPoints > 0 &&
            occupiedSpaceIds.Intersect(areaSpaceIds, StringComparer.Ordinal).Any() ? swarm.GroupId : null);
    }
}
