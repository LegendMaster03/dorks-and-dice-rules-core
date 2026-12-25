using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Source-neutral arithmetic; callers establish the applicable inputs.</summary>
public static class NativeStatisticArithmetic
{
    public static int AbilityModifier(int score) => (int)Math.Floor((score - 10L) / 2.0);

    internal static int? ComposeAbilityScore(int? basis, string ability,
        IReadOnlyList<NativeCreatureStatisticInputs> layers)
    {
        var derived = layers.Where(l => l.DerivedAbilityScores?.ContainsKey(ability) == true)
            .Select(l => l.DerivedAbilityScores![ability]).Distinct().ToArray();
        if (derived.Length > 1) return null;
        var resolved = derived.Length == 1 ? derived[0] : basis;
        if (resolved is null) return null;
        long score = resolved.Value + layers.Sum(l => (long)(l.AbilityAdditions?.GetValueOrDefault(ability) ?? 0));
        foreach (var layer in layers)
            if (layer.AbilityMinimums?.TryGetValue(ability, out var minimum) == true)
                score = Math.Max(score, minimum);
        return score is >= 0 and <= 1000 ? (int)score : null;
    }

    // An explicit replacement is independent of the original basis. Distinct
    // simultaneous replacements are unresolved, not additive or prioritized.
    internal static int? ComposeReplacement(int? basis, IEnumerable<int?> replacements)
    {
        var distinct = replacements.OfType<int>().Distinct().ToArray();
        return distinct.Length switch { 0 => basis, 1 => distinct[0], _ => null };
    }

    internal static Dictionary<string, int>? ComposeDefenseContributions(
        IReadOnlyDictionary<string, int> basis, IEnumerable<NativeCreatureStatisticInputs> layers)
    {
        var result = new Dictionary<string, int>(basis, StringComparer.Ordinal);
        foreach (var layer in layers)
            foreach (var pair in layer.DefenseContributions ?? new Dictionary<string, int>())
                if (!result.TryAdd(pair.Key, pair.Value)) return null;
        return result;
    }

    public static int? MaximumHitPoints(IEnumerable<int> baseGains, int constitutionModifier,
        int hitDice, int additionalHitPoints = 0)
    {
        long result = baseGains.Sum(gain => (long)gain) +
            (long)constitutionModifier * hitDice + additionalHitPoints;
        return result is >= int.MinValue and <= int.MaxValue ? (int)result : null;
    }

    public static int? TrainingTotal(int ability, int contribution, int modifier)
    {
        long result = (long)ability + contribution + modifier;
        return result is >= int.MinValue and <= int.MaxValue ? (int)result : null;
    }

    internal static HashSet<string> DuplicateSkillModifierOccurrences(
        IEnumerable<NativeCharacterSkillModifierGrant> grants) =>
        grants.GroupBy(g => g.OccurrenceId, StringComparer.Ordinal)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);

    // Callers retain target and provenance validation and issue reporting.
    internal static (string Status, int? Value) ComposeFixedSkillModifier(int baseline,
        IEnumerable<NativeCharacterSkillModifierGrant> grants, IReadOnlySet<string> duplicates,
        int maximumMagnitude)
    {
        var group = grants.ToArray();
        if (group.Any(g => duplicates.Contains(g.OccurrenceId))) return ("duplicate", null);
        if (group.Length != 1) return ("overlap", null);
        long amount = (long)baseline + group[0].Amount;
        return amount < -maximumMagnitude || amount > maximumMagnitude
            ? ("overflow", null) : ("resolved", (int)amount);
    }
}

/// <summary>Independently authored native die pool. Gains exclude Constitution.
/// Individual recorded gains OR an explicitly reconciled fixed aggregate
/// baseline with its count. The latter preserves an already selected
/// stat-block HP baseline without fabricating per-die rolls. No runtime
/// source parsing, averaging or owner-level-to-HD conversion.</summary>
public sealed record NativeCreatureDiePool(string PoolId, string SourceId, int Faces,
    IReadOnlyList<int>? BaseHitPointGains = null, int? FixedCount = null, int? FixedBaseHitPoints = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ExcludeConstitution = false)
{
    internal bool ValidGains => Faces is >= 1 and <= 1000 &&
        (BaseHitPointGains is { Count: > 0 and <= 1000 } gains && FixedCount is null && FixedBaseHitPoints is null &&
            gains.All(gain => gain >= 1 && gain <= Faces) ||
         BaseHitPointGains is null && FixedCount is >= 1 and <= 1000 && FixedBaseHitPoints is int total &&
            total >= FixedCount.Value && total <= FixedCount.Value * Faces);
    internal int Count => BaseHitPointGains?.Count ?? FixedCount ?? 0;
    internal int BaseTotal => BaseHitPointGains?.Sum() ?? FixedBaseHitPoints ?? 0;
}

/// <summary>Optional explicitly authored ordinary damage and reach/range.
/// The indexed group receives the effective governing ability modifier only
/// if declared; other static modifiers are already authored. No default
/// anatomy, size/HD scaling, special rider, or attack entitlement.</summary>
public sealed record NativeCreatureNaturalDamageProfile(
    IReadOnlyList<NativeContextualDamageDice> DamageDice,
    decimal? ReachFeet = null, decimal? NormalRangeFeet = null, decimal? MaximumRangeFeet = null,
    int? GoverningAbilityDamageGroupIndex = null);

/// <summary>A native natural-attack definition. Anatomy must be
/// independently verified for the occurrence. An accuracy-only definition
/// does not imply a native damage or reach profile.</summary>
public sealed record NativeCreatureNaturalAttack(string Id, string Delivery,
    string GoverningAbility, string FunctionalAnatomyId,
    NativeCreatureNaturalDamageProfile? DamageProfile = null);

/// <summary>Resolved ordinary profile inputs for the existing contextual
/// attack owner, not a target-specific attack, roll or activity receipt.
/// Actual anatomy occurrence/geometry, source and payment remain verified
/// by the ordinary owner.</summary>
public sealed record NativeResolvedCreatureNaturalAttack(string ProfileId, string Delivery,
    string GoverningAbility, string FunctionalAnatomyId,
    IReadOnlyList<NativeContextualDamageDice> DamageDice,
    decimal? ReachFeet, decimal? NormalRangeFeet, decimal? MaximumRangeFeet)
{
    public bool Matches(NativeContextualAttackProfile profile) =>
        profile is { Kind: NativeContextualAttackKind.Natural, DamageDice: not null } &&
        profile.ProfileOccurrenceId == ProfileId && profile.AbilityId == GoverningAbility &&
        profile.ReachFeet == ReachFeet && profile.NormalRangeFeet == NormalRangeFeet &&
        profile.MaximumRangeFeet == MaximumRangeFeet && DamageDice.SequenceEqual(profile.DamageDice);
}

