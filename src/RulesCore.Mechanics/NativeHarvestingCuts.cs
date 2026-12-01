using RulesCore.Content;

namespace RulesCore.Mechanics;

public enum NativeMonsterCutQuality { Basic, Prime }
public enum NativeHarvestedCharacteristicKind { Movement, Resistance, Immunity, Sense }

// These are effective, independently authenticated source-occurrence facts.
// Null means unavailable; an empty collection is a verified absence. Do not
// interpret source-shaped attack text or inherited type defaults as proof.
public sealed record NativeHarvestedCharacteristic(NativeHarvestedCharacteristicKind Kind,
    string Key, int? Value = null);
public sealed record NativeHarvestingCutFacts(string? ChallengeRating,
    IReadOnlyList<string>? DamageTypes,
    IReadOnlyList<NativeHarvestedCharacteristic>? Characteristics,
    int? HitDieSides = null, int? ConstitutionModifier = null)
{
    public static bool Valid(NativeHarvestingCutFacts? facts) =>
        facts is null || ((facts.ChallengeRating is null || NativeCraftingQuirks.Id(facts.ChallengeRating)) &&
        (facts.HitDieSides is null or 4 or 6 or 8 or 10 or 12 or 20) &&
        (facts.ConstitutionModifier is null or >= -5 and <= 10) &&
        (facts.DamageTypes is null || (facts.DamageTypes.Count <= 64 &&
            facts.DamageTypes.All(NativeCraftingQuirks.Id) &&
            facts.DamageTypes.Distinct(StringComparer.Ordinal).Count() == facts.DamageTypes.Count)) &&
        (facts.Characteristics is null || (facts.Characteristics.Count <= 128 &&
            facts.Characteristics.All(ValidCharacteristic) &&
            facts.Characteristics.Select(x => (x.Kind, x.Key)).Distinct().Count() == facts.Characteristics.Count)));

    public static bool ValidCharacteristic(NativeHarvestedCharacteristic? value) =>
        value is not null && NativeCraftingQuirks.Id(value.Key) && (value.Kind switch
        {
            NativeHarvestedCharacteristicKind.Movement =>
                value.Key is ("walk" or "burrow" or "climb" or "fly" or "swim") && value.Value is > 0,
            NativeHarvestedCharacteristicKind.Resistance or NativeHarvestedCharacteristicKind.Immunity =>
                value.Value is null,
            NativeHarvestedCharacteristicKind.Sense =>
                value.Key == "passive-perception" ? value.Value is >= 0 : value.Value is null or > 0,
            _ => false
        });

    /// <summary>Read the existing preliminary native bestiary projection
    /// for the exact current definition. These are base-definition facts,
    /// not independently authenticated effective occurrence characteristics.
    /// A trusted authority must reconcile occurrence overrides and supply
    /// verified damage, resistance/immunity and sense facts separately.
    /// Never interpret imported attack text or damage tags as proof.</summary>
    public static NativeHarvestingCutFacts? FromNativeDefinition(NativeCatalogSnapshot catalog,
        NativeCraftingReference reference)
    {
        if (!NativeCraftingQuirks.ValidReference(reference) || reference.SourceId != catalog.RulesetId ||
            reference.Revision != catalog.Fingerprint) return null;
        var projected = new NativeCreatureProjector(catalog).Project(reference.DefinitionId);
        if (projected.Status is not ("partial" or "resolved")) return null;
        var movement = new List<NativeHarvestedCharacteristic>();
        foreach (var mode in new[] { "walk", "burrow", "climb", "fly", "swim" })
            if (projected.Values.TryGetValue("movement." + mode, out var value) &&
                value.Status == "resolved" && value.Value is int feet && feet > 0)
                movement.Add(new(NativeHarvestedCharacteristicKind.Movement, mode, feet));
        int? constitution = projected.Values.TryGetValue("ability.constitution.modifier", out var modifier) &&
            modifier.Status == "resolved" && modifier.Value is int bonus ? bonus : null;
        // The existing projection does not expose a normalized effective
        // Hit Die size. Never infer it from creature taxonomy or HP formula.
        return new(projected.ChallengeRating, null, Array.AsReadOnly(movement.ToArray()),
            ConstitutionModifier: constitution);
    }

    internal NativeHarvestingCutFacts Snapshot() => this with {
        DamageTypes = DamageTypes is null ? null : Array.AsReadOnly(DamageTypes.ToArray()),
        Characteristics = Characteristics is null ? null : Array.AsReadOnly(Characteristics.ToArray())
    };
}

