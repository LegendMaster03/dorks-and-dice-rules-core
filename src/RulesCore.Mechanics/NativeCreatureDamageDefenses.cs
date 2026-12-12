using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One explicitly authored unconditional typed damage defense.
/// Missing coverage is unknown. This is not a conversion of SRD prose.
/// Amount is percentage for resistance/vulnerability, flat for reduction,
/// and omitted for immunity.</summary>
public sealed record NativeCreatureDamageDefense(string Id, string DamageTypeId, string Kind, int? Amount = null);

public sealed record NativeCreatureDamageTargetScope(NativeCreatureFoundationScope Individual,
    NativeCompanionRosterScope? Roster = null);
public sealed record NativeCreatureDamageTargetEvidence(NativeCreatureDamageTargetScope Scope,
    NativeCompanionIndividualEvidence Individual, NativeCompanionRosterEvidence? Roster = null);

/// <summary>Extension of the existing combat/target owner. The owner
/// determines whether the actual mapped target uses canonical typed
/// creature defenses, independently of the submitted scope, restores its
/// complete actual individual or roster snapshot, and verifies all other
/// applicable damage grants. For opted-in events raw damage groups exclude
/// the creature's native defense contributions; the ordinary grouped
/// authorization verifies the original dice, other grants and composed
/// mitigation. Conditional/bypassed native defenses need their own rule.
/// No new persistence, authentication or alternate damage receiver.</summary>
public interface INativeCreatureDamageAuthority : INativeGroupedCombatDamageAuthority
{
    bool RequiresCreatureDefenseTarget(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request);
    NativeCreatureDamageTargetEvidence? LoadCreatureDefenseTarget(NativeCreatureDamageTargetScope scope);
}

/// <summary>Exact current configured Origin resistance evidence restored by the
/// existing grouped damage owner. Ordinary groups exclude the configured
/// resistance terms. Read revisions include character and applicability dependencies.</summary>
public sealed record NativeConfiguredResistanceDamageEvidence(NativeVerifiedDamageRequest Request,
    NativeHealthState Health, Guid CharacterId, long CharacterRevision,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions,
    NativePersonalConfiguredResistanceEvidence ConfiguredResistance);

public interface INativeConfiguredResistanceDamageAuthority : INativeGroupedCombatDamageAuthority
{
    bool RequiresConfiguredResistanceDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request);
    NativeConfiguredResistanceDamageEvidence? LoadConfiguredResistanceDamage(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeVerifiedDamageRequest request);
}

internal sealed record NativeCreatureDamageDefenseReceivingResult(string Status,
    IReadOnlyList<NativeCombatDamageGroup>? Groups = null,
    IReadOnlyList<NativeCombatExecutionRevision>? Revisions = null, string? Reason = null);

internal static class NativeCreatureDamageDefenses
{
    internal static bool Valid(IReadOnlyList<NativeCreatureDamageDefense>? defenses) =>
        defenses is { Count: <= 100 } && defenses.All(d => d is not null &&
            NativeCreatureAdvancement.Id(d.Id) && NativeCreatureAdvancement.Id(d.DamageTypeId) &&
            (d.Kind switch
            {
                "resistance" or "vulnerability" => d.Amount is >= 1 and <= 100,
                "immunity" => d.Amount is null,
                "reduction" => d.Amount is >= 1 and <= 1000000,
                _ => false
            })) && defenses.Select(d => d.Id).Distinct(StringComparer.Ordinal).Count() == defenses.Count;

    private sealed class RosterReader(NativeCompanionRosterEvidence evidence) : INativeCompanionRosterReadAuthority
    {
        public NativeCompanionRosterEvidence? Load(NativeCompanionRosterScope scope) =>
            evidence.Scope == scope ? evidence : null;
    }

