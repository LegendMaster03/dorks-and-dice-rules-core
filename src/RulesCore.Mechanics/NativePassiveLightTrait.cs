using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Light perception only, not a range, visibility or detection result.</summary>
public sealed record NativeLightPerception(string Status, string? PerceivedLightLevel);

public sealed record NativeCreaturePassiveLightContribution(string GrantId,
    string TraitId, string SourceDefinitionId, string RecipientOccurrenceId,
    string RuleId, string ActualLightLevel, string PerceivedLightLevel, JsonElement CompleteEffect,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeRecipientGrantIdentity? Acquisition = null);

/// <summary>One actual current light observation, not a visibility or
/// detection query. Character and observation identity are owner verified.</summary>
public sealed record NativePersonalLightScope(Guid CharacterId, long CharacterRevision,
    string RulesetId, string Fingerprint, string ObservationId, string ActualLightLevel);

/// <summary>The existing character/scene owner restores complete applicable
/// acquired and other canonical Low-Light Vision occurrences (Origin,
/// equipment, form or effects). Empty means verified absence. The owner
/// verifies current ordinary light perception applicability, actual light,
/// source occurrences and dependency revisions. No new grant or persistence.</summary>
public sealed record NativeEquipmentLowLightContribution(string RulesetId, string Fingerprint,
    string HoldingId, long HoldingRevision, IReadOnlyList<NativeTraitGrantRoute> ApplicableRoutes);

public sealed record NativePersonalLightEvidence(NativePersonalLightScope Scope,
    NativeCharacterProjection Projection, IReadOnlyList<string> ApplicableAcquiredGrantIds,
    IReadOnlyList<string> OtherApplicableLowLightGrantIds, bool OrdinaryLightPerceptionApplicable,
    IReadOnlyList<NativeCombatExecutionRevision> ReadRevisions,
    IReadOnlyList<NativeEquipmentLowLightContribution>? EquipmentLowLight = null);

public interface INativePersonalLightReadAuthority
{
    NativePersonalLightEvidence? Load(NativePersonalLightScope scope);
}

/// <summary>Read-only light mapping with the applicable source occurrences
/// and read dependencies. Revalidate before using it in another operation.</summary>
public sealed record NativePersonalLightResult(string Status, string? PerceivedLightLevel = null,
    IReadOnlyList<string>? ApplicableAcquiredGrantIds = null,
    IReadOnlyList<string>? OtherApplicableLowLightGrantIds = null,
    IReadOnlyList<NativeCombatExecutionRevision>? ReadRevisions = null,
    IReadOnlyList<NativeEquipmentLowLightContribution>? EquipmentLowLight = null);

internal sealed record NativePassiveLightComponent(string ActualLightLevel, string PerceivedLightLevel);

internal static class NativePassiveLightTrait
{
    internal const string RuleId = "rule.low-light-vision";
    internal const string SenseId = "sense.low-light-vision";

    internal static bool IsLowLightRule(JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Object } json &&
        json.TryGetProperty("id", out var name) &&
        name.ValueKind == JsonValueKind.String && name.GetString() == "low-light-vision" &&
        json.TryGetProperty("rule", out var reference) &&
        reference.ValueKind == JsonValueKind.String && reference.GetString() == RuleId;

    internal static bool TryRead(NativeCatalogSnapshot catalog, JsonElement value,
        [NotNullWhen(true)] out NativePassiveLightComponent? light,
        string expectedId = "low-light-vision")
    {
        light = null;
        if (!NativeTraitDefinitionCatalog.IsLowLightPayload(value, expectedId) ||
            !catalog.TryGetById(RuleId, out var rule) || rule?.Category != "rule" ||
            !rule.Definition.TryGetProperty("effects", out var effects) ||
            effects.ValueKind != JsonValueKind.Array || effects.GetArrayLength() != 1)
            return false;
        var effect = effects[0];
        if (effect.ValueKind != JsonValueKind.Object || effect.EnumerateObject().Count() != 2 ||
            !effect.TryGetProperty("actualLightLevel", out var start) ||
            !effect.TryGetProperty("perceivedLightLevel", out var end) ||
            start.ValueKind != JsonValueKind.String || end.ValueKind != JsonValueKind.String ||
            start.GetString() != "dim" || end.GetString() != "bright")
            return false;
        light = new(start.GetString()!, end.GetString()!);
        return true;
    }

