using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Host.Tests;

public sealed class NativeCatalogTests
{
    [Fact]
    public void LightShieldSearchPreservesTheLegacyInventoryIdentity()
    {
        var catalog = NativeCatalogLoader.Load(RepositoryLocation());
        var lightShield = Assert.Single(catalog.Search("Light Shield", "item").Items);
        Assert.Equal("Light Shield", lightShield.Name);
        Assert.Equal("baseitem.shield", lightShield.Id);
        Assert.Equal(lightShield, Assert.Single(catalog.Search("Shield", "item", limit: 100).Items,
            item => item.Id == "baseitem.shield"));
    }

    [Fact]
    public void ApprovedPackageLoadsAllNativeRecords()
    {
        var location = RepositoryLocation();
        var catalog = NativeCatalogLoader.Load(location);
        var expected = ReadNativeInventory(location.NativeDirectory);
        Assert.NotEmpty(expected);
        Assert.Equal("first-party-001", catalog.RulesetId);
        Assert.Equal(1, catalog.SchemaVersion);
        Assert.Equal(expected.Count, catalog.Count);
        foreach (var group in expected.GroupBy(e => e.Kind, StringComparer.OrdinalIgnoreCase))
            Assert.Equal(group.Count(), catalog.CountByCategory(group.Key));
        Assert.Equal(expected.Select(e => e.Kind).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            catalog.CountsByCategory.Count);
        Assert.Equal(64, catalog.Fingerprint.Length);
        Assert.True(catalog.TryGetById("condition.wet", out var wet));
        Assert.Equal("Wet", wet!.Name);
        Assert.Equal("native/conditions.json", wet.SourcePath);
        Assert.Equal(JsonValueKind.Array, wet.Definition.GetProperty("effects").ValueKind);
        Assert.True(catalog.TryGetById("rule.conditions", out var chapter));
        Assert.Equal("native/rules/conditions.json", chapter!.SourcePath);
        Assert.False(catalog.TryGetById("_meta", out _));
        Assert.False(catalog.TryGetById("size.fine", out _));
    }

    [Fact]
    public void IndependentlyCalculableNativeSkillsHaveGoverningAbilities()
    {
        var catalog = NativeCatalogLoader.Load(RepositoryLocation());
        var abilities = new[] { "strength", "dexterity", "constitution", "intelligence",
            "wisdom", "charisma" };
        var skills = NativeTrainingPresentationCatalog.Read(catalog)
            .Where(entry => entry.Kind == "skill" && entry.ComponentIds.Count == 0).ToArray();
        Assert.NotEmpty(skills);
        foreach (var skill in skills)
        {
            Assert.False(skill.SupportsRanks);
            Assert.Contains(skill.GoverningAbility, abilities);
        }
    }

    [Fact]
    public void NativeTrainingUsageDescriptionsMatchAuthoredCatalog()
    {
        var catalog = NativeCatalogLoader.Load(RepositoryLocation());
        var training = NativeTrainingPresentationCatalog.Read(catalog);
        Assert.Contains(training, entry => entry.Kind == "skill");
        Assert.Contains(training, entry => entry.Kind == "skill-family");
        Assert.Contains(training, entry => entry.Kind == "competency");
        foreach (var entry in training)
        {
            Assert.NotNull(entry.Description);
            Assert.NotEmpty(entry.Description!);
            Assert.All(entry.Description!, paragraph => Assert.False(string.IsNullOrWhiteSpace(paragraph)));
            Assert.True(catalog.TryGetById(entry.Id, out var definition));
            Assert.Equal(definition!.Definition.GetProperty("description").EnumerateArray()
                .Select(item => item.GetString()), entry.Description);
        }
    }

