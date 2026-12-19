using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

// Shared class-decision wire contract. The owner service independently
// reloads primary inputs and earned history; this endpoint is never a
// public proposal-to-grant operation.
public sealed record NativeClassDecisionRequest(Guid ActorId, Guid CharacterId,
    long CharacterRevision, long OriginRevision, string RulesetId, string Fingerprint, string ClassId,
    Guid? ExistingOccurrenceId, Guid ProposedOccurrenceId, int TargetLevel,
    IReadOnlyDictionary<string, string> Selections, NativeCharacterRequest Primary,
    IReadOnlyList<NativeEarnedDecisionHistory> History,
    string Operation = "advance", NativeBoundResourceAction? ResourceAction = null,
    IReadOnlyList<NativeOtherClassDecisionHistory>? OtherClassHistories = null,
    NativeGeneralFeatHistory? GeneralFeatHistory = null);
// Other committed class tracks are independently restored, not inferred
// from Primary's candidate progression or the target track's receipts.
public sealed record NativeOtherClassDecisionHistory(string ClassId, Guid OccurrenceId, int ClassLevel,
    IReadOnlyList<NativeEarnedDecisionHistory> History);
public sealed record NativeBoundResourceAction(string ResourceId, int? Spend, NativeRecoveryEvent? Rest);
public sealed record NativeEarnedDecisionHistory(int ClassLevel, IReadOnlyList<NativeBardAcquisitionDecision> Decisions);
public sealed record NativeAcquisitionChoiceOption(string Value, string DisplayName, string Status);
public sealed record NativeAcquisitionChoiceGroup(string Key, string DisplayName,
    IReadOnlyList<NativeAcquisitionChoiceOption> Options, string? SelectedValue = null);
public sealed record NativeClassDecisionResult(string Status, NativeBardAcquisitionPlan? Plan = null,
    IReadOnlyList<NativeAcquisitionChoiceGroup>? Choices = null,
    NativeCharacterProjection? Projection = null, NativeResourceChange? ResourceChange = null,
    NativeVerifiedRecipientAcquisitionProjection? VerifiedRecipientAcquisitions = null,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection>? VerifiedRecipientScopes = null);

public sealed record NativeRecipientAcquisitionDecision(IReadOnlyList<NativeFeatureAcquisitionIdentity> Acquisitions)
{
    public const string DecisionId = "recipient-feature-acquisition";
}