/// <summary>Ordinary statblock inputs. Explicit native fields and safely
/// normalized foundation source fields share this shape. Missing fields
/// mean unknown, not zero or absent.</summary>
public sealed record NativeCreatureInnateProfile(
    IReadOnlyDictionary<string, int>? AbilityScores = null,
    IReadOnlyDictionary<string, int>? MovementSpeeds = null,
    string? SizeId = null,
    IReadOnlyDictionary<string, int>? Senses = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    IReadOnlyList<NativeCreatureDiePool>? HitDice = null,
    int? BaseAttackBonus = null,
    int? ProficiencyBonus = null,
    IReadOnlyDictionary<string, int>? BaseSaves = null,
    IReadOnlyList<string>? ProficientSaves = null,
    IReadOnlyDictionary<string, NativeSkillTraining>? Skills = null,
    IReadOnlyDictionary<string, NativeSkillTraining>? Competencies = null,
    IReadOnlyList<NativeCreatureNaturalAttack>? NaturalAttacks = null,
    IReadOnlyList<NativeResource>? Resources = null,
    string? CreatureTypeId = null, decimal? ChallengeRating = null,
    IReadOnlyList<NativeCreatureDamageDefense>? DamageDefenses = null,
    IReadOnlyList<NativeCreatureInnateSpell>? InnateSpells = null,
    IReadOnlyList<NativeCreatureAttackDamageRider>? AttackDamageRiders = null,
    IReadOnlyList<NativeCreatureAttackConditionRider>? AttackConditionRiders = null,
    IReadOnlyList<NativeCreatureRegenerationProfile>? Regeneration = null);

/// <summary>Arithmetic inputs after the owning mechanical systems have resolved
/// applicable contributions. Not a feature-grant or acquisition contract.
/// Derived ability scores are independently resolved base replacements;
/// additions and highest applicable minima have already been composed by the
/// source owner. Missing maps mean no contributions in this supplied layer.</summary>
public sealed record NativeCreatureStatisticInputs(
    IReadOnlyDictionary<string, int>? AbilityAdditions = null,
    IReadOnlyDictionary<string, int>? AbilityMinimums = null,
    IReadOnlyDictionary<string, int>? DerivedAbilityScores = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    IReadOnlyDictionary<string, int>? MovementSpeeds = null,
    IReadOnlyList<NativeResource>? Resources = null,
    int AdditionalHitPoints = 0,
    IReadOnlyList<NativeCreatureDiePool>? AdditionalHitDice = null,
    int? BaseAttackBonus = null,
    int? ProficiencyBonus = null,
    IReadOnlyList<string>? SourceOccurrenceKeys = null);

/// <summary>Read-only occurrence query. Inputs are already authorized and
/// composed by the caller/owning mechanics; never bind raw player grants to
/// this request. Conditions are an exact current list, not a persisted ledger.
/// Persistent HP, resource balances and condition ownership remain outside.</summary>
public sealed record NativeEffectiveCreatureRequest(string RulesetId, string Fingerprint,
    string DefinitionId, string OccurrenceId, IReadOnlyList<string> ConditionIds,
    NativeCreatureStatisticInputs? Permanent = null,
    NativeCreatureStatisticInputs? Applicable = null,
    NativeCreatureStatisticInputs? Equipment = null,
    IReadOnlyList<string>? VerifiedFunctionalAnatomyIds = null,
    NativeEquipmentQualificationProjection? EquipmentQualifications = null,
    NativeCreatureStatisticInputs? Temporary = null,
    string? ApplicableRecipientOccurrenceId = null,
    IReadOnlyList<NativeCharacterSkillProficiencyGrant>? SkillProficiencyGrants = null,
    IReadOnlyList<NativeCharacterSkillModifierGrant>? SkillModifierGrants = null,
    IReadOnlyList<NativeCompetencyTrainingGrant>? CompetencyGrants = null,
    IReadOnlyDictionary<string, string>? SkillDuplicateSelections = null,
    // Independently loaded typed contributions, owned by the individual
    // and effect systems respectively. Preserve exact per-occurrence removal
    // without decomposing an aggregate or creating a parallel effect store.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureStatisticInputs>? PermanentOccurrences = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureStatisticInputs>? TemporaryOccurrences = null,
    int? CreatureLevel = null);

/// <summary>Native read dependencies for owning mechanics, not authorization,
/// a health snapshot, an action receipt, or a complete executable stat block.</summary>
public sealed record NativeEffectiveCreatureProjection(string RulesetId, string Fingerprint,
    string DefinitionId, string OccurrenceId, string Status,
    IReadOnlyDictionary<string, NativeNumeric> Values,
    IReadOnlyDictionary<string, int>? DefenseContributions,
    IReadOnlyList<NativeHitDieEntitlement> HitDice,
    IReadOnlyList<NativeResource> Resources,
    IReadOnlyList<NativeOrdinaryAttackOption> NaturalAttackAccuracy,
    IReadOnlyList<NativeIssue> Issues,
    string? SizeId = null,
    IReadOnlyDictionary<string, int>? Senses = null,
    NativeEquipmentQualificationProjection? EquipmentQualifications = null,
    IReadOnlyList<string>? SubmittedContributionOccurrenceKeys = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeRecipientSpellAccessProjection>? RecipientSpellAccess = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? CreatureTypeId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    decimal? ChallengeRating = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeResolvedCreatureNaturalAttack>? NaturalAttackProfiles = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    NativeCreatureSourceCombatFacts? SourceCombat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    NativeCreatureTypeDefaults? TypeDefaults = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string, NativeSavingThrowTraining>? SavingThrowBases = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureCapabilityState>? CapabilityStates = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    NativeCreatureCapabilityFacts? CapabilityFacts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureElectiveOpportunityState>? ElectiveOpportunities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureDamageDefense>? DamageDefenses = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureAttackDamageRider>? AttackDamageRiders = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureAttackConditionRider>? AttackConditionRiders = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureRegenerationProfile>? Regeneration = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCombatAttackCapacityGrant>? AdvancementAttackCapacity = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? CreatureLevel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureLevelAbility>? LevelAbilities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureAdvancedComponent>? AdvancedComponents = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureTypeMembership>? TypeMemberships = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<NativeCreatureReferenceTrait>? ReferenceTraits = null);

