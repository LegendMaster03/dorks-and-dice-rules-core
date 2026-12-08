using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeSpellAcquisitionOperation { Acquire, Replace, Remove }
public enum NativeSpellAcquisitionCategory { Cantrip, Leveled, MysticArcanum }

// These are logical projections of verified character decisions and event
// receipts, not a second character persistence model. The host verifies their
// complete history, source ownership and current root revision.
public sealed record NativeAcquiredSpell(string AcquisitionEventId, string ClassId,
    string OccurrenceId, string SpellId, string OpportunityId);
public sealed record NativeSpellAcquisitionOpportunity(string Id, string ClassId,
    string OccurrenceId, int ClassLevel, NativeSpellAcquisitionOperation Operation,
    NativeSpellAcquisitionCategory Category, int MaximumAccessLevel,
    string? GrantSourceId = null, string? GrantOccurrenceId = null,
    IReadOnlyList<NativeSpellAccessResult>? Candidates = null);
/// <summary>Actual earned source occurrence, reconstructed from verified
/// decisions and receipts. The canonical definition supplies opportunities.</summary>
public sealed record NativeSpellAcquisitionGrantOccurrence(string SourceId,
    string GrantOccurrenceId, string TargetClassId, string TargetOccurrenceId,
    int GrantedAtClassLevel)
{
    public const string DecisionId = "spell-acquisition-grants";
}
/// <summary>Multiple grants may be earned by one verified class decision.</summary>
public sealed record NativeSpellAcquisitionGrantDecision(IReadOnlyList<NativeSpellAcquisitionGrantOccurrence> Grants);
/// <summary>Independently verified actual grant of a reusable method to one
/// repertoire. The catalog, not this receipt, supplies the method identities.
/// No public character projection accepts this record as entitlement evidence.</summary>
public sealed record NativeCastingMethodGrantOccurrence(string SourceId, string GrantOccurrenceId,
    string TargetClassId, string TargetOccurrenceId, int GrantedAtClassLevel)
{
    public const string DecisionId = "casting-method-grant";
}
public sealed record NativeVerifiedSpellState(IReadOnlyList<NativeAcquiredSpell> Acquired,
    IReadOnlyList<string> ConsumedOpportunityIds, IReadOnlyList<string> AcceptedEventIds,
    bool OpenSpellAccess = false,
    IReadOnlyList<NativeSpellAcquisitionGrantOccurrence>? AdditionalGrants = null,
    IReadOnlyList<NativeCastingMethodGrantOccurrence>? MethodGrants = null);
public sealed record NativeSpellAcquisitionContext(string OwnerId, long Revision,
    NativeCharacterRequest Character, NativeVerifiedSpellState State,
    string? CharacterId = null);
public sealed record NativeSpellAcquisitionCommand(string EventId, long ExpectedRevision,
    string OpportunityId, string OccurrenceId, NativeSpellAcquisitionOperation Operation,
    string? SpellId = null, string? PriorAcquisitionEventId = null);
public interface INativeSpellAcquisitionAuthority
{
    // Verify actual ownership, catalog, root revision, all acquired decisions,
    // complete receipt history and campaign Open Spell Access policy.
    bool AuthorizesState(NativeSpellAcquisitionContext context);
    // Verify the actual earned advancement occurrence/opportunity, event and
    // authorization to replace/remove where applicable. No production stub.
    bool AuthorizesOperation(NativeSpellAcquisitionContext context,
        NativeSpellAcquisitionCommand command);
}
public sealed record NativeVerifiedSpellEntitlement(NativeSpellAccessResult Access,
    string? AcquisitionEventId, string PaymentRoute,
    NativeSpellGrantScope? Grant = null,
    NativeSpellAcquisitionOpportunity? AcquisitionOpportunity = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeOrdinarySpellAttackProfile? AttackProfile = null);
public sealed record NativeVerifiedSpellAccessResult(string Status,
    IReadOnlyList<NativeVerifiedSpellEntitlement> Entitlements,
    IReadOnlyList<NativeSpellAcquisitionOpportunity> Opportunities,
    string? Reason = null, bool Committed = false,
    string? OwnerId = null, string? CharacterId = null, long? ExpectedRevision = null,
    string? RulesetId = null, string? Fingerprint = null,
    IReadOnlyList<NativeClassRepertoirePreview>? ClassRepertoires = null);