public static class NativeClassDecisionPlanner
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? value) => value is { Length: > 0 and <= 256 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    // Called exclusively through the established Site-delegated mechanics ingress.
    // Sheet supplies its server-loaded source snapshot; the planner checks structure
    // and restores earned history against the current catalog. It never commits.
    public static NativeClassDecisionRequest? Validate(Guid actor, NativeClassDecisionRequest p,
        string ruleset, string fingerprint)
    {
        if (p is null || actor == Guid.Empty || p.ActorId != actor || p.CharacterId == Guid.Empty ||
            p.CharacterRevision is < 0 or long.MaxValue || p.OriginRevision < 0 ||
            p.RulesetId != ruleset || p.Fingerprint != fingerprint || !Id(p.ClassId) ||
            p.ProposedOccurrenceId == Guid.Empty || p.TargetLevel is < 1 or > 20 ||
            p.Operation is not ("advance" or "project") ||
            p.Operation == "project" && (p.ExistingOccurrenceId != p.ProposedOccurrenceId ||
                p.Selections is not { Count: 0 }) ||
            (p.ExistingOccurrenceId is Guid existing ? existing != p.ProposedOccurrenceId : p.TargetLevel != 1) ||
            p.Selections is not { Count: <= 64 } ||
            p.Selections.Any(s => !Id(s.Key) || !Id(s.Value)) ||
            p.ResourceAction is not null && p.Operation != "project" ||
            p.Primary is null || p.Primary.RulesetId != ruleset || p.Primary.Fingerprint != fingerprint ||
            p.Primary.Advancements is null || p.Primary.Advancements.Count(a => a is not null &&
                a.ClassId == p.ClassId && a.OccurrenceId == p.ProposedOccurrenceId.ToString("D") &&
                a.Level == p.TargetLevel) != 1 ||
            p.History is null || p.History.Count != p.TargetLevel - (p.Operation == "advance" ? 1 : 0) ||
            p.History.Any(h => h is null || h.Decisions is not { Count: > 0 and <= 64 } ||
                h.Decisions.Any(d => d is null || !Id(d.DecisionId) || d.Outcome.ValueKind != JsonValueKind.Object) ||
                h.Decisions.Select(d => d.DecisionId).Distinct(StringComparer.Ordinal).Count() != h.Decisions.Count) ||
            !p.History.Select(h => h.ClassLevel).SequenceEqual(Enumerable.Range(1,
                p.TargetLevel - (p.Operation == "advance" ? 1 : 0)))) return null;
        if (p.OtherClassHistories is { } others &&
            (others.Count > 99 || others.Any(o => o is null || !Id(o.ClassId) ||
                o.OccurrenceId == Guid.Empty || o.OccurrenceId == p.ProposedOccurrenceId ||
                o.ClassLevel is < 1 or > 20 || p.Primary.Advancements.Count(a => a is not null &&
                    a.ClassId == o.ClassId && a.OccurrenceId == o.OccurrenceId.ToString("D") && a.Level == o.ClassLevel) != 1 ||
                !ValidCommittedHistory(o.History, o.ClassLevel)) ||
                others.Select(o => o.OccurrenceId).Distinct().Count() != others.Count))
            return null;
        return p;
    }

    private static bool ValidCommittedHistory(IReadOnlyList<NativeEarnedDecisionHistory> history, int level) =>
        history is not null && history.Count == level &&
        history.Select(h => h?.ClassLevel ?? 0).SequenceEqual(Enumerable.Range(1, level)) &&
        history.All(h => h is not null && h.Decisions is { Count: > 0 and <= 64 } &&
            h.Decisions.All(d => d is not null && Id(d.DecisionId) && d.Outcome.ValueKind == JsonValueKind.Object) &&
            h.Decisions.Select(d => d.DecisionId).Distinct(StringComparer.Ordinal).Count() == h.Decisions.Count);

    public static NativeClassDecisionResult Resolve(NativeCatalogSnapshot catalog,
        NativeClassDecisionRequest verified, CancellationToken token, NativeRestoredRecipientFeats? restoredFeats = null)
    {
        // Only existing in-process owners can supply the opaque restoration.
        // The delegated HTTP request and route do not accept this parameter.
        if (restoredFeats is { Scope: { } fs } &&
            (fs.OwnerId != verified.ActorId || fs.CharacterId != verified.CharacterId ||
             fs.CharacterRevision != verified.CharacterRevision || fs.RulesetId != catalog.RulesetId ||
             fs.Fingerprint != catalog.Fingerprint))
            return new("recipient-acquisition-history-review-required");
        // Dispatch is Core-owned. Consumers send opaque choice keys and
        // resolved decision history, not class-specific DTOs or mechanics.
        if (verified.ClassId != "class.bard") return ResolveAutomatic(catalog, verified, token, restoredFeats);
        // Restore committed peer tracks through their existing planners.
        // No prospective recipient acquisition is applied before commit.
        const string expression = "expression";
        const string technique = "technique";
        const string specialization = "specialization";
        var occurrence = verified.ProposedOccurrenceId.ToString("D");
        var keys = verified.TargetLevel is 2 or 9
            ? new[] { occurrence + ":expertise:" + verified.TargetLevel + ":1",
                occurrence + ":expertise:" + verified.TargetLevel + ":2" } : [];
        if (verified.Selections.Keys.Any(k => !(verified.TargetLevel == 1 && k == expression) &&
            k != technique && k != specialization && !keys.Contains(k, StringComparer.Ordinal))) return new("invalid-choice");
        var prior = ReadBardOutcomes(verified);
        if (prior is null) return new("history-invalid");
        if (verified.Operation == "project")
        {
            var restored = NativeBardAcquisition.Restore(catalog, occurrence, prior);
            if (restored.Status != "resolved" || restored.Artistic is null || restored.ExpertiseSelections is null)
                return new(restored.Status);
            var binding = NativeBardCharacterBinding.Project(catalog, verified.CharacterId.ToString("D"),
                verified.Primary, restored.Artistic, new ExactProjection(verified, restored.Artistic,
                    restored.ExpertiseSelections), token, restored.ExpertiseSelections);
            if (binding.Character is { } restoredProjection &&
                VerifyAdditionalAcquisitionHistory(verified, restoredProjection) is { } historyStatus)
                return new(historyStatus);
            if (binding.Status != "resolved" || binding.Character is not { } restoredCharacter)
                return new(binding.Status);
            var peers = RestoreOtherTracks(catalog, verified, restoredCharacter, token);
            if (peers.Status != "resolved" || peers.Projection is null) return new(peers.Status);
            var restoredRecipients = VerifiedRecipients(verified, peers.Projection);
            var scopes = peers.Scopes!.ToList();
            if (restoredRecipients is not null) scopes.Add(restoredRecipients);
            if (scopes.Count != 0 || restoredFeats is not null)
            {
                binding = NativeBardCharacterBinding.ProjectWithRestoredRecipients(catalog,
                    verified.CharacterId.ToString("D"), verified.CharacterRevision, verified.Primary, restored.Artistic,
                    new ExactProjection(verified, restored.Artistic, restored.ExpertiseSelections), scopes,
                    token, restored.ExpertiseSelections, restoredFeats: restoredFeats);
                if (binding.Status != "resolved" || binding.Character is not { } reprojected)
                    return new(binding.Status);
                foreach (var track in peers.Requests!.Append(verified))
                    if (VerifyTrackHistory(track, reprojected) is { } recomposedStatus) return new(recomposedStatus);
            }
            binding = binding with { Character = binding.Character! with {
                RequiredChoices = binding.Character!.RequiredChoices.Where(k => !peers.Cleared!.Contains(k)).ToArray()
            }};
            if (verified.ResourceAction is not { } action || binding.Character is not { } projected)
                return new(binding.Status, Projection: binding.Character,
                    VerifiedRecipientAcquisitions: restoredRecipients,
                    VerifiedRecipientScopes: scopes.AsReadOnly());
            var matches = projected.Resources.Where(resource => resource.Id == action.ResourceId).Take(2).ToArray();
            if (action.Spend.HasValue == action.Rest.HasValue ||
                matches.Length != 1 || matches[0].Current is not int current)
                return new("resource-unavailable");
            var resource = matches[0];
            var change = action.Spend is int spend
                ? NativeResourceResolution.Spend(resource, current, spend)
                : NativeResourceResolution.Recover(resource, current, action.Rest!.Value);
            return new(binding.Status, Projection: projected, ResourceChange: change,
                VerifiedRecipientAcquisitions: restoredRecipients,
                VerifiedRecipientScopes: scopes.AsReadOnly());
        }
        var raw = new NativeCharacterProjector(catalog).Project(verified.Primary, token);
        var advancePeers = RestoreOtherTracks(catalog, verified, raw, token);
        if (advancePeers.Status != "resolved" || advancePeers.Projection is null) return new(advancePeers.Status);
        var advanceScopes = advancePeers.Scopes!.ToList();
        // Reconstruct only preceding artistic grant candidates from the
        // restored preceding decision state, not the proposed selection.
        var priorCandidates = ScopedRecipients(verified, advancePeers.Projection)
            .Where(a => EarnedAt(a.Identity, verified.ClassId) <= verified.History.Count).ToList();
        if (prior.Count != 0)
        {
            var preceding = NativeBardAcquisition.Restore(catalog, occurrence, prior);
            if (preceding.Status != "resolved" || preceding.Artistic is null)
                return new(preceding.Status);
            var artisticCandidates = NativeBardCharacterBinding.ReadArtisticRecipientCandidates(catalog, preceding.Artistic);
            if (artisticCandidates is null) return new("recipient-acquisition-history-review-required");
            priorCandidates.AddRange(artisticCandidates);
        }
        if (VerifyRecipientAcquisitionHistory(verified, raw with { RecipientFeatureAcquisitions = priorCandidates }) is { } priorStatus)
            return new(priorStatus);
        if (priorCandidates.Count != 0)
            advanceScopes.Add(new(verified.CharacterId, verified.CharacterRevision, verified.RulesetId, verified.Fingerprint,
                verified.ClassId, occurrence, verified.History.Count, priorCandidates));
        var context = new NativeBardAcquisitionContext(verified.CharacterId, verified.CharacterRevision,
            verified.OriginRevision, verified.ExistingOccurrenceId, occurrence, verified.TargetLevel, verified.Primary, prior);
        var selection = new NativeBardAcquisitionSelection(verified.Selections.GetValueOrDefault(expression),
            verified.Selections.GetValueOrDefault(technique),
            verified.Selections.Where(p => keys.Contains(p.Key, StringComparer.Ordinal)).ToDictionary(p => p.Key, p => p.Value),
            verified.Selections.GetValueOrDefault(specialization));
        var result = advanceScopes.Count == 0 && restoredFeats is null
            ? NativeBardAcquisition.Plan(catalog, context, selection, new Exact(context, selection), token)
            : NativeBardAcquisition.PlanWithRestoredRecipients(catalog, context, selection, new Exact(context, selection),
                advanceScopes, token, restoredFeats);
        if (result.Status == "resolved" && result.Binding?.Character is { } advancedProjection)
        {
            foreach (var track in advancePeers.Requests!.Append(verified))
                if (VerifyTrackHistory(track, advancedProjection) is { } priorHistoryStatus) return new(priorHistoryStatus);
            result = result with { Binding = result.Binding with { Character = advancedProjection with
            {
                RequiredChoices = advancedProjection.RequiredChoices.Where(k => !advancePeers.Cleared!.Contains(k)).ToArray()
            }}};
        }
        var choices = new List<NativeAcquisitionChoiceGroup>();
        if (result.ExpressionOptions is { Count: > 0 } expressions)
            choices.Add(new(expression, "Artistic Expression", expressions.Select(o =>
                new NativeAcquisitionChoiceOption(o.Id, o.Name, o.Status)).ToArray(), selection.ExpressionId));
        if (result.SpecializationOptions is { Count: > 0 } specializations)
            choices.Add(new(specialization, "Artistic Specialization", specializations.Select(o =>
                new NativeAcquisitionChoiceOption(o.Id, o.Name, o.Status)).ToArray(), selection.SpecializationId));
        if (result.TechniqueOptions is { Count: > 0 } techniques)
            choices.Add(new(technique, "Artistic Technique", techniques.Select(o =>
                new NativeAcquisitionChoiceOption(o.Id, o.Name, o.Status)).ToArray(), selection.TechniqueId));
        foreach (var choice in result.ExpertiseOptions ?? [])
            choices.Add(new(choice.Key, "Expertise", choice.Options.Select(o =>
                new NativeAcquisitionChoiceOption(o.Value, o.DisplayName, "eligible")).ToArray(), choice.SelectedValue));
        var plan = result.Plan;
        if (result.Status == "resolved" && plan is not null && result.Binding?.Character is { } candidate)
            plan = plan with { Decisions = AddRecipientAcquisitionDecision(verified, candidate, plan.Decisions) };
        return new(result.Status, plan, choices,
            result.Status == "resolved" ? result.Binding?.Character : null);
    }

    // An opt-in ordinary class uses the existing delegated mechanics boundary and
    // the same detached plan/receipt contract as a decision-bearing class.
    // No arbitrary selected option, client grant or later-level reconstruction.
    private static NativeClassDecisionResult ResolveAutomatic(NativeCatalogSnapshot catalog,
        NativeClassDecisionRequest verified, CancellationToken token, NativeRestoredRecipientFeats? restoredFeats)
    {
        if (!catalog.TryGetById(verified.ClassId, out var entity) || entity?.Category != "class" ||
            !entity.Definition.TryGetProperty("definition", out var definition) ||
            !NativeAutomaticClassAcquisition.IsEnabled(definition))
            return new("unsupported-class-decisions");
        if (verified.Selections.Count != 0) return new("invalid-choice");
        var projection = new NativeCharacterProjector(catalog).Project(verified.Primary, token);
        var occurrence = verified.ProposedOccurrenceId.ToString("D");
        var key = NativeAutomaticClassAcquisition.RequiredKey(verified.ClassId);
        if (projection.Status == "invalid" ||
            projection.Values.GetValueOrDefault("advancement.total-level")?.Status != "resolved" ||
            projection.ClassDecisionTracks is not { Count: > 0 } tracks ||
            tracks.Count(t => t.ClassId == verified.ClassId && t.OccurrenceId == occurrence &&
                t.ClassLevel == verified.TargetLevel && t.RequiredChoiceKeys.SequenceEqual(new[] { key })) != 1 ||
            !projection.RequiredChoices.Contains(key) ||
            projection.EarnedSpellAcquisitionGrants is null ||
            projection.Issues.Any(i => i.Code is "class-feature-provenance-invalid" or "class-feature-ancestry-invalid" or
                "grant-definition-unavailable" or "class-spell-acquisition-grant-unresolved" or "recipient-feature-grant-invalid"))
            return new("projection-unresolved");
        var peers = RestoreOtherTracks(catalog, verified, projection, token);
        if (peers.Status != "resolved" || peers.Projection is null) return new(peers.Status);
        projection = peers.Projection;
        var cleared = peers.Cleared!;
        cleared.Add(key);
        var scopes = peers.Scopes!.ToList();
        var restoredRequests = peers.Requests!;
        if (VerifyAutomaticHistory(verified, projection) is { } historyStatus)
            return new(historyStatus);
        var currentScope = VerifiedRecipients(verified, projection);
        if (currentScope is not null) scopes.Add(currentScope);
        else if (verified.Operation == "advance" && verified.History.Count > 0)
        {
            // The target level is still a candidate. Restore only the
            // preceding committed levels of this same occurrence.
            var earned = ScopedRecipients(verified, projection)
                .Where(a => EarnedAt(a.Identity, verified.ClassId) <= verified.History.Count).ToArray();
            if (earned.Length != 0)
                scopes.Add(new(verified.CharacterId, verified.CharacterRevision, verified.RulesetId,
                    verified.Fingerprint, verified.ClassId, occurrence, verified.History.Count, earned));
        }
        // Only restored receipt-backed acquisitions reach application. The
        // previous levels and other committed tracks remain active during
        // a prospective advance, but the new level's grants do not.
        if (scopes.Count != 0 || restoredFeats is not null)
        {
            var pending = verified.Operation == "advance" ? verified.ProposedOccurrenceId : (Guid?)null;
            var restoredProjection = peers.Bard is { } bard
                ? NativeBardCharacterBinding.ProjectWithRestoredRecipients(catalog, verified.CharacterId.ToString("D"),
                    verified.CharacterRevision, verified.Primary, bard.History.Artistic!,
                    new ExactProjection(bard.Request, bard.History.Artistic!, bard.History.ExpertiseSelections!), scopes,
                    token, bard.History.ExpertiseSelections, pending, restoredFeats).Character
                : new NativeCharacterProjector(catalog).ProjectWithRestoredRecipients(
                    verified.Primary, verified.CharacterId, verified.CharacterRevision, scopes, token, pending, restoredFeats);
            if (restoredProjection is null) return new("recipient-acquisition-history-review-required");
            if (restoredProjection.Status == "invalid" || restoredProjection.EarnedSpellAcquisitionGrants is null)
                return new("projection-unresolved");
            projection = restoredProjection;
            // The reprojected ordinary inputs may affect a prerequisite.
            // Recheck receipt descriptions rather than trusting the first preview.
            foreach (var restore in restoredRequests.Append(verified))
                if (VerifyTrackHistory(restore, projection) is { } recomposedStatus)
                    return new(recomposedStatus);
        }
        projection = projection with { RequiredChoices = projection.RequiredChoices.Where(k => !cleared.Contains(k)).ToArray() };
        if (verified.Operation == "project")
        {
            if (verified.ResourceAction is not { } action) return new("resolved", Projection: projection,
                VerifiedRecipientAcquisitions: currentScope, VerifiedRecipientScopes: scopes.AsReadOnly());
            var matches = projection.Resources.Where(resource => resource.Id == action.ResourceId).Take(2).ToArray();
            if (action.Spend.HasValue == action.Rest.HasValue ||
                matches.Length != 1 || matches[0].Current is not int current)
                return new("resource-unavailable");
            var change = action.Spend is int spend
                ? NativeResourceResolution.Spend(matches[0], current, spend)
                : NativeResourceResolution.Recover(matches[0], current, action.Rest!.Value);
            return new("resolved", Projection: projection, ResourceChange: change,
                VerifiedRecipientAcquisitions: currentScope, VerifiedRecipientScopes: scopes.AsReadOnly());
        }
        // Ordinary prerequisite/option validation remains the existing owner
        // advancement gate. Do not issue a resolved plan with outstanding
        // mandatory native choices or invalid ordinary options.
        if (projection.RequiredChoices.Count != 0 ||
            projection.Issues.Any(i => i.Code is "option-advancement-unresolved" or "option-occurrence-unresolved" or
                "option-evaluation-unavailable" or "option-parent-unavailable" or "prerequisite-failed" or
                "exclusive-selection-conflict"))
            return new("choice-required");
        if (projection.EarnedSpellAcquisitionGrants is not { } spellGrants)
            return new("projection-unresolved");
        var grants = spellGrants.Where(g =>
            g.TargetClassId == verified.ClassId && g.TargetOccurrenceId == occurrence &&
            g.GrantedAtClassLevel == verified.TargetLevel).ToArray();
        if (grants.Length > 64) return new("projection-unresolved");
        var outcomes = new List<NativeBardAcquisitionDecision>
        {
            new(NativeAutomaticClassAcquisition.DecisionId, JsonSerializer.SerializeToElement(
                new NativeAutomaticClassLevelDecision(verified.ClassId, occurrence, verified.TargetLevel), Wire))
        };
        if (grants.Length > 0)
            outcomes.Add(new(NativeSpellAcquisitionGrantOccurrence.DecisionId,
                JsonSerializer.SerializeToElement(new NativeSpellAcquisitionGrantDecision(grants), Wire)));
        return new("resolved", new(verified.CharacterRevision, verified.OriginRevision, catalog.RulesetId,
            catalog.Fingerprint, verified.ClassId, verified.ExistingOccurrenceId, verified.TargetLevel,
            AddRecipientAcquisitionDecision(verified, projection, outcomes), verified.ProposedOccurrenceId), [], projection);
    }

    private sealed record RestoredBardTrack(NativeClassDecisionRequest Request, NativeBardAcquisitionHistory History);
    private sealed record RestoredOtherTracks(string Status, NativeCharacterProjection? Projection = null,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection>? Scopes = null,
        IReadOnlyList<NativeClassDecisionRequest>? Requests = null, HashSet<string>? Cleared = null,
        RestoredBardTrack? Bard = null);

    private static RestoredOtherTracks RestoreOtherTracks(NativeCatalogSnapshot catalog,
        NativeClassDecisionRequest verified, NativeCharacterProjection projection, CancellationToken token)
    {
        var occurrence = verified.ProposedOccurrenceId.ToString("D");
        var tracks = projection.ClassDecisionTracks ?? [];
        var otherTracks = tracks.Where(t => t.OccurrenceId != occurrence).ToArray();
        var others = verified.OtherClassHistories ?? [];
        if (others.Count != otherTracks.Length ||
            others.Select(o => o.OccurrenceId).Distinct().Count() != others.Count)
            return new("additional-class-history-required");
        var cleared = new HashSet<string>(StringComparer.Ordinal);
        var requests = new List<NativeClassDecisionRequest>();
        RestoredBardTrack? bard = null;
        foreach (var other in otherTracks)
        {
            var history = others.SingleOrDefault(o => o.OccurrenceId.ToString("D") == other.OccurrenceId &&
                o.ClassId == other.ClassId && o.ClassLevel == other.ClassLevel);
            if (history is null || !ValidCommittedHistory(history.History, other.ClassLevel))
                return new("additional-class-history-required");
            var restore = verified with { ClassId = other.ClassId, ExistingOccurrenceId = history.OccurrenceId,
                ProposedOccurrenceId = history.OccurrenceId, TargetLevel = other.ClassLevel,
                History = history.History, Operation = "project", OtherClassHistories = null,
                ResourceAction = null, Selections = new Dictionary<string, string>() };
            if (other.ClassId == "class.bard")
            {
                const string expressionKey = "advancement.class.bard.artistic-expression";
                if (bard is not null || verified.ClassId == "class.bard" ||
                    !other.RequiredChoiceKeys.Contains(expressionKey) || !projection.RequiredChoices.Contains(expressionKey))
                    return new("bard-decision-track-unresolved");
                var outcomes = ReadBardOutcomes(restore);
                if (outcomes is null) return new("history-invalid");
                var restored = NativeBardAcquisition.Restore(catalog, other.OccurrenceId, outcomes);
                if (restored.Status != "resolved" || restored.Artistic is null || restored.ExpertiseSelections is null)
                    return new(restored.Status);
                var binding = NativeBardCharacterBinding.Project(catalog, verified.CharacterId.ToString("D"),
                    verified.Primary, restored.Artistic, new ExactProjection(restore, restored.Artistic,
                        restored.ExpertiseSelections), token, restored.ExpertiseSelections);
                if (binding.Status != "resolved" || binding.Character is null) return new(binding.Status);
                projection = binding.Character;
                bard = new(restore, restored);
                cleared.Add(expressionKey);
            }
            else
            {
                var otherKey = NativeAutomaticClassAcquisition.RequiredKey(other.ClassId);
                if (!catalog.TryGetById(other.ClassId, out var otherClass) || otherClass?.Category != "class" ||
                    !otherClass.Definition.TryGetProperty("definition", out var otherDefinition) ||
                    !NativeAutomaticClassAcquisition.IsEnabled(otherDefinition) ||
                    !other.RequiredChoiceKeys.SequenceEqual(new[] { otherKey }) || !projection.RequiredChoices.Contains(otherKey))
                    return new("unsupported-mixed-class-decisions");
                cleared.Add(otherKey);
            }
            requests.Add(restore);
        }
        // Never silently treat a nondecision preview as acquired evidence.
        if ((projection.RecipientFeatureAcquisitions ?? []).Any(a =>
                !tracks.Any(t => t.ClassId == a.Identity.SourceId && t.OccurrenceId == a.Identity.ClassOccurrenceId)))
            return new("recipient-acquisition-history-review-required");
        var scopes = new List<NativeVerifiedRecipientAcquisitionProjection>();
        foreach (var restore in requests)
        {
            if (VerifyTrackHistory(restore, projection) is { } status) return new(status);
            if (VerifiedRecipients(restore, projection) is { } scope) scopes.Add(scope);
        }
        return new("resolved", projection, scopes.AsReadOnly(), requests.AsReadOnly(), cleared, bard);
    }

    private static IReadOnlyList<NativeBardAcquisitionOutcome>? ReadBardOutcomes(NativeClassDecisionRequest verified)
    {
        var prior = new List<NativeBardAcquisitionOutcome>();
        try
        {
            foreach (var row in verified.History)
            {
                var decision = row.Decisions.SingleOrDefault(d => d.DecisionId == NativeBardAcquisition.DecisionId);
                if (decision is null || decision.Outcome.Deserialize<NativeBardAcquisitionOutcome>(Wire) is not { } outcome ||
                    outcome.Artistic?.BardLevel != row.ClassLevel) return null;
                prior.Add(outcome);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        { return null; }
        return prior.AsReadOnly();
    }

    private static string? VerifyTrackHistory(NativeClassDecisionRequest verified, NativeCharacterProjection projection) =>
        verified.ClassId == "class.bard" ? VerifyAdditionalAcquisitionHistory(verified, projection) :
            VerifyAutomaticHistory(verified, projection);

    private static string? VerifyAutomaticHistory(NativeClassDecisionRequest verified, NativeCharacterProjection projection)
    {
        var occurrence = verified.ProposedOccurrenceId.ToString("D");
        try
        {
            foreach (var row in verified.History)
            {
                var decision = row.Decisions.SingleOrDefault(d => d.DecisionId == NativeAutomaticClassAcquisition.DecisionId);
                if (decision is null) return "automatic-progression-history-review-required";
                if (decision.Outcome.ValueKind != JsonValueKind.Object ||
                    decision.Outcome.EnumerateObject().Count() != 3 ||
                    decision.Outcome.Deserialize<NativeAutomaticClassLevelDecision>(Wire) !=
                        new NativeAutomaticClassLevelDecision(verified.ClassId, occurrence, row.ClassLevel) ||
                    row.Decisions.Any(d => d.DecisionId != NativeAutomaticClassAcquisition.DecisionId &&
                        d.DecisionId != NativeSpellAcquisitionGrantOccurrence.DecisionId &&
                        d.DecisionId != NativeRecipientAcquisitionDecision.DecisionId))
                    return "history-invalid";
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        { return "history-invalid"; }
        return VerifyAdditionalAcquisitionHistory(verified, projection);
    }

    // Compare the derived grant descriptions with independently accepted
    // receipt outcomes, scoped to the history being restored. Never insert a
    // grant into an older receipt or substitute a current selection.
    private static string? VerifyAdditionalAcquisitionHistory(NativeClassDecisionRequest verified,
        NativeCharacterProjection projection)
    {
        var occurrence = verified.ProposedOccurrenceId.ToString("D");
        var expected = (projection.EarnedSpellAcquisitionGrants ?? [])
            .Where(g => g.TargetOccurrenceId == occurrence && g.TargetClassId == verified.ClassId).ToArray();
        try
        {
            foreach (var row in verified.History)
            {
                var atLevel = expected.Where(g => g.GrantedAtClassLevel == row.ClassLevel)
                    .OrderBy(g => g.GrantOccurrenceId, StringComparer.Ordinal).ToArray();
                var decision = row.Decisions.SingleOrDefault(d => d.DecisionId == NativeSpellAcquisitionGrantOccurrence.DecisionId);
                if (decision is null)
                {
                    if (atLevel.Length != 0) return "spell-acquisition-history-review-required";
                    continue;
                }
                if (decision.Outcome.Deserialize<NativeSpellAcquisitionGrantDecision>(Wire) is not { Grants: { Count: > 0 and <= 64 } grants } ||
                    grants.Any(g => g is null) ||
                    !grants.OrderBy(g => g.GrantOccurrenceId, StringComparer.Ordinal).SequenceEqual(atLevel))
                    return "history-invalid";
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        { return "history-invalid"; }
        return VerifyRecipientAcquisitionHistory(verified, projection);
    }

    private static NativeRecipientFeatureAcquisition[] ScopedRecipients(NativeClassDecisionRequest verified,
        NativeCharacterProjection projection) => (projection.RecipientFeatureAcquisitions ?? [])
            .Where(a => a.Identity.SourceId == verified.ClassId &&
                a.Identity.ClassOccurrenceId == verified.ProposedOccurrenceId.ToString("D")).ToArray();

    // A delayed elective is first acquired when its decision and feature-level
    // prerequisites have both been reached. A conventional selection preview
    // without an acquisition-time decision is not history evidence.
    private static int? EarnedAt(NativeFeatureAcquisitionIdentity identity, string classId)
    {
        if (identity.DecisionId is null)
            return identity.DecisionAcquisitionLevel is null && classId == "class.bard"
                ? identity.AcquisitionLevel : null;
        if (identity.DecisionId != (classId == "class.bard"
            ? NativeBardAcquisition.DecisionId : NativeAutomaticClassAcquisition.DecisionId) ||
            identity.DecisionAcquisitionLevel is not int decisionLevel || decisionLevel < 1)
            return null;
        return Math.Max(identity.AcquisitionLevel, decisionLevel);
    }

    internal static string? VerifyRecipientAcquisitionHistory(NativeClassDecisionRequest verified,
        NativeCharacterProjection projection)
    {
        var expected = ScopedRecipients(verified, projection).Select(a => a.Identity).ToArray();
        if (expected.Any(a => EarnedAt(a, verified.ClassId) is not int earned ||
                earned < 1 || earned > verified.TargetLevel) ||
            expected.Distinct().Count() != expected.Length ||
            expected.GroupBy(a => EarnedAt(a, verified.ClassId)).Any(g => g.Count() > 64))
            return "recipient-acquisition-history-review-required";
        try
        {
            foreach (var row in verified.History)
            {
                var atLevel = expected.Where(a => EarnedAt(a, verified.ClassId) == row.ClassLevel).ToHashSet();
                var decision = row.Decisions.SingleOrDefault(d => d.DecisionId == NativeRecipientAcquisitionDecision.DecisionId);
                if (decision is null)
                {
                    if (atLevel.Count != 0) return "recipient-acquisition-history-review-required";
                    continue;
                }
                if (decision.Outcome.Deserialize<NativeRecipientAcquisitionDecision>(Wire) is not
                        { Acquisitions: { Count: > 0 and <= 64 } actual } ||
                    actual.Any(a => a is null) || actual.Distinct().Count() != actual.Count ||
                    !atLevel.SetEquals(actual))
                    return "history-invalid";
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        { return "history-invalid"; }
        return null;
    }

    private static IReadOnlyList<NativeBardAcquisitionDecision> AddRecipientAcquisitionDecision(
        NativeClassDecisionRequest verified, NativeCharacterProjection projection,
        IReadOnlyList<NativeBardAcquisitionDecision> decisions)
    {
        var current = ScopedRecipients(verified, projection).Select(a => a.Identity)
            .Where(a => EarnedAt(a, verified.ClassId) == verified.TargetLevel).ToArray();
        if (current.Length == 0) return decisions;
        return decisions.Concat([new NativeBardAcquisitionDecision(NativeRecipientAcquisitionDecision.DecisionId,
            JsonSerializer.SerializeToElement(new NativeRecipientAcquisitionDecision(current), Wire))]).ToArray();
    }

    private static NativeVerifiedRecipientAcquisitionProjection? VerifiedRecipients(
        NativeClassDecisionRequest verified, NativeCharacterProjection projection)
    {
        // Do not present an uncommitted level's candidate grants as earned.
        if (verified.Operation != "project" || verified.History.Count != verified.TargetLevel ||
            VerifyRecipientAcquisitionHistory(verified, projection) is not null)
            return null;
        var acquired = ScopedRecipients(verified, projection);
        return acquired.Length == 0 ? null : new(verified.CharacterId, verified.CharacterRevision,
            verified.RulesetId, verified.Fingerprint, verified.ClassId,
            verified.ProposedOccurrenceId.ToString("D"), verified.TargetLevel, acquired);
    }

    private sealed class ExactProjection(NativeClassDecisionRequest evidence,
        NativeBardArtisticAdvancementState history, IReadOnlyDictionary<string, string> expertise)
        : INativeBardCharacterAuthority
    {
        public bool Authorizes(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic) => characterId == evidence.CharacterId.ToString("D") &&
            ReferenceEquals(primary, evidence.Primary) && ReferenceEquals(artistic, history);
        public bool AuthorizesExpertise(string characterId, NativeCharacterRequest primary,
            NativeBardArtisticAdvancementState artistic, IReadOnlyDictionary<string, string> selections) =>
            Authorizes(characterId, primary, artistic) && selections.Count == expertise.Count &&
            selections.All(s => expertise.TryGetValue(s.Key, out var value) && value == s.Value);
    }

    private sealed class Exact(NativeBardAcquisitionContext context, NativeBardAcquisitionSelection selection)
        : INativeBardAcquisitionAuthority
    {
        public bool Authorizes(NativeBardAcquisitionContext candidate, NativeBardAcquisitionSelection proposed) =>
            ReferenceEquals(candidate, context) && ReferenceEquals(proposed, selection);
    }
}

public static class NativeClassDecisionEndpoints
{
    public static void MapVerifiedClassDecisionPlanning(this RouteGroupBuilder group)
    {
        group.MapPost("/advancements/decisions/plan", (NativeClassDecisionRequest request,
            NativeCatalogStore store, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "advancement_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.CharacterId == Guid.Empty) return Error(400, "invalid_advancement_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            var verified = NativeClassDecisionPlanner.Validate(actor.UserId, request, catalog.RulesetId, catalog.Fingerprint);
            if (verified is null) return Error(422, "advancement_authority_unverified");
            NativeRestoredRecipientFeats? feats = null;
            if (verified.GeneralFeatHistory is { } history &&
                (feats = NativeGeneralFeatEndpoints.Restore(catalog, verified, history)) is null)
                return Error(422, "feat_history_unverified");
            var result = NativeClassDecisionPlanner.Resolve(catalog, verified, http.RequestAborted, feats);
            return Results.Ok(new { contractVersion = 1, catalog.RulesetId, catalog.Fingerprint,
                request.CharacterId, committed = false, result });
        });
    }
    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
}