    [Fact]
    public void NativeCompetencyPresentationExposesTaskAssociationsWithoutFixedAbilities()
    {
        var catalog = NativeCatalogLoader.Load(RepositoryLocation());
        var abilities = new[] { "strength", "dexterity", "constitution", "intelligence",
            "wisdom", "charisma" };
        var training = NativeTrainingPresentationCatalog.Read(catalog);
        var competencies = training.Where(entry => entry.Kind == "competency").ToArray();
        Assert.NotEmpty(competencies);
        foreach (var entry in competencies)
        {
            Assert.Null(entry.GoverningAbility);
            Assert.NotNull(entry.AssociatedAbilities);
            Assert.NotEmpty(entry.AssociatedAbilities!);
            Assert.All(entry.AssociatedAbilities!, ability => Assert.Contains(ability, abilities));
            Assert.Equal(entry.AssociatedAbilities!.Count, entry.AssociatedAbilities.Distinct().Count());
            Assert.True(catalog.TryGetById(entry.Id, out var definition));
            Assert.Equal(definition!.Definition.GetProperty("associatedAbilities").EnumerateArray()
                .Select(item => item.GetString()), entry.AssociatedAbilities);
            Assert.Equal(definition.Definition.GetProperty("associatedTools").EnumerateArray()
                .Select(item => item.GetString()), entry.AssociatedTools);
        }
        Assert.All(training.Where(entry => entry.Kind != "competency"), entry =>
        {
            Assert.Null(entry.AssociatedAbilities);
            Assert.Null(entry.AssociatedTools);
        });
    }

    [Fact]
    public void ConstructComponentPathSuppliesStableCatalogIdentity()
    {
        using var f = new Fixture();
        f.Native("origination/construct-assembly/components/control/control-module.json",
            """{"name":"Control module","powerDemand":1,"provides":["control"]}""");
        var catalog = f.Load();
        Assert.Single(catalog.Search(category: "construct-component").Items);
        Assert.True(catalog.TryGetById("construct-component.control-module", out var component));
        Assert.Equal("construct-component", component!.Category);
        Assert.Equal("Control module", component.Name);
        Assert.Equal("native/origination/construct-assembly/components/control/control-module.json",
            component.SourcePath);
        Assert.Equal("construct-component.control-module",
            component.Definition.GetProperty("id").GetString());
        Assert.Equal("construct-component",
            component.Definition.GetProperty("kind").GetString());
        Assert.Equal("control",
            component.Definition.GetProperty("componentCategory").GetString());
        Assert.Equal(1, component.Definition.GetProperty("powerDemand").GetInt32());
    }

    [Fact]
    public void ConstructComponentPathRejectsConflictingOrInvalidAuthoredMetadata()
    {
        using var mismatch = new Fixture();
        mismatch.Native("origination/construct-assembly/components/control/eye.json",
            """{"id":"construct-component.other","name":"Eye"}""");
        Assert.Equal("invalid_native_json", Failure(mismatch).ReasonCode);

        using var categoryMismatch = new Fixture();
        categoryMismatch.Native("origination/construct-assembly/components/sensing/eye.json",
            """{"name":"Eye","componentCategory":"control"}""");
        Assert.Equal("invalid_native_json", Failure(categoryMismatch).ReasonCode);

        using var malformed = new Fixture();
        malformed.Native("origination/construct-assembly/components/control/BadName.json",
            """{"name":"Invalid path"}""");
        Assert.Equal("invalid_native_json", Failure(malformed).ReasonCode);

        using var wrongShape = new Fixture();
        wrongShape.Native("origination/construct-assembly/components/control/eye.json",
            """[{"name":"Eye"}]""");
        Assert.Equal("invalid_native_json", Failure(wrongShape).ReasonCode);
    }

