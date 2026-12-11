using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>One exact applicable acquired canonical trait occurrence, for
/// either a character or companion. Typed terms are base contributions,
/// not complete effective statistics or authorization to act. The receiving
/// owner still composes Origin, conditions, equipment and form applicability.
/// No component is independently acquired.</summary>
public sealed record NativeAcquiredPassiveTrait(string GrantId, string TraitId,
    string RecipientOccurrenceId, NativeRecipientGrantIdentity Acquisition,
    JsonElement CompleteEffect,
    NativeAcquiredMovementTerm? Movement = null,
    NativeAcquiredLightTerm? Light = null,
    NativeAcquiredResistanceTerm? Resistance = null,
    NativeAcquiredDarkvisionTerm? Darkvision = null,
    NativeAcquiredTypedDefenseTerm? TypedDefense = null);

public sealed record NativeAcquiredMovementTerm(string Mode, int BaseSpeedFeet);
public sealed record NativeAcquiredLightTerm(string RuleId, string ActualLightLevel, string PerceivedLightLevel);
public sealed record NativeAcquiredResistanceTerm(string DamageTypeId, int Percent,
    IReadOnlyList<string> SavingThrowAdvantageAgainst);

/// <summary>Common acquisition interpretation, not an acquisition owner.
/// Only existing verified recipient bindings may enter this internal read.</summary>
internal static class NativeAcquiredPassiveTraits
{
    internal static string AcquisitionKey(NativeRecipientGrantIdentity identity) =>
        "acquired-trait:" + Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(identity))));

    internal static bool Supports(NativeCatalogSnapshot catalog, string traitId, string recipient) =>
        TryDecode(catalog, traitId, out _, out _, out _, out _, out var darkvision, out var defense) &&
        (recipient == "character" || darkvision is null && defense?.RequiredCharacterLevel is null);

    internal static bool TryDecode(NativeCatalogSnapshot catalog, string traitId,
        out JsonElement effect, out NativeAcquiredMovementTerm? movement,
        out NativeAcquiredLightTerm? light, out NativeAcquiredResistanceTerm? resistance,
        out NativeAcquiredDarkvisionTerm? darkvision, out NativeAcquiredTypedDefenseTerm? typedDefense)
    {
        effect = default;
        movement = null; light = null; resistance = null; darkvision = null; typedDefense = null;
        if (!catalog.TryGetById(traitId, out var definition) ||
            !NativeTraitDefinitionCatalog.IsTrait(definition) ||
            !definition.Definition.TryGetProperty("trait", out effect) ||
            effect.ValueKind != JsonValueKind.Object ||
            effect.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() !=
                effect.EnumerateObject().Count())
            return false;
        if (NativePassiveMovementTrait.TryReadOrdinary(effect, out var speed))
            movement = new(speed.Mode, speed.SpeedFeet);
        else if (NativePassiveLightTrait.TryRead(catalog, effect, out var perception))
            light = new(NativePassiveLightTrait.RuleId, perception.ActualLightLevel, perception.PerceivedLightLevel);
        else if (NativePassiveResistanceTrait.TryReadPoisonResilience(effect, out var defense, out var against))
            resistance = new(defense.DamageTypeId, defense.Percent, against);
        else if (traitId == NativePassiveDarkvisionTrait.TraitId &&
            NativePassiveDarkvisionTrait.TryRead(effect, out var term))
            darkvision = term;
        else if (NativePassiveTypedDefenseTrait.TryRead(traitId, effect, out var typed))
            typedDefense = typed;
        else return false;
        return true;
    }

    internal static bool TryRead(NativeCatalogSnapshot catalog, string recipient, string occurrenceId,
        IReadOnlyList<NativeApplicableRecipientGrant> acquired,
        out IReadOnlyList<NativeAcquiredPassiveTrait> resolved)
    {
        resolved = [];
        if (recipient is not ("character" or "companion") ||
            !NativeCreatureAdvancement.Id(occurrenceId) || acquired.Count > 100)
            return false;
        var result = new List<NativeAcquiredPassiveTrait>();
        var seen = new HashSet<NativeRecipientGrantIdentity>();
        foreach (var grant in acquired)
        {
            if (grant is null || grant.Recipient != recipient ||
                grant.RecipientOccurrenceId != occurrenceId || grant.EffectKind != "trait" ||
                grant.Amount is not null || grant.ExecutorOccurrenceId is not null ||
                grant.ResourceProviderOccurrenceId is not null ||
                grant.Provenance is not { Count: > 0 and <= 100 } ||
                !TryDecode(catalog, grant.EffectId, out var effect, out var movement,
                    out var light, out var resistance, out var darkvision, out var typedDefense) ||
                (recipient != "character" && (darkvision is not null || typedDefense?.RequiredCharacterLevel is not null)))
                return false;
            foreach (var source in grant.Provenance)
            {
                if (source is null || source.EffectKind != "trait" ||
                    source.Recipient != recipient || source.EffectId != grant.EffectId ||
                    source.Repeatable || !seen.Add(source.Identity) ||
                    NativeRecipientFeatureGrants.Read(catalog, source.Identity.Acquisition) is not { } canonical ||
                    !canonical.Grants.Contains(source) || result.Count >= 100)
                    return false;
                result.Add(new(AcquisitionKey(source.Identity), source.EffectId, occurrenceId,
                    source.Identity, effect.Clone(), movement, light, resistance, darkvision, typedDefense));
            }
        }
        resolved = result.AsReadOnly();
        return true;
    }

    internal static bool VerifiedSource(NativeCatalogSnapshot catalog,
        NativeRecipientGrantIdentity acquisition, string traitId, string grantId, string recipient) =>
        grantId == AcquisitionKey(acquisition) &&
        NativeRecipientFeatureGrants.Read(catalog, acquisition.Acquisition) is { } source &&
        source.Grants.Any(g => g.Identity == acquisition && g.Recipient == recipient &&
            g.EffectKind == "trait" && g.EffectId == traitId);

    internal static bool TryReadPersonalDefenses(NativeCatalogSnapshot catalog,
        Guid characterId, long characterRevision, NativeCharacterProjection projection,
        out IReadOnlyList<NativeAcquiredPassiveTrait> possessed)
    {
        possessed = [];
        if (!TryReadPersonal(catalog, characterId, characterRevision, projection, out var grants))
            return false;
        possessed = grants.Where(g => g.Resistance is not null || g.TypedDefense is not null).ToArray();
        return true;
    }

    internal static bool TryReadPersonal(NativeCatalogSnapshot catalog,
        Guid characterId, long characterRevision, NativeCharacterProjection projection,
        out IReadOnlyList<NativeAcquiredPassiveTrait> possessed)
    {
        possessed = [];
        if (characterId == Guid.Empty || characterRevision < 0 ||
            projection is not { Status: "partial" or "resolved" } ||
            projection.RulesetId != catalog.RulesetId || projection.Fingerprint != catalog.Fingerprint)
            return false;
        var grants = projection.AcquiredPassiveTraits ?? [];
        if (grants.Count > 100 || grants.Any(g => g is null ||
            g.RecipientOccurrenceId != characterId.ToString("D") ||
            !NativeAcquiredPassiveTraits.VerifiedSource(catalog, g.Acquisition,
                g.TraitId, g.GrantId, "character")) ||
            grants.Select(g => g.GrantId).Distinct(StringComparer.Ordinal).Count() != grants.Count)
            return false;
        foreach (var grant in grants)
        {
            if (!TryDecode(catalog, grant.TraitId, out var effect, out var movement,
                    out var light, out var resistance, out var darkvision, out var typedDefense) ||
                grant.CompleteEffect.ValueKind != JsonValueKind.Object ||
                !JsonElement.DeepEquals(effect, grant.CompleteEffect) ||
                grant.Movement != movement || grant.Light != light || grant.Darkvision != darkvision ||
                grant.TypedDefense != typedDefense)
                return false;
            if (resistance is null)
            {
                if (grant.Resistance is not null) return false;
            }
            else if (grant.Resistance is not { } term ||
                term.DamageTypeId != resistance.DamageTypeId || term.Percent != resistance.Percent ||
                term.SavingThrowAdvantageAgainst is null ||
                !term.SavingThrowAdvantageAgainst.SequenceEqual(resistance.SavingThrowAdvantageAgainst, StringComparer.Ordinal))
                return false;
        }
        possessed = grants.ToArray();
        return true;
    }

    internal static bool ValidPersonalReadRevisions(Guid characterId, long revision,
        IReadOnlyList<NativeCombatExecutionRevision>? revisions) =>
        revisions is { Count: > 0 and <= 100 } &&
        revisions.All(v => v is not null && NativeCreatureAdvancement.Id(v.Domain) &&
            NativeCreatureAdvancement.Id(v.OwnerId) && v.ExpectedRevision >= 0 &&
            v.CandidateRevision == v.ExpectedRevision) &&
        revisions.Select(v => (v.Domain, v.OwnerId)).Distinct().Count() == revisions.Count &&
        revisions.Any(v => v.Domain == "character" && v.OwnerId == characterId.ToString("D") &&
            v.ExpectedRevision == revision);

    // Same rule reader as Origin and creature perception. This is the effect
    // of an owner-selected applicable grant only, not ordinary sight coverage.
    internal static NativeLightPerception Perceive(IReadOnlyList<NativeAcquiredPassiveTrait> applicable,
        string actualLightLevel)
    {
        var lights = applicable.Select(g => g.Light).OfType<NativeAcquiredLightTerm>().Distinct().ToArray();
        return lights.Length == 1
            ? NativePassiveLightTrait.Perceive(actualLightLevel,
                lights[0].ActualLightLevel, lights[0].PerceivedLightLevel)
            : new("unresolved", null);
    }
}
