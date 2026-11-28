using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Describes which primary numeric dependencies have no omitted Origin effect.
/// This is not a character projection, nor proof that a caller owns the Origin.
/// Only a freshly evaluated, authorized native profile may be inspected.
/// Unknown mechanics remain conservatively unresolved; a verified unrelated
/// characteristic does not invalidate otherwise independent primary numbers.
/// </summary>
public static class NativeOriginPrimaryProjectionCoverage
{
    public sealed record View(
        string Status, bool AbilityScores, bool SavingThrows, bool Initiative,
        bool MaximumHitPoints, bool TrainingTotals, bool Defenses,
        bool PreviewOnly = true);

    // These are reviewed mechanic shapes, not Species IDs or inferred
    // meanings of descriptive text. New fields must be reviewed before they
    // can establish the absence of an unconditional numeric contribution.
    private static readonly HashSet<string> IndependentFields = new(StringComparer.Ordinal)
    {
        "id", "name", "description", "reviewNotes",
        "activation", "temporaryHitPoints", "uses",
        "damageResistance", "originBindings",
        "spell", "level", "atWill", "freeUses", "recharge",
        "slotCasting", "freeCastSpellLevel", "spellcastingAbilityFrom",
        "fireSpellDamageReroll", "protectiveFlames",
        "skillCheckAdvantage", "onWeaponHit", "afterTraitUse",
        "advantageOnAbilityChecksToEndCondition",
        "effectiveSizeCategoriesHigherForCarryingCapacity",
        "effectiveSizeCategoriesHigherForPushingDraggingLifting",
        "doesNotChange", "trigger", "hitPointsInstead",
        "bonusDamageDice", "requiresCriticalHit", "savingThrows"
    };

    public static View Project(NativeCatalogSnapshot catalog, NativeOriginConstructionResult origin)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(origin);
        static View Unresolved() => new("unresolved", false, false, false, false, false, false);

        // Reuse the existing source-occurrence and selected-grant verifier,
        // including its opaque-trait verification. No parsing of descriptions.
        var passives = NativeOriginPassiveEntitlementProjector.Project(catalog, origin);
        if (passives.Status is not ("none" or "resolved") || origin.Profile is not { } profile)
            return Unresolved();

        var hp = true;
        var training = true;
        foreach (var grant in profile.Underlying.InherentGrants)
        {
            if (grant.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic)
            {
                if (grant.Identity.IntrinsicSlotId is not
                    ("creatureType" or "size" or "walkingSpeedFeet" or "darkvisionFeet" or "spellcastingAbility"))
                    return Unresolved();
                continue;
            }
            if (grant.Identity.Kind != NativeOriginCharacteristicKind.Trait ||
                grant.EffectiveValue is not { } effect ||
                !NativeOriginBiologicalTraitShape.IsRecognized(effect))
                return Unresolved();

            foreach (var property in effect.EnumerateObject())
            {
                if (IndependentFields.Contains(property.Name)) continue;
                switch (property.Name)
                {
                    case "rule" when property.Value.ValueKind == System.Text.Json.JsonValueKind.String &&
                        property.Value.GetString() == "rule.low-light-vision":
                        break;
                    case "hitPointsPerCharacterLevel":
                    case "hitPointMaximumBonus":
                        // The separate native progression projector can compute
                        // this contribution; an ordinary class-only HP sum cannot.
                        hp = false;
                        break;
                    case "skillBonuses":
                    case "additionalRanksAtCharacterLevel1":
                    case "additionalRanksPerSubsequentCharacterLevel":
                    case "obeysNormalSkillRankLimits":
                        training = false;
                        break;
                    case "grantsSkillProficiency":
                        if (property.Value.ValueKind != System.Text.Json.JsonValueKind.False)
                            training = false;
                        break;
                    default:
                        return Unresolved();
                }
            }
        }

        // Size, equipment, class effects, conditions and form applicability are
        // separate dependencies. These flags cover the Origin trait layer ONLY.
        return new("resolved", true, true, true, hp, training, true);
    }
}