    internal static NativeCreatureDamageDefenseReceivingResult Receive(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeVerifiedDamageRequest request, INativeCombatDamageAuthority authority)
    {
        NativeCreatureDamageDefenseReceivingResult Fail(string status, string reason) => new(status, Reason: reason);
        var scope = request.CreatureDefenseTarget;
        var owner = authority as INativeCreatureDamageAuthority;
        bool required = owner?.RequiresCreatureDefenseTarget(catalog, health, request) == true;
        if (authority is INativeConfiguredResistanceDamageAuthority personal &&
            personal.RequiresConfiguredResistanceDamage(catalog, health, request))
        {
            if (required || scope is not null)
                return Fail("invalid-input", "A damage target cannot use both personal and creature defense bases.");
            return ReceiveConfiguredResistance(catalog, health, request, personal);
        }
        if (scope is null)
            return required ? Fail("creature-defense-target-required", "Actual typed creature defense target required.") : new("resolved");
        if (!required || owner is null)
            return Fail("unauthorized", "Existing target owner did not authorize canonical creature defense receiving.");
        if (scope.Individual is not { } target || target.OwnerId == Guid.Empty ||
            target.RulesetId != catalog.RulesetId || target.Fingerprint != catalog.Fingerprint ||
            target.OccurrenceId != health.OwnerId || target.StateRevision < 0 ||
            !NativeCreatureAdvancement.Id(target.DefinitionId) || request.DamageGroups is not { } groups)
            return Fail("creature-defense-target-required", "Exact mapped individual and typed damage groups required.");
        if (owner.LoadCreatureDefenseTarget(scope) is not { } evidence || evidence.Scope != scope ||
            evidence.Individual is not { Projection: { } input } individual ||
            input.DefinitionId != target.DefinitionId || input.OccurrenceId != target.OccurrenceId ||
            input.RulesetId != target.RulesetId || input.Fingerprint != target.Fingerprint ||
            individual.StateRevision != target.StateRevision || individual.Health != health ||
            !NativeCreatureAdvancementBinding.ValidateIndividuals(target.OwnerId,
                [(input, individual.StateRevision, individual.Advancement)]))
            return Fail("stale-revision", "Exact current target defense snapshot required.");
        NativeEffectiveCreatureProjection? effective;
        IReadOnlyList<NativeCombatExecutionRevision> revisions;
        if (scope.Roster is { } roster)
        {
            if (roster.OwnerId != target.OwnerId || evidence.Roster is not { } saved ||
                saved.Scope != roster || saved.Individuals is null ||
                saved.Individuals.Count(i => i == individual) != 1)
                return Fail("unresolved-creature-defense", "Complete current target roster required.");
            var read = NativeCompanionRecipientBinding.ProjectOwnerLoaded(catalog, roster, new RosterReader(saved));
            if (read.Status != "partial" || read.ReadRevisions is null)
                return Fail("unresolved-creature-defense", "Current roster defense projection unresolved.");
            effective = read.Projection?.Creatures?.GetValueOrDefault(target.OccurrenceId);
            revisions = read.ReadRevisions;
        }
        else
        {
            if (evidence.Roster is not null)
                return Fail("unresolved-creature-defense", "Roster-dependent target must use its full owner-loaded roster.");
            var dependencies = new List<NativeCombatExecutionRevision>
            {
                new("creature-state", target.OccurrenceId, target.StateRevision, target.StateRevision)
            };
            if (individual.Advancement is { } advancement)
            {
                var read = NativeCreatureAdvancement.ProjectEvidence(catalog, target, advancement);
                if (read.Status != "partial" || read.Sources is null)
                    return Fail("unresolved-creature-defense", "Current advancement and dependency revisions required.");
                effective = read.Creature;
                dependencies.AddRange(advancement.Characters.Select(c =>
                    new NativeCombatExecutionRevision("character", c.CharacterId.ToString("D"),
                        c.CharacterRevision, c.CharacterRevision)));
                dependencies.AddRange((read.SynchronizationDependencies ?? []).Select(d => d.ReadRevision));
            }
            else effective = NativeEffectiveCreature.Resolve(catalog, input);
            revisions = dependencies.AsReadOnly();
        }
        if (!NativeCreatureEntitlementSettlement.Matches(input, health, individual.Resources, effective) ||
            effective?.DamageDefenses is not { } defenses || !Valid(defenses) ||
            effective.CapabilityFacts?.CompleteCategories.Contains(NativeCreatureCapabilityKind.DamageDefense) != true)
            return Fail("unresolved-creature-defense", "Actual health and complete authored native defense coverage required.");
        return Compose(groups, defenses, revisions);
    }

