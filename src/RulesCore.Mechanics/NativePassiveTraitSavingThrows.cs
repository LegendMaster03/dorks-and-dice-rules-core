using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Exact read from the existing saving-throw owner. The projection
/// must be the actual current individual projection (including roster and
/// progression when applicable), not a player-supplied projection. Current
/// applicable grant IDs are an exhaustive owner-verified subset of possessed
/// passive defense trait occurrences; suppression is not loss of possession.
/// The event classification is independent of damage type and save ability.</summary>
public sealed record NativePassiveTraitSavingThrowEvidence(
    NativeVerifiedSavingThrowRequest Request,
    NativeCreatureFoundationScope? Individual,
    NativeEffectiveCreatureProjection? Projection,
    IReadOnlyList<string> ApplicableGrantIds,
    bool? IsPoisonEffect,
    NativePersonalPassiveTraitSaveBasis? Personal = null);

/// <summary>The existing save owner restores the actual current personal
/// character and active sheet applicability. This is an alternative target
/// basis, not an independent acquisition or a synthetic creature.</summary>
public sealed record NativePersonalPassiveTraitSaveBasis(Guid CharacterId,
    long CharacterRevision, NativeCharacterProjection Projection);

/// <summary>Existing save authority extension. Implementers load exact current
/// actor/individual mapping, complete applicable trait coverage, event
/// classification, and current dependency revisions. Returning null never
/// means absence. The owning settlement must reverify the read dependencies
/// and receipt before applying consequences, as for other save grants.
/// No new state store, client flag, or separate roll authority.</summary>
public interface INativePassiveTraitSavingThrowAuthority : INativeSavingThrowAuthority
{
    NativePassiveTraitSavingThrowEvidence? LoadPassiveTraitSavingThrow(
        NativeCatalogSnapshot catalog, NativeVerifiedSavingThrowRequest request);
}

internal sealed record NativePassiveTraitSaveRead(string Status, bool Advantage = false, string? Reason = null);

internal static class NativePassiveTraitSavingThrows
{
    private static bool VerifiedSource(NativeCatalogSnapshot catalog,
        NativeCreaturePassiveDefenseContribution grant, NativeCreatureFoundationScope individual)
    {
        if (grant.Acquisition is not { } acquisition)
            return grant.SourceDefinitionId == individual.DefinitionId;
        return grant.SourceDefinitionId == acquisition.Acquisition.FeatureId &&
            NativeAcquiredPassiveTraits.VerifiedSource(catalog, acquisition,
                grant.TraitId, grant.GrantId, "companion");
    }

    private static bool ReadPersonal(NativeCatalogSnapshot catalog,
        NativePersonalPassiveTraitSaveBasis basis, out IReadOnlyList<string> possessed)
    {
        possessed = [];
        if (basis.CharacterId == Guid.Empty || basis.CharacterRevision < 0 ||
            basis.Projection is not { Status: "partial" or "resolved" } projection ||
            projection.RulesetId != catalog.RulesetId || projection.Fingerprint != catalog.Fingerprint)
            return false;
        var grants = projection.AcquiredPassiveTraits ?? [];
        if (grants.Count > 100 || grants.Any(g => g is null ||
            g.RecipientOccurrenceId != basis.CharacterId.ToString("D") ||
            !NativeAcquiredPassiveTraits.VerifiedSource(catalog, g.Acquisition,
                g.TraitId, g.GrantId, "character")) ||
            grants.Select(g => g.GrantId).Distinct(StringComparer.Ordinal).Count() != grants.Count)
            return false;
        var ids = new List<string>();
        foreach (var grant in grants)
        {
            if (!catalog.TryGetById(grant.TraitId, out var definition) ||
                !NativeTraitDefinitionCatalog.IsTrait(definition) ||
                !definition.Definition.TryGetProperty("trait", out var effect) ||
                !JsonElement.DeepEquals(effect, grant.CompleteEffect))
                return false;
            if (!NativePassiveResistanceTrait.TryReadPoisonResilience(effect, out var resistance, out var against))
            {
                if (grant.Resistance is not null) return false;
                continue;
            }
            if (grant.Resistance is not { } term || term.DamageTypeId != resistance.DamageTypeId ||
                term.Percent != resistance.Percent ||
                term.SavingThrowAdvantageAgainst is null ||
                !term.SavingThrowAdvantageAgainst.SequenceEqual(against, StringComparer.Ordinal))
                return false;
            ids.Add(grant.GrantId);
        }
        possessed = ids.AsReadOnly();
        return true;
    }

