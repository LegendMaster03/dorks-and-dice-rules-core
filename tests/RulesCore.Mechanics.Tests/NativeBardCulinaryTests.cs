using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeBardCulinaryTests
{
    private sealed class Authority(bool allowed = true) : INativeBardCulinaryAuthority
    {
        public bool AuthorizesPreparation(NativeBardRefreshmentPreparation preparation) => allowed;
        public bool AuthorizesService(NativeBardCulinaryServiceContext context, NativeBardCulinaryServiceCommand command) => allowed;
        public bool AuthorizesConsumption(NativeBardRefreshmentConsumption context, NativeBardRefreshmentConsumeCommand command) => allowed;
    }

    private sealed class TechniqueAuthority(bool allowed = true) : INativeBardCulinaryTechniqueAuthority
    {
        public bool AuthorizesAssessment(NativeBardDegustationContext context) => allowed;
        public bool AuthorizesDirection(NativeBardChefContext context, NativeBardChefCommand command) => allowed;
    }

    private static NativeBardCulinarySource Source(bool fusion = false, int charisma = 3) =>
        new("bard", 5, new("resolved", new(1, "first-party-001", "fixture", "partial",
            new Dictionary<string, NativeNumeric> { ["ability.charisma.modifier"] = new("resolved", charisma) },
            ["class-feature.bard.bardic-inspiration-level-1"],
            [new(NativeBardInspiration.ResourceId, 3, 2, "short-or-long-rest")], [], []),
            NativeBardCulinary.ExpressionId, fusion ? [NativeBardCulinary.FusionId] : [], []));

    private static NativeBardRefreshmentPreparation Preparation(params NativeBardFlavor[] flavors) =>
        new(Source(true), "rest-1", NativeRecoveryEvent.ShortRest,
            new("batch", new("meal", "fixture", "v1"), flavors.Length, NativeCraftingProductKind.Final, [], []),
            true, true, false, flavors);

    [Theory]
    [InlineData(-1L, false)]
    [InlineData(0L, true)]
    [InlineData(5L, true)]
    [InlineData(null, true)]
    public void RecipeExtensionUsesExistingOutcomeWithoutAnotherCheck(long? margin, bool successful) =>
        Assert.Equal(successful, NativeBardCulinaryExploration.Successful(new(margin, 0, 0, false)));

    [Fact]
    public void DegustationDisclosesOnlyAuthorizedPropertiesWithoutConsuming()
    {
        var source = Source() with { Binding = Source().Binding with { TechniqueIds = [NativeBardCulinary.DegustationId] } };
        var product = new NativeCraftingProduct("meal", new("meal", "fixture", "v1"), 2,
            NativeCraftingProductKind.Final,
            [new("nutrition", new("nutrition", "fixture", "v1"), "meal"),
             new("unrelated", new("curse", "fixture", "v1"), "meal")], []);
        var context = new NativeBardDegustationContext(source, product, 0, true, true, 60,
            new HashSet<string> { "nutrition" }, new HashSet<string>(), new HashSet<NativeMealEffectDisclosure>());
        var result = NativeBardCulinaryTechniques.Assess(context, new TechniqueAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal("nutrition", Assert.Single(result.View!.Shared).Id);
        Assert.Equal(2L, product.Quantity);
        Assert.Equal("examination-incomplete", NativeBardCulinaryTechniques.Assess(context with { ExaminationSeconds = 59 }, new TechniqueAuthority()).Status);
        Assert.Equal("assessment-unresolved", NativeBardCulinaryTechniques.Assess(context, new TechniqueAuthority(false)).Status);
    }

    [Fact]
    public void ChefDirectsOneEligibleAllyAttackOrHalfSpeedWithoutRecursiveTriggers()
    {
        var source = Source() with { BardLevel = 6, Binding = Source().Binding with { TechniqueIds = [NativeBardCulinary.ChefId] } };
        var context = new NativeBardChefContext(source, "trigger", NativeBardChefTrigger.RefreshmentConsumed,
            "bard", "ally", 60, true, true, true, true, false, false, 5);
        var attack = new NativeBardChefCommand("direct", 5, NativeBardChefAction.WeaponAttack, true);
        var result = NativeBardCulinaryTechniques.Direct(context, attack, new TechniqueAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.True(result.OneWeaponAttack);
        var move = NativeBardCulinaryTechniques.Direct(context with { Trigger = NativeBardChefTrigger.InspirationDieExpended },
            attack with { Action = NativeBardChefAction.Movement, ApplicableSpeedFeet = 35 }, new TechniqueAuthority());
        Assert.Equal(17.5m, move.MaximumMovementFeet);
        Assert.True(move.SuppressApplicableOpportunityAttacks);
        Assert.Equal("ineligible-direction", NativeBardCulinaryTechniques.Direct(context with { RecursiveTrigger = true }, attack, new TechniqueAuthority()).Status);
        Assert.Equal("ineligible-direction", NativeBardCulinaryTechniques.Direct(context with { ReactionAvailable = false }, attack, new TechniqueAuthority()).Status);
        Assert.Equal("ineligible-direction", NativeBardCulinaryTechniques.Direct(context with { TriggerSourceBardId = "other-bard" }, attack, new TechniqueAuthority()).Status);
    }

    [Fact]
    public void PreparationUsesExistingPortionPropertiesAndOneRestGeneration()
    {
        var p = Preparation(NativeBardFlavor.Bitter, NativeBardFlavor.Sweet, NativeBardFlavor.Sour);
        var result = NativeBardCulinary.Prepare(p, new Authority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3L, result.Product!.Quantity);
        Assert.Equal("batch", result.Infusion!.BatchId);
        Assert.Single(NativeMealPortions.PropertiesFor(result.Product, 1)!.Individual);
        Assert.True(NativeBardCulinary.IsActive(result.Infusion, result.Product, "rest-1"));
        Assert.False(NativeBardCulinary.IsActive(result.Infusion, result.Product, "rest-2"));
        Assert.Equal("fusion-required", NativeBardCulinary.Prepare(p with { Source = Source() }, new Authority()).Status);
        Assert.Equal("batch-already-prepared", NativeBardCulinary.Prepare(p with { AlreadyPreparedThisRest = true }, new Authority()).Status);
        Assert.Equal("ineligible-preparation", NativeBardCulinary.Prepare(p with { IngredientsAndToolsAuthorized = false }, new Authority()).Status);
        Assert.Equal("unauthorized", NativeBardCulinary.Prepare(p, new Authority(false)).Status);
        Assert.Equal("invalid-batch", NativeBardCulinary.Prepare(p with { Source = Source(true, 1) }, new Authority()).Status);
    }

    [Fact]
    public void ServiceSpendsOneInspirationAndTransfersDistinctPortions()
    {
        var result = NativeBardCulinary.Prepare(Preparation(NativeBardFlavor.Sweet, NativeBardFlavor.Sweet), new Authority());
        var c = new NativeBardCulinaryServiceContext(Source(), result.Infusion!, result.Product!, "rest-1",
            [result.InitialRange!], 3);
        var cmd = new NativeBardCulinaryServiceCommand("serve", 3, true,
            [new("ally1", 0, 60, true, true), new("ally2", 1, 30, true, true)]);
        var service = NativeBardCulinary.Serve(c, cmd, new Authority());
        Assert.Equal("resolved", service.Status);
        Assert.Equal(1, service.InspirationCurrent);
        Assert.Empty(service.Remaining!);
        Assert.Equal("invalid-delivery", NativeBardCulinary.Serve(c, cmd with
        { Deliveries = [cmd.Deliveries[0], cmd.Deliveries[1] with { RecipientId = "ally1" }] }, new Authority()).Status);
        Assert.Equal("refreshment-unavailable", NativeBardCulinary.Serve(c with { LatestCreatorRestEventId = "rest-2" }, cmd, new Authority()).Status);
    }

    [Theory]
    [InlineData(NativeBardFlavor.Bitter)]
    [InlineData(NativeBardFlavor.Salty)]
    [InlineData(NativeBardFlavor.Sour)]
    [InlineData(NativeBardFlavor.Sweet)]
    [InlineData(NativeBardFlavor.Umami)]
    public void EachConsumedPortionGrantsOneFlavorAndCannotBeSelectedAgain(NativeBardFlavor flavor)
    {
        var result = NativeBardCulinary.Prepare(Preparation(flavor), new Authority());
        var c = new NativeBardRefreshmentConsumption(result.Infusion!, result.Product!, "rest-1", "ally",
            [result.InitialRange!], 3);
        var cmd = new NativeBardRefreshmentConsumeCommand("eat", 3, 0,
            NativeBardRefreshmentAction.OrdinaryConsumption, true, true,
            flavor == NativeBardFlavor.Sweet ? 5 : null);
        var eaten = NativeBardCulinary.Consume(c, cmd, new Authority());
        Assert.Equal("resolved", eaten.Status);
        Assert.Empty(eaten.Remaining!);
        var effect = eaten.Effect!;
        Assert.Equal(flavor, effect.Flavor);
        Assert.Equal(flavor == NativeBardFlavor.Bitter ? 50 : (int?)null, effect.PoisonResistancePercent);
        Assert.Equal(flavor == NativeBardFlavor.Bitter, effect.AdvantageAgainstPoisoned);
        Assert.Equal(flavor == NativeBardFlavor.Salty, effect.AdvantageOnWisdomSaves);
        Assert.Equal(flavor == NativeBardFlavor.Salty, effect.CharmImmunity);
        Assert.Equal(flavor == NativeBardFlavor.Sour ? 8 : (int?)null, effect.AcidDieFaces);
        Assert.Equal(flavor == NativeBardFlavor.Sweet ? 8 : (int?)null, effect.TemporaryHitPoints);
        Assert.Equal(flavor == NativeBardFlavor.Umami ? 2 : (int?)null, effect.ArmorClassBonus);
        Assert.Equal("portion-unavailable", NativeBardCulinary.Consume(c with { Available = eaten.Remaining! }, cmd, new Authority()).Status);
        Assert.Equal("ineligible-consumption", NativeBardCulinary.Consume(c, cmd with { EligibleIngestion = false }, new Authority()).Status);
        if (flavor == NativeBardFlavor.Sweet)
            Assert.Equal(NativeHealthOperation.GrantTemporaryHitPoints, NativeBardCulinary.SweetHealthCommand(effect, 3)!.Operation);
        if (flavor == NativeBardFlavor.Sour)
        {
            Assert.Equal(4, NativeBardCulinary.SourDamage(effect, true, true, 4));
            Assert.Equal(7, NativeBardCulinary.SourDamage(effect, true, true, 7));
            Assert.Null(NativeBardCulinary.SourDamage(effect, false, true, 7));
        }
    }
}
