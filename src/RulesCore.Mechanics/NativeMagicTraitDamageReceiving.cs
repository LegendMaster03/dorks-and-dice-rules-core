using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Existing actual target-local magic snapshot and its read
/// dependencies. No grant is written into permanent acquisition state.</summary>
public sealed record NativeMagicTraitDamageRead(NativeVerifiedDamageRequest Request,
    NativeHealthState Health, NativeMagicLifecycleSnapshot Magic,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions);

public interface INativeMagicTraitDamageAuthority : INativeGroupedCombatDamageAuthority
{
    // Independently determine whether the actual mapped target has a
    // magical trait lifecycle scope, including verified empty coverage.
    // Load the complete current snapshot, exact target mapping, committed
    // spell payment/delivery and establishment receipts, actual duration,
    // current applicability and all source/owner read dependencies. No
    // submitted effect occurrence or uncommitted casting plan is authority.
    bool RequiresMagicTraitDamage(NativeCatalogSnapshot catalog, NativeHealthState health,
        NativeVerifiedDamageRequest request);
    NativeMagicTraitDamageRead? LoadMagicTraitDamage(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeVerifiedDamageRequest request);
}

internal static class NativeMagicTraitDamageReceiving
{
    // A direct trait grant on a spell source is merely authoring. Only an
    // established occurrence with EffectId equal to that canonical trait,
    // explicitly delivered to this recipient by the actual lifecycle
    // owner, contributes. Other spell components keep their own receivers.
    // This bounded grammar handles fixed non-additive damage defenses only.
    internal static NativeCreatureDamageDefenseReceivingResult Receive(NativeCatalogSnapshot catalog,
        NativeHealthState health, NativeVerifiedDamageRequest request, IReadOnlyList<NativeCombatDamageGroup>? groups,
        IReadOnlyList<NativeCombatExecutionRevision>? existingReads, INativeCombatDamageAuthority authority)
    {
        NativeCreatureDamageDefenseReceivingResult Fail(string reason) =>
            new("magic-trait-defense-required", Reason: reason);
        if (authority is not INativeMagicTraitDamageAuthority owner ||
            !owner.RequiresMagicTraitDamage(catalog, health, request))
            return new("resolved", groups, existingReads);
        if (groups is null || owner.LoadMagicTraitDamage(catalog, health, request) is not { } read ||
            read.Request != request || read.Health != health ||
            read.Magic is not { } magic || !NativeMagicalPersistence.Valid(magic) ||
            magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint ||
            magic.ScopeId != request.TargetId ||
            read.ReadRevisions is not { Count: > 0 and <= 100 } dependencies ||
            dependencies.Any(r => r is null || !NativeCreatureAdvancement.Id(r.Domain) ||
                !NativeCreatureAdvancement.Id(r.OwnerId) || r.ExpectedRevision < 0 ||
                r.ExpectedRevision != r.CandidateRevision) ||
            dependencies.Select(r => (r.Domain, r.OwnerId)).Distinct().Count() != dependencies.Count ||
            !dependencies.Any(r => r.Domain == "magic" && r.OwnerId == magic.ScopeId &&
                r.ExpectedRevision == magic.Revision))
            return Fail("Exact target-local current magical lifecycle and read dependencies required.");

        var defenses = new Dictionary<string, NativeCreatureDamageDefense>(StringComparer.Ordinal);
        foreach (var occurrence in magic.Occurrences.Where(o => o.Phase == NativeMagicEffectPhase.Active &&
            o.RecipientIds.Contains(request.TargetId, StringComparer.Ordinal) &&
            o.EffectId.StartsWith("trait.", StringComparison.Ordinal)))
        {
            if (ReadActiveDefense(catalog, magic, occurrence, request.TargetId) is not { } term)
                return Fail("Exact authored fixed magical trait source and committed occurrence required.");
            // Percentages and immunity already compose non-additively in
            // ordinary grouped damage. Independent occurrences remain in
            // their lifecycle; one canonical effect contributes only once.
            if (!defenses.TryAdd(occurrence.EffectId, term) && defenses[occurrence.EffectId] != term)
                return Fail("Conflicting canonical magical trait terms.");
        }
        if (!NativeCreatureDamageDefenses.Valid(defenses.Values.ToArray()))
            return Fail("Canonical magical defense coverage invalid.");
        var reads = (existingReads ?? []).ToList();
        foreach (var dependency in dependencies)
        {
            var prior = reads.SingleOrDefault(r => r.Domain == dependency.Domain && r.OwnerId == dependency.OwnerId);
            if (prior is null) reads.Add(dependency);
            else if (prior.ExpectedRevision != dependency.ExpectedRevision ||
                prior.CandidateRevision != dependency.CandidateRevision)
                return Fail("Magical and other defense dependencies conflict.");
        }
        return NativeCreatureDamageDefenses.Compose(groups, defenses.Values.ToArray(), reads.AsReadOnly());
    }