public sealed record NativeSpellAcquisitionResult(string Status,
    string? Reason = null, string? EventId = null, long? ExpectedRevision = null,
    string? OwnerId = null, string? RulesetId = null, string? Fingerprint = null,
    NativeVerifiedSpellState? Previous = null, NativeVerifiedSpellState? Next = null,
    IReadOnlyList<NativeLearnedSpellSelection>? PreviousDecisions = null,
    IReadOnlyList<NativeLearnedSpellSelection>? NextDecisions = null,
    NativeSpellAcquisitionOpportunity? Opportunity = null, bool Committed = false,
    string? CharacterId = null);

/// <summary>Authoritative in-process plans only; never authenticate a browser
/// request, persist decisions, or execute a spell.</summary>
public static class NativeSpellAcquisition
{
    private static bool Id(string? x) => x is { Length: > 0 and <= 256 } &&
        x == x.Trim() && !x.Any(char.IsControl);
    private static NativeVerifiedSpellAccessResult AccessFail(string reason) =>
        new("unresolved", [], [], reason);

    public static NativeVerifiedSpellAccessResult ResolveAccess(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext context, INativeSpellAcquisitionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authority);
        if (!Valid(catalog, context)) return AccessFail("spell-state-invalid");
        if (!authority.AuthorizesState(context)) return AccessFail("spell-state-unauthorized");
        return Evaluate(catalog, context);
    }

    private static bool Valid(NativeCatalogSnapshot catalog, NativeSpellAcquisitionContext c)
    {
        if (!Id(c.OwnerId) || !Id(c.CharacterId) || c.Revision is < 0 or long.MaxValue || c.Character is null ||
            c.Character.RulesetId != catalog.RulesetId || c.Character.Fingerprint != catalog.Fingerprint ||
            c.State is not { Acquired: not null, ConsumedOpportunityIds: not null, AcceptedEventIds: not null } s ||
            s.Acquired.Count > 4096 || s.ConsumedOpportunityIds.Count > 16384 || s.AcceptedEventIds.Count > 16384 ||
            s.ConsumedOpportunityIds.Any(x => !Id(x)) || s.AcceptedEventIds.Any(x => !Id(x)) ||
            s.ConsumedOpportunityIds.Distinct(StringComparer.Ordinal).Count() != s.ConsumedOpportunityIds.Count ||
            s.AcceptedEventIds.Distinct(StringComparer.Ordinal).Count() != s.AcceptedEventIds.Count)
            return false;
        var additional = s.AdditionalGrants ?? [];
        if (additional.Count > 4096 ||
            additional.Any(g => g is null || !Id(g.SourceId) || !Id(g.GrantOccurrenceId) ||
                !Id(g.TargetClassId) || !Id(g.TargetOccurrenceId) ||
                g.GrantedAtClassLevel is < 1 or > 20) ||
            additional.Select(g => g.GrantOccurrenceId).Distinct(StringComparer.Ordinal).Count() != additional.Count)
            return false;
        var methods = s.MethodGrants ?? [];
        if (methods.Count > 128 ||
            methods.Any(g => g is null || !Id(g.SourceId) || !Id(g.GrantOccurrenceId) ||
                !Id(g.TargetClassId) || !Id(g.TargetOccurrenceId) || g.GrantedAtClassLevel is < 1 or > 20) ||
            methods.Select(g => g.GrantOccurrenceId).Distinct(StringComparer.Ordinal).Count() != methods.Count ||
            methods.Select(g => (g.SourceId, g.TargetOccurrenceId)).Distinct().Count() != methods.Count)
            return false;
        return s.Acquired.All(a => a is not null && Id(a.AcquisitionEventId) && Id(a.ClassId) &&
            Id(a.OccurrenceId) && Id(a.SpellId) && Id(a.OpportunityId) &&
            s.AcceptedEventIds.Contains(a.AcquisitionEventId, StringComparer.Ordinal) &&
            s.ConsumedOpportunityIds.Contains(a.OpportunityId, StringComparer.Ordinal)) &&
            s.Acquired.Select(a => a.AcquisitionEventId).Distinct(StringComparer.Ordinal).Count() == s.Acquired.Count &&
            s.Acquired.Select(a => (a.OccurrenceId, a.SpellId)).Distinct().Count() == s.Acquired.Count &&
            s.Acquired.Select(a => a.OpportunityId).Distinct(StringComparer.Ordinal).Count() == s.Acquired.Count;
    }

    // Called only after the ordinary operation authority has verified this exact state.
    internal static NativeVerifiedSpellAccessResult EvaluateVerifiedState(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext context) => Valid(catalog, context)
            ? Evaluate(catalog, context) : AccessFail("spell-state-invalid");

    private static NativeVerifiedSpellAccessResult Evaluate(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext context)
    {
        var input = context.Character;
        var state = context.State;
        var decisions = input.LearnedSpellSelections ?? [];
        if (decisions.Count > 4096 || decisions.Any(d => d is null ||
                !Id(d.OccurrenceId) || !Id(d.SpellId)))
            return AccessFail("recorded-spell-decisions-invalid");
        var proven = state.Acquired.Select(a => new NativeLearnedSpellSelection(a.OccurrenceId, a.SpellId)).ToArray();
        // Native persisted decisions and active acquisition receipts must agree
        // exactly. Historical provisional choices are not a migration source.
        if (decisions.Count != proven.Length ||
            proven.Any(a => decisions.Count(d => d == a) != 1))
            return AccessFail("acquisition-decision-mismatch");
        var methodGrants = state.MethodGrants ?? [];
        // Every grant must be consumed by exactly one actual authored casting
        // track. An unrelated, nonexistent or future occurrence is not ignored.
        foreach (var grant in methodGrants)
        {
            var matching = input.Advancements?.Where(a => a is not null &&
                a.OccurrenceId == grant.TargetOccurrenceId && a.ClassId == grant.TargetClassId).ToArray();
            if (matching is not { Length: 1 } || matching[0].Level < grant.GrantedAtClassLevel ||
                !catalog.TryGetById(grant.TargetClassId, out var entity) || entity is null ||
                !entity.Definition.TryGetProperty("definition", out var body) ||
                body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("spellcasting", out _))
                return AccessFail("method-grant-target-mismatch");
        }
        var arcanumOpportunities = new List<NativeSpellAcquisitionOpportunity>();
        foreach (var track in input.Advancements.Where(track => track.ClassId == "class.warlock"))
        {
            if (!catalog.TryGetById(track.ClassId, out var entity) || entity is null ||
                !entity.Definition.TryGetProperty("definition", out var body) ||
                !body.TryGetProperty("progression", out var progression) ||
                progression.ValueKind != JsonValueKind.Array) return AccessFail("arcanum-progression-unresolved");
            var earnedScopes = new List<NativeSpellAccessResult>();
            foreach (var row in progression.EnumerateArray().OrderBy(row => Number(row, "level")))
            {
                if (Number(row, "level") is not int level || level > track.Level ||
                    !row.TryGetProperty("featureGrants", out var features) || features.ValueKind != JsonValueKind.Array)
                    continue;
                var couldReplace = earnedScopes.Count > 0;
                foreach (var tier in Enumerable.Range(6, 4).Where(tier => features.EnumerateArray()
                    .Any(feature => feature.ValueKind == JsonValueKind.String &&
                        feature.GetString() == NativeMysticArcanum.SourceId(tier))))
                {
                    var scope = NativeMysticArcanum.Scope(catalog, track.OccurrenceId, tier);
                    if (scope is null) return AccessFail("arcanum-spells-unresolved");
                    var candidates = scope.SpellIds.Select(id => NativeSpellAccess.Evaluate(catalog, scope, id))
                        .Where(result => result.Status == "eligible").ToArray();
                    if (candidates.Length == 0) return AccessFail("arcanum-spells-unresolved");
                    earnedScopes.AddRange(candidates);
                    var id = track.OccurrenceId + ":arcanum:" + tier;
                    if (!Id(id) || arcanumOpportunities.Any(opportunity => opportunity.Id == id))
                        return AccessFail("arcanum-progression-unresolved");
                    arcanumOpportunities.Add(new(id,
                        track.ClassId, track.OccurrenceId, level, NativeSpellAcquisitionOperation.Acquire,
                        NativeSpellAcquisitionCategory.MysticArcanum, tier, scope.SourceId,
                        Candidates: candidates));
                }
                if (couldReplace)
                    arcanumOpportunities.Add(new(track.OccurrenceId + ":arcanum-replace:" + level,
                        track.ClassId, track.OccurrenceId, level, NativeSpellAcquisitionOperation.Replace,
                        NativeSpellAcquisitionCategory.MysticArcanum, 9, Candidates: earnedScopes.ToArray()));
            }
        }
        var arcanumReceipts = state.Acquired.Where(receipt =>
            arcanumOpportunities.Any(opportunity => opportunity.Id == receipt.OpportunityId)).ToArray();
        var ordinaryDecisions = proven.Where(selection => !arcanumReceipts.Any(receipt =>
            receipt.OccurrenceId == selection.OccurrenceId && receipt.SpellId == selection.SpellId)).ToArray();
        var access = NativeCharacterSpellAccess.ProjectWithVerifiedMethods(catalog,
            input with { LearnedSpellSelections = ordinaryDecisions }, methodGrants, state.AdditionalGrants);
        if (access.Status == "unresolved") return AccessFail("character-advancement-unresolved");
        var entitlements = new List<NativeVerifiedSpellEntitlement>();
        var opportunities = new List<NativeSpellAcquisitionOpportunity>();
        var resolvedAcquired = new HashSet<string>(StringComparer.Ordinal);
        var resolvedAdditional = new HashSet<string>(StringComparer.Ordinal);
        foreach (var repertoire in access.ClassRepertoires ?? [])
        {
            if (repertoire.Status != "resolved")
                return AccessFail(repertoire.Reason ?? "class-repertoire-unresolved");
            if (!catalog.TryGetById(repertoire.ClassId, out var entity) || entity is null ||
                !entity.Definition.TryGetProperty("definition", out var definition))
                return AccessFail("class-source-unavailable");
            var track = input.Advancements.Single(x => x.OccurrenceId == repertoire.OccurrenceId);
            var scoped = state.Acquired.Where(a => a.OccurrenceId == repertoire.OccurrenceId &&
                !arcanumReceipts.Contains(a)).ToArray();
            if (scoped.Any(a => a.ClassId != repertoire.ClassId) ||
                (repertoire.KnowledgePolicy == "full-list" && scoped.Length != 0))
                return AccessFail("acquisition-source-mismatch");
            var route = Text(definition, "standardCastingContribution") is
                "full" or "half-up" or "half-down" or "third-down" ? "ordinary" :
                definition.TryGetProperty("spellcasting", out var casting) &&
                Text(casting, "paymentRoute") == "pact-magic" &&
                access.ClassProfiles.Any(p => p.ClassId == track.ClassId &&
                    p.OccurrenceId == track.OccurrenceId && p.IndependentCastingResource?.Id == "resource.pact-magic")
                    ? "pact-magic" : "unresolved";
            var additional = (state.AdditionalGrants ?? [])
                .Where(g => g.TargetOccurrenceId == track.OccurrenceId).ToArray();
            if (additional.Any(g => g.TargetClassId != track.ClassId || g.GrantedAtClassLevel > track.Level))
                return AccessFail("additional-grant-target-mismatch");
            if (NativeEarnedSpellAcquisitionGrants.BonusCapacity(catalog, track, additional) is null)
                return AccessFail("additional-grant-invalid");
            var authored = Opportunities(catalog, definition, track, additional);
            foreach (var grant in additional) resolvedAdditional.Add(grant.GrantOccurrenceId);
            if (authored is null) return AccessFail("acquisition-opportunity-definition-invalid");
            if (scoped.Any(a => !authored.Any(o => o.Id == a.OpportunityId &&
                    (o.Operation is NativeSpellAcquisitionOperation.Acquire or NativeSpellAcquisitionOperation.Replace) &&
                    repertoire.EligibleCandidates.Any(e => e.SpellId == a.SpellId &&
                        e.Facts is { } facts && facts.Level <= o.MaximumAccessLevel &&
                        (facts.Level == 0) == (o.Category == NativeSpellAcquisitionCategory.Cantrip)))))
                return AccessFail("acquisition-opportunity-mismatch");
            foreach (var a in scoped) resolvedAcquired.Add(a.AcquisitionEventId);
            bool unlimited = repertoire.KnowledgePolicy == "full-list" || state.OpenSpellAccess;
            foreach (var grant in unlimited ? repertoire.EligibleCandidates : repertoire.GrantedSpells)
            {
                var receipt = scoped.SingleOrDefault(a => a.SpellId == grant.SpellId);
                if (!unlimited && receipt is null) continue;
                // Bind the single actual eligible spell to its verified source.
                // B reuses NativeSpellAccess against this exact scoped grant.
                var scope = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
                    grant.GrantId!, grant.SourceId!, grant.OccurrenceId!,
                    repertoire.MaximumAccessLevel!.Value, grant.CastingAbility!,
                    [grant.SpellId], grant.CompatibleMethods);
                var opportunity = receipt is null ? null : authored.Single(o => o.Id == receipt.OpportunityId);
                entitlements.Add(new(grant, receipt?.AcquisitionEventId,
                    grant.Facts!.Level == 0 ? "at-will" : route, scope, opportunity));
            }
            // Open/full-list access is derived and does not consume or create
            // learned decisions. Existing finite selections remain intact.
            if (!unlimited)
                opportunities.AddRange(authored.Where(o =>
                    !state.ConsumedOpportunityIds.Contains(o.Id, StringComparer.Ordinal)));
        }
        var arcanumTiers = new HashSet<(string Occurrence, int Tier)>();
        foreach (var receipt in arcanumReceipts)
        {
            var opportunity = arcanumOpportunities.Single(o => o.Id == receipt.OpportunityId);
            var candidate = opportunity.Candidates!.SingleOrDefault(c => c.SpellId == receipt.SpellId);
            if (candidate?.Facts is not { Level: int tier } || candidate.GrantId is null ||
                receipt.ClassId != opportunity.ClassId || receipt.OccurrenceId != opportunity.OccurrenceId ||
                !arcanumTiers.Add((receipt.OccurrenceId, tier)) ||
                !state.ConsumedOpportunityIds.Contains(receipt.OccurrenceId + ":arcanum:" + tier, StringComparer.Ordinal))
                return AccessFail("arcanum-opportunity-mismatch");
            var scope = NativeMysticArcanum.Scope(catalog, receipt.OccurrenceId, tier)!;
            entitlements.Add(new(candidate, receipt.AcquisitionEventId, "mystic-arcanum",
                scope with { SpellIds = [receipt.SpellId] }, opportunity));
            resolvedAcquired.Add(receipt.AcquisitionEventId);
        }
        opportunities.AddRange(arcanumOpportunities.Where(o => !state.ConsumedOpportunityIds.Contains(o.Id,
            StringComparer.Ordinal) && (o.Operation == NativeSpellAcquisitionOperation.Acquire ||
                arcanumTiers.Any(tier => tier.Occurrence == o.OccurrenceId))));
        if (resolvedAcquired.Count != state.Acquired.Count)
            return AccessFail("acquisition-source-unavailable");
        if (resolvedAdditional.Count != (state.AdditionalGrants?.Count ?? 0))
            return AccessFail("additional-grant-target-unavailable");
        // The separately projected fixed cantrip grant has no learned
        // receipt or capacity cost. Publish its exact source with the
        // existing at-will payment route, never ordinary/Pact payment.
        // Other fixed or innate payment routes retain their own evaluators.
        foreach (var grant in access.FixedClassSpells)
        {
            if (grant.Status != "eligible" || grant.Facts?.Level != 0 ||
                grant.GrantId is null || grant.SourceId is null ||
                grant.OccurrenceId is null || grant.CastingAbility is null)
                continue;
            if (!input.Advancements.Any(track => track.OccurrenceId == grant.OccurrenceId) ||
                entitlements.Any(e => e.Access.GrantId == grant.GrantId))
                return AccessFail("fixed-class-grant-conflict");
            var scope = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
                grant.GrantId, grant.SourceId, grant.OccurrenceId, 0, grant.CastingAbility,
                [grant.SpellId], grant.CompatibleMethods);
            entitlements.Add(new(grant, null, "at-will", scope));
        }
        return new("resolved", entitlements.Select(entitlement => entitlement with
            { AttackProfile = NativeOrdinarySpellAttackProfile.Read(catalog, entitlement.Access.SpellId) }).ToArray(),
            opportunities.ToArray(),
            OwnerId: context.OwnerId, CharacterId: context.CharacterId, ExpectedRevision: context.Revision,
            RulesetId: catalog.RulesetId, Fingerprint: catalog.Fingerprint,
            ClassRepertoires: access.ClassRepertoires);
    }

    // Explicit row grants; a capacity is not an acquisition/replacement event.
    // Missing acquisition fields mean no authored opportunities, not unlimited.
    private static IReadOnlyList<NativeSpellAcquisitionOpportunity>? Opportunities(
        NativeCatalogSnapshot catalog, JsonElement definition, NativeAdvancement track,
        IReadOnlyList<NativeSpellAcquisitionGrantOccurrence> additional)
    {
        if (!definition.TryGetProperty("progression", out var progression) ||
            progression.ValueKind != JsonValueKind.Array) return null;
        var results = new List<NativeSpellAcquisitionOpportunity>();
        for (int level = 1; level <= track.Level; level++)
        {
            var rows = progression.EnumerateArray().Where(r => Number(r, "level") == level).Take(2).ToArray();
            if (rows.Length > 1) return null;
            if (rows.Length == 0) continue;
            var row = rows[0];
            int? tier = Number(row, "maximumSpellAccessLevel");
            if (row.TryGetProperty("spellAcquisition", out var grants) &&
                !Add(grants, track.ClassId, level, tier, null))
                return null;
            // An earned canonical class feature can explicitly grant an
            // opportunity against its granting class repertoire. Mere presence
            // in SelectedOptions or the catalog does not establish ownership.
            if (!row.TryGetProperty("featureGrants", out var features)) continue;
            if (features.ValueKind != JsonValueKind.Array) return null;
            var seenFeatures = new HashSet<string>(StringComparer.Ordinal);
            foreach (var featureId in features.EnumerateArray())
            {
                if (featureId.ValueKind != JsonValueKind.String || featureId.GetString() is not { } source ||
                    !Id(source) || !seenFeatures.Add(source))
                    return null;
                if (!catalog.TryGetById(source, out var feature) || feature is null ||
                    !feature.Definition.TryGetProperty("definition", out var featureDefinition) ||
                    featureDefinition.ValueKind != JsonValueKind.Object ||
                    !featureDefinition.TryGetProperty("mechanics", out var mechanics) ||
                    mechanics.ValueKind != JsonValueKind.Object ||
                    !mechanics.TryGetProperty("spellAcquisition", out var featureGrant))
                    continue;
                if (featureGrant.ValueKind != JsonValueKind.Object) return null;
                if (Text(featureGrant, "target") == "selected-class-repertoire")
                {
                    // Only the verified additional-grant state below may
                    // create an opportunity for this receipt-bound feature.
                    // The ordinary row alone must not award it a second time.
                    if (!NativeEarnedSpellAcquisitionGrants.IsReceiptBoundProgressionGrant(
                        feature.Definition, featureGrant, source, track.ClassId, level))
                        return null;
                    continue;
                }
                if (Text(featureGrant, "target") != "granting-class-repertoire" ||
                    !featureGrant.TryGetProperty("opportunities", out var counts) ||
                    !Add(counts, source, level, tier, source))
                    return null;
            }
        }
        foreach (var occurrence in additional)
        {
            if (!catalog.TryGetById(occurrence.SourceId, out var source) || source is null ||
                !source.Definition.TryGetProperty("definition", out var sourceDefinition) ||
                sourceDefinition.ValueKind != JsonValueKind.Object ||
                !sourceDefinition.TryGetProperty("mechanics", out var mechanics) ||
                mechanics.ValueKind != JsonValueKind.Object ||
                !mechanics.TryGetProperty("spellAcquisition", out var grant) ||
                grant.ValueKind != JsonValueKind.Object ||
                Text(grant, "target") != "selected-class-repertoire" ||
                !grant.TryGetProperty("opportunities", out var counts))
                return null;
            var status = Text(sourceDefinition, "rulesStatus") ?? Text(source.Definition, "rulesStatus");
            if (status is not null && (status.Contains("gated", StringComparison.OrdinalIgnoreCase) ||
                status.Contains("legacy", StringComparison.OrdinalIgnoreCase))) return null;
            var row = progression.EnumerateArray().Where(r =>
                Number(r, "level") == occurrence.GrantedAtClassLevel).Take(2).ToArray();
            if (row.Length != 1 ||
                !Add(counts, occurrence.SourceId, occurrence.GrantedAtClassLevel,
                    Number(row[0], "maximumSpellAccessLevel"), null, occurrence.GrantOccurrenceId))
                return null;
        }
        return results;

        bool Add(JsonElement grants, string grantSource, int level, int? tier, string? feature,
            string? externalOccurrence = null)
        {
            if (grants.ValueKind != JsonValueKind.Object || tier is not (>= 0 and <= 9))
                return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in grants.EnumerateObject())
            {
                var kind = property.Name switch
                {
                    "acquireCantrips" => (NativeSpellAcquisitionOperation.Acquire, NativeSpellAcquisitionCategory.Cantrip),
                    "acquireSpells" => (NativeSpellAcquisitionOperation.Acquire, NativeSpellAcquisitionCategory.Leveled),
                    "replaceCantrips" => (NativeSpellAcquisitionOperation.Replace, NativeSpellAcquisitionCategory.Cantrip),
                    "replaceSpells" => (NativeSpellAcquisitionOperation.Replace, NativeSpellAcquisitionCategory.Leveled),
                    "removeCantrips" => (NativeSpellAcquisitionOperation.Remove, NativeSpellAcquisitionCategory.Cantrip),
                    "removeSpells" => (NativeSpellAcquisitionOperation.Remove, NativeSpellAcquisitionCategory.Leveled),
                    _ => ((NativeSpellAcquisitionOperation)(-1), (NativeSpellAcquisitionCategory)(-1))
                };
                if (!seen.Add(property.Name) || !Enum.IsDefined(kind.Item1) ||
                    property.Value.ValueKind != JsonValueKind.Number ||
                    !property.Value.TryGetInt32(out int count) || count is < 0 or > 4096 ||
                    results.Count + count > 4096) return false;
                for (int i = 0; i < count; i++)
                {
                    string id = externalOccurrence is not null
                        ? "external:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                            JsonSerializer.Serialize(new[] { track.ClassId, track.OccurrenceId,
                                grantSource, externalOccurrence, level.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                property.Name, i.ToString(System.Globalization.CultureInfo.InvariantCulture) })))).ToLowerInvariant()
                        : feature is null
                            ? $"{track.OccurrenceId.Length}:{track.OccurrenceId}:{level}:{property.Name}:{i}"
                            : $"{track.OccurrenceId.Length}:{track.OccurrenceId}:{level}:feature:{feature.Length}:{feature}:{property.Name}:{i}";
                    if (!Id(id)) return false;
                    results.Add(new(id, track.ClassId, track.OccurrenceId, level, kind.Item1, kind.Item2,
                        tier.Value, grantSource, externalOccurrence));
                }
            }
            return true;
        }
    }

    public static NativeSpellAcquisitionResult Resolve(NativeCatalogSnapshot catalog,
        NativeSpellAcquisitionContext context, NativeSpellAcquisitionCommand command,
        INativeSpellAcquisitionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authority);
        NativeSpellAcquisitionResult Fail(string status, string reason) => new(status, reason);
        if (!Valid(catalog, context) || !Id(command.EventId) || !Id(command.OpportunityId) ||
            !Id(command.OccurrenceId) || !Enum.IsDefined(command.Operation))
            return Fail("invalid-input", "Invalid source, state or operation.");
        if (command.ExpectedRevision != context.Revision) return Fail("stale-revision", "Character revision changed.");
        var state = context.State;
        if (state.AcceptedEventIds.Contains(command.EventId, StringComparer.Ordinal) ||
            state.ConsumedOpportunityIds.Contains(command.OpportunityId, StringComparer.Ordinal))
            return Fail("duplicate-event", "Event or opportunity already consumed.");
        var access = ResolveAccess(catalog, context, authority);
        if (access.Status != "resolved") return Fail("source-unresolved", access.Reason!);
        var opportunity = access.Opportunities.SingleOrDefault(o => o.Id == command.OpportunityId &&
            o.OccurrenceId == command.OccurrenceId && o.Operation == command.Operation);
        if (opportunity is null) return Fail("opportunity-unavailable", "No matching authored opportunity.");
        if (!authority.AuthorizesOperation(context, command))
            return Fail("unauthorized", "The host did not verify the exact earned opportunity and event.");
        bool removing = command.Operation != NativeSpellAcquisitionOperation.Acquire;
        bool adding = command.Operation != NativeSpellAcquisitionOperation.Remove;
        if (removing != (command.PriorAcquisitionEventId is not null) ||
            adding != (command.SpellId is not null) ||
            (adding && !Id(command.SpellId)))
            return Fail("invalid-input", "Incorrect acquisition or replacement fields.");
        var previous = state.Acquired.SingleOrDefault(a => a.AcquisitionEventId == command.PriorAcquisitionEventId &&
            a.ClassId == opportunity.ClassId && a.OccurrenceId == command.OccurrenceId);
        if (removing && previous is null)
            return Fail("spell-ineligible", "Replacement/removal requires exact acquired source.");
        var input = context.Character;
        if (opportunity.Category == NativeSpellAcquisitionCategory.MysticArcanum)
        {
            var proposed = opportunity.Candidates!.SingleOrDefault(c => c.SpellId == command.SpellId);
            var prior = access.Entitlements.SingleOrDefault(e => e.PaymentRoute == "mystic-arcanum" &&
                previous is not null && e.AcquisitionEventId == previous.AcquisitionEventId);
            if (proposed?.Facts is null || !adding ||
                removing && prior?.Access.Facts?.Level != proposed.Facts.Level ||
                state.Acquired.Any(a => a.OccurrenceId == opportunity.OccurrenceId && a.SpellId == command.SpellId))
                return Fail("spell-ineligible", "Select an eligible Mystic Arcanum spell of the same tier.");
        }
        else
        {
            var projection = NativeCharacterSpellAccess.ProjectWithVerifiedMethods(catalog, input with
            {
                LearnedSpellSelections = state.Acquired.Where(a => !access.Entitlements.Any(e => e.AcquisitionEventId == a.AcquisitionEventId &&
                    e.PaymentRoute == "mystic-arcanum")).Select(a =>
                    new NativeLearnedSpellSelection(a.OccurrenceId, a.SpellId)).ToArray()
            }, state.MethodGrants ?? [], state.AdditionalGrants);
            var repertoire = projection.ClassRepertoires!.Single(r => r.OccurrenceId == command.OccurrenceId);
            bool Category(NativeSpellAccessResult e) => e.Facts is { } facts &&
                (facts.Level == 0) == (opportunity.Category == NativeSpellAcquisitionCategory.Cantrip);
            if (removing && !repertoire.EligibleCandidates.Any(e => e.SpellId == previous!.SpellId && Category(e)))
                return Fail("spell-ineligible", "The prior acquisition has the wrong category.");
            if (adding && (!repertoire.EligibleCandidates.Any(e => e.SpellId == command.SpellId &&
                        Category(e) && e.Facts!.Level <= opportunity.MaximumAccessLevel) ||
                    state.Acquired.Any(a => a.OccurrenceId == command.OccurrenceId && a.SpellId == command.SpellId)))
                return Fail("spell-ineligible", "Spell is outside the opportunity, already acquired or above its tier.");
        }

        var beforeDecisions = (input.LearnedSpellSelections ?? []).ToArray();
        var decisions = beforeDecisions.ToList();
        var acquired = state.Acquired.ToList();
        if (removing)
        {
            acquired.Remove(previous!);
            decisions.Remove(new(previous!.OccurrenceId, previous.SpellId));
        }
        if (adding)
        {
            var decision = new NativeLearnedSpellSelection(command.OccurrenceId, command.SpellId!);
            if (decisions.Contains(decision))
                return Fail("decision-conflict", "An acquired decision already exists.");
            decisions.Add(decision);
            acquired.Add(new(command.EventId, opportunity.ClassId, opportunity.OccurrenceId,
                command.SpellId!, opportunity.Id));
        }
        var next = state with
        {
            Acquired = acquired.ToArray(),
            ConsumedOpportunityIds = state.ConsumedOpportunityIds.Append(opportunity.Id).ToArray(),
            AcceptedEventIds = state.AcceptedEventIds.Append(command.EventId).ToArray()
        };
        var nextContext = context with
        {
            Character = input with { LearnedSpellSelections = decisions.ToArray() },
            State = next
        };
        if (!Valid(catalog, nextContext) || Evaluate(catalog, nextContext).Status != "resolved")
            return Fail("acquisition-limit-or-state-conflict", "The resulting acquired repertoire is not valid.");
        return new("resolved", EventId: command.EventId, ExpectedRevision: context.Revision,
            OwnerId: context.OwnerId, RulesetId: catalog.RulesetId, Fingerprint: catalog.Fingerprint,
            Previous: state, Next: next, PreviousDecisions: beforeDecisions,
            NextDecisions: decisions.ToArray(), Opportunity: opportunity, CharacterId: context.CharacterId);
    }

    private static string? Text(JsonElement d, string key) =>
        d.ValueKind == JsonValueKind.Object && d.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static int? Number(JsonElement d, string key) =>
        d.ValueKind == JsonValueKind.Object && d.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : null;
}
