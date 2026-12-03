namespace RulesCore.Mechanics;

public sealed record NativeSlowCookingTurn(string EventId, long ExpectedHealthRevision, string EncounterTurnId,
    bool GenuineStartOfTurn, NativeTemporaryHitPointChoice? Choice = null);
public sealed record NativePatisserieRecoveryCommand(string EventId, string CompletedShortRestId, string LongRestGenerationId,
    long ExpectedRevision, int InspirationRoll, IReadOnlyList<int> SlotTiers);
public sealed record NativePatisserieRecoveryResult(string Status, int? InspirationCurrent = null,
    IReadOnlyList<NativeCastingResourceMutation>? OrdinaryMutations = null, string? LongRestGenerationId = null);
public interface INativeCookingSpecializationAuthority
{
    bool AuthorizesTurn(NativeBardCulinarySource source, NativeSlowCookingTurn command);
    // Verify actual complete rest, already-recovered Inspiration, ordinary resource snapshot,
    // root revision, unique event and unused long-rest generation.
    bool AuthorizesRecovery(NativeBardCulinarySource source, NativeOrdinaryCastingResources ordinary, NativePatisserieRecoveryCommand command);
}

public static class NativeBardCookingSpecializations
{
    public const string SlowCookingId = "artistic-specialization.bard.slow-cooking";
    public const string FastFoodId = "artistic-specialization.bard.fast-food";
    public const string PatisserieId = "artistic-specialization.bard.patisserie";
    public const string SlowImprovement = "artistic-specialization-feature.bard.slow-cooking-level-6";
    public const string FastImprovement = "artistic-specialization-feature.bard.fast-food-level-6";
    public const string PatisserieImprovement = "artistic-specialization-feature.bard.patisserie-level-6";
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    private static bool Earned(NativeBardCulinarySource source, string specialization, string feature) =>
        NativeBardCulinary.Source(source) && source.BardLevel >= 6 && source.Binding.SpecializationId == specialization &&
        source.Binding.Character!.FeatureIds.Contains(feature, StringComparer.Ordinal);

    public static NativeHealthCommand? Endurance(NativeBardCulinarySource source, NativeSlowCookingTurn command,
        INativeCookingSpecializationAuthority authority) =>
        Earned(source, SlowCookingId, SlowImprovement) && command is not null &&
        command.ExpectedHealthRevision >= 0 && Id(command.EventId) && Id(command.EncounterTurnId) &&
        command.GenuineStartOfTurn &&
        source.Binding.Character!.Values.GetValueOrDefault("proficiency.bonus") is { Status: "resolved", Value: >= 2 and <= 6 } bonus &&
        authority.AuthorizesTurn(source, command)
        ? new(command.EventId, command.ExpectedHealthRevision, NativeHealthOperation.GrantTemporaryHitPoints,
            bonus.Value!.Value, TemporaryGrantId: command.EventId, TemporaryChoice: command.Choice) : null;

    // Apply only to an independently verified eligible Attack action. A minimum,
    // not an extra additive attack, so iterative attacks and other features do not stack.
    public static int? WeaponAttackCount(NativeBardCulinarySource source, int ordinaryCount, bool eligibleAttackAction) =>
        ordinaryCount is < 1 or > 20 ? null : eligibleAttackAction && Earned(source, FastFoodId, FastImprovement)
            ? Math.Max(2, ordinaryCount) : ordinaryCount;

    // Only verified acquired specialization occurrences may expand the finite
    // repertoire. The shared acquisition resolver still validates the actual
    // source definition, opportunity, method and acquisition-time tier.
    internal static int BonusSpellCapacity(NativeAdvancement track, IReadOnlyList<NativeSpellAcquisitionGrantOccurrence> grants)
    {
        var found = grants.Where(g => g.SourceId == PatisserieId && g.TargetOccurrenceId == track.OccurrenceId).ToArray();
        if (found.Length == 0) return 0;
        return found.Length == 1 && track.ClassId == "class.bard" && track.Level >= 3 &&
            found[0].TargetClassId == track.ClassId && found[0].GrantedAtClassLevel == 3 &&
            found[0].GrantOccurrenceId == track.OccurrenceId + ":artistic-specialization:3" ? 2 : -1;
    }

    public static NativePatisserieRecoveryResult Recover(NativeBardCulinarySource source, NativeOrdinaryCastingResources ordinary,
        NativePatisserieRecoveryCommand command, INativeCookingSpecializationAuthority authority)
    {
        if (!Earned(source, PatisserieId, PatisserieImprovement)) return new("specialization-unavailable");
        if (command is null || command.ExpectedRevision < 0 || !Id(command.EventId) || !Id(command.CompletedShortRestId) ||
            !Id(command.LongRestGenerationId) || command.InspirationRoll < 1 ||
            command.InspirationRoll > NativeBardIndependentMechanics.InspirationDieFaces(source.BardLevel) ||
            command.SlotTiers is not { Count: >= 1 and <= 12 }) return new("recovery-ineligible");
        var personal = NativeStandardSpellResources.Progression((source.BardLevel + 1) / 2)!;
        if (command.SlotTiers.Any(t => t < 1 || t > Math.Min(5, personal.MaximumTier)) ||
            command.SlotTiers.Sum() > command.InspirationRoll ||
            command.SlotTiers.GroupBy(t => t).Any(g => g.Count() > personal.SlotsByTier[g.Key - 1]))
            return new("recovery-budget-exceeded");
        if (ordinary is not { Status: "resolved" } || ordinary.EffectiveLevel < personal.EffectiveLevel ||
            ordinary.Resources is null || ordinary.Resources.Any(r => r.Current is null))
            return new("ordinary-resource-unresolved");
        var balances = ordinary.Resources.ToDictionary(r => r.Id, r => r.Current!.Value);
        var verified = NativeOrdinaryCastingResourceProjection.Project(ordinary.EffectiveLevel, ordinary.Profile, balances, ordinary.HighTierMask);
        if (verified.Status != "resolved" || !verified.Resources.SequenceEqual(ordinary.Resources))
            return new("ordinary-resource-unresolved");
        var pool = source.Binding.Character!.Resources.SingleOrDefault(r => r.Id == NativeBardInspiration.ResourceId);
        if (pool?.Current is not int current || pool.Recovery != "short-or-long-rest" || current < 1)
            return new("inspiration-unavailable");
        var spend = NativeResourceResolution.Spend(pool, current, 1);
        if (spend.Status != "resolved") return new("inspiration-unavailable");
        var changes = new List<NativeCastingResourceMutation>();
        if (ordinary.Profile == NativeOrdinaryCastingProfile.SpellPoints)
        {
            var r = ordinary.Resources.Single();
            var cost = command.SlotTiers.Sum(t => NativeStandardSpellResources.Cost(t)!.Value);
            var next = Math.Min(r.Maximum, r.Current!.Value + cost);
            if (next > r.Current.Value) changes.Add(new(r.Id, r.Current.Value, next));
        }
        else
        {
            foreach (var g in command.SlotTiers.GroupBy(t => t))
            {
                var r = ordinary.Resources.SingleOrDefault(r => r.SpellLevel == g.Key);
                if (r is null || r.Current!.Value + g.Count() > r.Maximum) return new("recovery-budget-exceeded");
                changes.Add(new(r.Id, r.Current.Value, r.Current.Value + g.Count()));
            }
        }
        if (changes.Count == 0) return new("nothing-to-recover");
        if (!authority.AuthorizesRecovery(source, ordinary, command)) return new("unauthorized");
        return new("resolved", spend.Current, changes.AsReadOnly(), command.LongRestGenerationId);
    }
}
