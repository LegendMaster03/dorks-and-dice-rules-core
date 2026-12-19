using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Identity of the earned feature within the owning character's progression.
/// The owning character is the scope of the verified projection, not the recipient.</summary>
public sealed record NativeFeatureAcquisitionIdentity(string FeatureId, string SourceId,
    string? ClassOccurrenceId, int AcquisitionLevel, string? DecisionId = null,
    int? DecisionAcquisitionLevel = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeNonClassAcquisitionIdentity? NonClass = null);

// An independently earned source occurrence from its existing owner, not a
// substitute class track. AcquisitionLevel is zero when there is no class
// level. AcceptedRevision pins the prior receipt order for a bounded feat chain.
public sealed record NativeNonClassAcquisitionIdentity(string Kind, string OccurrenceId, long AcceptedRevision,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? AbilityAllocation = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? TrainingAllocation = null);

public sealed record NativeRecipientGrantIdentity(NativeFeatureAcquisitionIdentity Acquisition, string GrantId);

/// <summary>Catalog-authored contribution. Role selectors are explicit; application never
/// implies activity authorization. EligibilityKey is interpreted by the relationship owner.</summary>
public sealed record NativeRecipientGrantOccurrence(NativeRecipientGrantIdentity Identity,
    string Recipient, string EffectKind, string EffectId, int? Amount,
    string Persistence, bool Repeatable, string? EligibilityKey,
    string? Executor, string? ResourceProvider,
    string? Recovery = null, int? DieFaces = null, int? BaseHitPointGain = null,
    string? CastingAbility = null, NativeCastingMethod? CastingMethod = null);

/// <summary>Read-only ownership and candidate mechanical contributions, not an execution receipt.</summary>
public sealed record NativeRecipientFeatureAcquisition(NativeFeatureAcquisitionIdentity Identity,
    string Name, IReadOnlyList<NativeRecipientGrantOccurrence> Grants,
    NativeCompanionInvocationDefinition? CompanionInvocation = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? CreatureAdvancementIds = null);

/// <summary>Owner-scoped restored class-acquisition evidence from the existing
/// delegated class-decision receiving boundary. Not a public grant request.</summary>
public sealed record NativeVerifiedRecipientAcquisitionProjection(Guid CharacterId, long CharacterRevision,
    string RulesetId, string Fingerprint, string? ClassId, string? ClassOccurrenceId, int ClassLevel,
    IReadOnlyList<NativeRecipientFeatureAcquisition> Acquisitions,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    NativeNonClassAcquisitionIdentity? NonClass = null);

/// <summary>Supplied by the verified relationship/character binding, never by the public
/// projection request. One evaluation per grant and concrete recipient, including negative
/// or unresolved eligibility. Occurrence identifiers are individual identities.</summary>
internal sealed record NativeRecipientGrantBinding(NativeRecipientGrantIdentity Identity,
    string RecipientOccurrenceId, string Eligibility, bool Available,
    string? ExecutorOccurrenceId = null, string? ResourceProviderOccurrenceId = null);

public sealed record NativeRecipientGrantApplicability(NativeRecipientGrantOccurrence Grant,
    string Status, string? RecipientOccurrenceId = null);