    private static NativeCreatureDamageDefenseReceivingResult ReceiveConfiguredResistance(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeVerifiedDamageRequest request, INativeConfiguredResistanceDamageAuthority owner)
    {
        NativeCreatureDamageDefenseReceivingResult Fail(string reason) =>
            new("configured-resistance-defense-required", Reason: reason);
        if (request.DamageGroups is not { } groups ||
            owner.LoadConfiguredResistanceDamage(catalog, health, request) is not { } evidence ||
            evidence.Request != request || evidence.Health != health ||
            evidence.CharacterId == Guid.Empty || evidence.CharacterRevision < 0 ||
            !ValidCharacterReadRevisions(evidence.CharacterId,
                evidence.CharacterRevision, evidence.ReadRevisions) ||
            evidence.ConfiguredResistance is not { } configured ||
            !NativeConfiguredResistanceTrait.TryRead(catalog, configured, evidence.CharacterId.ToString("D"),
                owner as INativeCharacterOriginBaselineAuthority, out var defenses) || !Valid(defenses))
            return Fail("Exact current authorized lineage, configured resistance and read dependencies required.");
        return Compose(groups, defenses, evidence.ReadRevisions.ToArray());
    }

    private static bool ValidCharacterReadRevisions(Guid characterId, long revision,
        IReadOnlyList<NativeCombatExecutionRevision>? revisions) =>
        revisions is { Count: > 0 and <= 100 } &&
        revisions.All(v => v is not null && NativeCreatureAdvancement.Id(v.Domain) &&
            NativeCreatureAdvancement.Id(v.OwnerId) && v.ExpectedRevision >= 0 &&
            v.CandidateRevision == v.ExpectedRevision) &&
        revisions.Select(v => (v.Domain, v.OwnerId)).Distinct().Count() == revisions.Count &&
        revisions.Any(v => v.Domain == "character" && v.OwnerId == characterId.ToString("D") &&
            v.ExpectedRevision == revision);

    private static NativeCreatureDamageDefenseReceivingResult Compose(
        IReadOnlyList<NativeCombatDamageGroup> groups, IReadOnlyList<NativeCreatureDamageDefense> defenses,
        IReadOnlyList<NativeCombatExecutionRevision> revisions)
    {
        NativeCreatureDamageDefenseReceivingResult Fail(string status, string reason) => new(status, Reason: reason);
        var result = new List<NativeCombatDamageGroup>();
        foreach (var group in groups)
        {
            if (group is null) return Fail("invalid-input", "Exact typed damage groups required.");
            var applicable = defenses.Where(d => d.DamageTypeId == group.DamageTypeId).ToArray();
            if (group.SourceDefinedPercentage is not null &&
                applicable.Any(d => d.Kind is "resistance" or "vulnerability"))
                return Fail("unresolved-creature-defense", "Source-defined percentage needs explicit composition with native defenses.");
            result.Add(group with
            {
                Resistances = (group.Resistances ?? []).Concat(applicable.Where(d => d.Kind == "resistance").Select(d => d.Amount!.Value)).ToArray(),
                Vulnerabilities = (group.Vulnerabilities ?? []).Concat(applicable.Where(d => d.Kind == "vulnerability").Select(d => d.Amount!.Value)).ToArray(),
                Immune = group.Immune || applicable.Any(d => d.Kind == "immunity"),
                TypeDamageReduction = (group.TypeDamageReduction ?? []).Concat(applicable.Where(d => d.Kind == "reduction").Select(d => d.Amount!.Value)).ToArray()
            });
        }
        return new("resolved", result.AsReadOnly(), revisions);
    }
}
