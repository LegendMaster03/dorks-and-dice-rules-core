using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeInventoryResolverTests
{
    [Fact]
    public void DistinctOccurrencesAndFractionalMassArePreserved()
    {
        using var f = new Fixture();
        var result = NativeInventoryResolver.Project(f.Catalog, [
            new("a", "item.demo", 3, true, false, false),
            new("b", "item.demo", 1, true, true, false),
            new("stored", null, 1, false, false, false)]);
        Assert.Equal("partial", result.Status);
        Assert.Equal(2m, result.CarriedWeightPounds);
        Assert.Equal(3, result.Items.Count);
        Assert.Equal("equipment.demo", result.Items[1].EquipmentTypeId);
        Assert.Equal("weapon", result.Items[1].EquipmentCategory);
        Assert.Equal(.5m, result.Items[1].UnitWeightPounds);
        Assert.Null(result.Items[2].UnitWeightPounds);
    }

    [Fact]
    public void MissingMassIsNotZeroAndZeroMassIsNotMissing()
    {
        using var f = new Fixture();
        Assert.Null(NativeInventoryResolver.Project(f.Catalog,
            [new("a", "item.missing", 1, true, false, false)]).CarriedWeightPounds);
        Assert.Equal(0m, NativeInventoryResolver.Project(f.Catalog,
            [new("a", "item.zero", 1, true, false, false)]).CarriedWeightPounds);
        Assert.Equal(0m, NativeInventoryResolver.Project(f.Catalog, []).CarriedWeightPounds);
    }

    [Fact]
    public void ContainerAndConflictingCarriageDoNotProduceAnExactTotal()
    {
        using var f = new Fixture();
        Assert.Null(NativeInventoryResolver.Project(f.Catalog, [
            new("a", "item.demo", 1, true, false, false),
            new("b", "item.demo", 1, true, false, false, "a")]).CarriedWeightPounds);
        Assert.Null(NativeInventoryResolver.Project(f.Catalog,
            [new("a", "item.demo", 1, false, true, false)]).CarriedWeightPounds);
    }

    [Fact]
    public void OrdinaryNestedContentsFollowRootCarriageAndCountOnce()
    {
        using var f = new Fixture();
        NativeInventoryOccurrenceInput[] input = [
            new("contents", "item.demo", 4, false, false, false, "inner"),
            new("inner", "item.bag", 1, false, false, false, "outer"),
            new("outer", "item.bag", 1, true, false, false)];
        var carried = NativeInventoryResolver.Project(f.Catalog, input);
        Assert.Equal(6m, carried.CarriedWeightPounds);
        Assert.All(carried.Items, item => Assert.True(item.EffectiveCarried));
        input[2] = input[2] with { IsCarried = false };
        var stored = NativeInventoryResolver.Project(f.Catalog, input);
        Assert.Equal(0m, stored.CarriedWeightPounds);
        Assert.All(stored.Items, item => Assert.False(item.EffectiveCarried));
        input[2] = input[2] with { IsCarried = true, Quantity = 2 };
        Assert.Null(NativeInventoryResolver.Project(f.Catalog, input).CarriedWeightPounds);
        input[2] = input[2] with { Quantity = 1, DefinitionId = "item.special" };
        Assert.Null(NativeInventoryResolver.Project(f.Catalog, input).CarriedWeightPounds);
        input[2] = input[2] with { IsCarried = false };
        Assert.Equal(0m, NativeInventoryResolver.Project(f.Catalog, input).CarriedWeightPounds);
    }

    [Fact]
    public void DuplicateIdsMissingParentsCyclesAndInvalidQuantitiesFailClosed()
    {
        using var f = new Fixture();
        var item = new NativeInventoryOccurrenceInput("a", "item.demo", 1, true, false, false);
        foreach (NativeInventoryOccurrenceInput[] inputs in new NativeInventoryOccurrenceInput[][] {
            [item, item], [item with { Quantity = 0 }],
            [item with { ContainerOccurrenceId = "missing" }],
            [item with { ContainerOccurrenceId = "b" }, item with { OccurrenceId = "b", ContainerOccurrenceId = "a" }]
        })
        {
            var result = NativeInventoryResolver.Project(f.Catalog, inputs);
            Assert.Equal("invalid", result.Status);
            Assert.Empty(result.Items);
            Assert.Null(result.CarriedWeightPounds);
        }
    }

    [Fact]
    public void FullPersistableQuantityDoesNotInvalidateKnownMass()
    {
        using var f = new Fixture();
        var result = NativeInventoryResolver.Project(f.Catalog,
            [new("large", "item.demo", int.MaxValue, true, false, false)]);
        Assert.Equal(1073741823.5m, result.CarriedWeightPounds);
    }

    [Fact]
    public void LongContainerChainsAreValidatedWithoutRecursiveTraversal()
    {
        using var f = new Fixture();
        var items = Enumerable.Range(0, 4096).Select(i =>
            new NativeInventoryOccurrenceInput(i.ToString(), "item.demo", 1, true,
                false, false, i == 4095 ? null : (i + 1).ToString())).ToArray();
        Assert.Equal("partial", NativeInventoryResolver.Project(f.Catalog, items).Status);
        items[^1] = items[^1] with { ContainerOccurrenceId = "0" };
        Assert.Equal("invalid", NativeInventoryResolver.Project(f.Catalog, items).Status);
    }

    [Fact]
    public void PhysicalClassificationDoesNotCreateQualificationIdentity()
    {
        using var f = new Fixture();
        var result = NativeInventoryResolver.Project(f.Catalog,
            [new("a", "item.unqualified", 1, true, true, false)]);
        var item = Assert.Single(result.Items);
        Assert.Equal("weapon", item.InventoryCategory);
        Assert.Null(item.EquipmentTypeId);
        Assert.Null(item.EquipmentCategory);
        Assert.Equal(2m, result.CarriedWeightPounds);
        Assert.Equal("partial", item.Status);
    }

    [Fact]
    public void HarvestAndEssenceDefinitionsHaveNoInventedWeightOrQualification()
    {
        using var f = new Fixture();
        var result = NativeInventoryResolver.Project(f.Catalog, [
            new("part", "item.harvest-component.eye", 2, true, false, false),
            new("essence", "item.crafting-essence.frail", 1, true, false, false),
            new("material", "crafting-material.test", 2, true, false, false)]);
        Assert.Equal("partial", result.Status);
        Assert.Null(result.CarriedWeightPounds);
        Assert.Equal(new[] { "harvest-component", "essence", "material" },
            result.Items.Select(item => item.InventoryCategory).ToArray());
        Assert.All(result.Items, item =>
        {
            Assert.Null(item.EquipmentTypeId);
            Assert.Null(item.UnitWeightPounds);
        });
        Assert.DoesNotContain(result.Issues, issue => issue.Code == "item-definition-unresolved");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(),
            "inventory-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }
        public Fixture()
        {
            var package = Path.Combine(_path, "first-party-001");
            Directory.CreateDirectory(Path.Combine(package, "native"));
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(package, "native", "items.json"),
                """
                [
                  {"id":"equipment.demo","name":"Demo weapon","kind":"equipment-type","equipmentCategory":"weapon","groupIds":[]},
                  {"id":"item.demo","name":"Demo","kind":"item","equipmentTypeId":"equipment.demo","weight":0.5,"weightUnit":"lb","requiresAttunement":false},
                  {"id":"item.bag","name":"Bag","kind":"item","inventoryCategory":"gear","status":"inventory-facts-only","weight":2,"weightUnit":"lb","requiresAttunement":false},
                  {"id":"item.special","name":"Special container","kind":"item","inventoryCategory":"gear","weight":3,"weightUnit":"lb"},
                  {"id":"item.zero","name":"Zero","kind":"item","weight":0,"weightUnit":"lb"},
                  {"id":"item.unqualified","name":"Unqualified weapon","kind":"item","inventoryCategory":"weapon","weight":2,"weightUnit":"lb"},
                  {"id":"item.harvest-component.eye","name":"Eye","kind":"item","inventoryCategory":"harvest-component","requiresAttunement":false},
                  {"id":"item.crafting-essence.frail","name":"Frail Essence","kind":"item","inventoryCategory":"essence","requiresAttunement":false},
                  {"id":"crafting-material.test","name":"Test material","kind":"crafting-material","massPoundsPerUnit":5}
                ]
                """);
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_path, "first-party-001"));
        }
        public void Dispose() => Directory.Delete(_path, true);
    }
}