/// <summary>One mechanical contribution with every applicable acquisition retained.
/// The owning subsystem decides statistical composition of distinct contributions.</summary>
public sealed record NativeApplicableRecipientGrant(string Recipient, string RecipientOccurrenceId,
    string EffectKind, string EffectId, int? Amount, string? ExecutorOccurrenceId,
    string? ResourceProviderOccurrenceId, IReadOnlyList<NativeRecipientGrantOccurrence> Provenance,
    string? Recovery = null, int? DieFaces = null, int? BaseHitPointGain = null,
    string? CastingAbility = null, NativeCastingMethod? CastingMethod = null)
{
    // For additive typed training input, use an unambiguous stable occurrence key.
    // Non-repeatable effects share a key across sources; repeatable effects include
    // acquisition identity. This is a projection key, not persistent creature state.
    public string OccurrenceKey
    {
        get
        {
            var identity = new
            {
                Recipient, RecipientOccurrenceId, EffectKind, EffectId, Amount,
                ExecutorOccurrenceId, ResourceProviderOccurrenceId,
                Repeat = Provenance.Count == 1 && Provenance[0].Repeatable ? Provenance[0].Identity : null
            };
            // Preserve all previously issued occurrence keys.
            var serialized = Recovery is null && DieFaces is null && BaseHitPointGain is null &&
                CastingAbility is null && CastingMethod is null
                ? JsonSerializer.Serialize(identity)
                : JsonSerializer.Serialize(new { identity, Recovery, DieFaces, BaseHitPointGain, CastingAbility, CastingMethod });
            return "recipient-grant:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serialized)));
        }
    }

    internal NativeCharacterSkillModifierGrant? SkillModifier() =>
        EffectKind == "skill-modifier" && Amount is int amount
            ? new(EffectId, OccurrenceKey, EffectId, amount) : null;

    internal NativeCharacterSkillProficiencyGrant? SkillProficiency() =>
        EffectKind == "skill-proficiency" ? new(EffectId, OccurrenceKey, EffectId) : null;

    internal NativeCompetencyTrainingGrant? CompetencyTraining() =>
        EffectKind == "competency-ranks" && Amount is int amount
            ? new(EffectId, OccurrenceKey, EffectId, amount) : null;

    // One independently applicable statistic layer per occurrence preserves
    // overlap evidence for the common arithmetic. Do not pre-collapse
    // conflicting replacements into a single map entry.
    internal NativeCreatureStatisticInputs? Statistics() =>
        Amount is not int amount ? null : EffectKind switch
        {
            "ability-addition" => new(AbilityAdditions: new Dictionary<string, int> { [EffectId] = amount },
                SourceOccurrenceKeys: [OccurrenceKey]),
            "ability-minimum" => new(AbilityMinimums: new Dictionary<string, int> { [EffectId] = amount },
                SourceOccurrenceKeys: [OccurrenceKey]),
            "ability-derived" => new(DerivedAbilityScores: new Dictionary<string, int> { [EffectId] = amount },
                SourceOccurrenceKeys: [OccurrenceKey]),
            "maximum-hp-addition" => new(AdditionalHitPoints: amount, SourceOccurrenceKeys: [OccurrenceKey]),
            "defense-contribution" => new(DefenseContributions: new Dictionary<string, int> { [EffectId] = amount },
                SourceOccurrenceKeys: [OccurrenceKey]),
            "movement-speed" => new(MovementSpeeds: new Dictionary<string, int> { [EffectId] = amount },
                SourceOccurrenceKeys: [OccurrenceKey]),
            "resource-entitlement" when Recovery is not null => new(Resources: [new(EffectId, amount, null, Recovery)],
                SourceOccurrenceKeys: [OccurrenceKey]),
            "hit-die-pool" when DieFaces is int faces && BaseHitPointGain is int gain =>
                new(AdditionalHitDice: [new(OccurrenceKey, OccurrenceKey, faces,
                    Enumerable.Repeat(gain, amount).ToArray())], SourceOccurrenceKeys: [OccurrenceKey]),
            _ => null
        };
}

/// <summary>One resolved spell-access entitlement with its exact permissible
/// granting sources. Identical nonrepeatable benefits share a GrantId;
/// choosing a source does not create another spell or payment allowance.
/// This read-only projection cannot authorize casting.</summary>
public sealed record NativeRecipientSpellAccessProjection(NativeSpellGrantScope Scope,
    NativeSpellAccessResult Access, IReadOnlyList<NativeRecipientGrantIdentity> Provenance,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? InnateCapabilityId = null);

