using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeEnchantingMechanicsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "enchanting-fixture-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;

    public NativeEnchantingMechanicsTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "items.json"),
            """
            [
            {"id":"item.crafting-essence.frail","name":"Frail","kind":"item","inventoryCategory":"essence","essenceGrade":"frail"},
            {"id":"item.crafting-essence.robust","name":"Robust","kind":"item","inventoryCategory":"essence","essenceGrade":"robust"},
            {"id":"item.crafting-essence.potent","name":"Potent","kind":"item","inventoryCategory":"essence","essenceGrade":"potent"},
            {"id":"item.crafting-essence.mythic","name":"Mythic","kind":"item","inventoryCategory":"essence","essenceGrade":"mythic"},
            {"id":"item.crafting-essence.deific","name":"Deific","kind":"item","inventoryCategory":"essence","essenceGrade":"deific"},
            {"id":"item.fake","name":"Frail","kind":"item","inventoryCategory":"essence","essenceGrade":"frail"}
            ]
            """);
        File.WriteAllText(Path.Combine(folder, "native", "skills.json"),
            """{"id":"skill.demo","name":"Demo","kind":"skill","defaultAbility":"wisdom"}""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
    }

    [Theory]
    [InlineData("frail", 1, 1)]
    [InlineData("robust", 2, 2)]
    [InlineData("potent", 3, 3)]
    [InlineData("mythic", 4, 3)]
    [InlineData("deific", 5, 3)]
    public void ProvisionalAllowanceIsIndependentOfItemRarity(string grade, int rank, int allowance)
    {
        var reference = Ref("item.crafting-essence." + grade);
        Assert.Equal((int?)rank, NativeEnchantingEssence.NativePotency(_catalog, reference));
        var result = NativeCraftingPotency.Evaluate(new(reference, "holding", rank), rank,
            NativeEnchantingEssence.ProvisionalAllowance);
        Assert.NotNull(result);
        Assert.True(result.Eligible);
        Assert.Equal(allowance, result.TotalBoonAllowance);
        Assert.False(NativeCraftingPotency.Evaluate(new(reference, "holding", rank), rank + 1,
            NativeEnchantingEssence.ProvisionalAllowance)!.Eligible);
    }

    [Fact]
    public void EssenceIdentityDoesNotMatchByNameAndNoneAllowsNoBoons()
    {
        Assert.Null(NativeEnchantingEssence.NativePotency(_catalog, Ref("item.fake")));
        Assert.Null(NativeEnchantingEssence.NativePotency(_catalog, Ref("item.crafting-essence.missing")));
        Assert.Equal(0, NativeCraftingPotency.Evaluate(null, 0,
            NativeEnchantingEssence.ProvisionalAllowance)!.TotalBoonAllowance);
    }

    [Theory]
    [InlineData("intelligence", NativeRollMode.Normal, 10, null, 15)]
    [InlineData("strength", NativeRollMode.Advantage, 10, 15, 19)]
    [InlineData("intelligence", NativeRollMode.Disadvantage, 10, 15, 15)]
    [InlineData("intelligence", NativeRollMode.Normal, 0, null, null)]
    [InlineData("invalid", NativeRollMode.Normal, 10, null, null)]
    public void CheckSubstitutesAbilityAndRetainsSkillModifiers(string ability, NativeRollMode mode,
        int first, int? second, int? expected)
    {
        var skills = new Dictionary<string, NativeSkillTraining> { ["skill.demo"] = new(MiscModifier: 2) };
        var character = new NativeCharacterRequest(_catalog.RulesetId, _catalog.Fingerprint,
            new Dictionary<string, int> { ["strength"] = 12, ["dexterity"] = 10,
                ["constitution"] = 10, ["intelligence"] = 14, ["wisdom"] = 8, ["charisma"] = 10 },
            [], Skills: skills);
        var participant = new NativeCraftingParticipant("actor", 1, character,
            new Dictionary<string, NativeCompetencyTrainingState>(), "verified-actor");
        Assert.Equal(expected, NativeEnchantingChecks.Total(_catalog, participant, "skill.demo",
            ability, mode, first, second, authorizedAdditionalModifier: 1));
        Assert.Null(skills["skill.demo"].Ability);
    }

    private static NativeCraftingReference Ref(string id) => new(id, "synthetic", "v1");
    public void Dispose() => Directory.Delete(_directory, true);
}
