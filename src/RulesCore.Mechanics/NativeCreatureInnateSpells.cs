using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Explicit inherent spell access, independent of payment,
/// activity, physical components, scaling and execution authority.</summary>
public sealed record NativeCreatureInnateSpell(string Id, string SpellId,
    string CastingAbility, string Method);

/// <summary>Trusted current projection from the actual individual or complete
/// roster owner, loaded by the existing casting authority. A read projection
/// is not itself a casting grant or an action/payment receipt. The owner
/// verifies its current revision and all dependent acquisition/roster facts
/// and receives those dependencies atomically. Never deserialize from intent.</summary>
public sealed record NativeCreatureCastingBasis(long StateRevision, NativeEffectiveCreatureProjection Creature);

internal static class NativeCreatureInnateSpells
{
    private static NativeCastingMethod? Method(string? method) => method switch
    {
        "component" => NativeCastingMethod.Component,
        "vocal" => NativeCastingMethod.Vocal,
        "inscribed" => NativeCastingMethod.Inscribed,
        "material" => NativeCastingMethod.Material,
        _ => null
    };

    internal static bool Valid(IReadOnlyList<NativeCreatureInnateSpell>? spells) =>
        spells is { Count: <= 100 } && spells.All(s => s is not null &&
            NativeCreatureAdvancement.Id(s.Id) && NativeCreatureAdvancement.Id(s.SpellId) &&
            NativeCreatureStatblockReader.AbilityNames.Contains(s.CastingAbility) &&
            Method(s.Method) is not null) &&
        spells.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() == spells.Count;

    internal static IReadOnlyList<NativeRecipientSpellAccessProjection>? Project(NativeCatalogSnapshot catalog,
        NativeEffectiveCreatureRequest request, IReadOnlyList<NativeCreatureInnateSpell>? spells)
    {
        if (!Valid(spells)) return null;
        var result = new List<NativeRecipientSpellAccessProjection>();
        foreach (var spell in spells!)
        {
            if (NativeSpellCompatibility.Read(catalog, spell.SpellId).Facts is not { } facts ||
                Method(spell.Method) is not { } method) continue;
            var grantId = "innate-spell:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(new[] { request.DefinitionId, request.OccurrenceId, spell.Id }))));
            var scope = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint, grantId,
                request.DefinitionId, request.OccurrenceId, facts.Level, spell.CastingAbility, [spell.SpellId], [method]);
            result.Add(new(scope, NativeSpellAccess.Evaluate(catalog, scope, spell.SpellId), [], spell.Id));
        }
        return result.Count == 0 ? null : result.AsReadOnly();
    }

    internal static bool MatchesCastingBasis(NativeCatalogSnapshot catalog, NativeCastingRequest request,
        NativeSpellGrantScope grant, NativeCreatureCastingBasis? basis)
    {
        var id = request.Identity;
        if (basis is not { Creature: { Status: "partial" } creature } ||
            basis.StateRevision != request.ExpectedRevision || creature.RulesetId != catalog.RulesetId ||
            creature.Fingerprint != catalog.Fingerprint || creature.DefinitionId != grant.SourceId ||
            creature.OccurrenceId != id.CasterId || creature.OccurrenceId != id.OccurrenceId ||
            creature.RecipientSpellAccess is null || grant.SpellIds is null || grant.Methods is null)
            return false;
        var matches = creature.RecipientSpellAccess.Where(s => s.InnateCapabilityId is not null &&
            s.Scope.GrantId == grant.GrantId && s.Scope.SourceId == grant.SourceId &&
            s.Scope.OccurrenceId == grant.OccurrenceId && s.Scope.RulesetId == grant.RulesetId &&
            s.Scope.Fingerprint == grant.Fingerprint && s.Scope.MaximumAccessLevel == grant.MaximumAccessLevel &&
            s.Scope.CastingAbility == grant.CastingAbility && s.Scope.SpellIds.SequenceEqual(grant.SpellIds) &&
            s.Scope.Methods.SequenceEqual(grant.Methods) && s.Access.SpellId == id.SpellId &&
            s.Access.Status == "eligible" && s.Access.CompatibleMethods.Contains(id.Method)).ToArray();
        return matches.Length == 1 && creature.CapabilityFacts?.States.Count(s =>
            s.Kind == NativeCreatureCapabilityKind.InnateSpell &&
            s.TargetId == matches[0].InnateCapabilityId &&
            s.Possession == NativeCreatureCapabilityPossession.Possessed &&
            s.Availability == NativeCreatureCapabilityAvailability.Available) == 1;
    }
}
