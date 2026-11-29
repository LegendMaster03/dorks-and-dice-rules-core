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
        "bonusDamageDice", "requiresCriticalHit", "savingThrows",
        // Attack-specific effects do not modify the ordinary primary numbers.
        "savingThrow", "damage", "area", "areaFrom"
    };

    public static View Project(NativeCatalogSnapshot catalog, NativeOriginConstructionResult origin)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(origin);
        // Reuse the existing source-occurrence and selected-grant verifier,
        // including its opaque-trait verification. No parsing of descriptions.
        var passives = NativeOriginPassiveEntitlementProjector.Project(catalog, origin);
        if (passives.Status is not ("none" or "resolved") || origin.Profile is not { } profile)
            return Unresolved();

        return ProjectProfile(profile, NativeOriginSkillProficiencyProjector.Project(catalog, origin));
    }

    /// <summary>
    /// Consume a freshly evaluated native-only mixed construction, after the
    /// constructor has validated its selected and recombined grants. Do not
    /// reapply the direct canonical-trait identity predicate to a configured
    /// mixed grant. Never call this with a client-supplied persisted profile.
    /// </summary>
    public static View ProjectFreshMixed(NativeCatalogSnapshot catalog, NativeOriginConstructionResult origin)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(origin);
        if (origin.Profile is not { } profile || !origin.IsMechanicallyAuthorized ||
            profile.Adjudication.Adjudication != NativeOriginAdjudication.Supported ||
            origin.EvaluatedProposal.Contributors.Any(contributor =>
                contributor.Source.Kind != NativeOriginSourceKind.Native) ||
            NativeOriginApprovedMixedIntrinsicProjector.Project(origin).Status != "resolved")
            return Unresolved();
        return ProjectProfile(profile, NativeOriginSkillProficiencyProjector.ProjectApprovedMixed(catalog, origin));
    }

    private static View Unresolved() => new("unresolved", false, false, false, false, false, false);

    private static View ProjectProfile(NativeOriginProfile profile, NativeOriginSkillProficiencyProjector.View proficiencies)
    {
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

            var skillChoice = effect.TryGetProperty("grantType", out var grantType) &&
                grantType.ValueKind == System.Text.Json.JsonValueKind.String &&
                grantType.GetString() == "skill-proficiency";
            if (skillChoice && !proficiencies.Proficiencies.Any(entry => entry.GrantId == grant.Id))
                training = false;
            foreach (var property in effect.EnumerateObject())
            {
                // The selected proficiency has its own typed native projector.
                // Other grant types still need an explicit coverage rule.
                if (skillChoice && property.Name is ("grantType" or "chooseFrom" or "choiceCount" or "when"))
                    continue;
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
