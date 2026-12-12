using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEquipmentQualificationsTests
{
    [Fact]
    public void BarbarianMartialGroupCoversLongswordAndShieldsButNotTools()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var grants = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("class.barbarian", "initial")));
        Assert.Equal("resolved", grants.Status);
        Assert.True(engine.Covers(grants, "equipment.weapon.longsword").Proficient);
        Assert.True(engine.Covers(grants, "equipment.shield.shield").Proficient);
        Assert.False(engine.Covers(grants, "equipment.tool.thieves-tools").Proficient);
    }

    [Fact]
    public void CountedEquipmentChoicePreservesEveryTargetAndRejectsReplayedSource()
    {
        using var f = new Fixture();
        var resolver = new NativeEquipmentQualifications(f.Catalog);
        var life = resolver.Resolve(f.Request(new NativeEquipmentQualificationSource(
            "feature.one-mace", "life-mace")));
        var other = f.Request(new NativeEquipmentQualificationSource(
            "feature.two-weapons", "class-weapons")) with
        {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
            {
                ["class-weapons/weapons"] = ["equipment.weapon.mace", "equipment.weapon.longsword"]
            }
        };
        var result = NativeCharacterEquipmentComposer.Compose(f.Catalog, life, other, []);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(2, resolver.Covers(result.Equipment!, "equipment.weapon.mace").Provenance.Count);
        Assert.Single(resolver.Covers(result.Equipment!, "equipment.weapon.longsword").Provenance);

        var replayed = NativeCharacterEquipmentComposer.Compose(f.Catalog, life,
            f.Request(new NativeEquipmentQualificationSource("feature.sword", "life-mace")), []);
        Assert.Equal("invalid", replayed.Status);
        Assert.Contains(replayed.Issues, issue => issue.Code == "character-equipment-occurrence-duplicate");
    }

    [Fact]
    public void InvalidOrObsoleteSelectionsDoNotEraseIndependentEstablishedQualifications()
    {
        using var f = new Fixture();
        var resolver = new NativeEquipmentQualifications(f.Catalog);
        var request = f.Request(new NativeEquipmentQualificationSource("feature.sword", "fixed"),
            new NativeEquipmentQualificationSource("feature.two-weapons", "choice")) with
        {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
            {
                ["choice/weapons"] = ["equipment.weapon.mace", "equipment.weapon.mace"],
                ["choice/obsolete"] = ["equipment.weapon.mace"]
            }
        };
        var strict = resolver.Resolve(request);
        Assert.Equal("unavailable", strict.Status);
        Assert.Empty(strict.Qualifications);
        var partial = resolver.ResolveEstablished(request);
        Assert.Equal("partial", partial.Status);
        Assert.Equal("equipment.weapon.longsword", Assert.Single(partial.Qualifications).QualificationId);
        Assert.Equal("invalid", Assert.Single(partial.RequiredChoices).Status);
        Assert.Contains(partial.Issues, i => i.Code == "unexpected-equipment-selection");

        var valid = request with { SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["choice/weapons"] = ["equipment.weapon.mace", "equipment.weapon.longsword"],
            ["choice/obsolete"] = ["equipment.weapon.mace"]
        } };
        var withObsolete = resolver.ResolveEstablished(valid);
        Assert.Equal("partial", withObsolete.Status);
        Assert.Equal("resolved", Assert.Single(withObsolete.RequiredChoices).Status);
        Assert.Equal(2, withObsolete.Qualifications.Count);
        Assert.Empty(resolver.Resolve(valid).Qualifications);

        var malformed = request with { Sources = [..request.Sources,
            new NativeEquipmentQualificationSource("feature.invalid-choice", "malformed")] };
        Assert.Equal("unavailable", resolver.ResolveEstablished(malformed).Status);
        Assert.Empty(resolver.ResolveEstablished(malformed).Qualifications);
    }

    [Fact]
    public void InvalidRecompositionClearsPreviousInventoryCoverage()
    {
        using var f = new Fixture();
        var resolver = new NativeEquipmentQualifications(f.Catalog);
        var grant = resolver.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.sword", "earned")));
        NativeInventoryProjection inventory = new("resolved", [
            new("sword", "item.demo.plain-longsword", "equipment.weapon.longsword", "weapon", 3, false, true, "resolved")
        ], null, []);
        var before = NativeInventoryResolver.WithEquipmentCoverage(f.Catalog, inventory, grant, false)!;
        Assert.True(before.Items[0].EquipmentCoverage!.Proficient);
        Assert.Null(NativeInventoryResolver.WithEquipmentCoverage(f.Catalog, before, null, false)!.Items[0].EquipmentCoverage);
        Assert.Null(NativeInventoryResolver.WithEquipmentCoverage(f.Catalog, before,
            grant with { Status = "invalid" }, false)!.Items[0].EquipmentCoverage);
    }

    [Fact]
    public void InventoryCoverageDistinguishesEarnedPositiveFromCompleteNegative()
    {
        using var f = new Fixture();
        var resolver = new NativeEquipmentQualifications(f.Catalog);
        var grant = resolver.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.sword", "earned")));
        NativeInventoryProjection inventory = new("resolved", [
            new("sword", "item.demo.plain-longsword", "equipment.weapon.longsword", "weapon", 3, false, true, "resolved"),
            new("mace", null, "equipment.weapon.mace", "weapon", 1, false, true, "resolved"),
            new("tool", null, "equipment.tool.thieves-tools", "tool", 1, false, true, "resolved"),
            new("custom", null, null, null, null, null, true, "partial")
        ], null, []);
        var partial = NativeInventoryResolver.WithEquipmentCoverage(f.Catalog, inventory, grant, false)!;
        Assert.True(partial.Items[0].EquipmentCoverage!.Proficient);
        Assert.Single(partial.Items[0].EquipmentCoverage!.Provenance);
        Assert.Null(partial.Items[1].EquipmentCoverage!.Proficient);
        Assert.Null(partial.Items[2].EquipmentCoverage!.Proficient);
        Assert.Null(partial.Items[3].EquipmentCoverage);
        var complete = NativeInventoryResolver.WithVerifiedEquipmentCoverage(f.Catalog, inventory, grant)!;
        Assert.False(complete.Items[1].EquipmentCoverage!.Proficient);
        Assert.Equal("composed", complete.Items[1].EquipmentCoverage!.Scope);
        Assert.Null(NativeInventoryResolver.WithEquipmentCoverage(f.Catalog, inventory,
            grant with { Fingerprint = "stale" }, false)!.Items[0].EquipmentCoverage);
    }

    [Fact]
    public void KnownCompositionRetainsOverlappingTrainingSourcesWithoutClaimingCompleteCoverage()
    {
        using var f = new Fixture();
        var resolver = new NativeEquipmentQualifications(f.Catalog);
        var life = resolver.Resolve(f.Request(new NativeEquipmentQualificationSource("class.barbarian", "life")));
        var feature = resolver.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.sword", "feature")));
        var result = NativeCharacterEquipmentComposer.ComposeKnown(f.Catalog, life, null, [], null, feature);
        Assert.Equal("partial", result.Status);
        Assert.Equal("known-sources", result.CoverageScope);
        Assert.Null(result.Equipment);
        var established = Assert.IsType<NativeEquipmentQualificationProjection>(result.EstablishedEquipment);
        Assert.Equal("partial", established.Status);
        var knownCoverage = resolver.Covers(established with { Status = "resolved" }, "equipment.weapon.longsword");
        Assert.Equal(2, knownCoverage.Provenance.Count);
        Assert.Equal(1, knownCoverage.TrainingLevel);
        Assert.Equal("unavailable", resolver.Covers(established, "equipment.weapon.longsword").Status);
        var inventory = NativeInventoryResolver.WithEquipmentCoverage(f.Catalog,
            new("resolved", [
                new("sword", "item.demo.plain-longsword", "equipment.weapon.longsword", "weapon", 3, false, true, "resolved"),
                new("armor", null, "equipment.armor.chain-mail", "armor", 1, false, true, "resolved")
            ], null, []), established, false, "known-sources")!;
        Assert.True(inventory.Items[0].EquipmentCoverage!.Proficient);
        Assert.Equal(2, inventory.Items[0].EquipmentCoverage!.Provenance.Count);
        Assert.Null(inventory.Items[1].EquipmentCoverage!.Proficient);
        var replay = NativeCharacterEquipmentComposer.ComposeKnown(f.Catalog, life, null, [], null, life);
        Assert.Equal("invalid", replay.Status);
        Assert.Null(replay.EstablishedEquipment);
    }

    [Fact]
    public void TrainingCoversOrdinaryAndMagicItemsThroughOneBaseType()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var projection = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.sword", "minimum"),
            new NativeEquipmentQualificationSource("feature.training-advance", "advance")));
        Assert.Equal("resolved", projection.Status);
        foreach (var item in new[] { "equipment.weapon.longsword", "item.demo.plain-longsword",
            "item.demo.plus-one-longsword", "item.demo.flame-tongue-longsword" })
        {
            var result = engine.Covers(projection, item);
            Assert.Equal(4, result.TrainingLevel);
            Assert.Equal(3, result.MasteryLevel);
            Assert.Equal(2, result.Provenance.Count);
        }
        Assert.Equal(0, engine.Covers(projection, "item.demo.flame-tongue-rapier").TrainingLevel);
        Assert.Equal("unresolved", engine.Covers(projection, "item.demo.unlinked-longsword").Status);
    }

    [Fact]
    public void CountedAdvancementChoicesUseTheSameSourceAndSelectionContract()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var request = f.Request(
            new NativeEquipmentQualificationSource("feature.sword", "minimum"),
            new NativeEquipmentQualificationSource("class-feature.test.training", "advance", ClassLevel: 4));
        var pending = engine.Resolve(request);
        Assert.Equal("needs-choices", pending.Status);
        Assert.Empty(pending.Qualifications);
        var choice = Assert.Single(pending.RequiredChoices);
        Assert.Equal(2, choice.Count);
        Assert.Contains("equipment.weapon.longsword", choice.EligibleQualificationIds);
        Assert.DoesNotContain("equipment.weapon.shortbow", choice.EligibleQualificationIds);

        var chosen = request with { SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["advance/weapons"] = ["equipment.weapon.longsword", "equipment.weapon.rapier"]
        }};
        var resolved = engine.Resolve(chosen);
        Assert.Equal("resolved", resolved.Status);
        Assert.Equal(2, engine.Covers(resolved, "equipment.weapon.longsword").TrainingLevel);
        Assert.Equal(1, engine.Covers(resolved, "equipment.weapon.rapier").TrainingLevel);
        Assert.Equal(0, engine.Covers(resolved, "equipment.weapon.shortbow").TrainingLevel);

        var invalid = engine.Resolve(chosen with { SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["advance/weapons"] = ["equipment.weapon.longsword", "equipment.weapon.shortbow"]
        }});
        Assert.Equal("unavailable", invalid.Status);
        Assert.Empty(invalid.Qualifications);
        var unearned = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("class-feature.test.training", "advance", ClassLevel: 1)));
        Assert.Equal("unavailable", unearned.Status);
        Assert.Contains(unearned.Issues, x => x.Code == "unearned-equipment-training-feature");
    }

    [Fact]
    public void WeaponFamilyGrantsCoverVariantsAcrossSimpleAndMartialCategories()
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);

        var family = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.mace-family", "family")));
        Assert.Equal("resolved", family.Status);
        Assert.True(engine.Covers(family, "equipment.weapon.mace").Proficient);
        Assert.True(engine.Covers(family, "equipment.weapon.morningstar").Proficient);
        Assert.False(engine.Covers(family, "equipment.weapon.longsword").Proficient);

        // Proficiency in one physical weapon type does not confer its family.
        var oneMace = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.one-mace", "individual")));
        Assert.True(engine.Covers(oneMace, "equipment.weapon.mace").Proficient);
        Assert.False(engine.Covers(oneMace, "equipment.weapon.morningstar").Proficient);

        // Family membership and Simple/Martial are orthogonal. One mace is
        // Simple, while its Morningstar sibling is Martial.
        var simple = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.simple-weapons", "simple")));
        Assert.True(engine.Covers(simple, "equipment.weapon.mace").Proficient);
        Assert.False(engine.Covers(simple, "equipment.weapon.morningstar").Proficient);

        var overlapping = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.simple-weapons", "simple"),
            new NativeEquipmentQualificationSource("feature.mace-family", "maces")));
        Assert.Equal(2, engine.Covers(overlapping, "equipment.weapon.mace")
            .Provenance.Count);
        Assert.Single(engine.Covers(overlapping, "equipment.weapon.morningstar")
            .Provenance);

        var allWeapons = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.all-weapons", "all")));
        Assert.True(engine.Covers(allWeapons, "equipment.weapon.mace").Proficient);
        Assert.True(engine.Covers(allWeapons, "equipment.weapon.morningstar").Proficient);
        Assert.True(engine.Covers(allWeapons, "equipment.weapon.longsword").Proficient);
    }

    [Fact]
    public void SelectableWeaponFamilyExcludesUnlistedBroadGroupProficiencies()
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);
        var request = fixture.Request(
            new NativeEquipmentQualificationSource("feature.choose-mace-family", "origin"));

        var awaiting = engine.Resolve(request);
        Assert.Equal("needs-choices", awaiting.Status);
        Assert.Equal(["equipment.group.weapon.family.mace"],
            Assert.Single(awaiting.RequiredChoices).EligibleQualificationIds);
        Assert.DoesNotContain("equipment.group.weapon.all",
            Assert.Single(awaiting.RequiredChoices).EligibleQualificationIds);

        var selected = engine.Resolve(request with
        {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
            {
                ["origin/family"] = ["equipment.group.weapon.family.mace"]
            }
        });
        Assert.Equal("resolved", selected.Status);
        Assert.True(engine.Covers(selected, "equipment.weapon.mace").Proficient);
        Assert.True(engine.Covers(selected, "equipment.weapon.morningstar").Proficient);
        Assert.False(engine.Covers(selected, "equipment.weapon.longsword").Proficient);

        var tooBroad = engine.Resolve(request with
        {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
            {
                ["origin/family"] = ["equipment.group.weapon.all"]
            }
        });
        Assert.Equal("unavailable", tooBroad.Status);
        Assert.Empty(tooBroad.Qualifications);
        Assert.Contains(tooBroad.Issues, issue => issue.Code == "invalid-equipment-selection");

        var unbounded = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.unbounded-family", "origin")));
        Assert.Equal("unavailable", unbounded.Status);
        Assert.Empty(unbounded.Qualifications);
        Assert.Contains(unbounded.Issues, issue => issue.Code == "invalid-equipment-choice");
    }

    [Fact]
    public void MagicAndOrdinaryItemDefinitionsInheritTheSameBaseWeaponProficiency()
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);

        // Each test item is a distinct item *definition*, not a separate
        // equipment proficiency identity or a specific owned instance.
        var longsword = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.sword", "longsword")));
        Assert.Equal("resolved", longsword.Status);
        foreach (var item in new[]
        {
            "item.demo.plain-longsword",
            "item.demo.plus-one-longsword",
            "item.demo.flame-tongue-longsword"
        })
        {
            var coverage = engine.Covers(longsword, item);
            Assert.Equal("resolved", coverage.Status);
            Assert.True(coverage.Proficient);
            Assert.Equal(engine.Covers(longsword, "equipment.weapon.longsword").Provenance,
                coverage.Provenance);
        }

        // The same reusable magical variant on a Rapier remains a Rapier for
        // equipment qualification; a Longsword grant does not cover it.
        Assert.False(engine.Covers(longsword, "item.demo.flame-tongue-rapier").Proficient);
        Assert.False(engine.Covers(longsword, "item.demo.plus-one-mace").Proficient);

        var swordFamily = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.sword-family", "family")));
        Assert.True(engine.Covers(swordFamily, "item.demo.flame-tongue-longsword").Proficient);
        Assert.True(engine.Covers(swordFamily, "item.demo.flame-tongue-rapier").Proficient);
        Assert.False(engine.Covers(swordFamily, "item.demo.plus-one-mace").Proficient);

        // An unreconciled item lacks a verified canonical type. Never deduce
        // training from its name or its magic-variant label.
        var unknown = engine.Covers(longsword, "item.demo.unlinked-longsword");
        Assert.Equal("unresolved", unknown.Status);
        Assert.Null(unknown.Proficient);
    }

    [Fact]
    public void SpecificWeaponDoesNotConferItsEntireGroup()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var grants = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.sword", "one")));
        Assert.True(engine.Covers(grants, "equipment.weapon.longsword").Proficient);
        Assert.False(engine.Covers(grants, "equipment.weapon.rapier").Proficient);
    }

    [Fact]
    public void OverlappingAndRepeatedGrantsRemainBinaryWithProvenance()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var grants = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("class.barbarian", "initial"), new NativeEquipmentQualificationSource("feature.sword", "other"),
            new NativeEquipmentQualificationSource("feature.second-sword", "third")));
        Assert.Equal("resolved", grants.Status);
        Assert.Equal(4, grants.Qualifications.Count);
        var coverage = engine.Covers(grants, "equipment.weapon.longsword");
        Assert.Equal("resolved", coverage.Status);
        Assert.True(coverage.Proficient);
        Assert.Equal(3, coverage.Provenance.Count);
        Assert.Equal(3, coverage.Provenance.Select(p => p.SourceOccurrenceId).Distinct().Count());
    }

    [Fact]
    public void RogueThievesToolsIsNotOpenLockSkillAndDoesNotRequirePossession()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var rogue = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("class.rogue", "first")));
        Assert.True(engine.Covers(rogue, "equipment.tool.thieves-tools").Proficient);
        Assert.True(engine.Covers(rogue, "item.thieves-tools").Proficient);

        // A learned Skill is not a tool-grant source, and owning a linked item
        // does not create the qualification fact.
        var skillOnly = engine.Resolve(f.Request(new NativeEquipmentQualificationSource("feature.open-lock", "skill")));
        Assert.False(engine.Covers(skillOnly, "equipment.tool.thieves-tools").Proficient);
        var empty = engine.Resolve(f.Request());
        Assert.False(engine.Covers(empty, "item.thieves-tools").Proficient);
    }

    [Fact]
    public void GamingAndInstrumentChoicesAreLimitedToTheirOwnTypes()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var request = f.Request(new NativeEquipmentQualificationSource("feature.entertainment", "background"));
        var awaiting = engine.Resolve(request);
        Assert.Equal("needs-choices", awaiting.Status);
        Assert.Empty(awaiting.Qualifications);
        Assert.Equal(2, awaiting.RequiredChoices.Count);
        var gaming = Assert.Single(awaiting.RequiredChoices, choice =>
            choice.ChoiceKey == "background/game");
        Assert.Contains("equipment.tool.dice-set", gaming.EligibleQualificationIds);
        Assert.Contains("equipment.tool.playing-card-set", gaming.EligibleQualificationIds);
        Assert.DoesNotContain("equipment.tool.lute", gaming.EligibleQualificationIds);
        var chosen = engine.Resolve(request with {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>> {
                ["background/game"] = ["equipment.tool.dice-set"],
                ["background/music"] = ["equipment.tool.lute"]
            }
        });
        Assert.Equal("resolved", chosen.Status);
        Assert.True(engine.Covers(chosen, "equipment.tool.dice-set").Proficient);
        Assert.False(engine.Covers(chosen, "equipment.tool.playing-card-set").Proficient);
        Assert.True(engine.Covers(chosen, "equipment.tool.lute").Proficient);
        Assert.False(engine.Covers(chosen, "equipment.tool.flute").Proficient);
    }

    [Fact]
    public void SmithingAssociatedToolsDoNotConferEquipmentTraining()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        Assert.True(f.Catalog.TryGetById("competency.smithing", out var smithing));
        Assert.Equal("Smith's Tools",
            smithing!.Definition.GetProperty("associatedTools")[0].GetString());
        var grants = engine.Resolve(f.Request());
        Assert.False(engine.Covers(grants, "equipment.tool.smiths-tools").Proficient);
        // No separate prerequisite is invented for the Smithing Competency.
    }

    [Fact]
    public void MulticlassEntryUsesItsOwnAuthoredGrantList()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var grants = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("class.barbarian", "enter-later", "multiclass")));
        Assert.True(engine.Covers(grants, "equipment.shield.shield").Proficient);
        Assert.False(engine.Covers(grants, "equipment.weapon.longsword").Proficient);
        var unavailable = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.sword", "wrong-mode", "multiclass")));
        Assert.Equal("unavailable", unavailable.Status);
        Assert.Empty(unavailable.Qualifications);
    }

    [Fact]
    public void InvalidChoicesDuplicatesAndUnknownReferencesFailClosed()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var request = f.Request(new NativeEquipmentQualificationSource("feature.entertainment", "A")) with {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>> {
                ["A/game"] = ["equipment.tool.lute"],
                ["A/music"] = ["equipment.tool.lute"]
            }
        };
        var bad = engine.Resolve(request);
        Assert.Equal("unavailable", bad.Status);
        Assert.Empty(bad.Qualifications);
        Assert.Contains(bad.Issues, issue => issue.Code == "invalid-equipment-selection");
        var duplicate = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("class.rogue", "same"), new NativeEquipmentQualificationSource("feature.sword", "same")));
        Assert.Equal("unavailable", duplicate.Status);
        Assert.Contains(duplicate.Issues,
            issue => issue.Code == "invalid-equipment-source");
        Assert.Equal("unresolved",
            engine.Covers(engine.Resolve(f.Request()), "equipment.weapon.unknown").Status);
    }

    [Fact]
    public void ParentGroupsCoverChildTypesWithoutDuplicatingTraining()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var grants = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.all-tools", "generic")));
        Assert.True(engine.Covers(grants, "equipment.tool.thieves-tools").Proficient);
        Assert.True(engine.Covers(grants, "equipment.tool.dice-set").Proficient);
        Assert.True(engine.Covers(grants, "equipment.tool.lute").Proficient);
        Assert.False(engine.Covers(grants, "equipment.weapon.longsword").Proficient);
    }

    [Fact]
    public void RootGrantsAreRecognizedEvenWhenSourceAlsoHasDefinition()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var grants = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.root", "root")));
        Assert.Equal("resolved", grants.Status);
        Assert.True(engine.Covers(grants, "equipment.weapon.longsword").Proficient);
    }

    [Fact]
    public void UnapprovedConditionalGrantsNeverBecomeUnconditional()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var result = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.conditional", "conditional")));
        Assert.Equal("unavailable", result.Status);
        Assert.Empty(result.Qualifications);
        Assert.Contains(result.Issues, issue => issue.Code == "unsupported-equipment-grant");
    }

    [Fact]
    public void ExplicitTypeChoiceDoesNotAllowOtherWeaponsInItsCategory()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var request = f.Request(
            new NativeEquipmentQualificationSource("feature.gladiator", "origin"));
        var open = engine.Resolve(request);
        Assert.Equal("needs-choices", open.Status);
        Assert.Equal(["equipment.weapon.longsword"],
            Assert.Single(open.RequiredChoices).EligibleQualificationIds);
        var valid = engine.Resolve(request with
        {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
            {
                ["origin/arena"] = ["equipment.weapon.longsword"]
            }
        });
        Assert.Equal("resolved", valid.Status);
        Assert.True(engine.Covers(valid, "equipment.weapon.longsword").Proficient);
        Assert.False(engine.Covers(valid, "equipment.weapon.rapier").Proficient);

        var invalid = engine.Resolve(request with
        {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
            {
                ["origin/arena"] = ["equipment.weapon.rapier"]
            }
        });
        Assert.Equal("unavailable", invalid.Status);
        Assert.Empty(invalid.Qualifications);
    }

    [Fact]
    public void ExplicitTypeListsMustReferenceExistingMatchingTypes()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var result = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.invalid-choice", "origin")));
        Assert.Equal("unavailable", result.Status);
        Assert.Empty(result.Qualifications);
        Assert.Contains(result.Issues, issue =>
            issue.Code == "unknown-equipment-type-choice");
    }

    [Fact]
    public void ArmorQualificationsCoverTheirGroupButNotOtherArmorGroups()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var grants = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.light-armor", "armor")));
        Assert.Equal("resolved", grants.Status);
        Assert.True(engine.Covers(grants, "equipment.armor.leather").Proficient);
        Assert.False(engine.Covers(grants, "equipment.armor.chain-mail").Proficient);
    }

    [Theory]
    [InlineData("feature.ambiguous", "ambiguous-equipment-grants")]
    [InlineData("feature.malformed", "invalid-equipment-grants")]
    [InlineData("feature.unknown-block", "unsupported-equipment-grants")]
    [InlineData("feature.multiclass-only", "equipment-grants-not-reconciled")]
    public void UnreconciledSourceBlocksNeverProduceSilentEmptyOrPartialTraining(
        string sourceId, string issueCode)
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);

        // These sources deliberately contain enough plausible grant content to
        // regress into a false success if the resolver ignores an unsupported
        // field, chooses a preferred location, or falls back to a wrong mode.
        var result = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource(sourceId, "origin-1")));
        Assert.Equal("unavailable", result.Status);
        Assert.Empty(result.Qualifications);
        Assert.Contains(result.Issues, issue => issue.Code == issueCode);
        var coverage = engine.Covers(result, "equipment.weapon.longsword");
        Assert.Equal("unavailable", coverage.Status);
        Assert.Null(coverage.Proficient);
    }

    [Fact]
    public void OccurrenceAndChoiceIdsReserveTheirSeparator()
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);

        // Without this restriction, occurrence a/b + choice c collides with
        // occurrence a + choice b/c in the persisted SelectedChoices map.
        var invalidOccurrence = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.entertainment", "a/b")));
        Assert.Equal("unavailable", invalidOccurrence.Status);
        Assert.Empty(invalidOccurrence.Qualifications);
        Assert.Contains(invalidOccurrence.Issues, issue =>
            issue.Code == "invalid-equipment-source");

        var invalidChoice = engine.Resolve(fixture.Request(
            new NativeEquipmentQualificationSource("feature.slash-choice", "origin")));
        Assert.Equal("unavailable", invalidChoice.Status);
        Assert.Empty(invalidChoice.Qualifications);
        Assert.Contains(invalidChoice.Issues, issue =>
            issue.Code == "invalid-equipment-choice");
    }

    [Fact]
    public void ValidChoicesAcrossSourcesCanUseTheFullRequestBudget()
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);
        var sources = Enumerable.Range(0, 34).Select(i =>
            new NativeEquipmentQualificationSource("feature.many-choices",
                "earned-" + i)).ToArray();
        var selected = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var source in sources)
        {
            selected[source.OccurrenceId + "/game"] = ["equipment.tool.dice-set"];
            selected[source.OccurrenceId + "/music"] = ["equipment.tool.lute"];
            selected[source.OccurrenceId + "/weapon"] = ["equipment.weapon.longsword"];
        }

        // This request contains 102 legitimate selections. The overall
        // evaluation budget is larger than the old 100-selection input cap.
        var result = engine.Resolve(fixture.Request(sources) with
        {
            SelectedChoices = selected
        });
        Assert.Equal("resolved", result.Status);
        Assert.Empty(result.Issues);
        Assert.Equal(34, engine.Covers(result, "equipment.weapon.longsword")
            .Provenance.Count);
    }

    [Fact]
    public void RepeatedSourcesCannotExpandTheWorkBudgetBeyondTheRequestLimit()
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);
        var sources = Enumerable.Range(0, 67).Select(i =>
            new NativeEquipmentQualificationSource("feature.many-choices",
                "earned-" + i)).ToArray();

        // Each source is individually valid. The sum of its authored choices
        // exceeds the independent request work limit when repeated 67 times.
        var result = engine.Resolve(fixture.Request(sources));
        Assert.Equal("unavailable", result.Status);
        Assert.Empty(result.Qualifications);
        Assert.Contains(result.Issues, issue => issue.Code == "invalid-equipment-choices");
    }

    [Fact]
    public void FixedGrantOccurrencesAreAlsoBoundedAcrossRepeatedSources()
    {
        using var fixture = new Fixture();
        var engine = new NativeEquipmentQualifications(fixture.Catalog);
        var sources = Enumerable.Range(0, 91).Select(i =>
            new NativeEquipmentQualificationSource("feature.repeat-grants",
                "earned-" + i)).ToArray();

        var result = engine.Resolve(fixture.Request(sources));
        Assert.Equal("unavailable", result.Status);
        Assert.Empty(result.Qualifications);
        Assert.Contains(result.Issues, issue => issue.Code == "invalid-equipment-grants");
    }

    [Fact]
    public void InvalidCatalogGroupReferencesAreRejectedAtLoad()
    {
        Assert.Throws<NativeCatalogLoadException>(() => new Fixture("unknown"));
        Assert.Throws<NativeCatalogLoadException>(() => new Fixture("cycle"));
        Assert.Throws<NativeCatalogLoadException>(() => new Fixture("cross-category"));
    }

    [Fact]
    public void EquipmentTraitProjectionUsesSharedAncestorsOnceAndIncludesItemAndVerifiedProperties()
    {
        using var f = new Fixture(traitFixture: true);
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var result = engine.ResolveEquipmentTraits("item.demo.plus-one-longsword", 2,
            new Dictionary<string, bool> { ["two-handed"] = true },
            [new("property", "verified-grip", [new("trait.property", 2, ["two-handed"])])]);
        Assert.Equal("resolved", result.Status);
        Assert.Single(result.Traits.Single(t => t.TraitId == "trait.shared").Routes);
        Assert.Equal("locked", result.Traits.Single(t => t.TraitId == "trait.advanced").Status);
        Assert.Equal("available", result.Traits.Single(t => t.TraitId == "trait.direct").Status);
        Assert.Equal("available", result.Traits.Single(t => t.TraitId == "trait.item").Status);
        Assert.Equal("available", result.Traits.Single(t => t.TraitId == "trait.property").Status);
        Assert.Equal("unresolved", engine.ResolveEquipmentTraits("item.demo.unlinked-longsword",
            2, new Dictionary<string, bool>()).Status);
    }

    [Fact]
    public void EquipmentTraitProjectionRejectsUnknownTraitInsteadOfReturningPartialEntitlements()
    {
        using var f = new Fixture(traitFixture: true);
        var result = new NativeEquipmentQualifications(f.Catalog).ResolveEquipmentTraits(
            "equipment.weapon.longsword", 2, new Dictionary<string, bool>(),
            [new("property", "verified", [new("trait.missing")])]);
        Assert.Equal("unresolved", result.Status);
        Assert.Empty(result.Traits);
    }

    [Theory]
    [InlineData("trait-unknown")]
    [InlineData("trait-cycle")]
    public void CatalogRejectsInvalidCanonicalTraitGraphs(string invalid)
    {
        var error = Assert.Throws<NativeCatalogLoadException>(() =>
        {
            using var fixture = new Fixture(invalid, traitFixture: true);
        });
        Assert.Equal("invalid_trait_reference", error.ReasonCode);
    }

    [Fact]
    public void NumericalGrantsUseHighestFloorAndDistinctAdvancementsPerType()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var resolved = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.sword", "ordinary"),
            new NativeEquipmentQualificationSource("feature.training-floor", "floor"),
            new NativeEquipmentQualificationSource("feature.training-advance", "advance")));
        Assert.Equal("resolved", resolved.Status);
        var result = engine.Covers(resolved, "equipment.weapon.longsword");
        Assert.Equal(5, result.TrainingLevel);
        Assert.Equal(4, result.MasteryLevel);
        Assert.True(result.Proficient);
        Assert.Equal(3, result.Provenance.Count);
        Assert.Equal(2, engine.Covers(resolved, "equipment.weapon.rapier").TrainingLevel);
        Assert.Equal(0, engine.Covers(resolved, "equipment.weapon.mace").TrainingLevel);
    }

    [Fact]
    public void OneAdvancementSelectedThroughOverlappingGroupsAppliesOnlyOncePerType()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var resolved = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.training-overlap", "choice")) with
        {
            SelectedChoices = new Dictionary<string, IReadOnlyList<string>>
            {
                ["choice/groups"] = ["equipment.group.weapon.martial", "equipment.group.weapon.family.sword"]
            }
        });
        Assert.Equal("resolved", resolved.Status);
        var result = engine.Covers(resolved, "equipment.weapon.longsword");
        Assert.Equal(2, result.TrainingLevel);
        Assert.Single(result.Provenance);
    }

    [Fact]
    public void ConflictingMinimumAndAdvancementAreRejected()
    {
        using var f = new Fixture();
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var result = engine.Resolve(f.Request(new NativeEquipmentQualificationSource(
            "feature.training-invalid", "invalid")));
        Assert.Equal("unavailable", result.Status);
        Assert.Contains(result.Issues, x => x.Code == "invalid-equipment-training-amount");
        Assert.Empty(result.Qualifications);
    }

    [Fact]
    public void NumericalTrainingProfileResolvesInheritedTraitsFromEarnedGrants()
    {
        using var f = new Fixture(traitFixture: true);
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var request = f.Request(
            new NativeEquipmentQualificationSource("feature.sword", "ordinary"),
            new NativeEquipmentQualificationSource("feature.training-advance", "advance"));
        var profile = engine.DescribeTraining(engine.Resolve(request),
            "item.demo.plus-one-longsword");
        Assert.Equal(4, profile.Coverage.TrainingLevel);
        Assert.Equal("available", profile.Traits.Traits.Single(t => t.TraitId == "trait.shared").Status);
        Assert.Equal("available", profile.Traits.Traits.Single(t => t.TraitId == "trait.advanced").Status);
        var untrained = engine.DescribeTraining(engine.Resolve(f.Request()),
            "item.demo.plus-one-longsword");
        Assert.Equal("locked", untrained.Traits.Traits.Single(t => t.TraitId == "trait.shared").Status);
        var stale = engine.DescribeTraining(engine.Resolve(request with { Fingerprint = "stale" }),
            "item.demo.plus-one-longsword");
        Assert.Equal("unresolved", stale.Traits.Status);
        Assert.Empty(stale.Traits.Traits);
    }

    [Fact]
    public void RecompositionPreservesIndirectMasteryAccessThroughIndependentTrainingSources()
    {
        // Use only the established baseline class, feature, advancement and
        // nested equipment grants in this fixture. No direct class trait or
        // new trait-granting source is introduced.
        using var f = new Fixture(traitFixture: true);
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var classGrant = new NativeEquipmentQualificationSource("class.barbarian", "initial");
        var directTraining = new NativeEquipmentQualificationSource("feature.sword", "specific");
        var advancement = new NativeEquipmentQualificationSource("feature.training-advance", "advance");

        NativeEquipmentTrainingProfile Profile(params NativeEquipmentQualificationSource[] sources) =>
            engine.DescribeTraining(engine.Resolve(f.Request(sources)), "item.demo.plus-one-longsword");
        var all = Profile(classGrant, directTraining, advancement);
        Assert.Equal(4, all.Coverage.TrainingLevel);
        Assert.Equal(3, all.Coverage.Provenance.Count);
        var advanced = Assert.Single(all.Traits.Traits, t => t.TraitId == "trait.advanced");
        Assert.Equal("available", advanced.Status);
        Assert.Equal("trait.shared", Assert.Single(advanced.Routes).RootTraitId);
        Assert.Equal("available", Assert.Single(all.Traits.Traits, t => t.TraitId == "trait.direct").Status);

        // Either qualification route supplies the same proficiency floor.
        // Losing one does not duplicate or revoke the applicable mastery.
        foreach (var retained in new[] { classGrant, directTraining })
        {
            var recomposed = Profile(retained, advancement);
            Assert.Equal(4, recomposed.Coverage.TrainingLevel);
            Assert.Equal(2, recomposed.Coverage.Provenance.Count);
            var trait = Assert.Single(recomposed.Traits.Traits, t => t.TraitId == "trait.advanced");
            Assert.Equal("available", trait.Status);
            Assert.Equal("trait.shared", Assert.Single(trait.Routes).RootTraitId);
        }

        var noAdvancement = Profile(classGrant, directTraining);
        Assert.Equal(1, noAdvancement.Coverage.TrainingLevel);
        Assert.Equal("locked", Assert.Single(noAdvancement.Traits.Traits, t => t.TraitId == "trait.shared").Status);
        Assert.Equal("locked", Assert.Single(noAdvancement.Traits.Traits, t => t.TraitId == "trait.advanced").Status);
        Assert.Equal("available", Assert.Single(noAdvancement.Traits.Traits, t => t.TraitId == "trait.direct").Status);
    }

    [Fact]
    public void RetainedCraftingPropertiesContributeCanonicalTraitsAndTheirDescendants()
    {
        using var f = new Fixture(traitFixture: true);
        var engine = new NativeEquipmentQualifications(f.Catalog);
        var training = engine.Resolve(f.Request(
            new NativeEquipmentQualificationSource("feature.sword", "minimum"),
            new NativeEquipmentQualificationSource("feature.training-advance", "advance")));
        NativeCraftingReference Ref(string id) => new(id, f.Catalog.RulesetId, f.Catalog.Fingerprint);
        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalUsage(f.Catalog, "trait.material-test", out _));
        var property = new NativeCraftingProperty("retained-edge", Ref("trait.material-test"), "forge");
        var product = new NativeCraftingProduct("product", Ref("item.demo.plus-one-longsword"),
            1, NativeCraftingProductKind.Final, [property], []);
        var holding = new NativeCraftingExistingItem("holding", 1, product);
        var heavy = engine.DescribeResolvedEquipment(training, product.Definition.DefinitionId,
            new(Heavy: true, RequiredHands: 1, HandsUsed: 2), holding);
        Assert.Equal("resolved", heavy.Traits.Status);
        Assert.Equal("available", heavy.Traits.Traits.Single(t => t.TraitId == "trait.material-test").Status);
        var child = heavy.Traits.Traits.Single(t => t.TraitId == "trait.material-leverage");
        Assert.Equal("available", child.Status);
        Assert.Equal("retained-edge", Assert.Single(child.Routes).OccurrenceId);

        var unqualified = engine.DescribeResolvedEquipment(training, product.Definition.DefinitionId,
            new(Heavy: true, RequiredHands: 1, HandsUsed: 2), holding with { Product = product with
            {
                Properties = [new("unqualified", Ref("trait.origin-only"), "forge"),
                    new("mastery", Ref("trait.mastery-only"), "forge")]
            }});
        Assert.Equal("resolved", unqualified.Traits.Status);
        Assert.DoesNotContain(unqualified.Traits.Traits, t => t.TraitId is
            "trait.origin-only" or "trait.unqualified-child" or "trait.mastery-only");

        var oneHand = engine.DescribeResolvedEquipment(training, product.Definition.DefinitionId,
            new(Heavy: true, RequiredHands: 1, HandsUsed: 1), holding);
        Assert.Equal("inapplicable", oneHand.Traits.Traits.Single(t => t.TraitId == "trait.material-leverage").Status);
        var unknown = engine.DescribeResolvedEquipment(training, product.Definition.DefinitionId,
            new(), holding);
        Assert.Equal("unresolved", unknown.Traits.Traits.Single(t => t.TraitId == "trait.material-leverage").Status);

        var lost = engine.DescribeResolvedEquipment(training, product.Definition.DefinitionId,
            new(Heavy: true, HandsUsed: 2),
            holding with { Product = product with { Properties = [] } });
        Assert.DoesNotContain(lost.Traits.Traits, t => t.TraitId == "trait.material-test");
        var stale = engine.DescribeResolvedEquipment(training, product.Definition.DefinitionId,
            new(), holding with { Product = product with
            {
                Properties = [property with { Definition = property.Definition with { Revision = "stale" } }]
            }});
        Assert.Equal("unresolved", stale.Traits.Status);
        Assert.Empty(stale.Traits.Traits);
    }

    [Fact]
    public void HandlingDistinguishesRequiredHandsFromActualGripAndUnknownFromFalse()
    {
        Assert.True(new NativeEquipmentHandlingFacts(RequiredHands: 1, HandsUsed: 2)
            .TryResolve(out var facts));
        Assert.False(facts["equipment.handling.two-hands-required"]);
        Assert.True(facts["equipment.handling.two-handed-grip"]);
        Assert.False(facts["equipment.handling.one-handed-grip"]);
        Assert.False(facts.ContainsKey("equipment.handling.heavy"));
        Assert.False(new NativeEquipmentHandlingFacts(RequiredHands: 2, HandsUsed: 1).TryResolve(out _));
        Assert.False(new NativeEquipmentHandlingFacts(Heavy: true, Light: true).TryResolve(out _));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(),
            "rules-core-equip-qualifications-" + Guid.NewGuid().ToString("N"));

        public NativeCatalogSnapshot Catalog { get; }

        public Fixture(string? invalid = null, bool traitFixture = false)
        {
            var package = Path.Combine(_root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            var equipment = """
                {
                  "equipmentGroups": [
                    {"id":"equipment.group.weapon.all","name":"Weapons","kind":"equipment-group","equipmentCategory":"weapon"},
                    {"id":"equipment.group.weapon.simple","name":"Simple Weapons","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                    {"id":"equipment.group.weapon.martial","name":"Martial Weapons","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                    {"id":"equipment.group.weapon.melee","name":"Melee Weapons","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                    {"id":"equipment.group.weapon.ranged","name":"Ranged Weapons","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                    {"id":"equipment.group.weapon.family.mace","name":"Maces","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                    {"id":"equipment.group.weapon.family.sword","name":"Swords","kind":"equipment-group","equipmentCategory":"weapon","parentGroupIds":["equipment.group.weapon.all"]},
                    {"id":"equipment.group.armor.light","name":"Light Armor","kind":"equipment-group","equipmentCategory":"armor"},
                    {"id":"equipment.group.armor.heavy","name":"Heavy Armor","kind":"equipment-group","equipmentCategory":"armor"},
                    {"id":"equipment.group.shield.all","name":"Shields","kind":"equipment-group","equipmentCategory":"shield"},
                    {"id":"equipment.group.tool.all","name":"Tools","kind":"equipment-group","equipmentCategory":"tool"},
                    {"id":"equipment.group.tool.gaming-set","name":"Gaming Sets","kind":"equipment-group","equipmentCategory":"tool","parentGroupIds":["equipment.group.tool.all"]},
                    {"id":"equipment.group.tool.musical-instrument","name":"Instruments","kind":"equipment-group","equipmentCategory":"tool","parentGroupIds":["equipment.group.tool.all"]}
                  ],
                  "equipmentTypes": [
                    {"id":"equipment.weapon.longsword","name":"Longsword","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.martial","equipment.group.weapon.family.sword","equipment.group.weapon.melee"]},
                    {"id":"equipment.weapon.rapier","name":"Rapier","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.martial","equipment.group.weapon.family.sword","equipment.group.weapon.melee"]},
                    {"id":"equipment.weapon.shortbow","name":"Shortbow","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.simple","equipment.group.weapon.ranged"]},
                    {"id":"equipment.weapon.mace","name":"Mace","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.simple","equipment.group.weapon.family.mace","equipment.group.weapon.melee"]},
                    {"id":"equipment.weapon.morningstar","name":"Morningstar","kind":"equipment-type","equipmentCategory":"weapon","groupIds":["equipment.group.weapon.martial","equipment.group.weapon.family.mace","equipment.group.weapon.melee"]},
                    {"id":"equipment.shield.shield","name":"Shield","kind":"equipment-type","equipmentCategory":"shield","groupIds":["equipment.group.shield.all"]},
                    {"id":"equipment.armor.leather","name":"Leather Armor","kind":"equipment-type","equipmentCategory":"armor","groupIds":["equipment.group.armor.light"]},
                    {"id":"equipment.armor.chain-mail","name":"Chain Mail","kind":"equipment-type","equipmentCategory":"armor","groupIds":["equipment.group.armor.heavy"]},
                    {"id":"equipment.tool.thieves-tools","name":"Thieves' Tools","kind":"equipment-type","equipmentCategory":"tool","groupIds":["equipment.group.tool.all"]},
                    {"id":"equipment.tool.smiths-tools","name":"Smith's Tools","kind":"equipment-type","equipmentCategory":"tool","groupIds":["equipment.group.tool.all"]},
                    {"id":"equipment.tool.dice-set","name":"Dice Set","kind":"equipment-type","equipmentCategory":"tool","groupIds":["equipment.group.tool.gaming-set"]},
                    {"id":"equipment.tool.playing-card-set","name":"Playing Cards","kind":"equipment-type","equipmentCategory":"tool","groupIds":["equipment.group.tool.gaming-set"]},
                    {"id":"equipment.tool.lute","name":"Lute","kind":"equipment-type","equipmentCategory":"tool","groupIds":["equipment.group.tool.musical-instrument"]},
                    {"id":"equipment.tool.flute","name":"Flute","kind":"equipment-type","equipmentCategory":"tool","groupIds":["equipment.group.tool.musical-instrument"]}
                  ]
                }
                """;
            if (invalid == "unknown")
                equipment = equipment.Replace("\"equipment.group.weapon.family.sword\",\"equipment.group.weapon.melee\"]",
                    "\"equipment.group.weapon.missing\"]", StringComparison.Ordinal);
            if (invalid == "cycle")
                equipment = equipment.Replace(
                    "\"equipment.group.tool.all\",\"name\":\"Tools\",\"kind\":\"equipment-group\",\"equipmentCategory\":\"tool\"",
                    "\"equipment.group.tool.all\",\"name\":\"Tools\",\"kind\":\"equipment-group\",\"equipmentCategory\":\"tool\",\"parentGroupIds\":[\"equipment.group.tool.gaming-set\"]",
                    StringComparison.Ordinal);
            if (invalid == "cross-category")
                equipment = equipment.Replace(
                    "\"equipment.group.weapon.family.sword\",\"equipment.group.weapon.melee\"]",
                    "\"equipment.group.armor.light\"]", StringComparison.Ordinal);
            if (traitFixture)
            {
                var json = System.Text.Json.Nodes.JsonNode.Parse(equipment)!;
                json["equipmentGroups"]!.AsArray()[0]!["traitGrants"] =
                    System.Text.Json.Nodes.JsonNode.Parse("""[{"traitId":"trait.shared","requiredTrainingLevel":2}]""");
                json["equipmentTypes"]!.AsArray()[0]!["traitGrants"] =
                    System.Text.Json.Nodes.JsonNode.Parse("""[{"traitId":"trait.direct"}]""");
                equipment = json.ToJsonString();
            }
            File.WriteAllText(Path.Combine(native, "equipment.json"), equipment);
            File.WriteAllText(Path.Combine(native, "sources.json"),
                """
                {"definitions":[
                  {"id":"class.barbarian","name":"Barbarian","kind":"class","definition":{
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"sword-group","targetId":"equipment.group.weapon.martial"},
                      {"id":"simple-group","targetId":"equipment.group.weapon.simple"},
                      {"id":"shield","targetId":"equipment.group.shield.all"}
                    ],"multiclassFixed":[{"id":"shield","targetId":"equipment.group.shield.all"}]}}},
                  {"id":"class.rogue","name":"Rogue","kind":"class","definition":{
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"tools","targetId":"equipment.tool.thieves-tools"}]}}},
                  {"id":"feature.choose-mace-family","name":"Choose Mace Family","kind":"feature",
                    "equipmentTrainingGrants":{"choices":[
                      {"id":"family","count":1,"fromCategory":"weapon",
                       "selectionKind":"equipment-group",
                       "fromGroupIds":["equipment.group.weapon.family.mace"]}]}},
                  {"id":"feature.unbounded-family","name":"Unrestricted Group Choice","kind":"feature",
                    "equipmentTrainingGrants":{"choices":[
                      {"id":"family","count":1,"fromCategory":"weapon",
                       "selectionKind":"equipment-group"}]}},
                  {"id":"class-feature.test.training","name":"Training","kind":"classFeature",
                   "parentClass":"class.barbarian","classLevel":2,"definition":{
                    "equipmentTrainingGrants":{"choices":[
                     {"id":"weapons","countByClassLevel":[[2,1],[4,2]],"fromCategory":"weapon",
                      "fromGroupIds":["equipment.group.weapon.family.sword"],"advancement":1}]}}},
                  {"id":"feature.training-floor","name":"Training Floor","kind":"feature","equipmentTrainingGrants":{"fixed":[
                    {"id":"floor","targetId":"equipment.group.weapon.family.sword","minimumLevel":2}]}},
                  {"id":"feature.training-advance","name":"Training Advance","kind":"feature","equipmentTrainingGrants":{"fixed":[
                    {"id":"advance","targetId":"equipment.weapon.longsword","advancement":3}]}},
                  {"id":"feature.training-overlap","name":"Training Overlap","kind":"feature","equipmentTrainingGrants":{"choices":[
                    {"id":"groups","count":2,"fromCategory":"weapon","selectionKind":"equipment-group",
                     "fromGroupIds":["equipment.group.weapon.martial","equipment.group.weapon.family.sword"],"advancement":2}]}},
                  {"id":"feature.training-invalid","name":"Invalid Training","kind":"feature","equipmentTrainingGrants":{"fixed":[
                    {"id":"invalid","targetId":"equipment.weapon.longsword","minimumLevel":1,"advancement":1}]}},
                  {"id":"feature.sword-family","name":"Sword Family Training","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"swords","targetId":"equipment.group.weapon.family.sword"}]}},
                  {"id":"feature.mace-family","name":"Mace Family Training","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"maces","targetId":"equipment.group.weapon.family.mace"}]}},
                  {"id":"feature.one-mace","name":"Mace Training","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"mace","targetId":"equipment.weapon.mace"}]}},
                  {"id":"feature.simple-weapons","name":"Simple Weapon Training","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"simple","targetId":"equipment.group.weapon.simple"}]}},
                  {"id":"feature.all-weapons","name":"All Weapon Training","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"all","targetId":"equipment.group.weapon.all"}]}},
                  {"id":"feature.sword","name":"Sword Training","kind":"feature","equipmentTrainingGrants":{"fixed":[
                    {"id":"sword","targetId":"equipment.weapon.longsword"}]}},
                  {"id":"feature.second-sword","name":"More Sword Training","kind":"feature","equipmentTrainingGrants":{"fixed":[
                    {"id":"another-sword","targetId":"equipment.weapon.longsword"}]}},
                  {"id":"feature.all-tools","name":"Every Tool","kind":"feature","equipmentTrainingGrants":{"fixed":[
                    {"id":"all","targetId":"equipment.group.tool.all"}]}},
                  {"id":"feature.root","name":"Root Grant with Definition","kind":"feature",
                    "definition":{"note":"This is not the grant block"},
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"sword","targetId":"equipment.weapon.longsword"}]}},
                  {"id":"feature.conditional","name":"Conditional Grant","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"sword","targetId":"equipment.weapon.longsword",
                       "condition":{"requires":"unverified"}}]}},
                  {"id":"feature.gladiator","name":"Gladiator","kind":"feature","equipmentTrainingGrants":{"choices":[
                    {"id":"arena","count":1,"fromCategory":"weapon",
                     "fromTypeIds":["equipment.weapon.longsword"]}]}},
                  {"id":"feature.two-weapons","name":"Two Weapon Qualifications","kind":"feature","equipmentTrainingGrants":{"choices":[
                    {"id":"weapons","count":2,"fromCategory":"weapon"}]}},
                  {"id":"feature.invalid-choice","name":"Invalid Weapon Choice","kind":"feature","equipmentTrainingGrants":{"choices":[
                    {"id":"arena","count":1,"fromCategory":"weapon",
                     "fromTypeIds":["equipment.weapon.unknown"]}]}},
                  {"id":"feature.light-armor","name":"Light Armor Training","kind":"feature","equipmentTrainingGrants":{"fixed":[
                    {"id":"light","targetId":"equipment.group.armor.light"}]}},
                  {"id":"feature.ambiguous","name":"Ambiguous Grant Location","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"sword","targetId":"equipment.weapon.longsword"}]},
                    "definition":{"equipmentTrainingGrants":{"fixed":[
                      {"id":"other","targetId":"equipment.weapon.rapier"}]}}},
                  {"id":"feature.malformed","name":"Malformed Root Grants","kind":"feature",
                    "equipmentTrainingGrants":[]},
                  {"id":"feature.unknown-block","name":"Unsupported Future Grants","kind":"feature",
                    "equipmentTrainingGrants":{"fixed":[
                      {"id":"sword","targetId":"equipment.weapon.longsword"}],
                      "conditionalFixed":[{"id":"conditional","targetId":"equipment.weapon.rapier"}]}},
                  {"id":"feature.multiclass-only","name":"No Standard Grants","kind":"feature",
                    "equipmentTrainingGrants":{"multiclassFixed":[
                      {"id":"sword","targetId":"equipment.weapon.longsword"}]}},
                  {"id":"feature.slash-choice","name":"Ambiguous Choice Key","kind":"feature",
                    "equipmentTrainingGrants":{"choices":[
                      {"id":"game/dice","count":1,"fromCategory":"tool",
                       "fromGroupIds":["equipment.group.tool.gaming-set"]}]}},
                  {"id":"feature.many-choices","name":"Several Qualifications","kind":"feature",
                    "equipmentTrainingGrants":{"choices":[
                      {"id":"game","count":1,"fromCategory":"tool","fromGroupIds":["equipment.group.tool.gaming-set"]},
                      {"id":"music","count":1,"fromCategory":"tool","fromGroupIds":["equipment.group.tool.musical-instrument"]},
                      {"id":"weapon","count":1,"fromCategory":"weapon"}]}},
                  {"id":"feature.open-lock","name":"Open Lock Skill","kind":"feature","equipmentTrainingGrants":{"fixed":[]}},
                  {"id":"feature.entertainment","name":"Entertainment","kind":"feature","equipmentTrainingGrants":{"choices":[
                    {"id":"game","count":1,"fromCategory":"tool","fromGroupIds":["equipment.group.tool.gaming-set"]},
                    {"id":"music","count":1,"fromCategory":"tool","fromGroupIds":["equipment.group.tool.musical-instrument"]}
                  ]}},
                  {"id":"skill.open-lock","name":"Open Lock","kind":"skill"},
                  {"id":"competency.smithing","name":"Smithing","kind":"competency","associatedTools":["Smith's Tools"]},
                  {"id":"item.thieves-tools","name":"Owned Thieves' Tools","kind":"item","equipmentTypeId":"equipment.tool.thieves-tools"},
                  {"id":"item.demo.plain-longsword","name":"Test Longsword","kind":"item",
                   "equipmentTypeId":"equipment.weapon.longsword"},
                  {"id":"item.demo.plus-one-longsword","name":"Test +1 Longsword","kind":"item",
                   "equipmentTypeId":"equipment.weapon.longsword"},
                  {"id":"item.demo.flame-tongue-longsword","name":"Test Flame Tongue Longsword","kind":"item",
                   "equipmentTypeId":"equipment.weapon.longsword"},
                  {"id":"item.demo.flame-tongue-rapier","name":"Test Flame Tongue Rapier","kind":"item",
                   "equipmentTypeId":"equipment.weapon.rapier"},
                  {"id":"item.demo.plus-one-mace","name":"Test +1 Mace","kind":"item",
                   "equipmentTypeId":"equipment.weapon.mace"},
                  {"id":"item.demo.unlinked-longsword","name":"Unreconciled Test Longsword","kind":"item"}
                ]}
                """);
            if (traitFixture)
            {
                var traitJson = """
                    [
                      {"id":"trait.shared","name":"Shared","kind":"trait","traitGrants":[{"traitId":"trait.advanced","requiredTrainingLevel":3}]},
                      {"id":"trait.advanced","name":"Advanced","kind":"trait"},
                      {"id":"trait.direct","name":"Direct","kind":"trait"},
                      {"id":"trait.item","name":"Item","kind":"trait"},
                      {"id":"trait.property","name":"Property","kind":"trait"},
                      {"id":"trait.material-test","name":"Material Test","kind":"trait","traitCategory":"equipment-property","traitGrants":[
                        {"traitId":"trait.material-leverage","requiredTrainingLevel":3,
                         "requiredFactIds":["equipment.handling.heavy","equipment.handling.two-handed-grip"]}]},
                      {"id":"trait.material-leverage","name":"Material Leverage","kind":"trait"},
                      {"id":"trait.origin-only","name":"Origin Only","kind":"trait","traitGrants":[{"traitId":"trait.unqualified-child"}]},
                      {"id":"trait.unqualified-child","name":"Unqualified Child","kind":"trait"},
                      {"id":"trait.mastery-only","name":"Mastery Only","kind":"trait","traitCategory":"equipment-mastery"}
                    ]
                    """;
                if (invalid == "trait-unknown")
                    traitJson = traitJson.Replace("trait.advanced", "trait.missing", StringComparison.Ordinal)
                        .Replace("\"id\":\"trait.missing\"", "\"id\":\"trait.advanced\"", StringComparison.Ordinal);
                if (invalid == "trait-cycle")
                    traitJson = traitJson.Replace("\"traitId\":\"trait.advanced\"",
                        "\"traitId\":\"trait.shared\"", StringComparison.Ordinal);
                File.WriteAllText(Path.Combine(native, "traits.json"), traitJson);
                // Structural shared-use fixture only: no new Origin offer or effect receiver.
                File.WriteAllText(Path.Combine(native, "origin-usage.json"), """
                    {"id":"rule.creature-origination","name":"Origin usage","kind":"rule",
                     "biologicalTransmission":{"genes":{"trait.material-test":{"id":"material-test"},
                     "trait.origin-only":{"id":"origin-only"}}}}
                    """);
                var path = Path.Combine(native, "sources.json");
                var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
                var item = json["definitions"]!.AsArray().Single(n =>
                    n!["id"]!.GetValue<string>() == "item.demo.plus-one-longsword")!;
                item["traitGrants"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"traitId":"trait.item"}]""");
                File.WriteAllText(path, json.ToJsonString());
            }
            // A valid source repeated many times must still respect the total
            // work budget. Generate this fixture rather than authoring eleven
            // identical JSON records into every test case.
            var repeatedGrants = Enumerable.Range(1, 11).Select(i => new
            {
                id = "repeat-" + i,
                targetId = "equipment.weapon.longsword"
            }).ToArray();
            File.WriteAllText(Path.Combine(native, "repeat-grants.json"),
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    id = "feature.repeat-grants",
                    name = "Repeating Grant",
                    kind = "feature",
                    equipmentTrainingGrants = new Dictionary<string, object>
                    {
                        ["fixed"] = repeatedGrants
                    }
                }));
            Catalog = NativeCatalogLoader.Load(
                NativeRulesetLayout.Resolve(_root, "first-party-001"));
        }

        public NativeEquipmentQualificationRequest Request(
            params NativeEquipmentQualificationSource[] sources) =>
            new("first-party-001", Catalog.Fingerprint, sources);

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
    }
}