/// <summary>Independently verified source occurrence, not a creature-type
/// inference from an inventory name. The pinned definition permits later
/// retrieval of source characteristics without substituting the latest revision.</summary>
public sealed record NativeHarvestingCutSource(NativeCraftingReference CreatureDefinition,
    string CreatureOccurrenceId, IReadOnlyList<string> CreatureTypeIds, string CreatureSize,
    int ProficiencyBonus, DateTimeOffset DiedAt, int? OccupiedSquareSideFeet = null,
    NativeHarvestingCutFacts? Facts = null);
public sealed record NativeHarvestingCutRequest(string RulesetId, string Fingerprint,
    Guid OperationId, string CreatureOccurrenceId, string CharacterId, long CharacterRevision,
    string CheckEventId);
public sealed record NativeHarvestingCutCheck(string EventId, string SkillId, string Ability,
    NativeRollMode Mode, int First, int? Second = null, int AdditionalModifier = 0);
/// <summary>Authority verifies access, exact creature/actor revisions, the
/// permitted cut destination, death and work chronology, the authorized
/// applicable ability, and the exclusive check occurrence and modifiers.
/// Available refers to the exact proposed cut occurrence, not all harvesting
/// rights on the corpse. No blanket exclusion of ordinary harvesting.</summary>
public sealed record NativeHarvestingCutContext(NativeHarvestingCutSource Source,
    NativeCraftingParticipant Actor, NativeCraftingReference CutDefinition, string CutOccurrenceId,
    DateTimeOffset StartedAt, DateTimeOffset CompletedAt, NativeHarvestingCutCheck Check,
    string EvidenceId, bool CutAvailable, bool CheckAvailable, bool OperationAlreadyCommitted);
public interface INativeHarvestingCutAuthority
{
    NativeHarvestingCutContext? Load(NativeHarvestingCutRequest request);
}
public sealed record NativeHarvestingCutReceipt(Guid OperationId, NativeCraftingReference Definition,
    string CutOccurrenceId, NativeHarvestingCutSource Source, string CharacterId, long CharacterRevision,
    DateTimeOffset StartedAt, DateTimeOffset CompletedAt, NativeHarvestingCutCheck Check,
    int Dc, int SelectedDie, int Total, NativeMonsterCutQuality Quality, int Portions, string EvidenceId);
public sealed record NativeHarvestingCutPlan(NativeCraftingPlanStatus Status, string Reason,
    NativeHarvestingCutReceipt? Receipt = null);

/// <summary>Monster-cut preparation belongs to Harvesting. It uses the existing
/// native creature-type Skill mapping, independently verified death/work and
/// check evidence, and does not invoke or replace ordinary assessment/carving.
/// A resolved receipt proposes one cut award, not a durable inventory write.</summary>
public static class NativeHarvestingCuts
{
    public const int PreparationMinutes = 10;
    public const int FreshnessMinutes = 10;

    public static int? BaseDc(int proficiency) =>
        proficiency >= 0 && proficiency <= (int.MaxValue - 8) / 2 ? 8 + 2 * proficiency : null;

    // The provisional size table is exact for ordinary sizes and the
    // Gargantuan square case. Do not invent an irregular-space conversion.
    public static int? Portions(string? size, int? occupiedSquareSideFeet = null) => size?.Trim().ToLowerInvariant() switch
    {
        "tiny" => 0, "small" => 1, "medium" => 2, "large" => 3, "huge" => 4,
        "gargantuan" when occupiedSquareSideFeet is int feet && feet >= 20 && feet % 5 == 0 =>
            5 + (feet - 20) / 5,
        _ => null
    };

