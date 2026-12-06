using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeExceptionalWeaponTests
{
    // Find the actual native ruleset in a checkout, rather than duplicating the
    // authored exceptional weapons in a synthetic fixture.
    private static NativeCatalogSnapshot Catalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
            !Directory.Exists(Path.Combine(directory.FullName, "data", "rulesets", "first-party-001", "native")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(directory!.FullName, "data", "rulesets"), "first-party-001"));
    }

    [Fact]
    public void EveryExceptionalWeaponUsesOrdinaryHandheldOperation()
    {
        var catalog = Catalog();
        var engine = new NativeEquipmentQualifications(catalog);
        var training = engine.Resolve(new(catalog.RulesetId, catalog.Fingerprint, []));
        Assert.Equal("resolved", training.Status);
        (string Slug, int Bulk)[] cases =
        [
            ("scorpion", 3),
            ("ballista", 4),
            ("heavy-ballista", 5),
            ("mangonel", 5),
            ("onager", 5),
            ("traction-trebuchet", 6),
            ("counterweight-trebuchet", 8),
            ("swivel-gun", 3),
            ("falconet", 4),
            ("field-cannon", 5),
            ("naval-cannon", 6),
            ("bombard", 7),
            ("organ-gun", 5),
            ("black-powder-mortar", 5),
            ("heavy-machine-gun", 2),
            ("autocannon", 4),
            ("artillery-cannon", 6),
            ("laser-cannon", 4),
            ("antimatter-cannon", 5),
            ("battering-ram", 4)
        ];
        foreach (var (slug, bulk) in cases)
        {
            var id = "equipment.weapon." + slug;
            var request = new NativeStandardEquipmentAttackRequest(id, bulk, 10, 2,
                NaturalReachFeet: 5, DistanceFeet: 5);
            var normal = engine.ResolveStandardAttackProfile(training, request);
            Assert.Equal("resolved", normal.Status);
            Assert.Equal(NativeEquipmentHandlingCategory.Normal, normal.Handling!.Handling);
            Assert.NotNull(normal.Dice);
            var heavy = engine.ResolveStandardAttackProfile(training, request with { SizeIndex = bulk - 1 });
            Assert.Equal("resolved", heavy.Status);
            Assert.Equal(NativeEquipmentHandlingCategory.Heavy, heavy.Handling!.Handling);
            var light = engine.ResolveStandardAttackProfile(training, request with { SizeIndex = bulk + 1 });
            Assert.Equal("resolved", light.Status);
            Assert.Equal(NativeEquipmentHandlingCategory.Light, light.Handling!.Handling);
            Assert.Equal("unusable", engine.ResolveStandardAttackProfile(training,
                request with { SizeIndex = bulk - 2 }).Status);
            Assert.Equal("resolved", engine.ResolveStandardAttackProfile(training,
                request with { SizeIndex = 0, Strength = 5 + bulk * 10 }).Status);
        }
    }
}
