using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeAdvancementEligibilityTests
{
    [Fact]
    public void StartingClassAndNextLevelUseNativeProgression()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        Assert.Equal("eligible", service.Evaluate(fixture.Candidate("class.warlock", 0)).Status);
        Assert.Equal("eligible", service.Evaluate(fixture.Candidate("class.warlock", 1)).Status);
        var complete = service.Evaluate(fixture.Candidate("class.warlock", 2));
        Assert.Equal("ineligible", complete.Status);
        Assert.False(complete.Eligible);
    }

    [Fact]
    public void SuppliedHitPointGainMustRespectNativeClassHitDie()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        var candidate = fixture.Candidate("class.warlock", 1);
        Assert.Equal("eligible", service.Evaluate(candidate).Status);
        Assert.Equal("eligible", service.Evaluate(candidate with { HitDieValue = 8 }).Status);
        var oversized = service.Evaluate(candidate with { HitDieValue = 9 });
        Assert.Equal("ineligible", oversized.Status);
        Assert.Contains(oversized.Requirements, r => r.Key == "hit-die" && r.Status == "failed");
        var zero = service.Evaluate(candidate with { HitDieValue = 0 });
        Assert.Equal("ineligible", zero.Status);
        var unknown = service.Evaluate(fixture.Candidate("class.secondary", 0)
            with { HitDieValue = 5 });
        Assert.Equal("unresolved", unknown.Status);
        Assert.Contains(unknown.Requirements, r => r.Key == "hit-die" && r.Status == "unresolved");
    }

    [Fact]
    public void PatronAndPactAreExclusiveAndRequireParentClass()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        Assert.Equal("ineligible", service.Evaluate(fixture.Candidate("patron.warlock.fiend", 0)).Status);
        Assert.Equal("eligible", service.Evaluate(fixture.Candidate("patron.warlock.fiend", 1)).Status);
        var chosen = fixture.Candidate("patron.warlock.fiend", 1,
            ["patron.warlock.other"]);
        Assert.Equal("ineligible", service.Evaluate(chosen).Status);
        Assert.Contains(service.Evaluate(chosen).Requirements,
            requirement => requirement.Key == "exclusive-choice" && requirement.Status == "failed");
    }

    [Fact]
    public void InvocationLevelPactAndElectiveBudgetAreAllChecked()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        Assert.Equal("ineligible", service.Evaluate(fixture.Candidate("invocation.chain-gift", 1)).Status);
        Assert.Equal("ineligible", service.Evaluate(fixture.Candidate("invocation.chain-gift", 2)).Status);
        var affordable = fixture.Candidate("invocation.chain-gift", 2, ["pact.warlock.chain"]);
        Assert.Equal("eligible", service.Evaluate(affordable).Status);
        var overspent = fixture.Candidate("invocation.chain-gift", 2,
            ["pact.warlock.chain", "invocation.basic", "invocation.other"]);
        var outcome = service.Evaluate(overspent);
        Assert.Equal("ineligible", outcome.Status);
        Assert.Contains(outcome.Requirements, r => r.Key == "invocation-budget" && r.Status == "failed");
    }

    [Fact]
    public void ExplicitAndUnmodeledRequirementsNeverBecomeEligible()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        Assert.Equal("unresolved", service.Evaluate(fixture.Candidate("invocation.cantrip", 2)).Status);
        Assert.Equal("unresolved", service.Evaluate(fixture.Candidate("invocation.new-gate", 2)).Status);
        Assert.Equal("unresolved", service.Evaluate(fixture.Candidate("invocation.unknown", 2)).Status);
        Assert.Equal("unresolved", service.Evaluate(fixture.Candidate("invocation.basic", 2,
            ["invocation.unrecognized"])).Status);
        var duplicate = service.Evaluate(fixture.Candidate("invocation.basic", 2,
            ["invocation.basic"]));
        Assert.Equal("ineligible", duplicate.Status);
    }

    [Fact]
    public void StaleVersionAndAmbiguousClassHistoryAreNotApproved()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        Assert.Equal("invalid", service.Evaluate(fixture.Candidate("class.warlock", 1)
            with { Fingerprint = "stale" }).Status);
        var multipleClasses = fixture.Candidate("class.warlock", 1);
        multipleClasses = multipleClasses with { Character = multipleClasses.Character with {
            Advancements = [new("class.warlock", 1, "a"), new("class.secondary", 1, "b")]
        } };
        // Distinct class occurrences are valid under the approved multiclass policy.
        Assert.Equal("eligible", service.Evaluate(multipleClasses).Status);
        var duplicateOccurrence = multipleClasses with { Character = multipleClasses.Character with {
            Advancements = [new("class.warlock", 1, "a"), new("class.secondary", 1, "a")]
        } };
        Assert.Equal("unresolved", service.Evaluate(duplicateOccurrence).Status);
        var duplicateClass = fixture.Candidate("invocation.basic", 2) with { Character =
            fixture.Candidate("invocation.basic", 2).Character with {
                Advancements = [new("class.warlock", 1, "a"), new("class.warlock", 2, "b")]
            } };
        Assert.Equal("unresolved", service.Evaluate(duplicateClass).Status);
    }

    [Fact]
    public void BatchPreservesNativeDecisionsAndCandidateOrder()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        var first = fixture.Candidate("invocation.basic", 1);
        string[] ids = ["invocation.basic", "invocation.chain-gift", "invocation.cantrip", "invocation.unknown"];
        var batch = new NativeEligibilityBatchRequest(first.RulesetId, first.Fingerprint, first.Character, ids);
        var results = service.EvaluateBatch(batch);
        Assert.Equal(ids, results.Select(r => r.CandidateId));
        Assert.Equal(new[] { "eligible", "ineligible", "unresolved", "unresolved" },
            results.Select(r => r.Status));
        foreach (var result in results)
        {
            var single = service.Evaluate(first with { CandidateId = result.CandidateId });
            Assert.Equal(single.Status, result.Status);
            Assert.Equal(single.Eligible, result.Eligible);
            Assert.Equal(single.Requirements.ToArray(), result.Requirements.ToArray());
        }
        Assert.Throws<ArgumentException>(() => service.EvaluateBatch(batch with { CandidateIds = [] }));
        Assert.Throws<ArgumentException>(() => service.EvaluateBatch(batch with { CandidateIds = ["invocation.basic", "invocation.basic"] }));
        Assert.Throws<ArgumentException>(() => service.EvaluateBatch(batch with {
            CandidateIds = Enumerable.Range(0, NativeAdvancementEligibility.MaximumBatchSize + 1)
                .Select(i => "invocation." + i).ToArray() }));
        Assert.All(service.EvaluateBatch(batch with { Fingerprint = "stale" }),
            result => Assert.Equal("invalid", result.Status));
    }

    [Fact]
    public void PublishedSubclassRequiresParentMilestoneAndGrantsIndexedFeatures()
    {
        using var fixture = new Fixture();
        var service = new NativeAdvancementEligibility(fixture.Catalog);
        var candidate = fixture.Candidate("subclass.secondary.demo", 0);
        Assert.Equal("ineligible", service.Evaluate(candidate).Status);
        var atMilestone = candidate.Character with
        {
            Advancements = [new NativeAdvancement("class.secondary", 1, "secondary")]
        };
        Assert.Equal("eligible", service.Evaluate(candidate with { Character = atMilestone }).Status);
        Assert.Equal("unresolved", service.Evaluate(candidate with
        {
            CandidateId = "subclass.secondary.unpublished-feature", Character = atMilestone
        }).Status);
        Assert.Equal("ineligible", service.Evaluate(candidate with
        {
            Character = atMilestone with { SelectedOptions = ["subclass.secondary.alternate"] }
        }).Status);
    }

    [Fact]
    public void ClassOptionGroupsDescribeExistingChoicesAndBudgetWithoutClaimingAcquisition()
    {
        using var fixture = new Fixture();
        var projector = new NativeCharacterProjector(fixture.Catalog);
        var request = fixture.Candidate("class.warlock", 2,
            ["patron.warlock.fiend", "pact.warlock.chain", "invocation.basic"]).Character;
        var result = projector.Project(request);
        var groups = Assert.IsAssignableFrom<IReadOnlyList<NativeClassOptionGroup>>(result.ClassOptionGroups);
        Assert.Equal(3, groups.Count);
        Assert.All(groups, g =>
        {
            Assert.Equal("class.warlock", g.ClassId);
            Assert.Equal("a", g.OccurrenceId);
            Assert.Equal(2, g.ClassLevel);
        });
        var patron = Assert.Single(groups, g => g.GroupKey == "patron");
        Assert.Equal("single", patron.SlotMode);
        Assert.Equal(0, patron.OpenSlots);
        Assert.Equal(new[] { "patron.warlock.fiend" }, patron.SelectedValues);
        Assert.Contains(patron.Options, o => o.Value == "patron.warlock.other");
        var invocation = Assert.Single(groups, g => g.GroupKey == "invocation");
        Assert.Equal("numbered", invocation.SlotMode);
        Assert.Equal(2, invocation.Budget);
        Assert.Equal(1, invocation.Spent);
        Assert.Equal(1, invocation.OpenSlots);
        Assert.Equal(1, invocation.ReplacementsPerLevel);
        Assert.Contains(invocation.Options, o => o.Value == "invocation.chain-gift" && o.Cost == 1);
        Assert.Contains(result.RequiredChoices, id => id == "advancement.class.warlock.invocations:1");

        var multiclass = projector.Project(request with
        {
            Advancements = [new("class.warlock", 2, "a"), new("class.secondary", 1, "b")]
        });
        var subclass = Assert.Single(multiclass.ClassOptionGroups!, g => g.GroupKey == "subclass");
        Assert.Equal("class.secondary", subclass.ClassId);
        Assert.Equal("b", subclass.OccurrenceId);
        Assert.Equal(1, subclass.OpenSlots);
        Assert.Contains(subclass.Options, o => o.Value == "subclass.secondary.demo");
        Assert.DoesNotContain(subclass.Options, o => o.Value.StartsWith("pact.", StringComparison.Ordinal));

        var invalid = projector.Project(request with
        {
            Advancements = [new("class.warlock", 1, "a"), new("class.warlock", 2, "b")]
        });
        Assert.Empty(invalid.ClassOptionGroups!);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(),
            "rules-core-eligibility-" + Guid.NewGuid().ToString("N"));
        public NativeCatalogSnapshot Catalog { get; }

        public Fixture()
        {
            var dir = Path.Combine(_root, "first-party-001");
            Directory.CreateDirectory(Path.Combine(dir, "native"));
            File.WriteAllText(Path.Combine(dir, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(dir, "native", "classes.json"), """
                [
                  {"id":"class.warlock","name":"Warlock","kind":"class","definition":{"hitDie":{"number":1,"faces":8},"progression":[
                    {"level":1,"invocationsElectiveTotal":1},
                    {"level":2,"invocationsElectiveTotal":2}
                  ]}},
                  {"id":"class.secondary","name":"Secondary","kind":"class","definition":{"progression":[
                    {"level":1,"subclassMilestone":true}
                  ]}}
                ]
                """);
            File.WriteAllText(Path.Combine(dir, "native", "options.json"), """
                [
                  {"id":"subclass.secondary.demo","name":"Demo","kind":"subclass","parentClass":"class.secondary","definition":{"progression":[{"level":1,"featureGrants":["class-feature.secondary.demo"]}]}},
                  {"id":"subclass.secondary.alternate","name":"Alternate","kind":"subclass","parentClass":"class.secondary","definition":{"progression":[{"level":1,"featureGrants":["class-feature.secondary.alternate"]}]}},
                  {"id":"subclass.secondary.unpublished-feature","name":"Incomplete","kind":"subclass","parentClass":"class.secondary","definition":{"progression":[{"level":1,"featureGrants":["class-feature.secondary.missing"]}]}},
                  {"id":"class-feature.secondary.demo","name":"Demo Feature","kind":"classFeature","parentClass":"class.secondary","parentSubclass":"subclass.secondary.demo","classLevel":1,"definition":{}},
                  {"id":"class-feature.secondary.alternate","name":"Alternate Feature","kind":"classFeature","parentClass":"class.secondary","parentSubclass":"subclass.secondary.alternate","classLevel":1,"definition":{}},
                  {"id":"patron.warlock.fiend","name":"Fiend","kind":"patron","parentClass":"class.warlock","availableAtWarlockLevel":1},
                  {"id":"patron.warlock.other","name":"Other","kind":"patron","parentClass":"class.warlock","availableAtWarlockLevel":1},
                  {"id":"pact.warlock.chain","name":"Chain","kind":"pact","parentClass":"class.warlock","availableAtWarlockLevel":1},
                  {"id":"invocation.basic","name":"Basic","kind":"invocation","parentClass":"class.warlock","minimumWarlockLevel":1,"cost":1,"repeatable":false},
                  {"id":"invocation.chain-gift","name":"Chain Gift","kind":"invocation","parentClass":"class.warlock","minimumWarlockLevel":2,"requiredPact":"pact.warlock.chain","cost":1,"repeatable":false},
                  {"id":"invocation.other","name":"Other Invocation","kind":"invocation","parentClass":"class.warlock","minimumWarlockLevel":1,"cost":1,"repeatable":false},
                  {"id":"invocation.cantrip","name":"Cantrip","kind":"invocation","parentClass":"class.warlock","minimumWarlockLevel":1,"cost":1,"cantripPrerequisite":"known damaged cantrip"},
                  {"id":"invocation.new-gate","name":"New Gate","kind":"invocation","parentClass":"class.warlock","minimumWarlockLevel":1,"cost":1,"requiredSpellLevel":3}
                ]
                """);
            Catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_root, "first-party-001"));
        }

        public NativeEligibilityRequest Candidate(string id, int warlockLevel,
            IReadOnlyList<string>? selected = null)
        {
            var character = new NativeCharacterRequest("first-party-001", Catalog.Fingerprint,
                new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 12,
                    ["constitution"] = 10, ["intelligence"] = 10, ["wisdom"] = 10,
                    ["charisma"] = 16 },
                warlockLevel == 0 ? [] : [new NativeAdvancement("class.warlock", warlockLevel, "a")],
                SelectedOptions: selected);
            return new NativeEligibilityRequest("first-party-001", Catalog.Fingerprint, id, character);
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
    }
}
