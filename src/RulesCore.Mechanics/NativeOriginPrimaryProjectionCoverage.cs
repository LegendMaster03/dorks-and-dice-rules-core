using System.Text.Json;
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
        "savingThrow", "damage", "area", "areaFrom",
        // Authored rest duration and scoped sleep immunity are not
        // unconditional modifiers to primary values or Skill ranks.
        "longRestHours", "sleepRequired", "magicalSleep",
        // Reviewed scoped roll, traversal, perception and attack mechanics.
        // Coverage concerns the unmodified primary numeric profile, not
        // executable rerolls, contextual advantage, or alternate movement.
        "reroll", "fearSavingThrowAdvantage", "occupiedSpaceTraversal",
        "requiresSight", "suspendsTrait", "invisibility", "naturalWeapons", "wingMobility",
        "grantsExtraAttacks", "grantsBonusActionAttack", "grantsSpecialShove",
        // Reviewed Origin-only movement, breathing, and terrain traits. They
        // remain owned by their dedicated evaluators, not primary AC/HP or saves.
        "movementMode", "speedFeet", "doesNotGrant", "canBreathe", "grantsSwimSpeed",
        "grantsWaterBreathing", "terrain", "ignoresDifficultTerrainFrom",
        "ignoreIcySurfaceAbilityChecks", "slipperyIceSaveExemption", "doesNotNegateOtherHazards",
        // These canonical activation fields describe scoped actions/condition
        // effects. Coverage does not activate those effects.
        "requiredCharacterLevel", "duration", "damageResistanceOverride", "doesNotGrantConditionImmunity"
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

        return ProjectProfile(profile, NativeOriginSkillProficiencyProjector.Project(catalog, origin), passives,
            NativeOriginHitPointProgressionProjector.Describe(catalog, origin));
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
        return ProjectProfile(profile, NativeOriginSkillProficiencyProjector.ProjectApprovedMixed(catalog, origin),
            NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(catalog, origin),
            NativeOriginHitPointProgressionProjector.Describe(catalog, origin));
    }

    /// <summary>
    /// Interpret static characteristics of a freshly constructed, native initial
    /// assembly. Nominal movement and powered functions are not live state.
    /// </summary>
    public static NativeOriginIntrinsicProjector.View ProjectConstructIntrinsics(
        NativeConstructOriginConstructionResult result)
    {
        var origin = result.Origin;
        if (!result.IsMechanicallyAuthorized || origin.Profile is not { } profile ||
            origin.EvaluatedProposal.Intent != NativeOriginIntent.Custom ||
            origin.EvaluatedProposal.Method.MethodId != "construct-assembly" ||
            profile.Adjudication.Adjudication != NativeOriginAdjudication.Supported ||
            !NativeOriginContractValidator.SameConfiguration(profile.Current, profile.Underlying) ||
            profile.IndependentGrants.Count != 0 ||
            (profile.PersistentInfluences?.Count ?? 0) != 0 ||
            profile.ActiveTemporaryTransformation is not null ||
            (profile.OtherActiveTemporaryTransformations?.Count ?? 0) != 0 ||
            origin.Issues.Count != 0)
            return new("unresolved", null, null, null, ["construct-static-foundation-unresolved"]);

        var type = Read("creatureType");
        var size = Read("size");
        if (type is null || size is null)
            return new("unresolved", null, null, null, ["construct-static-foundation-unresolved"]);
        return new("partial", type, size, null, ["construct-operating-movement-unresolved"]);

        NativeOriginIntrinsicProjector.IntrinsicValue<string>? Read(string slot)
        {
            var matches = profile.Current.InherentGrants.Where(g =>
                g.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic &&
                g.Identity.IntrinsicSlotId == slot).ToArray();
            if (matches.Length != 1) return null;
            var grant = matches[0];
            if (!MatchesFreshConstructOffer(origin, grant) ||
                grant.EffectiveValue is not { ValueKind: JsonValueKind.String } value ||
                string.IsNullOrWhiteSpace(value.GetString()))
                return null;
            return new(value.GetString()!, grant.Id, grant.Identity.Occurrence.Source.Id,
                grant.Identity.Occurrence.OccurrencePath);
        }
    }

    public static View ProjectConstruct(NativeCatalogSnapshot catalog,
        NativeConstructOriginConstructionResult result)
    {
        if (ProjectConstructIntrinsics(result).Status != "partial" ||
            result.Origin.Profile is not { } profile)
            return Unresolved();
        foreach (var grant in profile.Current.InherentGrants)
        {
            if (grant.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic &&
                grant.Identity.IntrinsicSlotId is "creatureType" or "size")
                continue;
            if (grant.Identity.Kind != NativeOriginCharacteristicKind.Trait ||
                !MatchesFreshConstructOffer(result.Origin, grant) ||
                grant.Identity.MechanicalDefinitionId is not { } id ||
                !catalog.TryGetById(id, out var definition) ||
                !NativeTraitDefinitionCatalog.TryReadConstructPayload(catalog, definition,
                    grant.Identity.Occurrence.OccurrencePath.StartsWith("/operationalOriginTraitIds/", StringComparison.Ordinal),
                    out var canonical) ||
                grant.EffectiveValue is not { ValueKind: JsonValueKind.Object } effect ||
                !JsonElement.DeepEquals(canonical, effect) ||
                !IsIndependentConstructFunction(effect))
                return Unresolved();
        }
        // Physical armor is not a general AC modifier. If the assembly has
        // protective surfaces, coverage of that dependency remains incomplete.
        return new("resolved", true, true, true, true, true,
            !result.Assembly.PhysicalSurfaces.Any(surface => surface.Role == "protective-surface"));
    }

    private static bool MatchesFreshConstructOffer(NativeOriginConstructionResult origin,
        NativeOriginEffectiveGrant grant) =>
        grant.Identity.Occurrence.Source.Kind == NativeOriginSourceKind.Native &&
        grant.Authorization?.Adjudication == NativeOriginAdjudication.Supported &&
        grant.SourceCandidateIds.Count == 1 &&
        origin.EvaluatedProposal.Manifestations.Count(m => m.CandidateId == grant.SourceCandidateIds[0]) == 1 &&
        origin.EvaluatedProposal.Candidates.Any(candidate =>
            candidate.Id == grant.SourceCandidateIds[0] &&
            candidate.Identity == grant.Identity &&
            candidate.SelectionBasis.Eligibility == NativeOriginEligibility.Eligible &&
            candidate.OfferedValue is { } offered && grant.EffectiveValue is { } actual &&
            JsonElement.DeepEquals(offered, actual));

    private static bool IsIndependentConstructFunction(JsonElement effect)
    {
        if (!effect.TryGetProperty("requiresOperationalComponent", out var operational) ||
            operational.ValueKind != JsonValueKind.True)
            return false;
        // Exact reviewed field shapes, not a grant of active function or a
        // claim that unknown future component effects are numerically inert.
        foreach (var field in effect.EnumerateObject())
        {
            var known = field.Name switch
            {
                "id" or "name" or "description" or "reviewNotes" =>
                    field.Value.ValueKind == JsonValueKind.String,
                "requiresOperationalComponent" or "physicalManipulation" or "ordinaryAudibleCommunication" =>
                    field.Value.ValueKind == JsonValueKind.True,
                "sense" => field.Value.ValueKind == JsonValueKind.String && field.Value.GetString() == "ordinary-vision",
                "movementMode" => field.Value.ValueKind == JsonValueKind.String &&
                    field.Value.GetString() is "climb" or "fly" or "burrow" or "swim",
                "walkingSpeedFeet" or "speedFeet" => field.Value.ValueKind == JsonValueKind.Number &&
                    field.Value.TryGetInt32(out var speed) && speed is > 0 and <= 1_000_000,
                "grantsFallProtection" or "grantsHover" or "negatesSuffocation" or
                    "leavesPermanentTraversableTunnel" or "grantsWaterBreathing" =>
                    field.Value.ValueKind == JsonValueKind.False,
                _ => false
            };
            if (!known) return false;
        }
        return true;
    }

    private static View Unresolved() => new("unresolved", false, false, false, false, false, false);

    private static View ProjectProfile(NativeOriginProfile profile, NativeOriginSkillProficiencyProjector.View proficiencies,
        NativeOriginPassiveEntitlementProjector.View passives,
        NativeOriginHitPointContribution? hitPointContribution)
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
                if (property.Name is ("choiceTiming" or "options") &&
                    effect.TryGetProperty("choiceTiming", out var timing) &&
                    timing.ValueKind == JsonValueKind.String && timing.GetString() == "on-use" &&
                    effect.TryGetProperty("activation", out _) && effect.TryGetProperty("area", out _))
                    continue;
                switch (property.Name)
                {
                    case "rule" when property.Value.ValueKind == System.Text.Json.JsonValueKind.String &&
                        property.Value.GetString() == "rule.low-light-vision":
                        break;
                    // These are scoped senses and healing actions, not
                    // adjustments to maximum HP or primary check values.
                    case "sense" when property.Value.ValueKind == JsonValueKind.String &&
                        property.Value.GetString() == "tremorsense":
                    case "rangeFeet" when effect.TryGetProperty("reroll", out _):
                    case "durationMinutes" when effect.TryGetProperty("sense", out var sense) &&
                        sense.ValueKind == JsonValueKind.String && sense.GetString() == "tremorsense":
                    case "hitDieHealing" when property.Value.ValueKind == JsonValueKind.Object &&
                        property.Value.TryGetProperty("extraHitDiceGranted", out var extraDice) &&
                        extraDice.ValueKind == JsonValueKind.False:
                        break;
                    case "damageResistanceReduction" when property.Value.ValueKind == JsonValueKind.Object &&
                        property.Value.TryGetProperty("scope", out var damageScope) &&
                        damageScope.ValueKind == JsonValueKind.String && damageScope.GetString() == "damage-you-deal":
                    case "lifeSiphon" when property.Value.ValueKind == JsonValueKind.Object &&
                        property.Value.TryGetProperty("healing", out var healing) &&
                        healing.ValueKind == JsonValueKind.Object &&
                        healing.TryGetProperty("obeysNormalHitPointMaximum", out var obeysMaximum) &&
                        obeysMaximum.ValueKind == JsonValueKind.True:
                    case "oncePerTurn" when effect.TryGetProperty("lifeSiphon", out _):
                        break;
                    case "hitPointsPerCharacterLevel":
                    case "hitPointMaximumBonus":
                        // Only the typed canonical progression from this exact
                        // grant may enter the ordinary HP calculation.
                        if (hitPointContribution?.GrantId != grant.Id) hp = false;
                        break;
                    case "skillBonuses":
                        if (!passives.Traits.Any(trait => trait.GrantId == grant.Id && trait.SkillBonuses.Count > 0))
                            training = false;
                        break;
                    case "retiredSkillRankBenefit":
                        // The recognized retired trait contributes no omitted
                        // numeric modifier and cannot withhold unrelated Skills.
                        break;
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
