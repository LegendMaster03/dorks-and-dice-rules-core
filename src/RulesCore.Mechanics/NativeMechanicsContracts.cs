namespace RulesCore.Mechanics;

/// <summary>All identities are native IDs; no legacy rule-concept aliasing.</summary>
public sealed record NativeAdvancement(string ClassId, int Level, string OccurrenceId);
public sealed record NativeSkillTraining(int Ranks = 0, bool Proficient = false,
    int MiscModifier = 0, string? Ability = null);
/// <summary>One fixed numerical Skill bonus from a distinct earned source occurrence.</summary>
public sealed record NativeCharacterSkillModifierGrant(string SourceId, string OccurrenceId, string SkillId, int Amount);

public sealed record NativeCharacterRequest(
    string RulesetId,
    string Fingerprint,
    IReadOnlyDictionary<string, int> AbilityScores,
    IReadOnlyList<NativeAdvancement> Advancements,
    IReadOnlyDictionary<string, NativeSkillTraining>? Skills = null,
    IReadOnlyDictionary<string, NativeSkillTraining>? Competencies = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    IReadOnlyList<string>? SelectedOptions = null,
    IReadOnlyDictionary<string, int>? CurrentResources = null,
    IReadOnlyList<string>? ConditionIds = null,
    IReadOnlyDictionary<string, int>? HitPointGains = null,
    int? BaseWalkSpeed = null,
    // Ordinary callers supply already composed primary ability inputs. A host
    // with raw creation scores must declare that distinction explicitly.
    bool AbilityScoresAreBaseInputs = false,
    IReadOnlyDictionary<string, string>? AbilityImprovements = null,
    // Ordinary sheet display may opt into the native pre-allocation baseline.
    // Other consumers continue to receive unavailable dependent values.
    bool IncludeProvisionalAbilityValues = false,
    // The ordinary Sheet can show a native baseline excluding saved condition
    // identities absent from the catalog. Actual native effects remain active.
    bool IncludeManualConditionBaselines = false,
    // Optional owner-held selections of the initial Class's authored Skill choices.
    // Null preserves callers that already supply completely composed Skill inputs.
    IReadOnlyDictionary<string, string>? ClassSkillSelections = null,
    IReadOnlyList<string>? SuppressedSkillProficiencies = null,
    IReadOnlyList<NativeCharacterSkillProficiencyGrant>? EarnedSkillProficiencies = null,
    IReadOnlyDictionary<string, string>? SkillDuplicateSelections = null,
    // Raw, distinct earned occurrences supplement the ordinary manually
    // allocated Competency map. Do not supply previously reduced grant ranks.
    IReadOnlyList<NativeCompetencyTrainingGrant>? EarnedCompetencyTraining = null,
    IReadOnlyList<string>? SuppressedCompetencyProficiencies = null,
    IReadOnlyList<NativeCharacterSkillModifierGrant>? EarnedSkillModifiers = null,
    NativeOriginHitPointContribution? OriginHitPointContribution = null,
    IReadOnlyList<NativeInventoryOccurrenceInput>? InventoryOccurrences = null,
    IReadOnlyList<NativeLearnedSpellSelection>? LearnedSpellSelections = null,
    // Owner-held selections of authored class-entry equipment choices.
    // These are inputs to a preview, not independently verified grants.
    IReadOnlyDictionary<string, IReadOnlyList<string>>? ClassEquipmentSelections = null,
    IReadOnlyList<NativeLifeExperienceEquipmentReplacement>? EquipmentAlternatives = null,
    NativeSavedLifeExperienceInput? SavedLifeExperiences = null,
    IReadOnlyDictionary<string, string>? EquipmentDuplicateSelections = null,
    // Opt-in owner-declared ordinary armor preview, not combat or mutation authority.
    NativeArmorPreviewInput? ArmorPreview = null,
    NativeShieldPreviewInput? ShieldPreview = null,
    NativeEncumbranceInput? Encumbrance = null);

/// <summary>Null value is never a calculated zero; it denotes an unavailable result.</summary>
public sealed record NativeNumeric(string Status, int? Value = null, string? Reason = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? LevelName = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? MaximumLevel = null);
public sealed record NativeIssue(string Code, string Path, string Detail);
public sealed record NativeResource(string Id, int Maximum, int? Current,
    string Recovery, int? SpellLevel = null);
