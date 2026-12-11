using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One optional replacement of an actual original die, zero-based
/// within a target's exact damage component. Never a second roll of a reroll.</summary>
public sealed record NativeSpellDamageReroll(string ComponentId, int DieIndex, int ReplacementFace, string ReceiptId);
public sealed record NativeSpellTraitRerollBasis(Guid CharacterId, long CharacterRevision, string CasterId,
    string CastId, NativeOriginConstructionResult Origin, IReadOnlyList<string> ApplicableGrantIds,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);
public sealed record NativeSpellDamageRerollEvidence(string? GrantId,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions, IReadOnlyList<string> ReceiptIds);

public interface INativeSpellTraitRerollAuthority : INativeMagicEffectAuthority, INativeCharacterOriginBaselineAuthority
{
    // Independently determine whether the actual caster needs this coverage,
    // including when no rerolls are elected. Verify exact completed cast,
    // original dice, optional replacements, receipt non-replay, shared-roll
    // policy where applicable, and source mapping/applicability.
    bool RequiresSpellTraitRerolls(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
        NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets);
    NativeSpellTraitRerollBasis? LoadSpellTraitRerolls(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
        NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets);
}

internal sealed record NativeSpellTraitRerollResult(string Status,
    NativeSpellDamageRerollEvidence? Evidence = null, string? Reason = null);

internal static class NativeSpellTraitRerolls
{
    private const string TraitId = "trait.flames-of-phlegethos";
    private const string Mechanics = """
       {"source":"spell-you-cast","damageType":"fire","triggerDieResult":1,"rerollsPerDie":1,"useNewResult":true}
       """;

    internal static NativeSpellTraitRerollResult Prepare(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
        NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets, INativeMagicEffectAuthority authority)
    {
        NativeSpellTraitRerollResult Fail(string reason) => new("spell-trait-reroll-required", Reason: reason);
        var owner = authority as INativeSpellTraitRerollAuthority;
        bool required = owner?.RequiresSpellTraitRerolls(catalog, cast, definition, targets) == true;
        if (targets.Any(t => t.DamageRerolls is { Count: > 100 } ||
            (t.DamageRerolls ?? []).Any(r => r is null || !NativeCreatureAdvancement.Id(r.ComponentId) ||
                !NativeCreatureAdvancement.Id(r.ReceiptId) || r.DieIndex < 0 || r.ReplacementFace < 1 ||
                r.ReceiptId == cast.CastId || r.ReceiptId == cast.SourceOccurrenceId ||
                r.ReceiptId == cast.GrantId) ||
            (t.DamageRerolls ?? []).Select(r => (r.ComponentId, r.DieIndex)).Distinct().Count() !=
                (t.DamageRerolls?.Count ?? 0)))
            return Fail("Exact distinct original dice and fresh replacement receipts required.");
        var decisions = targets.SelectMany(t => t.DamageRerolls ?? []).ToArray();
        if (decisions.Select(d => d.ReceiptId).Distinct(StringComparer.Ordinal).Count() != decisions.Length)
            return Fail("Replacement receipts must be unique across the delivery.");
        if (!required && decisions.Length == 0) return new("resolved");
        if (!required || owner is null ||
            owner.LoadSpellTraitRerolls(catalog, cast, definition, targets) is not { } basis ||
            basis.CasterId != cast.CasterId || basis.CastId != cast.CastId || basis.CharacterId == Guid.Empty ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(basis.CharacterId, basis.CharacterRevision, basis.ReadRevisions) ||
            basis.ApplicableGrantIds is not { Count: <= 1 } applicable ||
            !NativeConfiguredOriginTrait.TryReadCommitted(catalog, basis.Origin, TraitId, [],
                basis.CharacterId.ToString("D"), owner, out var grant) ||
            applicable.Any(id => id != grant?.Id) ||
            decisions.Length > 0 && applicable.Count == 0)
            return Fail("Exact applicable committed caster trait and current roll dependencies required.");
        if (applicable.Count > 0)
        {
            if (grant?.EffectiveValue is not { ValueKind: JsonValueKind.Object } payload ||
                !payload.TryGetProperty("fireSpellDamageReroll", out var rule))
                return Fail("Canonical spell damage reroll component required.");
            using var expected = JsonDocument.Parse(Mechanics);
            if (!JsonElement.DeepEquals(rule, expected.RootElement))
                return Fail("Unsupported spell damage reroll terms.");
        }
        return new("resolved", new(applicable.SingleOrDefault(), Array.AsReadOnly(basis.ReadRevisions.ToArray()),
            Array.AsReadOnly(decisions.Select(d => d.ReceiptId).ToArray())));
    }

    // Both existing spell delivery transactions use the same read/receipt
    // merge; no new roll persistence, effect store or authorization.
    internal static bool Merge(NativeSpellDamageRerollEvidence? evidence,
        List<NativeCombatExecutionRevision> revisions, List<string> receipts, IEnumerable<string?> references)
    {
        if (evidence is null) return true;
        if (evidence.ReceiptIds.Any(id => receipts.Contains(id, StringComparer.Ordinal) ||
            references.Contains(id, StringComparer.Ordinal))) return false;
        foreach (var read in evidence.ReadRevisions)
        {
            var prior = revisions.SingleOrDefault(r => r.Domain == read.Domain && r.OwnerId == read.OwnerId);
            if (prior is null) revisions.Add(read);
            else if (prior.ExpectedRevision != read.ExpectedRevision ||
                read.CandidateRevision != read.ExpectedRevision) return false;
        }
        receipts.AddRange(evidence.ReceiptIds);
        return true;
    }
}
