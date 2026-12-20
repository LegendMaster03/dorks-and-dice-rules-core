using System.Collections.Frozen;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// Read-only, native-first character kernel. Holds an immutable catalog snapshot;
/// each request uses only indexed lookups. Unsupported mechanics are never guessed.
/// </summary>
public sealed class NativeCharacterProjector(NativeCatalogSnapshot catalog)
{
    private static readonly string[] AbilityKeys =
        ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];
    private static readonly Dictionary<string, string> ExtendedSaves = new(StringComparer.Ordinal)
    {
        ["fortitude"] = "constitution", ["reflex"] = "dexterity", ["will"] = "wisdom"
    };

    public NativeCharacterProjection Project(NativeCharacterRequest request, CancellationToken ct = default) =>
        ProjectWithVerifiedExpertise(request, null, ct);

    // Only the host-authorized binding supplies acquisition-time Expertise choices.
    // Ordinary projection exposes outstanding choices but cannot acquire them.
    internal NativeCharacterProjection ProjectWithVerifiedExpertise(NativeCharacterRequest request,
        IReadOnlyDictionary<string, string>? expertiseSelections, CancellationToken ct = default) =>
        ProjectCore(request, expertiseSelections, null, ct);

    // Complete owner-verified equipment composition is intentionally separate
    // from the ordinary request, which contains only inventory flags.
    internal NativeCharacterArmorBindingResult ProjectWithVerifiedArmor(
        NativeCharacterRequest request, NativeVerifiedArmorState state,
        IReadOnlyDictionary<string, string>? expertiseSelections = null, CancellationToken ct = default)
    {
        var resolved = NativeArmorEffectReceiving.ResolveCharacter(catalog, request, state);
        if (resolved.Status != "resolved") return resolved;
        var projected = ProjectCore(request with { ArmorPreview = null, ShieldPreview = null }, expertiseSelections, resolved.Effects, ct);
        return resolved with { Status = projected.Status == "invalid" ? "invalid" : "resolved", Character = projected };
    }

    /// <summary>Project independent personal grants from receipt-restored
    /// owner evidence. This is a read-only composition boundary, not a public
    /// entitlement or mutation API. The established host has independently
    /// verified the full earned decision history; this method rechecks its
    /// scope and canonical definitions. Relationship-dependent contributions
    /// require the separate complete roster binding.</summary>
    public NativeCharacterProjection? ProjectWithRestoredRecipients(NativeCharacterRequest primary,
        Guid characterId, long characterRevision,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified,
        CancellationToken ct = default, Guid? pendingClassOccurrenceId = null,
        NativeRestoredRecipientFeats? restoredFeats = null)
    {
        if (NativeRecipientFeatAcquisition.Combine(catalog, characterId, characterRevision, verified, restoredFeats)
            is not { } all) return null;
        // A prospective advance may include exactly one new level beyond the
        // restored track. Prior grants remain active; the pending level's
        // candidate acquisitions are never admitted as restored evidence.
        var pending = pendingClassOccurrenceId?.ToString("D");
        if (primary.Advancements is null ||
            pending is not null && primary.Advancements.Count(a => a is not null && a.OccurrenceId == pending) != 1 ||
            verified.Any(v => !primary.Advancements.Any(a => a is not null &&
                a.ClassId == v.ClassId && a.OccurrenceId == v.ClassOccurrenceId &&
                a.Level == v.ClassLevel + (a.OccurrenceId == pending ? 1 : 0))) ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, characterId, characterRevision, all)
                is not { } acquired)
            return null;
        var ownerId = characterId.ToString("D");
        var projection = ProjectWithRecipientGrants(primary, ownerId,
            NativeCompanionRecipientBinding.ResolveIndependentCharacter(ownerId, acquired), ct: ct,
            usesGeneralFeatProgression: restoredFeats?.UsesGeneralFeatProgression == true);
        if (projection.Status == "invalid") return projection;
        var expected = (projection.RecipientFeatureAcquisitions ?? []).Where(a => verified.Any(v =>
            a.Identity.SourceId == v.ClassId && a.Identity.ClassOccurrenceId == v.ClassOccurrenceId &&
            a.Identity.AcquisitionLevel <= v.ClassLevel &&
            (a.Identity.DecisionAcquisitionLevel is null || a.Identity.DecisionAcquisitionLevel <= v.ClassLevel)))
            .Select(a => a.Identity).ToHashSet();
        if (!expected.SetEquals(acquired.Where(a => a.Identity.NonClass is null).Select(a => a.Identity)))
            return null;
        // Non-class acquisitions have no candidate class level and must
        // never become class-history decisions. Present actual restored
        // provenance alongside the existing class acquisition candidates.
        var nonClass = acquired.Where(a => a.Identity.NonClass is not null).ToArray();
        return nonClass.Length == 0 ? projection : projection with {
            RecipientFeatureAcquisitions = (projection.RecipientFeatureAcquisitions ?? []).Concat(nonClass).ToArray()
        };
    }

    // Only an existing owner-verified recipient binding reaches this overload.
    // The ordinary request remains a base/owner-composed input, not a grant API.
    internal NativeCharacterProjection ProjectWithRecipientGrants(NativeCharacterRequest primary,
        string ownerId, NativeRecipientGrantResolution resolved,
        IReadOnlyDictionary<string, string>? expertiseSelections = null, CancellationToken ct = default,
        bool usesGeneralFeatProgression = false)
    {
        var projected = ProjectCore(NativeCompanionRecipientBinding.ApplyCharacterTraining(primary, ownerId, resolved),
            expertiseSelections, null, ct, resolved.Contributions.Where(g => g.Recipient == "character" &&
                g.RecipientOccurrenceId == ownerId).Select(g => g.Statistics())
                .OfType<NativeCreatureStatisticInputs>().ToArray(), ownerId, usesGeneralFeatProgression,
            NativeCombatFeatBonuses.Read(resolved, ownerId));
        return projected.Status != "invalid" &&
            projected.Values.GetValueOrDefault("advancement.total-level")?.Status == "resolved"
            ? projected with { RecipientSpellAccess = resolved.SpellAccess(catalog, "character", ownerId) }
            : projected;
    }

    private NativeCharacterProjection ProjectCore(NativeCharacterRequest request,
        IReadOnlyDictionary<string, string>? expertiseSelections,
        NativeOrdinaryArmorEffectProfile? armorEffects, CancellationToken ct,
        IReadOnlyList<NativeCreatureStatisticInputs>? recipientLayers = null, string? recipientOwnerId = null,
        bool usesGeneralFeatProgression = false, NativeCombatFeatBonuses? combatFeat = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        var values = new SortedDictionary<string, NativeNumeric>(StringComparer.Ordinal);
        var issues = new List<NativeIssue>();
        var granted = new SortedSet<string>(StringComparer.Ordinal);
        var progressionGrants = new Dictionary<string, (string ClassId, string OccurrenceId, int Level)>(StringComparer.Ordinal);
        var recipientAcquisitions = new List<NativeRecipientFeatureAcquisition>();
        var recipientIdentities = new HashSet<NativeFeatureAcquisitionIdentity>();
        var required = new SortedSet<string>(StringComparer.Ordinal);
        var resources = new List<NativeResource>();
        var classOptionGroups = new List<NativeClassOptionGroup>();
        var classDecisionTracks = new List<NativeClassDecisionTrack>();
        IReadOnlyList<NativeAbilityImprovementChoice>? improvementChoices = null;
        IReadOnlyList<NativeClassSkillChoice>? classSkillChoices = null;
        IReadOnlyList<NativeSkillDuplicateSelection>? skillDuplicateChoices = null;
        IReadOnlyList<NativeCharacterSkillProficiencyGrant>? effectiveSkillGrants = null;
        IReadOnlyList<NativeSkillExpertiseChoice>? expertiseChoices = null;
        var expertSkills = new HashSet<string>(StringComparer.Ordinal);
        var jackOfAllTrades = false;
        NativeArmorPreviewResult? armorPreview = null;
        NativeShieldPreviewResult? shieldPreview = null;
        IReadOnlyList<string> conditionIds = request.ConditionIds ?? [];
        recipientLayers ??= [];
        var recipientPools = recipientLayers.SelectMany(l => l.AdditionalHitDice ?? []).ToArray();
        var recipientResources = recipientLayers.SelectMany(l => l.Resources ?? []).ToArray();
        var individualDice = NativeHitDieEntitlements.ProjectIndividualPools(recipientOwnerId ?? "no-recipient", recipientPools);
        int? effectiveWalkBasis = null;
        void Issue(string code, string path, string detail) => issues.Add(new(code, path, detail));

        if (!string.Equals(request.RulesetId, catalog.RulesetId, StringComparison.Ordinal) ||
            !string.Equals(request.Fingerprint, catalog.Fingerprint, StringComparison.Ordinal))
        {
            Issue("ruleset-version-mismatch", "ruleset", "The requested native version is not the loaded snapshot.");
            return Finish("invalid");
        }
        if (request.AbilityScores is null || request.Advancements is null)
        {
            Issue("invalid-input", "character", "AbilityScores and Advancements are required.");
            return Finish("invalid");
        }
        // These are transport/arithmetic limits, not gameplay maximums. Prevent
        // untrusted input from overflowing checked totals or exhausting work.
        const int maxMagnitude = 1_000_000;
        if (request.Advancements.Count > 100 || request.SelectedOptions?.Count > 200 ||
            request.AbilityScores.Count > 20 || request.Skills?.Count > 500 ||
            request.Competencies?.Count > 500 || request.DefenseContributions?.Count > 20 ||
            request.ConditionIds?.Count > 64 || request.HitPointGains?.Count > 1000 ||
            request.CurrentResources?.Count > 200 || request.AbilityImprovements?.Count > 100 ||
            request.ClassSkillSelections?.Count > 100 || request.SuppressedSkillProficiencies?.Count > 500 ||
            request.EarnedSkillProficiencies?.Count > 500 || request.SkillDuplicateSelections?.Count > 500 ||
            request.EarnedCompetencyTraining?.Count > 500 ||
            request.EarnedSkillModifiers?.Count > 500 ||
            request.EarnedSkillModifiers?.Any(grant => grant is null ||
                string.IsNullOrWhiteSpace(grant.SourceId) || grant.SourceId.Length > 240 ||
                string.IsNullOrWhiteSpace(grant.OccurrenceId) || grant.OccurrenceId.Length > 500 ||
                string.IsNullOrWhiteSpace(grant.SkillId) || grant.SkillId.Length > 160 ||
                grant.Amount is <= 0 or > maxMagnitude) == true ||
            request.SkillDuplicateSelections?.Any(pair => pair.Key.Length > 160 || pair.Value is null || pair.Value.Length > 160) == true ||
            request.ClassSkillSelections?.Any(pair => pair.Key.Length > 160 || pair.Value is null || pair.Value.Length > 160) == true ||
            request.SuppressedSkillProficiencies?.Any(id => id is null || id.Length > 160) == true ||
            request.AbilityImprovements?.Any(pair => pair.Key.Length > 160 || pair.Value is null || pair.Value.Length > 80) == true ||
            !request.AbilityScoresAreBaseInputs && request.AbilityImprovements?.Count > 0 ||
            request.BaseWalkSpeed is < 0 or > maxMagnitude ||
            request.Advancements.Any(a => a?.OccurrenceId?.Length > 128 || a?.ClassId?.Length > 160) ||
            request.SelectedOptions?.Any(id => id?.Length > 160) == true ||
            request.ConditionIds?.Any(id => id?.Length > 160) == true ||
            request.DefenseContributions?.Any(pair => pair.Key.Length > 80 ||
                pair.Value is < -maxMagnitude or > maxMagnitude) == true ||
            request.HitPointGains?.Values.Any(value => value is < 0 or > maxMagnitude) == true ||
            request.Skills?.Any(pair => pair.Key.Length > 160 || pair.Value is null ||
                pair.Value.Ranks is < 0 or > maxMagnitude ||
                pair.Value.MiscModifier is < -maxMagnitude or > maxMagnitude) == true ||
            request.Competencies?.Any(pair => pair.Key.Length > 160 || pair.Value is null ||
                pair.Value.Ranks is < 0 or > maxMagnitude ||
                pair.Value.MiscModifier is < -maxMagnitude or > maxMagnitude) == true)
        {
            Issue("invalid-input-limits", "character",
                "Character input exceeds bounded numeric or collection limits.");
            return Finish("invalid");
        }
        if (request.ArmorPreview is not null)
        {
            var preview = NativeArmorPreview.Resolve(catalog, request);
            armorPreview = preview.Presentation;
            armorEffects = preview.Effects;
            if (armorPreview.Status == "unresolved")
                Issue("armor-preview-unresolved", "inventory", armorPreview.Reason ?? "Declared armor input is incomplete.");
        }
        if (request.ShieldPreview is not null)
        {
            shieldPreview = NativeShieldPreview.Resolve(catalog, request);
            if (shieldPreview.Status == "unresolved")
                Issue("shield-preview-unresolved", "inventory", shieldPreview.Reason ?? "Declared shield input is incomplete.");
        }
        if (request.IncludeManualConditionBaselines)
        {
            // An unknown linked condition is no more executable than a
            // custom reminder. Do not ignore a published condition with an
            // unresolved typed effect; only absent identities are manual.
            var nativeConditions = new List<string>();
            foreach (var id in conditionIds.Distinct(StringComparer.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(id) &&
                    catalog.TryGetById(id, out var condition) && condition is not null &&
                    condition.Category is ("condition" or "leveled-condition"))
                    nativeConditions.Add(id);
                else
                    Issue("condition-manual-adjudication", id ?? "",
                        "No native condition definition; calculated values exclude its manually adjudicated effects.");
            }
            conditionIds = nativeConditions;
        }
        var effectiveScores = request.AbilityScores;
        if (request.AbilityScoresAreBaseInputs && !usesGeneralFeatProgression)
        {
            var allocation = ResolveAbilityImprovements(request, ct);
            effectiveScores = allocation.Scores;
            improvementChoices = allocation.Choices;
        }
        var conditionAbilityEffects = NativeConditionEffects.AbilityScoreAdjustments(catalog, conditionIds);
        var appliedConditionAbilities = new HashSet<string>(StringComparer.Ordinal);
        var abilityMods = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in AbilityKeys)
        {
            ct.ThrowIfCancellationRequested();
            if (!effectiveScores.TryGetValue(key, out var score) || score is < 0 or > 1000)
            {
                values[$"ability.{key}.modifier"] = new("input-required", null, "Valid ability score required.");
                Issue("ability-required", $"ability.{key}", "Missing or invalid score.");
                continue;
            }
            if (recipientLayers is { Count: > 0 })
            {
                if (NativeStatisticArithmetic.ComposeAbilityScore(score, key, recipientLayers) is not int composed)
                {
                    values[$"ability.{key}.score"] = new("unsupported", null, "Recipient ability composition unresolved.");
                    values[$"ability.{key}.modifier"] = new("unsupported", null, "Recipient ability composition unresolved.");
                    Issue("recipient-ability-composition-unresolved", $"ability.{key}",
                        "Conflicting replacements or effective ability range require resolution.");
                    continue;
                }
                score = composed;
            }
            if (conditionAbilityEffects.TryGetValue(key, out var conditionAdjustment))
            {
                if (conditionAdjustment.Apply(score) is not int adjusted)
                {
                    values[$"ability.{key}.score"] = new("unsupported", null, "Effective ability score is out of range.");
                    values[$"ability.{key}.modifier"] = new("unsupported", null, "Effective ability score is out of range.");
                    continue;
                }
                score = adjusted;
                appliedConditionAbilities.Add(key);
            }
            var modifier = NativeStatisticArithmetic.AbilityModifier(score);
            abilityMods[key] = modifier;
            values[$"ability.{key}.score"] = new("resolved", score);
            values[$"ability.{key}.modifier"] = new("resolved", modifier);
        }

        int? proficiency = null;
        var savingThrowProficiencies = new HashSet<string>(StringComparer.Ordinal);
        var baseSaves = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        long baseAttackBonus = 0;
        bool hasBaseAttack = false, invalidBaseAttack = false;
        var invalidBaseSaves = new HashSet<string>(StringComparer.Ordinal);
        var totalLevel = 0;
        var advancementUnresolved = false;
        var completedClasses = new Dictionary<string, int>(StringComparer.Ordinal);
        var subclassMilestones = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var seenOccurrences = new HashSet<string>(StringComparer.Ordinal);
        var spellcasters = 0;
        var warlockInvocationBudget = 0;
        foreach (var advancement in request.Advancements)
        {
            ct.ThrowIfCancellationRequested();
            if (advancement is null || string.IsNullOrWhiteSpace(advancement.OccurrenceId) ||
                string.IsNullOrWhiteSpace(advancement.ClassId) ||
                advancement.Level is < 1 or > 1000 || !catalog.TryGetById(advancement.ClassId, out var entity) ||
                entity is null || entity.Category != "class" ||
                !Object(entity.Definition, "definition", out var definition))
            {
                advancementUnresolved = true;
                Issue("unsupported-advancement", "advancements", "The class or advancement is unavailable in native content.");
                continue;
            }
            if (Boolean(entity.Definition, "selectable") == false)
            {
                advancementUnresolved = true;
                Issue("class-not-selectable", advancement.ClassId, "This class is not available for character advancement.");
                continue;
            }
            if (advancement.ClassId != "class.bard" &&
                definition.TryGetProperty("verifiedFeatureAcquisition", out _) &&
                !NativeAutomaticClassAcquisition.IsEnabled(definition))
            {
                advancementUnresolved = true;
                Issue("class-acquisition-policy-unavailable", advancement.ClassId,
                    "The authored class acquisition policy is not supported.");
                continue;
            }
            if (!Array(definition, "progression", out var progression))
            {
                advancementUnresolved = true;
                Issue("progression-unavailable", advancement.ClassId, "No executable progression table.");
                continue;
            }
            var rows = new Dictionary<int, JsonElement>();
            var invalidProgression = false;
            foreach (var row in progression.EnumerateArray())
            {
                var levelNumber = Number(row, "level");
                if (levelNumber is not > 0 || !rows.TryAdd(levelNumber.Value, row))
                {
                    invalidProgression = true;
                    break;
                }
            }
            if (invalidProgression)
            {
                advancementUnresolved = true;
                Issue("progression-invalid", advancement.ClassId,
                    "Native progression has duplicate, missing, or invalid level identifiers.");
                continue;
            }
            if (!rows.TryGetValue(advancement.Level, out var current))
            {
                advancementUnresolved = true;
                Issue("progression-unsupported", advancement.ClassId, "Selected class level has no native progression row.");
                continue;
            }
            if (Enumerable.Range(1, advancement.Level).Any(level => !rows.ContainsKey(level)))
            {
                advancementUnresolved = true;
                Issue("progression-gap", advancement.ClassId,
                    "Every prior class level must have an executable native progression row.");
                continue;
            }
            if (!seenOccurrences.Add(advancement.OccurrenceId))
            {
                advancementUnresolved = true;
                Issue("duplicate-advancement-occurrence", advancement.OccurrenceId,
                    "Advancement occurrence identities must be unique.");
                continue;
            }
            if (completedClasses.ContainsKey(advancement.ClassId))
            {
                advancementUnresolved = true;
                Issue("repeated-class-progression-unresolved", advancement.ClassId,
                    "Multiple occurrences of a single class need a native stacking policy.");
                continue;
            }
            totalLevel = checked(totalLevel + advancement.Level);
            completedClasses[advancement.ClassId] = advancement.Level;
            // Initial ability-save proficiencies belong only to the first class.
            // Independent feature grants are not starting-class proficiencies.
            if (completedClasses.Count == 1 && Array(definition, "savingThrowProficiencies", out var proficiencies))
                foreach (var save in proficiencies.EnumerateArray())
                    if (save.ValueKind == JsonValueKind.String) savingThrowProficiencies.Add(save.GetString()!);
            if (Number(current, "proficiencyBonus") is int pb)
                proficiency = Math.Max(proficiency ?? 0, pb);
            if (current.TryGetProperty("baseAttackBonus", out var attack))
            {
                hasBaseAttack = true;
                if (attack.ValueKind != JsonValueKind.Number || !attack.TryGetInt32(out var baseAttack) || baseAttack < 0)
                {
                    invalidBaseAttack = true;
                    Issue("base-attack-contribution-invalid", advancement.ClassId,
                        "An explicit base attack contribution must be a nonnegative integer.");
                }
                else baseAttackBonus += baseAttack;
            }
            // An absent optional contribution is zero, not an unknown
            // governing ability or an unsupported saving throw.
            if (current.TryGetProperty("baseSaves", out var saves))
            {
                if (saves.ValueKind != JsonValueKind.Object)
                {
                    invalidBaseSaves.UnionWith(ExtendedSaves.Keys);
                    Issue("extended-save-contribution-invalid", advancement.ClassId,
                        "An explicit baseSaves contribution must be an object.");
                }
                else
                {
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var prop in saves.EnumerateObject())
                    {
                        if (!ExtendedSaves.ContainsKey(prop.Name))
                        {
                            Issue("extended-save-contribution-invalid", advancement.ClassId,
                                "Unrecognized extended saving throw identity: " + prop.Name);
                            continue;
                        }
                        if (!seen.Add(prop.Name) || prop.Value.ValueKind != JsonValueKind.Number ||
                            !prop.Value.TryGetInt32(out var baseValue))
                        {
                            invalidBaseSaves.Add(prop.Name);
                            Issue("extended-save-contribution-invalid", "save." + prop.Name,
                                "An explicit class saving throw contribution must be a unique integer.");
                            continue;
                        }
                        // Zero contributes nothing and requires no stacking policy.
                        if (baseValue != 0)
                        {
                            if (!baseSaves.TryGetValue(prop.Name, out var tracks))
                                baseSaves[prop.Name] = tracks = [];
                            tracks.Add(baseValue);
                        }
                    }
                }
            }

            for (var level = 1; level <= advancement.Level; level++)
            {
                if (!rows.TryGetValue(level, out var row))
                {
                    Issue("progression-gap", advancement.ClassId, $"Missing level {level}.");
                    continue;
                }
                if (!row.TryGetProperty("featureGrants", out var features)) continue;
                if (features.ValueKind != JsonValueKind.Array ||
                    features.EnumerateArray().Any(f => f.ValueKind != JsonValueKind.String ||
                        string.IsNullOrWhiteSpace(f.GetString())))
                {
                    advancementUnresolved = true;
                    Issue("class-feature-grants-invalid", advancement.ClassId,
                        "A progression feature grant list must contain explicit native identities.");
                    continue;
                }
                foreach (var feature in features.EnumerateArray())
                {
                    var id = feature.GetString()!;
                    if (catalog.TryGetById(id, out var directed) && directed is not null &&
                        NativeRecipientFeatureGrants.HasDeclaration(directed.Definition))
                    {
                        var identity = new NativeFeatureAcquisitionIdentity(id, advancement.ClassId,
                            advancement.OccurrenceId, level,
                            NativeAutomaticClassAcquisition.IsEnabled(definition)
                                ? NativeAutomaticClassAcquisition.DecisionId : null,
                            NativeAutomaticClassAcquisition.IsEnabled(definition) ? level : null);
                        if (!recipientIdentities.Add(identity) ||
                            NativeRecipientFeatureGrants.Read(catalog, identity) is not { } acquisition)
                        {
                            advancementUnresolved = true;
                            Issue("recipient-feature-grant-invalid", id, "Recipient-aware acquisition is invalid or duplicated.");
                        }
                        else recipientAcquisitions.Add(acquisition);
                        continue;
                    }
                    granted.Add(id);
                    // First earned milestone is stable for recurring
                    // presentation identities such as ASI.
                    if (progressionGrants.TryGetValue(id, out var existing) &&
                        existing.OccurrenceId != advancement.OccurrenceId)
                    {
                        advancementUnresolved = true;
                        Issue("class-feature-occurrence-ambiguous", id,
                            "Distinct class occurrences require distinct native feature identities.");
                    }
                    else progressionGrants.TryAdd(id, (advancement.ClassId, advancement.OccurrenceId, level));
                }
            }
            var milestones = rows.Where(row => Boolean(row.Value, "subclassMilestone") == true)
                .Select(row => row.Key).OrderBy(level => level).ToArray();
            if (milestones.Length > 0 && milestones[0] <= advancement.Level)
            {
                subclassMilestones[advancement.ClassId] = milestones;
                required.Add($"advancement.{advancement.ClassId}.subclass");
            }
            if (advancement.ClassId == "class.warlock" &&
                Number(current, "invocationsElectiveTotal") is int count && count > 0)
                warlockInvocationBudget = count;

            if (advancement.ClassId == "class.bard" && advancement.Level is >= 1 and <= 20)
            {
                required.Add("advancement.class.bard.artistic-expression");
                classDecisionTracks.Add(new(advancement.ClassId, advancement.OccurrenceId,
                    advancement.Level, ["advancement.class.bard.artistic-expression"]));
                if (abilityMods.TryGetValue("charisma", out var charisma))
                    resources.Add(Resource("resource.bardic-inspiration",
                        NativeBardIndependentMechanics.InspirationMaximum(charisma),
                        NativeBardIndependentMechanics.InspirationRecoversOnShortRest(advancement.Level)
                            ? "short-or-long-rest" : "long-rest"));
                else Issue("resource-ability-required", "resource.bardic-inspiration",
                    "An applicable Charisma modifier is required.");
            }
            if (advancement.ClassId != "class.bard" &&
                NativeAutomaticClassAcquisition.IsEnabled(definition) && advancement.Level is >= 1 and <= 20)
            {
                var key = NativeAutomaticClassAcquisition.RequiredKey(advancement.ClassId);
                required.Add(key);
                classDecisionTracks.Add(new(advancement.ClassId, advancement.OccurrenceId, advancement.Level, [key]));
            }
            var sorcery = Number(current, "sorceryPointMaximum");
            if (sorcery is > 0)
                resources.Add(Resource("resource.sorcery-points", sorcery.Value, "long-rest"));
            var pact = Number(current, "pactSlots");
            if (pact is > 0)
                resources.Add(Resource("resource.pact-magic", pact.Value, "short-or-long-rest",
                    Number(current, "pactSlotLevel")));
            if (advancement.ClassId == "class.warlock")
                foreach (var tier in Enumerable.Range(6, 4).Where(tier =>
                    granted.Contains(NativeMysticArcanum.SourceId(tier))))
                    resources.Add(Resource(NativeMysticArcanum.ResourceId(tier), 1, "long-rest", tier));
            if (Array(current, "spellSlotsBySpellLevel", out var slots))
            {
                spellcasters++;
                var tier = 0;
                foreach (var slot in slots.EnumerateArray())
                {
                    tier++;
                    if (slot.ValueKind == JsonValueKind.Number && slot.TryGetInt32(out var slotCount) && slotCount > 0)
                        resources.Add(Resource($"resource.spell-slot.{tier}", slotCount, "unsupported", tier));
                }
            }
        }
        values["advancement.total-level"] = advancementUnresolved
            ? new("unsupported", null, "An advancement is not executable in the native snapshot.")
            : new("resolved", totalLevel);
        // Preserve authored single-track progression. In Band 1, combined
        // tracks use total character level, not the highest class bonus.
        if (advancementUnresolved) proficiency = null;
        else if (completedClasses.Count > 1)
        {
            proficiency = totalLevel is >= 1 and <= 20 ? 2 + (totalLevel - 1) / 4 : null;
            if (proficiency is null)
                Issue("multiclass-level-band-unresolved", "proficiency.bonus",
                    "Combined advancement beyond Band 1 requires an executable higher-band progression.");
        }
        if (hasBaseAttack)
        {
            if (advancementUnresolved || invalidBaseAttack || baseAttackBonus > int.MaxValue)
                values["combat.base-attack-bonus"] = new("unsupported", null, "Base attack contributions are unresolved or exceed the transport range.");
            else values["combat.base-attack-bonus"] = new("resolved", (int)baseAttackBonus);
        }
        if (proficiency is int bonus)
            values["proficiency.bonus"] = new("resolved", bonus);
        else
        {
            values["proficiency.bonus"] = new("unsupported", null, "No effective native proficiency rule or explicit table bonus.");
            if (totalLevel > 0) Issue("proficiency-rule-unavailable", "proficiency.bonus", "No approved universal progression is executable.");
        }
        foreach (var key in AbilityKeys)
        {
            if (!abilityMods.TryGetValue(key, out var mod)) continue;
            values[$"save.{key}"] = advancementUnresolved
                ? new("unsupported", null, "Class save proficiencies are not validated for this advancement history.")
                : savingThrowProficiencies.Contains(key) && proficiency is int p
                ? new("resolved", NativeStatisticArithmetic.TrainingTotal(mod, p, 0)
                    ?? throw new OverflowException("Saving throw total exceeds the transport range."))
                : savingThrowProficiencies.Contains(key)
                    ? new("unsupported", null, "Proficiency progression unresolved.")
                    : new("resolved", mod);
        }
        foreach (var (save, ability) in ExtendedSaves)
        {
            if (!abilityMods.TryGetValue(ability, out var mod)) continue;
            var tracks = baseSaves.GetValueOrDefault(save);
            var key = "save." + save;
            if (advancementUnresolved)
                values[key] = new("unsupported", null, "Class advancement history is unresolved.");
            else if (invalidBaseSaves.Contains(save))
                values[key] = new("unsupported", null, "An explicit extended-save contribution is invalid.");
            else
            {
                // The selected 3.x-style rule sums attained base values,
                // then applies the governing ability exactly once.
                var total = (long)mod + (tracks?.Sum(value => (long)value) ?? 0L);
                if (total is < int.MinValue or > int.MaxValue)
                {
                    Issue("extended-save-contribution-invalid", key, "Saving throw total exceeds the transport range.");
                    values[key] = new("unsupported", null, "Saving throw total exceeds the transport range.");
                }
                else values[key] = new("resolved", (int)total);
            }
        }
        if (abilityMods.TryGetValue("dexterity", out var dex))
            // The per-value condition invalidation pass below withholds
            // initiative when its dependencies are unresolved.
            values["initiative"] = new("resolved", dex + (combatFeat?.Initiative ?? 0));
        effectiveWalkBasis = NativeStatisticArithmetic.ComposeReplacement(request.BaseWalkSpeed,
            recipientLayers.Where(l => l.MovementSpeeds?.ContainsKey("walk") == true)
                .Select(l => (int?)l.MovementSpeeds!["walk"]));
        if (effectiveWalkBasis is int walkSpeed)
        {
            // Fixed equipment speed adjustment precedes condition scaling;
            // movement cannot be less than zero.
            var effectiveSpeed = Math.Max(0, walkSpeed + (armorEffects?.SpeedAdjustmentFeet ?? 0) +
                (shieldPreview?.SpeedAdjustmentFeet ?? 0));
            var projectedSpeed = NativeConditionEffects.WalkSpeed(catalog,
                conditionIds, effectiveSpeed);
            values["movement.walk"] = projectedSpeed.Result;
            issues.AddRange(projectedSpeed.Issues);
        }
        else
        {
            if (recipientLayers.Any(l => l.MovementSpeeds?.ContainsKey("walk") == true))
                values["movement.walk"] = new("unsupported", null, "Conflicting recipient movement replacements.");
            Issue("movement-input-required", "movement.walk",
                "No authoritative or compatible base movement has been projected from native ancestry or features.");
        }

        if (combatFeat is { ProjectileAttack: > 0 })
            values["feat.projectile-attack-bonus"] = new("resolved", combatFeat.ProjectileAttack);
        if (request.DefenseContributions is not null)
        {
            var contributions = new Dictionary<string, int>(request.DefenseContributions, StringComparer.Ordinal);
            if (armorEffects?.DefenseContributions is { } wornArmor)
                foreach (var pair in wornArmor)
                    contributions[pair.Key] = pair.Value;
            bool armorFeatUnresolved = false;
            if (combatFeat is { WornArmorProtection: > 0 })
            {
                if (armorEffects?.DefenseContributions?.ContainsKey("armor") == true)
                    contributions["armor"] += combatFeat.WornArmorProtection;
                else if (armorPreview is not { Status: "no-armor" })
                {
                    armorFeatUnresolved = true;
                    Issue("worn-armor-feat-unresolved", "defense",
                        "Current worn armor is required to resolve armor-dependent feat protection.");
                }
            }
            if (shieldPreview is { Status: "resolved", ShieldContribution: int shield })
                contributions["shield"] = shield;
            if (!contributions.ContainsKey("dexterity") && abilityMods.TryGetValue("dexterity", out var dexterity))
                contributions.Add("dexterity", dexterity);
            var merged = NativeStatisticArithmetic.ComposeDefenseContributions(contributions, recipientLayers);
            var recognized = merged is not null && merged.Keys.All(NativeDefenses.IsRecognizedContribution);
            if (merged is not null) contributions = merged;
            else Issue("recipient-defense-composition-unresolved", "defense",
                "Overlapping typed defense contributions require their existing composition rule.");
            // Base AC is not an attack-targeting profile. It has no Dexterity
            // dependency and excludes temporary condition/avoidance adjustments.
            values["ac.base"] = recognized
                ? new("resolved", NativeDefenses.EvaluateBase(contributions))
                : new("unsupported", null, "Unknown or unconverted defense contribution.");
            if (!contributions.ContainsKey("dexterity"))
                Issue("defense-input-required", "defense", "An authoritative Dexterity contribution is missing.");
            else if (!recognized)
                Issue("defense-effects-unsupported", "defense", "Unknown or unconverted contribution.");
            else
            {
                foreach (var profile in Enum.GetValues<NativeDefenseProfile>())
                {
                    var result = NativeConditionEffects.ArmorClass(catalog,
                        conditionIds, profile, contributions);
                    var profileId = profile switch {
                        NativeDefenseProfile.Normal => "normal",
                        NativeDefenseProfile.Touch => "touch",
                        NativeDefenseProfile.FlatFooted => "flat-footed",
                        NativeDefenseProfile.TouchFlatFooted => "touch-flat-footed",
                        _ => throw new InvalidOperationException("Unsupported defense profile.")
                    };
                    values[$"ac.{profileId}"] = armorFeatUnresolved &&
                        profile is NativeDefenseProfile.Normal or NativeDefenseProfile.FlatFooted
                            ? new("unsupported", null, "Worn armor feat applicability is unresolved.")
                            : result.Result;
                    issues.AddRange(result.Issues);
                }
                // Typed contributions are the caller's ordinary effective
                // character inputs. The native condition/defense calculation
                // validates the supported components; it does not require an
                // independently certified equipment grant for those numbers.
            }
        }
        else
        {
            values["ac.base"] = new("unsupported", null, "Typed defense contributions are missing.");
            Issue("defense-input-required", "defense",
                "Typed equipment contributions are missing; AC is not projected.");
        }

        var unresolvedSkillGrants = new HashSet<string>(StringComparer.Ordinal);
        var effectiveSkills = request.Skills;
        if (request.EarnedSkillProficiencies is not null)
        {
            // Reserve already earned original targets when validating the
            // authored Class slots. Replacement choices must not displace
            // an independently valid saved Class selection.
            var baseSkills = new Dictionary<string, NativeSkillTraining>(
                request.Skills ?? new Dictionary<string, NativeSkillTraining>(), StringComparer.Ordinal);
            var originals = new Dictionary<string, NativeSkillTraining>(baseSkills, StringComparer.Ordinal);
            var suppressed = (request.SuppressedSkillProficiencies ?? []).ToHashSet(StringComparer.Ordinal);
            // Reject every reuse of an occurrence, not just whichever one
            // appears later. Known affected targets are withheld independently.
            var reusedOccurrences = request.EarnedSkillProficiencies.Where(grant => grant is not null &&
                    !string.IsNullOrWhiteSpace(grant.OccurrenceId))
                .GroupBy(grant => grant.OccurrenceId, StringComparer.Ordinal)
                .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
            var validGrants = new List<NativeCharacterSkillProficiencyGrant>();
            foreach (var grant in request.EarnedSkillProficiencies)
            {
                if (!NativeCharacterTrainingComposer.IsValidSkillGrant(catalog, grant) ||
                    reusedOccurrences.Contains(grant!.OccurrenceId))
                {
                    var target = grant?.SkillId;
                    Issue("training-skill-occurrence-invalid", target ?? "training",
                        "Each distinct earned Skill occurrence must target a selectable native Skill.");
                    if (!string.IsNullOrWhiteSpace(target) &&
                        NativeCharacterTrainingComposer.IsSelectableSkill(catalog, target) &&
                        !suppressed.Contains(target))
                        unresolvedSkillGrants.Add(target);
                    continue;
                }
                validGrants.Add(grant!);
                // Suppression overrides the result, not the identity of an
                // earned original or its eligibility as a duplicate choice.
                originals[grant!.SkillId] = (originals.GetValueOrDefault(grant.SkillId) ?? new()) with
                { Proficient = true };
            }
            var classTargets = new HashSet<string>(StringComparer.Ordinal);
            if (request.ClassSkillSelections is not null && !advancementUnresolved)
            {
                var classTraining = NativeClassSkillTraining.Resolve(catalog, request with { Skills = originals });
                classSkillChoices = classTraining.Choices;
                issues.AddRange(classTraining.Issues);
                foreach (var choice in classSkillChoices.Where(choice => choice.Status == "resolved" &&
                    choice.SelectedValue is not null))
                {
                    var id = choice.SelectedValue!;
                    classTargets.Add(id);
                    if (!suppressed.Contains(id))
                        baseSkills[id] = (baseSkills.GetValueOrDefault(id) ?? new()) with { Proficient = true };
                }
            }
            effectiveSkills = ComposeSourceSkillProficiencies(baseSkills, classTargets, validGrants);
            foreach (var target in unresolvedSkillGrants)
                baseSkills.TryAdd(target, new());
            // Conversely, an already resolved replacement is not offered as
            // a free Class slot alternative. Keep the current selections.
            if (classSkillChoices is not null && effectiveSkillGrants is not null)
            {
                var occupied = effectiveSkillGrants.Select(grant => grant.SkillId).ToHashSet(StringComparer.Ordinal);
                classSkillChoices = classSkillChoices.Select(choice => choice with
                {
                    Options = choice.Options.Where(option => !occupied.Contains(option.Value) ||
                        choice.Status == "resolved" && choice.SelectedValue == option.Value).ToArray()
                }).ToArray();
            }
        }
        else if (request.ClassSkillSelections is not null && !advancementUnresolved)
        {
            var classTraining = NativeClassSkillTraining.Resolve(catalog, request with { Skills = effectiveSkills });
            classSkillChoices = classTraining.Choices;
            effectiveSkills = classTraining.Skills;
            issues.AddRange(classTraining.Issues);
        }
        var unresolvedSkillModifiers = new HashSet<string>(StringComparer.Ordinal);
        if (request.EarnedSkillModifiers is { Count: > 0 } modifierGrants)
        {
            var withModifiers = new Dictionary<string, NativeSkillTraining>(
                effectiveSkills ?? new Dictionary<string, NativeSkillTraining>(), StringComparer.Ordinal);
            var duplicates = NativeStatisticArithmetic.DuplicateSkillModifierOccurrences(modifierGrants);
            foreach (var group in modifierGrants.GroupBy(g => g.SkillId, StringComparer.Ordinal))
            {
                if (!catalog.TryGetById(group.Key, out var definition) || definition?.Category != "skill")
                {
                    Issue("unknown-skill-modifier-target", group.Key, "Earned modifier does not target a native Skill.");
                    continue;
                }
                var training = withModifiers.GetValueOrDefault(group.Key) ?? new();
                var composition = NativeStatisticArithmetic.ComposeFixedSkillModifier(training.MiscModifier, group, duplicates, maxMagnitude);
                if (composition.Status == "duplicate")
                {
                    Issue("duplicate-skill-modifier-occurrence", group.Key, "One earned modifier occurrence was submitted more than once.");
                    unresolvedSkillModifiers.Add(group.Key);
                    continue;
                }
                // A single authored fixed bonus is a known numeric input.
                // Overlapping earned bonuses still require an approved
                // stacking rule; do not silently sum or select one.
                if (composition.Status == "overlap")
                {
                    Issue("skill-modifier-overlap-unresolved", group.Key, "Multiple earned fixed modifiers need a stacking rule.");
                    unresolvedSkillModifiers.Add(group.Key);
                    continue;
                }
                if (composition.Value is not int amount)
                {
                    Issue("skill-modifier-overflow", group.Key, "Combined modifier exceeds the transport limit.");
                    unresolvedSkillModifiers.Add(group.Key);
                    continue;
                }
                withModifiers[group.Key] = training with { MiscModifier = amount };
            }
            // Ensure rejected targets have an entry even when the caller's
            // manual map was sparse, so the affected numeric value is explicit.
            foreach (var id in unresolvedSkillModifiers) withModifiers.TryAdd(id, new());
            effectiveSkills = withModifiers;
        }
        // Resolve after class and earned Skill proficiency composition, so
        // the same effective training is used for choice eligibility and totals.
        if (!advancementUnresolved && completedClasses.TryGetValue("class.bard", out var bardLevel))
        {
            var bard = request.Advancements.Single(a => a.ClassId == "class.bard");
            bool HasFeature(string id) => granted.Contains(id) &&
                catalog.TryGetById(id, out var feature) && feature?.Category == "classFeature";
            jackOfAllTrades = HasFeature("class-feature.bard.jack-of-all-trades-level-2");
            var milestones = new List<int>();
            if (bardLevel >= 2 && HasFeature("class-feature.bard.expertise-level-2")) milestones.Add(2);
            if (bardLevel >= 9 && HasFeature("class-feature.bard.expertise-level-9")) milestones.Add(9);
            if (milestones.Count > 0)
            {
                var eligible = (effectiveSkills ?? new Dictionary<string, NativeSkillTraining>())
                    .Where(p => p.Value.Proficient && !unresolvedSkillGrants.Contains(p.Key) &&
                        NativeSkillProficiencyContribution.IsEligibleLeaf(catalog, p.Key))
                    .Select(p => p.Key).OrderBy(id => id, StringComparer.Ordinal).ToArray();
                var choices = new List<NativeSkillExpertiseChoice>();
                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (var milestone in milestones)
                    for (var slot = 1; slot <= 2; slot++)
                    {
                        var key = bard.OccurrenceId + ":expertise:" + milestone + ":" + slot;
                        keys.Add(key);
                        var selected = expertiseSelections?.GetValueOrDefault(key);
                        var status = selected is null ? "incomplete" :
                            eligible.Contains(selected, StringComparer.Ordinal) && expertSkills.Add(selected)
                                ? "resolved" : "invalid";
                        if (status != "resolved")
                        {
                            required.Add(key);
                            if (status == "invalid")
                                Issue("expertise-selection-invalid", key,
                                    "Select a distinct currently proficient eligible individual Skill.");
                        }
                        choices.Add(new(key, bard.ClassId, milestone, status, [], selected));
                    }
                // The generic decision track owns every earned Expertise
                // obligation, including historical milestones restored by
                // signed acquisition history. The consumer reconciles only
                // these exact keys against the verified projection.
                var trackIndex = classDecisionTracks.FindIndex(track =>
                    track.ClassId == bard.ClassId && track.OccurrenceId == bard.OccurrenceId);
                if (trackIndex >= 0)
                {
                    var track = classDecisionTracks[trackIndex];
                    classDecisionTracks[trackIndex] = track with
                    {
                        RequiredChoiceKeys = track.RequiredChoiceKeys.Concat(choices.Select(choice => choice.Key)).ToArray()
                    };
                }
                expertiseChoices = choices.Select(choice => choice with
                {
                    Options = eligible.Where(id => !expertSkills.Contains(id) ||
                            choice.Status == "resolved" && choice.SelectedValue == id)
                        .Select(id => new NativeClassSkillOption(id, catalog.TryGetById(id, out var skill)
                            && skill is not null ? skill.Name : id)).ToArray()
                }).ToArray();
                foreach (var key in (expertiseSelections ?? new Dictionary<string, string>()).Keys
                    .Where(key => !keys.Contains(key)))
                    Issue("expertise-selection-stale", key, "No matching earned Expertise choice.");
            }
        }
        ProjectSkillGroup("skill", effectiveSkills, proficiency);
        // An omitted map is unknown; a supplied map is ordinary persistent
        // training state, with unlisted native Competencies starting at zero.
        if (request.Competencies is not null)
        {
            var effectiveCompetencies = new Dictionary<string, NativeSkillTraining>(
                request.Competencies, StringComparer.Ordinal);
            var unresolvedCompetencies = new HashSet<string>(StringComparer.Ordinal);
            if (request.EarnedCompetencyTraining is { } grants)
            {
                // Validate occurrence reuse across targets before summing
                // independently authored level increases for each discipline.
                // A malformed or overflowing grant to one discipline does not
                // erase valid independent grants to another.
                var duplicateOccurrences = grants.Where(grant => grant is not null &&
                        !string.IsNullOrWhiteSpace(grant.OccurrenceId))
                    .GroupBy(grant => grant.OccurrenceId, StringComparer.Ordinal)
                    .Where(group => group.Count() > 1).Select(group => group.Key)
                    .ToHashSet(StringComparer.Ordinal);
                foreach (var occurrence in duplicateOccurrences)
                    Issue("duplicate-competency-grant-occurrence", occurrence, "One grant occurrence can contribute only once.");
                if (grants.Any(grant => grant is null || string.IsNullOrWhiteSpace(grant.CompetencyId)))
                    Issue("invalid-competency-grant", "competencies", "An earned grant has no identifiable target.");
                foreach (var group in grants.Where(grant => grant is not null &&
                    !string.IsNullOrWhiteSpace(grant.CompetencyId)).GroupBy(grant => grant.CompetencyId, StringComparer.Ordinal))
                {
                    var id = group.Key;
                    if (group.Any(grant => duplicateOccurrences.Contains(grant.OccurrenceId)))
                    {
                        unresolvedCompetencies.Add(id);
                        continue;
                    }
                    var combined = NativeCompetencyTraining.CombineValidated(catalog, group.ToArray());
                    issues.AddRange(combined.Issues);
                    if (combined.Status != "resolved")
                    {
                        unresolvedCompetencies.Add(id);
                        continue;
                    }
                    var training = combined.Training[id];
                    var allocated = effectiveCompetencies.GetValueOrDefault(id) ?? new();
                    if (allocated.Ranks > maxMagnitude - training.Ranks)
                    {
                        Issue("competency-rank-overflow", id, "Combined allocated and earned ranks exceed the transport limit.");
                        unresolvedCompetencies.Add(id);
                        continue;
                    }
                    effectiveCompetencies[id] = allocated with
                    {
                        Ranks = allocated.Ranks + training.Ranks,
                        Proficient = false
                    };
                }
            }
            foreach (var entry in NativeTrainingPresentationCatalog.Read(catalog)
                .Where(entry => entry.Kind == "competency"))
                effectiveCompetencies.TryAdd(entry.Id, new());
            foreach (var (id, state) in effectiveCompetencies)
            {
                // Only explicit raw occurrence input (including an empty list)
                // establishes the allocation/earned split. A precomposed map
                // may contain earned ranks that cannot be disaggregated here.
                if (request.EarnedCompetencyTraining is null ||
                    unresolvedCompetencies.Contains(id) ||
                    !catalog.TryGetById(id, out var definition) || definition?.Category != "competency") continue;
                var allocated = request.Competencies.GetValueOrDefault(id)?.Ranks ?? 0;
                var earned = NativeCompetencyRankNames.CapEffectiveLevel(Math.Max(0, state.Ranks - allocated));
                values[$"{id}.earned-ranks"] = new("resolved", earned);
                values[$"{id}.allocation-maximum"] = new("resolved",
                    NativeCompetencyRankNames.MaximumLevel - earned);
            }
            ProjectSkillGroup("competency", effectiveCompetencies, null);
            foreach (var id in unresolvedCompetencies.Where(effectiveCompetencies.ContainsKey))
            {
                values[id + ".total"] = new("unsupported", null, "Earned Competency training could not be composed.");
                values[id + ".level"] = new("unsupported", null,
                    "Earned Competency training could not be composed.",
                    MaximumLevel: NativeCompetencyRankNames.MaximumLevel);
            }
        }
        else if (request.EarnedCompetencyTraining is not null)
            Issue("competency-input-required", "competencies", "Earned grants require the ordinary allocated training map.");
        if (advancementUnresolved)
        {
            // Training eligibility and class-granted expertise can change the total.
            // Retain independently supplied ability values, but not skill outcomes.
            foreach (var id in values.Keys.Where(k => k.EndsWith(".total", StringComparison.Ordinal)).ToArray())
                values[id] = new("unsupported", null, "The character advancement history is incomplete.");
        }

        if (!advancementUnresolved && completedClasses.ContainsKey("class.warlock"))
        {
            var patronCount = 0;
            var pactCount = 0;
            foreach (var selected in request.SelectedOptions ?? [])
                if (catalog.TryGetById(selected, out var selection) && selection is not null)
                {
                    if (String(selection.Definition, "parentClass") != "class.warlock") continue;
                    if (selection.Category == "patron") patronCount++;
                    if (selection.Category == "pact") pactCount++;
                }
            if (patronCount == 0) required.Add("advancement.class.warlock.patron");
            if (pactCount == 0) required.Add("advancement.class.warlock.pact");
            if (patronCount > 1 || pactCount > 1)
                Issue("exclusive-selection-conflict", "class.warlock",
                    "Only one Patron and one Pact may be selected in this native class profile.");
        }
        var invocationExpenditure = 0;
        var selectedOccurrences = new HashSet<string>(StringComparer.Ordinal);
        foreach (var option in request.SelectedOptions ?? [])
        {
            ct.ThrowIfCancellationRequested();
            if (advancementUnresolved)
            {
                Issue("option-advancement-unresolved", option ?? "",
                    "Option legality needs a complete character advancement history.");
                continue;
            }
            if (!selectedOccurrences.Add(option))
            {
                Issue("option-occurrence-unresolved", option,
                    "Repeat selections require separate native purchase and target identities.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(option) || !catalog.TryGetById(option, out var rule) || rule is null)
            {
                Issue("option-not-native", option, "Option is not in the authoritative native snapshot.");
                continue;
            }
            if (rule.Category == "subclass")
            {
                var parent = String(rule.Definition, "parentClass");
                var evaluated = new NativeAdvancementEligibility(catalog).Evaluate(new NativeEligibilityRequest(
                    request.RulesetId, request.Fingerprint, option,
                    request with { SelectedOptions = (request.SelectedOptions ?? []).Where(id => id != option).ToArray() }));
                if (parent is not null && evaluated.Status == "eligible" &&
                    subclassMilestones.TryGetValue(parent, out var milestones) &&
                    NativeAdvancementEligibility.TryGetSubclassGrants(catalog, rule, parent, milestones,
                        completedClasses.GetValueOrDefault(parent), out var subclassGrants))
                {
                    required.Remove($"advancement.{parent}.subclass");
                    foreach (var featureId in subclassGrants)
                    {
                        if (catalog.TryGetById(featureId, out var directed) && directed is not null &&
                            NativeRecipientFeatureGrants.HasDeclaration(directed.Definition))
                        {
                            // Conventional selected options are a preview, not an immutable
                            // decision receipt. Preserve the selection source without guessing
                            // the acquisition-time decision level.
                            var track = request.Advancements.Single(a => a.ClassId == parent);
                            var identity = new NativeFeatureAcquisitionIdentity(featureId, parent,
                                track.OccurrenceId, Number(directed.Definition, "classLevel") ?? 0, option);
                            if (!recipientIdentities.Add(identity) ||
                                NativeRecipientFeatureGrants.Read(catalog, identity) is not { } acquisition)
                                Issue("recipient-feature-grant-invalid", featureId, "Selected recipient-aware acquisition is invalid or duplicated.");
                            else recipientAcquisitions.Add(acquisition);
                        }
                        else granted.Add(featureId);
                    }
                }
                else Issue("option-evaluation-unavailable", option,
                    string.Join(" ", evaluated.Requirements.Where(r => r.Status != "satisfied").Select(r => r.Detail)));
                continue;
            }
            if (rule.Category is "pact" or "patron" or "invocation" &&
                String(rule.Definition, "parentClass") != "class.warlock")
                Issue("option-parent-unavailable", option,
                    "This class option does not belong to the requested Warlock progression.");
            if (rule.Category is "pact" or "patron" &&
                Number(rule.Definition, "availableAtWarlockLevel") is int min &&
                completedClasses.GetValueOrDefault("class.warlock") < min)
                Issue("prerequisite-failed", option, "Warlock class level prerequisite not met.");
            else if (rule.Category == "invocation")
            {
                if (Number(rule.Definition, "minimumWarlockLevel") is int level &&
                    completedClasses.GetValueOrDefault("class.warlock") < level)
                    Issue("prerequisite-failed", option, "Warlock class level prerequisite not met.");
                var requiredPact = String(rule.Definition, "requiredPact");
                if (requiredPact is not null && !(request.SelectedOptions?.Contains(requiredPact) ?? false))
                    Issue("prerequisite-failed", option, "Required native pact has not been selected.");
                if (Number(rule.Definition, "cost") is int cost && cost >= 0)
                    invocationExpenditure = checked(invocationExpenditure + cost);
                else Issue("invocation-cost-unresolved", option, "No approved point cost exists.");
            }
            // A catalog entry's existence does not prove all its prerequisites or effects executable.
            if (rule.Category is not ("pact" or "patron" or "invocation"))
                Issue("option-evaluation-unavailable", option, "No normalized option eligibility evaluator for this kind.");
        }
        if (!advancementUnresolved && completedClasses.ContainsKey("class.warlock"))
        {
            if (invocationExpenditure < warlockInvocationBudget)
                required.Add($"advancement.class.warlock.invocations:{warlockInvocationBudget - invocationExpenditure}");
            if (invocationExpenditure > warlockInvocationBudget)
                Issue("invocation-budget-exceeded", "class.warlock",
                    "Selected invocations exceed the current native class level's elective budget.");
        }
        // Publish the existing option groups from the same evaluated state.
        // Keep legacy required-choice strings for compatibility; consumers
        // need not interpret them as class-specific UI instructions.
        if (!advancementUnresolved)
        {
            foreach (var track in request.Advancements)
            {
                if (subclassMilestones.ContainsKey(track.ClassId))
                    AddOptionGroup(track, "subclass", "Subclass", "subclass", "single",
                        required.Contains($"advancement.{track.ClassId}.subclass") ? 1 : 0);
                if (track.ClassId != "class.warlock") continue;
                AddOptionGroup(track, "patron", "Patron", "patron", "single",
                    required.Contains("advancement.class.warlock.patron") ? 1 : 0);
                AddOptionGroup(track, "pact", "Pact", "pact", "single",
                    required.Contains("advancement.class.warlock.pact") ? 1 : 0);
                AddOptionGroup(track, "invocation", "Invocation", "invocation", "numbered",
                    Math.Max(0, warlockInvocationBudget - invocationExpenditure),
                    warlockInvocationBudget, invocationExpenditure, replacementsPerLevel: 1);
            }
        }

        // Once the existing owner adopts the shared path, old class schedule
        // references must not allocate or present a second ASI for the same character.
        if (usesGeneralFeatProgression)
            granted.RemoveWhere(id => id == "class-feature.warlock.ability-score-improvement" ||
                id.StartsWith("class-feature.bard.ability-score-improvement-level-", StringComparison.Ordinal));

        // The current native ASI feature defines an entitlement/choice, not
        // an applied allocation. Do not silently treat creation scores as
        // fully composed after a class grants this unresolved improvement.
        var unallocatedAbilityImprovement = request.AbilityScoresAreBaseInputs &&
            !(improvementChoices is { Count: > 0 } && improvementChoices.All(choice => choice.Status == "resolved")) && granted.Any(id =>
            id == "class-feature.warlock.ability-score-improvement" ||
            (catalog.TryGetById(id, out var feature) && feature is not null &&
                Object(feature.Definition, "definition", out var definition) &&
                Object(definition, "mechanics", out var mechanics) &&
                String(mechanics, "kind") == "asi-or-eligible-feat"));
        foreach (var id in granted.ToArray())
            if (!catalog.TryGetById(id, out var feature) || feature is null ||
                feature.Category is not ("classFeature" or "subclassFeature") &&
                    (!progressionGrants.TryGetValue(id, out var earned) ||
                     String(feature.Definition, "parentClass") != earned.ClassId ||
                     Number(feature.Definition, "classLevel") != earned.Level))
            {
                granted.Remove(id);
                Issue("grant-definition-unavailable", id,
                    "Granted feature is absent from authoritative native class feature content.");
            }
        if (advancementUnresolved)
        {
            // A caller must never consume apparently valid class benefits from
            // only the accepted subset of a rejected advancement history.
            granted.Clear();
            recipientAcquisitions.Clear();
            resources.Clear();
            required.Clear();
            Issue("class-derived-results-withheld", "advancements",
                "Features, resources, and choices depend on the rejected advancement history.");
        }
        if (spellcasters > 1)
        {
            resources.RemoveAll(r => r.Id.StartsWith("resource.spell-slot.", StringComparison.Ordinal));
            Issue("multiclass-spell-slots-unsupported", "resources", "No approved multiclass casting combination evaluator.");
        }
        if (!advancementUnresolved && recipientResources.Length != 0)
        {
            foreach (var group in recipientResources.GroupBy(r => r.Id, StringComparer.Ordinal))
            {
                if (group.Count() != 1 || resources.Any(r => r.Id == group.Key))
                {
                    resources.RemoveAll(r => r.Id == group.Key);
                    Issue("recipient-resource-composition-unresolved", group.Key,
                        "Overlapping resource entitlements require an explicit owning rule.");
                }
                else
                {
                    var resource = group.Single();
                    resources.Add(Resource(resource.Id, resource.Maximum, resource.Recovery, resource.SpellLevel));
                }
            }
        }
        var combinedDice = CombinedHitDice();
        if (recipientPools.Length != 0 && combinedDice.Status != "resolved")
            Issue("recipient-hit-dice-unresolved", "hit-dice", combinedDice.Reason ?? "Recipient pools unavailable.");
        if (!advancementUnresolved && request.HitPointGains is not null &&
            request.HitPointGains.Count > 0 &&
            abilityMods.TryGetValue("constitution", out var constitution) && totalLevel > 0)
        {
            var count = request.HitPointGains.Count;
            if (count == totalLevel)
            {
                int? originBonus = request.OriginHitPointContribution is { } contribution
                    ? NativeOriginHitPointProgressionProjector.EvaluateBonus(contribution, totalLevel) : 0;
                if (recipientPools.Length != 0 && combinedDice.Status != "resolved")
                    values["hit-points.maximum"] = new("unsupported", null, "Recipient Hit Die pools unresolved.");
                else if (originBonus is null)
                {
                    Issue("origin-hit-point-contribution-unresolved", "hit-points.maximum",
                        "The supplied Origin HP contribution has an unsupported formula or invalid input.");
                    values["hit-points.maximum"] = new("unsupported", null, "Origin hit point contribution unresolved.");
                }
                else
                {
                    long addition = originBonus.Value + recipientLayers.Sum(l => (long)l.AdditionalHitPoints);
                    int? maximum = addition is >= int.MinValue and <= int.MaxValue
                        ? NativeStatisticArithmetic.MaximumHitPoints(request.HitPointGains.Values
                            .Concat(recipientPools.Select(p => p.BaseTotal)),
                            constitution, totalLevel + individualDice.Pools.Sum(p => p.Maximum), (int)addition)
                        : null;
                    if ((recipientPools.Length != 0 || recipientLayers.Any(l => l.AdditionalHitPoints != 0)) &&
                        maximum is < 1 or > 1000000) maximum = null;
                    if (maximum is null)
                    {
                        Issue("hit-point-overflow", "hit-points.maximum", "Combined hit points exceed the transport range.");
                        values["hit-points.maximum"] = new("unsupported", null, "Combined hit point calculation overflow.");
                    }
                    else values["hit-points.maximum"] = new("resolved", maximum.Value);
                }
            }
            else
                Issue("hit-point-history-incomplete", "hit-points", "Expected a gain for every class level.");
        }
        else if (advancementUnresolved)
            values["hit-points.maximum"] = new("unsupported", null,
                "Cannot calculate total HP with an unresolved advancement.");
        else if (totalLevel > 0)
            Issue("hit-point-input-required", "hit-points", "Per-level hit point gains required; no assumed dice rolls.");

        NativeConditionEffects.WithholdUnsupportedCharacterValues(catalog,
            conditionIds, values, issues, appliedConditionAbilities);
        if (unallocatedAbilityImprovement)
        {
            foreach (var key in values.Keys.Where(key => key.StartsWith("ability.", StringComparison.Ordinal) ||
                key.StartsWith("save.", StringComparison.Ordinal) || key == "initiative" ||
                key == "hit-points.maximum" || (key.StartsWith("ac.", StringComparison.Ordinal) && key != "ac.base") ||
                key.EndsWith(".total", StringComparison.Ordinal)).ToArray())
            {
                // Never replace a genuine unresolved native dependency with a
                // number. Only relabel already calculated pre-allocation values.
                if (request.IncludeProvisionalAbilityValues)
                {
                    if (values[key].Status == "resolved" && values[key].Value is int baseline)
                        values[key] = new("provisional", baseline,
                            "Calculated from saved scores and applied improvements; an earned ability improvement is outstanding.");
                }
                else
                    values[key] = new("unsupported", null, "Authoritative class ability improvement allocation is required.");
            }
            Issue("ability-improvement-allocation-unresolved", "advancements",
                "Creation scores do not establish the applied ASI or feat choice. Class level, proficiency, movement and independent resources remain available; opted-in provisional values exclude the outstanding allocation.");
        }
        return Finish(issues.Count == 0 ? "resolved" : "partial");

        void AddOptionGroup(NativeAdvancement track, string groupKey, string label, string kind,
            string mode, int openSlots, int? budget = null, int? spent = null,
            int? replacementsPerLevel = null)
        {
            var options = new List<NativeClassOptionCandidate>();
            for (var offset = 0; ; offset += 100)
            {
                ct.ThrowIfCancellationRequested();
                var page = catalog.Search(category: kind, offset: offset, limit: 100);
                foreach (var item in page.Items)
                    if (String(item.Definition, "parentClass") == track.ClassId)
                        options.Add(new(item.Id, item.Name,
                            budget.HasValue ? Number(item.Definition, "cost") : null));
                if (offset + page.Items.Length >= page.Total || page.Items.Length == 0) break;
            }
            var allowed = options.Select(option => option.Value).ToHashSet(StringComparer.Ordinal);
            classOptionGroups.Add(new(track.ClassId, track.OccurrenceId, track.Level,
                groupKey, label, kind, mode, openSlots,
                (request.SelectedOptions ?? []).Where(allowed.Contains).ToArray(), options,
                budget, spent, replacementsPerLevel));
        }

        NativeResource Resource(string id, int maximum, string recovery, int? spellLevel = null)
        {
            int? current = null;
            if (request.CurrentResources?.TryGetValue(id, out var used) == true)
            {
                if (used < 0 || used > maximum)
                    Issue("resource-out-of-range", id, "Resource current value is outside [0, maximum].");
                else current = used;
            }
            return new NativeResource(id, maximum, current, recovery, spellLevel);
        }

        void ProjectSkillGroup(string prefix,
            IReadOnlyDictionary<string, NativeSkillTraining>? training, int? prof)
        {
            if (training is null) return;
            foreach (var (id, state) in training)
            {
                ct.ThrowIfCancellationRequested();
                if (!catalog.TryGetById(id, out var rule) || rule is null ||
                    !string.Equals(rule.Category, prefix, StringComparison.Ordinal))
                {
                    Issue("unknown-training-identity", id, "Not a native skill or competency of this kind.");
                    continue;
                }
                if (state.Ranks < 0)
                {
                    Issue("negative-ranks", id, "Ranks can not be negative.");
                    continue;
                }
                // A binary earned proficiency remains independently visible
                // even if its numeric profile or composite is not executable.
                if (prefix == "skill")
                {
                    if (unresolvedSkillGrants.Contains(id) && !state.Proficient)
                    {
                        values[$"{id}.proficient"] = new("unsupported", null, "Earned Skill occurrence unresolved.");
                        values[$"{id}.total"] = new("unsupported", null, "Earned Skill occurrence unresolved.");
                        continue;
                    }
                    values[$"{id}.proficient"] = new("resolved", state.Proficient ? 1 : 0);
                }
                // Composite parents are evaluated from their independently calculated children.
                if (prefix == "skill" && unresolvedSkillModifiers.Contains(id))
                {
                    values[$"{id}.total"] = new("unsupported", null, "Earned Skill modifier composition unresolved.");
                    continue;
                }
                if (prefix == "skill" && Array(rule.Definition, "childSkills", out _)) continue;
                // Persistent Competency level has no proficiency contribution.
                // Skill ranks and Competency proficiency are retired native inputs.
                // Keep old transport fields readable without granting their effects.
                if (prefix == "competency")
                {
                    var level = NativeCompetencyRankNames.CapEffectiveLevel(state.Ranks);
                    values[$"{id}.level"] = new("resolved", level,
                        LevelName: NativeCompetencyRankNames.ForRank(level),
                        MaximumLevel: NativeCompetencyRankNames.MaximumLevel);
                    if (state.Ability is null)
                    {
                        values[$"{id}.total"] = new("unsupported", null,
                            "An activity-specific ability is required for this check modifier.");
                        continue;
                    }
                }
                var ability = state.Ability ?? String(rule.Definition, "defaultAbility");
                if (ability is null || !abilityMods.TryGetValue(ability, out var abilityValue))
                {
                    values[$"{id}.total"] = new("unsupported", null, "No approved governing ability for the selected facet.");
                    Issue("training-ability-unresolved", id, "An explicit ability/facet is required.");
                    continue;
                }
                var contribution = 0;
                if (prefix == "skill")
                {
                    var eligible = NativeSkillProficiencyContribution.IsEligibleLeaf(catalog, id);
                    var expertise = expertSkills.Contains(id);
                    var half = eligible && jackOfAllTrades && !state.Proficient;
                    var resolved = NativeSkillProficiencyContribution.Evaluate(prof, state.Proficient, expertise, half);
                    if (resolved is null)
                    {
                        values[$"{id}.total"] = new("unsupported", null, "Proficiency bonus unresolved.");
                        continue;
                    }
                    contribution = resolved.Value;
                    if (jackOfAllTrades || expertise)
                        values[$"{id}.proficiency-contribution"] = new("resolved", contribution);
                }
                var total = NativeStatisticArithmetic.TrainingTotal(abilityValue,
                    checked((prefix == "competency" ? NativeCompetencyRankNames.CapEffectiveLevel(state.Ranks) : 0) + contribution),
                    checked(state.MiscModifier +
                        (prefix == "skill" ? NativeArmorEffectReceiving.SkillPenalty(armorEffects, id) : 0)));
                values[$"{id}.total"] = new("resolved", total
                    ?? throw new OverflowException("Training total exceeds the transport range."));
            }
            // Composite children are calculated first, parent modifiers afterwards.
            if (prefix == "skill")
                foreach (var (id, state) in training)
                {
                    ct.ThrowIfCancellationRequested();
                    if (unresolvedSkillModifiers.Contains(id) ||
                        unresolvedSkillGrants.Contains(id) && !state.Proficient ||
                        !catalog.TryGetById(id, out var rule) || rule is null ||
                        !Array(rule.Definition, "childSkills", out var children)) continue;
                    var totals = new List<int>();
                    foreach (var child in children.EnumerateArray())
                    {
                        if (child.ValueKind != JsonValueKind.String ||
                            !values.TryGetValue($"{child.GetString()}.total", out var value) ||
                            value.Status != "resolved" || value.Value is null)
                        {
                            totals.Clear();
                            break;
                        }
                        totals.Add(value.Value.Value);
                    }
                    if (totals.Count == 0 || state.Proficient)
                    {
                        Issue("composite-unresolved", id,
                            "Composite requires resolved children and an approved parent proficiency policy.");
                        values[$"{id}.total"] = new("unsupported", null, "Composite components incomplete.");
                    }
                    else
                        values[$"{id}.total"] = new("resolved", checked(totals.Sum() / totals.Count + state.MiscModifier));
                }
        }

        NativeCharacterProjection Finish(string status)
        {
            var features = status == "invalid" ? null : ReadGrantedFeatures();
            if (features is not null)
            {
                var accepted = features.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
                granted.IntersectWith(accepted);
            }
            var equipment = features is null ? null : NativeEarnedClassEquipment.Project(catalog, features, request.ClassEquipmentSelections);
            var spellGrants = features is null ? null : NativeEarnedSpellAcquisitionGrants.Project(catalog, features);
            if (equipment is { Status: not "resolved" })
                Issue("class-equipment-grant-unresolved", "grantedFeatures", "Earned class equipment requires resolved native grants and choices.");
            if (features is not null && spellGrants is null)
                Issue("class-spell-acquisition-grant-unresolved", "grantedFeatures", "Earned class spell acquisition grant is unavailable.");
            if (status == "resolved" && issues.Count > 0) status = "partial";
            var inventory = status == "invalid" || request.InventoryOccurrences is null ? null :
                NativeInventoryResolver.Project(catalog, request.InventoryOccurrences);
            var encumbrance = status == "invalid" || request.Encumbrance is null ? null :
                NativeEncumbrance.Project(request.Encumbrance, inventory?.CarriedWeightPounds,
                    values.GetValueOrDefault("ability.strength.score") is { Status: "resolved", Value: int strength }
                        ? strength : null);
            var effectiveEquipment = status == "invalid" ? null :
                NativeCharacterEquipmentProjection.ProjectKnown(catalog, request, equipment,
                    values.GetValueOrDefault("advancement.total-level")?.Status == "resolved");
            inventory = NativeInventoryResolver.WithEquipmentCoverage(catalog, inventory,
                effectiveEquipment?.EstablishedEquipment, false, "known-sources");
            if (status != "invalid" && armorPreview is not null)
            {
                armorPreview = NativeArmorPreview.WithKnownTraining(armorPreview, inventory);
                if (armorPreview.Status == "unresolved")
                {
                    // Missing armor evidence can affect these outputs, but
                    // never erase the independent intrinsic Base AC.
                    foreach (var key in values.Keys.Where(key =>
                        (key.StartsWith("ac.", StringComparison.Ordinal) && key != "ac.base") ||
                        key == "movement.walk" || NativeArmorPreview.IsAffectedSkillTotal(catalog, key)).ToArray())
                        values[key] = new("unsupported", null, "Ordinary armor preview unresolved.");
                }
                if (armorPreview.Status == "training-unresolved")
                {
                    Issue("armor-training-unresolved", "inventory",
                        "Only a known-source subset is available; absence of training is not established.");
                    if (status == "resolved") status = "partial";
                }
            }
            if (status != "invalid" && shieldPreview?.Status == "unresolved")
                foreach (var key in new[] { "ac.normal", "ac.flat-footed", "movement.walk" })
                    if (values.ContainsKey(key))
                        values[key] = new("unsupported", null, "Ordinary shield preview unresolved.");
            if (encumbrance?.Status is "unresolved" or "invalid-input" or "assistance-required")
            {
                if (values.ContainsKey("movement.walk"))
                    values["movement.walk"] = new("unsupported", null, "Resolve carried load or applicable assistance.");
                Issue("encumbrance-unresolved", "inventory", "Resolve carried load or applicable assistance.");
                if (status == "resolved") status = "partial";
            }
            else if (encumbrance is { SpeedReductionFeet: > 0 } &&
                values.GetValueOrDefault("movement.walk")?.Status == "resolved" &&
                effectiveWalkBasis is int baseSpeed)
            {
                // Reuse the identical validated condition set. Fixed penalties
                // precede scaling, and speed never becomes negative.
                var speed = Math.Max(0, baseSpeed + (armorEffects?.SpeedAdjustmentFeet ?? 0) +
                    (shieldPreview?.SpeedAdjustmentFeet ?? 0) - encumbrance.SpeedReductionFeet);
                var adjusted = NativeConditionEffects.WalkSpeed(catalog, conditionIds, speed);
                values["movement.walk"] = adjusted.Result;
                foreach (var issue in adjusted.Issues)
                    if (!issues.Contains(issue)) issues.Add(issue);
                if (adjusted.Result.Status != "resolved" && status == "resolved") status = "partial";
            }
            var actions = status == "invalid" ? null :
                NativeOrdinaryAttackProjection.Attach(catalog,
                    NativeCharacterActions.Project(catalog, features ?? [], request.InventoryOccurrences, inventory),
                    inventory, armorPreview, values, request.ConditionIds ?? [], false, encumbrance);
            return new(1, catalog.RulesetId, catalog.Fingerprint,
            status, values.ToFrozenDictionary(StringComparer.Ordinal), granted.ToArray(),
            resources.OrderBy(r => r.Id, StringComparer.Ordinal).ToArray(), required.ToArray(),
            issues.OrderBy(i => i.Path, StringComparer.Ordinal).ThenBy(i => i.Code, StringComparer.Ordinal).ToArray(),
            status == "invalid" ? null : NativeTrainingPresentationCatalog.Read(catalog),
            status == "invalid" ? null : improvementChoices,
            features,
            status == "invalid" ? null : classSkillChoices,
            status == "invalid" ? null : skillDuplicateChoices,
            status == "invalid" ? null : effectiveSkillGrants,
            inventory, actions, status == "invalid" ? null : expertiseChoices,
            status == "invalid" ? null : CombinedHitDice(),
            status == "invalid" ? null : classOptionGroups.ToArray(),
            status == "invalid" ? null : classDecisionTracks.ToArray(),
            equipment, spellGrants, effectiveEquipment, status == "invalid" ? null : armorPreview,
            status == "invalid" ? null : shieldPreview, Encumbrance: encumbrance,
            RecipientFeatureAcquisitions: status == "invalid" || recipientAcquisitions.Count == 0
                ? null : recipientAcquisitions.ToArray(),
            GeneralFeatOpportunities: status != "invalid" &&
                values.GetValueOrDefault("advancement.total-level") is { Status: "resolved", Value: int featLevel }
                    ? NativeGeneralFeatProgression.Earned(catalog, featLevel) : null);
        }

        NativeHitDieEntitlementResult CombinedHitDice()
        {
            var ordinary = NativeHitDieEntitlements.Project(catalog, request);
            if (recipientPools.Length == 0) return ordinary;
            if (ordinary.Status != "resolved" || individualDice.Status != "resolved")
                return new("unresolved", [], "Ordinary or recipient Hit Die entitlements unavailable.");
            var combined = ordinary.Pools.Concat(individualDice.Pools).ToArray();
            return combined.Length <= 100 && combined.Select(p => p.OccurrenceId).Distinct(StringComparer.Ordinal).Count() == combined.Length
                ? new("resolved", combined) : new("unresolved", [], "Overlapping or excessive Hit Die entitlements.");
        }

        IReadOnlyDictionary<string, NativeSkillTraining> ComposeSourceSkillProficiencies(
            Dictionary<string, NativeSkillTraining> baseSkills, IReadOnlyCollection<string> classTargets,
            IReadOnlyList<NativeCharacterSkillProficiencyGrant> validGrants)
        {
            var additional = baseSkills.Where(pair => pair.Value.Proficient).Select(pair => pair.Key)
                .Concat(classTargets).Distinct(StringComparer.Ordinal).ToArray();
            var alternatives = request.SkillDuplicateSelections ?? new Dictionary<string, string>();
            var result = NativeCharacterTrainingComposer.ComposeSkillProficiencies(catalog,
                validGrants, alternatives, ct, additional,
                retainIndependentSelections: true);
            issues.AddRange(result.Issues);
            if (result.Status == "invalid")
                return baseSkills;
            var replacements = result.Replacements.ToDictionary(x => x.OccurrenceId,
                x => x.ReplacementSkillId, StringComparer.Ordinal);
            var pendingOccurrences = result.RequiredChoices.Select(choice => choice.OccurrenceId)
                .ToHashSet(StringComparer.Ordinal);
            effectiveSkillGrants = result.Grants.Where(grant => !pendingOccurrences.Contains(grant.OccurrenceId))
                .Select(grant => grant with
                { SkillId = replacements.GetValueOrDefault(grant.OccurrenceId) ?? grant.SkillId }).ToArray();
            var suppressed = (request.SuppressedSkillProficiencies ?? []).ToHashSet(StringComparer.Ordinal);
            foreach (var grant in effectiveSkillGrants)
                if (!suppressed.Contains(grant.SkillId))
                    baseSkills[grant.SkillId] = (baseSkills.GetValueOrDefault(grant.SkillId) ?? new()) with
                    { Proficient = true };
            NativeClassSkillOption[] Options(IEnumerable<string> ids) => ids.Select(id =>
                catalog.TryGetById(id, out var entity) && entity is not null ? new NativeClassSkillOption(id, entity.Name) : null)
                .OfType<NativeClassSkillOption>().ToArray();
            var choices = result.RequiredChoices.Select(choice =>
            {
                var grant = result.Grants.Single(x => x.OccurrenceId == choice.OccurrenceId);
                var selected = alternatives.GetValueOrDefault(choice.OccurrenceId);
                return new NativeSkillDuplicateSelection(choice.OccurrenceId, grant.SourceId, choice.OriginalSkillId,
                    selected is not null ? "invalid" : "incomplete", Options(choice.EligibleSkillIds), selected);
            }).ToList();
            // Offer legal edits to already resolved alternatives, not only the
            // incomplete slots. Remove all other currently occupied targets.
            if (result.Replacements.Count > 0)
            {
                var occupied = effectiveSkillGrants.Select(grant => grant.SkillId).Concat(additional)
                    .ToHashSet(StringComparer.Ordinal);
                var eligible = new List<string>();
                for (var offset = 0; ; offset += 100)
                {
                    var page = catalog.Search(category: "skill", offset: offset, limit: 100);
                    eligible.AddRange(page.Items.Where(item =>
                        !item.Definition.TryGetProperty("selectable", out var flag) || flag.ValueKind != JsonValueKind.False)
                        .Select(item => item.Id));
                    if (offset + page.Items.Length >= page.Total) break;
                }
                foreach (var replacement in result.Replacements)
                {
                    var grant = result.Grants.Single(x => x.OccurrenceId == replacement.OccurrenceId);
                    choices.Add(new(replacement.OccurrenceId, grant.SourceId, replacement.OriginalSkillId,
                        "resolved", Options(eligible.Where(id => !occupied.Contains(id) || id == replacement.ReplacementSkillId)),
                        replacement.ReplacementSkillId));
                }
            }
            skillDuplicateChoices = choices;
            return baseSkills;
        }

        IReadOnlyList<NativeGrantedFeaturePresentation> ReadGrantedFeatures()
        {
            // Only validated progression grants belong here. A chosen option
            // is not automatically an earned feature, nor does descriptive
            // publication imply that its numerical effects are implemented.
            var entries = new List<NativeGrantedFeaturePresentation>();
            foreach (var id in granted)
            {
                if (!catalog.TryGetById(id, out var feature) || feature is null)
                    continue;
                var definition = feature.Definition;
                var source = String(definition, "parentClass");
                var description = String(definition, "description");
                if (Object(definition, "definition", out var body))
                    description ??= String(body, "description");
                var level = Number(definition, "classLevel");
                var occurrence = request.Advancements.FirstOrDefault(a => a.ClassId == source)?.OccurrenceId;
                if (progressionGrants.TryGetValue(id, out var grant))
                {
                    if (source is not null && source != grant.ClassId || level is not null && level != grant.Level)
                    {
                        Issue("class-feature-provenance-invalid", id, "Authored ownership or acquisition level conflicts with the earned progression.");
                        continue;
                    }
                    source = grant.ClassId;
                    occurrence = grant.OccurrenceId;
                    level = grant.Level;
                }
                entries.Add(new(id, feature.Name, feature.Category, source, level, description,
                    ParentFeatureId: String(definition, "parentFeatureId"), ClassOccurrenceId: occurrence,
                    ExecutionDependencies: NativeFeatureExecutionPresentation.Read(definition)));
            }
            var byId = entries.ToDictionary(f => f.Id, StringComparer.Ordinal);
            return entries.Where(feature =>
            {
                var seen = new HashSet<string>(StringComparer.Ordinal) { feature.Id };
                var cursor = feature;
                while (cursor.ParentFeatureId is string parentId)
                {
                    if (!seen.Add(parentId) || !byId.TryGetValue(parentId, out var parent) ||
                        feature.ClassOccurrenceId is null || parent.ClassOccurrenceId != feature.ClassOccurrenceId ||
                        parent.SourceId != feature.SourceId || parent.AcquisitionLevel is null ||
                        cursor.AcquisitionLevel is null || parent.AcquisitionLevel > cursor.AcquisitionLevel)
                    {
                        Issue("class-feature-ancestry-invalid", feature.Id, "Earned feature hierarchy is missing, cyclic, or outside its class progression.");
                        return false;
                    }
                    cursor = parent;
                }
                return true;
            }).ToArray();
        }
    }

    /// <summary>
    /// Evaluate each actual earned improvement occurrence, in class-level order.
    /// The native feature supplies allowed distributions and its own maximum.
    /// No feat effects, multiclass order, or unknown ability policy is invented.
    /// </summary>
    private (IReadOnlyDictionary<string, int> Scores, IReadOnlyList<NativeAbilityImprovementChoice> Choices)
        ResolveAbilityImprovements(NativeCharacterRequest request, CancellationToken ct)
    {
        var scores = new Dictionary<string, int>(request.AbilityScores, StringComparer.Ordinal);
        var choices = new List<NativeAbilityImprovementChoice>();
        foreach (var advancement in request.Advancements)
        {
            ct.ThrowIfCancellationRequested();
            if (advancement is null || advancement.Level < 1 || advancement.Level > 1000 ||
                string.IsNullOrWhiteSpace(advancement.OccurrenceId) || string.IsNullOrWhiteSpace(advancement.ClassId) ||
                !catalog.TryGetById(advancement.ClassId, out var entity) || entity is null ||
                Boolean(entity.Definition, "selectable") == false ||
                !Object(entity.Definition, "definition", out var definition) ||
                !Array(definition, "progression", out var rows)) continue;
            foreach (var row in rows.EnumerateArray().Where(r => Number(r, "level") is > 0)
                .OrderBy(r => Number(r, "level")))
            {
                var level = Number(row, "level")!.Value;
                if (level > advancement.Level || !Array(row, "featureGrants", out var grants)) continue;
                foreach (var grant in grants.EnumerateArray())
                {
                    if (grant.ValueKind != JsonValueKind.String ||
                        !catalog.TryGetById(grant.GetString()!, out var feature) || feature is null ||
                        NativeRecipientFeatureGrants.HasDeclaration(feature.Definition) ||
                        !Object(feature.Definition, "definition", out var featureDefinition) ||
                        !Object(featureDefinition, "mechanics", out var mechanics) ||
                        String(mechanics, "kind") != "asi-or-eligible-feat") continue;
                    var key = advancement.OccurrenceId + ":" + level;
                    var selected = request.AbilityImprovements?.GetValueOrDefault(key);
                    var options = new List<NativeAbilityImprovementOption>();
                    // Multiple classes have no approved order for cumulative
                    // allocation. Preserve the required occurrence but withhold it.
                    var hasDistribution = Array(mechanics, "abilityIncreaseOptions", out var distributions) ||
                        Array(mechanics, "abilityOptions", out distributions);
                    var maximum = Number(mechanics, "permanentMaximum");
                    var noPermanentMaximum = Boolean(mechanics, "noPermanentAbilityMaximum") == true ||
                        mechanics.TryGetProperty("permanentMaximum", out var cap) && cap.ValueKind == JsonValueKind.Null;
                    if (request.Advancements.Count == 1 && hasDistribution &&
                        (maximum is > 0 || noPermanentMaximum))
                    {
                        var limit = Math.Min(maximum ?? 1000, 1000);
                        bool Fits(string ability, int increment) =>
                            scores.TryGetValue(ability, out var score) && score >= 0 && score <= limit - increment;
                        bool Allows(params int[] distribution) => distributions.EnumerateArray().Any(value =>
                            value.ValueKind == JsonValueKind.Array &&
                            value.GetArrayLength() == distribution.Length &&
                            value.EnumerateArray().Zip(distribution).All(pair =>
                                pair.First.ValueKind == JsonValueKind.Number &&
                                pair.First.TryGetInt32(out var amount) && amount == pair.Second));
                        string Label(string ability) => char.ToUpperInvariant(ability[0]) + ability[1..];
                        for (var i = 0; i < AbilityKeys.Length; i++)
                        {
                            var first = AbilityKeys[i];
                            if (Allows(2) && Fits(first, 2))
                                options.Add(new(first + "," + first, "+2 " + Label(first)));
                            if (!Allows(1, 1) || !Fits(first, 1)) continue;
                            for (var j = i + 1; j < AbilityKeys.Length; j++)
                            {
                                var second = AbilityKeys[j];
                                if (Fits(second, 1))
                                    options.Add(new(first + "," + second, "+1 " + Label(first) + ", +1 " + Label(second)));
                            }
                        }
                    }
                    var valid = options.Any(option => option.Value == selected);
                    // Missing or invalid choices do not partially establish a
                    // final score. The caller below withholds dependent totals.
                    if (valid)
                        foreach (var ability in selected!.Split(',')) scores[ability]++;
                    choices.Add(new(key, advancement.ClassId, level,
                        valid ? "resolved" : options.Count == 0 ? "source-unavailable" :
                        selected is null ? "incomplete" : "invalid", options, selected));
                }
            }
        }
        return (scores, choices);
    }

    private static bool Object(JsonElement element, string name, out JsonElement result)
    {
        result = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out result) &&
               result.ValueKind == JsonValueKind.Object;
    }
    private static bool Array(JsonElement element, string name, out JsonElement result)
    {
        result = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out result) &&
               result.ValueKind == JsonValueKind.Array;
    }
    private static int? Number(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var p) &&
        p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) ? n : null;
    private static bool? Boolean(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var p) &&
        p.ValueKind is JsonValueKind.True or JsonValueKind.False ? p.GetBoolean() : null;
    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var p) &&
        p.ValueKind == JsonValueKind.String ? p.GetString() : null;
}
