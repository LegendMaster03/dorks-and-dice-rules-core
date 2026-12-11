using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Current outgoing source evidence restored by the ordinary damage
/// owner. Actual source actor attribution is mandatory for nonattack delivery
/// as well as weapons/spells, and is not inferred from the target identity.
/// The caller submits no trait or resistance reduction amount.</summary>
public sealed record NativeOutgoingTraitDamageEvidence(NativeVerifiedDamageRequest Request,
    NativeHealthState TargetHealth, string ActorId, Guid CharacterId, long CharacterRevision,
    NativeOriginConstructionResult Origin, IReadOnlyList<string> ApplicableGrantIds,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public interface INativeOutgoingTraitDamageAuthority : INativeGroupedCombatDamageAuthority,
    INativeCharacterOriginBaselineAuthority
{
    // Independently require complete outgoing coverage even for untyped
    // damage or a source whose effect is suppressed. Load actual source
    // mapping, all applicable Potent Venom occurrences, current committed
    // baseline and all relevant reads. Verify the source's actual attack,
    // spell delivery or other damage attribution; no fabricated cast.
    bool RequiresOutgoingTraitDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request);
    NativeOutgoingTraitDamageEvidence? LoadOutgoingTraitDamage(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeVerifiedDamageRequest request);
}

internal sealed record NativeOutgoingTraitDamageResult(string Status,
    IReadOnlyList<NativeCombatDamageGroup>? Groups = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? Reason = null);

internal static class NativeOutgoingTraitDamageReceiving
{
    private const string TraitId = "trait.potent-venom";
    private const string Mechanics = """
      {"damageType":"poison","scope":"damage-you-deal","timing":"per-damage-instance",
       "reductionPercentagePoints":25,"minimumResistancePercent":0,
       "preserveImmunityAtOrAbovePercent":100,"stacksWithSelf":false,"createsVulnerability":false}
      """;

    internal static NativeOutgoingTraitDamageResult Receive(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeVerifiedDamageRequest request,
        IReadOnlyList<NativeCombatDamageGroup>? groups,
        IReadOnlyList<NativeCombatExecutionRevision>? targetReads, INativeCombatDamageAuthority authority)
    {
        NativeOutgoingTraitDamageResult Fail(string reason) =>
            new("outgoing-trait-damage-required", Reason: reason);
        if (authority is not INativeOutgoingTraitDamageAuthority owner ||
            !owner.RequiresOutgoingTraitDamage(catalog, health, request))
            return new("resolved", groups, targetReads);
        if (groups is null ||
            owner.LoadOutgoingTraitDamage(catalog, health, request) is not { } evidence ||
            evidence.Request != request || evidence.TargetHealth != health || evidence.CharacterId == Guid.Empty ||
            !NativeCreatureAdvancement.Id(evidence.ActorId) ||
            request.Attack is { } attack && attack.AttackerId != evidence.ActorId ||
            request.AutomaticCriticalGrant is { } automatic && automatic.ActorId != evidence.ActorId ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(evidence.CharacterId,
                evidence.CharacterRevision, evidence.ReadRevisions) ||
            evidence.ApplicableGrantIds is not { Count: <= 1 } applicable ||
            !NativeConfiguredOriginTrait.TryReadCommitted(catalog, evidence.Origin, TraitId, [],
                evidence.CharacterId.ToString("D"), owner, out var grant) ||
            applicable.Any(id => id != grant?.Id))
            return Fail("Actual outgoing source, typed damage, applicable grant and complete read dependencies required.");

        // Preserve target and source reads together for the actual health
        // transaction, including a source whose grant is currently withheld.
        var reads = (targetReads ?? []).ToList();
        foreach (var read in evidence.ReadRevisions)
        {
            var prior = reads.SingleOrDefault(r => r.Domain == read.Domain && r.OwnerId == read.OwnerId);
            if (prior is null) reads.Add(read);
            else if (prior.ExpectedRevision != read.ExpectedRevision ||
                prior.CandidateRevision != read.CandidateRevision)
                return Fail("Outgoing and target defense dependencies conflict.");
        }
        if (applicable.Count == 0) return new("resolved", groups, reads.AsReadOnly());
        if (grant?.EffectiveValue is not { ValueKind: JsonValueKind.Object } payload ||
            payload.EnumerateObject().Any(p => p.Name is not ("id" or "name" or "description" or "damageResistanceReduction")) ||
            payload.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != payload.EnumerateObject().Count() ||
            !payload.TryGetProperty("damageResistanceReduction", out var raw))
            return Fail("Exact supported outgoing trait payload required.");
        using var expected = JsonDocument.Parse(Mechanics);
        if (!JsonElement.DeepEquals(raw, expected.RootElement))
            return Fail("Unsupported outgoing resistance reduction terms.");
        var modified = new List<NativeCombatDamageGroup>();
        foreach (var group in groups)
        {
            if (NativeGroupedCombatDamage.ReduceResistance(group, "poison", 25) is not { } next)
                return Fail("Exact separate resistance and vulnerability required; combined percentage is not sufficient.");
            modified.Add(next);
        }
        return new("resolved", modified.AsReadOnly(), reads.AsReadOnly());
    }
}
