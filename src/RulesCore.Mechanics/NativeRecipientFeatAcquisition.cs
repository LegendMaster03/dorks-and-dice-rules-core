using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Logical evidence from the existing character acquisition and
/// receipt owner, not a second feat ledger. Only the explicitly opted-in
/// recipient-aware feat declarations enter this bounded adapter.</summary>
public sealed record NativeRecipientFeatScope(Guid OwnerId, Guid CharacterId,
    long CharacterRevision, string RulesetId, string Fingerprint);
public sealed record NativeRecipientFeatReceipt(string EventId, string FeatId,
    string OpportunityId, string SourceOccurrenceId, long AcceptedRevision, string? AbilityAllocation = null, string? TrainingAllocation = null);
public sealed record NativeRecipientFeatEvidence(NativeRecipientFeatScope Scope,
    IReadOnlyList<NativeRecipientFeatReceipt> ActiveReceipts,
    IReadOnlyList<string> AcceptedEventIds, IReadOnlyList<string> ConsumedOpportunityIds);
public sealed record NativeRecipientFeatCommand(NativeRecipientFeatScope Scope, string EventId,
    string FeatId, string OpportunityId, string SourceOccurrenceId, string? AbilityAllocation = null, string? TrainingAllocation = null);

/// <summary>In-process existing owner contract. Load the authenticated
/// character's actual current saved receipts and complete consumed event/
/// opportunity history, including inactive receipts. Verify entitlement to
/// the exact acquisition opportunity, canonical source, prerequisites not
/// expressed in the bounded feat declaration, and any cost. No default or
/// request-body authority implementation. The owner commits through its
/// existing transaction, receiving all dependent grants and costs or none.</summary>
public interface INativeRecipientFeatAcquisitionAuthority
{
    NativeRecipientFeatEvidence? Load(NativeRecipientFeatScope scope);
    bool AuthorizesAcquisition(NativeRecipientFeatEvidence current, NativeRecipientFeatCommand command);

    // Loaded from the actual owner state. An uncommitted requested level or an
    // ability score asserted by the client is not evidence of eligibility.
    int? ReadEarnedCharacterLevel(NativeRecipientFeatScope scope) => null;
    bool UsesGeneralFeatProgression(NativeRecipientFeatScope scope) => false;
    IReadOnlyDictionary<string, int>? ReadEffectiveAbilityScores(NativeRecipientFeatScope scope) => null;
    IReadOnlySet<string>? ReadTrainedSkillIds(NativeRecipientFeatScope scope) => null;
}

/// <summary>Opaque in-process restored evidence. It can only be produced by
/// the owner-loaded Restore operation; raw scopes are not accepted by the
/// personal projection entry points as non-class evidence.</summary>
public sealed class NativeRestoredRecipientFeats
{
    internal NativeRestoredRecipientFeats(NativeRecipientFeatScope scope,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> scopes, bool usesGeneralFeatProgression = false)
    {
        Scope = scope;
        Scopes = Array.AsReadOnly(scopes.ToArray());
        UsesGeneralFeatProgression = usesGeneralFeatProgression;
    }
    public NativeRecipientFeatScope Scope { get; }
    internal bool UsesGeneralFeatProgression { get; }
    public IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> Scopes { get; }
}

public sealed record NativeRecipientFeatRestoreResult(string Status,
    NativeRestoredRecipientFeats? Restored = null, string? Reason = null);
public sealed record NativeRecipientFeatAcquisitionPlan(string Status,
    NativeRecipientFeatScope? Scope = null, NativeRecipientFeatReceipt? Receipt = null,
    string? Reason = null, bool Committed = false);

public static class NativeRecipientFeatAcquisition
{
    public static bool IsTrainingOption(NativeCatalogSnapshot catalog, string id) =>
        NativeRecipientFeatureGrants.IsGeneralFeatTrainingOption(catalog, id);

    private static bool Id(string? s) => s is { Length: > 0 and <= 160 } &&
        s == s.Trim() && !s.Any(char.IsControl);
    private static bool Valid(NativeCatalogSnapshot catalog, NativeRecipientFeatScope? s) =>
        s is not null && s.OwnerId != Guid.Empty && s.CharacterId != Guid.Empty &&
        s.CharacterRevision is >= 0 and < long.MaxValue &&
        s.RulesetId == catalog.RulesetId && s.Fingerprint == catalog.Fingerprint;
    private static bool Keys(IReadOnlyList<string>? keys) => NativeAcquisitionReceiptHistory.ValidKeys(keys);