    internal static NativeCreatureDamageDefense? ReadDefense(NativeCatalogSnapshot catalog,
        string spellId, string traitId)
    {
        if (!catalog.TryGetById(spellId, out var source) || source.Category != "spell" ||
            !NativeTraitGrantCatalog.TryReadGrants(source.Definition, out var grants) ||
            grants.Count(g => g.TraitId == traitId) != 1 ||
            !grants.Any(g => g.TraitId == traitId && g.RequiredTrainingLevel == 0 &&
                g.RequiredFactIds is not { Count: > 0 }) ||
            !catalog.TryGetById(traitId, out var trait) ||
            !NativeTraitDefinitionCatalog.SupportsDirectGrantTarget(catalog, trait) ||
            !NativeAcquiredPassiveTraits.TryDecode(catalog, traitId, out _, out _, out _,
                out _, out _, out var defense) ||
            defense is not { RequiredCharacterLevel: null, Defense: { Kind: "resistance" or "immunity" or "vulnerability" } term })
            return null;
        return term;
    }

    // The callers independently restore the complete current lifecycle,
    // cast/delivery and source evidence. This recognizes only the exact
    // canonical non-additive defense; it contributes nothing to roll modes.
    internal static NativeCreatureDamageDefense? ReadActiveDefense(NativeCatalogSnapshot catalog,
        NativeMagicLifecycleSnapshot magic, NativeMagicEffectOccurrence occurrence, string targetId)
    {
        if (occurrence.Phase != NativeMagicEffectPhase.Active ||
            occurrence.RecipientIds.Count != 1 || occurrence.RecipientIds[0] != targetId ||
            occurrence.ExpiresAt is null || occurrence.PaidTier is not int tier ||
            !magic.Receipts.Any(r => r.EventId == occurrence.CreationEventId) ||
            NativeSpellCompatibility.Read(catalog, occurrence.SourceId).Facts is not { } facts ||
            tier < facts.Level || (facts.Level == 0 && tier != 0) ||
            occurrence.EffectiveMagicalLevel < tier)
            return null;
        // Explicit delivery authoring carries recipient and maintenance
        // restrictions even when the optional retained C binding is absent.
        // Legacy owner-verified fixture grants keep their existing contract.
        if (catalog.TryGetById(occurrence.SourceId, out var source) &&
            source.Definition.TryGetProperty("nativeTraitDelivery", out var delivery))
        {
            if (delivery.ValueKind != System.Text.Json.JsonValueKind.Object ||
                !delivery.TryGetProperty("definitionId", out var id) ||
                id.ValueKind != System.Text.Json.JsonValueKind.String ||
                NativeMagicTraitSpellDefinition.Read(catalog, occurrence.SourceId, id.GetString()!) is not { } definition ||
                definition.Components[0].PropertyId != occurrence.EffectId ||
                tier < definition.MinimumActualTier || tier > definition.MaximumActualTier ||
                (definition.TargetKind == NativeMagicTargetKind.Self && occurrence.CasterId != targetId) ||
                definition.Duration is not { } duration ||
                occurrence.Maintenance.Count != (duration.Concentration ? 1 : 0) ||
                occurrence.Maintenance.Any(m => m.Kind != NativeMagicMaintenanceKind.Concentration ||
                    m.ResponsibleActorId != occurrence.CasterId))
                return null;
        }
        return ReadDefense(catalog, occurrence.SourceId, occurrence.EffectId);
    }

}
