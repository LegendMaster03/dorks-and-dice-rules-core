using System.Text.Json.Nodes;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeFragmentedBeastProgressionTests
{
    private const string Monster = "monster.beast-probe-";
    private const string Progression = "creature-progression.beast-probe-";
    private const string Beast = "creature-type.beast";
    private const string Elemental = "creature-type.elemental";
    private const string Fey = "creature-type.fey";
    private static readonly string Repository = FindRepository();

    private static string FindRepository()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Rules Core checkout not found.");
    }

    private static void WithCatalog(Action<NativeCatalogSnapshot> check, Action<JsonArray>? alter = null)
    {
        var root = Path.Combine(Path.GetTempPath(), "rc-fragmented-beasts-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"runtimeContentRoot":"native/","nativeRoot":"native/","workingRoot":"working/"}""");
            var document = JsonNode.Parse(File.ReadAllText(Path.Combine(Repository, "tests", "fixtures",
                "fragmented-beast-progression.json")))!;
            alter?.Invoke(document["entries"]!.AsArray());
            File.WriteAllText(Path.Combine(native, "beasts.json"), document.ToJsonString());
            File.Copy(Path.Combine(Repository, "data", "rulesets", "first-party-001", "native", "creature-types.json"),
                Path.Combine(native, "creature-types.json"));
            check(NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
    }

    private static JsonObject Entry(JsonArray entries, string id) =>
        entries.Single(n => n!["id"]!.GetValue<string>() == id)!.AsObject();

    private static NativeEffectiveCreatureProjection Preview(NativeCatalogSnapshot catalog, string name, int level)
    {
        var block = new NativeCreatureProjector(catalog).ProjectAtLevel(Monster + name, level);
        Assert.True(block.Status == "partial", string.Join("; ", block.Issues.Select(i => i.Detail)));
        Assert.Equal(level, block.CreatureLevel);
        Assert.Null(block.ChallengeRating);
        Assert.Null(block.SourceCombat);
        Assert.Null(block.AdvancementAttackCapacity);
        return block;
    }

    [Fact]
    public void StandaloneOwlScalesWithoutAFamilyOrTypeParent()
    {
        WithCatalog(catalog =>
        {
            var low = Preview(catalog, "owl", 1);
            var high = Preview(catalog, "owl", 4);
            Assert.Equal(Beast, high.CreatureTypeId);
            Assert.Equal(Progression + "owl", Assert.Single(Assert.Single(high.TypeMemberships!).SourceIds));
            Assert.Equal(60, low.Values["movement.fly"].Value);
            Assert.Equal(70, high.Values["movement.fly"].Value);
            Assert.Equal(2, low.Values["hit-points.maximum"].Value);
            Assert.Equal(8, high.Values["hit-points.maximum"].Value);
            Assert.Equal("talons", Assert.Single(high.NaturalAttackProfiles!).ProfileId);
            Assert.Equal("unsupported", new NativeCreatureProjector(catalog).ProjectAtLevel(Monster + "owl", 7).Status);
        });
    }

    [Fact]
    public void SmallFamilySharesMechanicsButItsSpeciesCanOverrideThemAndSetDifferentMinimumLevels()
    {
        WithCatalog(catalog =>
        {
            var wolf = Preview(catalog, "wolf", 7);
            var dire = Preview(catalog, "dire-wolf", 7);
            Assert.Equal(Progression + "canid", Assert.Single(Assert.Single(wolf.TypeMemberships!).SourceIds));
            Assert.Equal(Progression + "canid", Assert.Single(Assert.Single(dire.TypeMemberships!).SourceIds));
            Assert.Equal(40, wolf.Values["movement.walk"].Value);
            Assert.Equal(50, dire.Values["movement.walk"].Value);
            Assert.Equal("size.medium", wolf.SizeId);
            Assert.Equal("size.large", dire.SizeId);
            Assert.Equal(1, Assert.Single(Assert.Single(wolf.NaturalAttackProfiles!).DamageDice).Count);
            Assert.Equal(2, Assert.Single(Assert.Single(dire.NaturalAttackProfiles!).DamageDice).Count);
            Assert.Equal(wolf.Values["save.reflex"].Value, dire.Values["save.reflex"].Value);
            Assert.Equal("unsupported", new NativeCreatureProjector(catalog).ProjectAtLevel(Monster + "dire-wolf", 1).Status);
        });
    }

    [Fact]
    public void MixedMembershipSelectsDefaultsButRemovingATypeDoesNotRemoveTheFamily()
    {
        WithCatalog(catalog =>
        {
            var mixed = Preview(catalog, "frost-wolf", 8);
            var plain = Preview(catalog, "plain-frost-wolf", 8);
            Assert.Equal(new[] { Beast, Elemental }, mixed.TypeMemberships!.Select(t => t.TypeId));
            Assert.Null(mixed.CreatureTypeId); // No arbitrary primary classification.
            Assert.Contains(mixed.TypeMemberships!, t => t.TypeId == Elemental &&
                t.SourceIds.SequenceEqual([Progression + "frost-canid"]));
            Assert.Equal(Beast, Assert.Single(plain.TypeMemberships!).TypeId);
            Assert.Equal("cold", Assert.Single(mixed.DamageDefenses!).DamageTypeId);
            Assert.Empty(plain.DamageDefenses ?? []);
            Assert.Equal(45, mixed.Values["movement.walk"].Value);
            Assert.Equal(mixed.Values["movement.walk"].Value, plain.Values["movement.walk"].Value);
            Assert.Equal(mixed.Values["save.reflex"].Value, plain.Values["save.reflex"].Value);
            var live = new NativeCreatureProjector(catalog).ProjectEffective(new(catalog.RulesetId,
                catalog.Fingerprint, Monster + "frost-wolf", "npc", [], CreatureLevel: 8));
            Assert.Equal("unsupported", live.Status);
            Assert.Contains(live.Issues, i => i.Code == "creature-type-receiving-unavailable");
        });
    }

    [Fact]
    public void EqualPeerDefaultsDoNotStackAndDisagreeingPeersNeedAnAuthoredOverride()
    {
        WithCatalog(catalog => Assert.Equal(3, Preview(catalog, "frost-wolf", 3).Values["save.reflex"].Value));
        WithCatalog(catalog =>
        {
            var conflict = new NativeCreatureProjector(catalog).ProjectAtLevel(Monster + "frost-wolf", 3);
            Assert.Equal("unsupported", conflict.Status);
            Assert.Contains(conflict.Issues, i => i.Detail.Contains("Competing", StringComparison.Ordinal));
            Assert.Equal(5, Preview(catalog, "frost-wolf", 7).Values["save.reflex"].Value);
            Assert.Equal(3, Preview(catalog, "plain-frost-wolf", 3).Values["save.reflex"].Value);
        }, entries => Entry(entries, Progression + "elemental-defaults")["progression"]!["changes"]![0]!["set"]![0]!["value"] = 2);
    }

    [Theory]
    [InlineData(Fey, true)]
    [InlineData("creature-type.unknown", false)]
    public void MembershipAllowsAThirdCanonicalTypeButRejectsUnknownTypes(string type, bool known)
    {
        WithCatalog(catalog =>
        {
            var block = new NativeCreatureProjector(catalog).ProjectAtLevel(Monster + "frost-wolf", 3);
            if (known)
                Assert.Equal(new[] { Beast, Elemental, Fey }, block.TypeMemberships!.Select(x => x.TypeId));
            else
                Assert.Equal("unsupported", block.Status);
        }, entries => Entry(entries, Progression + "frost-wolf")["progression"]!["changes"]![0]!["set"]!.AsArray()
            .Add(new JsonObject { ["section"] = NativeCreatureClassification.Section, ["key"] = type, ["value"] = true }));
    }
}