    private static NativeVerifiedRecipientAcquisitionProjection[]? Canonical(
        NativeCatalogSnapshot catalog, NativeRecipientFeatScope scope,
        IReadOnlyList<NativeRecipientFeatReceipt> receipts)
    {
        var scopes = new List<NativeVerifiedRecipientAcquisitionProjection>();
        foreach (var receipt in receipts)
        {
            if (!catalog.TryGetById(receipt.FeatId, out var feat) || feat?.Category != "feat")
                return null;
            var general = NativeRecipientFeatureGrants.True(feat.Definition, "generalFeat");
            if (general != (receipt.SourceOccurrenceId == NativeGeneralFeatProgression.RuleId) ||
                general && NativeGeneralFeatProgression.Earned(catalog, int.MaxValue)
                    ?.Any(o => o.Id == receipt.OpportunityId) != true)
                return null;
            var source = new NativeNonClassAcquisitionIdentity("feat", receipt.EventId, receipt.AcceptedRevision, receipt.AbilityAllocation, receipt.TrainingAllocation);
            var identity = new NativeFeatureAcquisitionIdentity(receipt.FeatId, receipt.FeatId, null, 0, NonClass: source);
            if (NativeRecipientFeatureGrants.Read(catalog, identity) is not { } acquired) return null;
            // Canonical catalog data, not caller-supplied grant bodies.
            scopes.Add(new(scope.CharacterId, scope.CharacterRevision, scope.RulesetId, scope.Fingerprint,
                null, null, 0, Array.AsReadOnly(new[] { acquired }), source));
        }
        return NativeCompanionRecipientBinding.ReadAcquisitions(catalog, scope.CharacterId, scope.CharacterRevision,
            scopes) is null ? null : scopes.ToArray();
    }

    private static NativeRecipientFeatEvidence? Load(NativeCatalogSnapshot catalog,
        NativeRecipientFeatScope scope, INativeRecipientFeatAcquisitionAuthority authority)
    {
        if (!Valid(catalog, scope) || authority.Load(scope) is not { } e || e.Scope != scope ||
            !Keys(e.AcceptedEventIds) || !Keys(e.ConsumedOpportunityIds) ||
            e.ActiveReceipts is not { Count: <= 4096 } receipts ||
            receipts.Any(r => r is null || !Id(r.EventId) || !Id(r.FeatId) ||
                !Id(r.OpportunityId) || !Id(r.SourceOccurrenceId) ||
                r.AcceptedRevision < 0 || r.AcceptedRevision > scope.CharacterRevision ||
                r.EventId == r.OpportunityId || r.AbilityAllocation?.Length > 80 || r.TrainingAllocation?.Length > 482 ||
                !e.AcceptedEventIds.Contains(r.EventId, StringComparer.Ordinal) ||
                !e.ConsumedOpportunityIds.Contains(r.OpportunityId, StringComparer.Ordinal)) ||
            receipts.Select(r => r.OpportunityId).Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            receipts.Select(r => r.EventId).Distinct(StringComparer.Ordinal).Count() != receipts.Count ||
            receipts.GroupBy(r => r.FeatId, StringComparer.Ordinal).Any(g => g.Count() > 1 &&
                !NativeRecipientFeatureGrants.RepeatableFeat(catalog, g.Key)))
            return null;
        return e;
    }

    public static NativeRecipientFeatRestoreResult Restore(NativeCatalogSnapshot catalog,
        NativeRecipientFeatScope scope, INativeRecipientFeatAcquisitionAuthority authority)
    {
        if (Load(catalog, scope, authority) is not { } e)
            return new("unauthorized", Reason: "Exact current owner-loaded feat receipt history required.");
        var canonical = Canonical(catalog, scope, e.ActiveReceipts);
        return canonical is null
            ? new("unresolved-feat-history", Reason: "Exact current catalog definitions and prior prerequisite receipts required.")
            : new("resolved", new NativeRestoredRecipientFeats(scope, canonical, authority.UsesGeneralFeatProgression(scope) ||
                e.ActiveReceipts.Any(r => r.SourceOccurrenceId == NativeGeneralFeatProgression.RuleId)));
    }