internal static class NativeEffectiveCreature
{
    private static readonly string[] Abilities =
        ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];
    private static readonly string[] Modes = ["walk", "fly", "swim", "climb", "burrow"];
    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160;
    private static bool BoundedMap(IReadOnlyDictionary<string, int>? map, IEnumerable<string> keys,
        int minimum, int maximum) => map is null || map.Count <= 100 &&
        map.All(pair => keys.Contains(pair.Key, StringComparer.Ordinal) &&
            pair.Value >= minimum && pair.Value <= maximum);

    // Only equal detached per-occurrence payloads may deduplicate. An
    // aggregate with a matching source key cannot prove its own contents.
    private static bool Equivalent(NativeCreatureStatisticInputs a, NativeCreatureStatisticInputs b)
    {
        static bool Map(IReadOnlyDictionary<string, int>? x, IReadOnlyDictionary<string, int>? y) =>
            x is null ? y is null : y is not null && x.Count == y.Count &&
                x.All(p => y.TryGetValue(p.Key, out var v) && v == p.Value);
        static bool Seq<T>(IReadOnlyList<T>? x, IReadOnlyList<T>? y) =>
            x is null ? y is null : y is not null && x.SequenceEqual(y);
        static bool Pool(NativeCreatureDiePool x, NativeCreatureDiePool y) =>
            x with { BaseHitPointGains = null } == y with { BaseHitPointGains = null } &&
            Seq(x.BaseHitPointGains, y.BaseHitPointGains);
        return Map(a.AbilityAdditions, b.AbilityAdditions) && Map(a.AbilityMinimums, b.AbilityMinimums) &&
            Map(a.DerivedAbilityScores, b.DerivedAbilityScores) && Map(a.DefenseContributions, b.DefenseContributions) &&
            Map(a.MovementSpeeds, b.MovementSpeeds) && Seq(a.Resources, b.Resources) &&
            a.AdditionalHitPoints == b.AdditionalHitPoints &&
            (a.AdditionalHitDice is null ? b.AdditionalHitDice is null :
                b.AdditionalHitDice is not null && a.AdditionalHitDice.Count == b.AdditionalHitDice.Count &&
                a.AdditionalHitDice.Zip(b.AdditionalHitDice).All(p => Pool(p.First, p.Second))) &&
            a.BaseAttackBonus == b.BaseAttackBonus && a.ProficiencyBonus == b.ProficiencyBonus &&
            Seq(a.SourceOccurrenceKeys, b.SourceOccurrenceKeys);
    }

    internal static NativeEffectiveCreatureProjection Resolve(NativeCatalogSnapshot catalog,
        NativeEffectiveCreatureRequest request, IReadOnlyList<NativeCreatureStatisticInputs>? recipientLayers = null,
        NativeCreatureFoundationEvidence? foundation = null,
        IReadOnlyList<NativeCreatureCapabilityContribution>? capabilityRules = null,
        bool definitionPreview = false, bool includeAdvanced = false, string? previewImpairedComponent = null,
        NativeCreatureLevelInputs? originPreview = null, string? previewSizeOverride = null,
        bool governedNativeProgression = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        var values = new Dictionary<string, NativeNumeric>(StringComparer.Ordinal);
        var issues = new List<NativeIssue>();
        var dice = new List<NativeHitDieEntitlement>();
        var resources = new List<NativeResource>();
        var attacks = new List<NativeOrdinaryAttackOption>();
        var attackProfiles = new List<NativeResolvedCreatureNaturalAttack>();
        Dictionary<string, int>? defense = null;
        NativeCreatureInnateProfile? innate = null;
        NativeCreatureLevelInputs? levelInputs = null;
        NativeCreatureSourceCombatFacts? sourceCombat = null;
        NativeCreatureTypeDefaults? typeDefaults = null;
        var saveBases = new Dictionary<string,NativeSavingThrowTraining>(StringComparer.Ordinal);
        NativeEquipmentQualificationProjection? equipment = null;
        var sourceKeys = new List<string>();
        void Issue(string code, string path, string message) => issues.Add(new(code, path, message));
        void Unknown(string key, string message)
        {
            values[key] = new("unsupported", null, message);
            Issue("creature-stat-unresolved", key, message);
        }
        NativeEffectiveCreatureProjection Result(string status) => new(catalog.RulesetId,
            catalog.Fingerprint, request.DefinitionId, request.OccurrenceId, status,
            values.ToFrozenDictionary(StringComparer.Ordinal),
            defense?.ToFrozenDictionary(StringComparer.Ordinal), dice.AsReadOnly(),
            resources.AsReadOnly(), attacks.AsReadOnly(), issues.AsReadOnly(), innate?.SizeId,
            innate?.Senses?.ToFrozenDictionary(StringComparer.Ordinal), equipment, sourceKeys.AsReadOnly(),
            CreatureTypeId: innate?.CreatureTypeId, ChallengeRating: innate?.ChallengeRating,
            NaturalAttackProfiles: attackProfiles.Count == 0 ? null : attackProfiles.AsReadOnly(),
            SourceCombat: sourceCombat, TypeDefaults: typeDefaults,
            SavingThrowBases: saveBases.Count == 0 ? null : saveBases.ToFrozenDictionary(StringComparer.Ordinal),
            DamageDefenses: innate?.DamageDefenses is { } defenses && NativeCreatureDamageDefenses.Valid(defenses)
                ? Array.AsReadOnly(defenses.ToArray()) : null,
            CreatureLevel: levelInputs is null ? null : request.CreatureLevel,
            LevelAbilities: levelInputs?.Abilities,
            AdvancedComponents: includeAdvanced ? levelInputs?.AdvancedComponents : null,
            TypeMemberships: definitionPreview || governedNativeProgression ? levelInputs?.TypeMemberships : null,
            ReferenceTraits: definitionPreview || governedNativeProgression ? levelInputs?.ReferenceTraits : null);
        if (!Id(request.DefinitionId) || !Id(request.OccurrenceId) ||
            request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
            request.ConditionIds is null || request.ConditionIds.Count > 100 ||
            request.ConditionIds.Any(id => !Id(id)) ||
            request.ConditionIds.Distinct(StringComparer.Ordinal).Count() != request.ConditionIds.Count ||
            (request.Applicable is not null || request.SkillProficiencyGrants is { Count: > 0 } ||
                request.SkillModifierGrants is { Count: > 0 } || request.CompetencyGrants is { Count: > 0 }) &&
                request.ApplicableRecipientOccurrenceId != request.OccurrenceId ||
            request.ApplicableRecipientOccurrenceId is not null &&
                request.ApplicableRecipientOccurrenceId != request.OccurrenceId ||
            request.SkillProficiencyGrants is { Count: > 500 } ||
            request.SkillModifierGrants is { Count: > 500 } ||
            request.CompetencyGrants is { Count: > 500 } ||
            request.SkillDuplicateSelections is { Count: > 500 } ||
            request.VerifiedFunctionalAnatomyIds is { Count: > 100 } ||
            request.VerifiedFunctionalAnatomyIds?.Any(id => !Id(id)) == true)
        {
            Issue("invalid-creature-input", "occurrence", "Exact occurrence, catalog and condition scope required.");
            return Result("invalid");
        }
        JsonElement body, recordPayload;
        if (definitionPreview && originPreview is not null && request.CreatureLevel is not null)
        {
            levelInputs = originPreview;
            body = levelInputs.Profile;
            recordPayload = body; // No source-statblock marker or fabricated catalog identity.
        }
        else
        {
            if (!catalog.TryGetById(request.DefinitionId, out var record) || record?.Category != "monster")
            {
                Issue("native-monster-unavailable", request.DefinitionId, "Monster identity unavailable.");
                return Result("unavailable");
            }
            if (!record.Definition.TryGetProperty("definition", out body) ||
                body.ValueKind != JsonValueKind.Object)
            {
                Issue("source-conversion-required", request.DefinitionId,
                    "Source-shaped facts are preliminary; no reconciled native effective profile is authored.");
                return Result("unsupported");
            }
            if (NativeCreatureLevelProgression.HasProgression(body))
            {
                if (request.CreatureLevel is not int level)
                {
                    Issue("creature-level-required", request.DefinitionId, "An authored native creature level is required.");
                    return Result("unsupported");
                }
                if (!NativeCreatureLevelProgression.TryResolve(catalog, body, level, out levelInputs, out var error))
                {
                    Issue("creature-progression-unresolved", request.DefinitionId, error);
                    return Result("unsupported");
                }
                if (!definitionPreview && !governedNativeProgression && levelInputs!.TypeMemberships is not null)
                {
                    Issue("creature-type-receiving-unavailable", request.DefinitionId,
                        "Set-based Type membership is only verified for definition previews.");
                    return Result("unsupported");
                }
                body = levelInputs!.Profile;
            }
            else if (request.CreatureLevel is not null)
            {
                Issue("creature-progression-not-authored", request.DefinitionId,
                    "A source or static statblock can not be projected at a native creature level.");
                return Result("unsupported");
            }
            recordPayload = record.Definition;
        }
        try
        {
            innate = NativeCreatureStatblockReader.Read(catalog, request.DefinitionId, recordPayload, body, out typeDefaults);
            if (innate is null)
            {
                Issue("source-conversion-required", request.DefinitionId, "No approved ordinary statblock input basis available.");
                return Result("unsupported");
            }
            if (body.TryGetProperty("ac", out _) || body.TryGetProperty("action", out _) ||
                body.TryGetProperty("skill", out _) || body.TryGetProperty("save", out _))
                sourceCombat = NativeCreatureStatblockReader.SourceCombat(body);
        }
        catch (JsonException)
        {
            Issue("invalid-native-creature-profile", request.DefinitionId, "Native profile has invalid or unrecognized fields.");
            return Result("invalid");
        }
        if (foundation is not null)
        {
            innate = NativeCreatureFoundation.Apply(innate, foundation);
            if (innate is null)
            {
                Issue("creature-foundation-unresolved", request.OccurrenceId,
                    "Conflicting or invalid progression-governed foundation contributions.");
                return Result("invalid");
            }
        }
        if (previewSizeOverride is not null)
        {
            if (!definitionPreview || originPreview is not null || levelInputs is null ||
                NativeCombatSize.Index(innate.SizeId) is not int originalSize ||
                NativeCombatSize.Index(previewSizeOverride) is not int selectedSize)
            {
                Issue("invalid-creature-size-preview", request.DefinitionId,
                    "Select a valid size for a native creature progression.");
                return Result("unsupported");
            }

            // Change only geometric Size and the existing size term of defense.
            // Retain any authored offset; no levels, anatomy, dice or speeds are inferred.
            if (innate.DefenseContributions is { } defenseBasis && defenseBasis.TryGetValue("size", out var sizeTerm))
            {
                long updated = (long)sizeTerm + originalSize - selectedSize;
                if (updated is < -1000000 or > 1000000)
                {
                    Issue("invalid-creature-size-defense", request.DefinitionId, "Size defense contribution is out of range.");
                    return Result("unsupported");
                }
                var resized = new Dictionary<string, int>(defenseBasis, StringComparer.Ordinal) { ["size"] = (int)updated };
                innate = innate with { DefenseContributions = resized };
            }
            innate = innate with { SizeId = NativeCombatSize.Id(selectedSize) };
        }
        if (previewImpairedComponent is not null)
        {
            var component = levelInputs?.AdvancedComponents.FirstOrDefault(c => c.Id == previewImpairedComponent);
            if (!definitionPreview || !includeAdvanced || component is null ||
                innate.MovementSpeeds?.TryGetValue(component.MovementMode, out int speed) != true)
            {
                Issue("creature-component-preview-unavailable", request.DefinitionId,
                    "The requested component is not available for impairment in this Advanced definition preview.");
                return Result("unsupported");
            }
            capabilityRules = [new(new(NativeCreatureCapabilityKind.Movement, component.MovementMode, true,
                MovementSpeed: checked((int)((long)speed * component.ImpairedSpeedPercent / 100))),
                ["preview-component:" + component.Id])];
        }
        IReadOnlyDictionary<string, int>? capabilitySpeeds = null;
        if (capabilityRules is { Count: > 0 })
        {
            innate = NativeCreatureCapabilities.Prepare(innate, capabilityRules, out capabilitySpeeds);
            if (innate is null)
            {
                Issue("creature-capability-composition-unresolved", request.OccurrenceId,
                    "Conflicting or unsupported typed capability effectiveness.");
                return Result("invalid");
            }
        }
        var ordinaryLayers = new[] { request.Permanent, request.Applicable, request.Equipment, request.Temporary }
            .OfType<NativeCreatureStatisticInputs>().ToArray();
        var materialized = (request.PermanentOccurrences ?? []).Concat(request.TemporaryOccurrences ?? []).ToArray();
        recipientLayers ??= [];
        var recipientKeys = recipientLayers.SelectMany(l => l.SourceOccurrenceKeys ?? []).ToArray();
        if (materialized.Length > 500 ||
            materialized.Any(l => l is null || l.SourceOccurrenceKeys is not { Count: 1 } keys || !Id(keys[0])) ||
            materialized.Select(l => l.SourceOccurrenceKeys![0]).Distinct(StringComparer.Ordinal).Count() != materialized.Length ||
            materialized.Select(l => l.SourceOccurrenceKeys![0]).Intersect(
                ordinaryLayers.SelectMany(l => l.SourceOccurrenceKeys ?? []), StringComparer.Ordinal).Any() ||
            recipientLayers.Count > 500 || recipientKeys.Distinct(StringComparer.Ordinal).Count() != recipientKeys.Length ||
            ordinaryLayers.SelectMany(l => l.SourceOccurrenceKeys ?? []).Intersect(recipientKeys, StringComparer.Ordinal).Any() ||
            materialized.Any(l => recipientLayers.Any(r => (r.SourceOccurrenceKeys ?? []).Contains(l.SourceOccurrenceKeys![0],
                StringComparer.Ordinal) && !Equivalent(l, r))))
        {
            Issue("duplicate-creature-recipient-statistic", request.OccurrenceId,
                "Recipient statistic contributions must apply once with exact independent occurrence evidence.");
            return Result("invalid");
        }
        var layers = ordinaryLayers.Concat(materialized).Concat(recipientLayers.Where(r =>
            !materialized.Any(m => Equivalent(m, r)))).Concat(capabilitySpeeds is null
                ? Array.Empty<NativeCreatureStatisticInputs>() : [new(MovementSpeeds: capabilitySpeeds)]).ToArray();
        static bool DefenseMap(IReadOnlyDictionary<string, int>? map) => map is null ||
            map.Count <= 20 && map.All(p => p.Key != "dexterity" &&
                NativeDefenses.IsRecognizedContribution(p.Key) && p.Value is >= -1000000 and <= 1000000);
        if (innate is null || !BoundedMap(innate.AbilityScores, Abilities, 0, 1000) ||
            !BoundedMap(innate.MovementSpeeds, Modes, 0, 1000000) ||
            !DefenseMap(innate.DefenseContributions) ||
            innate.SizeId is not null && NativeCombatSize.Index(innate.SizeId) is null ||
            innate.CreatureTypeId is { } typeId && (!catalog.TryGetById(typeId, out var type) || type?.Category != "creatureType") ||
            innate.ChallengeRating is < 0 or > 1000000 ||
            innate.Senses is { } senses && (senses.Count > 100 ||
                senses.Any(p => !Id(p.Key) || p.Value is < 0 or > 1000000)) ||
            layers.Any(layer => !BoundedMap(layer.AbilityAdditions, Abilities, -1000, 1000) ||
                !BoundedMap(layer.AbilityMinimums, Abilities, 0, 1000) ||
                !BoundedMap(layer.DerivedAbilityScores, Abilities, 0, 1000) ||
                !BoundedMap(layer.MovementSpeeds, Modes, 0, 1000000) ||
                !DefenseMap(layer.DefenseContributions) ||
                layer.AdditionalHitPoints is < -1000000 or > 1000000 ||
                layer.BaseAttackBonus is < 0 or > 1000000 ||
                layer.ProficiencyBonus is < 0 or > 1000000 ||
                layer.AdditionalHitDice is { Count: > 100 } ||
                layer.SourceOccurrenceKeys is { Count: > 500 } ||
                layer.SourceOccurrenceKeys?.Any(key => !Id(key)) == true))
        {
            innate = null;
            Issue("invalid-creature-stat-input", request.DefinitionId, "Invalid typed native statistical input.");
            return Result("invalid");
        }

        sourceKeys.AddRange(layers.SelectMany(l => l.SourceOccurrenceKeys ?? [])
            .Concat((request.SkillProficiencyGrants ?? []).Where(g => g is not null).Select(g => g.OccurrenceId))
            .Concat((request.SkillModifierGrants ?? []).Where(g => g is not null).Select(g => g.OccurrenceId))
            .Concat((request.CompetencyGrants ?? []).Where(g => g is not null).Select(g => g.OccurrenceId))
            .Where(Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

        var conditionAbilityEffects = NativeConditionEffects.AbilityScoreAdjustments(catalog, request.ConditionIds);
        var appliedConditionAbilities = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ability in Abilities)
        {
            var key = "ability." + ability;
            int? basis = innate.AbilityScores?.TryGetValue(ability, out var innateScore) == true ? innateScore : null;
            if (NativeStatisticArithmetic.ComposeAbilityScore(basis, ability, layers) is not int score)
            {
                Unknown(key + ".score", "Ability basis, replacement composition or effective range unresolved.");
                Unknown(key + ".modifier", "Effective ability score unresolved.");
                continue;
            }
            if (conditionAbilityEffects.TryGetValue(ability, out var conditionAdjustment))
            {
                if (conditionAdjustment.Apply(score) is not int adjusted)
                {
                    Unknown(key + ".score", "Effective ability score is out of range.");
                    Unknown(key + ".modifier", "Effective ability score is out of range.");
                    continue;
                }
                score = adjusted;
                appliedConditionAbilities.Add(ability);
            }
            values[key + ".score"] = new("resolved", score);
            values[key + ".modifier"] = new("resolved", NativeStatisticArithmetic.AbilityModifier(score));
        }
        int? Number(string key) => values.GetValueOrDefault(key) is
            { Status: "resolved", Value: int number } ? number : null;
        int? Mod(string ability) => Number("ability." + ability + ".modifier");
        if (body.TryGetProperty("initiative", out var sourceInitiative))
        {
            if (sourceInitiative.ValueKind == JsonValueKind.Number && sourceInitiative.TryGetInt32(out var explicitBonus) ||
                sourceInitiative.ValueKind == JsonValueKind.Object &&
                sourceInitiative.TryGetProperty("bonus", out var bonus) && bonus.ValueKind == JsonValueKind.Number &&
                bonus.TryGetInt32(out explicitBonus))
                // An aggregate source total is not a derived current value
                // if the effective Dexterity differs or other inputs change.
                if (layers.Length == 0 && request.ConditionIds.Count == 0 &&
                    (foundation is null || foundation.Establishment == NativeCreatureFoundationEstablishment.Ordinary))
                    values["initiative"] = new("resolved", explicitBonus);
                else Unknown("initiative", "Explicit source initiative requires current typed contributions.");
            else Unknown("initiative", "Declared source initiative progression unresolved.");
        }
        else if (Mod("dexterity") is int initiative) values["initiative"] = new("resolved", initiative);
        else Unknown("initiative", "Dexterity unresolved.");
        void Progression(string key, int? basis, IEnumerable<int?> replacements)
        {
            var value = NativeStatisticArithmetic.ComposeReplacement(basis, replacements);
            if (value is >= 0 and <= 1000000)
                values[key] = new("resolved", value);
            else Unknown(key, "Native contribution is absent, invalid or has conflicting resolved replacements.");
        }
        Progression("proficiency.bonus", innate.ProficiencyBonus, layers.Select(l => l.ProficiencyBonus));
        Progression("combat.base-attack-bonus", innate.BaseAttackBonus, layers.Select(l => l.BaseAttackBonus));

        // Do not sum unclassified/overlapping defense entries. Their owning
        // system must first establish a legal combined contribution.
        if (innate.DefenseContributions is not null && Mod("dexterity") is int dex)
        {
            defense = NativeStatisticArithmetic.ComposeDefenseContributions(innate.DefenseContributions, layers);
            if (defense is not null)
            {
                defense.Add("dexterity", dex);
                values["ac.base"] = new("resolved", NativeDefenses.EvaluateBase(defense));
                foreach (var (kind, name) in new[] { (NativeDefenseProfile.Normal, "normal"),
                    (NativeDefenseProfile.Touch, "touch"), (NativeDefenseProfile.FlatFooted, "flat-footed"),
                    (NativeDefenseProfile.TouchFlatFooted, "touch-flat-footed") })
                {
                    var result = NativeConditionEffects.ArmorClass(catalog, request.ConditionIds, kind, defense);
                    values["ac." + name] = result.Result;
                    issues.AddRange(result.Issues);
                }
            }
        }
        if (defense is null)
            foreach (var name in new[] { "base", "normal", "touch", "flat-footed", "touch-flat-footed" })
                Unknown("ac." + name, "Complete typed defense contributions or stacking resolution required.");

        if (innate.MovementSpeeds is null) Issue("movement-unresolved", "movement", "No native movement modes authored.");
        else
        {
            // Replacement speeds are already resolved by the owning system;
            // independent conflicting replacements have no default precedence.
            var modes = innate.MovementSpeeds.Keys.Concat(layers.SelectMany(l =>
                l.MovementSpeeds?.Keys ?? Enumerable.Empty<string>())).Distinct(StringComparer.Ordinal);
            foreach (var mode in modes)
            {
                var key = "movement." + mode;
                var replacements = layers.Where(l => l.MovementSpeeds?.ContainsKey(mode) == true)
                    .Select(l => (int?)l.MovementSpeeds![mode]);
                int? basis = innate.MovementSpeeds.TryGetValue(mode, out var nativeSpeed) ? nativeSpeed : null;
                if (NativeStatisticArithmetic.ComposeReplacement(basis, replacements) is not int speed)
                { Unknown(key, "Conflicting or missing resolved base speeds."); continue; }
                values[key + ".base"] = new("resolved", speed);
                var factors = NativeConditionEffects.MovementSpeedFactors(catalog, request.ConditionIds, null, null);
                if (factors.Status != "resolved")
                    Unknown(key, factors.Reason ?? "Condition Speed effects unresolved.");
                else
                {
                    var adjusted = factors.HardZero ? 0m : speed * factors.Multiplier;
                    values[key] = adjusted % 1 == 0
                        ? new("resolved", (int)adjusted)
                        : new("resolved", ExactValue: adjusted);
                }
            }
        }

        foreach (var ability in Abilities)
        {
            var key = "save." + ability;
            if (innate.ProficientSaves is null || innate.ProficientSaves.Any(s => !Abilities.Contains(s)) ||
                Mod(ability) is not int modifier ||
                innate.ProficientSaves.Contains(ability) && Number("proficiency.bonus") is null)
                Unknown(key, "Native save proficiency or ability unresolved.");
            else if (NativeStatisticArithmetic.TrainingTotal(modifier,
                innate.ProficientSaves.Contains(ability) ? Number("proficiency.bonus")!.Value : 0, 0) is int total)
            {
                values[key] = new("resolved", total);
                saveBases[ability] = new(ability, modifier, 0,
                    Proficient: innate.ProficientSaves.Contains(ability), ProgressionPolicyId: "owner-projected",
                    ProjectedProficiency: new(request.OccurrenceId,Number("proficiency.bonus")));
            }
            else Unknown(key, "Saving throw total exceeds the transport range.");
        }
        foreach (var (save, ability) in new[] { ("fortitude", "constitution"), ("reflex", "dexterity"), ("will", "wisdom") })
        {
            var key = "save." + save;
            if (innate.BaseSaves?.TryGetValue(save, out var bonus) != true ||
                bonus is < 0 or > 1000000 || Mod(ability) is not int modifier)
                Unknown(key, "Explicit native base save contribution required.");
            else if (NativeStatisticArithmetic.TrainingTotal(modifier, bonus, 0) is int total)
            {
                values[key] = new("resolved", total);
                saveBases[save] = new(ability,modifier,0,ExtendedSaveModifier:bonus);
            }
            else Unknown(key, "Saving throw total exceeds the transport range.");
        }

        void Training(string category, IReadOnlyDictionary<string, NativeSkillTraining>? training)
        {
            if (training is null) { Issue("training-unresolved", category, "Native training coverage unknown."); return; }
            foreach (var (id, state) in training)
            {
                if (state is null || state.Ranks < 0 ||
                    !catalog.TryGetById(id, out var entry) || entry?.Category != category)
                { Unknown(id + ".total", "Unknown or invalid native training input."); continue; }
                bool skill = category == "skill";
                if (skill && entry.Definition.TryGetProperty("childSkills", out _))
                { Unknown(id + ".total", "Composite training requires shared child composition."); continue; }
                int level = skill ? 0 : NativeCompetencyRankNames.CapEffectiveLevel(state.Ranks);
                if (!skill) values[id + ".level"] = new("resolved", level,
                    LevelName: NativeCompetencyRankNames.ForRank(level),
                    MaximumLevel: NativeCompetencyRankNames.MaximumLevel);
                else values[id + ".proficient"] = new("resolved", state.Proficient ? 1 : 0);
                var ability = state.Ability;
                if (skill && ability is null && entry.Definition.TryGetProperty("defaultAbility", out var defaultAbility) &&
                    defaultAbility.ValueKind == JsonValueKind.String) ability = defaultAbility.GetString();
                int? contribution = skill ? NativeSkillProficiencyContribution.Evaluate(
                    Number("proficiency.bonus"), state.Proficient, false, false) : level;
                if (ability is null || Mod(ability) is not int mod || contribution is not int amount ||
                    NativeStatisticArithmetic.TrainingTotal(mod, amount, state.MiscModifier) is not int total)
                    Unknown(id + ".total", "Governing ability, proficiency or check total unresolved.");
                else values[id + ".total"] = new("resolved", total);
            }
        }
        // Use existing training grant records and composers; the recipient
        // binder supplies only already applicable occurrences for this creature.
        var skills = innate.Skills is null ? null :
            new Dictionary<string, NativeSkillTraining>(innate.Skills, StringComparer.Ordinal);
        var competencies = innate.Competencies is null ? null :
            new Dictionary<string, NativeSkillTraining>(innate.Competencies, StringComparer.Ordinal);
        bool skillsComplete = skills is not null;
        bool competenciesComplete = competencies is not null;
        var skillGrants = request.SkillProficiencyGrants ?? [];
        if (skills is not null && (skillGrants.Count != 0 || request.SkillDuplicateSelections is { Count: > 0 }))
        {
            var innateGrants = skills.Where(p => p.Value is { Proficient: true })
                .Select(p => new NativeCharacterSkillProficiencyGrant(request.DefinitionId,
                    "innate:" + request.OccurrenceId.Length + ":" + request.OccurrenceId + ":" + p.Key, p.Key));
            var composition = NativeCharacterTrainingComposer.ComposeSkillProficiencies(catalog,
                innateGrants.Concat(skillGrants).ToArray(),
                request.SkillDuplicateSelections ?? new Dictionary<string, string>());
            issues.AddRange(composition.Issues);
            if (composition.Status != "resolved")
            {
                skillsComplete = false;
                Issue("skill-grant-composition-unresolved", "skills",
                    "Native proficiency occurrences or duplicate choices remain unresolved.");
            }
            else
            {
                var replacements = composition.Replacements.ToDictionary(r => r.OccurrenceId,
                    r => r.ReplacementSkillId, StringComparer.Ordinal);
                foreach (var grant in composition.Grants)
                {
                    var target = replacements.GetValueOrDefault(grant.OccurrenceId) ?? grant.SkillId;
                    skills[target] = (skills.GetValueOrDefault(target) ?? new()) with { Proficient = true };
                }
            }
        }
        var unresolvedSkills = new HashSet<string>(StringComparer.Ordinal);
        if (skillsComplete && request.SkillModifierGrants is { Count: > 0 } modifiers)
        {
            // Existing character policy: one fixed grant may supplement the
            // base modifier; multiple distinct grants require a stacking rule.
            if (modifiers.Any(g => g is null || !Id(g.OccurrenceId) || !Id(g.SourceId) || !Id(g.SkillId)))
            {
                skillsComplete = false;
                Issue("invalid-skill-modifier-grant", "skills", "Exact source, occurrence and Skill identity required.");
            }
            else
            {
                var duplicate = NativeStatisticArithmetic.DuplicateSkillModifierOccurrences(modifiers);
                foreach (var group in modifiers.GroupBy(g => g.SkillId, StringComparer.Ordinal))
                {
                    var id = group.Key;
                    var baseline = skills!.GetValueOrDefault(id) ?? new();
                    var composition = NativeStatisticArithmetic.ComposeFixedSkillModifier(baseline.MiscModifier, group, duplicate, 1000000);
                    if (!catalog.TryGetById(id, out var skill) || skill?.Category != "skill" ||
                        composition.Value is not int amount)
                    {
                        unresolvedSkills.Add(id);
                        Issue("skill-modifier-composition-unresolved", id, "Invalid, duplicate or overlapping fixed modifier.");
                        continue;
                    }
                    skills[id] = baseline with { MiscModifier = amount };
                }
            }
        }
        if (competencies is not null && request.CompetencyGrants is { Count: > 0 } competencyGrants)
        {
            var combined = NativeCompetencyTraining.CombineValidated(catalog, competencyGrants);
            issues.AddRange(combined.Issues);
            if (combined.Status != "resolved") competenciesComplete = false;
            else foreach (var (id, grant) in combined.Training)
            {
                var baseline = competencies.GetValueOrDefault(id) ?? new();
                if (baseline.Ranks < 0 || (long)baseline.Ranks + grant.Ranks > 1000000)
                { competenciesComplete = false; break; }
                competencies[id] = baseline with { Ranks = baseline.Ranks + grant.Ranks, Proficient = false };
            }
        }
        Training("skill", skillsComplete ? skills : null);
        foreach (var id in unresolvedSkills) Unknown(id + ".total", "Skill modifier composition unresolved.");
        Training("competency", competenciesComplete ? competencies : null);

        var pools = innate.HitDice?.Concat(layers.SelectMany(l => l.AdditionalHitDice ?? [])).ToArray();
        if (pools is { Length: > 0 } &&
            NativeHitDieEntitlements.ProjectIndividualPools(request.OccurrenceId, pools) is { Status: "resolved" } individualPools)
        {
            dice.AddRange(individualPools.Pools);
            int count = dice.Sum(p => p.Maximum);
            values["hit-dice.maximum"] = new("resolved", count);
            int constitutionDice = pools.Where(p => !p.ExcludeConstitution).Sum(p => p.Count);
            if ((constitutionDice == 0 ? 0 : Mod("constitution")) is int constitution &&
                NativeStatisticArithmetic.MaximumHitPoints(pools.Select(p => p.BaseTotal),
                    constitution, constitutionDice, layers.Sum(l => l.AdditionalHitPoints)) is int maximum && maximum is >= 1 and <= 1000000)
                values["hit-points.maximum"] = new("resolved", maximum);
            else Unknown("hit-points.maximum", "Native HP gains, Constitution or valid health maximum unresolved.");
        }
        else
        {
            Unknown("hit-dice.maximum", "Native Hit Die entitlements and recorded base gains required.");
            Unknown("hit-points.maximum", "Native HP gains unavailable.");
        }

        if (innate.Resources is null)
            Issue("resource-entitlements-unresolved", "resources", "Innate resource coverage is unknown.");
        else
        {
            var all = innate.Resources.Concat(layers.SelectMany(l => l.Resources ?? [])).ToArray();
            if (all.Length <= 100 && all.All(r => r is not null && Id(r.Id) && r.Current is null &&
                r.Maximum is >= 0 and <= 1000000 && r.Recovery is "long-rest" or "short-or-long-rest" or "unsupported") &&
                all.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == all.Length)
                resources.AddRange(all);
            else Issue("resource-entitlements-unresolved", "resources", "Invalid or overlapping resource entitlements; no balance inferred.");
        }
        if (request.EquipmentQualifications is { } qualifications &&
            qualifications.RulesetId == catalog.RulesetId && qualifications.Fingerprint == catalog.Fingerprint &&
            qualifications.Status == "resolved") equipment = qualifications;
        else Issue("equipment-qualification-unresolved", "equipment", "Verified native qualification coverage required.");

        NativeConditionEffects.WithholdUnsupportedCharacterValues(catalog, request.ConditionIds, values, issues,
            appliedConditionAbilities);
        foreach (var save in saveBases.Keys.Where(save=>Number("save."+save) is null ||
            Mod(saveBases[save].GoverningAbility) is null).ToArray()) saveBases.Remove(save);
        if (Number("ac.normal") is null || Mod("dexterity") is null) defense = null;
        var attackAdjustment = NativeConditionEffects.OrdinaryAttackAdjustment(catalog, request.ConditionIds);
        issues.AddRange(attackAdjustment.Issues);
        if (innate.NaturalAttacks is null) Issue("attack-capabilities-unresolved", "attacks", "No native attack profiles authored.");
        else if (innate.NaturalAttacks.Count > 100 ||
            innate.NaturalAttacks.Any(a => a is null || !Id(a.Id) || !Id(a.FunctionalAnatomyId) ||
                a.Delivery is not ("melee" or "ranged") || !Abilities.Contains(a.GoverningAbility)) ||
            innate.NaturalAttacks.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != innate.NaturalAttacks.Count)
            Issue("attack-capabilities-unresolved", "attacks", "Invalid authored attack profile.");
        else foreach (var attack in innate.NaturalAttacks)
        {
            // A new statblock preview has no individual state. Only the definition
            // can supply its ordinary functions; real occurrences still need the
            // existing independently verified function evidence.
            var anatomy = definitionPreview ? levelInputs?.FunctionalAnatomy : request.VerifiedFunctionalAnatomyIds;
            if (anatomy?.Contains(attack.FunctionalAnatomyId, StringComparer.Ordinal) != true ||
                Number("combat.base-attack-bonus") is not int bab || Number("proficiency.bonus") is not int pm ||
                Mod(attack.GoverningAbility) is not int mod ||
                attackAdjustment.Result is not { Status: "resolved", Value: int adjustment })
            {
                Issue("attack-accuracy-unresolved", attack.Id, "Functional anatomy or native accuracy inputs unavailable.");
                continue;
            }
            // A malformed authored damage profile must not silently become
            // an accuracy-only profile with unrelated caller-selected dice.
            NativeResolvedCreatureNaturalAttack? resolvedProfile = null;
            if (attack.DamageProfile is { } damage)
            {
                if (damage.DamageDice is not { Count: > 0 } || !NativeContextualAttackProfiles.ValidDamageDice(damage.DamageDice) ||
                    !NativeContextualAttackProfiles.ValidDeliveryRanges(attack.Delivery, damage.ReachFeet,
                        damage.NormalRangeFeet, damage.MaximumRangeFeet) ||
                    damage.GoverningAbilityDamageGroupIndex is int index && (index < 0 || index >= damage.DamageDice.Count))
                {
                    Issue("attack-damage-profile-unresolved", attack.Id, "Invalid explicitly authored natural damage or reach/range.");
                    continue;
                }
                var groups = damage.DamageDice.ToArray();
                if (damage.GoverningAbilityDamageGroupIndex is int group)
                {
                    long combined = (long)groups[group].StaticModifier + mod;
                    if (combined is < int.MinValue or > int.MaxValue)
                    {
                        Issue("attack-damage-profile-unresolved", attack.Id, "Native damage modifier exceeds the transport range.");
                        continue;
                    }
                    groups[group] = groups[group] with { StaticModifier = (int)combined };
                }
                resolvedProfile = new(attack.Id, attack.Delivery, attack.GoverningAbility, attack.FunctionalAnatomyId,
                    Array.AsReadOnly(groups), damage.ReachFeet, damage.NormalRangeFeet, damage.MaximumRangeFeet);
            }
            var accuracy = NativeCombatAttackModifiers.ResolveProjectedProgression(bab, pm,
                NativeCombatAttackSourceKind.Natural, NativeCombatWeaponQualification.Unknown, mod, adjustment, 0);
            if (accuracy is not { Status: "resolved", AttackBonus: int total, TrainingContribution: int contribution })
            { Issue("attack-accuracy-unresolved", attack.Id, "Native accuracy calculation unresolved."); continue; }
            var mode = NativeConditionEffects.RollMode(catalog, request.ConditionIds,
                new("attack-roll", "attacks-by-affected-creature", attack.GoverningAbility));
            attacks.Add(new(attack.Id, attack.Delivery, attack.GoverningAbility, total, bab, pm,
                contribution, mod, 0, adjustment,
                mode.Status == "resolved" ? mode.Mode?.ToString().ToLowerInvariant() : null,
                mode.Status == "resolved" ? null : "Contextual roll mode unresolved."));
            if (resolvedProfile is not null) attackProfiles.Add(resolvedProfile);
            else Issue("attack-damage-profile-unresolved", attack.Id, "No native damage and reach/range profile authored.");
        }
        if (innate.Senses is null) Issue("senses-unresolved", "senses", "No native sensory facts authored.");
        Issue("creature-capability-coverage-partial", request.DefinitionId,
            "Any unresolved damage profiles, inherited traits, resistance/immunity, activity grants, equipment effects, magic and other unconverted capabilities require their native owners.");
        if (innate.DamageDefenses is not null && !NativeCreatureDamageDefenses.Valid(innate.DamageDefenses))
        {
            Issue("creature-damage-defense-unresolved", request.DefinitionId, "Malformed native damage defense declaration.");
            return Result("invalid");
        }
        if (innate.InnateSpells is not null && !NativeCreatureInnateSpells.Valid(innate.InnateSpells))
        {
            Issue("creature-spell-access-unresolved", request.DefinitionId, "Malformed native innate spell declaration.");
            return Result("invalid");
        }
        var effectiveResult = Result("partial") with
        {
            RecipientSpellAccess = NativeCreatureInnateSpells.Project(catalog, request, innate.InnateSpells)
        };
        var complete = NativeCreatureCapabilities.CompleteCategories(body, innate);
        var gated = capabilityRules is { Count: > 0 }
            ? NativeCreatureCapabilities.Apply(innate, effectiveResult, capabilityRules, complete)
            : effectiveResult;
        if (gated is null) return Result("invalid");
        var withRiders = NativeCreatureAttackDamageRiders.Compose(innate, gated, complete, capabilityRules ?? []);
        if (withRiders is null)
        {
            Issue("creature-attack-rider-unresolved", request.DefinitionId, "Malformed or conflicting native originating attack rider.");
            return Result("invalid");
        }
        var withConditions = NativeCreatureConditionRiders.Compose(catalog, innate, withRiders, complete, capabilityRules ?? []);
        if (withConditions is null)
        {
            Issue("creature-condition-rider-unresolved", request.DefinitionId, "Malformed or conflicting native condition rider.");
            return Result("invalid");
        }
        var withRegeneration = NativeCreatureRegeneration.Compose(innate, withConditions, complete, capabilityRules ?? []);
        if (withRegeneration is null)
        {
            Issue("creature-regeneration-unresolved", request.DefinitionId, "Malformed or conflicting native regeneration.");
            return Result("invalid");
        }
        return withRegeneration with
        {
            CapabilityFacts = NativeCreatureCapabilities.Facts(innate, withRegeneration, complete)
        };
    }
}