    private static bool Id(string? value) => NativeCraftingQuirks.Id(value);
    private static bool Reference(NativeCraftingReference? value) => NativeCraftingQuirks.ValidReference(value);
    private static bool Ability(string? value) => value is "strength" or "dexterity" or "constitution"
        or "intelligence" or "wisdom" or "charisma";
    private static bool SourceValid(NativeHarvestingCutSource? source) => source is not null &&
        Reference(source.CreatureDefinition) && Id(source.CreatureOccurrenceId) &&
        source.CreatureTypeIds is { Count: >= 1 and <= 2 } && source.CreatureTypeIds.All(id => Id(id) && id.StartsWith("creature-type.", StringComparison.Ordinal)) &&
        source.CreatureTypeIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() == source.CreatureTypeIds.Count &&
        BaseDc(source.ProficiencyBonus) is not null && Portions(source.CreatureSize, source.OccupiedSquareSideFeet) is not null &&
        NativeHarvestingCutFacts.Valid(source.Facts);
    private static bool Chronology(NativeHarvestingCutSource source, DateTimeOffset start, DateTimeOffset end) =>
        start >= source.DiedAt && start - source.DiedAt <= TimeSpan.FromMinutes(FreshnessMinutes) &&
        end - start == TimeSpan.FromMinutes(PreparationMinutes);
    private static bool CheckValid(NativeHarvestingCutCheck? check) =>
        check is not null && Id(check.EventId) && Id(check.SkillId) && Ability(check.Ability);
    private static NativeMonsterCutQuality Quality(int total, int dc) =>
        total >= dc ? NativeMonsterCutQuality.Prime : NativeMonsterCutQuality.Basic;

    public static NativeHarvestingCutPlan Resolve(NativeCatalogSnapshot catalog,
        NativeHarvestingCutRequest request, INativeHarvestingCutAuthority authority)
    {
        static NativeHarvestingCutPlan Stop(string reason,
            NativeCraftingPlanStatus status = NativeCraftingPlanStatus.Unresolved) => new(status, reason);
        if (request.RulesetId != catalog.RulesetId || request.Fingerprint != catalog.Fingerprint ||
            request.OperationId == Guid.Empty || !Id(request.CreatureOccurrenceId) || !Id(request.CharacterId) ||
            request.CharacterRevision < 0 || !Id(request.CheckEventId))
            return Stop("cut-request-unresolved");
        var context = authority.Load(request);
        if (context is null || !SourceValid(context.Source) ||
            context.Source.CreatureOccurrenceId != request.CreatureOccurrenceId ||
            context.Actor is not { } actor || actor.CharacterId != request.CharacterId ||
            actor.StateRevision != request.CharacterRevision || !Id(actor.EvidenceId) ||
            actor.Character.RulesetId != request.RulesetId || actor.Character.Fingerprint != request.Fingerprint ||
            NativeWildCookingCatalog.Cut(catalog) is not { } cutDefinition ||
            context.CutDefinition != cutDefinition || !Id(context.CutOccurrenceId) ||
            !Id(context.EvidenceId) || !CheckValid(context.Check) || context.Check.EventId != request.CheckEventId)
            return Stop("cut-authority-unresolved");
        if (context.OperationAlreadyCommitted)
            return Stop("cut-operation-already-committed", NativeCraftingPlanStatus.AlreadyCommitted);
        if (!context.CutAvailable || !context.CheckAvailable)
            return Stop("cut-occurrence-or-check-already-used", NativeCraftingPlanStatus.Ineligible);
        if (!Chronology(context.Source, context.StartedAt, context.CompletedAt))
            return Stop("cut-preparation-window-ineligible", NativeCraftingPlanStatus.Ineligible);

        // Validate explicit effective classifications in the existing taxonomy.
        // Only adapt the existing Harvesting table's legacy short keys here;
        // neither Harvesting nor Cooking owns a second classification system.
        if (context.Source.CreatureTypeIds.Any(id =>
            !catalog.TryGetById(id, out var type) || type?.Category != "creatureType"))
            return Stop("cut-creature-type-unresolved");
        NativeHarvestingCatalog harvesting;
        try { harvesting = new NativeHarvestingResolver(catalog).GetCatalog(request.Fingerprint); }
        catch (InvalidOperationException) { return Stop("cut-harvesting-catalog-unresolved"); }
        var allowed = context.Source.CreatureTypeIds.Select(type => harvesting.CreatureTypes.SingleOrDefault(t =>
            string.Equals("creature-type." + t.Key, type, StringComparison.Ordinal))).ToArray();
        if (allowed.Any(t => t is null)) return Stop("cut-creature-type-unresolved");
        if (!allowed.Any(t => t!.SkillKey == context.Check.SkillId))
            return Stop("cut-skill-ineligible", NativeCraftingPlanStatus.Ineligible);

        var check = NativeHarvestingSkillChecks.Resolve(catalog, actor, context.Check.SkillId,
            context.Check.Ability, context.Check.Mode, context.Check.First, context.Check.Second,
            context.Check.AdditionalModifier);
        if (check is null) return Stop("cut-check-unresolved");
        var dc = BaseDc(context.Source.ProficiencyBonus)!.Value;
        var portions = Portions(context.Source.CreatureSize, context.Source.OccupiedSquareSideFeet)!.Value;
        var source = context.Source with {
            CreatureTypeIds = Array.AsReadOnly(context.Source.CreatureTypeIds.ToArray()),
            Facts = context.Source.Facts?.Snapshot()
        };
        var receipt = new NativeHarvestingCutReceipt(request.OperationId, context.CutDefinition,
            context.CutOccurrenceId, source, actor.CharacterId, actor.StateRevision, context.StartedAt,
            context.CompletedAt, context.Check, dc, check.Value.SelectedDie, check.Value.Total,
            Quality(check.Value.Total, dc), portions, context.EvidenceId);
        return new(NativeCraftingPlanStatus.Resolved, "cut-prepared", receipt);
    }

