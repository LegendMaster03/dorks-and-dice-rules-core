using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Progression authority for any supported individual creature, including
/// standalone DM-developed NPCs, Sidekicks, and companions. Companion bonds are
/// optional applications, not a prerequisite. The authority identifies the
/// development source, not an in-world owner or a playable class selection.</summary>
public enum NativeCreatureAdvancementAuthorityKind
{
    CharacterClass, CharacterFeature, IndependentCreature, SynchronizedProgression
}

/// <summary>Existing owner-restored class/feat history, not a new acquisition ledger.</summary>
public sealed record NativeCreatureAdvancementCharacterEvidence(Guid CharacterId, long CharacterRevision,
    IReadOnlyList<NativeVerifiedRecipientAcquisitionProjection> ClassAcquisitions,
    NativeRestoredRecipientFeats? RestoredFeats = null);

/// <summary>Current evidence of a milestone owned by an existing authorized progression.
/// No XP, level-up or choice is granted by this record.</summary>
public sealed record NativeCreatureAdvancementMilestone(string SourceId, string SubjectId,
    long Revision, int Value);

/// <summary>One existing owner-authorized binding of an earned progression to an individual.
/// Character-derived sources name the exact earned acquisition; other authorities supply
/// the verified current milestone of the declared progression. Neither is a client request.</summary>
public sealed record NativeCreatureAdvancementSource(string DefinitionId, string OccurrenceId,
    Guid? CharacterId = null, NativeFeatureAcquisitionIdentity? CharacterAcquisition = null,
    NativeCreatureAdvancementMilestone? Milestone = null,
    NativeCreatureAdvancementSuspension? Suspension = null,
    IReadOnlyList<NativeCreatureElectiveReceipt>? ElectiveReceipts = null,
    NativeCreatureAdvancementRetirement? Retirement = null,
    IReadOnlyList<NativeCreatureInactiveElective>? InactiveElectives = null);

// Historical provenance only. The character acquisition no longer governs
// development. The existing owner receives the exact loss receipt and
// previously applied state; this is not a substitute current acquisition.
public sealed record NativeCreatureAdvancementRetirement(string ReceiptId, long LastCharacterRevision,
    int LastEarnedMilestone);

// Retained, unavailable balances from an explicit suspension of this exact
// binding. The existing individual owner persists this with the source.
// Not an active pool, spendable resource, or new storage owner.
public sealed record NativeCreatureAdvancementSuspension(string ReceiptId,
    IReadOnlyList<NativeHitDiePool> HitDice, IReadOnlyList<NativeResource> Resources,
    int? RetainedMilestone = null);

public sealed record NativeCreatureAdvancementEvidence(NativeCreatureFoundationScope Scope,
    NativeCreatureFoundationEstablishment Establishment, NativeEffectiveCreatureRequest Projection,
    IReadOnlyList<NativeCreatureAdvancementSource> Sources,
    IReadOnlyList<NativeCreatureAdvancementCharacterEvidence> Characters);

public interface INativeCreatureAdvancementReadAuthority
{
    // The existing owner independently restores all current receipts/milestone evidence,
    // verifies source-to-individual applicability and establishment, and supplies the
    // complete snapshot. No caller-selected source or progression value is authoritative.
    NativeCreatureAdvancementEvidence? Load(NativeCreatureFoundationScope scope);
}

public sealed record NativeCreatureResolvedAdvancement(string DefinitionId, string OccurrenceId,
    NativeCreatureAdvancementAuthorityKind Authority, string SubjectId, long Revision,
    int CurrentMilestone, int AppliedMilestone, NativeFeatureAcquisitionIdentity? Acquisition = null,
    bool Suspended = false, int? RetainedMilestone = null,
    NativeCreatureAdvancementRetirement? Retirement = null);

public sealed record NativeCreatureAdvancementReadResult(string Status,
    NativeEffectiveCreatureProjection? Creature = null,
    IReadOnlyList<NativeCreatureResolvedAdvancement>? Sources = null, string? Reason = null,
    IReadOnlyList<NativeCreatureElectiveOpportunityState>? ElectiveOpportunities = null,
    IReadOnlyList<NativeCreatureSynchronizationDependency>? SynchronizationDependencies = null);

/// <summary>Bounded native declaration: each row is the complete authored contribution
/// at its milestone, not an implicit additive award for every previous row. Omitted
/// fields mean no contribution. Die gains are explicit; null faces inherit only an
/// unambiguous ordinary die type. No default level-to-HD or average formula.</summary>
internal sealed record NativeCreatureAdvancementDie(string PoolId, int Count,
    int BaseHitPointGain, int? Faces = null, int? FixedBaseHitPoints = null, bool ExcludeConstitution = false);
internal sealed record NativeCreatureAdvancementFoundationRow(
    IReadOnlyList<NativeCreatureAdvancementDie>? HitDice = null,
    IReadOnlyDictionary<string, int>? AbilityScores = null,
    int? BaseAttackBonus = null, int? ProficiencyBonus = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    IReadOnlyDictionary<string, int>? BaseSaves = null,
    IReadOnlyList<string>? ProficientSaves = null);