public sealed record NativeRecipientGrantResolution(
    IReadOnlyList<NativeRecipientGrantApplicability> Applicability,
    IReadOnlyList<NativeApplicableRecipientGrant> Contributions)
{
    internal IReadOnlyList<NativeRecipientSpellAccessProjection>? SpellAccess(NativeCatalogSnapshot catalog,
        string recipient, string occurrenceId)
    {
        var projected = new List<NativeRecipientSpellAccessProjection>();
        foreach (var g in Contributions.Where(g => g.Recipient == recipient && g.RecipientOccurrenceId == occurrenceId &&
                     g.EffectKind == "spell-access" && g.ExecutorOccurrenceId == occurrenceId &&
                     g.ResourceProviderOccurrenceId == occurrenceId))
        {
            if (g.CastingAbility is not { } ability || g.CastingMethod is not { } method ||
                NativeSpellCompatibility.Read(catalog, g.EffectId).Facts is not { } facts)
                continue;
            // Each actual granting feature is a possible source of the same
            // entitlement. Never silently choose a primary invocation.
            foreach (var source in g.Provenance.GroupBy(p => p.Identity.Acquisition.FeatureId, StringComparer.Ordinal))
            {
                var scope = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint, g.OccurrenceKey,
                    source.Key, occurrenceId, facts.Level, ability, [g.EffectId], [method]);
                var access = NativeSpellAccess.Evaluate(catalog, scope, g.EffectId);
                projected.Add(new(scope, access, source.Select(p => p.Identity).ToArray()));
            }
        }
        return projected.Count == 0 ? null : projected.AsReadOnly();
    }
}

/// <summary>Shared acquisition reader and recipient binding boundary. It does not
/// advance a creature, calculate statistics, own relationship state, or authorize execution.</summary>
internal static class NativeRecipientFeatureGrants
{
    internal const string Declaration = "recipientGrants";

    internal static bool HasDeclaration(JsonElement definition) =>
        definition.ValueKind == JsonValueKind.Object &&
        (definition.TryGetProperty(Declaration, out _) || definition.TryGetProperty("companionInvocation", out _) ||
            definition.TryGetProperty("creatureAdvancementIds", out _) || definition.TryGetProperty("abilityIncreaseOptions", out _) ||
            definition.TryGetProperty("trainingChoiceCount", out _));

    private static string? Text(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) &&
        item.ValueKind == JsonValueKind.String ? item.GetString() : null;

    private static bool Key(string? value) => value is { Length: > 0 and <= 160 } &&
        !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Any(char.IsControl);

