using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeOriginNpcStatblockTests
{
    private const string Foundation = "creature-origin-foundation.reference-npc";
    private static readonly string Data = FindData();
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
        NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(Path.Combine(Data, "rulesets"), "first-party-001")));

    private static string FindData()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "RulesCore.slnx"))) return Path.Combine(d.FullName, "data");
        throw new InvalidOperationException("Rules Core content not found.");
    }
    private static NativeOriginProposal Direct(string id) =>
        new("npc-origin-preview", NativeOriginIntent.Direct, new("rule.creature-origination", "biological"),
            [], [], [], SelectedSpeciesId: id.StartsWith("species.", StringComparison.Ordinal) ? id : null,
            SelectedAncestryId: id.StartsWith("ancestry.", StringComparison.Ordinal) ? id : null);

    private static NativeEffectiveCreatureProjection Statblock(NativeOriginNpcStatblockPreview preview)
    {
        Assert.True(preview.Status == "preview", string.Join("; ", preview.Reasons));
        return Assert.IsType<NativeEffectiveCreatureProjection>(preview.Statblock);
    }

    [Theory]
    [InlineData("ancestry.dragonborn.red","fire","line",30)]
    [InlineData("ancestry.dragonborn.white","cold","line",30)]
    [InlineData("ancestry.dragonborn.gold","fire","cone",15)]
    public void DragonbornKeepsNativeOriginBindingsRatherThanDragonGrowth(string ancestry,
        string element, string shape, int range)
    {
        var owner = new NativeOriginNpcStatblockProjector(Catalog.Value);
        foreach (int level in new[] { 1, 5, 11, 20 })
        {
            var preview = owner.PreviewDirect(Foundation, level, Direct(ancestry));
            var s = Statblock(preview);
            Assert.Equal(level, s.CreatureLevel);
            Assert.Equal("creature-type.dragon", s.CreatureTypeId); // Type membership is not the Dragon growth path.
            Assert.Equal("size.medium", s.SizeId);
            Assert.Equal(30, s.Values["movement.walk"].Value);
            Assert.Equal(10, s.Values["ac.base"].Value);
            Assert.Equal(11, s.Values["ac.normal"].Value);
            Assert.Equal(5 * level + 1, s.Values["hit-points.maximum"].Value);
            Assert.Null(s.ChallengeRating);
            Assert.Null(s.TypeDefaults);
            Assert.Empty(s.NaturalAttackAccuracy);
            Assert.Empty(s.LevelAbilities!); // Not a true dragon action or a second breath implementation.
            Assert.False(s.Values.ContainsKey("movement.fly"));
            Assert.Null(s.Senses); // No true-dragon numeric senses inferred from the Type.
            if (element == "cold") Assert.Equal(15, s.Values["movement.swim"].Value);
            else Assert.False(s.Values.ContainsKey("movement.swim"));
            var resistance = Assert.Single(s.DamageDefenses!);
            Assert.Equal(element, resistance.DamageTypeId);
            Assert.Equal(50, resistance.Amount);
            var breath = Assert.Single(preview.OriginTraits!.Current, x => x.TraitId == "trait.breath-weapon");
            Assert.Contains($"{shape} ({range} feet in length)", breath.DescriptionPresentation!.Text!);
            Assert.Contains($"deals {element} damage", breath.DescriptionPresentation.Text!);
            var binding = Assert.Single(preview.OriginTraitBindings!, b => b.TraitId == "trait.breath-weapon");
            Assert.Equal(breath.OccurrenceId, binding.OccurrenceId);
            Assert.Equal(element, binding.Parameters!["damageType"].GetString());
            Assert.Equal(shape, binding.Parameters["area"].GetProperty("shape").GetString());
            Assert.Equal("one-attack", binding.Effect.GetProperty("activation").GetProperty("replaces").GetString());
            Assert.Equal("long-rest", binding.Effect.GetProperty("uses").GetProperty("recharge").GetString());
            Assert.Equal(new[] { 1, 5, 11, 17 }, binding.Effect.GetProperty("damage").GetProperty("progression")
                .EnumerateArray().Select(row => row.GetProperty("characterLevel").GetInt32()));
            if (shape == "cone")
            {
                var control = Assert.Single(preview.OriginTraitBindings!, b => b.TraitId == "trait.control-breath-weapon");
                Assert.Equal(5, control.Effect.GetProperty("requiredCharacterLevel").GetInt32());
                Assert.Equal("breath-weapon", control.Effect.GetProperty("uses").GetProperty("independentOf").GetString());
            }
        }
    }

    [Fact]
    public void DwarfVitalityAppliesExactlyOnceAndHalflingSizeChangesAc()
    {
        var owner = new NativeOriginNpcStatblockProjector(Catalog.Value);
        var dwarf = owner.PreviewDirect(Foundation, 5, Direct("species.dwarf"));
        var d = Statblock(dwarf);
        Assert.Equal(31, d.Values["hit-points.maximum"].Value); // chassis 26, Origin +5
        Assert.Equal(25, d.Values["movement.walk"].Value);
        var h = Statblock(owner.PreviewDirect(Foundation, 5, Direct("species.halfling")));
        Assert.Equal("size.small", h.SizeId);
        Assert.Equal(11, h.Values["ac.base"].Value);
        Assert.Equal(26, h.Values["hit-points.maximum"].Value);
        Assert.Null(owner.PreviewDirect(Foundation, 0, Direct("species.dwarf")).Statblock);
        Assert.Null(owner.PreviewDirect(Foundation, 5, Direct("ancestry.nonexistent")).Statblock);
        Assert.Null(owner.PreviewDirect("monster.dragon-red", 5, Direct("species.dwarf")).Statblock);
    }

    [Fact]
    public void ElfKeenSensesUsesTheExistingSkillModifierComposer()
    {
        var owner = new NativeOriginNpcStatblockProjector(Catalog.Value);
        var elf = Statblock(owner.PreviewDirect(Foundation, 3, Direct("species.elf")));
        Assert.Equal(2, elf.Values["skill.listen.total"].Value);
        Assert.Equal(2, elf.Values["skill.spot.total"].Value);
        Assert.Contains("origin-modifier:", string.Join(" ", elf.SubmittedContributionOccurrenceKeys!));
    }

    private const string Warrior = "creature-advancement.origin-npc-warrior";
    private const string Watchful = "trait.npc-watchful";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void WarriorGuardUsesOnlyAllocatedClassDiceAndOneSelectedTalent(int classLevel)
    {
        var owner = new NativeOriginNpcStatblockProjector(Catalog.Value);
        var origin = Direct("ancestry.dragonborn.gold");
        var allocation = new NativeOriginNpcClassSelection(Warrior, classLevel, Watchful);
        var preview = owner.PreviewDirect(Foundation, 10, origin, allocation);
        var guard = Statblock(preview);
        Assert.Equal(10, preview.TotalLevel);
        Assert.Equal(10 - classLevel, preview.CreatureLevel);
        Assert.Equal(10 - classLevel, guard.CreatureLevel);
        Assert.Equal(allocation, preview.ClassSelection);
        Assert.Equal(classLevel, Assert.Single(guard.HitDice, d => d.SourceId == Warrior).Maximum);
        Assert.Equal(10 - classLevel, Assert.Single(guard.HitDice, d => d.SourceId != Warrior).Maximum);
        Assert.Equal(10, guard.Values["hit-dice.maximum"].Value);
        Assert.Equal(51 + 2 * classLevel, guard.Values["hit-points.maximum"].Value);
        var breath = Assert.Single(preview.OriginTraitBindings!, b => b.TraitId == "trait.breath-weapon");
        Assert.Equal("fire", breath.Parameters!["damageType"].GetString());
        Assert.Single(guard.DamageDefenses!);
        Assert.Null(guard.TypeDefaults);
        Assert.Null(guard.ElectiveOpportunities); // No earned or persisted choice was created.
        var withoutTalent = Statblock(owner.PreviewDirect(Foundation, 10, origin, allocation with { TalentTraitId = null }));
        Assert.False(withoutTalent.Values.ContainsKey("skill.spot.total"));
        Assert.Equal(2, guard.Values["skill.spot.total"].Value);
        Assert.Equal(withoutTalent.Values["hit-points.maximum"].Value, guard.Values["hit-points.maximum"].Value);
    }

    [Fact]
    public void OriginProgressionStillUsesTotalLevelAfterAllocatingWarriorLevels()
    {
        var owner = new NativeOriginNpcStatblockProjector(Catalog.Value);
        var npcClass = new NativeOriginNpcClassSelection(Warrior, 3, Watchful);
        var dwarf = Statblock(owner.PreviewDirect(Foundation, 10, Direct("species.dwarf"), npcClass));
        var dragonborn = Statblock(owner.PreviewDirect(Foundation, 10, Direct("ancestry.dragonborn.gold"), npcClass));
        Assert.Equal(dragonborn.Values["hit-points.maximum"].Value + 10, dwarf.Values["hit-points.maximum"].Value);
        Assert.Equal(dragonborn.Values["skill.spot.total"].Value, dwarf.Values["skill.spot.total"].Value);
    }

    [Fact]
    public void ClassAndTalentPreviewRejectsUnsupportedOrUnallocatedSelections()
    {
        var owner = new NativeOriginNpcStatblockProjector(Catalog.Value);
        var origin = Direct("ancestry.dragonborn.gold");
        Assert.Null(owner.PreviewDirect(Foundation, 10, origin, new(Warrior, 0, Watchful)).Statblock);
        Assert.Null(owner.PreviewDirect(Foundation, 3, origin, new(Warrior, 3, Watchful)).Statblock);
        Assert.Null(owner.PreviewDirect(Foundation, 10, origin, new(Warrior, 4, Watchful)).Statblock);
        Assert.Null(owner.PreviewDirect(Foundation, 10, origin, new("class.warlock", 3)).Statblock);
        Assert.Null(owner.PreviewDirect(Foundation, 10, origin, new(Warrior, 3, "trait.keen-senses")).Statblock);
        Assert.Null(owner.PreviewDirect("monster.dragon-red", 10, origin, new(Warrior, 3)).Statblock);
    }

    private sealed class NoManifestedParents : INativeOriginManifestedContributorAuthority
    {
        public NativeOriginVerifiedManifestedContributor? ResolveCurrent(NativeOriginSourceReference source,
            NativeTableDecisionScope trustedScope) => null;
    }

    [Fact]
    public void MixedOriginUsesTheSelectedParentTraitsWithoutCreatingNumericDarkvision()
    {
        var catalog = Catalog.Value;
        static NativeOriginContributor Donor(string id, string source) =>
            new(id, new(NativeOriginInputKind.BiologicalParent), new(NativeOriginSourceKind.Native, source));
        var proposal = new NativeOriginProposal("npc-mixed", NativeOriginIntent.Mixed,
            new("rule.creature-origination", "biological"),
            [Donor("human", "species.human"), Donor("elf", "species.elf")], [], []);
        var discover = new NativeOriginConstructionEngine(catalog).Evaluate(new(proposal));
        var picked = discover.EvaluatedProposal.Candidates.Where(x => x.ContributorId == "elf" &&
            (x.Identity.IntrinsicSlotId is "creatureType" or "size" or "walkingSpeedFeet" ||
             x.Identity.MechanicalDefinitionId is "trait.low-light-vision" or "trait.trance")).ToArray();
        Assert.Equal(5, picked.Length);
        var manifest = picked.Select((x, i) => new NativeOriginManifestation("origin-" + i, x.Id,
            SelectedValue: x.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic ? x.OfferedValue : null)).ToArray();
        var request = new NativeOriginConstructionRequest(proposal with { Manifestations = manifest },
            TrustedScope: new("campaign", "npc-mixed-reference"), AutoManifestDirectDefaults: false);
        var projector = new NativeOriginNpcStatblockProjector(catalog);
        var mixed = projector.PreviewVerifiedMixed(Foundation, 5, request, new NoManifestedParents());
        var npc = Statblock(mixed);
        Assert.Equal(30, npc.Values["movement.walk"].Value);
        Assert.NotNull(mixed.LowLightVision);
        Assert.True(npc.Senses?.ContainsKey("sense.darkvision") != true);
        Assert.Contains(mixed.OriginTraitBindings!, g => g.TraitId == "trait.trance");
        Assert.Null(projector.PreviewDirect(Foundation, 5, proposal).Statblock);
    }

    [Theory]
    [InlineData("construct-basic-starting-build-20261120.json", true)]
    [InlineData("construct-armored-starting-build-20261121.json", false)]
    public void ConstructUsesItsOwnOperatingProjectionAndUnknownArmorDoesNotBecomeZero(string file, bool armorCovered)
    {
        var catalog = Catalog.Value;
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(Data, "reference", file)));
        var assembly = json.RootElement.GetProperty("assembly").Deserialize<NativeConstructAssemblyRequest>(
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var proposal = new NativeOriginProposal("npc-construct-reference", NativeOriginIntent.Custom,
            new("rule.creature-origination", "construct-assembly"), [], [], []);
        var draft = new NativeConstructOriginConstructionService(catalog).Evaluate(new(new(proposal), assembly));
        var manifestations = draft.Origin.EvaluatedProposal.Candidates.Select((c, i) =>
            new NativeOriginManifestation("origin-pick-" + i, c.Id, SelectedValue:
                c.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic ? c.OfferedValue : null)).ToArray();
        var npc = new NativeOriginNpcStatblockProjector(catalog).PreviewConstruct(Foundation, 1,
            new(new(proposal with { Manifestations = manifestations }), assembly));
        var s = Statblock(npc);
        Assert.Equal("creature-type.construct", s.CreatureTypeId);
        Assert.Equal("size.medium", s.SizeId);
        Assert.True(s.Values["movement.walk"].Value > 0);
        Assert.Equal(6, s.Values["hit-points.maximum"].Value);
        if (armorCovered)
        {
            Assert.Equal(11, s.Values["ac.normal"].Value);
            Assert.NotNull(s.DefenseContributions);
        }
        else
        {
            Assert.Equal("unsupported", s.Values["ac.normal"].Status);
            Assert.Null(s.DefenseContributions);
            Assert.Contains("origin-defense-coverage-unresolved", npc.Reasons);
        }
    }
}