internal sealed record NativeCreatureAdvancementRow(int Milestone,
    NativeCreatureAdvancementFoundationRow? Foundation = null,
    IReadOnlyDictionary<string, int>? AbilityAdditions = null,
    IReadOnlyDictionary<string, int>? AbilityMinimums = null,
    int AdditionalHitPoints = 0,
    IReadOnlyList<NativeCreatureAdvancementDie>? AdditionalHitDice = null,
    IReadOnlyList<NativeCreatureCapabilityRule>? CapabilityRules = null,
    IReadOnlyList<NativeResource>? Resources = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    IReadOnlyDictionary<string, int>? DerivedAbilityScores = null,
    IReadOnlyList<string>? SkillProficiencies = null,
    IReadOnlyDictionary<string, int>? SkillModifiers = null,
    IReadOnlyDictionary<string, int>? CompetencyRanks = null,
    IReadOnlyList<NativeCreatureAttackCapacityContribution>? AttackCapacity = null);
public enum NativeCreatureAdvancementReferencePoint { Definition, EstablishedFoundation, EffectiveProjection }
internal sealed record NativeCreatureAdvancementEligibility(
    NativeCreatureAdvancementReferencePoint? ReferencePoint, NativeCompanionEligibility Predicate);
/// <summary>Internal reusable creature-development definition. Class-like NPC
/// progressions use this foundation, not the playable character class catalog.
/// General DM/Sidekick use and restricted feature-granted use are distinguished
/// by authorized acquisition and applicability; catalog presence grants neither.
/// A specialized progression such as Warlock Familiar is intended to be applied
/// only through its granting Pact, not offered as an independent class choice.
/// This describes the design boundary, not an additional access check.</summary>
internal sealed record NativeCreatureAdvancementDefinition(
    NativeCreatureAdvancementAuthorityKind Authority, string AuthoritySourceId,
    IReadOnlyList<NativeCreatureAdvancementRow> Progression,
    IReadOnlyList<NativeCreatureAdvancementEligibility>? Eligibility = null,
    IReadOnlyList<NativeCreatureElectiveOpportunity>? ElectiveOpportunities = null,
    IReadOnlyList<NativeCreatureElectiveOption>? ElectiveOptions = null,
    bool RetainNativeProgression = false);

