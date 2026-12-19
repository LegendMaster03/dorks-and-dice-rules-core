using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

public sealed record NativeGeneralFeatHistory(
    IReadOnlyList<NativeRecipientFeatReceipt> Receipts, IReadOnlyList<string> AcceptedEventIds);
public sealed record NativeGeneralFeatSelection(string EventId, string OpportunityId,
    string FeatId, string? AbilityAllocation = null, string? TrainingAllocation = null);
public sealed record NativeGeneralFeatRequest(NativeClassDecisionRequest Character,
    NativeGeneralFeatHistory History, NativeGeneralFeatSelection? Selection = null);

/// <summary>The Character Sheet alone supplies server-loaded history through
/// the existing Site delegation. Neither this route nor the projection route
/// persists or forwards a browser-provided feat receipt.</summary>
public static class NativeGeneralFeatEndpoints
{
    public static void MapVerifiedGeneralFeatPlanning(this RouteGroupBuilder group)
    {
        group.MapPost("/advancements/general-feats/plan", (NativeGeneralFeatRequest request,
            NativeCatalogStore store, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "feat_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request?.Character is not { } character || character.CharacterId == Guid.Empty ||
                request.History is null)
                return Error(400, "invalid_feat_request");
            if (character.RulesetId != catalog.RulesetId || character.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            if (character.Operation != "project" || character.ResourceAction is not null ||
                NativeClassDecisionPlanner.Validate(actor.UserId, character, catalog.RulesetId, catalog.Fingerprint) is null ||
                Restore(catalog, character, request.History) is not { } restored)
                return Error(422, "feat_authority_unverified");
            var projection = NativeClassDecisionPlanner.Resolve(catalog, character, http.RequestAborted, restored);
            if (projection is not { Status: "resolved", Projection: { } current } ||
                current.Values.GetValueOrDefault("advancement.total-level") is not { Status: "resolved", Value: int total } ||
                current.GeneralFeatOpportunities is not { } earned)
                return Error(422, "feat_advancement_unverified");
            var consumed = request.History.Receipts.Select(r => r.OpportunityId).ToHashSet(StringComparer.Ordinal);
            var open = earned.Where(o => !consumed.Contains(o.Id)).ToArray();
            var scores = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var ability in new[] { "strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma" })
                if (current.Values.GetValueOrDefault($"ability.{ability}.score") is { Status: "resolved", Value: int score })
                    scores.Add(ability, score);
            var trained = current.EffectiveSkillGrants is { } skillGrants && character.Primary.Skills is { } savedSkills
                ? skillGrants.Select(g => g.SkillId)
                    .Concat(savedSkills.Where(p => p.Value.Proficient).Select(p => p.Key))
                    .Concat((current.ClassSkillChoices ?? []).Where(c => c.Status == "resolved")
                        .Select(c => c.SelectedValue).OfType<string>()).ToHashSet(StringComparer.Ordinal)
                : null;
            var trainingOptions = catalog.Search(category: "competency", limit: 100).Items
                .Concat(trained is null ? [] : catalog.Search(category: "skill", limit: 100).Items
                    .Where(s => !trained.Contains(s.Id)))
                .Where(s => NativeRecipientFeatAcquisition.IsTrainingOption(catalog, s.Id))
                .Select(s => new { s.Id, s.Name, Kind = s.Category }).ToArray();
            var feats = catalog.Search(category: "feat", limit: 100).Items
                .Where(f => f.Definition.TryGetProperty("generalFeat", out var general) &&
                    general.ValueKind == JsonValueKind.True)
                .Select(f => new { f.Id, f.Name, Description = f.Definition.GetProperty("description").GetString(),
                    AbilityAllocation = f.Definition.TryGetProperty("abilityIncreaseOptions", out _),
                    TrainingChoiceCount = f.Definition.TryGetProperty("trainingChoiceCount", out var count) ? count.GetInt32() : 0,
                    MechanicsMode = f.Definition.TryGetProperty("mechanicsMode", out var mode) ? mode.GetString() : null,
                    CombatFeat = f.Definition.TryGetProperty("combatFeat", out var combat) &&
                        combat.ValueKind == JsonValueKind.True }).ToArray();
            NativeRecipientFeatAcquisitionPlan? result = null;
            if (request.Selection is { } selected)
            {
                var scope = Scope(character);
                var command = new NativeRecipientFeatCommand(scope, selected.EventId, selected.FeatId,
                    selected.OpportunityId, NativeGeneralFeatProgression.RuleId, selected.AbilityAllocation, selected.TrainingAllocation);
                result = NativeRecipientFeatAcquisition.Plan(catalog, command,
                    new ExactOwner(Evidence(scope, request.History), total, scores, trained));
            }
            return Results.Ok(new { contractVersion = 1, catalog.RulesetId, catalog.Fingerprint,
                character.CharacterId, character.CharacterRevision, character.OriginRevision,
                committed = false, opportunities = open, feats, trainingOptions, result });
        });
    }

    internal static NativeRestoredRecipientFeats? Restore(NativeCatalogSnapshot catalog,
        NativeClassDecisionRequest character, NativeGeneralFeatHistory history)
    {
        if (history.Receipts is not { Count: <= 20 } || history.Receipts.Any(r => r is null) ||
            history.AcceptedEventIds is null || character.Primary.Advancements is not { } tracks ||
            tracks.Count != 1 + (character.OtherClassHistories?.Count ?? 0))
            return null;
        var scope = Scope(character);
        return NativeRecipientFeatAcquisition.Restore(catalog, scope,
            new ExactOwner(Evidence(scope, history))).Restored;
    }

    private static NativeRecipientFeatScope Scope(NativeClassDecisionRequest s) =>
        new(s.ActorId, s.CharacterId, s.CharacterRevision, s.RulesetId, s.Fingerprint);

    private static NativeRecipientFeatEvidence Evidence(NativeRecipientFeatScope scope, NativeGeneralFeatHistory history) =>
        new(scope, history.Receipts, history.AcceptedEventIds, history.Receipts.Select(r => r.OpportunityId).ToArray());

    private sealed class ExactOwner(NativeRecipientFeatEvidence evidence, int? total = null,
        IReadOnlyDictionary<string, int>? scores = null, IReadOnlySet<string>? trained = null) : INativeRecipientFeatAcquisitionAuthority
    {
        public NativeRecipientFeatEvidence? Load(NativeRecipientFeatScope scope) =>
            scope == evidence.Scope ? evidence : null;
        public bool UsesGeneralFeatProgression(NativeRecipientFeatScope scope) => scope == evidence.Scope;
        public int? ReadEarnedCharacterLevel(NativeRecipientFeatScope scope) => scope == evidence.Scope ? total : null;
        public IReadOnlyDictionary<string, int>? ReadEffectiveAbilityScores(NativeRecipientFeatScope scope) =>
            scope == evidence.Scope ? scores : null;
        public IReadOnlySet<string>? ReadTrainedSkillIds(NativeRecipientFeatScope scope) =>
            scope == evidence.Scope ? trained : null;
        public bool AuthorizesAcquisition(NativeRecipientFeatEvidence current, NativeRecipientFeatCommand command) =>
            ReferenceEquals(current, evidence) && command.Scope == evidence.Scope && total.HasValue;
    }

    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
}
