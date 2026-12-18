using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMegafaunaProgressionTests
{
    private static readonly Lazy<NativeCatalogSnapshot> Catalog = new(() =>
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "RulesCore.slnx")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
                    Path.Combine(dir.FullName, "data", "rulesets"), "first-party-001"));
        throw new DirectoryNotFoundException("Rules Core checkout not found.");
    });

    [Theory]
    [InlineData("pteranodon",3,"bite",5,"fly",60,"Flyby")]
    [InlineData("allosaurus",6,"claws",5,"walk",60,"Rushing Claws")]
    [InlineData("ankylosaurus",8,"tail",10,"walk",30,"Tail Knockdown|Double Tail")]
    [InlineData("archelon",12,"bite",5,"swim",80,"Amphibious|Double Bite")]
    [InlineData("plesiosaurus",8,"bite",10,"swim",40,"Hold Breath")]
    [InlineData("elephant",8,"gore",5,"walk",40,"Charging Gore|Double Gore|Trample")]
    [InlineData("mammoth",11,"gore",10,"walk",50,"Charging Gore|Double Gore|Trample")]
    [InlineData("rhinoceros",6,"gore",5,"walk",40,"Driving Gore")]
    [InlineData("hippopotamus",11,"bite",5,"swim",30,"Hold Breath|Double Bite")]
    [InlineData("triceratops",12,"gore",5,"walk",50,"Driving Gore|Double Gore")]
    public void MegafaunaKeepDistinctProfilesAndTableProcedures(string species, int defaultLevel,
        string attackId, int reach, string movement, int speed, string traits)
    {
        var projector = new NativeCreatureProjector(Catalog.Value);
        string id = "monster." + species;
        Assert.Equal(defaultLevel, projector.DefaultPreviewLevel(id));
        var range = Assert.IsType<(int Minimum, int Maximum)>(projector.AuthoredLevelRange(id));
        int hp = 0;
        for (int level = range.Minimum; level <= range.Maximum; level++)
        {
            var block = projector.ProjectAtLevel(id, level);
            Assert.True(block.Status == "partial", string.Join("; ", block.Issues.Select(i => i.Detail)));
            Assert.Null(block.ChallengeRating);
            Assert.Null(block.SourceCombat);
            Assert.Equal("creature-type.beast", block.CreatureTypeId);
            Assert.Equal(speed, block.Values["movement." + movement].Value);
            Assert.Equal(reach, Assert.Single(block.NaturalAttackProfiles!, a => a.ProfileId == attackId).ReachFeet);
            var newHp = Assert.IsType<int>(block.Values["hit-points.maximum"].Value);
            Assert.True(newHp > hp);
            hp = newHp;
            if (level == defaultLevel)
            {
                foreach (var expected in traits.Split('|'))
                    Assert.Contains(block.ReferenceTraits!, t => t.Name == expected);
                if (species == "allosaurus") Assert.Contains(block.NaturalAttackProfiles!, a => a.ProfileId == "bite");
            }
        }
        Assert.Equal("unsupported", projector.ProjectAtLevel(id, range.Maximum + 1).Status);
    }
}
