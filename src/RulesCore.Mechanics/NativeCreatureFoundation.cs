using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>How the individual was established, not its relationship or creature type.
/// A projection can never authorize changing an ordinary foundation into a governed one.</summary>
public enum NativeCreatureFoundationEstablishment { Ordinary, ProgressionGovernedCreation, ProgressionGovernedTransformation }

public sealed record NativeCreatureFoundationScope(Guid OwnerId, string RulesetId, string Fingerprint,
    string DefinitionId, string OccurrenceId, long StateRevision);

/// <summary>One independently earned, owner-resolved foundation contribution.
/// Replacements name exact characteristics; null means no replacement. A pool list
/// replaces the complete innate pool set, not individual learned/additional pools.
/// Stable pool identity is independent of the number of earned dice. This is
/// arithmetic evidence, not a catalog declaration or an acquisition API.</summary>
public sealed record NativeCreatureFoundationContribution(string OccurrenceId,
    IReadOnlyList<NativeCreatureDiePool>? HitDice = null,
    IReadOnlyDictionary<string, int>? AbilityScores = null,
    int? BaseAttackBonus = null, int? ProficiencyBonus = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    IReadOnlyDictionary<string, int>? BaseSaves = null,
    IReadOnlyList<string>? ProficientSaves = null);

public sealed record NativeCreatureFoundationEvidence(NativeCreatureFoundationScope Scope,
    NativeCreatureFoundationEstablishment Establishment, NativeEffectiveCreatureRequest Projection,
    IReadOnlyList<NativeCreatureFoundationContribution> Contributions);

/// <summary>Existing individual owner loads the exact persisted establishment
/// and complete applicable, canonically earned contribution evidence. Must
/// verify ownership, source authority, establishment procedure, progression,
/// complete source coverage and current revisions before returning evidence.
/// This in-process contract is not a client input, new store or authentication protocol.</summary>
public interface INativeCreatureFoundationReadAuthority
{
    NativeCreatureFoundationEvidence? Load(NativeCreatureFoundationScope scope);
}

public sealed record NativeCreatureFoundationReadResult(string Status,
    NativeEffectiveCreatureProjection? Creature = null,
    IReadOnlyList<string>? ContributionOccurrenceIds = null, string? Reason = null);