    internal static NativePassiveTraitSaveRead Read(NativeCatalogSnapshot catalog,
        NativeVerifiedSavingThrowRequest request, INativeSavingThrowAuthority authority)
    {
        // Unchanged owners continue to verify their complete roll grants
        // through the original contract. Opted-in owners may not omit evidence.
        if (authority is not INativePassiveTraitSavingThrowAuthority owner)
            return new("resolved");
        NativePassiveTraitSaveRead Fail(string reason) => new("trait-save-evidence-required", Reason: reason);
        var evidence = owner.LoadPassiveTraitSavingThrow(catalog, request);
        if (evidence is null || evidence.Request != request ||
            evidence.ApplicableGrantIds is not { Count: <= 100 } applicable ||
            applicable.Any(id => !NativeCreatureAdvancement.Id(id)) ||
            applicable.Distinct(StringComparer.Ordinal).Count() != applicable.Count)
            return Fail("Exact current save and trait applicability evidence required.");
        if (evidence.Personal is { } personal)
        {
            if (evidence.Individual is not null || evidence.Projection is not null ||
                !ReadPersonal(catalog, personal, out var personalGrants) ||
                applicable.Any(id => !personalGrants.Contains(id, StringComparer.Ordinal)))
                return Fail("Exact current personal trait evidence required.");
            return Match(applicable, evidence.IsPoisonEffect);
        }
        if (evidence.Individual is not { } individual ||
            individual.OwnerId == Guid.Empty || individual.StateRevision < 0 ||
            individual.RulesetId != catalog.RulesetId || individual.Fingerprint != catalog.Fingerprint ||
            !NativeCreatureAdvancement.Id(individual.DefinitionId) ||
            !NativeCreatureAdvancement.Id(individual.OccurrenceId) ||
            evidence.Projection is not { Status: "partial" } projection ||
            projection.DefinitionId != individual.DefinitionId ||
            projection.OccurrenceId != individual.OccurrenceId ||
            projection.RulesetId != individual.RulesetId ||
            projection.Fingerprint != individual.Fingerprint)
            return Fail("Exact current individual evidence required.");
        var possessed = projection.PassiveDefenseTraits ?? [];
        if (possessed.Count > 100 ||
            possessed.Any(g => g is null || !NativeCreatureAdvancement.Id(g.GrantId)) ||
            possessed.Select(g => g.GrantId).Distinct(StringComparer.Ordinal).Count() != possessed.Count ||
            applicable.Any(id => !possessed.Any(g => g.GrantId == id)))
            return Fail("Applicable trait occurrences must be among the actual possessed grants.");
        // Validate full canonical shape even when the owner suppresses a
        // possessed occurrence. No arbitrary supplied advantage can be read.
        foreach (var grant in possessed)
        {
            if (grant.RecipientOccurrenceId != individual.OccurrenceId ||
                !VerifiedSource(catalog, grant, individual) ||
                !catalog.TryGetById(grant.TraitId, out var canonical) ||
                !NativeTraitDefinitionCatalog.IsTrait(canonical) ||
                !canonical.Definition.TryGetProperty("trait", out var effect) ||
                !JsonElement.DeepEquals(effect, grant.CompleteEffect) ||
                !NativePassiveResistanceTrait.TryReadPoisonResilience(effect, out var resistance, out var against) ||
                grant.DamageDefenseId != grant.TraitId ||
                grant.DamageTypeId != resistance.DamageTypeId ||
                grant.ResistancePercent != resistance.Percent ||
                grant.SavingThrowAdvantageAgainst is null ||
                !grant.SavingThrowAdvantageAgainst.SequenceEqual(against, StringComparer.Ordinal))
                return Fail("Canonical complete passive trait evidence required.");
        }
        return Match(applicable, evidence.IsPoisonEffect);
    }

    private static NativePassiveTraitSaveRead Match(IReadOnlyList<string> applicable, bool? isPoisonEffect)
    {
        if (applicable.Count == 0) return new("resolved");
        if (isPoisonEffect is not bool poison)
            return new("trait-save-evidence-required",
                Reason: "The owner must classify the actual save as a poison effect or not.");
        // Multiple matching independent occurrences contribute one advantage,
        // not extra dice. The existing roll resolver handles cancellation.
        return new("resolved", poison);
    }
}