    // Structural validation of a saved, independently authenticated receipt.
    // Does not authenticate it, re-project the historical actor, or commit it.
    public static bool Valid(NativeHarvestingCutReceipt? receipt)
    {
        if (receipt is null || receipt.OperationId == Guid.Empty || !Reference(receipt.Definition) ||
            !Id(receipt.CutOccurrenceId) || !SourceValid(receipt.Source) || !Id(receipt.CharacterId) ||
            receipt.CharacterRevision < 0 || !Id(receipt.EvidenceId) || !CheckValid(receipt.Check) ||
            !Chronology(receipt.Source, receipt.StartedAt, receipt.CompletedAt) ||
            receipt.Dc != BaseDc(receipt.Source.ProficiencyBonus) ||
            receipt.Portions != Portions(receipt.Source.CreatureSize, receipt.Source.OccupiedSquareSideFeet) ||
            receipt.Quality != Quality(receipt.Total, receipt.Dc)) return false;
        var die = NativeRolls.Resolve(receipt.Check.Mode, receipt.Check.First, receipt.Check.Second);
        return die.Status == "resolved" && die.Selected == receipt.SelectedDie;
    }
}

// Shared narrow Skill check arithmetic for Harvesting cut preparation and
// Wild Cooking. Applicable ability and additional modifier are independently
// authorized; no automatic bonus from equipment or other participants.
internal static class NativeHarvestingSkillChecks
{
    internal static (int SelectedDie, int Total)? Resolve(NativeCatalogSnapshot catalog,
        NativeCraftingParticipant actor, string skillId, string ability, NativeRollMode mode,
        int first, int? second, int additionalModifier)
    {
        if (!catalog.TryGetById(skillId, out var definition) || definition?.Category != "skill" ||
            definition.Definition.TryGetProperty("childSkills", out _) || actor.Character.Skills is null ||
            ability is not ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma"))
            return null;
        var skills = new Dictionary<string, NativeSkillTraining>(actor.Character.Skills, StringComparer.Ordinal);
        skills[skillId] = (skills.GetValueOrDefault(skillId) ?? new()) with { Ability = ability };
        var projection = new NativeCharacterProjector(catalog).Project(actor.Character with {
            Skills = skills, IncludeProvisionalAbilityValues = false, IncludeManualConditionBaselines = false
        });
        if (projection.Status == "invalid" || projection.AbilityImprovementChoices?.Any(c => c.Status != "resolved") == true ||
            !projection.Values.TryGetValue(skillId + ".total", out var modifier) ||
            modifier.Status != "resolved" || modifier.Value is not int bonus) return null;
        var die = NativeRolls.Resolve(mode, first, second);
        if (die.Status != "resolved" || die.Selected is not int selected) return null;
        var total = (long)selected + bonus + additionalModifier;
        return total is >= int.MinValue and <= int.MaxValue ? (selected, (int)total) : null;
    }
}