public sealed record NativeCharacterProjection(
    int ContractVersion,
    string RulesetId,
    string Fingerprint,
    string Status,
    IReadOnlyDictionary<string, NativeNumeric> Values,
    IReadOnlyList<string> FeatureIds,
    IReadOnlyList<NativeResource> Resources,
    IReadOnlyList<string> RequiredChoices,
    IReadOnlyList<NativeIssue> Issues,
    IReadOnlyList<NativeTrainingPresentation>? Training = null,
    IReadOnlyList<NativeAbilityImprovementChoice>? AbilityImprovementChoices = null,
    IReadOnlyList<NativeGrantedFeaturePresentation>? GrantedFeatures = null,
    IReadOnlyList<NativeClassSkillChoice>? ClassSkillChoices = null,
    IReadOnlyList<NativeSkillDuplicateSelection>? SkillDuplicateChoices = null,
    IReadOnlyList<NativeCharacterSkillProficiencyGrant>? EffectiveSkillGrants = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeInventoryProjection? Inventory = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeCharacterActionProjection? ActionProjection = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeSkillExpertiseChoice>? ExpertiseChoices = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeHitDieEntitlementResult? HitDieEntitlements = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeClassOptionGroup>? ClassOptionGroups = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeClassDecisionTrack>? ClassDecisionTracks = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeEquipmentQualificationProjection? EarnedClassEquipment = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeSpellAcquisitionGrantOccurrence>? EarnedSpellAcquisitionGrants = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeCharacterEquipmentComposition? EffectiveEquipment = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeArmorPreviewResult? ArmorPreview = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeShieldPreviewResult? ShieldPreview = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeOrdinarySpellAccuracyBasis? OrdinarySpellAccuracy = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeEncumbranceAssessment? Encumbrance = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeRecipientFeatureAcquisition>? RecipientFeatureAcquisitions = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeRecipientSpellAccessProjection>? RecipientSpellAccess = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeAcquiredPassiveTrait>? AcquiredPassiveTraits = null);

/// <summary>Core-owned scope of a class requiring immutable earned decisions.
/// RequiredChoiceKeys identify ordinary projection placeholders superseded
/// only by a verified decision plan or authoritative restored projection.</summary>
public sealed record NativeClassDecisionTrack(string ClassId, string OccurrenceId, int ClassLevel,
    IReadOnlyList<string> RequiredChoiceKeys);

/// <summary>Read-only description of an existing native option group. ClassLevel
/// is the proposed or attained level, not evidence of historical acquisition.
/// The owning service must evaluate the exact selection and commit it separately.
/// SlotMode preserves existing single and numbered option storage conventions.
/// OpenSlots is a presentation bound; a point budget is not a selection count.</summary>
public sealed record NativeClassOptionGroup(string ClassId, string OccurrenceId, int ClassLevel,
    string GroupKey, string DisplayName, string OptionKind, string SlotMode, int OpenSlots,
    IReadOnlyList<string> SelectedValues, IReadOnlyList<NativeClassOptionCandidate> Options,
    int? Budget = null, int? Spent = null, int? ReplacementsPerLevel = null);

public sealed record NativeClassOptionCandidate(string Value, string DisplayName, int? Cost = null);

/// <summary>Occurrence-scoped choices; options reflect current effective individual Skill proficiency.</summary>
public sealed record NativeSkillExpertiseChoice(string Key, string ClassId, int ClassLevel,
    string Status, IReadOnlyList<NativeClassSkillOption> Options, string? SelectedValue);

public sealed record NativeSkillDuplicateSelection(string Key, string SourceId,
    string OriginalSkillId, string Status, IReadOnlyList<NativeClassSkillOption> Options,
    string? SelectedValue);

public sealed record NativeClassSkillOption(string Value, string DisplayName);
public sealed record NativeClassSkillChoice(string Key, string ClassId, string OccurrenceId,
    string Status, IReadOnlyList<NativeClassSkillOption> Options, string? SelectedValue);

/// <summary>Descriptive native grants, not an assertion that their effects are automated.</summary>
public sealed record NativeGrantedFeaturePresentation(
    string Id, string Name, string Kind, string? SourceId,
    int? AcquisitionLevel, string? Description,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? ParentFeatureId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? ClassOccurrenceId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? AcquisitionDecisionId = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    int? DecisionAcquisitionLevel = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeFeatureExecutionDependency>? ExecutionDependencies = null);

/// <summary>Known unresolved execution dependency, not an acquisition gate.</summary>
public sealed record NativeFeatureExecutionDependency(string Key, string Reason);

public sealed record NativeAbilityImprovementOption(string Value, string DisplayName);
public sealed record NativeAbilityImprovementChoice(string Key, string ClassId, int ClassLevel,
    string Status, IReadOnlyList<NativeAbilityImprovementOption> Options, string? SelectedValue);

/// <summary>Safe display structure, separate from numerical results and raw definitions.</summary>
public sealed record NativeTrainingPresentation(
    string Id, string Name, string Kind, string? GoverningAbility,
    string? FamilyId, IReadOnlyList<string> ComponentIds, string? Composition,
    bool IsFamily, bool SupportsRanks,
    IReadOnlyList<string>? AssociatedAbilities = null,
    IReadOnlyList<string>? AssociatedTools = null,
    IReadOnlyList<string>? Description = null);

public enum NativeRollMode { Normal, Advantage, Disadvantage, Emphasis }
public sealed record NativeRollResolution(string Status, int? Selected, string? EffectKey = null);

