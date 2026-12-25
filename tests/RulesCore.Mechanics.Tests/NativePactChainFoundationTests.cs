using RulesCore.Content;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativePactChainFoundationTests
{
    [Fact]
    public void GovernedNativeProjectionKeepsAnatomyAndTraitsButReplacesCombatFoundation()
    {
        DirectoryInfo? checkout = new(AppContext.BaseDirectory);
        while (checkout is not null && !File.Exists(Path.Combine(checkout.FullName, "RulesCore.slnx")))
            checkout = checkout.Parent;
        Assert.NotNull(checkout);
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(
            Path.Combine(checkout.FullName, "data", "rulesets"), "first-party-001"));
        var request = new NativeEffectiveCreatureRequest(catalog.RulesetId, catalog.Fingerprint,
            "monster.frog", "familiar", [], VerifiedFunctionalAnatomyIds: ["jaw"], CreatureLevel: 4);
        var scope = new NativeCreatureFoundationScope(Guid.NewGuid(), catalog.RulesetId,
            catalog.Fingerprint, request.DefinitionId, request.OccurrenceId, 0);
        var pool = new NativeCreatureDiePool("familiar", "test-familiar-foundation", 8,
            FixedCount: 7, FixedBaseHitPoints: 32, ExcludeConstitution: true);
        var foundation = new NativeCreatureFoundationEvidence(scope,
            NativeCreatureFoundationEstablishment.ProgressionGovernedCreation, request,
            [new("earned-chain", HitDice: [pool], BaseAttackBonus: 5, BaseSaves:
                new Dictionary<string, int> { ["fortitude"] = 3, ["reflex"] = 3, ["will"] = 5 })]);

        var normal = new NativeCreatureProjector(catalog).ProjectAtLevel(request.DefinitionId, 4);
        Assert.Equal("unsupported", NativeEffectiveCreature.Resolve(catalog, request, foundation: foundation).Status);
        var familiar = NativeEffectiveCreature.Resolve(catalog, request, foundation: foundation, governedNativeProgression: true);
        Assert.Equal("partial", familiar.Status);
        Assert.Equal(7, familiar.Values["hit-dice.maximum"].Value);
        Assert.Equal(32, familiar.Values["hit-points.maximum"].Value);
        Assert.Equal(5, familiar.Values["combat.base-attack-bonus"].Value);
        Assert.Equal(normal.SizeId, familiar.SizeId);
        Assert.Equal(normal.Values["movement.swim"].Value, familiar.Values["movement.swim"].Value);
        Assert.Contains(familiar.NaturalAttackProfiles!, profile => profile.ProfileId == "bite");
        Assert.Contains(familiar.ReferenceTraits!, trait => trait.Id == "trait.creature.swallow");
    }
}
