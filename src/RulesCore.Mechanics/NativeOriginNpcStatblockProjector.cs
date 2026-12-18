using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

public sealed record NativeOriginNpcTraitBinding(string OccurrenceId, string TraitId, string SourceId,
    JsonElement Effect, IReadOnlyDictionary<string, JsonElement>? Parameters);

public sealed record NativeOriginNpcStatblockPreview(
    string Status, string FoundationId, int CreatureLevel,
    NativeEffectiveCreatureProjection? Statblock,
    NativeOriginTraitProfilePresentation? OriginTraits,
    NativeOriginVisionProjector.GrantedVision? LowLightVision,
    NativeOriginInnateSpellProgressionProjector.View? OriginSpells,
    IReadOnlyList<string> Reasons,
    IReadOnlyList<NativeOriginNpcTraitBinding>? OriginTraitBindings = null,
    NativeOriginNpcClassSelection? ClassSelection = null,
    NativeOriginNpcClassSpellPreview? ClassSpells = null,
    NativeOriginNpcTalentPreview? EncounterTalent = null);

public sealed record NativeOriginNpcClassSelection(string ClassId, string? TalentTraitId = null,
    NativeOriginNpcSpellSelection? Spells = null);

public sealed record NativeOriginNpcSpellSelection(string CastingAbility, IReadOnlyList<string> SpellIds);

/// <summary>Class spell access preview only; does not grant a resource pool,
/// prepare a spell, or authorize casting.</summary>
public sealed record NativeOriginNpcClassSpellPreview(string CastingAbility, int MaximumSpellTier,
    IReadOnlyList<NativeSpellAccessResult> Spells);

