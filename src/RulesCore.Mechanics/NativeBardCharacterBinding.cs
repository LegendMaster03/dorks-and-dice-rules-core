using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>
/// The owning host must verify the authenticated character, current character
/// revision, raw (not previously composed) training inputs, and saved artistic
/// advancement history, including its acquisition-time catalog and training.
/// No permissive default authority is provided. This is not a client DTO.
/// </summary>
public interface INativeBardCharacterAuthority
{
    bool Authorizes(string characterId, NativeCharacterRequest primary,
        NativeBardArtisticAdvancementState artistic);

    // The host must verify each selection was earned at its actual milestone
    // with qualifying proficiency at that time. A current total cannot prove
    // historical eligibility. Existing authorities deny selections by default.
    bool AuthorizesExpertise(string characterId, NativeCharacterRequest primary,
        NativeBardArtisticAdvancementState artistic,
        IReadOnlyDictionary<string, string> selections) => false;
}

/// <summary>
/// Resolved denotes the artistic binding, not completion of all numeric
/// projection or effect execution. The ordinary projection may be partial.
/// Expression and Technique identities are separate from class feature IDs.
/// </summary>
public sealed record NativeBardCharacterProjection(
    string Status, NativeCharacterProjection? Character,
    string? ExpressionId, IReadOnlyList<string> TechniqueIds,
    IReadOnlyList<NativeIssue> Issues,
    NativeCastingMethodGrantOccurrence? MethodGrant = null, string? SpecializationId = null);

public static class NativeBardCharacterBinding
{
    private const string Bard = "class.bard";
    private const string ExpressionChoice = "advancement.class.bard.artistic-expression";

    /// <summary>
    /// Bind a verified, saved artistic history to exactly one actual class
    /// occurrence before passing distinct earned training to the native
    /// projector. This does not save or advance the character. The ordinary
    /// public projector has no parameter that accepts the artistic history.
    /// </summary>
    public static NativeBardCharacterProjection Project(NativeCatalogSnapshot catalog,
        string characterId, NativeCharacterRequest primary,
        NativeBardArtisticAdvancementState artistic, INativeBardCharacterAuthority authority,
        CancellationToken ct = default,
        IReadOnlyDictionary<string, string>? expertiseSelections = null) =>
        ProjectCore(catalog, characterId, primary, artistic, authority, ct, expertiseSelections, null, null);

    /// <summary>After the existing owner restores and verifies every earned
    /// recipient acquisition receipt, reuse the same artistic binding and
    /// ordinary Character Projector for independently applicable personal
    /// grants. This cannot acquire a specialization or advance the character.</summary>
    public static NativeBardCharacterProjection ProjectWithRestoredRecipients(NativeCatalogSnapshot catalog,
        string characterId, long characterRevision, NativeCharacterRequest primary,
        NativeBardArtisticAdvancementState artistic, INativeBardCharacterAuthority authority,
        NativeVerifiedRecipientAcquisitionProjection verified, CancellationToken ct = default,
        IReadOnlyDictionary<string, string>? expertiseSelections = null) =>
        verified.ClassId != Bard || verified.ClassOccurrenceId != artistic.ClassOccurrenceId
            ? new("invalid", null, null, [], [new("recipient-acquisition-scope-invalid", "advancement.class.bard",
                "Exact owner-restored artistic recipient evidence is required.")])
            : ProjectWithRestoredRecipients(catalog, characterId, characterRevision, primary, artistic, authority,
                [verified], ct, expertiseSelections);