    internal static NativePersonalLightResult PerceivePersonal(NativeCatalogSnapshot catalog,
        NativePersonalLightScope scope, INativePersonalLightReadAuthority authority)
    {
        if (scope is null || scope.CharacterId == Guid.Empty || scope.CharacterRevision < 0 ||
            scope.RulesetId != catalog.RulesetId || scope.Fingerprint != catalog.Fingerprint ||
            !NativeCreatureAdvancement.Id(scope.ObservationId) ||
            scope.ActualLightLevel is not ("bright" or "dim" or "darkness") ||
            authority.Load(scope) is not { } evidence || evidence.Scope != scope ||
            !NativeAcquiredPassiveTraits.TryReadPersonal(catalog, scope.CharacterId,
                scope.CharacterRevision, evidence.Projection, out var possessed) ||
            !NativeAcquiredPassiveTraits.ValidPersonalReadRevisions(scope.CharacterId,
                scope.CharacterRevision, evidence.ReadRevisions) ||
            evidence.ApplicableAcquiredGrantIds is not { Count: <= 100 } acquired ||
            evidence.OtherApplicableLowLightGrantIds is not { Count: <= 100 } other ||
            acquired.Distinct(StringComparer.Ordinal).Count() != acquired.Count ||
            other.Any(id => !NativeCreatureAdvancement.Id(id)) ||
            other.Distinct(StringComparer.Ordinal).Count() != other.Count ||
            acquired.Any(id => !possessed.Any(g => g.GrantId == id && g.Light is not null)) ||
            other.Any(id => possessed.Any(g => g.GrantId == id)))
            return new("unresolved");

        var equipment = evidence.EquipmentLowLight ?? [];
        if (equipment.Count > 100 || equipment.Any(e => e is null ||
            e.RulesetId != catalog.RulesetId || e.Fingerprint != catalog.Fingerprint ||
            !NativeCreatureAdvancement.Id(e.HoldingId) || e.HoldingRevision < 0 ||
            e.ApplicableRoutes is not { Count: > 0 and <= 100 } ||
            e.ApplicableRoutes.Any(route => route is null || route.Status != "available" ||
                !NativeCreatureAdvancement.Id(route.SourceId) ||
                !NativeCreatureAdvancement.Id(route.OccurrenceId) ||
                !NativeCreatureAdvancement.Id(route.RootTraitId) ||
                route.RequiredTrainingLevel < 0 || route.RequiredFactIds is null ||
                route.RequiredFactIds.Any(id => !NativeCreatureAdvancement.Id(id))) ||
            !evidence.ReadRevisions.Any(v => v.Domain == "equipment-holding" &&
                v.OwnerId == e.HoldingId && v.ExpectedRevision == e.HoldingRevision)) ||
            equipment.Select(e => e.HoldingId).Distinct(StringComparer.Ordinal).Count() != equipment.Count)
            return new("unresolved");

        if (!evidence.OrdinaryLightPerceptionApplicable)
            return new("unavailable", ReadRevisions: evidence.ReadRevisions.ToArray());

        // All supported occurrences implement the same exact bounded rule.
        // Even an independently owned Origin contribution must use the
        // current canonical definition, not an arbitrary light transform.
        NativePassiveLightComponent? mapping = null;
        if (acquired.Count != 0 || other.Count != 0 || equipment.Count != 0)
        {
            if (!catalog.TryGetById("trait.low-light-vision", out var definition) ||
                !NativeTraitDefinitionCatalog.TryReadFlatMechanicalPayload(definition, out var effect) ||
                !TryRead(catalog, effect, out mapping, "trait.low-light-vision"))
                return new("unresolved");
        }
        var perceived = Perceive(scope.ActualLightLevel, mapping?.ActualLightLevel,
            mapping?.PerceivedLightLevel);
        return new(perceived.Status, perceived.PerceivedLightLevel, acquired.ToArray(),
            other.ToArray(), evidence.ReadRevisions.ToArray(), equipment.ToArray());
    }

    // Also used with the already owner-loaded, gated effective projection.
    // Retained possession alone is not permission to apply the light mapping.
    internal static NativeLightPerception PerceiveCreature(
        NativeEffectiveCreatureProjection creature, string actualLightLevel)
    {
        if (creature.Status != "partial" ||
            creature.PassiveLightTraits is not { Count: > 0 } traits ||
            creature.CapabilityFacts?.States.SingleOrDefault(s =>
                s.Kind == NativeCreatureCapabilityKind.Sense && s.TargetId == SenseId)?.Availability !=
                NativeCreatureCapabilityAvailability.Available)
            return new("unresolved", null);
        return Perceive(actualLightLevel, traits[0].ActualLightLevel, traits[0].PerceivedLightLevel);
    }

    internal static NativeLightPerception Perceive(string actualLightLevel,
        string? affectedLightLevel, string? perceivedLightLevel)
    {
        if (actualLightLevel is not ("bright" or "dim" or "darkness"))
            return new("unresolved", null);
        return new("resolved", actualLightLevel == affectedLightLevel
            ? perceivedLightLevel : actualLightLevel);
    }
}