    /// <summary>Stage one receipt, never a committed entitlement. Only the
    /// existing owner can claim the opportunity/event and commit the next
    /// character revision with all applicable dependent receiving. Restore
    /// the committed receipt afterwards; do not treat this plan as proof.</summary>
    public static NativeRecipientFeatAcquisitionPlan Plan(NativeCatalogSnapshot catalog,
        NativeRecipientFeatCommand command, INativeRecipientFeatAcquisitionAuthority authority)
    {
        NativeRecipientFeatAcquisitionPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (command is null || !Valid(catalog, command.Scope) ||
            !Id(command.EventId) || !Id(command.FeatId) || !Id(command.OpportunityId) ||
            !Id(command.SourceOccurrenceId) || command.EventId == command.OpportunityId || (command.AbilityAllocation?.Length > 80 || command.TrainingAllocation?.Length > 482))
            return Fail("invalid-input", "Exact current scope, source opportunity and event required.");
        if (Load(catalog, command.Scope, authority) is not { } e)
            return Fail("unauthorized", "Actual current owner-loaded receipt history required.");
        if (Canonical(catalog, command.Scope, e.ActiveReceipts) is null)
            return Fail("unresolved-feat-history", "Existing earned feat history unresolved.");
        if (NativeAcquisitionReceiptHistory.Consumed(e.AcceptedEventIds, e.ConsumedOpportunityIds,
                command.EventId, command.OpportunityId) ||
            e.ActiveReceipts.Any(r => r.FeatId == command.FeatId) &&
                !NativeRecipientFeatureGrants.RepeatableFeat(catalog, command.FeatId))
            return Fail("duplicate-acquisition", "The event, opportunity or nonrepeatable feat is already used.");
        if (!authority.AuthorizesAcquisition(e, command))
            return Fail("unauthorized", "The existing acquisition owner did not verify the source opportunity and costs.");
        if (!catalog.TryGetById(command.FeatId, out var feat) || feat?.Category != "feat" ||
            NativeRecipientFeatureGrants.RequiredAbilityScores(feat.Definition) is not { } minima)
            return Fail("ineligible", "A valid native feat definition and prerequisites are required.");
        if (NativeRecipientFeatureGrants.True(feat.Definition, "generalFeat") &&
            (command.SourceOccurrenceId != NativeGeneralFeatProgression.RuleId ||
             authority.ReadEarnedCharacterLevel(command.Scope) is not int total ||
             NativeGeneralFeatProgression.Earned(catalog, total)?.Any(o => o.Id == command.OpportunityId) != true))
            return Fail("ineligible", "The owner has not earned this shared character-level feat opportunity.");
        if (minima.Count > 0 &&
            (authority.ReadEffectiveAbilityScores(command.Scope) is not { } scores ||
             minima.Any(p => !scores.TryGetValue(p.Key, out var score) || score < p.Value)))
            return Fail("ineligible", "The current owner-verified ability scores do not meet the prerequisite.");
        var nextScope = command.Scope with { CharacterRevision = command.Scope.CharacterRevision + 1 };
        var receipt = new NativeRecipientFeatReceipt(command.EventId, command.FeatId, command.OpportunityId,
            command.SourceOccurrenceId, nextScope.CharacterRevision, command.AbilityAllocation, command.TrainingAllocation);
        if (command.TrainingAllocation is not null)
        {
            var identity = new NativeFeatureAcquisitionIdentity(command.FeatId, command.FeatId, null, 0,
                NonClass: new("feat", command.EventId, nextScope.CharacterRevision, command.AbilityAllocation, command.TrainingAllocation));
            if (NativeRecipientFeatureGrants.TrainingAllocation(catalog, feat.Definition, identity) is not { } training)
                return Fail("ineligible", "Select three distinct native Skills or Competencies.");
            var selectedSkills = training.Where(g => g.EffectKind == "skill-proficiency").Select(g => g.EffectId).ToArray();
            if (selectedSkills.Length != 0 && (authority.ReadTrainedSkillIds(command.Scope) is not { } trained ||
                    selectedSkills.Any(trained.Contains)))
                return Fail("ineligible", "Choose an untrained Skill or a Competency instead.");
        }
        if (Canonical(catalog, nextScope, e.ActiveReceipts.Append(receipt).ToArray()) is null)
            return Fail("ineligible", "Opted-in feat and earlier prerequisite receipts required.");
        return new("ready-for-owner-commit", command.Scope, receipt);
    }

    // The legacy class-only entry points remain class-only unless they have
    // an opaque restoration produced by the existing feat owner. Re-read
    // canonical definitions even after restoration.
    internal static IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection>? Combine(
        NativeCatalogSnapshot catalog, Guid characterId, long revision,
        IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> classes, NativeRestoredRecipientFeats? feats)
    {
        if (classes is null || classes.Any(v => v is null || v.NonClass is not null)) return null;
        if (feats is null) return classes;
        if (feats.Scope.CharacterId != characterId || feats.Scope.CharacterRevision != revision ||
            feats.Scope.RulesetId != catalog.RulesetId || feats.Scope.Fingerprint != catalog.Fingerprint)
            return null;
        return classes.Concat(feats.Scopes).ToArray();
    }
}
