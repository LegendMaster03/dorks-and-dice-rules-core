using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;
using static RulesCore.Mechanics.NativeStandardSpellResources;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeMagicFoundationTests
{
    private static NativeCatalogSnapshot Catalog()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var root = Path.Combine(directory.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native",
                "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(
                    NativeRulesetLayout.Resolve(root, "first-party-001"));
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Native catalog unavailable.");
    }

    [Fact]
    public void PublishedStructuredFactsSupportDerivedMethodCompatibility()
    {
        var catalog = Catalog();
        var facts = new List<NativeSpellFacts>();
        for (int offset = 0; ; offset += 100)
        {
            var page = catalog.Search(category: "spell", offset: offset, limit: 100);
            foreach (var item in page.Items)
            {
                var result = NativeSpellCompatibility.Read(catalog, item.Id);
                Assert.True(result.Status == "resolved", item.Id + ": " + result.Reason);
                facts.Add(Assert.IsType<NativeSpellFacts>(result.Facts));
            }
            if (offset + page.Items.Length >= page.Total) break;
        }
        Assert.NotEmpty(facts);
        // Check the predicate on actual canonical structured data, without
        // pinning the growing corpus size or treating compatibility as access.
        foreach (var spell in facts)
        {
            Assert.Equal(spell.Verbal && !spell.Material, Compatible(spell, NativeCastingMethod.Vocal));
            Assert.Equal(spell.Somatic && spell.HasInscriptionCompatibleTime, Compatible(spell, NativeCastingMethod.Inscribed));
            Assert.Equal(spell.Material, Compatible(spell, NativeCastingMethod.Material));
        }
        var fireball = Assert.Single(facts.Where(x => x.SpellId == "spell.fireball"));
        Assert.False(Compatible(fireball, NativeCastingMethod.Vocal));
        Assert.True(Compatible(fireball, NativeCastingMethod.Material));
        var shield = Assert.Single(facts.Where(x => x.SpellId == "spell.shield"));
        Assert.False(Compatible(shield, NativeCastingMethod.Inscribed));
        var identify = Assert.Single(facts.Where(x => x.SpellId == "spell.identify"));
        Assert.Equal("compatible", NativeSpellCompatibility.Evaluate(identify,
            NativeCastingMethod.Ritual, NativeCastingMethod.Inscribed).Status);
        Assert.Equal("incompatible", NativeSpellCompatibility.Evaluate(identify,
            NativeCastingMethod.Ritual, NativeCastingMethod.Vocal).Status);
    }

    [Theory]
    [InlineData(1, 2, 2, 1)]
    [InlineData(20, 4, 15, 5)]
    public void PublishedWarlockUsesSeparatePactRepertoireAndFixedCantrip(
        int level, int cantrips, int spells, int tier)
    {
        var catalog = Catalog();
        var character = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["charisma"] = 16 },
            [new("class.warlock", level, "warlock")]);
        var context = new NativeSpellAcquisitionContext("owner", 1, character,
            new([], [], []), "character");
        var access = NativeSpellAcquisition.ResolveAccess(catalog, context, new AcquisitionAuthority());
        Assert.Equal("resolved", access.Status);
        var blast = Assert.Single(access.Entitlements);
        Assert.Equal("spell.eldritch-blast", blast.Access.SpellId);
        Assert.Equal("at-will", blast.PaymentRoute);
        Assert.Null(blast.AcquisitionEventId);
        var repertoire = Assert.Single(access.ClassRepertoires!);
        Assert.Equal(cantrips, repertoire.CantripLimit);
        Assert.Equal(spells, repertoire.LeveledSpellLimit);
        Assert.Equal(tier, repertoire.MaximumAccessLevel);
        Assert.DoesNotContain(repertoire.EligibleCandidates, s => s.SpellId == "spell.eldritch-blast");
        Assert.Equal(cantrips, access.Opportunities.Count(o =>
            o.Operation == NativeSpellAcquisitionOperation.Acquire && o.Category == NativeSpellAcquisitionCategory.Cantrip));
        Assert.Equal(spells, access.Opportunities.Count(o =>
            o.Operation == NativeSpellAcquisitionOperation.Acquire && o.Category == NativeSpellAcquisitionCategory.Leveled));
        Assert.Equal(level - 1, access.Opportunities.Count(o =>
            o.Operation == NativeSpellAcquisitionOperation.Replace && o.Category == NativeSpellAcquisitionCategory.Cantrip));
        Assert.Equal(level - 1, access.Opportunities.Count(o =>
            o.Operation == NativeSpellAcquisitionOperation.Replace && o.Category == NativeSpellAcquisitionCategory.Leveled));
        Assert.Empty(NativeSpellAcquisition.ResolveAccess(catalog, context,
            new AcquisitionAuthority(states: false)).Entitlements);
    }

    [Fact]
    public void PatisserieAddsTwoVerifiedMethodCompatibleSpellOpportunitiesAtLevelThree()
    {
        var catalog = Catalog();
        var character = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["charisma"] = 16 }, [new("class.bard", 3, "bard")]);
        var method = new NativeCastingMethodGrantOccurrence(NativeBardCulinary.ExpressionId,
            "bard:artistic-expression:1", "class.bard", "bard", 1);
        var grant = new NativeSpellAcquisitionGrantOccurrence(NativeBardCookingSpecializations.PatisserieId,
            "bard:artistic-specialization:3", "class.bard", "bard", 3);
        var context = new NativeSpellAcquisitionContext("owner", 1, character,
            new([], [], [], MethodGrants: [method], AdditionalGrants: [grant]), "character");
        var authority = new AcquisitionAuthority();
        var access = NativeSpellAcquisition.ResolveAccess(catalog, context, authority);
        Assert.True(access.Status == "resolved", access.Reason);
        Assert.Equal(6, Assert.Single(access.ClassRepertoires!).LeveledSpellLimit);
        var opportunities = access.Opportunities.Where(o => o.GrantSourceId == grant.SourceId).ToArray();
        Assert.Equal(2, opportunities.Length);
        Assert.All(opportunities, o =>
        {
            Assert.Equal(3, o.ClassLevel);
            Assert.Equal(1, o.MaximumAccessLevel);
            Assert.Equal(NativeSpellAcquisitionCategory.Leveled, o.Category);
        });
        var eligible = Assert.Single(access.ClassRepertoires!).EligibleCandidates.Where(x => x.Facts!.Level == 1).ToArray();
        var current = context;
        foreach (var (opportunity, index) in opportunities.Select((o, i) => (o, i)))
        {
            var plan = NativeSpellAcquisition.Resolve(catalog, current,
                new("extra-" + index, current.Revision, opportunity.Id, "bard",
                    NativeSpellAcquisitionOperation.Acquire, eligible[index].SpellId), authority);
            Assert.True(plan.Status == "resolved", plan.Reason);
            current = current with { State = plan.Next!, Revision = current.Revision + 1,
                Character = current.Character with { LearnedSpellSelections = plan.NextDecisions } };
        }
        var resolved = NativeSpellAcquisition.ResolveAccess(catalog, current, authority);
        Assert.Equal(2, resolved.Entitlements.Count);
        Assert.DoesNotContain(resolved.Opportunities, o => o.GrantSourceId == grant.SourceId);
        Assert.Equal("unresolved", NativeSpellAcquisition.ResolveAccess(catalog, context with
            { State = context.State with { AdditionalGrants = [grant with { GrantedAtClassLevel = 2 }] } }, authority).Status);
    }

    [Fact]
    public void CompletedTableLongRestRestoresOnlyManagedOrdinarySpellResources()
    {
        var catalog = Catalog();
        var character = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["charisma"] = 16 },
            [new("class.bard", 1, "bard")],
            CurrentResources: new Dictionary<string, int> { ["resource.spell-points"] = 2 });
        var context = new NativeOrdinaryCastingContext("owner", 2, character, true,
            NativeOrdinaryCastingProfile.SpellPoints, 0, CharacterId: "character");
        var command = new NativeOrdinaryCastingCommand("table-rest", 2,
            NativeOrdinaryCastingOperation.RecoverCompletedLongRest);
        var result = NativeOrdinaryCastingOperations.Resolve(catalog, context, command, new CastingAuthority());
        Assert.Equal("resolved", result.Status);
        var change = Assert.Single(result.Recovery!.Mutations);
        Assert.Equal("resource.spell-points", change.ResourceId);
        Assert.Equal(2, change.Expected);
        Assert.Equal(4, change.Next);
        Assert.Equal("unauthorized", NativeOrdinaryCastingOperations.Resolve(catalog, context,
            command, new CastingAuthority(allowed: false)).Status);
        Assert.Equal("recovery-unresolved", NativeOrdinaryCastingOperations.Resolve(catalog, context,
            command with { ActualTier = 1 }, new CastingAuthority()).Status);
    }

    [Fact]
    public void MysticArcanumAcquisitionReplacementAndPaymentStaySeparateFromPactMagic()
    {
        var catalog = Catalog();
        var authority = new AcquisitionAuthority();
        var character = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
            new Dictionary<string, int> { ["charisma"] = 16 },
            [new("class.warlock", 17, "warlock")],
            CurrentResources: new Dictionary<string, int> { ["resource.pact-magic"] = 4,
                ["resource.mystic-arcanum.6"] = 1 });
        var context = new NativeSpellAcquisitionContext("owner", 1, character,
            new([], [], []), "character");
        var access = NativeSpellAcquisition.ResolveAccess(catalog, context, authority);
        Assert.Equal("resolved", access.Status);
        var selections = access.Opportunities.Where(o => o.Category == NativeSpellAcquisitionCategory.MysticArcanum &&
            o.Operation == NativeSpellAcquisitionOperation.Acquire).ToArray();
        Assert.Equal(new[] { 6, 7, 8, 9 }, selections.Select(o => o.MaximumAccessLevel));
        Assert.Equal(new[] { 11, 13, 15, 17 }, selections.Select(o => o.ClassLevel));
        var first = selections[0];
        var acquire = new NativeSpellAcquisitionCommand("arcanum-acquire", 1, first.Id, "warlock",
            NativeSpellAcquisitionOperation.Acquire, "spell.circle-of-death");
        Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, context,
            acquire with { SpellId = "spell.finger-of-death" }, authority).Status);
        var accepted = NativeSpellAcquisition.Resolve(catalog, context, acquire, authority);
        Assert.Equal("resolved", accepted.Status);
        character = character with { LearnedSpellSelections = accepted.NextDecisions };
        context = context with { Character = character, State = accepted.Next!, Revision = 2 };
        access = NativeSpellAcquisition.ResolveAccess(catalog, context, authority);
        var grant = Assert.Single(access.Entitlements, e => e.PaymentRoute == "mystic-arcanum");
        Assert.Equal("spell.circle-of-death", grant.Access.SpellId);
        var ordinaryContext = new NativeOrdinaryCastingContext("owner", 2, character, false, null, null,
            SpellState: accepted.Next, CharacterId: "character");
        var payment = new NativeOrdinaryCastingCommand("arcanum-pay", 2,
            NativeOrdinaryCastingOperation.ExpendCompletedSpell, "warlock", grant.Access.SpellId,
            NativeCastingMethod.Component, 6, GrantId: grant.Access.GrantId);
        var result = NativeOrdinaryCastingOperations.Resolve(catalog, ordinaryContext, payment, new CastingAuthority());
        Assert.Equal("resolved", result.Status);
        Assert.Equal("resource.mystic-arcanum.6", result.IndependentPayment!.ResourceId);
        Assert.Equal(0, result.IndependentPayment.Current);
        Assert.Null(result.Next);
        Assert.Equal("payment-route-unresolved", NativeOrdinaryCastingOperations.Resolve(catalog, ordinaryContext,
            payment with { ActualTier = 7 }, new CastingAuthority()).Status);
        var replacement = Assert.Single(access.Opportunities, o => o.Category == NativeSpellAcquisitionCategory.MysticArcanum &&
            o.Operation == NativeSpellAcquisitionOperation.Replace && o.ClassLevel == 17);
        var replace = new NativeSpellAcquisitionCommand("arcanum-replace", 2, replacement.Id, "warlock",
            NativeSpellAcquisitionOperation.Replace, "spell.create-undead", acquire.EventId);
        Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, context,
            replace with { SpellId = "spell.finger-of-death" }, authority).Status);
        var replaced = NativeSpellAcquisition.Resolve(catalog, context, replace, authority);
        Assert.Equal("resolved", replaced.Status);
        Assert.Equal("spell.create-undead", Assert.Single(replaced.NextDecisions!).SpellId);
        var resources = new NativeCharacterProjector(catalog).Project(character).Resources;
        var arcanum = Assert.Single(resources, r => r.Id == "resource.mystic-arcanum.6");
        Assert.Equal(0, NativeResourceResolution.Recover(arcanum, 0, NativeRecoveryEvent.ShortRest).Current);
        Assert.Equal(1, NativeResourceResolution.Recover(arcanum, 0, NativeRecoveryEvent.LongRest).Current);
    }

    [Fact]
    public void SourceScopedAccessDoesNotAuthorizeExecutionOrHigherAccess()
    {
        var catalog = Catalog();
        // Hypothetical already-scoped repertoire for the evaluator; not a
        // new Warlock feature or a claim of ownership.
        var grant = new NativeSpellGrantScope(catalog.RulesetId, catalog.Fingerprint,
            "fixture-grant", "class.warlock", "fixture-source", 1, "charisma",
            ["spell.shield", "spell.fireball"], [NativeCastingMethod.Component]);
        var access = NativeSpellAccess.Evaluate(catalog, grant, "spell.shield");
        Assert.Equal("eligible", access.Status);
        Assert.False(access.Executable);
        Assert.Equal("fixture-grant", access.GrantId);
        Assert.Equal("spell-access-level", NativeSpellAccess.Evaluate(catalog, grant,
            "spell.fireball").Reason);
        Assert.Equal("spell-outside-grant", NativeSpellAccess.Evaluate(catalog, grant,
            "spell.identify").Reason);
        Assert.Equal("ruleset-version-mismatch", NativeSpellAccess.Evaluate(catalog,
            grant with { Fingerprint = "stale" }, "spell.shield").Reason);
        var second = NativeSpellAccess.Evaluate(catalog,
            grant with { GrantId = "another", OccurrenceId = "other" }, "spell.shield");
        Assert.NotEqual(access.GrantId, second.GrantId);
        Assert.Equal(access.SpellId, second.SpellId);
    }

    [Theory]
    [InlineData(5, 27, 3)]
    [InlineData(11, 73, 6)]
    [InlineData(20, 133, 9)]
    public void StandardProgressionRetainsHistoricalBudget(int level, int points, int tier)
    {
        var projection = Assert.IsType<StandardProgression>(Progression(level));
        Assert.Equal(points, projection.PointMaximum);
        Assert.Equal(tier, projection.MaximumTier);
        Assert.Equal(points, projection.SlotsByTier.Select((count, i) =>
            count * Cost(i + 1)!.Value).Sum());
    }

    [Fact]
    public void MulticlassUsesExplicitContributionAndRejectsDuplicateTracks()
    {
        Assert.Equal(4, Combine([new("full", 3, Contribution.Full),
            new("half", 3, Contribution.HalfDown)])!.EffectiveLevel);
        Assert.Equal(5, Combine([new("full", 3, Contribution.Full),
            new("half", 3, Contribution.HalfUp)])!.EffectiveLevel);
        Assert.Null(Combine([new("same", 3, Contribution.Full),
            new("same", 3, Contribution.Full)]));
        Assert.Null(Progression(21));
    }

    [Fact]
    public void PointSpendCombinesBalanceAndHighTierUseInOnePreview()
    {
        var first = SpendPoints(20, 133, 0, 6);
        Assert.Equal("resolved", first.Status);
        Assert.Equal(124, first.Remaining);
        Assert.Equal(1, first.HighTierMask);
        var repeated = SpendPoints(20, first.Remaining!.Value, first.HighTierMask!.Value, 6);
        Assert.Equal("high-tier-limit", repeated.Reason);
        Assert.Equal(first.Remaining, repeated.Remaining);
        var second = SpendPoints(20, first.Remaining.Value, first.HighTierMask.Value, 7);
        Assert.Equal(114, second.Remaining);
        Assert.Equal(3, second.HighTierMask);
        Assert.Equal("unavailable-tier", SpendPoints(5, 27, 0, 4).Reason);
        Assert.Equal("insufficient-points", SpendPoints(5, 1, 0, 1).Reason);
        Assert.Equal("invalid", SpendPoints(5, 27, 1, 1).Status);
    }

    [Fact]
    public void OrdinaryProfileProjectionDoesNotInitializeOrDuplicateResources()
    {
        const string points = NativeOrdinaryCastingResourceProjection.PointsId;
        var missing = NativeOrdinaryCastingResourceProjection.Project(5,
            NativeOrdinaryCastingProfile.SpellPoints, null);
        Assert.Equal("unresolved", missing.Status);
        Assert.Equal(27, Assert.Single(missing.Resources).Maximum);
        Assert.Null(Assert.Single(missing.Resources).Current);
        Assert.Null(missing.HighTierMask);
        var saved = new Dictionary<string, int> { [points] = 14, ["resource.pact-magic"] = 1 };
        var view = NativeOrdinaryCastingResourceProjection.Project(5,
            NativeOrdinaryCastingProfile.SpellPoints, saved, 0);
        Assert.Equal("resolved", view.Status);
        Assert.Equal(14, Assert.Single(view.Resources).Current);
        Assert.Equal("invalid", NativeOrdinaryCastingResourceProjection.Project(5,
            NativeOrdinaryCastingProfile.SpellSlots, saved).Status);
        Assert.Equal("invalid", NativeOrdinaryCastingResourceProjection.Project(0,
            NativeOrdinaryCastingProfile.SpellPoints, saved, 0).Status);
        Assert.Equal("resolved", NativeOrdinaryCastingResourceProjection.Project(0,
            NativeOrdinaryCastingProfile.SpellPoints, null).Status);
        var conflict = new Dictionary<string, int>(saved) { ["resource.spell-slot.1"] = 1 };
        Assert.Equal("ordinary-resource-profile-conflict",
            NativeOrdinaryCastingResourceProjection.Project(5,
                NativeOrdinaryCastingProfile.SpellPoints, conflict, 0).Reason);
    }

    [Fact]
    public void OrdinaryPointPlansRetainTierHistoryAndRequireCompleteState()
    {
        const string points = NativeOrdinaryCastingResourceProjection.PointsId;
        var saved = new Dictionary<string, int> { [points] = 30, ["resource.pact-magic"] = 0 };
        var plan = NativeOrdinaryCastingResourceProjection.Spend(20,
            NativeOrdinaryCastingProfile.SpellPoints, saved, 0, 6);
        Assert.True(plan.PreviewOnly);
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(new NativeCastingResourceMutation(points, 30, 21), Assert.Single(plan.Mutations));
        Assert.Equal(new NativeCastingTierUsageMutation(0, 1), plan.TierUsage);
        Assert.Equal(30, saved[points]);
        var repeated = NativeOrdinaryCastingResourceProjection.Spend(20,
            NativeOrdinaryCastingProfile.SpellPoints, saved, 1, 6);
        Assert.Equal("high-tier-limit", repeated.Reason);
        Assert.Empty(repeated.Mutations);
        Assert.Null(repeated.TierUsage);
        var incomplete = NativeOrdinaryCastingResourceProjection.Spend(20,
            NativeOrdinaryCastingProfile.SpellPoints, saved, null, 3);
        Assert.Equal("unresolved", incomplete.Status);
        Assert.Empty(incomplete.Mutations);
        var cantrip = NativeOrdinaryCastingResourceProjection.Spend(20,
            NativeOrdinaryCastingProfile.SpellPoints, saved, 0, 0);
        Assert.Equal("ineligible", cantrip.Status);
        var shortRest = NativeOrdinaryCastingResourceProjection.Recover(20,
            NativeOrdinaryCastingProfile.SpellPoints, saved, 1, NativeRecoveryEvent.ShortRest);
        Assert.Empty(shortRest.Mutations);
        Assert.Null(shortRest.TierUsage);
        var longRest = NativeOrdinaryCastingResourceProjection.Recover(20,
            NativeOrdinaryCastingProfile.SpellPoints, saved, 1, NativeRecoveryEvent.LongRest);
        Assert.Equal(new NativeCastingResourceMutation(points, 30, 133), Assert.Single(longRest.Mutations));
        Assert.Equal(new NativeCastingTierUsageMutation(1, 0), longRest.TierUsage);
        Assert.Equal(0, saved["resource.pact-magic"]);
    }

    [Fact]
    public void OrdinarySlotPlanUsesActualTierAndDoesNotRestorePactMagic()
    {
        var saved = new Dictionary<string, int>
        {
            ["resource.spell-slot.1"] = 2,
            ["resource.spell-slot.2"] = 1,
            ["resource.spell-slot.3"] = 0,
            ["resource.pact-magic"] = 0
        };
        var view = NativeOrdinaryCastingResourceProjection.Project(5,
            NativeOrdinaryCastingProfile.SpellSlots, saved);
        Assert.Equal("resolved", view.Status);
        Assert.Equal(3, view.Resources.Count);
        var plan = NativeOrdinaryCastingResourceProjection.Spend(5,
            NativeOrdinaryCastingProfile.SpellSlots, saved, null, 2);
        Assert.Equal("resolved", plan.Status);
        Assert.Equal(new NativeCastingResourceMutation("resource.spell-slot.2", 1, 0),
            Assert.Single(plan.Mutations));
        Assert.Null(plan.TierUsage);
        Assert.Equal("insufficient-resource", NativeOrdinaryCastingResourceProjection.Spend(5,
            NativeOrdinaryCastingProfile.SpellSlots, saved, null, 3).Status);
        var rest = NativeOrdinaryCastingResourceProjection.Recover(5,
            NativeOrdinaryCastingProfile.SpellSlots, saved, null, NativeRecoveryEvent.LongRest);
        Assert.Equal("resolved", rest.Status);
        Assert.Equal(3, rest.Mutations.Count);
        Assert.DoesNotContain(rest.Mutations, change => change.ResourceId == "resource.pact-magic");
        Assert.Equal(0, saved["resource.pact-magic"]);
        Assert.Empty(NativeOrdinaryCastingResourceProjection.Recover(5,
            NativeOrdinaryCastingProfile.SpellSlots, saved, null, NativeRecoveryEvent.ShortRest).Mutations);
    }

    [Fact]
    public void CharacterOrdinaryProgressionReadsCanonicalContributionAndSingleClassSchedule()
    {
        // An isolated catalog fixture, not a playable class or a caller-defined
        // contribution. The production catalog currently has no standard caster.
        var root = Path.Combine(Path.GetTempPath(), "native-magic-fixture-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"), """
                {"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,
                 "nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}
                """);
            File.WriteAllText(Path.Combine(native, "class-fixtures.json"), """
                [
                  {"id":"class.full-fixture","name":"Full fixture","kind":"class",
                   "definition":{"standardCastingContribution":"full",
                     "spellcasting":{"ability":"charisma","knowledge":"known","repertoire":"method-compatible","methods":["vocal"]},
                     "progression":[
                     {"level":1,"proficiencyBonus":2,"featureGrants":[],"spellSlotsBySpellLevel":[2],
                      "maximumSpellAccessLevel":1,"ordinaryCantripsKnown":1,"ordinarySpellsKnown":1,
                      "spellAcquisition":{"acquireCantrips":1,"acquireSpells":1}},
                     {"level":2,"proficiencyBonus":2,"featureGrants":["class-feature.fixture-acquisition"],"spellSlotsBySpellLevel":[3],
                      "maximumSpellAccessLevel":1,"ordinaryCantripsKnown":1,"ordinarySpellsKnown":1,
                      "spellAcquisition":{"replaceSpells":1,"removeSpells":1}},
                     {"level":3,"proficiencyBonus":2,"featureGrants":[],"spellSlotsBySpellLevel":[4,2],
                      "maximumSpellAccessLevel":2,"ordinaryCantripsKnown":1,"ordinarySpellsKnown":2,
                      "spellAcquisition":{"acquireSpells":1}}]}},
                  {"id":"class.scoped-fixture","name":"Scoped fixture","kind":"class",
                   "definition":{"standardCastingContribution":"full",
                     "spellcasting":{"ability":"charisma","knowledge":"known","repertoire":"method-compatible",
                       "methods":[],"methodGrantSources":["artistic-expression.fixture.vocal","artistic-expression.fixture.material"]},
                     "progression":[
                     {"level":1,"proficiencyBonus":2,"featureGrants":[],"spellSlotsBySpellLevel":[2],
                       "maximumSpellAccessLevel":1,"ordinaryCantripsKnown":0,"ordinarySpellsKnown":1,
                       "spellAcquisition":{"acquireSpells":1}}]}},
                  {"id":"artistic-expression.fixture.vocal","name":"Vocal fixture","kind":"artistic-expression",
                   "castingMethodGrant":{"targetClassId":"class.scoped-fixture","minimumClassLevel":1,
                       "exclusiveGroup":"fixture-expression","methods":["vocal"]}},
                  {"id":"artistic-expression.fixture.material","name":"Material fixture","kind":"artistic-expression",
                   "castingMethodGrant":{"targetClassId":"class.scoped-fixture","minimumClassLevel":1,
                       "exclusiveGroup":"fixture-expression","methods":["material"]}},
                  {"id":"class.half-fixture","name":"Half fixture","kind":"class",
                   "definition":{"standardCastingContribution":"half-down",
                     "spellcasting":{"ability":"wisdom","knowledge":"full-list","repertoire":"explicit",
                       "methods":["component"],"spellIds":["spell.fixture-a","spell.fixture-material"]},
                     "progression":[
                     {"level":1,"proficiencyBonus":2,"featureGrants":[],"spellSlotsBySpellLevel":[],
                      "maximumSpellAccessLevel":1},
                     {"level":2,"proficiencyBonus":2,"featureGrants":[],"spellSlotsBySpellLevel":[2]},
                     {"level":3,"proficiencyBonus":2,"featureGrants":[],"spellSlotsBySpellLevel":[3],
                      "standardCastingEffectiveLevel":2}]}},
                  {"id":"class.other-fixture","name":"Other fixture","kind":"class",
                   "definition":{"standardCastingContribution":"none","progression":[
                     {"level":1,"proficiencyBonus":2,"featureGrants":[]}]}},
                  {"id":"class.unknown-fixture","name":"Unknown fixture","kind":"class",
                   "definition":{"progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[]}]}},
                  {"id":"class.gated-fixture","name":"Gated fixture","kind":"class",
                   "definition":{"rulesStatus":"implementation-gated","standardCastingContribution":"full",
                     "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[],"spellSlotsBySpellLevel":[2]}]}},
                  {"id":"class-feature.fixture-acquisition","name":"Fixture Acquisition","kind":"class-feature",
                   "parentClass":"class.full-fixture","definition":{"mechanics":{"spellAcquisition":{
                   "target":"granting-class-repertoire","opportunities":{"acquireSpells":1}}}}},
                  {"id":"class-feature.fixture-extra-capacity","name":"Fixture Extra Capacity","kind":"class-feature",
                   "parentClass":"class.full-fixture","definition":{"mechanics":{"spellAcquisition":{
                   "target":"selected-class-repertoire","targetClassId":"class.full-fixture","acquisitionClassLevel":2,
                   "opportunities":{"acquireSpells":1}}}}},
                  {"id":"feat.fixture-acquisition","name":"External Acquisition","kind":"feat",
                   "definition":{"mechanics":{"spellAcquisition":{
                   "target":"selected-class-repertoire","opportunities":{"acquireSpells":1}}}}},
                  {"id":"spell.fixture-cantrip","name":"Fixture Cantrip","kind":"spell","level":0,
                   "components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.fixture-tier-two","name":"Fixture Tier Two","kind":"spell","level":2,
                   "components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.fixture-a","name":"Fixture A","kind":"spell","level":1,
                   "components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.fixture-b","name":"Fixture B","kind":"spell","level":1,
                   "components":{"v":true,"s":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.fixture-material","name":"Fixture Material","kind":"spell","level":1,
                   "components":{"v":true,"m":"chalk"},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.fixture-high","name":"Fixture High","kind":"spell","level":3,
                   "components":{"v":true},"time":[{"number":1,"unit":"action"}]}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            NativeCharacterRequest Request(params NativeAdvancement[] tracks) => new(
                catalog.RulesetId, catalog.Fingerprint, new Dictionary<string, int>
                {
                    ["strength"] = 10, ["dexterity"] = 10, ["constitution"] = 10,
                    ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10
                }, tracks, CurrentResources: new Dictionary<string, int>
                { [NativeOrdinaryCastingResourceProjection.PointsId] = 4 });

            var learned = Request(new NativeAdvancement("class.full-fixture", 1, "full"),
                new NativeAdvancement("class.half-fixture", 1, "half")) with
            {
                LearnedSpellSelections = [new("full", "spell.fixture-a"), new("full", "spell.fixture-material")]
            };
            var access = NativeCharacterSpellAccess.Project(catalog, learned);
            var full = Assert.Single(access.ClassRepertoires!, x => x.OccurrenceId == "full");
            Assert.Equal("partial", full.Status);
            Assert.Equal(3, full.EligibleCandidates.Count);
            Assert.Equal("spell.fixture-a", Assert.Single(full.GrantedSpells).SpellId);
            Assert.False(Assert.Single(full.GrantedSpells).Executable);
            Assert.Equal("ineligible", Assert.Single(full.RecordedSelections,
                x => x.SpellId == "spell.fixture-material").Status);
            var half = Assert.Single(access.ClassRepertoires!, x => x.OccurrenceId == "half");
            Assert.Equal(2, half.GrantedSpells.Count);
            Assert.Equal("wisdom", Assert.Single(half.GrantedSpells,
                x => x.SpellId == "spell.fixture-a").CastingAbility);
            var over = NativeCharacterSpellAccess.Project(catalog, learned with
            {
                LearnedSpellSelections = [new("full", "spell.fixture-a"), new("full", "spell.fixture-b")]
            });
            Assert.Empty(Assert.Single(over.ClassRepertoires!, x => x.OccurrenceId == "full").GrantedSpells);
            // Exact authority fixture represents a trusted completed event,
            // not a production issuer or a client assertion of execution.
            var authority = new CastingAuthority();
            var acquired = Request(new NativeAdvancement("class.full-fixture", 1, "full")) with
            {
                CurrentResources = null,
                LearnedSpellSelections = [new("full", "spell.fixture-a")]
            };
            var context = new NativeOrdinaryCastingContext("owner", 7, acquired,
                false, null, null, PriorCharacter: acquired with { Advancements = [] }, CharacterId: "character");
            var init = new NativeOrdinaryCastingCommand("first-entitlement", 7,
                NativeOrdinaryCastingOperation.Initialize, OccurrenceId: "full");
            Assert.Equal("unauthorized", NativeOrdinaryCastingOperations.Resolve(
                catalog, context, init, new CastingAuthority(false)).Status);
            var initialized = NativeOrdinaryCastingOperations.Resolve(catalog, context, init, authority);
            Assert.Equal("resolved", initialized.Status);
            Assert.Null(initialized.Previous);
            Assert.Equal("owner", initialized.OwnerId);
            Assert.Equal("first-entitlement", initialized.EventId);
            Assert.Equal(4, Assert.Single(initialized.Next!.Resources).Current);
            Assert.Equal(0, initialized.Next.HighTierMask);
            Assert.False(initialized.Committed);
            var slots = NativeOrdinaryCastingOperations.Resolve(catalog,
                context with { Profile = NativeOrdinaryCastingProfile.SpellSlots }, init, authority);
            Assert.Equal(2, Assert.Single(slots.Next!.Resources).Current);
            Assert.Null(slots.Next.HighTierMask);
            Assert.Equal("initialization-conflict", NativeOrdinaryCastingOperations.Resolve(catalog,
                context with { HasManagedState = true }, init, authority).Status);
            Assert.Equal("initialization-conflict", NativeOrdinaryCastingOperations.Resolve(catalog,
                context with { Character = acquired with { CurrentResources = new Dictionary<string, int>
                    { ["resource.spell-slot.1"] = 0 } } }, init, authority).Status);
            Assert.Equal("stale-revision", NativeOrdinaryCastingOperations.Resolve(catalog,
                context, init with { ExpectedRevision = 6 }, authority).Status);
            Assert.Equal("initialization-unresolved", NativeOrdinaryCastingOperations.Resolve(catalog,
                context with { PriorCharacter = null }, init, authority).Status);
            Assert.Equal("duplicate-event", NativeOrdinaryCastingOperations.Resolve(catalog,
                context with { AcceptedEventIds = ["first-entitlement"] }, init, authority).Status);

            // Same class definition, distinct verified source choices.
            // A choice in SelectedOptions does not itself grant a method.
            var sourceInput = Request(new NativeAdvancement("class.scoped-fixture", 1, "scoped"));
            var unverified = NativeCharacterSpellAccess.Project(catalog, sourceInput);
            Assert.Equal("unresolved", Assert.Single(unverified.ClassRepertoires!).Status);
            var vocalGrant = new NativeCastingMethodGrantOccurrence("artistic-expression.fixture.vocal",
                "vocal-earned", "class.scoped-fixture", "scoped", 1);
            var materialGrant = vocalGrant with { SourceId = "artistic-expression.fixture.material",
                GrantOccurrenceId = "material-earned" };
            var scopedContext = new NativeSpellAcquisitionContext("owner", 7, sourceInput,
                new([], [], [], MethodGrants: [vocalGrant]), "character");
            var scopedAuthority = new AcquisitionAuthority();
            var scopedAccess = NativeSpellAcquisition.ResolveAccess(catalog, scopedContext, scopedAuthority);
            Assert.Equal("resolved", scopedAccess.Status);
            var vocalRepertoire = Assert.Single(scopedAccess.ClassRepertoires!);
            Assert.Equal("scoped", vocalRepertoire.OccurrenceId);
            Assert.Contains(vocalRepertoire.EligibleCandidates, s => s.SpellId == "spell.fixture-a");
            Assert.DoesNotContain(vocalRepertoire.EligibleCandidates, s => s.SpellId == "spell.fixture-material");
            var scopedOpportunity = Assert.Single(scopedAccess.Opportunities);
            var scopedLearn = new NativeSpellAcquisitionCommand("scoped-learn", 7, scopedOpportunity.Id,
                "scoped", NativeSpellAcquisitionOperation.Acquire, "spell.fixture-a");
            var vocalLearn = NativeSpellAcquisition.Resolve(catalog, scopedContext, scopedLearn, scopedAuthority);
            Assert.Equal("resolved", vocalLearn.Status);
            Assert.Equal(vocalGrant, Assert.Single(vocalLearn.Next!.MethodGrants!));
            Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, scopedContext,
                scopedLearn with { SpellId = "spell.fixture-material" }, scopedAuthority).Status);
            var materialContext = scopedContext with { State = scopedContext.State with { MethodGrants = [materialGrant] } };
            var materialAccess = NativeSpellAcquisition.ResolveAccess(catalog, materialContext, scopedAuthority);
            var materialRepertoire = Assert.Single(materialAccess.ClassRepertoires!);
            Assert.Contains(materialRepertoire.EligibleCandidates, s => s.SpellId == "spell.fixture-material");
            Assert.DoesNotContain(materialRepertoire.EligibleCandidates, s => s.SpellId == "spell.fixture-a");
            Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, materialContext,
                scopedLearn, scopedAuthority).Status);
            var materialLearn = NativeSpellAcquisition.Resolve(catalog, materialContext,
                scopedLearn with { SpellId = "spell.fixture-material" }, scopedAuthority);
            Assert.Equal("resolved", materialLearn.Status);
            var materialEntitlement = NativeSpellAcquisition.ResolveAccess(catalog,
                materialContext with { State = materialLearn.Next!, Character = sourceInput with
                    { LearnedSpellSelections = materialLearn.NextDecisions } }, scopedAuthority);
            Assert.Equal(NativeCastingMethod.Material,
                Assert.Single(Assert.Single(materialEntitlement.Entitlements).Grant!.Methods));
            Assert.Equal("class-method-source-conflict", NativeSpellAcquisition.ResolveAccess(catalog,
                scopedContext with { State = scopedContext.State with { MethodGrants = [vocalGrant, materialGrant] } },
                scopedAuthority).Reason);
            Assert.Equal("method-grant-target-mismatch", NativeSpellAcquisition.ResolveAccess(catalog,
                scopedContext with { State = scopedContext.State with
                    { MethodGrants = [vocalGrant with { TargetOccurrenceId = "other" }] } }, scopedAuthority).Reason);
            Assert.Equal("spell-state-unauthorized", NativeSpellAcquisition.ResolveAccess(catalog,
                scopedContext, new AcquisitionAuthority(states: false)).Reason);
            Assert.Equal("unresolved", NativeSpellAcquisition.ResolveAccess(catalog,
                scopedContext with { State = scopedContext.State with { MethodGrants = [] } }, scopedAuthority).Status);

            var emptyState = new NativeVerifiedSpellState([], [], []);
            var acquisitionAuthority = new AcquisitionAuthority();
            var acquisitionContext = new NativeSpellAcquisitionContext("owner", 7,
                acquired with { LearnedSpellSelections = [] }, emptyState, "character");
            Assert.Equal("acquisition-decision-mismatch", NativeSpellAcquisition.ResolveAccess(catalog,
                acquisitionContext with { Character = acquired }, acquisitionAuthority).Reason);
            var initialAccess = NativeSpellAcquisition.ResolveAccess(catalog, acquisitionContext, acquisitionAuthority);
            Assert.Equal("resolved", initialAccess.Status);
            Assert.Equal("character", initialAccess.CharacterId);
            Assert.Equal(7, initialAccess.ExpectedRevision);
            Assert.Equal("spell-state-invalid", NativeSpellAcquisition.ResolveAccess(catalog,
                acquisitionContext with { CharacterId = null }, acquisitionAuthority).Reason);
            Assert.Empty(initialAccess.Entitlements);
            var opportunity = Assert.Single(initialAccess.Opportunities, o =>
                o.Category == NativeSpellAcquisitionCategory.Leveled);
            var learn = new NativeSpellAcquisitionCommand("learn-a", 7, opportunity.Id, "full",
                NativeSpellAcquisitionOperation.Acquire, "spell.fixture-a");
            var learnedPlan = NativeSpellAcquisition.Resolve(catalog, acquisitionContext, learn, acquisitionAuthority);
            Assert.Equal("resolved", learnedPlan.Status);
            Assert.False(learnedPlan.Committed);
            Assert.Single(learnedPlan.Next!.Acquired);
            Assert.Equal("learn-a", learnedPlan.Next.Acquired[0].AcquisitionEventId);
            Assert.Equal("character", learnedPlan.CharacterId);
            Assert.Empty(learnedPlan.PreviousDecisions!);
            Assert.Single(learnedPlan.NextDecisions!);
            Assert.Equal("source-unresolved", NativeSpellAcquisition.Resolve(catalog,
                acquisitionContext with { Character = acquired }, learn, acquisitionAuthority).Status);
            Assert.Equal("stale-revision", NativeSpellAcquisition.Resolve(catalog, acquisitionContext,
                learn with { ExpectedRevision = 6 }, acquisitionAuthority).Status);
            Assert.Equal("opportunity-unavailable", NativeSpellAcquisition.Resolve(catalog, acquisitionContext,
                learn with { OccurrenceId = "wrong" }, acquisitionAuthority).Status);
            Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, acquisitionContext,
                learn with { SpellId = "spell.fixture-tier-two" }, acquisitionAuthority).Status);
            Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, acquisitionContext,
                learn with { SpellId = "spell.fixture-cantrip" }, acquisitionAuthority).Status);
            Assert.Equal("unauthorized", NativeSpellAcquisition.Resolve(catalog, acquisitionContext, learn,
                new AcquisitionAuthority(operations: false)).Status);
            Assert.Equal("source-unresolved", NativeSpellAcquisition.Resolve(catalog,
                acquisitionContext with { State = emptyState with { OpenSpellAccess = true } }, learn,
                new AcquisitionAuthority(states: false)).Status);
            var learnedContext = acquisitionContext with { State = learnedPlan.Next!,
                Character = acquired with { LearnedSpellSelections = learnedPlan.NextDecisions } };
            Assert.Equal("acquisition-decision-mismatch", NativeSpellAcquisition.ResolveAccess(catalog,
                learnedContext with { Character = acquisitionContext.Character }, acquisitionAuthority).Reason);
            Assert.Equal("acquisition-decision-mismatch", NativeSpellAcquisition.ResolveAccess(catalog,
                learnedContext with { Character = acquired with
                    { LearnedSpellSelections = [new("full", "spell.fixture-a"), new("full", "spell.fixture-b")] } },
                acquisitionAuthority).Reason);
            Assert.Equal("duplicate-event", NativeSpellAcquisition.Resolve(catalog, learnedContext, learn,
                acquisitionAuthority).Status);
            Assert.Equal("duplicate-event", NativeSpellAcquisition.Resolve(catalog, learnedContext,
                learn with { EventId = "new-event" }, acquisitionAuthority).Status);
            var actual = NativeSpellAcquisition.ResolveAccess(catalog, learnedContext, acquisitionAuthority);
            var actualGrant = Assert.Single(actual.Entitlements);
            Assert.Equal("ordinary", actualGrant.PaymentRoute);
            Assert.Equal(opportunity.Id, actualGrant.AcquisitionOpportunity!.Id);
            Assert.Equal("eligible", NativeSpellAccess.Evaluate(catalog,
                actualGrant.Grant!, "spell.fixture-a").Status);
            Assert.Equal("ineligible", NativeSpellAccess.Evaluate(catalog,
                actualGrant.Grant!, "spell.fixture-b").Status);
            var open = NativeSpellAcquisition.ResolveAccess(catalog,
                learnedContext with { State = learnedPlan.Next! with { OpenSpellAccess = true } }, acquisitionAuthority);
            Assert.Equal(3, open.Entitlements.Count);
            Assert.Equal("at-will", Assert.Single(open.Entitlements,
                e => e.Access.SpellId == "spell.fixture-cantrip").PaymentRoute);
            Assert.Empty(open.Opportunities);
            var both = NativeSpellAcquisition.ResolveAccess(catalog,
                learnedContext with { Character = acquired with
                {
                    Advancements = [new("class.full-fixture", 1, "full"), new("class.half-fixture", 1, "half")]
                } }, acquisitionAuthority);
            Assert.Equal(2, both.Entitlements.Count(e => e.Access.SpellId == "spell.fixture-a"));
            Assert.Equal(2, both.Entitlements.Where(e => e.Access.SpellId == "spell.fixture-a")
                .Select(e => e.Access.GrantId).Distinct().Count());

            var advancedContext = learnedContext with { Character = acquired with
            {
                Advancements = [new("class.full-fixture", 2, "full")]
            } };
            var advancementAccess = NativeSpellAcquisition.ResolveAccess(catalog, advancedContext, acquisitionAuthority);
            var featureOpportunity = Assert.Single(advancementAccess.Opportunities,
                o => o.GrantSourceId == "class-feature.fixture-acquisition");
            Assert.Equal(2, featureOpportunity.ClassLevel);
            Assert.DoesNotContain(initialAccess.Opportunities, o => o.GrantSourceId == "class-feature.fixture-acquisition");
            Assert.Equal("acquisition-limit-or-state-conflict", NativeSpellAcquisition.Resolve(catalog,
                advancedContext, new("over-capacity", 7, featureOpportunity.Id, "full",
                    NativeSpellAcquisitionOperation.Acquire, "spell.fixture-b"), acquisitionAuthority).Status);
            var classGrant = new NativeSpellAcquisitionGrantOccurrence("class-feature.fixture-extra-capacity",
                "full:class-feature.fixture-extra-capacity:2", "class.full-fixture", "full", 2);
            var classGrantedContext = advancedContext with { State = advancedContext.State with
                { AdditionalGrants = [classGrant] } };
            var classGranted = NativeSpellAcquisition.ResolveAccess(catalog, classGrantedContext, acquisitionAuthority);
            Assert.Equal("resolved", classGranted.Status);
            Assert.Equal(2, Assert.Single(classGranted.ClassRepertoires!).LeveledSpellLimit);
            Assert.Single(classGranted.Opportunities, o => o.GrantOccurrenceId == classGrant.GrantOccurrenceId);
            Assert.Equal("unresolved", NativeSpellAcquisition.ResolveAccess(catalog,
                classGrantedContext with { State = classGrantedContext.State with
                    { AdditionalGrants = [classGrant with { GrantOccurrenceId = "forged" }] } },
                acquisitionAuthority).Status);
            var external = new NativeSpellAcquisitionGrantOccurrence("feat.fixture-acquisition",
                "feat-actual-occurrence", "class.full-fixture", "full", 2);
            var withExternal = advancedContext with { State = advancedContext.State with
                { AdditionalGrants = [external] } };
            var externalAccess = NativeSpellAcquisition.ResolveAccess(catalog, withExternal, acquisitionAuthority);
            Assert.Equal("resolved", externalAccess.Status);
            var externalOpportunity = Assert.Single(externalAccess.Opportunities,
                o => o.GrantOccurrenceId == "feat-actual-occurrence");
            Assert.Equal("feat.fixture-acquisition", externalOpportunity.GrantSourceId);
            Assert.Equal(1, externalOpportunity.MaximumAccessLevel);
            Assert.Equal("unresolved", NativeSpellAcquisition.ResolveAccess(catalog,
                withExternal, new AcquisitionAuthority(states: false)).Status);
            Assert.Equal("additional-grant-target-mismatch", NativeSpellAcquisition.ResolveAccess(catalog,
                withExternal with { State = withExternal.State with
                    { AdditionalGrants = [external with { GrantedAtClassLevel = 3 }] } },
                acquisitionAuthority).Reason);
            Assert.Equal("additional-grant-target-unavailable", NativeSpellAcquisition.ResolveAccess(catalog,
                withExternal with { State = withExternal.State with
                    { AdditionalGrants = [external with { TargetOccurrenceId = "missing" }] } },
                acquisitionAuthority).Reason);
            Assert.Equal("acquisition-opportunity-definition-invalid", NativeSpellAcquisition.ResolveAccess(catalog,
                withExternal with { State = withExternal.State with
                    { AdditionalGrants = [external with { SourceId = "feat.missing" }] } },
                acquisitionAuthority).Reason);
            Assert.Equal("spell-state-invalid", NativeSpellAcquisition.ResolveAccess(catalog,
                withExternal with { State = withExternal.State with { AdditionalGrants = [external, external] } },
                acquisitionAuthority).Reason);
            // The same source definition can be independently granted twice;
            // its occurrence identity, not merely its canonical ID, binds use.
            var twice = NativeSpellAcquisition.ResolveAccess(catalog, withExternal with
            { State = withExternal.State with
                { AdditionalGrants = [external, external with { GrantOccurrenceId = "second-grant" }] } },
                acquisitionAuthority);
            Assert.Equal(2, twice.Opportunities.Where(o => o.GrantSourceId == external.SourceId)
                .Select(o => o.Id).Distinct().Count());
            var externalAtThree = withExternal with { Character = withExternal.Character with
                { Advancements = [new("class.full-fixture", 3, "full")] } };
            var acquireExternal = new NativeSpellAcquisitionCommand("external-acquire", 7,
                externalOpportunity.Id, "full", NativeSpellAcquisitionOperation.Acquire, "spell.fixture-b");
            Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, externalAtThree,
                acquireExternal with { SpellId = "spell.fixture-tier-two" }, acquisitionAuthority).Status);
            var externalPlan = NativeSpellAcquisition.Resolve(catalog, externalAtThree, acquireExternal,
                acquisitionAuthority);
            Assert.Equal("resolved", externalPlan.Status);
            Assert.Equal(2, externalPlan.Next!.Acquired.Count);
            Assert.Equal("feat-actual-occurrence", externalPlan.Opportunity!.GrantOccurrenceId);
            Assert.Equal("duplicate-event", NativeSpellAcquisition.Resolve(catalog,
                externalAtThree with { State = externalPlan.Next!, Character = externalAtThree.Character with
                    { LearnedSpellSelections = externalPlan.NextDecisions } }, acquireExternal with
                    { EventId = "different-event" }, acquisitionAuthority).Status);
            var replacement = Assert.Single(advancementAccess.Opportunities, o => o.Operation == NativeSpellAcquisitionOperation.Replace);
            var replace = new NativeSpellAcquisitionCommand("replace-a", 7, replacement.Id, "full",
                NativeSpellAcquisitionOperation.Replace, "spell.fixture-b", "learn-a");
            Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, advancedContext,
                replace with { PriorAcquisitionEventId = "other-event" }, acquisitionAuthority).Status);
            Assert.Equal("spell-ineligible", NativeSpellAcquisition.Resolve(catalog, advancedContext,
                replace with { SpellId = "spell.fixture-cantrip" }, acquisitionAuthority).Status);
            var replaced = NativeSpellAcquisition.Resolve(catalog, advancedContext, replace, acquisitionAuthority);
            Assert.Equal("resolved", replaced.Status);
            Assert.Equal("spell.fixture-b", Assert.Single(replaced.Next!.Acquired).SpellId);
            var removeOpportunity = Assert.Single(advancementAccess.Opportunities, o => o.Operation == NativeSpellAcquisitionOperation.Remove);
            var removed = NativeSpellAcquisition.Resolve(catalog,
                advancedContext with { State = replaced.Next!, Character = advancedContext.Character with
                { LearnedSpellSelections = replaced.NextDecisions } },
                new("remove-b", 7, removeOpportunity.Id, "full", NativeSpellAcquisitionOperation.Remove,
                    PriorAcquisitionEventId: "replace-a"), acquisitionAuthority);
            Assert.Equal("resolved", removed.Status);
            Assert.Empty(removed.Next!.Acquired);
            Assert.Empty(removed.NextDecisions!);
            Assert.Equal(3, removed.Next.ConsumedOpportunityIds.Count);

            var paid = context with { HasManagedState = true, PriorCharacter = null,
                SpellState = learnedPlan.Next,
                Profile = NativeOrdinaryCastingProfile.SpellPoints, HighTierMask = 0,
                Character = acquired with { CurrentResources = new Dictionary<string, int>
                    { ["resource.spell-points"] = 4 } }};
            var cast = new NativeOrdinaryCastingCommand("cast", 7,
                NativeOrdinaryCastingOperation.ExpendCompletedSpell, "full",
                "spell.fixture-a", NativeCastingMethod.Vocal, 1);
            Assert.Equal("source-unresolved", NativeOrdinaryCastingOperations.Resolve(catalog,
                paid with { SpellState = null }, cast, authority).Status);
            Assert.Equal("source-unresolved", NativeOrdinaryCastingOperations.Resolve(catalog,
                paid with { SpellState = emptyState }, cast, authority).Status);
            Assert.Equal("spell-ineligible", NativeOrdinaryCastingOperations.Resolve(catalog,
                paid with { SpellState = emptyState, Character = paid.Character with { LearnedSpellSelections = [] } },
                cast, authority).Status);
            var spend = NativeOrdinaryCastingOperations.Resolve(catalog, paid, cast, authority);
            Assert.Equal("resolved", spend.Status);
            Assert.Equal(4, Assert.Single(spend.Previous!.Resources).Current);
            Assert.Equal(2, Assert.Single(spend.Next!.Resources).Current);
            Assert.Equal("full:ordinary-spellcasting", spend.GrantId);
            Assert.Equal("learn-a", spend.AcquisitionEventId);
            Assert.Equal("character", spend.CharacterId);
            Assert.Equal(opportunity.Id, spend.AcquisitionOpportunity!.Id);
            Assert.False(spend.Committed);
            Assert.Equal(4, paid.Character.CurrentResources!["resource.spell-points"]);
            Assert.Equal("spell-ineligible", NativeOrdinaryCastingOperations.Resolve(catalog,
                paid, cast with { SpellId = "spell.fixture-b" }, authority).Status);
            Assert.Equal("spell-ineligible", NativeOrdinaryCastingOperations.Resolve(catalog,
                paid, cast with { Method = NativeCastingMethod.Material }, authority).Status);
            Assert.Equal("source-unresolved", NativeOrdinaryCastingOperations.Resolve(catalog,
                paid, cast with { OccurrenceId = "other" }, authority).Status);
            Assert.Equal("ineligible", NativeOrdinaryCastingOperations.Resolve(catalog,
                paid, cast with { ActualTier = 2 }, authority).Status);
            Assert.Null(NativeOrdinaryCastingOperations.Resolve(catalog,
                paid, cast, new CastingAuthority(false)).Next);

            var advance = new NativeOrdinaryCastingCommand("level-up", 7, NativeOrdinaryCastingOperation.Advance,
                OccurrenceId: "full");
            var advancing = paid with
            {
                Character = paid.Character with { CurrentResources = new Dictionary<string, int>
                    { ["resource.spell-points"] = 2, ["resource.pact-magic"] = 0 } },
                NextCharacter = paid.Character with
                {
                    Advancements = [new("class.full-fixture", 2, "full")],
                    CurrentResources = new Dictionary<string, int>
                        { ["resource.spell-points"] = 2, ["resource.pact-magic"] = 0 }
                }
            };
            Assert.Equal("policy-unresolved", NativeOrdinaryCastingOperations.Resolve(catalog, advancing,
                advance, authority).Status);
            var balance = NativeOrdinaryCastingOperations.Resolve(catalog, advancing, advance with
                { AdvancementBalancePolicy = NativeOrdinaryAdvancementBalancePolicy.PreserveExpenditure }, authority);
            Assert.Equal("resolved", balance.Status);
            Assert.Equal(4, Assert.Single(balance.Next!.Resources).Current);
            Assert.Equal(6, Assert.Single(balance.Next.Resources).Maximum);
            Assert.Equal(0, advancing.Character.CurrentResources!["resource.pact-magic"]);
            Assert.Contains(balance.NextAcquisitionOpportunities!, o => o.Operation == NativeSpellAcquisitionOperation.Replace);
            var noRefill = NativeOrdinaryCastingOperations.Resolve(catalog, advancing, advance with
                { AdvancementBalancePolicy = NativeOrdinaryAdvancementBalancePolicy.PreserveRemaining }, authority);
            Assert.Equal(2, Assert.Single(noRefill.Next!.Resources).Current);
            var additionalDuringAdvance = NativeOrdinaryCastingOperations.Resolve(catalog,
                advancing with { NextSpellState = learnedPlan.Next! with { AdditionalGrants = [external] } },
                advance with { AdvancementBalancePolicy = NativeOrdinaryAdvancementBalancePolicy.PreserveRemaining },
                authority);
            Assert.Equal("resolved", additionalDuringAdvance.Status);
            Assert.Contains(additionalDuringAdvance.NextAcquisitionOpportunities!,
                o => o.GrantOccurrenceId == external.GrantOccurrenceId);
            var invalidPrior = NativeOrdinaryCastingOperations.Resolve(catalog,
                advancing with { SpellState = learnedPlan.Next! with { AdditionalGrants = [external] } },
                advance with { AdvancementBalancePolicy = NativeOrdinaryAdvancementBalancePolicy.PreserveRemaining },
                authority);
            Assert.Equal("advancement-unresolved", invalidPrior.Status);
            Assert.Equal("advancement-invalid", NativeOrdinaryCastingOperations.Resolve(catalog,
                advancing with { NextSpellState = emptyState },
                advance with { AdvancementBalancePolicy = NativeOrdinaryAdvancementBalancePolicy.PreserveRemaining },
                authority).Status);
            Assert.Equal("advancement-invalid", NativeOrdinaryCastingOperations.Resolve(catalog, advancing,
                advance with { OccurrenceId = "fake", AdvancementBalancePolicy =
                    NativeOrdinaryAdvancementBalancePolicy.PreserveRemaining }, authority).Status);
            Assert.Equal("unauthorized", NativeOrdinaryCastingOperations.Resolve(catalog, advancing,
                advance, new CastingAuthority(false)).Status);
            Assert.Equal("duplicate-event", NativeOrdinaryCastingOperations.Resolve(catalog,
                advancing with { AcceptedEventIds = ["level-up"] }, advance, authority).Status);
            // Adding an actual half-casting class contributes only the authored
            // amount; the resource tier does not confer higher access.
            var multiPrior = paid with
            {
                Character = paid.Character with
                {
                    Advancements = [new("class.full-fixture", 3, "full"), new("class.half-fixture", 1, "half")],
                    CurrentResources = new Dictionary<string, int> { ["resource.spell-points"] = 8 }
                },
                SpellState = null
            };
            var multiNext = multiPrior with { NextCharacter = multiPrior.Character with
                { Advancements = [new("class.full-fixture", 3, "full"), new("class.half-fixture", 2, "half")] } };
            var multiAdvance = NativeOrdinaryCastingOperations.Resolve(catalog, multiNext,
                new("multi-level", 7, NativeOrdinaryCastingOperation.Advance, "half",
                    AdvancementBalancePolicy: NativeOrdinaryAdvancementBalancePolicy.PreserveExpenditure), authority);
            Assert.Equal("resolved", multiAdvance.Status);
            Assert.Equal(4, multiAdvance.Next!.EffectiveLevel);
            Assert.Equal(11, Assert.Single(multiAdvance.Next.Resources).Current);
            var unchangedAdvance = NativeOrdinaryCastingOperations.Resolve(catalog,
                multiPrior with
                {
                    Character = multiPrior.Character with
                    { Advancements = [new("class.full-fixture", 3, "full")] },
                    NextCharacter = multiPrior.Character
                },
                new("multi-first-level", 7, NativeOrdinaryCastingOperation.Advance, "half"), authority);
            Assert.Equal("resolved", unchangedAdvance.Status);
            Assert.Equal(8, Assert.Single(unchangedAdvance.Next!.Resources).Current);
            Assert.Equal(14, Assert.Single(unchangedAdvance.Next.Resources).Maximum);
            var single = NativeCharacterOrdinaryCasting.Project(catalog,
                Request(new NativeAdvancement("class.half-fixture", 3, "half"), new("class.other-fixture", 1, "other")),
                NativeOrdinaryCastingProfile.SpellPoints, 0);
            Assert.Equal("resolved", single.Status);
            Assert.Equal(2, single.EffectiveLevel);
            Assert.Equal(6, Assert.Single(single.Ordinary!.Resources).Maximum);
            var multi = NativeCharacterOrdinaryCasting.Project(catalog,
                Request(new NativeAdvancement("class.full-fixture", 3, "full"), new("class.half-fixture", 3, "half")),
                NativeOrdinaryCastingProfile.SpellPoints, 0);
            Assert.Equal("resolved", multi.Status);
            Assert.Equal(4, multi.EffectiveLevel);
            Assert.Equal(17, Assert.Single(multi.Ordinary!.Resources).Maximum);
            Assert.Equal("ordinary-casting-profile-unselected", NativeCharacterOrdinaryCasting.Project(catalog,
                Request(new NativeAdvancement("class.full-fixture", 3, "full")), null).Reason);
            Assert.Equal("standard-casting-contribution-unresolved:class.unknown-fixture",
                NativeCharacterOrdinaryCasting.Project(catalog,
                    Request(new NativeAdvancement("class.unknown-fixture", 1, "unknown")),
                    NativeOrdinaryCastingProfile.SpellPoints, 0).Reason);
            Assert.Equal("casting-class-not-active:class.gated-fixture",
                NativeCharacterOrdinaryCasting.Project(catalog,
                    Request(new NativeAdvancement("class.gated-fixture", 1, "gated")),
                    NativeOrdinaryCastingProfile.SpellPoints, 0).Reason);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AdvancementPreservesPointHistoryAndSeparatesSlotTiers()
    {
        var points = NativeOrdinaryCastingResourceProjection.Project(11, NativeOrdinaryCastingProfile.SpellPoints,
            new Dictionary<string, int> { ["resource.spell-points"] = 40 }, 1);
        var next = NativeOrdinaryCastingAdvancement.Project(points, 13,
            NativeOrdinaryAdvancementBalancePolicy.PreserveExpenditure);
        Assert.Equal("resolved", next.Status);
        Assert.Equal(50, Assert.Single(next.Resources).Current);
        Assert.Equal(83, Assert.Single(next.Resources).Maximum);
        Assert.Equal(1, next.HighTierMask);
        Assert.Equal(7, next.MaximumTier);
        Assert.Equal("policy-unresolved", NativeOrdinaryCastingAdvancement.Project(points, 13, null).Status);
        var unchanged = NativeOrdinaryCastingAdvancement.Project(points, 12, null);
        Assert.Equal("resolved", unchanged.Status);
        Assert.Equal(12, unchanged.EffectiveLevel);
        Assert.Equal(40, Assert.Single(unchanged.Resources).Current);
        Assert.Equal(73, Assert.Single(unchanged.Resources).Maximum);
        Assert.Equal(1, unchanged.HighTierMask);
        var slots = NativeOrdinaryCastingResourceProjection.Project(2, NativeOrdinaryCastingProfile.SpellSlots,
            new Dictionary<string, int> { ["resource.spell-slot.1"] = 1 });
        var increased = NativeOrdinaryCastingAdvancement.Project(slots, 3,
            NativeOrdinaryAdvancementBalancePolicy.PreserveExpenditure);
        Assert.Equal("resolved", increased.Status);
        Assert.Equal(2, increased.Resources[0].Current);
        Assert.Equal(2, increased.Resources[1].Current);
        Assert.Null(increased.HighTierMask);
        var remaining = NativeOrdinaryCastingAdvancement.Project(slots, 3,
            NativeOrdinaryAdvancementBalancePolicy.PreserveRemaining);
        Assert.Equal(1, remaining.Resources[0].Current);
        Assert.Equal(0, remaining.Resources[1].Current);
    }

    private sealed class AcquisitionAuthority(bool states = true, bool operations = true) : INativeSpellAcquisitionAuthority
    {
        public bool AuthorizesState(NativeSpellAcquisitionContext context) => states;
        public bool AuthorizesOperation(NativeSpellAcquisitionContext context, NativeSpellAcquisitionCommand command)
            => operations;
    }

    private sealed class CastingAuthority(bool allowed = true) : INativeOrdinaryCastingAuthority
    {
        public bool Authorizes(NativeOrdinaryCastingContext context, NativeOrdinaryCastingCommand command)
            => allowed;
    }

    private static bool Compatible(NativeSpellFacts facts, NativeCastingMethod method) =>
        NativeSpellCompatibility.Evaluate(facts, method).Status == "compatible";
}