/// <summary>Input dice are supplied by an authorized roller; the kernel never guesses rolls.</summary>
public static class NativeRolls
{
    // Independent directional grants cancel before selecting Emphasis.
    public static NativeRollMode Compose(bool advantage, bool disadvantage, bool emphasis = false) =>
        advantage == disadvantage ? (emphasis ? NativeRollMode.Emphasis : NativeRollMode.Normal) :
            advantage ? NativeRollMode.Advantage : NativeRollMode.Disadvantage;

    public static NativeRollResolution Resolve(NativeRollMode mode, int first, int? second = null,
        string? applicableCancellationEffect = null, int sides = 20)
    {
        if (sides < 1 || first < 1 || first > sides ||
            (second is int secondValue && (secondValue < 1 || secondValue > sides)))
            return new("invalid-dice", null);
        if (mode == NativeRollMode.Normal)
            return second is null ? new("resolved", first) : new("unexpected-die", null);
        if (second is null) return new("roll-required", null);
        return mode switch
        {
            NativeRollMode.Advantage => new("resolved", Math.Max(first, second.Value)),
            NativeRollMode.Disadvantage => new("resolved", Math.Min(first, second.Value)),
            NativeRollMode.Emphasis when first != second.Value &&
                (long)first + second.Value == (long)sides + 1 =>
                applicableCancellationEffect is null
                    ? new("reroll-required", null)
                    : new("cancellation-effect", null, applicableCancellationEffect),
            NativeRollMode.Emphasis => new("resolved", Extreme(first, second.Value, sides)),
            _ => new("unsupported", null)
        };
    }

    private static int Extreme(int a, int b, int sides)
    {
        int Distance(int die) => Math.Min(die - 1, sides - die);
        // Equal distances on non-cancelling dice have the same face value.
        return Distance(a) <= Distance(b) ? a : b;
    }
}

public enum NativeDefenseProfile { Normal, Touch, FlatFooted, TouchFlatFooted }
public static class NativeDefenses
{
    /// <summary>Recognized, separately typed defense contributions.</summary>
    public static bool IsRecognizedContribution(string key) => key is
        "armor" or "shield" or "natural-armor" or "external-natural-armor" or
        "dexterity" or "dodge" or "size" or "deflection" or "intrinsic-deflection" or "armor-avoidance";

    /// <summary>
    /// Intrinsic passive AC subtotal, independent of attack targeting and active avoidance.
    /// The caller supplies classified contributions; unclassified deflection is not intrinsic.
    /// </summary>
    public static int EvaluateBase(IReadOnlyDictionary<string, int> contributions,
        int baseArmorClass = 10)
    {
        return checked(baseArmorClass +
            contributions.GetValueOrDefault("natural-armor") +
            contributions.GetValueOrDefault("size") +
            contributions.GetValueOrDefault("intrinsic-deflection"));
    }

    /// <summary>Approved defense contract: negative Dexterity always persists.</summary>
    public static int Evaluate(NativeDefenseProfile profile,
        IReadOnlyDictionary<string, int> contributions, int baseArmorClass = 10)
    {
        var baseline = EvaluateBase(contributions, baseArmorClass);
        return checked(baseline + EvaluateModifier(profile, contributions));
    }

    // A verified denial of both active defenses changes the effective
    // profile, without changing the attack's physical/touch targeting.
    internal static NativeDefenseProfile WithoutActiveAvoidance(NativeDefenseProfile profile) =>
        profile switch
        {
            NativeDefenseProfile.Normal => NativeDefenseProfile.FlatFooted,
            NativeDefenseProfile.Touch => NativeDefenseProfile.TouchFlatFooted,
            _ => profile
        };

    // Signed delta from intrinsic Base AC. Retain typed components so exclusions
    // and profile-specific exceptions can be evaluated without double counting.
    internal static int EvaluateModifier(NativeDefenseProfile profile,
        IReadOnlyDictionary<string, int> contributions)
    {
        var touch = profile is NativeDefenseProfile.Touch or NativeDefenseProfile.TouchFlatFooted;
        var flat = profile is NativeDefenseProfile.FlatFooted or NativeDefenseProfile.TouchFlatFooted;
        var modifier = 0;
        foreach (var pair in contributions)
        {
            var intrinsic = pair.Key is "natural-armor" or "size" or "intrinsic-deflection";
            var included = !(touch && pair.Key is "armor" or "shield" or "natural-armor" or "external-natural-armor")
                && !(flat && pair.Key == "dodge")
                && !(profile == NativeDefenseProfile.FlatFooted && pair.Key == "armor-avoidance");
            if (intrinsic)
            {
                if (!included) modifier = checked(modifier - pair.Value);
                continue;
            }
            if (included)
                modifier = checked(modifier + (flat && pair.Key == "dexterity"
                    ? Math.Min(0, pair.Value) : pair.Value));
        }
        return modifier;
    }
}