internal static class NativeCreatureFoundation
{
    private static bool Id(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 160;

    internal static NativeCreatureFoundationReadResult Project(NativeCatalogSnapshot catalog,
        NativeCreatureFoundationScope scope, INativeCreatureFoundationReadAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(authority);
        NativeCreatureFoundationReadResult Fail(string reason) => new("unresolved", Reason: reason);
        if (scope is null || scope.OwnerId == Guid.Empty || scope.StateRevision < 0 ||
            !Id(scope.DefinitionId) || !Id(scope.OccurrenceId) ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint)
            return Fail("Invalid individual or catalog scope.");
        var evidence = authority.Load(scope);
        if (evidence is null || evidence.Scope != scope || evidence.Projection is null ||
            evidence.Projection.RulesetId != scope.RulesetId ||
            evidence.Projection.Fingerprint != scope.Fingerprint ||
            evidence.Projection.DefinitionId != scope.DefinitionId ||
            evidence.Projection.OccurrenceId != scope.OccurrenceId ||
            !Valid(evidence))
            return Fail("Exact authorized individual foundation evidence required.");
        var effective = NativeEffectiveCreature.Resolve(catalog, evidence.Projection, foundation: evidence);
        return effective.Status == "partial"
            ? new("partial", effective, Array.AsReadOnly(evidence.Contributions
                .Select(c => c.OccurrenceId).Order(StringComparer.Ordinal).ToArray()))
            : new("unresolved", Reason: "Effective foundation projection was not resolved.", Creature: effective);
    }

    internal static bool ValidDefense(IReadOnlyDictionary<string, int>? map) =>
        map is null || map.Count <= 20 && map.All(p => p.Key != "dexterity" &&
            NativeDefenses.IsRecognizedContribution(p.Key) && p.Value is >= -1000000 and <= 1000000);
    internal static bool ValidSaves(IReadOnlyDictionary<string, int>? map) =>
        map is null || map.Count <= 3 && map.All(p => p.Key is "fortitude" or "reflex" or "will" &&
            p.Value is >= 0 and <= 1000000);
    internal static bool ValidProficientSaves(IReadOnlyList<string>? saves) =>
        saves is null || saves.Count <= 6 && saves.All(s => NativeCreatureStatblockReader.AbilityNames.Contains(s)) &&
        saves.Distinct(StringComparer.Ordinal).Count() == saves.Count;

    private static bool Valid(NativeCreatureFoundationEvidence evidence)
    {
        if (evidence.Contributions is null || evidence.Contributions.Count > 100 ||
            !Enum.IsDefined(evidence.Establishment)) return false;
        if (evidence.Establishment == NativeCreatureFoundationEstablishment.Ordinary)
            return evidence.Contributions.Count == 0;
        return evidence.Contributions.Count > 0 &&
            evidence.Contributions.All(c => c is not null && Id(c.OccurrenceId) &&
                (c.HitDice is not null || c.AbilityScores is not null ||
                    c.BaseAttackBonus is not null || c.ProficiencyBonus is not null ||
                    c.DefenseContributions is not null || c.BaseSaves is not null || c.ProficientSaves is not null) &&
                ValidDefense(c.DefenseContributions) && ValidSaves(c.BaseSaves) &&
                ValidProficientSaves(c.ProficientSaves) &&
                (c.HitDice is null || c.HitDice.Count > 0 &&
                    NativeHitDieEntitlements.ProjectIndividualPools(evidence.Scope.OccurrenceId, c.HitDice)
                        .Status == "resolved") &&
                (c.AbilityScores is null || c.AbilityScores.Count is > 0 and <= 6 &&
                    c.AbilityScores.All(p => NativeCreatureStatblockReader.AbilityNames.Contains(p.Key) &&
                        p.Value is >= 0 and <= 1000)) &&
                (c.BaseAttackBonus is null or (>= 0 and <= 1000000)) &&
                (c.ProficiencyBonus is null or (>= 0 and <= 1000000))) &&
            evidence.Contributions.Select(c => c.OccurrenceId).Distinct(StringComparer.Ordinal).Count() ==
                evidence.Contributions.Count;
    }

    private static bool SamePool(NativeCreatureDiePool a, NativeCreatureDiePool b) =>
        (a with { BaseHitPointGains = null }) == (b with { BaseHitPointGains = null }) &&
        (a.BaseHitPointGains is null && b.BaseHitPointGains is null ||
            a.BaseHitPointGains is not null && b.BaseHitPointGains is not null &&
            a.BaseHitPointGains.SequenceEqual(b.BaseHitPointGains));

    // Peer sources are not ranked. Equivalent complete pool replacements
    // compose once, in canonical pool-ID order. Conflicts cannot fall back to
    // the ordinary definition. Existing individual additions still follow.
    internal static NativeCreatureInnateProfile? Apply(NativeCreatureInnateProfile basis,
        NativeCreatureFoundationEvidence evidence)
    {
        if (!Valid(evidence)) return null;
        if (evidence.Establishment == NativeCreatureFoundationEstablishment.Ordinary) return basis;
        var contributions = evidence.Contributions;
        var poolSets = contributions.Where(c => c.HitDice is not null)
            .Select(c => c.HitDice!.OrderBy(p => p.PoolId, StringComparer.Ordinal).ToArray()).ToArray();
        if (poolSets.Length > 1 && poolSets.Skip(1).Any(p => p.Length != poolSets[0].Length ||
            !p.Zip(poolSets[0]).All(pair => SamePool(pair.First, pair.Second)))) return null;

        IReadOnlyDictionary<string, int>? scores = basis.AbilityScores;
        var abilityKeys = contributions.SelectMany(c => c.AbilityScores?.Keys ?? [])
            .Distinct(StringComparer.Ordinal).ToArray();
        if (abilityKeys.Length > 0)
        {
            var selected = new Dictionary<string, int>(scores ?? new Dictionary<string, int>(),
                StringComparer.Ordinal);
            foreach (var ability in abilityKeys)
            {
                var values = contributions.Where(c => c.AbilityScores?.ContainsKey(ability) == true)
                    .Select(c => (int?)c.AbilityScores![ability]);
                if (NativeStatisticArithmetic.ComposeReplacement(null, values) is not int value) return null;
                selected[ability] = value;
            }
            scores = selected;
        }
        var bab = NativeStatisticArithmetic.ComposeReplacement(basis.BaseAttackBonus,
            contributions.Select(c => c.BaseAttackBonus));
        var pm = NativeStatisticArithmetic.ComposeReplacement(basis.ProficiencyBonus,
            contributions.Select(c => c.ProficiencyBonus));
        if (bab is null && contributions.Any(c => c.BaseAttackBonus is not null) ||
            pm is null && contributions.Any(c => c.ProficiencyBonus is not null)) return null;
        // A declared map/set is an explicit complete replacement, not
        // a claim that missing ordinary coverage is zero. Equal peer maps
        // compose once; distinct complete replacements are unresolved.
        var defenses = contributions.Select(c => c.DefenseContributions)
            .OfType<IReadOnlyDictionary<string, int>>().ToArray();
        var saves = contributions.Select(c => c.BaseSaves)
            .OfType<IReadOnlyDictionary<string, int>>().ToArray();
        var proficient = contributions.Select(c => c.ProficientSaves)
            .OfType<IReadOnlyList<string>>().ToArray();
        static bool EqualMaps(IReadOnlyDictionary<string, int>[] maps) =>
            maps.Length < 2 || maps.Skip(1).All(m => m.Count == maps[0].Count &&
                m.All(p => maps[0].TryGetValue(p.Key, out int value) && value == p.Value));
        if (!EqualMaps(defenses) || !EqualMaps(saves) ||
            proficient.Length > 1 && proficient.Skip(1).Any(s =>
                !s.ToHashSet(StringComparer.Ordinal).SetEquals(proficient[0]))) return null;
        return basis with
        {
            DefenseContributions = defenses.FirstOrDefault() ?? basis.DefenseContributions,
            BaseSaves = saves.FirstOrDefault() ?? basis.BaseSaves,
            ProficientSaves = proficient.FirstOrDefault() ?? basis.ProficientSaves,
            AbilityScores = scores,
            HitDice = poolSets.Length == 0 ? basis.HitDice : Array.AsReadOnly(poolSets[0]),
            BaseAttackBonus = bab,
            ProficiencyBonus = pm
        };
    }
}