    [Fact]
    public void NormalizedOriginTraitsPreserveCatalogProjectionAndCanonicalIdentity()
    {
        var catalog = NativeCatalogLoader.Load(RepositoryLocation());
        Assert.Equal(0, catalog.CountByCategory("origin-trait"));
        Assert.True(catalog.CountByCategory("trait") > 0);
        Assert.True(catalog.TryGetById("trait.low-light-vision", out var shared));
        Assert.Equal("trait", shared!.Category);
        foreach (var sourceId in new[] { "species.dragonborn", "species.elf",
            "species.gnome", "species.orc" })
        {
            Assert.True(catalog.TryGetById(sourceId, out var source));
            Assert.Equal("trait.low-light-vision",
                catalog.OriginTraitDefinitionId(sourceId, 0));
            Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(catalog, shared, out var contextual));
            Assert.True(JsonElement.DeepEquals(contextual,
                source!.Definition.GetProperty("traits")[0]));
        }
        Assert.Equal("trait.skillful",
            catalog.OriginTraitDefinitionId("species.human", 0));
        Assert.Equal("trait.arcane-cantrip",
            catalog.OriginTraitDefinitionId("ancestry.elf.high", 0));
        Assert.True(catalog.TryGetById("ancestry.elf.high", out var highElf));
        Assert.Equal("manifested-intrinsic",
            highElf!.Definition.GetProperty("traits")[0]
                .GetProperty("originBindings").GetProperty("spellcastingAbility")
                .GetProperty("lookup").GetString());
        Assert.True(catalog.TryGetById("species.dragonborn", out var dragonborn));
        Assert.Equal("leaf", dragonborn!.Definition.GetProperty("traits")[2]
            .GetProperty("originBindings").GetProperty("damageType")
            .GetProperty("lookup").GetString());
    }

    [Fact]
    public void TraitDefinitionLookupDoesNotConflateExistingGrantDomains()
    {
        var catalog = NativeCatalogLoader.Load(RepositoryLocation());
        Assert.True(catalog.TryGetById("trait.low-light-vision", out var gene));
        Assert.True(catalog.TryGetById("trait.construct.ordinary-optical-sight", out var construct));
        Assert.True(catalog.TryGetById("trait.equipment.cleave", out var equipment));
        Assert.True(NativeTraitDefinitionCatalog.IsTrait(gene));
        Assert.True(NativeTraitDefinitionCatalog.IsTrait(construct));
        Assert.True(NativeTraitDefinitionCatalog.IsTrait(equipment));
        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalUsage(catalog, gene!.Id, out _));
        Assert.True(NativeTraitDefinitionCatalog.TryReadConstructUsage(catalog, construct!.Id, out _));
        Assert.False(NativeTraitDefinitionCatalog.TryReadBiologicalUsage(catalog, equipment!.Id, out _));
        Assert.False(NativeTraitDefinitionCatalog.TryReadConstructUsage(catalog, equipment.Id, out _));
        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(catalog, gene, out var payload));
        Assert.Equal("low-light-vision", payload.GetProperty("id").GetString());
        Assert.False(gene.Definition.TryGetProperty("trait", out _));
        Assert.True(NativeTraitDefinitionCatalog.TryReadConstructPayload(catalog, construct, true, out _));
        Assert.False(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(catalog, equipment, out _));
        Assert.False(NativeTraitDefinitionCatalog.IsTrait(null));
    }

    [Fact]
    public void MissingOrNonTraitOriginDefinitionFailsCatalogLoad()
    {
        using var missing = new Fixture();
        missing.Native("species.json",
            """{"id":"species.example","name":"Example","kind":"species","traits":[{"traitId":"trait.unknown"}]}""");
        Assert.Equal("invalid_origin_trait_reference", Failure(missing).ReasonCode);

        using var wrongKind = new Fixture();
        wrongKind.Native("rule.json",
            """{"id":"trait.not-a-trait","name":"Not a Trait","kind":"rule"}""");
        wrongKind.Native("species.json",
            """{"id":"species.example","name":"Example","kind":"species","traits":[{"traitId":"trait.not-a-trait"}]}""");
        Assert.Equal("invalid_origin_trait_reference", Failure(wrongKind).ReasonCode);
    }

    [Fact]
    public void OriginUsageIsAuthoredAndIndependentOfFileLocation()
    {
        using var fixture = new Fixture();
        fixture.Native("other/trait.json",
            """{"id":"trait.moved","name":"Moved","kind":"trait","speedFeet":15}""");
        fixture.Native("origination/biological/genes/unclassified.json",
            """{"id":"trait.unclassified","name":"Unclassified","kind":"trait","speedFeet":20}""");
        fixture.Native("rules/origination.json",
            """{"id":"rule.creature-origination","name":"Origination","kind":"rule","biologicalTransmission":{"genes":{"trait.moved":{"id":"moved"}}},"methodDefinitions":[{"id":"construct-assembly","traitUsages":{"trait.moved":{"id":"installed-moved"}}}]}""");
        var catalog = fixture.Load();
        Assert.True(catalog.TryGetById("trait.moved", out var moved));
        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(catalog, moved, out var biological));
        Assert.True(NativeTraitDefinitionCatalog.TryReadConstructPayload(catalog, moved, true, out var construct));
        Assert.Equal("moved", biological.GetProperty("id").GetString());
        Assert.Equal("installed-moved", construct.GetProperty("id").GetString());
        Assert.Equal(15, construct.GetProperty("speedFeet").GetInt32());
        Assert.True(catalog.TryGetById("trait.unclassified", out var unclassified));
        Assert.False(NativeTraitDefinitionCatalog.TryReadBiologicalPayload(catalog, unclassified, out _));
    }

    [Theory]
    [InlineData("trait", "biological")]
    [InlineData("trait", "equipment")]
    [InlineData("origin-trait", "biological")]
    public void ObsoleteOriginFamilyDeclarationsFailCatalogLoad(string kind, string family)
    {
        using var fixture = new Fixture();
        fixture.Native("trait.json", JsonSerializer.Serialize(new
        {
            id = "trait.example", name = "Example", kind, originFamily = family,
            trait = new { id = "example" }
        }));
        Assert.Equal("invalid_trait_origin_usage", Failure(fixture).ReasonCode);
    }

    [Fact]
    public void StructuralTraitReferencesAreIndependentOfOriginAcquisition()
    {
        using var equipmentAsOrigin = new Fixture();
        equipmentAsOrigin.Native("trait.json",
            """{"id":"trait.equipment","name":"Equipment","kind":"trait"}""");
        equipmentAsOrigin.Native("species.json",
            """{"id":"species.example","name":"Example","kind":"species","traits":[{"traitId":"trait.equipment"}]}""");
        Assert.Equal("invalid_origin_trait_reference", Failure(equipmentAsOrigin).ReasonCode);

        using var geneAsDirectGrant = new Fixture();
        geneAsDirectGrant.Native("origination/biological/genes/trait.gene.json",
            """{"id":"trait.gene","name":"Gene","kind":"trait"}""");
        geneAsDirectGrant.Native("rules/origination.json",
            """{"id":"rule.creature-origination","name":"Origination","kind":"rule","biologicalTransmission":{"genes":{"trait.gene":{"id":"gene"}}}}""");
        geneAsDirectGrant.Native("trait.json",
            """{"id":"trait.equipment","name":"Equipment","kind":"trait","traitGrants":[{"traitId":"trait.gene"}]}""");
        var catalog = geneAsDirectGrant.Load();
        Assert.True(catalog.TryGetById("trait.gene", out var gene));
        Assert.True(NativeTraitDefinitionCatalog.TryReadBiologicalUsage(catalog, gene!.Id, out _));
        Assert.True(catalog.TryGetById("trait.equipment", out var equipment));
        Assert.True(NativeTraitGrantCatalog.TryReadGrants(equipment!.Definition, out var grants));
        Assert.Equal("trait.gene", Assert.Single(grants).TraitId);

        // The same structural graph still rejects cycles across source usages.
        geneAsDirectGrant.Native("origination/biological/genes/trait.gene.json",
            """{"id":"trait.gene","name":"Gene","kind":"trait","traitGrants":[{"traitId":"trait.equipment"}]}""");
        Assert.Equal("invalid_trait_reference", Failure(geneAsDirectGrant).ReasonCode);
    }

    [Fact]
    public void CanonicalOriginTraitsRequireDistinctNonblankLocalIdsPerSource()
    {
        using var blank = new Fixture();
        blank.Native("traits/blank.json",
            """{"id":"trait.blank","name":"Blank","kind":"trait"}""");
        blank.Native("rules/origination.json",
            """{"id":"rule.creature-origination","name":"Origination","kind":"rule","biologicalTransmission":{"genes":{"trait.blank":{"id":" "}}}}""");
        blank.Native("species.json",
            """{"id":"species.example","name":"Example","kind":"species","traits":[{"traitId":"trait.blank"}]}""");
        Assert.Equal("invalid_trait_origin_usage", Failure(blank).ReasonCode);

        using var duplicates = new Fixture();
        duplicates.Native("traits/one.json",
            """{"id":"trait.one","name":"One","kind":"trait"}""");
        duplicates.Native("traits/two.json",
            """{"id":"trait.two","name":"Two","kind":"trait"}""");
        duplicates.Native("rules/origination.json",
            """{"id":"rule.creature-origination","name":"Origination","kind":"rule","biologicalTransmission":{"genes":{"trait.one":{"id":"repeated"},"trait.two":{"id":"repeated"}}}}""");
        duplicates.Native("species.json",
            """{"id":"species.example","name":"Example","kind":"species","traits":[{"traitId":"trait.one"},{"traitId":"trait.two"}]}""");
        Assert.Equal("invalid_origin_trait_reference", Failure(duplicates).ReasonCode);
    }

    [Fact]
    public void EveryNativeWeaponHasAnAuthoredFamilyBeneathTheWeaponCategory()
    {
        var catalog = NativeCatalogLoader.Load(RepositoryLocation());
        var equipmentTypeCount = catalog.CountByCategory("equipment-type");
        var weapons = Enumerable.Range(0, (equipmentTypeCount + 99) / 100)
            .SelectMany(page => catalog.Search(category: "equipment-type",
                offset: page * 100, limit: 100).Items)
            .Where(entity => entity.Definition.GetProperty("equipmentCategory").GetString()
                == "weapon").ToArray();
        Assert.NotEmpty(weapons);

        const string prefix = "equipment.group.weapon.";
        // The revised taxonomy is a DAG of nonexclusive classifications,
        // not a single family directly beneath all weapons.
        HashSet<string> Closure(IEnumerable<string> direct)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var visiting = new HashSet<string>(StringComparer.Ordinal);
            void Visit(string id)
            {
                Assert.DoesNotContain(id, visiting);
                if (!visited.Add(id)) return;
                Assert.True(catalog.TryGetById(id, out var group));
                Assert.Equal("equipment-group", group!.Category);
                Assert.Equal("weapon", group.Definition.GetProperty("equipmentCategory").GetString());
                visiting.Add(id);
                if (group.Definition.TryGetProperty("parentGroupIds", out var parents))
                    foreach (var parent in parents.EnumerateArray()) Visit(parent.GetString()!);
                visiting.Remove(id);
            }
            foreach (var id in direct) Visit(id);
            return visited;
        }

        HashSet<string> Memberships(NativeRuleEntity weapon) =>
            Closure(weapon.Definition.GetProperty("groupIds").EnumerateArray().Select(x => x.GetString()!));

        foreach (var weapon in weapons)
        {
            var memberships = Memberships(weapon);
            Assert.Contains(prefix + "all", memberships);
            Assert.Contains(memberships, id => id.StartsWith(prefix + "family.", StringComparison.Ordinal));
            Assert.Single(memberships.Where(id => id is
                "equipment.group.weapon.simple" or "equipment.group.weapon.martial"));
            Assert.Contains(memberships, id => id is
                "equipment.group.weapon.melee" or "equipment.group.weapon.ranged");
        }

        Assert.True(catalog.TryGetById("equipment.weapon.mace", out var mace));
        Assert.True(catalog.TryGetById("equipment.weapon.morningstar", out var morningstar));
        Assert.Contains(prefix + "family.mace", Memberships(mace!));
        Assert.Contains(prefix + "family.mace", Memberships(morningstar!));
        Assert.Contains(prefix + "simple", Memberships(mace!));
        Assert.Contains(prefix + "martial", Memberships(morningstar!));

        Assert.True(catalog.TryGetById("equipment.weapon.hoopak", out var hoopak));
        var hybrid = Memberships(hoopak!);
        Assert.Contains(prefix + "melee", hybrid);
        Assert.Contains(prefix + "ranged", hybrid);
        Assert.Contains(prefix + "family.sling", hybrid);
        Assert.Contains(prefix + "family.staff", hybrid);
        Assert.True(catalog.TryGetById("equipment.weapon.musket", out var musket));
        var firearm = Memberships(musket!);
        Assert.Contains(prefix + "firearm", firearm);
        Assert.Contains(prefix + "projectile", firearm);
        Assert.Contains(prefix + "ranged", firearm);
    }

    [Fact]
    public void SearchIsStableCaseInsensitiveAndBounded()
    {
        var location = RepositoryLocation();
        var catalog = NativeCatalogLoader.Load(location);
        var expected = ReadNativeInventory(location.NativeDirectory);
        var all = catalog.Search(limit: 100);
        Assert.Equal(expected.Count, all.Total);
        Assert.Equal(Math.Min(100, expected.Count), all.Items.Length);
        var allIds = Enumerable.Range(0, (expected.Count + 99) / 100)
            .SelectMany(page => catalog.Search(offset: page * 100, limit: 100).Items.Select(e => e.Id));
        Assert.Equal(expected.Select(e => e.Id).OrderBy(id => id, StringComparer.Ordinal), allIds);
        Assert.Equal(
            all.Items.Select(x => x.Id).OrderBy(x => x, StringComparer.Ordinal),
            all.Items.Select(x => x.Id));
        Assert.Equal(catalog.Search("condition.", limit: 100).Items.Select(x => x.Id),
            catalog.Search("CONDITION.", limit: 100).Items.Select(x => x.Id));
        Assert.Equal(expected.Count(e => e.Id.StartsWith("condition.", StringComparison.OrdinalIgnoreCase)),
            catalog.Search("CONDITION.").Total);
        Assert.Equal(expected.Count(e => e.Kind.Equals("condition", StringComparison.OrdinalIgnoreCase)),
            catalog.Search(category: "condition").Total);
        Assert.Equal(expected.Count(e => e.Kind.Equals("leveled-condition", StringComparison.OrdinalIgnoreCase)),
            catalog.Search(category: "LEVELED-CONDITION").Total);
        Assert.Equal(0, catalog.Search("never-present").Total);
        Assert.Equal(0, catalog.Search(category: "never-present").Total);
        var first = catalog.Search("condition", offset: 0, limit: 4);
        var second = catalog.Search("condition", offset: 4, limit: 4);
        Assert.Equal(4, first.Items.Length);
        Assert.Equal(4, second.Items.Length);
        Assert.Empty(first.Items.Select(e => e.Id).Intersect(second.Items.Select(e => e.Id)));
        Assert.Equal(first.Total, second.Total);
        Assert.Empty(catalog.Search(offset: 9999).Items);
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Search(offset: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Search(limit: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => catalog.Search(limit: 101));
    }

    [Fact]
    public void SemanticFingerprintIgnoresWhitespacePropertyOrderAndFileNames()
    {
        using var f = new Fixture();
        f.Native("a.json", """{"id":"rule.alpha","name":"Alpha","kind":"rule","nested":{"a":1,"b":2}}""");
        var initial = f.Load();
        File.Delete(Path.Combine(f.Location.NativeDirectory, "a.json"));
        f.Native("b.json", """
            {"nested":{"b":2,"a":1},"kind":"rule","name":"Alpha","id":"rule.alpha"}
            """);
        Assert.Equal(initial.Fingerprint, f.Load().Fingerprint);
        f.Native("b.json", """{"nested":{"a":2,"b":2},"kind":"rule","name":"Alpha","id":"rule.alpha"}""");
        Assert.NotEqual(initial.Fingerprint, f.Load().Fingerprint);
    }

    [Fact]
    public void WorkingIsNotReadAsCatalogOrFallback()
    {
        using var f = new Fixture();
        f.Native("live.json", """{"id":"rule.live","name":"Live","kind":"rule"}""");
        f.Working("draft.json", """{"id":"rule.draft","name":"Draft","kind":"rule"}""");
        f.Working("legacy/classes/base/fixture/class.json", """{"id":"class.fixture-legacy","name":"Legacy","kind":"class"}""");
        var catalog = f.Load();
        Assert.Equal(1, catalog.Count);
        Assert.False(catalog.TryGetById("rule.draft", out _));
        Assert.False(catalog.TryGetById("class.fixture-legacy", out _));
        f.Working("draft.json", "{ bad json");
        Assert.Equal(catalog.Fingerprint, f.Load().Fingerprint);
        File.Delete(Path.Combine(f.Location.NativeDirectory, "live.json"));
        Assert.Equal("content_unavailable", Failure(f).ReasonCode);
        Assert.True(catalog.TryGetById("rule.live", out _));
    }

    [Fact]
    public void MetadataIsExcludedFromPlayableRecords()
    {
        using var f = new Fixture();
        f.Native("catalog.json", """
            {"_meta":{"note":"not a rule"},"entries":[
              {"id":"meta.import","name":"Import","kind":"metadata"},
              {"id":"rule.live","name":"Live","kind":"rule"}]}
            """);
        Assert.Equal(1, f.Load().Count);
        Assert.False(f.Load().TryGetById("meta.import", out _));
    }

    [Theory]
    [InlineData("{ invalid")]
    [InlineData("""{"id":"rule.a","kind":"rule","name":"A","name":"B"}""")]
    [InlineData("""{"id":"rule.a","name":"A"}""")]
    [InlineData("""{"id":"rule.a","kind":"rule"}""")]
    [InlineData("""{"id":"../working","kind":"rule","name":"A"}""")]
    [InlineData("""{"entries":[{"id":"rule.a","kind":"rule","name":"A"},42]}""")]
    [InlineData("""{"entries":[{"id":"rule.a","kind":"rule","name":"A"}],"note":"invalid"}""")]
    public void MalformedOrStructurallyInvalidContentFails(string body)
    {
        using var f = new Fixture();
        f.Native("bad.json", body);
        Assert.Equal("invalid_native_json", Failure(f).ReasonCode);
    }

    [Fact]
    public void DuplicateIdsInDifferentFilesAndConsolidatedCatalogsFail()
    {
        using var f = new Fixture();
        f.Native("a.json", """{"id":"rule.same","name":"A","kind":"rule"}""");
        f.Native("b.json", """{"entries":[{"id":"rule.same","name":"B","kind":"rule"}]}""");
        Assert.Equal("duplicate_entity_id", Failure(f).ReasonCode);
        File.Delete(Path.Combine(f.Location.NativeDirectory, "a.json"));
        f.Native("b.json", """[{"id":"rule.same","name":"A","kind":"rule"},{"id":"rule.same","name":"B","kind":"rule"}]""");
        Assert.Equal("duplicate_entity_id", Failure(f).ReasonCode);
    }

    [Fact]
    public void InvalidManifestMissingContentAndConditionReferencesFail()
    {
        using var f = new Fixture();
        f.Native("live.json", """{"id":"rule.live","name":"Live","kind":"rule"}""");
        f.Manifest(Fixture.ValidManifest.Replace("first-party-001", "other-package"));
        Assert.Equal("invalid_manifest", Failure(f).ReasonCode);
        f.Manifest(Fixture.ValidManifest);
        f.Native("conditions.json", """
            {"conditions":[{"id":"condition.fake","name":"Fake","kind":"condition",
            "appliesConditions":["condition.nonexistent"]}]}
            """);
        Assert.Equal("invalid_native_json", Failure(f).ReasonCode);
        File.Delete(Path.Combine(f.Location.NativeDirectory, "conditions.json"));
        Directory.Delete(f.Location.NativeDirectory, recursive: true);
        Assert.Equal("content_unavailable", Failure(f).ReasonCode);
    }

    [Fact]
    public void ForgedNativePathAndFilesystemLinkEscapeFail()
    {
        using var f = new Fixture();
        f.Native("live.json", """{"id":"rule.live","name":"Live","kind":"rule"}""");
        var forged = f.Location with { NativeDirectory =
            Path.Combine(f.Location.ContentRoot, "first-party-001", "working") };
        Assert.Equal("unsafe_content_path",
            Assert.Throws<NativeCatalogLoadException>(() => NativeCatalogLoader.Load(forged)).ReasonCode);
        if (OperatingSystem.IsWindows()) return;
        f.Working("draft.json", """{"id":"rule.draft","name":"Draft","kind":"rule"}""");
        File.CreateSymbolicLink(
            Path.Combine(f.Location.NativeDirectory, "redirect.json"),
            Path.Combine(f.Location.ContentRoot, "first-party-001", "working", "draft.json"));
        Assert.Equal("unsafe_content_path", Failure(f).ReasonCode);
    }

    [Fact]
    public async Task ConcurrentReadsAndAtomicReplacementDoNotPublishPartialCatalogs()
    {
        using var f = new Fixture();
        f.Native("one.json", """{"id":"rule.one","name":"One","kind":"rule"}""");
        var first = f.Load();
        f.Native("two.json", """{"id":"rule.two","name":"Two","kind":"rule"}""");
        var second = f.Load();
        var store = new NativeCatalogStore();
        Assert.False(store.Current().IsReady);
        store.Publish(first);
        var readers = Enumerable.Range(0, 8).Select(worker => Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                var view = store.Snapshot;
                Assert.NotNull(view);
                Assert.True(view!.Count is 1 or 2);
                Assert.True(view.TryGetById("rule.one", out _));
                Assert.Equal(view.Count, view.Search(limit: 10).Total);
            }
        })).ToArray();
        for (var i = 0; i < 100; i++) store.Publish(i % 2 == 0 ? second : first);
        await Task.WhenAll(readers);
        store.Publish(second);
        f.Native("corrupt.json", "{ bad");
        Assert.Equal("invalid_native_json", Failure(f).ReasonCode);
        Assert.Same(second, store.Snapshot);
        store.MarkUnavailable("native_content_invalid");
        Assert.False(store.Current().IsReady);
        store.Publish(first);
        Assert.True(store.Current().IsReady);
    }

    // Source-derived inventory: adding or removing valid native JSON does not require
    // editing a catalog total in test code. Read only top-level playable entities.
    private static IReadOnlyList<(string Id, string Kind)> ReadNativeInventory(string nativeDirectory)
    {
        var inventory = new List<(string Id, string Kind)>();
        foreach (var path in Directory.EnumerateFiles(nativeDirectory, "*.json", SearchOption.AllDirectories))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            void Add(IEnumerable<JsonElement> records)
            {
                foreach (var record in records)
                {
                    var kind = record.GetProperty("kind").GetString()!;
                    if (kind.Equals("metadata", StringComparison.OrdinalIgnoreCase)) continue;
                    inventory.Add((record.GetProperty("id").GetString()!, kind));
                }
            }

            var rel = Path.GetRelativePath(nativeDirectory, path).Replace('\\', '/');
            if (rel.StartsWith("origination/construct-assembly/components/", StringComparison.Ordinal))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                inventory.Add(("construct-component." + name, "construct-component"));
            }
            else if (root.ValueKind == JsonValueKind.Array)
                Add(root.EnumerateArray());
            else if (root.TryGetProperty("id", out _))
                Add(new[] { root });
            else
                Add(root.EnumerateObject()
                    .Where(property => !property.Name.StartsWith("_", StringComparison.Ordinal))
                    .SelectMany(property => property.Value.EnumerateArray()));
        }
        return inventory;
    }

    private static NativeCatalogLoadException Failure(Fixture f) =>
        Assert.Throws<NativeCatalogLoadException>(() => f.Load());

    private static NativeRulesetLocation RepositoryLocation()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory);
             dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx")))
                return NativeRulesetLayout.Resolve(
                    Path.Combine(dir.FullName, "data", "rulesets"), "first-party-001");
        }
        throw new InvalidOperationException("The test requires the repository checkout.");
    }

    private sealed class Fixture : IDisposable
    {
        public const string ValidManifest =
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","workingRoot":"working/","runtimeContentRoot":"native/"}""";

        private readonly string _root = Path.Combine(Path.GetTempPath(),
            "rules-core-" + Guid.NewGuid().ToString("N"));
        public NativeRulesetLocation Location { get; }

        public Fixture()
        {
            Location = NativeRulesetLayout.Resolve(Path.Combine(_root, "rulesets"), "first-party-001");
            Directory.CreateDirectory(Location.NativeDirectory);
            Directory.CreateDirectory(Path.Combine(Location.ContentRoot, "first-party-001", "working"));
            Manifest(ValidManifest);
        }
        public void Manifest(string json) =>
            File.WriteAllText(Path.Combine(Location.ContentRoot, "first-party-001", "manifest.json"), json);
        public void Native(string path, string json)
        {
            var full = Path.Combine(Location.NativeDirectory, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, json);
        }
        public void Working(string path, string json)
        {
            var full = Path.Combine(Location.ContentRoot, "first-party-001", "working", path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, json);
        }
        public NativeCatalogSnapshot Load() => NativeCatalogLoader.Load(Location);
        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
