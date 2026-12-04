using System.Security.Cryptography;
using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;

namespace RulesCore.Host;

// Shared class-decision wire contract. The owner service independently
// reloads primary inputs and earned history; this endpoint is never a
// public proposal-to-grant operation.
public sealed record NativeClassDecisionRequest(Guid CharacterId, long CharacterRevision,
    long OriginRevision, string RulesetId, string Fingerprint, string ClassId,
    Guid? ExistingOccurrenceId, Guid ProposedOccurrenceId, int TargetLevel,
    IReadOnlyDictionary<string, string> Selections, NativeMagicSignedEvidence? AuthorityEvidence,
    string Operation = "advance", NativeBoundResourceAction? ResourceAction = null);
public sealed record NativeClassDecisionEvidence(string Purpose, Guid ActorId, Guid CharacterId,
    long CharacterRevision, long OriginRevision, string RulesetId, string Fingerprint, string ClassId,
    Guid? ExistingOccurrenceId, Guid ProposedOccurrenceId, int TargetLevel,
    IReadOnlyDictionary<string, string> Selections, NativeCharacterRequest Primary,
    IReadOnlyList<NativeEarnedDecisionHistory> History, long IssuedAt, long ExpiresAt,
    string Operation = "advance", NativeBoundResourceAction? ResourceAction = null);
public sealed record NativeBoundResourceAction(string ResourceId, int? Spend, NativeRecoveryEvent? Rest);
public sealed record NativeEarnedDecisionHistory(int ClassLevel, IReadOnlyList<NativeBardAcquisitionDecision> Decisions);
public sealed record NativeAcquisitionChoiceOption(string Value, string DisplayName, string Status);
public sealed record NativeAcquisitionChoiceGroup(string Key, string DisplayName,
    IReadOnlyList<NativeAcquisitionChoiceOption> Options, string? SelectedValue = null);
public sealed record NativeClassDecisionResult(string Status, NativeBardAcquisitionPlan? Plan = null,
    IReadOnlyList<NativeAcquisitionChoiceGroup>? Choices = null,
    NativeCharacterProjection? Projection = null, NativeResourceChange? ResourceChange = null);