internal static class NativeCreatureAdvancement
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };
    internal static bool Id(string? value) => value is { Length: > 0 and <= 160 } &&
        value == value.Trim() && !value.Any(char.IsControl);
    private static bool AbilityMap(IReadOnlyDictionary<string, int>? map, int minimum) =>
        map is null || map.Count is > 0 and <= 6 && map.All(p =>
            NativeCreatureStatblockReader.AbilityNames.Contains(p.Key) && p.Value >= minimum && p.Value <= 1000);
    private static bool Dice(IReadOnlyList<NativeCreatureAdvancementDie>? dice) =>
        dice is null || dice.Count is > 0 and <= 100 && dice.All(d =>
            d is not null && Id(d.PoolId) && d.Count is >= 1 and <= 1000 &&
            d.BaseHitPointGain is >= 1 and <= 1000 &&
            (d.FixedBaseHitPoints is null || d.Faces is int faces &&
                d.FixedBaseHitPoints >= d.Count && d.FixedBaseHitPoints <= d.Count * (long)faces) &&
            (d.Faces is null || d.Faces is >= 1 and <= 1000 && d.BaseHitPointGain <= d.Faces)) &&
        dice.Select(d => d.PoolId).Distinct(StringComparer.Ordinal).Count() == dice.Count;

    // A bounded ordinary limited-use entitlement. Spell-slot and other
    // specialized resource owners still determine their own entitlements.
    private static bool ValidResources(IReadOnlyList<NativeResource>? resources) =>
        resources is null || resources.Count is > 0 and <= 100 &&
        resources.All(r => r is not null && Id(r.Id) &&
            r.Id.StartsWith("resource.creature-advancement.", StringComparison.Ordinal) &&
            r.Maximum is >= 0 and <= 1000000 && r.Current is null && r.SpellLevel is null &&
            r.Recovery is "long-rest" or "short-or-long-rest" or "unsupported") &&
        resources.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == resources.Count;

    private static bool ValidTraining(NativeCatalogSnapshot catalog, NativeCreatureAdvancementRow row)
    {
        bool Entry(string id, string category) => Id(id) && catalog.TryGetById(id, out var item) && item?.Category == category;
        return (row.SkillProficiencies is null || row.SkillProficiencies.Count is > 0 and <= 100 &&
                row.SkillProficiencies.All(id => Entry(id, "skill")) &&
                row.SkillProficiencies.Distinct(StringComparer.Ordinal).Count() == row.SkillProficiencies.Count) &&
            (row.SkillModifiers is null || row.SkillModifiers.Count is > 0 and <= 100 &&
                row.SkillModifiers.All(p => Entry(p.Key, "skill") && p.Value is >= -1000000 and <= 1000000 && p.Value != 0)) &&
            (row.CompetencyRanks is null || row.CompetencyRanks.Count is > 0 and <= 100 &&
                row.CompetencyRanks.All(p => Entry(p.Key, "competency") && p.Value is >= 1 and <= 1000000));
    }

    private static bool ValidEligibility(IReadOnlyList<NativeCreatureAdvancementEligibility>? rules)
    {
        static bool Keys(IReadOnlyList<string>? keys) => keys is null ||
            keys.Count is > 0 and <= 100 && keys.All(Id) &&
            keys.Distinct(StringComparer.Ordinal).Count() == keys.Count;
        return rules is null || rules.Count is > 0 and <= 100 && rules.All(r => r is not null &&
            r.ReferencePoint is { } point && Enum.IsDefined(point) && r.Predicate is { } p &&
            p.MaximumChallengeRating is null or (>= 0 and <= 1000000) &&
            p.MaximumHitDice is null or (>= 0 and <= 1000000) &&
            Keys(p.DefinitionIds) && Keys(p.Types) && Keys(p.Sizes) && Keys(p.RequiredCapabilities) &&
            Keys(p.ProhibitedCapabilities) && Keys(p.TemplateIds) &&
            NativeCreatureCapabilities.ValidPredicates(p.CapabilityPredicates));
    }

    private static bool UniqueFields(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase)
            .Count() == e.EnumerateObject().Count() && e.EnumerateObject().All(p => UniqueFields(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().All(UniqueFields),
        _ => true
    };

    internal static NativeCreatureAdvancementDefinition? Read(NativeCatalogSnapshot catalog, string id,
        bool originNpcPreview = false)
    {
        if (!catalog.TryGetById(id, out var entity) || entity?.Category != "creature-advancement" ||
            originNpcPreview != (entity.Definition.TryGetProperty("originNpcPreviewOnly", out var previewOnly) &&
                previewOnly.ValueKind == JsonValueKind.True) ||
            !entity.Definition.TryGetProperty("definition", out var body) || body.ValueKind != JsonValueKind.Object ||
            !UniqueFields(body) || !body.TryGetProperty("authority", out var authority) ||
            authority.ValueKind != JsonValueKind.String) return null;
        NativeCreatureAdvancementDefinition? result;
        try { result = body.Deserialize<NativeCreatureAdvancementDefinition>(Json); }
        catch (JsonException) { return null; }
        if (result is null || !Enum.IsDefined(result.Authority) || !Id(result.AuthoritySourceId) ||
            !catalog.TryGetById(result.AuthoritySourceId, out var source) || source is null ||
            !ValidEligibility(result.Eligibility) || !NativeCreatureElectives.ValidDefinition(result,
                row => ValidTraining(catalog, row) && AbilityMap(row.AbilityAdditions, -1000) &&
                    AbilityMap(row.AbilityMinimums, 0) && AbilityMap(row.DerivedAbilityScores, 0) &&
                    NativeCreatureFoundation.ValidDefense(row.DefenseContributions) &&
                    row.AdditionalHitPoints is >= 0 and <= 1000000 &&
                    NativeCreatureAttackCapacity.Valid(row.AttackCapacity) &&
                    NativeCreatureCapabilities.ValidRules(row.CapabilityRules) &&
                    Dice(row.AdditionalHitDice) && ValidResources(row.Resources)) ||
            result.Progression is not { Count: > 0 and <= 1000 } rows ||
            rows.Any(r => r is null || r.Milestone is < 1 or > 1000 ||
                !AbilityMap(r.AbilityAdditions, -1000) || !AbilityMap(r.AbilityMinimums, 0) ||
                !AbilityMap(r.DerivedAbilityScores, 0) || !NativeCreatureFoundation.ValidDefense(r.DefenseContributions) ||
                !ValidTraining(catalog, r) ||
                r.AdditionalHitPoints is < -1000000 or > 1000000 || !Dice(r.AdditionalHitDice) ||
                !NativeCreatureCapabilities.ValidRules(r.CapabilityRules) || !ValidResources(r.Resources) ||
                !NativeCreatureAttackCapacity.Valid(r.AttackCapacity) ||
                r.Foundation is { } f && (!Dice(f.HitDice) || !AbilityMap(f.AbilityScores, 0) ||
                    f.BaseAttackBonus is < 0 or > 1000000 || f.ProficiencyBonus is < 0 or > 1000000 ||
                    !NativeCreatureFoundation.ValidDefense(f.DefenseContributions) ||
                    !NativeCreatureFoundation.ValidSaves(f.BaseSaves) ||
                    !NativeCreatureFoundation.ValidProficientSaves(f.ProficientSaves) ||
                    f.HitDice is null && f.AbilityScores is null && f.BaseAttackBonus is null && f.ProficiencyBonus is null &&
                    f.DefenseContributions is null && f.BaseSaves is null && f.ProficientSaves is null)) ||
            rows.Select(r => r.Milestone).Distinct().Count() != rows.Count ||
            !rows.Select(r => r.Milestone).SequenceEqual(rows.Select(r => r.Milestone).Order()) ||
            rows[0].Milestone != 1 ||
            (result.RetainNativeProgression && (originNpcPreview ||
                result.Authority != NativeCreatureAdvancementAuthorityKind.CharacterClass ||
                rows.Any(row => row.Foundation is not { HitDice: not null, BaseAttackBonus: not null, BaseSaves: not null }))))
            return null;
        return result.Authority switch
        {
            NativeCreatureAdvancementAuthorityKind.CharacterClass when source.Category == "class" => result,
            NativeCreatureAdvancementAuthorityKind.CharacterFeature when source.Category is
                "classFeature" or "subclassFeature" or "artistic-specialization-feature" or "feat" &&
                rows.Count == 1 => result,
            NativeCreatureAdvancementAuthorityKind.IndependentCreature when source.Id == id => result,
            NativeCreatureAdvancementAuthorityKind.SynchronizedProgression => result,
            _ => null
        };
    }

    // Bounded additive source binding/disposition. Foundation replacement
    // and capability gates require source-specific transition terms; removing
    // one must not silently restore an adult foundation or unlock a trait.
    internal static bool SupportsAdditiveBinding(NativeCreatureAdvancementDefinition definition) =>
        definition.Authority is NativeCreatureAdvancementAuthorityKind.CharacterClass or
            NativeCreatureAdvancementAuthorityKind.CharacterFeature && HasOnlyAdditiveContributions(definition);

    internal static bool HasOnlyAdditiveContributions(NativeCreatureAdvancementDefinition definition) =>
        definition.Progression.All(row => row.Foundation is null && row.CapabilityRules is null) &&
        (definition.ElectiveOptions ?? []).All(option => option.Contribution.CapabilityRules is null);

    // Explicit retention freezes the exact applied authored foundation and inherent
    // capability rules, not the additive benefits or the earned progression itself.
    // Elective capability retention needs a separate historical receipt disposition.
    internal static bool SupportsRetainedSuspension(NativeCreatureAdvancementDefinition definition) =>
        definition.Authority is NativeCreatureAdvancementAuthorityKind.CharacterClass or
            NativeCreatureAdvancementAuthorityKind.CharacterFeature &&
        !SupportsAdditiveBinding(definition) &&
        (definition.ElectiveOptions ?? []).All(option => option.Contribution.CapabilityRules is null);

    internal static bool SameSuspension(NativeCreatureAdvancementSuspension? a,
        NativeCreatureAdvancementSuspension? b) => a is null ? b is null :
        b is not null && a.ReceiptId == b.ReceiptId && a.RetainedMilestone == b.RetainedMilestone &&
        a.HitDice is not null && b.HitDice is not null &&
        a.Resources is not null && b.Resources is not null &&
        a.HitDice.ToHashSet().SetEquals(b.HitDice) && a.Resources.ToHashSet().SetEquals(b.Resources);

    // Historical character provenance is not a live character dependency.
    // Non-retirement receivers may carry it, but never fabricate, remove or
    // alter it. Same source identity and full parked history are required.
    internal static bool RetainsRetired(IReadOnlyList<NativeCreatureAdvancementSource> prior,
        IReadOnlyList<NativeCreatureAdvancementSource> next)
    {
        bool Same(NativeCreatureAdvancementSource a, NativeCreatureAdvancementSource b) =>
            a.DefinitionId == b.DefinitionId && a.OccurrenceId == b.OccurrenceId &&
            a.CharacterId == b.CharacterId && a.CharacterAcquisition == b.CharacterAcquisition &&
            a.Retirement == b.Retirement && a.Milestone == b.Milestone &&
            SameSuspension(a.Suspension, b.Suspension) &&
            NativeCreatureElectives.SameReceipts(a.ElectiveReceipts, b.ElectiveReceipts) &&
            NativeCreatureElectives.SameInactive(a.InactiveElectives, b.InactiveElectives);
        var old = prior.Where(s => s.Retirement is not null).ToArray();
        var later = next.Where(s => s.Retirement is not null).ToArray();
        return old.Length == later.Length && old.All(s => later.Any(n => Same(s, n)));
    }

    private static bool ValidSuspension(NativeCreatureAdvancementSource source,
        NativeCreatureAdvancementDefinition definition)
    {
        if (source.Suspension is not { } s) return true;
        return (s.RetainedMilestone is int milestone
                ? SupportsRetainedSuspension(definition) && definition.Progression.Any(r => r.Milestone == milestone)
                : SupportsAdditiveBinding(definition)) && Id(s.ReceiptId) &&
            s.HitDice is { Count: <= 100 } && s.Resources is { Count: <= 100 } &&
            s.HitDice.All(p => p is not null && p.Entitlement is { } e &&
                Id(e.OccurrenceId) && e.SourceId == source.DefinitionId &&
                e.Faces is >= 1 and <= 1000 && e.Maximum is >= 1 and <= 1000000 &&
                p.Remaining >= 0 && p.Remaining <= e.Maximum) &&
            s.HitDice.Select(p => p.Entitlement.OccurrenceId).Distinct(StringComparer.Ordinal).Count() == s.HitDice.Count &&
            s.Resources.All(r => r is not null && Id(r.Id) && r.Current is int balance &&
                balance >= 0 && balance <= r.Maximum && r.Maximum is >= 0 and <= 1000000 &&
                r.SpellLevel is null && r.Recovery is "long-rest" or "short-or-long-rest" or "unsupported" &&
                DeclaresResource(definition, r.Id)) &&
            s.Resources.Select(r => r.Id).Distinct(StringComparer.Ordinal).Count() == s.Resources.Count;
    }

    internal static bool DeclaresResource(NativeCreatureAdvancementDefinition definition, string id) =>
        definition.Progression.Concat((definition.ElectiveOptions ?? []).Select(o => o.Contribution))
            .Any(row => row.Resources?.Any(e => e.Id == id) == true);

    private static string Key(string prefix, string definitionId, string id) =>
        prefix + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { definitionId, id }))));

    private static NativeCreatureDiePool[]? Pools(string definitionId,
        IReadOnlyList<NativeCreatureAdvancementDie> dice, int? inheritedFaces, string prefix, string? occurrenceKey = null)
    {
        var pools = dice.Select(d => new NativeCreatureDiePool(Key(prefix, occurrenceKey ?? definitionId, d.PoolId),
            definitionId, d.Faces ?? inheritedFaces ?? 0,
            FixedCount: d.Count, FixedBaseHitPoints: d.FixedBaseHitPoints ?? d.Count * d.BaseHitPointGain,
            ExcludeConstitution: d.ExcludeConstitution)).ToArray();
        return pools.All(p => p.ValidGains) ? pools : null;
    }

    internal static NativeCreatureDiePool[]? ProjectFoundationPools(string definitionId,
        IReadOnlyList<NativeCreatureAdvancementDie> dice, int? inheritedFaces = null) =>
        Pools(definitionId, dice, inheritedFaces, "foundation:");

    internal static NativeCreatureAdvancementReadResult ProjectGovernedNativeReference(
        NativeCatalogSnapshot catalog, string entityId, string advancementId, int progressionLevel)
    {
        NativeCreatureAdvancementReadResult Fail(string reason) => new("unresolved", Reason: reason);
        if (!Id(entityId) || !Id(advancementId) ||
            new NativeCreatureProjector(catalog).AuthoredLevelRange(entityId) is not { Minimum: 1 } range ||
            Read(catalog, advancementId) is not { RetainNativeProgression: true } rule ||
            progressionLevel < 1 || progressionLevel > rule.Progression[^1].Milestone ||
            rule.Progression.Last(r => r.Milestone <= progressionLevel).Foundation is not { HitDice: { } dice } row ||
            ProjectFoundationPools(advancementId, dice) is not { } pools)
            return Fail("An authored native level-1 creature and matching governed advancement row are required.");

        var request = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            entityId, entityId, [], CreatureLevel: Math.Min(progressionLevel, range.Maximum));
        var scope = new NativeCreatureFoundationScope(Guid.Empty, catalog.RulesetId, catalog.Fingerprint,
            entityId, entityId, 0);
        // Reference projection only. The placeholder owner can never
        // authorize creating or advancing a persisted creature.
        var foundation = new NativeCreatureFoundationEvidence(scope,
            NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, request,
            [new(advancementId, pools, row.AbilityScores, row.BaseAttackBonus,
                row.ProficiencyBonus, row.DefenseContributions, row.BaseSaves, row.ProficientSaves)]);
        var projected = NativeEffectiveCreature.Resolve(catalog, request, foundation: foundation,
            definitionPreview: true);
        return projected.Status == "partial"
            ? new("partial", projected)
            : Fail("Governed native reference projection unresolved.");
    }

    internal static IReadOnlyList<NativeHitDieEntitlement>? ElectiveDice(NativeCreatureFoundationScope scope,
        string definitionId, NativeCreatureElectiveReceipt receipt, NativeCreatureAdvancementRow row, int? inheritedFaces)
    {
        if (row.AdditionalHitDice is null) return [];
        var pools = Pools(definitionId, row.AdditionalHitDice, inheritedFaces, "development:",
            Key("adv-elective:", receipt.EventId, scope.OccurrenceId));
        if (pools is null) return null;
        var result = NativeHitDieEntitlements.ProjectIndividualPools(scope.OccurrenceId, pools);
        return result.Status == "resolved" ? result.Pools : null;
    }

    internal static NativeCreatureAdvancementReadResult Project(NativeCatalogSnapshot catalog,
        NativeCreatureFoundationScope scope, INativeCreatureAdvancementReadAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(authority);
        if (scope is null || scope.OwnerId == Guid.Empty || scope.StateRevision < 0 ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            !Id(scope.DefinitionId) || !Id(scope.OccurrenceId))
            return new("unresolved", Reason: "Exact individual scope required.");
        return ProjectEvidence(catalog, scope, authority.Load(scope));
    }

    // The existing roster owner has already supplied the complete individual
    // evidence. The binder may add only its canonically resolved recipient
    // contributions; this is not an additional client-facing input.
    internal static NativeCreatureAdvancementReadResult ProjectEvidence(NativeCatalogSnapshot catalog,
        NativeCreatureFoundationScope scope, NativeCreatureAdvancementEvidence? evidence,
        NativeEffectiveCreatureRequest? composedRequest = null,
        IReadOnlyList<NativeCreatureStatisticInputs>? recipientLayers = null)
    {
        NativeCreatureAdvancementReadResult Fail(string reason) => new("unresolved", Reason: reason);
        if (scope is null || scope.OwnerId == Guid.Empty || scope.StateRevision < 0 ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            !Id(scope.DefinitionId) || !Id(scope.OccurrenceId))
            return Fail("Exact owner, individual revision and catalog required.");
        if (evidence is null || evidence.Scope != scope || evidence.Projection is not { } request ||
            request.RulesetId != scope.RulesetId || request.Fingerprint != scope.Fingerprint ||
            request.DefinitionId != scope.DefinitionId || request.OccurrenceId != scope.OccurrenceId ||
            !Enum.IsDefined(evidence.Establishment) ||
            evidence.Sources is not { Count: <= 100 } sources || evidence.Characters is not { Count: <= 100 } characters ||
            sources.Any(s => s is null || !Id(s.DefinitionId) || !Id(s.OccurrenceId)) ||
            sources.Select(s => s.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != sources.Count ||
            characters.Any(c => c is null || c.CharacterId == Guid.Empty || c.CharacterRevision < 0 ||
                c.ClassAcquisitions is null || c.RestoredFeats is { } feats && feats.Scope.OwnerId != scope.OwnerId) ||
            characters.Select(c => c.CharacterId).Distinct().Count() != characters.Count)
            return Fail("Invalid or incomplete owner-loaded advancement evidence.");
        if (!catalog.TryGetById(scope.DefinitionId, out var creature) || creature?.Category != "monster" ||
            !creature.Definition.TryGetProperty("definition", out var body))
            return Fail("Ordinary creature definition unavailable.");
        NativeCreatureInnateProfile? innate;
        try { innate = NativeCreatureStatblockReader.Read(catalog, scope.DefinitionId, creature.Definition, body, out _); }
        catch (JsonException) { return Fail("Invalid ordinary creature foundation."); }
        if (innate is null) return Fail("Ordinary creature foundation unresolved.");
        var faces = (innate.HitDice ?? []).Select(p => p.Faces).Distinct().ToArray();
        int? inheritedFaces = faces.Length == 1 ? faces[0] : null;

        var earned = new Dictionary<Guid, IReadOnlyList<NativeRecipientFeatureAcquisition>>();
        foreach (var c in characters)
        {
            if (NativeRecipientFeatAcquisition.Combine(catalog, c.CharacterId, c.CharacterRevision,
                    c.ClassAcquisitions, c.RestoredFeats) is not { } combined ||
                NativeCompanionRecipientBinding.ReadAcquisitions(catalog, c.CharacterId, c.CharacterRevision,
                    combined) is not { } acquisitions)
                return Fail("Canonical earned character acquisition history required.");
            earned.Add(c.CharacterId, acquisitions);
        }

        var selected = new List<(NativeCreatureResolvedAdvancement Source, NativeCreatureAdvancementRow Row)>();
        var eligibility = new List<NativeCreatureAdvancementEligibility>();
        int? retainedNativeLevel = null;
        foreach (var s in sources)
        {
            if (Read(catalog, s.DefinitionId) is not { } definition || !ValidSuspension(s, definition))
                return Fail("Invalid or unavailable native advancement definition or suspension: " + s.DefinitionId);
            int value;
            string subject;
            long revision;
            if (s.Retirement is { } retirement)
            {
                // The prior receipt and exact parked state are checked on
                // receiving. Reads restore that evidence, never the former
                // character's current acquisition or a fabricated level.
                if (!Id(retirement.ReceiptId) || retirement.LastCharacterRevision < 0 ||
                    retirement.LastEarnedMilestone is < 1 or > 1000 ||
                    s.Suspension is null || s.Milestone is not null ||
                    s.CharacterId is not Guid former || former == Guid.Empty ||
                    s.CharacterAcquisition is not { } historical ||
                    definition.Authority is not (NativeCreatureAdvancementAuthorityKind.CharacterClass or
                        NativeCreatureAdvancementAuthorityKind.CharacterFeature) ||
                    NativeRecipientFeatureGrants.Read(catalog, historical)?.CreatureAdvancementIds?
                        .Contains(s.DefinitionId, StringComparer.Ordinal) != true ||
                    definition.Authority == NativeCreatureAdvancementAuthorityKind.CharacterClass &&
                        (historical.NonClass is not null || historical.SourceId != definition.AuthoritySourceId) ||
                    definition.Authority == NativeCreatureAdvancementAuthorityKind.CharacterFeature &&
                        (historical.FeatureId != definition.AuthoritySourceId || retirement.LastEarnedMilestone != 1))
                    return Fail("Invalid retired advancement provenance.");
                value = retirement.LastEarnedMilestone;
                subject = former.ToString("D");
                revision = retirement.LastCharacterRevision;
            }
            else if (definition.Authority is NativeCreatureAdvancementAuthorityKind.CharacterClass or
                NativeCreatureAdvancementAuthorityKind.CharacterFeature)
            {
                if (s.Milestone is not null || s.CharacterId is not Guid characterId ||
                    s.CharacterAcquisition is not { } identity ||
                    !earned.TryGetValue(characterId, out var acquisitions) ||
                    acquisitions.SingleOrDefault(a => a.Identity == identity) is not { } acquired ||
                    acquired.CreatureAdvancementIds?.Contains(s.DefinitionId, StringComparer.Ordinal) != true)
                    return Fail("Exact earned feature authorizing the advancement is required.");
                var character = characters.Single(c => c.CharacterId == characterId);
                subject = characterId.ToString("D");
                revision = character.CharacterRevision;
                if (definition.Authority == NativeCreatureAdvancementAuthorityKind.CharacterClass)
                {
                    if (identity.NonClass is not null || identity.SourceId != definition.AuthoritySourceId ||
                        character.ClassAcquisitions.SingleOrDefault(c => c.ClassOccurrenceId == identity.ClassOccurrenceId &&
                            c.ClassId == identity.SourceId) is not { } track)
                        return Fail("Exact earned class occurrence required.");
                    value = track.ClassLevel;
                }
                else
                {
                    if (identity.FeatureId != definition.AuthoritySourceId)
                        return Fail("Earned feature does not match the declared authority.");
                    value = 1;
                }
            }
            else
            {
                if (s.CharacterId is not null || s.CharacterAcquisition is not null ||
                    s.Milestone is not { } milestone || milestone.SourceId != definition.AuthoritySourceId ||
                    !Id(milestone.SubjectId) || milestone.Revision < 0 || milestone.Value is < 1 or > 1000 ||
                    definition.Authority == NativeCreatureAdvancementAuthorityKind.IndependentCreature &&
                        (milestone.SubjectId != scope.OccurrenceId || milestone.Revision != scope.StateRevision))
                    return Fail("Exact authorized current milestone evidence required.");
                value = milestone.Value;
                subject = milestone.SubjectId;
                revision = milestone.Revision;
            }
            bool suspended = s.Suspension is not null;
            if (!suspended && definition.RetainNativeProgression)
            {
                if (evidence.Establishment == NativeCreatureFoundationEstablishment.Ordinary ||
                    new NativeCreatureProjector(catalog).AuthoredLevelRange(scope.DefinitionId) is not { Minimum: 1 } range ||
                    retainedNativeLevel is not null)
                    return Fail("An unambiguous governed familiar and native level-1 progression are required.");
                retainedNativeLevel = Math.Min(value, range.Maximum);
            }
            if (!suspended) eligibility.AddRange(definition.Eligibility ?? []);
            var row = definition.Progression.Last(r => r.Milestone <= value);
            selected.Add((new(s.DefinitionId, s.OccurrenceId, definition.Authority, subject,
                revision, s.Retirement is null ? value : 0, suspended ? 0 : row.Milestone, s.CharacterAcquisition, suspended,
                s.Suspension?.RetainedMilestone, s.Retirement), row));
        }
        if (selected.GroupBy(s => (s.Source.DefinitionId, s.Source.SubjectId, s.Source.Acquisition))
            .Any(g => g.Count() > 1))
            return Fail("Duplicate advancement binding for the same earned source.");

        if (selected.Where(s => s.Source.Retirement is not null).Any(retired =>
            selected.Count(s => s.Source.DefinitionId == retired.Source.DefinitionId) != 1))
            return Fail("Retired development cannot be reissued as a fresh binding.");
        var synchronization = NativeCreatureSynchronization.Dependencies(catalog, [evidence]);
        if (synchronization is null) return Fail("Conflicting synchronized source revisions or milestone values.");
        var elective = NativeCreatureElectives.Resolve(catalog, scope, sources, selected.Select(s => s.Source).ToArray(), inheritedFaces);
        if (elective is null) return Fail("Unresolved earned elective opportunity or receipt history.");
        var foundations = new List<NativeCreatureFoundationContribution>();
        var layers = new List<NativeCreatureStatisticInputs>();
        var capabilityRules = new List<NativeCreatureCapabilityContribution>();
        var proficiencies = new List<NativeCharacterSkillProficiencyGrant>();
        var modifiers = new List<NativeCharacterSkillModifierGrant>();
        var competencies = new List<NativeCompetencyTrainingGrant>();
        var attackCapacity = new List<NativeCombatAttackCapacityGrant>();
        // An advancement definition is nonrepeatable for one creature. Equivalent
        // earned peer bindings share its contribution and retain source provenance.
        // Different selected rows for that same benefit need an authored rule.
        var contributions = new List<(string Id, string Key, NativeCreatureAdvancementRow Row, IReadOnlyList<string> Sources)>();
        foreach (var group in selected.Where(s => !s.Source.Suspended)
            .GroupBy(s => s.Source.DefinitionId, StringComparer.Ordinal))
        {
            if (group.Select(s => s.Row.Milestone).Distinct().Count() != 1)
                return Fail("Conflicting milestones for the same nonrepeatable advancement.");
            contributions.Add((group.Key, Key("advancement:", group.Key, scope.OccurrenceId), group.First().Row,
                group.Select(s => s.Source.OccurrenceId).Order(StringComparer.Ordinal).ToArray()));
        }
        foreach (var retained in selected.Where(s => s.Source.RetainedMilestone is not null))
        {
            // No precedence or duplicate contributions when the same benefit has
            // other bindings. Their joint retention requires an explicit policy.
            if (selected.Count(s => s.Source.DefinitionId == retained.Source.DefinitionId) != 1)
                return Fail("Retained nonadditive source requires an unambiguous binding.");
            var row = Read(catalog, retained.Source.DefinitionId)!.Progression.Single(r =>
                r.Milestone == retained.Source.RetainedMilestone);
            contributions.Add((retained.Source.DefinitionId,
                Key("advancement:", retained.Source.DefinitionId, scope.OccurrenceId),
                new NativeCreatureAdvancementRow(row.Milestone, Foundation: row.Foundation,
                    CapabilityRules: row.CapabilityRules), [retained.Source.OccurrenceId]));
        }
        foreach (var choice in elective.Contributions)
            contributions.Add((choice.DefinitionId, Key("adv-elective:", choice.Receipt.EventId, scope.OccurrenceId),
                choice.Contribution, [choice.BindingOccurrenceId]));
        foreach (var (id, key, row, provenance) in contributions)
        {
            attackCapacity.AddRange((row.AttackCapacity ?? []).Select(g =>
                new NativeCombatAttackCapacityGrant(Key(NativeCreatureAttackCapacity.GrantPrefix, key, g.Id), g.Count, g.Cumulative)));
            capabilityRules.AddRange((row.CapabilityRules ?? []).Select(rule =>
                new NativeCreatureCapabilityContribution(rule, provenance)));
            if (row.Foundation is { } f)
            {
                if (evidence.Establishment == NativeCreatureFoundationEstablishment.Ordinary)
                    return Fail("An existing ordinary individual cannot receive a replacement foundation.");
                var pools = f.HitDice is null ? null : ProjectFoundationPools(id, f.HitDice, inheritedFaces);
                if (f.HitDice is not null && pools is null)
                    return Fail("Authored or unambiguously inherited foundation die type and gains required.");
                foundations.Add(new(key, pools, f.AbilityScores, f.BaseAttackBonus, f.ProficiencyBonus,
                    f.DefenseContributions, f.BaseSaves, f.ProficientSaves));
            }
            var additional = row.AdditionalHitDice is null ? null :
                Pools(id, row.AdditionalHitDice, inheritedFaces, "development:",
                    key.StartsWith("adv-elective:", StringComparison.Ordinal) ? key : null);
            if (row.AdditionalHitDice is not null && additional is null)
                return Fail("Authored or unambiguously inherited additional die type and gains required.");
            if (row.AbilityAdditions is not null || row.AbilityMinimums is not null ||
                row.AdditionalHitPoints != 0 || additional is not null || row.Resources is not null ||
                row.DefenseContributions is not null || row.DerivedAbilityScores is not null)
                layers.Add(new(AbilityAdditions: row.AbilityAdditions, AbilityMinimums: row.AbilityMinimums,
                    AdditionalHitPoints: row.AdditionalHitPoints, AdditionalHitDice: additional, Resources: row.Resources,
                    DefenseContributions: row.DefenseContributions, DerivedAbilityScores: row.DerivedAbilityScores,
                    SourceOccurrenceKeys: [key]));
            foreach (var skill in row.SkillProficiencies ?? [])
                proficiencies.Add(new(id, Key("adv-skill:", key, skill), skill));
            foreach (var (skill, amount) in row.SkillModifiers ?? new Dictionary<string, int>())
                modifiers.Add(new(id, Key("adv-mod:", key, skill), skill, amount));
            foreach (var (competency, ranks) in row.CompetencyRanks ?? new Dictionary<string, int>())
                competencies.Add(new(id, Key("adv-rank:", key, competency), competency, ranks));
        }

        var foundation = new NativeCreatureFoundationEvidence(scope, evidence.Establishment, request, foundations);
        var effectiveRequest = composedRequest ?? request;
        if (retainedNativeLevel is int nativeLevel)
            effectiveRequest = effectiveRequest with { CreatureLevel = nativeLevel };
        if (proficiencies.Count + modifiers.Count + competencies.Count > 0)
        {
            if (effectiveRequest.ApplicableRecipientOccurrenceId is { } recipient && recipient != scope.OccurrenceId)
                return Fail("Training contribution recipient scope mismatch.");
            effectiveRequest = effectiveRequest with
            {
                ApplicableRecipientOccurrenceId = scope.OccurrenceId,
                SkillProficiencyGrants = (effectiveRequest.SkillProficiencyGrants ?? []).Concat(proficiencies).ToArray(),
                SkillModifierGrants = (effectiveRequest.SkillModifierGrants ?? []).Concat(modifiers).ToArray(),
                CompetencyGrants = (effectiveRequest.CompetencyGrants ?? []).Concat(competencies).ToArray()
            };
        }
        var effective = NativeEffectiveCreature.Resolve(catalog, effectiveRequest,
            layers.Concat(recipientLayers ?? []).ToArray(), foundation, capabilityRules,
            governedNativeProgression: retainedNativeLevel is not null);
        if (effective.Status != "partial")
            return Fail("Effective advancement or foundation composition unresolved.");
        if (NativeCombatActivityResolution.ResolveAttackCapacity(attackCapacity).Status != "resolved")
            return Fail("Advancement attack capacity contributions unresolved.");
        // This coverage is of advancement grants only. It does not imply
        // conversion of a source creature's Multiattack or any other activity.
        effective = effective with { AdvancementAttackCapacity = attackCapacity.AsReadOnly() };
        // A parked balance must not coexist with a newly active pool of
        // the same identity. Reconciliation is an explicit owner operation.
        var suspendedBalances = sources.Select(s => s.Suspension).OfType<NativeCreatureAdvancementSuspension>().ToArray();
        var inactiveElectives = sources.SelectMany(s => s.InactiveElectives ?? []).ToArray();
        var parkedDice = suspendedBalances.SelectMany(s => s.HitDice).Concat(inactiveElectives.SelectMany(s => s.HitDice))
            .Select(p => p.Entitlement.OccurrenceId).ToArray();
        var parkedResources = suspendedBalances.SelectMany(s => s.Resources).Concat(inactiveElectives.SelectMany(s => s.Resources))
            .Select(r => r.Id).ToArray();
        if (parkedDice.Distinct(StringComparer.Ordinal).Count() != parkedDice.Length ||
            parkedResources.Distinct(StringComparer.Ordinal).Count() != parkedResources.Length ||
            effective.HitDice.Any(p => parkedDice.Contains(p.OccurrenceId, StringComparer.Ordinal)) ||
            effective.Resources.Any(r => parkedResources.Contains(r.Id, StringComparer.Ordinal)))
            return Fail("Suspended balances overlap active or other retained entitlements; explicit reconciliation required.");
        if (eligibility.Count > 0)
        {
            // These are three deliberately distinct read reference points.
            // No equipment, transient conditions or subsequent improvements
            // enter the definition or established-foundation comparisons.
            // A creation/transition owner must separately validate the prior
            // individual foundation before authorizing a proposed change.
            var clean = new NativeEffectiveCreatureRequest(scope.RulesetId, scope.Fingerprint,
                scope.DefinitionId, scope.OccurrenceId, []);
            var definitionBasis = NativeEffectiveCreature.Resolve(catalog,
                clean with { CreatureLevel = retainedNativeLevel is null ? null : 1 },
                definitionPreview: retainedNativeLevel is not null);
            var foundationBasis = NativeEffectiveCreature.Resolve(catalog,
                clean with { CreatureLevel = retainedNativeLevel }, foundation: foundation,
                governedNativeProgression: retainedNativeLevel is not null);
            foreach (var rule in eligibility)
            {
                var point = rule.ReferencePoint switch
                {
                    NativeCreatureAdvancementReferencePoint.Definition => definitionBasis,
                    NativeCreatureAdvancementReferencePoint.EstablishedFoundation => foundationBasis,
                    NativeCreatureAdvancementReferencePoint.EffectiveProjection => effective,
                    _ => null
                };
                if (point is not { Status: "partial" } ||
                    NativeCompanionRelationships.Evaluate(rule.Predicate, NativeCompanionRecipientBinding.Facts(point)) !=
                        NativeCompanionEligibilityStatus.Eligible)
                    return Fail("Advancement eligibility is inapplicable or unresolved at " + rule.ReferencePoint + ".");
            }
        }
        effective = effective with { ElectiveOpportunities = elective.Opportunities.Count == 0 ? null : elective.Opportunities };
        return new("partial", effective, Array.AsReadOnly(selected.Select(s => s.Source)
            .OrderBy(s => s.OccurrenceId, StringComparer.Ordinal).ToArray()),
            ElectiveOpportunities: elective.Opportunities,
            SynchronizationDependencies: synchronization.Count == 0 ? null : synchronization);
    }
}
