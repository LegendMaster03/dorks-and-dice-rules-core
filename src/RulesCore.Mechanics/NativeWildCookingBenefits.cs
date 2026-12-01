using System.Globalization;
using RulesCore.Content;

namespace RulesCore.Mechanics;

// Selection comes from the independently trusted evidence adapter, not
// client-supplied effect values. The resolver obtains all numeric outcomes
// and source capabilities from the exact committed Harvesting receipt.
public sealed record NativeWildCookingBenefitChoices(IReadOnlyList<string> CreatureTypeIds,
    string DigestiveDamageType, NativeHarvestedCharacteristic? PrimeCharacteristic = null);
public sealed record NativeWildCookingBeastBenefit(int DiceCount, int DieSides, int ConstitutionModifier);
public sealed record NativeWildCookingTypeBenefit(NativeCraftingReference CreatureType,
    NativeWildCookingBeastBenefit? BeastTemporaryHitPoints = null);
public sealed record NativeWildCookingDigestiveDie(string DamageType, int Sides);
public sealed record NativeWildCookingPrimeBenefit(NativeHarvestedCharacteristic Characteristic,
    bool RequiresExistingMovementMode, bool RequiresHigherConsumerValue);
public sealed record NativeWildCookingMealBenefits(string SourceChallengeRating,
    IReadOnlyList<NativeWildCookingTypeBenefit> CreatureTypeBenefits,
    NativeWildCookingDigestiveDie DigestiveDie, NativeWildCookingPrimeBenefit? PrimeBenefit,
    decimal? EnhancedHealingHitPoints, bool EnhancedHealingApplicationRequiresResolution);

/// <summary>Production descriptors, not active effects. This resolver uses
/// the supported unambiguous reference bands and authored exact type
/// definitions. Missing source evidence, unsupported type effects, and
/// ambiguous die thresholds remain unresolved. No
/// automatic character modification or general digestion is introduced.</summary>
public static class NativeWildCookingBenefits
{
    public static decimal? ChallengeRating(string? text)
    {
        if (text is "1/8") return 0.125m;
        if (text is "1/4") return 0.25m;
        if (text is "1/2") return 0.5m;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value is >= 0 and <= 30 ? value : null;
    }

    // Do not choose a winner at the overlapping reference endpoints.
    // The ordinary fractional CRs below 1 fall within the lowest band.
    public static int? DigestiveDieSides(string? challengeRating) => ChallengeRating(challengeRating) switch
    {
        >= 0 and <= 4 => 4,
        >= 5 and <= 10 => 6,
        >= 12 and <= 16 => 8,
        >= 17 and <= 19 => 10,
        >= 21 and <= 24 => 12,
        >= 26 and <= 30 => 20,
        _ => null
    };

    public static NativeWildCookingMealBenefits? Resolve(NativeCatalogSnapshot catalog,
        NativeHarvestingCutReceipt receipt, NativeWildCookingOutcome outcome,
        NativeWildCookingBenefitChoices? choices)
    {
        if (!NativeHarvestingCuts.Valid(receipt) || receipt.Source.Facts is not { } facts ||
            ChallengeRating(facts.ChallengeRating) is not decimal cr ||
            DigestiveDieSides(facts.ChallengeRating) is not int sides ||
            outcome is null || outcome.Successes is < 2 or > 6 ||
            outcome.Quality != (outcome.Successes == 2 ? NativeWildCookingQuality.Standard : NativeWildCookingQuality.Enhanced) ||
            choices?.CreatureTypeIds is not { Count: >= 1 and <= 2 } ||
            facts.DamageTypes is null ||
            !facts.DamageTypes.Contains(choices.DigestiveDamageType, StringComparer.Ordinal))
            return null;
        var sourceTypes = receipt.Source.CreatureTypeIds.ToHashSet(StringComparer.Ordinal);
        var types = choices.CreatureTypeIds.ToHashSet(StringComparer.Ordinal);
        var expectedCount = receipt.Quality == NativeMonsterCutQuality.Prime ? sourceTypes.Count : 1;
        if (types.Count != choices.CreatureTypeIds.Count || types.Count != expectedCount || !types.IsSubsetOf(sourceTypes))
            return null;
        var definitions = new List<NativeWildCookingTypeBenefit>();
        foreach (var type in types.OrderBy(t => t, StringComparer.Ordinal))
        {
            var reference = NativeWildCookingCatalog.TypeBenefit(catalog, type);
            if (reference is null) return null;
            NativeWildCookingBeastBenefit? beast = null;
            if (!NativeWildCookingCatalog.TrySourceHitDieCount(catalog, reference, out var diceCount))
                return null;
            if (diceCount is int count)
            {
                if (facts.HitDieSides is not int die || facts.ConstitutionModifier is not int modifier)
                    return null;
                beast = new(count, die, modifier);
            }
            definitions.Add(new(reference, beast));
        }
        NativeWildCookingPrimeBenefit? prime = null;
        if (receipt.Quality == NativeMonsterCutQuality.Prime)
        {
            var chosen = choices.PrimeCharacteristic;
            if (!NativeHarvestingCutFacts.ValidCharacteristic(chosen) ||
                facts.Characteristics is null || !facts.Characteristics.Contains(chosen!))
                return null;
            prime = new(chosen!,
                chosen!.Kind == NativeHarvestedCharacteristicKind.Movement && chosen.Key != "walk",
                chosen.Kind == NativeHarvestedCharacteristicKind.Movement ||
                chosen.Kind == NativeHarvestedCharacteristicKind.Sense && chosen.Key == "passive-perception");
        }
        else if (choices.PrimeCharacteristic is not null) return null;

        // Keep exact source magnitude. Applying fractional healing to
        // integer HP needs a consumer-side policy; it is not a production
        // rounding rule and does not invalidate an otherwise eligible meal.
        decimal? healing = outcome.Quality == NativeWildCookingQuality.Enhanced ? cr : null;
        bool healingRequiresResolution = healing is decimal h && h != decimal.Truncate(h);
        return new(facts.ChallengeRating!, definitions.ToArray(),
            new(choices.DigestiveDamageType, sides), prime, healing, healingRequiresResolution);
    }
}