/// <summary>Combines fresh, already evaluated Origin facts with an explicitly
/// selected numerical creature foundation, then runs the ordinary creature
/// projection. Classed previews use only the NPC class progression.
/// No persistence or authority to execute any activity.</summary>
public sealed class NativeOriginNpcStatblockProjector(NativeCatalogSnapshot catalog)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public NativeOriginNpcStatblockPreview PreviewDirect(string foundationId, int level, NativeOriginProposal proposal) =>
        PreviewDirectOrigin(foundationId, level, proposal, null);

    public NativeOriginNpcStatblockPreview PreviewClassedDirect(int level, NativeOriginProposal proposal,
        NativeOriginNpcClassSelection npcClass)
    {
        ArgumentNullException.ThrowIfNull(npcClass);
        return PreviewDirectOrigin(npcClass.ClassId, level, proposal, npcClass);
    }

    // Physical armor reference only. The preset declares a size-appropriate
    // suit for preview; this never verifies a worn holding or its training.
    internal NativeOriginNpcStatblockPreview PreviewDeclaredLoadout(int level, NativeOriginProposal proposal,
        NativeOriginNpcClassSelection npcClass, NativeOrdinaryArmorEffectProfile? armor) =>
        PreviewDirectOrigin(npcClass.ClassId, level, proposal, npcClass, armor);

    private NativeOriginNpcStatblockPreview PreviewDirectOrigin(string progressionId, int level, NativeOriginProposal proposal,
        NativeOriginNpcClassSelection? npcClass, NativeOrdinaryArmorEffectProfile? armor = null)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (proposal.Intent != NativeOriginIntent.Direct ||
            proposal.Method is not { RuleId: "rule.creature-origination", MethodId: "biological" } ||
            proposal.Contributors is not { Count: 0 } || proposal.Candidates is not { Count: 0 })
            return Fail(progressionId, level, "initial-native-direct-origin-required");
        var result = new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(proposal);
        return ProjectBiological(progressionId, level, result, false, npcClass, armor);
    }

    public NativeOriginNpcStatblockPreview PreviewVerifiedMixed(string foundationId, int level,
        NativeOriginConstructionRequest request, INativeOriginManifestedContributorAuthority authority) =>
        ProjectBiological(foundationId, level,
            new NativeOriginFirstPartyChoiceEvaluator(catalog).EvaluateVerifiedMixed(request, authority), true);

    public NativeOriginNpcStatblockPreview PreviewClassedVerifiedMixed(int level, NativeOriginConstructionRequest request,
        INativeOriginManifestedContributorAuthority authority, NativeOriginNpcClassSelection npcClass)
    {
        ArgumentNullException.ThrowIfNull(npcClass);
        return ProjectBiological(npcClass.ClassId, level,
            new NativeOriginFirstPartyChoiceEvaluator(catalog).EvaluateVerifiedMixed(request, authority), true, npcClass);
    }

    public NativeOriginNpcStatblockPreview PreviewConstruct(string foundationId, int level,
        NativeConstructOriginConstructionRequest request) => PreviewConstructOrigin(foundationId, level, request, null);

    public NativeOriginNpcStatblockPreview PreviewClassedConstruct(int level, NativeConstructOriginConstructionRequest request,
        NativeOriginNpcClassSelection npcClass)
    {
        ArgumentNullException.ThrowIfNull(npcClass);
        return PreviewConstructOrigin(npcClass.ClassId, level, request, npcClass);
    }

    private NativeOriginNpcStatblockPreview PreviewConstructOrigin(string foundationId, int level,
        NativeConstructOriginConstructionRequest request, NativeOriginNpcClassSelection? npcClass)
    {
        var result = new NativeConstructOriginConstructionService(catalog).Evaluate(request);
        if (!result.IsMechanicallyAuthorized || result.Origin.Profile is not { } profile ||
            result.OperatingSession is not { } session)
            return Fail(foundationId, level, "complete-native-construct-origin-required");
        var active = session.EvaluateConfiguration();
        if (!active.IsOperatingConfigurationValid)
            return Fail(foundationId, level, "construct-operating-configuration-unresolved");

        var intrinsics = NativeOriginPrimaryProjectionCoverage.ProjectConstructIntrinsics(result);
        var movement = NativeOriginMovementModeProjector.ProjectConstruct(catalog, result);
        var coverage = NativeOriginPrimaryProjectionCoverage.ProjectConstruct(catalog, result);
        var presentation = NativeOriginTraitPresentation.Project(profile);
        var activeIds = active.ApplicableOriginGrantIds.ToHashSet(StringComparer.Ordinal);
        presentation = presentation with
        {
            // An installed but unpowered operational function is not active.
            Current = presentation.Current.Where(t => activeIds.Contains(t.OccurrenceId)).ToArray()
        };
        return Project(foundationId, level, intrinsics, movement, coverage, presentation,
            Bindings(profile.Current.InherentGrants.Where(g => activeIds.Contains(g.Id))),
            null, null, null, null, [], 0, null, npcClass);
    }

    private NativeOriginNpcStatblockPreview ProjectBiological(string id, int level,
        NativeOriginConstructionResult result, bool mixed, NativeOriginNpcClassSelection? npcClass = null,
        NativeOrdinaryArmorEffectProfile? armor = null)
    {
        if (!result.IsMechanicallyAuthorized || result.Profile is not { } profile)
            return Fail(id, level, "complete-native-biological-origin-required", result.Issues.Select(i => i.Code));

        var intrinsics = mixed ? NativeOriginApprovedMixedIntrinsicProjector.Project(result)
            : NativeOriginIntrinsicProjector.Project(result);
        var movement = mixed ? NativeOriginMovementModeProjector.ProjectApprovedMixed(catalog, result)
            : NativeOriginMovementModeProjector.Project(catalog, result);
        var coverage = mixed ? NativeOriginPrimaryProjectionCoverage.ProjectFreshMixed(catalog, result)
            : NativeOriginPrimaryProjectionCoverage.Project(catalog, result);
        var vision = mixed ? NativeOriginVisionProjector.ProjectApprovedMixed(catalog, result)
            : NativeOriginVisionProjector.Project(catalog, result);
        var darkvision = mixed ? NativeOriginDarkvisionProjector.ProjectApprovedMixed(catalog, result, level)
            : NativeOriginDarkvisionProjector.Project(catalog, result, level);
        var skills = mixed ? NativeOriginSkillProficiencyProjector.ProjectApprovedMixed(catalog, result)
            : NativeOriginSkillProficiencyProjector.Project(catalog, result);
        var passive = mixed ? NativeOriginPassiveEntitlementProjector.ProjectApprovedMixed(catalog, result)
            : NativeOriginPassiveEntitlementProjector.Project(catalog, result);
        var hp = NativeOriginHitPointProgressionProjector.Project(catalog, result, level);
        var spells = NativeOriginInnateSpellProgressionProjector.Project(catalog, result, level);
        var resistanceGrants = profile.Current.InherentGrants
            .Where(g => g.Identity.MechanicalDefinitionId == NativeConfiguredResistanceTrait.TraitId)
            .Select(g => g.Id).ToArray();

        IReadOnlyList<NativeCreatureDamageDefense>? defenses = resistanceGrants.Length == 0 ? [] : null;
        if (!mixed && resistanceGrants.Length != 0 && NativeConfiguredResistanceTrait.TryReadDirect(catalog,
            new(result, resistanceGrants), out var directDefenses))
            defenses = directDefenses;
        // Mixed configured resistance needs the existing committed Origin
        // owner; a fresh preview must not substitute the direct receiver.
        return Project(id, level, intrinsics, movement, coverage,
            NativeOriginTraitPresentation.Project(profile), Bindings(profile.Current.InherentGrants),
            vision, darkvision, skills, passive, defenses, hp.MaximumHitPointBonus, spells, npcClass, armor);
    }

    private NativeOriginNpcStatblockPreview Project(string id, int level,
        NativeOriginIntrinsicProjector.View intrinsics, NativeOriginMovementModeProjector.View movement,
        NativeOriginPrimaryProjectionCoverage.View coverage, NativeOriginTraitProfilePresentation traits,
        IReadOnlyList<NativeOriginNpcTraitBinding> bindings, NativeOriginVisionProjector.View? vision, NativeOriginDarkvisionProjector.View? darkvision,
        NativeOriginSkillProficiencyProjector.View? skills, NativeOriginPassiveEntitlementProjector.View? passive,
        IReadOnlyList<NativeCreatureDamageDefense>? defenses,
        int? hp, NativeOriginInnateSpellProgressionProjector.View? spells,
        NativeOriginNpcClassSelection? npcClass = null, NativeOrdinaryArmorEffectProfile? armor = null)
    {
        if (level is < 1 or > 20 || string.IsNullOrWhiteSpace(id) || id.Length > 160 ||
            catalog.RulesetId != "first-party-001")
            return Fail(id, level, "native-origin-npc-progression-unavailable");
        NativeCreatureLevelInputs? basis;
        NativeOriginNpcClassPreviewLayer? classPreview = null;
        if (npcClass is not null)
        {
            if (!NativeOriginNpcClassPreviewLayer.TryRead(catalog, npcClass, level, out classPreview))
                return Fail(id, level, "npc-class-or-talent-unavailable");
            basis = classPreview!.Foundation;
        }
        else
        {
            if (!catalog.TryGetById(id, out var foundation) || foundation?.Category != "creatureOriginFoundation" ||
                !foundation.Definition.TryGetProperty("definition", out var body) || body.ValueKind != JsonValueKind.Object)
                return Fail(id, level, "native-origin-creature-foundation-unavailable");
            if (!NativeCreatureLevelProgression.TryResolve(catalog, body, level, out basis, out var reason,
                originFoundation: true))
                return Fail(id, level, reason);
        }
        if (intrinsics.Size?.Value is not { } rawSize || intrinsics.CreatureType?.Value is not { } rawType)
            return Fail(id, level, "origin-type-or-size-unresolved", intrinsics.UnresolvedSlots);
        string size = rawSize.StartsWith("size.", StringComparison.Ordinal) ? rawSize : "size." + rawSize;
        string type = rawType.StartsWith("creature-type.", StringComparison.Ordinal) ? rawType : "creature-type." + rawType;
        if (NativeCombatSize.Index(size) is null ||
            !catalog.TryGetById(type, out var creatureType) || creatureType?.Category != "creatureType" ||
            ReadSizeAc(size) is not int sizeAc)
            return Fail(id, level, "canonical-origin-type-or-size-unavailable");

        var reasons = new List<string>();
        var fields = basis!.Profile.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value, StringComparer.Ordinal);
        fields["creatureTypeId"] = type;
        fields["sizeId"] = size;
        var speeds = new Dictionary<string, int>(StringComparer.Ordinal);
        if (intrinsics.WalkingSpeedFeet is { } walk) speeds["walk"] = walk.Value;
        foreach (var mode in movement.Modes.GroupBy(m => m.Mode))
        {
            var distinct = mode.Select(m => m.SpeedFeet).Distinct().ToArray();
            if (distinct.Length != 1 || speeds.TryGetValue(mode.Key, out int previous) && previous != distinct[0])
            {
                speeds.Remove(mode.Key);
                reasons.Add("origin-movement-overlap-unresolved:" + mode.Key);
            }
            else speeds[mode.Key] = distinct[0];
        }
        if (movement.Status == "unresolved") reasons.AddRange(movement.UnresolvedReasons);
        fields["movementSpeeds"] = speeds;
        // Explicitly bridge the numeric sense only. Unbounded low-light vision
        // and qualitative Construct sight remain their existing Origin views.
        fields["senses"] = darkvision?.Darkvision is { } sight
            ? new Dictionary<string, int> { ["sense.darkvision"] = sight.RangeFeet }
            : null;
        var trainingKnown = coverage.TrainingTotals && skills is { Status: "none" or "resolved" } &&
            passive is { Status: "none" or "resolved" };
        if (trainingKnown) fields["skills"] = new Dictionary<string, NativeSkillTraining>();
        var proficiencies = trainingKnown ? skills!.Proficiencies.Select(g =>
            new NativeCharacterSkillProficiencyGrant(g.SourceId, TrainingKey("proficiency", g.GrantId, g.SkillId),
                g.SkillId)).ToArray() : null;
        var bonuses = trainingKnown ? passive!.Traits.SelectMany(g => g.SkillBonuses.Select(b =>
            new NativeCharacterSkillModifierGrant(g.SourceId, TrainingKey("modifier", g.GrantId, b.SkillId),
                b.SkillId, b.Amount))).ToArray() : null;
        if (trainingKnown && classPreview?.SkillModifiers is { Count: > 0 } npcTraining)
            bonuses = bonuses!.Concat(npcTraining.Select(b => new NativeCharacterSkillModifierGrant(
                npcClass!.TalentTraitId!, TrainingKey("npc-talent", npcClass.ClassId, b.Key), b.Key, b.Value))).ToArray();
        fields["damageDefenses"] = defenses;
        if (defenses is null) reasons.Add("origin-configured-resistance-requires-authority");
        if (vision?.Status == "unresolved") reasons.AddRange(vision.UnresolvedReasons);
        if (darkvision?.Status == "unresolved") reasons.AddRange(darkvision.UnresolvedReasons);
        if (spells?.Status == "unresolved") reasons.AddRange(spells.UnresolvedReasons);
        if (hp is null) reasons.Add("origin-maximum-hp-unresolved");

        var ac = new Dictionary<string, int>(StringComparer.Ordinal);
        if (fields.GetValueOrDefault("defenseContributions") is JsonElement { ValueKind: JsonValueKind.Object } typedAc)
            ac = typedAc.Deserialize<Dictionary<string, int>>(Json) ?? ac;
        ac["size"] = sizeAc;
        fields["defenseContributions"] = coverage.Defenses ? ac : null;

        NativeCreatureStatisticInputs? equipped = null;
        if (armor is { Status: "resolved" })
        {
            var walking = speeds.TryGetValue("walk", out int feet) && armor.SpeedAdjustmentFeet is int adjustment
                ? new Dictionary<string, int>(StringComparer.Ordinal) { ["walk"] = Math.Max(0, feet + adjustment) } : null;
            equipped = new(DefenseContributions: armor.DefenseContributions, MovementSpeeds: walking);
            reasons.Add("declared-armor-physical-only-training-and-shield-unresolved");
        }
        var request = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint, id, id, [],
            CreatureLevel: level, Permanent: hp is > 0 ? new(AdditionalHitPoints: hp.Value) : null,
            Equipment: equipped, ApplicableRecipientOccurrenceId: id, SkillProficiencyGrants: proficiencies, SkillModifierGrants: bonuses);
        var result = NativeEffectiveCreature.Resolve(catalog, request, definitionPreview: true,
            originPreview: basis with { Profile = JsonSerializer.SerializeToElement(fields, Json) });
        if (result.Status is "unsupported" or "invalid" or "unavailable")
            return Fail(id, level, "native-creature-statblock-unresolved", result.Issues.Select(i => i.Code));
        var values = result.Values.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        void Withhold(Func<string, bool> matches, string reason)
        {
            foreach (var key in values.Keys.Where(matches).ToArray())
                values[key] = new("unsupported", null, reason);
            reasons.Add(reason);
        }
        if (!coverage.AbilityScores)
            Withhold(k => k.StartsWith("ability.", StringComparison.Ordinal), "origin-ability-scores-unresolved");
        if (!coverage.AbilityScores || !coverage.SavingThrows)
            Withhold(k => k.StartsWith("save.", StringComparison.Ordinal), "origin-saving-throws-unresolved");
        if (!coverage.AbilityScores || !coverage.Initiative)
            Withhold(k => k == "initiative", "origin-initiative-unresolved");
        if (!coverage.AbilityScores || !coverage.MaximumHitPoints || hp is null)
            Withhold(k => k == "hit-points.maximum", "origin-maximum-hp-unresolved");
        if (!coverage.AbilityScores || !coverage.Defenses)
            Withhold(k => k.StartsWith("ac.", StringComparison.Ordinal), "origin-defense-coverage-unresolved");
        if (!coverage.AbilityScores || !coverage.TrainingTotals || (skills is not null && !trainingKnown))
            Withhold(k => k.StartsWith("skill.", StringComparison.Ordinal) || k.StartsWith("competency.", StringComparison.Ordinal),
                "origin-training-coverage-unresolved");
        result = result with
        {
            Values = values.ToFrozenDictionary(StringComparer.Ordinal),
            // Classification stays visible, but an Origin does not authorize
            // monster-Type defaults as grants or use them as display hints.
            TypeDefaults = null,
            SavingThrowBases = coverage.AbilityScores && coverage.SavingThrows ? result.SavingThrowBases : null,
            DefenseContributions = coverage.AbilityScores && coverage.Defenses ? result.DefenseContributions : null
        };
        return new("preview", id, level, result, traits, vision?.LowLightVision, spells,
            reasons.Distinct(StringComparer.Ordinal).ToArray(), bindings, npcClass, classPreview?.Casting,
            classPreview?.EncounterTalent);
    }

    // Retain the existing verified binding and its occurrence, not a new
    // activated ability. A consumer must still use the trait's native owner.
    private static IReadOnlyList<NativeOriginNpcTraitBinding> Bindings(IEnumerable<NativeOriginEffectiveGrant> grants) =>
        Array.AsReadOnly(grants.Where(g => g.Identity.Kind == NativeOriginCharacteristicKind.Trait &&
            g.Identity.MechanicalDefinitionId is not null && g.EffectiveValue is not null)
            .Select(g => new NativeOriginNpcTraitBinding(g.Id, g.Identity.MechanicalDefinitionId!,
                g.Identity.Occurrence.Source.Id, g.EffectiveValue!.Value,
                g.Parameters?.ToFrozenDictionary(StringComparer.Ordinal))).ToArray());

    // A single Origin occurrence can contribute to several different skills.
    // The shared composer expects one unique contribution identity per skill.
    private static string TrainingKey(string kind, string grantId, string skillId) => "origin-" + kind + ":" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { grantId, skillId })))).ToLowerInvariant();

    private int? ReadSizeAc(string id)
    {
        if (!catalog.TryGetById("rule.spatial-foundation", out var rule) ||
            !rule!.Definition.TryGetProperty("size", out var size) ||
            !size.TryGetProperty("categories", out var rows) || rows.ValueKind != JsonValueKind.Array)
            return null;
        foreach (var row in rows.EnumerateArray())
            if (row.TryGetProperty("id", out var key) && key.GetString() == id &&
                row.TryGetProperty("historicalThreeXModifiers", out var mods) &&
                mods.TryGetProperty("armorClass", out var modifier) && modifier.TryGetInt32(out var n))
                return n;
        return null;
    }

    private static NativeOriginNpcStatblockPreview Fail(string id, int level, string reason,
        IEnumerable<string>? details = null) => new("unresolved", id, level, null, null, null, null,
        new[] { reason }.Concat(details ?? []).Distinct(StringComparer.Ordinal).ToArray());
}
