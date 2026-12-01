using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMealPortionTests
{
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");

    [Fact]
    public void SplitAndSelectRetainOneBatchProjectionAndNoNewQuirks()
    {
        var quirk = new NativeCraftingQuirkOccurrence("quirk-one", Ref("boon"), "recipe-cooking", "root",
            [new("effect", Ref("effect"), "quirk-one")]);
        var batch = new NativeCraftingProduct("meal-batch", Ref("meal"), 4, NativeCraftingProductKind.Final,
            [new("nutrition", Ref("nutrition"), "source")], [quirk]);
        var initial = NativeMealPortions.Initial(batch)!;
        var split = NativeMealPortions.Split(batch, initial, 2)!;
        Assert.Equal(2, split.Count);
        Assert.All(split, range => Assert.Equal(batch.ProductId, range.BatchId));
        var first = split[0] with { Quantity = 1 };
        var second = split[1] with { First = 3, Quantity = 1 };
        var plan = NativeMealPortions.Select(batch, split, [first, second]);
        Assert.NotNull(plan);
        Assert.Same(batch, plan!.Batch);
        Assert.Equal(2L, plan.Quantity);
        Assert.Same(quirk, Assert.Single(plan.Batch.Quirks));
        Assert.Single(plan.Batch.Properties);
        Assert.Equal(new long[] { 1, 2 }, plan.Remaining.Select(r => r.First));
        Assert.Null(NativeMealPortions.Select(batch, plan.Remaining, [first]));
        Assert.Null(NativeMealPortions.Select(batch, split, [first, first]));
        Assert.Null(NativeMealPortions.Select(batch, [initial, split[0]], [first]));
        Assert.Null(NativeMealPortions.Select(batch, split, [initial]));
        Assert.Null(NativeMealPortions.Select(batch, split, [first with { BatchId = "foreign" }]));
        Assert.Null(NativeMealPortions.Select(batch, split, [first with { Definition = Ref("different") }]));
        Assert.Null(NativeMealPortions.Split(batch, initial, 4));
        Assert.Null(NativeMealPortions.Split(batch, initial, 0));
        Assert.Null(NativeMealPortions.Split(batch, initial with { First = long.MaxValue }, 1));
    }
}
