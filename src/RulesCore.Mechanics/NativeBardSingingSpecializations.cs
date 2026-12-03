namespace RulesCore.Mechanics;

/// <summary>Verified cone membership and Fortitude resolution are owned by the
/// ordinary targeting and defense systems. No independent spell DC is derived.</summary>
public sealed record NativeResonanceTarget(string TargetId, string SaveEventId, bool InCone, bool FortitudeSucceeded);
public sealed record NativeResonancePulse(IReadOnlyList<int> DamageRolls, IReadOnlyList<NativeResonanceTarget> Targets);
public sealed record NativeResonanceDamage(string TargetId, string SaveEventId, string DamageType, int Amount);
public static class NativeBardSingingSpecializations
{
    public const string ChantingId = "artistic-specialization.bard.chanting";
    public const string ThroatSingingId = "artistic-specialization.bard.throat-singing";
    public const string ACappellaId = "artistic-specialization.bard.a-cappella";
    public const string ChantingImprovementId = "artistic-specialization-feature.bard.chanting-level-6";
    public const string ResonanceImprovementId = "artistic-specialization-feature.bard.throat-singing-level-6";
    public const string LayerImprovementId = "artistic-specialization-feature.bard.a-cappella-level-6";
    public static int WaiverLimit(NativeBardSingingSource source) =>
        !NativeBardSinging.Specialization(source, ChantingId) ? 0 :
        NativeBardSinging.Improved(source, ChantingId, ChantingImprovementId) ? 2 : 1;
    public static int LayerRecipientLimit(NativeBardSingingSource source) =>
        !NativeBardSinging.Specialization(source, ACappellaId) ? 0 :
        NativeBardSinging.Improved(source, ACappellaId, LayerImprovementId) ? 2 : 1;
    public static int ResonanceDice(NativeBardSingingSource source) =>
        !NativeBardSinging.Specialization(source, ThroatSingingId) ? 0 :
        NativeBardSinging.Improved(source, ThroatSingingId, ResonanceImprovementId) ? 2 : 1;
    public const int ResonanceConeFeet = 15;
    public const int ResonanceMaximumRounds = 3;
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;
    internal static IReadOnlyList<NativeResonanceDamage>? ResolvePulse(NativeBardSingingSource source,
        NativeBardSong song, NativeResonancePulse? pulse)
    {
        if (song != NativeBardSong.Resonance) return pulse is null ? [] : null;
        var dice = ResonanceDice(source);
        if (dice == 0 || pulse?.DamageRolls is not { } rolls || rolls.Count != dice ||
            rolls.Any(r => r is < 1 or > 6) || pulse.Targets is not { Count: <= 200 } targets ||
            targets.Any(t => t is null || !Id(t.TargetId) || !Id(t.SaveEventId) || !t.InCone || t.TargetId == source.BardId) ||
            targets.Select(t => t.TargetId).Distinct(StringComparer.Ordinal).Count() != targets.Count ||
            targets.Select(t => t.SaveEventId).Distinct(StringComparer.Ordinal).Count() != targets.Count) return null;
        var total = rolls.Sum();
        // The authority verifies the complete 15-foot cone (including allies),
        // the actual dice and saves. The damage owner applies mitigation.
        return Array.AsReadOnly(targets.Select(t => new NativeResonanceDamage(t.TargetId, t.SaveEventId,
            "sonic", t.FortitudeSucceeded ? total / 2 : total)).ToArray());
    }
}