public sealed class SignedNativeClassDecisionAuthority(byte[] key, TimeProvider clock)
{
    public const string Purpose = "dorks-and-dice:native-class-decision:v1";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? value) => value is { Length: > 0 and <= 256 } &&
        value == value.Trim() && !value.Any(char.IsControl);

    public NativeClassDecisionEvidence? Verify(Guid actor, NativeClassDecisionRequest request,
        NativeCatalogSnapshot catalog) => VerifyEvidence(actor, request, catalog.RulesetId,
            catalog.Fingerprint, key, clock.GetUtcNow().ToUnixTimeSeconds());

    public static NativeClassDecisionEvidence? VerifyEvidence(Guid actor, NativeClassDecisionRequest request,
        string ruleset, string fingerprint, byte[] key, long now)
    {
        if (request is null || actor == Guid.Empty || request.CharacterId == Guid.Empty ||
            request.CharacterRevision is < 0 or long.MaxValue || request.OriginRevision < 0 ||
            request.RulesetId != ruleset || request.Fingerprint != fingerprint || !Id(request.ClassId) ||
            request.ProposedOccurrenceId == Guid.Empty || request.TargetLevel is < 1 or > 20 ||
            request.Operation is not ("advance" or "project") ||
            request.Operation == "project" && (request.ExistingOccurrenceId != request.ProposedOccurrenceId ||
                request.Selections is not { Count: 0 }) ||
            (request.ExistingOccurrenceId is Guid existing ? existing != request.ProposedOccurrenceId : request.TargetLevel != 1) ||
            request.Selections is not { Count: <= 64 } ||
            request.Selections.Any(p => !Id(p.Key) || !Id(p.Value)) ||
            key.Length != 32 || request.AuthorityEvidence is not { } evidence ||
            evidence.Payload is not { Length: > 0 and <= 1_398_104 } ||
            evidence.Signature is not { Length: 64 }) return null;
        NativeClassDecisionEvidence? p;
        try
        {
            var bytes = Convert.FromBase64String(evidence.Payload);
            var signature = Convert.FromHexString(evidence.Signature);
            if (bytes.Length is 0 or > 1_048_576 ||
                !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, bytes), signature)) return null;
            p = JsonSerializer.Deserialize<NativeClassDecisionEvidence>(bytes, Wire);
        }
        catch (Exception e) when (e is FormatException or ArgumentException or JsonException or NotSupportedException)
        { return null; }
        if (p is null || p.Purpose != Purpose || p.ActorId != actor || p.CharacterId != request.CharacterId ||
            p.CharacterRevision != request.CharacterRevision || p.OriginRevision != request.OriginRevision ||
            p.RulesetId != ruleset || p.Fingerprint != fingerprint || p.ClassId != request.ClassId ||
            p.ExistingOccurrenceId != request.ExistingOccurrenceId || p.ProposedOccurrenceId != request.ProposedOccurrenceId ||
            p.TargetLevel != request.TargetLevel || p.Operation != request.Operation ||
            p.ResourceAction != request.ResourceAction ||
            p.ResourceAction is not null && p.Operation != "project" ||
            p.Selections is null || p.Selections.Count != request.Selections.Count ||
            !p.Selections.All(s => request.Selections.TryGetValue(s.Key, out var v) && v == s.Value) ||
            p.IssuedAt < now - 120 || p.IssuedAt > now + 5 || p.ExpiresAt < now ||
            p.ExpiresAt <= p.IssuedAt || p.ExpiresAt > p.IssuedAt + 120 ||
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
        return p;
    }

    public static NativeClassDecisionResult Resolve(NativeCatalogSnapshot catalog,
        NativeClassDecisionEvidence verified, CancellationToken token)
    {
        // Dispatch is Core-owned. Consumers send opaque choice keys and
        // resolved decision history, not class-specific DTOs or mechanics.
        if (verified.ClassId != "class.bard") return ResolveAutomatic(catalog, verified, token);
        const string expression = "expression";
        const string technique = "technique";
        const string specialization = "specialization";
        var occurrence = verified.ProposedOccurrenceId.ToString("D");
        var keys = verified.TargetLevel is 2 or 9
            ? new[] { occurrence + ":expertise:" + verified.TargetLevel + ":1",
                occurrence + ":expertise:" + verified.TargetLevel + ":2" } : [];
        if (verified.Selections.Keys.Any(k => !(verified.TargetLevel == 1 && k == expression) &&
            k != technique && k != specialization && !keys.Contains(k, StringComparer.Ordinal))) return new("invalid-choice");
        var prior = new List<NativeBardAcquisitionOutcome>();
        try
        {
            foreach (var row in verified.History)
            {
                var decision = row.Decisions.SingleOrDefault(d => d.DecisionId == NativeBardAcquisition.DecisionId);
                if (decision is null || decision.Outcome.Deserialize<NativeBardAcquisitionOutcome>(Wire) is not { } outcome ||
                    outcome.Artistic?.BardLevel != row.ClassLevel) return new("history-invalid");
                prior.Add(outcome);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        { return new("history-invalid"); }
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
            if (verified.ResourceAction is not { } action || binding.Character is not { } projected)
                return new(binding.Status, Projection: binding.Character);
            var matches = projected.Resources.Where(resource => resource.Id == action.ResourceId).Take(2).ToArray();
            if (action.Spend.HasValue == action.Rest.HasValue ||
                matches.Length != 1 || matches[0].Current is not int current)
                return new("resource-unavailable");
            var resource = matches[0];
            var change = action.Spend is int spend
                ? NativeResourceResolution.Spend(resource, current, spend)
                : NativeResourceResolution.Recover(resource, current, action.Rest!.Value);
            return new(binding.Status, Projection: projected, ResourceChange: change);
        }
        var context = new NativeBardAcquisitionContext(verified.CharacterId, verified.CharacterRevision,
            verified.OriginRevision, verified.ExistingOccurrenceId, occurrence, verified.TargetLevel, verified.Primary, prior);
        var selection = new NativeBardAcquisitionSelection(verified.Selections.GetValueOrDefault(expression),
            verified.Selections.GetValueOrDefault(technique),
            verified.Selections.Where(p => keys.Contains(p.Key, StringComparer.Ordinal)).ToDictionary(p => p.Key, p => p.Value),
            verified.Selections.GetValueOrDefault(specialization));
        var result = NativeBardAcquisition.Plan(catalog, context, selection, new Exact(context, selection), token);
        if (result.Status == "resolved" && result.Binding?.Character is { } advancedProjection &&
            VerifyAdditionalAcquisitionHistory(verified, advancedProjection) is { } priorHistoryStatus)
            return new(priorHistoryStatus);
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
        return new(result.Status, result.Plan, choices,
            result.Status == "resolved" ? result.Binding?.Character : null);
    }

    // An opt-in ordinary class uses the existing signed owner boundary and
    // the same detached plan/receipt contract as a decision-bearing class.
    // No arbitrary selected option, client grant or later-level reconstruction.
    private static NativeClassDecisionResult ResolveAutomatic(NativeCatalogSnapshot catalog,
        NativeClassDecisionEvidence verified, CancellationToken token)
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
            projection.ClassDecisionTracks is not { Count: 1 } tracks ||
            tracks[0].ClassId != verified.ClassId || tracks[0].OccurrenceId != occurrence ||
            tracks[0].ClassLevel != verified.TargetLevel ||
            !tracks[0].RequiredChoiceKeys.SequenceEqual(new[] { key }) ||
            !projection.RequiredChoices.Contains(key) ||
            projection.EarnedSpellAcquisitionGrants is null ||
            projection.Issues.Any(i => i.Code is "class-feature-provenance-invalid" or "class-feature-ancestry-invalid" or
                "grant-definition-unavailable" or "class-spell-acquisition-grant-unresolved"))
            return new("projection-unresolved");
        try
        {
            foreach (var row in verified.History)
            {
                var decision = row.Decisions.SingleOrDefault(d => d.DecisionId == NativeAutomaticClassAcquisition.DecisionId);
                if (decision is null) return new("automatic-progression-history-review-required");
                if (decision.Outcome.ValueKind != JsonValueKind.Object ||
                    decision.Outcome.EnumerateObject().Count() != 3 ||
                    decision.Outcome.Deserialize<NativeAutomaticClassLevelDecision>(Wire) !=
                        new NativeAutomaticClassLevelDecision(verified.ClassId, occurrence, row.ClassLevel) ||
                    row.Decisions.Any(d => d.DecisionId != NativeAutomaticClassAcquisition.DecisionId &&
                        d.DecisionId != NativeSpellAcquisitionGrantOccurrence.DecisionId))
                    return new("history-invalid");
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NotSupportedException)
        { return new("history-invalid"); }
        if (VerifyAdditionalAcquisitionHistory(verified, projection) is { } historyStatus)
            return new(historyStatus);
        projection = projection with { RequiredChoices = projection.RequiredChoices.Where(k => k != key).ToArray() };
        if (verified.Operation == "project")
        {
            if (verified.ResourceAction is not { } action) return new("resolved", Projection: projection);
            var matches = projection.Resources.Where(resource => resource.Id == action.ResourceId).Take(2).ToArray();
            if (action.Spend.HasValue == action.Rest.HasValue ||
                matches.Length != 1 || matches[0].Current is not int current)
                return new("resource-unavailable");
            var change = action.Spend is int spend
                ? NativeResourceResolution.Spend(matches[0], current, spend)
                : NativeResourceResolution.Recover(matches[0], current, action.Rest!.Value);
            return new("resolved", Projection: projection, ResourceChange: change);
        }
        // Ordinary prerequisite/option validation remains the existing owner
        // advancement gate. Do not issue a resolved plan with outstanding
        // mandatory native choices or invalid ordinary options.
        if (projection.RequiredChoices.Count != 0 ||
            projection.Issues.Any(i => i.Code is "option-advancement-unresolved" or "option-occurrence-unresolved" or
                "option-evaluation-unavailable" or "option-parent-unavailable" or "prerequisite-failed" or
                "exclusive-selection-conflict"))
            return new("choice-required");
        var grants = projection.EarnedSpellAcquisitionGrants.Where(g =>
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
            outcomes, verified.ProposedOccurrenceId), [], projection);
    }

    // Compare the derived grant descriptions with independently accepted
    // receipt outcomes, scoped to the history being restored. Never insert a
    // grant into an older receipt or substitute a current selection.
    private static string? VerifyAdditionalAcquisitionHistory(NativeClassDecisionEvidence verified,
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
        return null;
    }

    private sealed class ExactProjection(NativeClassDecisionEvidence evidence,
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
            NativeCatalogStore store, IServiceProvider services, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            if (http.Items[typeof(VerifiedCharacterSheetToolIdentity)] is not VerifiedCharacterSheetToolIdentity actor)
                return Error(401, "advancement_actor_unauthenticated");
            var catalog = store.Snapshot;
            if (catalog is null) return Error(503, "native_catalog_unavailable");
            if (request is null || request.CharacterId == Guid.Empty) return Error(400, "invalid_advancement_request");
            if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint)
                return Error(409, "native_content_changed");
            var authority = services.GetService<SignedNativeClassDecisionAuthority>();
            if (authority is null) return Error(422, "advancement_authority_unavailable");
            var verified = authority.Verify(actor.UserId, request, catalog);
            if (verified is null) return Error(422, "advancement_authority_unverified");
            var result = SignedNativeClassDecisionAuthority.Resolve(catalog, verified, http.RequestAborted);
            return Results.Ok(new { contractVersion = 1, catalog.RulesetId, catalog.Fingerprint,
                request.CharacterId, committed = false, result });
        });
    }
    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
}