    /// <summary>Compose the ordinary character and the verified artistic
    /// history once over all receipt-restored class tracks. A pending level
    /// may preserve its preceding acquisitions, never acquire its candidates.</summary>
    public static NativeBardCharacterProjection ProjectWithRestoredRecipients(NativeCatalogSnapshot catalog,
        string characterId, long characterRevision, NativeCharacterRequest primary,
        NativeBardArtisticAdvancementState artistic, INativeBardCharacterAuthority authority,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> verified, CancellationToken ct = default,
        IReadOnlyDictionary<string, string>? expertiseSelections = null, Guid? pendingClassOccurrenceId = null,
        NativeRestoredRecipientFeats? restoredFeats = null)
    {
        var pending = pendingClassOccurrenceId?.ToString("D");
        if (!Guid.TryParseExact(characterId, "D", out var owner) ||
            NativeRecipientFeatAcquisition.Combine(catalog, owner, characterRevision, verified, restoredFeats)
                is not { } all || primary.Advancements is null ||
            pending is not null && primary.Advancements.Count(a => a is not null && a.OccurrenceId == pending) != 1 ||
            verified.Any(v => !primary.Advancements.Any(a => a is not null && a.ClassId == v.ClassId &&
                a.OccurrenceId == v.ClassOccurrenceId && a.Level == v.ClassLevel + (a.OccurrenceId == pending ? 1 : 0))) ||
            verified.Any(v => v.ClassId == Bard && (v.ClassOccurrenceId != artistic.ClassOccurrenceId ||
                artistic.Levels.Count != v.ClassLevel + (v.ClassOccurrenceId == pending ? 1 : 0))) ||
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, characterRevision, all)
                is not { } acquired)
            return new("invalid", null, null, [], [new("recipient-acquisition-scope-invalid", "advancement.class.bard",
                "Exact owner-restored class recipient evidence is required.")]);
        return ProjectCore(catalog, characterId, primary, artistic, authority, ct, expertiseSelections,
            NativeCompanionRecipientBinding.ResolveIndependentCharacter(characterId, acquired), all,
            restoredFeats?.UsesGeneralFeatProgression == true);
    }

    private static NativeBardCharacterProjection ProjectCore(NativeCatalogSnapshot catalog,
        string characterId, NativeCharacterRequest primary,
        NativeBardArtisticAdvancementState artistic, INativeBardCharacterAuthority authority,
        CancellationToken ct, IReadOnlyDictionary<string, string>? expertiseSelections,
        NativeRecipientGrantResolution? restoredRecipients, IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection>? restoredScopes,
        bool usesGeneralFeatProgression = false)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(authority);
        NativeBardCharacterProjection Invalid(string code, string detail) =>
            new("invalid", null, null, [], [new(code, "advancement.class.bard", detail)]);

        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(characterId) || primary is null ||
            artistic is null || primary.Advancements is null || artistic.Levels is null ||
            primary.RulesetId != catalog.RulesetId || primary.Fingerprint != catalog.Fingerprint)
            return Invalid("bard-binding-invalid", "A character, current catalog, and saved artistic history are required.");

        if (!catalog.TryGetById(Bard, out var definition) || definition is null ||
            definition.Definition.TryGetProperty("selectable", out var flag) &&
            flag.ValueKind == JsonValueKind.False)
            return Invalid("class-not-selectable", "Bard is not available for character advancement.");

        var advancements = primary.Advancements.Where(a => a is not null && a.ClassId == Bard).ToArray();
        if (advancements.Length != 1 || advancements[0].OccurrenceId != artistic.ClassOccurrenceId ||
            advancements[0].Level != artistic.Levels.Count || advancements[0].Level is < 1 or > 20)
            return Invalid("bard-occurrence-mismatch", "Saved artistic history must match the attained Bard occurrence and level.");

        bool IsArtisticId(string? id) => id is not null &&
            (id.StartsWith("artistic-expression.bard.", StringComparison.Ordinal) ||
             id.StartsWith("artistic-technique.bard.", StringComparison.Ordinal) ||
             id.StartsWith("artistic-specialization.bard.", StringComparison.Ordinal) ||
             id.StartsWith("artistic-specialization-feature.bard.", StringComparison.Ordinal));
        bool IsArtisticOccurrence(string? id) => id is not null &&
            id.StartsWith(artistic.ClassOccurrenceId + ":artistic-training:", StringComparison.Ordinal);
        if (primary.SelectedOptions?.Any(IsArtisticId) == true ||
            primary.EarnedCompetencyTraining?.Any(g => g is null ||
                IsArtisticId(g.SourceId) || IsArtisticOccurrence(g.OccurrenceId)) == true ||
            primary.EarnedSkillProficiencies?.Any(g => g is null ||
                IsArtisticId(g.SourceId) || IsArtisticOccurrence(g.OccurrenceId)) == true)
            return Invalid("bard-training-already-composed",
                "Artistic choices and grants must come from the saved artistic history only.");

        if (!authority.Authorizes(characterId, primary, artistic))
            return Invalid("bard-history-unauthorized", "The host did not authorize the character and occurrence history.");

        if (expertiseSelections is not null &&
            (expertiseSelections.Count > 4 || expertiseSelections.Any(p =>
                string.IsNullOrWhiteSpace(p.Key) || p.Key.Length > 200 ||
                string.IsNullOrWhiteSpace(p.Value) || p.Value.Length > 160)))
            return Invalid("bard-expertise-input-invalid", "Bounded distinct Expertise selections are required.");
        // Detach the verified selections before projection; do not allow a
        // caller to mutate the dictionary between authority and calculation.
        var verifiedExpertise = expertiseSelections?.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (verifiedExpertise is { Count: > 0 } &&
            !authority.AuthorizesExpertise(characterId, primary, artistic, verifiedExpertise))
            return Invalid("bard-expertise-unauthorized", "The host did not authorize the earned Expertise selections.");

        var training = NativeBardArtisticAdvancement.ProjectTraining(catalog, artistic);
        if (training.Status != "resolved")
            return Invalid("bard-history-invalid", training.Reason ?? "Saved artistic training is invalid.");
        if (training.CompetencyGrants.Count > 0 && primary.Competencies is null)
            return Invalid("bard-training-input-required", "Supply the ordinary allocated Competency map.");

        var composed = primary with
        {
            EarnedCompetencyTraining = training.CompetencyGrants.Count == 0
                ? primary.EarnedCompetencyTraining
                : (primary.EarnedCompetencyTraining ?? []).Concat(training.CompetencyGrants).ToArray(),
            EarnedSkillProficiencies = training.SkillGrants.Count == 0
                ? primary.EarnedSkillProficiencies
                : (primary.EarnedSkillProficiencies ?? []).Concat(training.SkillGrants).ToArray()
        };
        var projector = new NativeCharacterProjector(catalog);
        var projection = restoredRecipients is null
            ? projector.ProjectWithVerifiedExpertise(composed, verifiedExpertise, ct)
            : projector.ProjectWithRecipientGrants(composed, characterId, restoredRecipients, verifiedExpertise, ct, usesGeneralFeatProgression);
        if (projection.Status == "invalid" ||
            !projection.RequiredChoices.Contains(ExpressionChoice, StringComparer.Ordinal))
            return Invalid("bard-progression-unresolved", "The native projector did not accept the Bard progression.");

        // The verified binding alone may add earned artistic identities.
        // Ordinary feature/action presentation consumes the same grant list;
        // no separate Bard UI or client-asserted choice becomes a grant.
        var presentations = ReadArtisticPresentations(catalog, artistic, training, out var presentationError);
        if (presentations is null)
            return Invalid(presentationError!, "An earned artistic definition or specialization progression is unavailable.");
        var recipientAcquisitions = (projection.RecipientFeatureAcquisitions ?? []).ToList();
        if (!AppendArtisticRecipients(catalog, presentations, recipientAcquisitions))
            return Invalid("recipient-feature-grant-invalid", "Verified artistic recipient grant is unavailable.");
        if (restoredScopes is not null && !restoredScopes.Where(v => v.NonClass is null).SelectMany(v => v.Acquisitions).Select(a => a.Identity).ToHashSet()
            .SetEquals(recipientAcquisitions.Where(a => restoredScopes.Any(v => v.ClassId == a.Identity.SourceId &&
                v.ClassOccurrenceId == a.Identity.ClassOccurrenceId && a.Identity.AcquisitionLevel <= v.ClassLevel &&
                (a.Identity.DecisionAcquisitionLevel is null || a.Identity.DecisionAcquisitionLevel <= v.ClassLevel)))
                .Select(a => a.Identity)))
            return Invalid("recipient-acquisition-history-invalid", "Restored evidence must match actual earned class acquisitions.");
        if (restoredScopes is not null && Guid.TryParseExact(characterId, "D", out var owner) &&
            restoredScopes.FirstOrDefault() is { } scope &&
            NativeCompanionRecipientBinding.ReadAcquisitions(catalog, owner, scope.CharacterRevision, restoredScopes) is { } canonical)
            recipientAcquisitions.AddRange(canonical.Where(a => a.Identity.NonClass is not null));
        var featureIds = projection.FeatureIds.Concat(presentations.Select(p => p.Id)).Distinct(StringComparer.Ordinal).ToArray();
        var allFeatures = (projection.GrantedFeatures ?? []).Concat(presentations).ToArray();
        projection = projection with
        {
            FeatureIds = featureIds,
            GrantedFeatures = allFeatures,
            RecipientFeatureAcquisitions = recipientAcquisitions.Count == 0 ? null : recipientAcquisitions.ToArray(),
            ActionProjection = NativeCharacterActions.Project(catalog, allFeatures,
                composed.InventoryOccurrences, projection.Inventory),
            RequiredChoices = projection.RequiredChoices.Where(id => id != ExpressionChoice).ToArray()
        };
        // Resolve authored qualifications only from verified bound grants.
        var equipment = NativeEarnedClassEquipment.Project(catalog, projection.GrantedFeatures!,
            composed.ClassEquipmentSelections);
        // An earned feature and its independently configurable equipment
        // choices are different facts. Do not erase verified acquisition
        // history merely because a later equipment selection is incomplete.
        if (equipment.Status == "invalid")
            return Invalid("class-equipment-grant-unresolved", "Earned class equipment source identity is unavailable.");
        var effectiveEquipment = NativeCharacterEquipmentProjection.ProjectKnown(catalog, composed, equipment,
            projection.Values.GetValueOrDefault("advancement.total-level")?.Status == "resolved");
        projection = projection with
        {
            EarnedClassEquipment = equipment,
            EffectiveEquipment = effectiveEquipment,
            Issues = equipment.Status == "resolved" ? projection.Issues : projection.Issues
                .Concat(equipment.Issues).Append(new NativeIssue("class-equipment-grant-unresolved",
                    "grantedFeatures", "Earned class equipment choices require review.")).Distinct().ToArray(),
            Inventory = NativeInventoryResolver.WithEquipmentCoverage(catalog, projection.Inventory,
                effectiveEquipment.EstablishedEquipment, false, "known-sources")
        };
        // The initial primary projection predates the independently restored
        // artistic history. Refresh binary armor coverage from the same
        // established source subset; in particular Slow Cooking can prove
        // Heavy Armor proficiency without requiring all other sources.
        if (projection.ArmorPreview is { Status: "resolved" or "training-unresolved" } armor)
        {
            var refreshed = NativeArmorPreview.WithKnownTraining(armor with
            {
                Status = "training-unresolved", Proficient = null,
                AttackRollAdjustment = null, AffectedSkillDisadvantage = null
            }, projection.Inventory);
            var armorIssues = projection.Issues.Where(issue => issue.Code != "armor-training-unresolved").ToList();
            if (refreshed.Status == "training-unresolved")
                armorIssues.Add(new("armor-training-unresolved", "inventory",
                    "Only a known-source subset is available; absence of training is not established."));
            projection = projection with
            {
                ArmorPreview = refreshed, Issues = armorIssues.OrderBy(i => i.Path, StringComparer.Ordinal)
                    .ThenBy(i => i.Code, StringComparer.Ordinal).ToArray(),
                Status = projection.Status == "resolved" && refreshed.Status == "training-unresolved"
                    ? "partial" : projection.Status
            };
        }
        var spellGrants = NativeEarnedSpellAcquisitionGrants.Project(catalog, projection.GrantedFeatures!);
        if (spellGrants is null)
            return Invalid("class-spell-acquisition-grant-unresolved", "Earned class spell acquisition grant is unavailable.");
        projection = projection with { EarnedSpellAcquisitionGrants = spellGrants };
        // Initiations belong to the earned Singing Expression, not every
        // Bard. Use the ordinary current-resource input/recovery contract.
        if (artistic.ExpressionId == NativeBardSinging.ExpressionId)
        {
            var maximum = NativeBardIndependentMechanics.SingingInitiationMaximum(advancements[0].Level);
            int? current = null;
            if (primary.CurrentResources?.TryGetValue(NativeBardSinging.ResourceId, out var saved) == true)
            {
                if (saved < 0 || saved > maximum)
                    return Invalid("resource-out-of-range", "Singing initiations are outside the earned maximum.");
                current = saved;
            }
            projection = projection with { Resources = projection.Resources.Append(
                new NativeResource(NativeBardSinging.ResourceId, maximum, current, "long-rest")).ToArray() };
        }
        // Only this verified, acquisition-bound history produces the method
        // grant. The shared magic resolver reads the canonical method identity.
        var methodGrant = new NativeCastingMethodGrantOccurrence(artistic.ExpressionId,
            artistic.ClassOccurrenceId + ":artistic-expression:1", Bard, artistic.ClassOccurrenceId, 1);
        return new("resolved", projection, artistic.ExpressionId, training.TechniqueIds, [], methodGrant, training.SpecializationId);
    }

    // This is a read-only catalog candidate description for an already
    // restored artistic history. The host still compares exact acquisition
    // identities against each previously committed receipt. It does not
    // authorize an artistic decision or materialize any grant.
    public static IReadOnlyList<NativeRecipientFeatureAcquisition>? ReadArtisticRecipientCandidates(
        NativeCatalogSnapshot catalog, NativeBardArtisticAdvancementState artistic)
    {
        var training = NativeBardArtisticAdvancement.ProjectTraining(catalog, artistic);
        if (training.Status != "resolved") return null;
        var presentations = ReadArtisticPresentations(catalog, artistic, training, out _);
        var recipients = new List<NativeRecipientFeatureAcquisition>();
        return presentations is not null && AppendArtisticRecipients(catalog, presentations, recipients)
            ? recipients.AsReadOnly() : null;
    }

    private static List<NativeGrantedFeaturePresentation>? ReadArtisticPresentations(NativeCatalogSnapshot catalog,
        NativeBardArtisticAdvancementState artistic, NativeBardArtisticTrainingProjection training, out string? error)
    {
        error = null;
        var artisticIds = new[] { artistic.ExpressionId }.Concat(training.TechniqueIds)
            .Concat(training.SpecializationId is string specialization ? new[] { specialization } : Array.Empty<string>()).ToArray();
        var presentations = new List<NativeGrantedFeaturePresentation>();
        foreach (var id in artisticIds)
        {
            if (!catalog.TryGetById(id, out var entity) || entity is null ||
                entity.Category is not ("artistic-expression" or "artistic-technique" or "artistic-specialization"))
                { error = "bard-grant-unavailable"; return null; }
            var level = id == artistic.ExpressionId ? 1 :
                artistic.Levels.Single(row => row.TechniqueId == id || row.SpecializationId == id).BardLevel;
            var description = entity.Definition.TryGetProperty("description", out var desc) &&
                desc.ValueKind == JsonValueKind.String ? desc.GetString() : null;
            presentations.Add(new(id, entity.Name, entity.Category, Bard, level, description,
                ParentFeatureId: id == artistic.ExpressionId ? null : artistic.ExpressionId,
                ClassOccurrenceId: artistic.ClassOccurrenceId,
                AcquisitionDecisionId: NativeBardAcquisition.DecisionId, DecisionAcquisitionLevel: level,
                ExecutionDependencies: NativeFeatureExecutionPresentation.Read(entity.Definition)));
        }
        var specializationFeatures = NativeBardSpecializationProgression.Project(catalog,
            artistic.ExpressionId, training.SpecializationId,
            training.SpecializationId is string selected
                ? artistic.Levels.Single(row => row.SpecializationId == selected).BardLevel : null,
            artistic.Levels.Count);
        if (specializationFeatures.Status != "resolved")
            { error = "bard-specialization-progression-unresolved"; return null; }
        presentations.AddRange(specializationFeatures.Features.Select(feature => feature with
        {
            ClassOccurrenceId = artistic.ClassOccurrenceId,
            AcquisitionDecisionId = NativeBardAcquisition.DecisionId,
            DecisionAcquisitionLevel = artistic.Levels.Single(row => row.SpecializationId == feature.ParentFeatureId).BardLevel
        }));
        return presentations;
    }

    private static bool AppendArtisticRecipients(NativeCatalogSnapshot catalog,
        List<NativeGrantedFeaturePresentation> presentations, List<NativeRecipientFeatureAcquisition> recipientAcquisitions)
    {
        foreach (var presentation in presentations.ToArray())
        {
            if (!catalog.TryGetById(presentation.Id, out var entity) || entity is null ||
                !NativeRecipientFeatureGrants.HasDeclaration(entity.Definition)) continue;
            if (presentation.SourceId is not string source || presentation.ClassOccurrenceId is not string occurrence ||
                presentation.AcquisitionLevel is not int acquisitionLevel ||
                NativeRecipientFeatureGrants.Read(catalog, new(presentation.Id, source, occurrence,
                    acquisitionLevel, presentation.AcquisitionDecisionId, presentation.DecisionAcquisitionLevel)) is not { } acquisition ||
                recipientAcquisitions.Any(a => a.Identity == acquisition.Identity))
                return false;
            recipientAcquisitions.Add(acquisition);
            presentations.Remove(presentation);
        }
        return true;
    }
}