    // Only this bounded source-neutral feat declaration is supported. This
    // reads prerequisite identities, not a feat-selection or progression rule.
    internal static IReadOnlyList<string>? RequiredFeats(JsonElement definition)
    {
        if (!definition.TryGetProperty("prerequisiteFeatIds", out var required)) return [];
        if (required.ValueKind != JsonValueKind.Array || required.GetArrayLength() > 32) return null;
        var ids = required.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : null).ToArray();
        return ids.All(Key) && ids.Distinct(StringComparer.Ordinal).Count() == ids.Length
            ? ids.Select(id => id!).ToArray() : null;
    }

    private static bool Ability(string key) =>
        key is "strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma";

    internal static bool True(JsonElement d, string property) =>
        d.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    internal static bool RepeatableFeat(NativeCatalogSnapshot catalog, string featId) =>
        catalog.TryGetById(featId, out var feat) && feat?.Category == "feat" &&
        True(feat.Definition, "repeatableFeat");

    internal static IReadOnlyDictionary<string, int>? RequiredAbilityScores(JsonElement d)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (!d.TryGetProperty("prerequisiteAbilityScores", out var scores)) return result;
        if (scores.ValueKind != JsonValueKind.Object) return null;
        foreach (var score in scores.EnumerateObject())
        {
            if (!Ability(score.Name) || score.Value.ValueKind != JsonValueKind.Number ||
                !score.Value.TryGetInt32(out var minimum) || minimum is < 1 or > 1000 ||
                !result.TryAdd(score.Name, minimum)) return null;
        }
        return result;
    }

    private static IReadOnlyList<NativeRecipientGrantOccurrence>? AbilityAllocation(
        JsonElement d, NativeFeatureAcquisitionIdentity identity)
    {
        var selection = identity.NonClass?.AbilityAllocation;
        if (!d.TryGetProperty("abilityIncreaseOptions", out var options))
            return selection is null ? [] : null;
        if (!True(d, "generalFeat") || !True(d, "repeatableFeat") ||
            options.ValueKind != JsonValueKind.Array || options.GetArrayLength() is < 1 or > 10 ||
            selection is not { Length: > 0 and <= 80 }) return null;
        var abilities = selection.Split(',');
        if (abilities.Length != 2 || abilities.Any(a => !Ability(a))) return null;
        var allocation = abilities.GroupBy(a => a, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        var distribution = allocation.Select(g => g.Count()).ToArray();
        if (!options.EnumerateArray().Any(o => o.ValueKind == JsonValueKind.Array &&
                o.GetArrayLength() == distribution.Length && o.EnumerateArray().Zip(distribution)
                    .All(p => p.First.ValueKind == JsonValueKind.Number &&
                        p.First.TryGetInt32(out var value) && value == p.Second)))
            return null;
        return allocation.Select(g => new NativeRecipientGrantOccurrence(
            new(identity, "ability-score:" + g.Key), "character", "ability-addition", g.Key,
            g.Count(), "entitlement", true, null, null, null)).ToArray();
    }

    public static bool IsGeneralFeatTrainingOption(NativeCatalogSnapshot catalog, string id) =>
        catalog.TryGetById(id, out var entry) && entry is not null &&
        (entry.Category == "competency" || NativeSkillProficiencyContribution.IsEligibleLeaf(catalog, id));

    internal static IReadOnlyList<NativeRecipientGrantOccurrence>? TrainingAllocation(
        NativeCatalogSnapshot catalog, JsonElement d, NativeFeatureAcquisitionIdentity identity)
    {
        var selection = identity.NonClass?.TrainingAllocation;
        if (!d.TryGetProperty("trainingChoiceCount", out var quantity)) return selection is null ? [] : null;
        if (!True(d, "generalFeat") || !True(d, "repeatableFeat") ||
            quantity.ValueKind != JsonValueKind.Number || !quantity.TryGetInt32(out var count) || count != 3 ||
            selection is not { Length: > 0 and <= 482 }) return null;
        var ids = selection.Split(',');
        if (ids.Length != count || ids.Any(id => !Key(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != count) return null;
        var grants = new List<NativeRecipientGrantOccurrence>();
        foreach (var id in ids.OrderBy(id => id, StringComparer.Ordinal))
        {
            if (!IsGeneralFeatTrainingOption(catalog, id)
                || !catalog.TryGetById(id, out var entry) || entry is null) return null;
            bool competency = entry.Category == "competency";
            grants.Add(new(new(identity, "training:" + grants.Count), "character",
                competency ? "competency-ranks" : "skill-proficiency", id, competency ? 1 : null,
                "entitlement", competency, null, null, null));
        }
        return grants;
    }

    // The initial opt-in format is exclusive of legacy personal mechanics.
    // Reject rather than accidentally route one feature down both grant paths.
    internal static NativeRecipientFeatureAcquisition? Read(NativeCatalogSnapshot catalog,
        NativeFeatureAcquisitionIdentity identity)
    {
        if (!catalog.TryGetById(identity.FeatureId, out var feature) || feature is null || !Key(identity.SourceId))
            return null;
        bool feat = identity.NonClass is not null;
        if (feat
            ? feature.Category != "feat" || identity.SourceId != identity.FeatureId ||
              identity.ClassOccurrenceId is not null || identity.AcquisitionLevel != 0 ||
              identity.DecisionId is not null || identity.DecisionAcquisitionLevel is not null ||
              identity.NonClass is not { Kind: "feat", AcceptedRevision: >= 0 } source || !Key(source.OccurrenceId)
            : feature.Category is not ("classFeature" or "subclassFeature" or "artistic-specialization-feature") ||
              !Key(identity.ClassOccurrenceId) || identity.AcquisitionLevel is < 1 or > 1000)
            return null;
        var d = feature.Definition;
        if (feat ? RequiredFeats(d) is null || RequiredAbilityScores(d) is null || d.TryGetProperty("parentClass", out _) ||
                d.TryGetProperty("classLevel", out _) || d.TryGetProperty("parentSubclass", out _) ||
                d.TryGetProperty("parentSpecialization", out _) || d.TryGetProperty("minimumBardLevel", out _) :
                (d.TryGetProperty("prerequisiteFeatIds", out _) ||
                 d.TryGetProperty("prerequisiteAbilityScores", out _) || d.TryGetProperty("abilityIncreaseOptions", out _) ||
                 d.TryGetProperty("generalFeat", out _) || d.TryGetProperty("repeatableFeat", out _) ||
                 d.TryGetProperty("trainingChoiceCount", out _)))
            return null;
        if (!HasDeclaration(d) || d.EnumerateObject().Any(p => p.Name is not
            ("id" or "name" or "kind" or "source" or "description" or "parentClass" or "classLevel" or
             "parentSubclass" or "parentSpecialization" or "minimumBardLevel" or "definition" or
             "baselineStatus" or "rulesStatus" or Declaration or "companionInvocation" or "prerequisiteFeatIds" or
             "creatureAdvancementIds" or "prerequisiteAbilityScores" or "generalFeat" or "repeatableFeat" or "abilityIncreaseOptions" or "combatFeat" or "mechanicsMode" or "trainingChoiceCount")) ||
            (d.TryGetProperty("definition", out var body) &&
                (body.ValueKind != JsonValueKind.Object ||
                 body.EnumerateObject().Any(p => p.Name is not ("description" or "name")))) ||
            (d.TryGetProperty("parentClass", out _) && Text(d, "parentClass") != identity.SourceId) ||
            (d.TryGetProperty("classLevel", out var level) &&
                (level.ValueKind != JsonValueKind.Number || !level.TryGetInt32(out var n) || n != identity.AcquisitionLevel)))
            return null;
        NativeCompanionInvocationDefinition? invocation = null;
        if (d.TryGetProperty("companionInvocation", out var invocationElement) &&
            (invocation = NativeCompanionInvocationDefinition.Read(invocationElement)) is null) return null;
        IReadOnlyList<string>? advancementIds = null;
        if (d.TryGetProperty("creatureAdvancementIds", out var advancement))
        {
            if (advancement.ValueKind != JsonValueKind.Array || advancement.GetArrayLength() is < 1 or > 32)
                return null;
            var ids = advancement.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String ? v.GetString() : null).ToArray();
            if (ids.Any(id => !Key(id) || !catalog.TryGetById(id!, out var target) ||
                    target?.Category != "creature-advancement") ||
                ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
                return null;
            advancementIds = ids.Select(id => id!).ToArray();
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var grants = new List<NativeRecipientGrantOccurrence>();
        if (feat)
        {
            if (AbilityAllocation(d, identity) is not { } allocation) return null;
            grants.AddRange(allocation);
            foreach (var grant in allocation) seen.Add(grant.Identity.GrantId);
            if (TrainingAllocation(catalog, d, identity) is not { } training) return null;
            grants.AddRange(training);
            foreach (var grant in training) if (!seen.Add(grant.Identity.GrantId)) return null;
        }
        if (!d.TryGetProperty(Declaration, out var entries))
            return invocation is null && advancementIds is null && grants.Count == 0 ? null :
                new(identity, feature.Name, grants.ToArray(), invocation, advancementIds);
        if (entries.ValueKind != JsonValueKind.Array || entries.GetArrayLength() is < 1 or > 32) return null;
        foreach (var g in entries.EnumerateArray())
        {
            if (g.ValueKind != JsonValueKind.Object ||
                g.EnumerateObject().Any(p => p.Name is not ("id" or "recipient" or "effectKind" or "effectId" or
                    "amount" or "persistence" or "repeatable" or "eligibilityKey" or "executor" or "resourceProvider" or
                    "recovery" or "dieFaces" or "baseHitPointGain" or "castingAbility" or "castingMethod")) ||
                g.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != g.EnumerateObject().Count() ||
                Text(g, "id") is not string id || !Key(id) || !seen.Add(id) ||
                Text(g, "recipient") is not ("character" or "companion" or "relationship") ||
                Text(g, "effectId") is not string effectId || !Key(effectId) ||
                Text(g, "effectKind") is not string kind ||
                Text(g, "persistence") is not ("entitlement" or "relationship-dependent" or "creature-permanent" or "learned" or "temporary") ||
                !g.TryGetProperty("repeatable", out var repeatable) ||
                repeatable.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return null;
            var recipient = Text(g, "recipient")!;
            var persistence = Text(g, "persistence")!;
            var eligibility = Text(g, "eligibilityKey");
            var executor = Text(g, "executor");
            var provider = Text(g, "resourceProvider");
            if ((g.TryGetProperty("eligibilityKey", out _) && !Key(eligibility)) ||
                (recipient != "character" && eligibility is null) ||
                (g.TryGetProperty("executor", out _) && executor is not ("character" or "companion")) ||
                (g.TryGetProperty("resourceProvider", out _) && provider is not ("character" or "companion" or "relationship")))
                return null;
            int? amount = null;
            if (g.TryGetProperty("amount", out var a))
            {
                if (a.ValueKind != JsonValueKind.Number || !a.TryGetInt32(out var value) ||
                    (kind == "ability-addition" ? value is < -1000 or > 1000 || value == 0 :
                        kind is "ability-minimum" or "ability-derived" ? value is < 0 or > 1000 :
                        kind is "movement-speed" or "resource-entitlement" ? value is < 0 or > 1_000_000 :
                        kind is "maximum-hp-addition" or "defense-contribution" ? value is < -1_000_000 or > 1_000_000 || value == 0 :
                        value is < 1 or > 1_000_000))
                    return null;
                amount = value;
            }
            string? recovery = Text(g, "recovery");
            int? faces = null, baseGain = null;
            string? castingAbility = Text(g, "castingAbility");
            NativeCastingMethod? castingMethod = null;
            if (g.TryGetProperty("recovery", out _) && kind != "resource-entitlement" ||
                (g.TryGetProperty("dieFaces", out _) || g.TryGetProperty("baseHitPointGain", out _)) && kind != "hit-die-pool" ||
                (g.TryGetProperty("castingAbility", out _) || g.TryGetProperty("castingMethod", out _)) && kind != "spell-access")
                return null;
            if (kind is "skill-modifier" or "skill-proficiency" or "competency-ranks")
            {
                if (recipient == "relationship" || executor is not null || provider is not null ||
                    !catalog.TryGetById(effectId, out var target) || target is null ||
                    target.Category != (kind == "competency-ranks" ? "competency" : "skill") ||
                    (kind == "skill-proficiency" ? amount is not null : amount is null))
                    return null;
            }
            else if (kind is "ability-addition" or "ability-minimum" or "ability-derived")
            {
                if (recipient == "relationship" || executor is not null || provider is not null || amount is null ||
                    effectId is not ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma"))
                    return null;
            }
            else if (kind is "maximum-hp-addition" or "defense-contribution" or "movement-speed" or
                "resource-entitlement" or "hit-die-pool")
            {
                if (recipient == "relationship" || executor is not null || provider is not null || amount is null)
                    return null;
                switch (kind)
                {
                    case "maximum-hp-addition":
                        if (effectId != "hit-points.maximum") return null;
                        break;
                    case "defense-contribution":
                        if (effectId == "dexterity" || !NativeDefenses.IsRecognizedContribution(effectId)) return null;
                        break;
                    case "movement-speed":
                        if (effectId is not ("walk" or "fly" or "swim" or "climb" or "burrow") ||
                            recipient == "character" && effectId != "walk") return null;
                        break;
                    case "resource-entitlement":
                        if (!effectId.StartsWith("resource.", StringComparison.Ordinal) ||
                            effectId.StartsWith("resource.spell-slot.", StringComparison.Ordinal) ||
                            effectId.StartsWith("resource.mystic-arcanum.", StringComparison.Ordinal) ||
                            effectId is "resource.pact-magic" or "resource.sorcery-points" or "resource.bardic-inspiration" or NativeBardSinging.ResourceId ||
                            recovery is not ("long-rest" or "short-or-long-rest" or "unsupported")) return null;
                        break;
                    case "hit-die-pool":
                        // Explicit fixed base gains only: never assume a die roll,
                        // an average or a character-level-to-creature conversion.
                        if (effectId != "hit-dice" || amount is < 1 or > 1000 ||
                            !g.TryGetProperty("dieFaces", out var die) || die.ValueKind != JsonValueKind.Number ||
                            !die.TryGetInt32(out var f) || f is < 1 or > 1000 ||
                            !g.TryGetProperty("baseHitPointGain", out var gain) || gain.ValueKind != JsonValueKind.Number ||
                            !gain.TryGetInt32(out var hp) || hp < 1 || hp > f) return null;
                        faces = f; baseGain = hp;
                        break;
                }
            }
            else if (kind == "spell-access")
            {
                if (amount is not null || recipient == "relationship" || executor != recipient || provider != recipient ||
                    castingAbility is not ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma") ||
                    NativeSpellCompatibility.Read(catalog, effectId).Facts is not { } facts) return null;
                castingMethod = Text(g, "castingMethod") switch
                {
                    "component" => NativeCastingMethod.Component,
                    "vocal" => NativeCastingMethod.Vocal,
                    "inscribed" => NativeCastingMethod.Inscribed,
                    "material" => NativeCastingMethod.Material,
                    _ => null
                };
                if (castingMethod is not { } method || NativeSpellCompatibility.Evaluate(facts, method).Status != "compatible")
                    return null;
            }
            else if (kind == "combat-stat-adjustment")
            {
                if (!feat || recipient != "character" || persistence != "entitlement" ||
                    repeatable.GetBoolean() || amount is not (>= 1 and <= 10) ||
                    effectId is not ("initiative" or "projectile-attack" or "worn-armor-protection") ||
                    eligibility is not null || executor is not null || provider is not null)
                    return null;
            }
            else if (kind == "tabletop-procedure")
            {
                // A recorded feat can provide an authored procedure without
                // implying arithmetic, budget, or encounter automation.
                if (!feat || Text(d, "mechanicsMode") != "tabletop" || effectId != identity.FeatureId ||
                    recipient != "character" || persistence != "entitlement" || repeatable.GetBoolean() ||
                    amount is not null || eligibility is not null || executor is not null || provider is not null)
                    return null;
            }
            else if (kind == "grapple-capability")
            {
                if (!feat || identity.FeatureId != "feat.grappler" || effectId != "throw" ||
                    recipient != "character" || persistence != "entitlement" || repeatable.GetBoolean() ||
                    amount is not null || eligibility is not null || executor is not null || provider is not null)
                    return null;
            }
            else if (kind == "capability")
            {
                // Native identity only. Execution is still owned by the referenced
                // feature's executor; no generic capability activation is added.
                if (amount is not null || executor is null || provider is null ||
                    !catalog.TryGetById(effectId, out var target) || target is null ||
                    target.Category is not ("classFeature" or "subclassFeature" or "artistic-specialization-feature"))
                    return null;
            }
            else return null;
            grants.Add(new(new(identity, id), recipient, kind, effectId, amount, persistence,
                repeatable.GetBoolean(), eligibility, executor, provider, recovery, faces, baseGain, castingAbility, castingMethod));
        }
        return new(identity, feature.Name, grants.ToArray(), invocation, advancementIds);
    }

    /// <summary>Re-evaluate current applicability without mutating the acquired list.
    /// Bindings are scoped to one verified owner and current relationship snapshot.
    /// A separate relationship/individual-state procedure is required for durable
    /// improvements, learning, and temporary effects; never replay these on replacement.</summary>
    internal static NativeRecipientGrantResolution Resolve(
        IReadOnlyList<NativeRecipientFeatureAcquisition> acquired,
        IReadOnlyList<NativeRecipientGrantBinding> bindings)
    {
        var applicability = new List<NativeRecipientGrantApplicability>();
        var applicable = new List<(NativeRecipientGrantOccurrence Grant, NativeRecipientGrantBinding Binding)>();
        var all = acquired.SelectMany(a => a.Grants).ToArray();
        var duplicateIds = all.GroupBy(g => g.Identity).Where(g => g.Count() != 1).Select(g => g.Key).ToHashSet();
        var byGrant = bindings.ToLookup(b => b.Identity);
        foreach (var grant in all)
        {
            var matches = byGrant[grant.Identity].ToArray();
            if (duplicateIds.Contains(grant.Identity) ||
                matches.GroupBy(b => b.RecipientOccurrenceId, StringComparer.Ordinal).Any(g => g.Count() != 1))
            {
                applicability.Add(new(grant, "unresolved-binding"));
                continue;
            }
            if (matches.Length == 0)
            {
                applicability.Add(new(grant, "unbound"));
                continue;
            }
            foreach (var binding in matches)
            {
                var status = binding.Eligibility switch
                {
                    "ineligible" => "ineligible",
                    "eligible" when !binding.Available => "unavailable",
                    "eligible" when grant.Persistence is not ("entitlement" or "relationship-dependent") => "requires-state-owner",
                    "eligible" when Key(binding.RecipientOccurrenceId) &&
                        (grant.Executor is null || Key(binding.ExecutorOccurrenceId)) &&
                        (grant.ResourceProvider is null || Key(binding.ResourceProviderOccurrenceId)) => "applicable",
                    _ => "unresolved-binding"
                };
                applicability.Add(new(grant, status, binding.RecipientOccurrenceId));
                if (status == "applicable") applicable.Add((grant, binding));
            }
        }
        // No preferred invoking class. Collapse identical non-repeatable effects
        // for the same concrete recipient and activity roles, retaining all sources.
        // Distinct contributions are left to existing mechanical stacking rules.
        var contributions = applicable.GroupBy(x => new
        {
            x.Grant.Recipient, x.Binding.RecipientOccurrenceId, x.Grant.EffectKind,
            x.Grant.EffectId, x.Grant.Amount, x.Binding.ExecutorOccurrenceId, x.Binding.ResourceProviderOccurrenceId,
            x.Grant.Recovery, x.Grant.DieFaces, x.Grant.BaseHitPointGain, x.Grant.CastingAbility, x.Grant.CastingMethod,
            Repeat = x.Grant.Repeatable ? x.Grant.Identity : null
        }).Select(g => new NativeApplicableRecipientGrant(g.Key.Recipient, g.Key.RecipientOccurrenceId,
            g.Key.EffectKind, g.Key.EffectId, g.Key.Amount, g.Key.ExecutorOccurrenceId,
            g.Key.ResourceProviderOccurrenceId, g.Select(x => x.Grant).ToArray(), g.Key.Recovery, g.Key.DieFaces, g.Key.BaseHitPointGain,
            g.Key.CastingAbility, g.Key.CastingMethod)).ToArray();
        return new(applicability.ToArray(), contributions);
    }
}
