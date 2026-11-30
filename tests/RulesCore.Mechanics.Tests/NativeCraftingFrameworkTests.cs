using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeCraftingFrameworkTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "craft-framework-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly NativeCraftingRequest _request;
    private readonly Authority _authority;

    public NativeCraftingFrameworkTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "class.json"),
            """{"id":"class.demo","name":"Demo","kind":"class"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """[{"id":"competency.smithing","name":"Smithing","kind":"competency"},{"id":"competency.tinkering","name":"Tinkering","kind":"competency"}]""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "character", 4, Guid.NewGuid(), new(Definition: Ref("root-recipe")));
        _authority = new(new(_request.RulesetId, _request.Fingerprint, "character", 4, "verified-context",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4, new(_request.RulesetId, _request.Fingerprint,
                    new Dictionary<string,int>(), []), new Dictionary<string, NativeCompetencyTrainingState>(), "actor-evidence")
            },
            new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 2) },
            new HashSet<Guid>(), [new("crafter", "character")]));
    }

    [Theory]
    [InlineData("manufacturing", NativeCraftingSubsystem.Cooking)]
    [InlineData("salvaging", NativeCraftingSubsystem.Manufacturing)]
    public void DeferredOrMismatchedRoutesRemainUnresolved(string id, NativeCraftingSubsystem subsystem)
    {
        Recipe("root-recipe", id);
        var plan = Run(Procedure(id, subsystem, _ => Done([], [Product("final")])));
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void ImmediateResolutionReturnsIndependentProductAndResourceConsequences()
    {
        Recipe("root-recipe", "manufacturing");
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => Done([new("use-ore", "ore", 1, 1)], [Product("finished")])));
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(_request, plan.Request);
        Assert.Equal("verified-context", plan.AuthorityEvidenceId);
        Assert.Equal("root-recipe", Assert.Single(plan.Invocations).Definition!.DefinitionId);
        Assert.Equal(1L, Assert.Single(plan.Resources).ConsumedQuantity);
        Assert.Equal(1L, Assert.Single(plan.Resources).RetainedQuantity);
        Assert.Equal("finished", Assert.Single(plan.Products).ProductId);
    }

    [Fact]
    public void AdditionalInteractionReturnsNoCommittableConsequences()
    {
        Recipe("root-recipe", "manufacturing");
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => new(NativeCraftingPlanStatus.NeedsInput, "roll-required", [], [], [new("roll", "check")])));
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, plan.Status);
        Assert.Equal("root/roll", Assert.Single(plan.RequiredInputs).Key);
        Assert.Empty(plan.Resources);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void CrossSubsystemCompositionUsesOnlyExplicitAlternativeAndRootPublishesProduct()
    {
        Recipe("root-recipe", "forging");
        Recipe("child-recipe", "enchanting", [
            new("qualification", new("technique", "default", "crafter"),
                ContextualSubstitutions: new Dictionary<string, NativeCraftingContextualSubstitution> {
                    ["forge-context"] = new("forging", new("technique", "forge", "crafter"))
                })
        ]);
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting,
            _ => Done([new("child-use", "ore", 1)], [Product("child-intermediate", NativeCraftingProductKind.Intermediate)]));
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var result = scope.Invoke(new("enchant", new(Definition: Ref("child-recipe")),
                new Dictionary<string, string> { ["qualification"] = "forge-context" }));
            Assert.Equal("child-intermediate", Assert.Single(result.Products).ProductId);
            return Done([new("root-use", "ore", 1)], [Product("final")]) with {
                IntermediateUses = [new("use-intermediate", "enchant", "child-intermediate", 1)] };
        }, ["enchanting"]);
        var plan = Run(root, child);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(2, plan.Resources.Count);
        Assert.Equal("final", Assert.Single(plan.Products).ProductId);
        Assert.Equal("forge-context", plan.Invocations.Single(i => i.InvocationId == "enchant").Substitutions["qualification"]);
    }

    [Theory]
    [InlineData("unknown", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("default", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("forge", NativeCraftingPlanStatus.Resolved)]
    public void RecipeRequirementIsResolvedBeforeProcedureExecution(string subject, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing", [new("technique", new("technique", subject, "crafter"))]);
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => Done([], [Product("final")])));
        Assert.Equal(expected, plan.Status);
        Assert.Equal(expected == NativeCraftingPlanStatus.Resolved ? 1 : 0, plan.Products.Count);
    }

    [Theory]
    [InlineData("cycle")]
    [InlineData("duplicate")]
    [InlineData("overdraw")]
    [InlineData("duplicate-use")]
    [InlineData("unapproved-substitution")]
    public void CompositionFailsClosedWithoutPartialConsequences(string mode)
    {
        Recipe("root-recipe", "forging");
        Recipe("child-recipe", "enchanting");
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, scope =>
        {
            if (mode == "cycle") scope.Invoke(new("cycle", new(Definition: Ref("root-recipe"))));
            return Done([new("shared-use", "ore", 1)], []);
        }, ["forging"]);
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            scope.Invoke(new("child", new(Definition: Ref("child-recipe")), mode == "unapproved-substitution"
                ? new Dictionary<string, string> { ["unknown"] = "unknown" } : null));
            if (mode == "duplicate") scope.Invoke(new("child", new(Definition: Ref("child-recipe"))));
            return Done([new(mode == "duplicate-use" ? "shared-use" : "root-use", "ore",
                mode == "overdraw" ? 2 : 1)], [Product("final")]);
        }, ["enchanting"]);
        var plan = Run(root, child);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Empty(plan.Resources);
        Assert.Empty(plan.Products);
    }

    [Fact]
    public void StaleOrPreviouslyCommittedOperationsCannotProduceConsequences()
    {
        Recipe("root-recipe", "manufacturing");
        var framework = new NativeCraftingFramework(_catalog, _authority, [
            Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, _ => Done([], [Product("final")]))
        ]);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved,
            framework.Resolve(_request with { Fingerprint = "stale" }).Status);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved,
            framework.Resolve(_request with { StateRevision = 3 }).Status);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved,
            framework.Resolve(_request with { Selection = new(Definition: Ref("root-recipe") with { Revision = "stale" }) }).Status);
        _authority.Context = _authority.Context with { CommittedOperations = new HashSet<Guid> { _request.OperationId } };
        var replay = framework.Resolve(_request);
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, replay.Status);
        Assert.Empty(replay.Products);
        Assert.Empty(replay.Resources);
    }

    [Theory]
    [InlineData("prepared", NativeCraftingPlanStatus.Resolved)]
    [InlineData("arbitrary", NativeCraftingPlanStatus.Unresolved)]
    public void PersistentTransitionMustBeDeclared(string next, NativeCraftingPlanStatus expected)
    {
        _authority.Context = _authority.Context with { Activity = Activity("started"), ActivityId = "activity" };
        Recipe("root-recipe", "manufacturing");
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => Done([], []) with { ActivityUpdate = new(next, 1, JsonSerializer.SerializeToElement(new { })) });
        procedure = procedure with { Descriptor = procedure.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new("started", "prepared")]
        }, Mode = _ => NativeCraftingExecutionKind.Persistent };
        var result = new NativeCraftingFramework(_catalog, _authority, [procedure])
            .Resolve(_request with { ActivityId = "activity", ActivityRevision = 0 });
        Assert.Equal(expected, result.Status);
        Assert.Equal(expected == NativeCraftingPlanStatus.Resolved ? next : null, result.NextActivity?.Lifecycle);
    }

    [Fact]
    public void ResumedCheckUsesNativeRollResolutionAndDistinguishesManualEvidence()
    {
        Recipe("root-recipe", "manufacturing");
        _authority.Context = _authority.Context with { Inputs = [new("root", "roll", "manual-die", NativeCraftingInputOrigin.ManualAdjudication, JsonSerializer.SerializeToElement(12))] };
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var input = scope.GetInput("roll");
            Assert.NotNull(input);
            Assert.Equal(NativeCraftingInputOrigin.ManualAdjudication, input.Origin);
            Assert.Null(scope.GetInput("unsupported"));
            var roll = NativeRolls.Resolve(NativeRollMode.Normal, input.Value.GetInt32());
            Assert.Equal(12, roll.Selected);
            return Done([], [Product("final")]);
        }));
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
    }


    [Theory]
    [InlineData("wild-cooking", true)]
    [InlineData("disenchanting", false)]
    [InlineData("unsupported", false)]
    public void RecipeFreeSelectionDoesNotLoadAnAuthoredDefinition(string procedureId, bool allowed)
    {
        var subsystem = procedureId == "disenchanting" ? NativeCraftingSubsystem.Enchanting : NativeCraftingSubsystem.Cooking;
        var plan = new NativeCraftingFramework(_catalog, _authority,
            [Procedure(procedureId, subsystem, scope =>
            {
                Assert.Null(scope.Recipe);
                return Done([], [Product("meal")]);
            })]).Resolve(_request with { Selection = new(ProcedureId: procedureId) });
        Assert.Equal(allowed ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved, plan.Status);
        Assert.Equal(allowed ? 1 : 0, plan.Products.Count);
        Assert.Equal(0, _authority.DefinitionReads);
    }

    [Fact]
    public void ExactTechniqueReferenceAndContradictorySelection()
    {
        Recipe("root-recipe", "manufacturing");
        _authority.Recipes["root-recipe"] = _authority.Recipes["root-recipe"] with { Kind = NativeCraftingDefinitionKind.Technique };
        var framework = new NativeCraftingFramework(_catalog, _authority,
            [Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
            {
                Assert.Equal(NativeCraftingDefinitionKind.Technique, scope.Recipe!.Kind);
                return Done([], [Product("final")]);
            })]);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, framework.Resolve(_request).Status);
        Assert.Equal(Ref("root-recipe"), _authority.LastReference);
        foreach (var selection in new NativeCraftingSelection[] {
            new("wild-cooking", Ref("root-recipe")),
            new(Definition: Ref("root-recipe") with { SourceId = "foreign" }),
            new(Definition: Ref("root-recipe") with { Revision = "stale" }) })
        {
            var result = framework.Resolve(_request with { Selection = selection });
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
            Assert.Empty(result.Products);
        }
    }

    [Fact]
    public void SameManufacturingHandlerSelectsModeAndResumesProductionWithoutDoubleSpending()
    {
        Recipe("root-recipe", "manufacturing");
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (scope.Recipe!.Parameters.Count == 0) return Done([], [Product("simple")]);
            var state = scope.Context.Activity;
            if (state is null)
            {
                var check = scope.GetInput("roll");
                var choice = scope.GetInput("stage-choice");
                if (check is null || choice is null)
                    return new(NativeCraftingPlanStatus.NeedsInput, "production-input-required", [], [],
                        [new("roll", "check"), new("stage-choice", "choice")]);
                Assert.Equal(NativeCraftingInputOrigin.VerifiedEvent, check.Origin);
                Assert.Equal(NativeCraftingInputOrigin.VerifiedChoice, choice.Origin);
                Assert.Equal(15, NativeRolls.Resolve(NativeRollMode.Normal, check.Value.GetInt32()).Selected);
                return Done([new("first-stage-ore", "ore", 1)], [Product("blank", NativeCraftingProductKind.Intermediate)]) with
                {
                    ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new {
                        laborMinutes = 60, elapsedMinutes = 120, stages = new[] { "rough-cut" },
                        checks = new[] { check.EvidenceId }, choices = new[] { choice.EvidenceId },
                        recurringRequirements = new[] { "fuel-period-1" } }))
                };
            }
            Assert.Equal(60, state.Progress.GetProperty("laborMinutes").GetInt32());
            Assert.Equal("rough-cut", state.Progress.GetProperty("stages")[0].GetString());
            Assert.Equal("verified-check-1", state.Progress.GetProperty("checks")[0].GetString());
            Assert.Equal("verified-choice-1", state.Progress.GetProperty("choices")[0].GetString());
            Assert.Equal("fuel-period-1", state.Progress.GetProperty("recurringRequirements")[0].GetString());
            Assert.Contains("first-stage-ore", state.CommittedConsequenceIds);
            Assert.Equal("blank", Assert.Single(scope.Intermediates).Product.ProductId);
            return Done([new("second-stage-ore", "ore", 1)], [Product("finished")]) with
            {
                IntermediateUses = [new("finish-blank", "root", "blank", 1)],
                ActivityUpdate = new("complete", 1, JsonSerializer.SerializeToElement(new {
                    laborMinutes = 120, elapsedMinutes = 180, stages = new[] { "rough-cut", "finish" },
                    recurringRequirements = new[] { "fuel-period-1", "fuel-period-2" } }))
            };
        });
        procedure = procedure with { Descriptor = procedure.Descriptor with {
            ParameterKeys = new HashSet<string> { "production" },
            InputKeys = new HashSet<string> { "roll", "stage-choice" },
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working"), new("working", "complete")]
        }, Mode = s => s.Recipe!.Parameters.ContainsKey("production") ? NativeCraftingExecutionKind.Persistent : NativeCraftingExecutionKind.Immediate };
        var framework = new NativeCraftingFramework(_catalog, _authority, [procedure]);
        Assert.Equal("simple", Assert.Single(framework.Resolve(_request).Products).ProductId);
        _authority.Recipes["root-recipe"] = _authority.Recipes["root-recipe"] with {
            Reference = Ref("root-recipe") with { Revision = "v2" },
            Parameters = new Dictionary<string, JsonElement> { ["production"] = JsonSerializer.SerializeToElement(true) } };
        var production = _request with { Selection = new(Definition: _authority.Recipes["root-recipe"].Reference) };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, framework.Resolve(production).Status);
        _authority.Context = _authority.Context with { ActivityId = "production" };
        production = production with { ActivityId = "production" };
        var pending = framework.Resolve(production);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Null(pending.NextActivity);
        Assert.Empty(pending.Resources);
        _authority.Context = _authority.Context with { Inputs = [
            new("root", "roll", "verified-check-1", NativeCraftingInputOrigin.VerifiedEvent, JsonSerializer.SerializeToElement(15)),
            new("root", "stage-choice", "verified-choice-1", NativeCraftingInputOrigin.VerifiedChoice, JsonSerializer.SerializeToElement("rough-cut"))
        ] };
        var first = framework.Resolve(production);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Empty(first.Products);
        Assert.Single(first.Resources);
        var saved = first.NextActivity!;
        Assert.Equal(0L, saved.Revision);
        _authority.Context = _authority.Context with {
            Activity = saved, Inputs = [],
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 1) },
            CommittedOperations = new HashSet<Guid> { production.OperationId }
        };
        Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, framework.Resolve(production).Status);
        var resume = production with { OperationId = Guid.NewGuid(), ActivityRevision = saved.Revision };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, framework.Resolve(resume with { ActivityRevision = 9 }).Status);
        var second = framework.Resolve(resume);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        Assert.Equal("second-stage-ore", Assert.Single(second.Resources).UseId);
        Assert.Equal("finished", Assert.Single(second.Products).ProductId);
        Assert.Equal(1L, second.NextActivity!.Revision);
        Assert.Empty(second.NextActivity.Intermediates);
        Assert.Equal(120, second.NextActivity.Progress.GetProperty("laborMinutes").GetInt32());
        // A newly issued operation may not repeat an already committed consequence.
        var repeat = procedure with { Handler = _ => Done([new("first-stage-ore", "ore", 1)], []) with {
            ActivityUpdate = new("complete", 1, JsonSerializer.SerializeToElement(new { })) } };
        var rejected = new NativeCraftingFramework(_catalog, _authority, [repeat]).Resolve(resume);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, rejected.Status);
        Assert.Empty(rejected.Resources);
    }

    [Theory]
    [InlineData(1, false, NativeCraftingPlanStatus.Ineligible)]
    [InlineData(2, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData(3, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData(2, true, NativeCraftingPlanStatus.Unresolved)]
    public void CollaborationUsesUniqueCharactersAndVerifiedAssignments(int count, bool stale, NativeCraftingPlanStatus expected)
    {
        var actors = _authority.Context.Participants.ToDictionary(p => p.Key, p => p.Value);
        var roles = new List<NativeCraftingRoleAssignment> { new("crafter", "character"), new("helper", "character") };
        var revisions = new List<NativeCraftingParticipantRevision>();
        for (var i = 1; i < count; i++)
        {
            var id = "actor-" + i;
            actors.Add(id, actors["character"] with { CharacterId = id, StateRevision = 7, EvidenceId = id + "-evidence" });
            roles.Add(new("crafter", id));
            revisions.Add(new(id, stale ? 6 : 7));
        }
        _authority.Context = _authority.Context with {
            Participants = actors, Roles = roles,
            Contributions = [new("root", "stage", "helper", "character", "stage-evidence")]
        };
        Recipe("root-recipe", "manufacturing", [
            new("team", new("technique", "forge", "crafter", Quantifier: NativeCraftingParticipantQuantifier.Collective, MinimumParticipants: 2))
        ]);
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            Assert.Equal(count, scope.ParticipantsForRole("crafter").Count);
            Assert.Equal("character", Assert.Single(scope.ParticipantsForRole("helper")).CharacterId);
            Assert.Equal("stage-evidence", Assert.Single(scope.Contributors("stage")).EvidenceId);
            return Done([], [Product("final")]);
        });
        procedure = procedure with { Descriptor = procedure.Descriptor with { ContributionKeys = new HashSet<string> { "stage" } } };
        var plan = new NativeCraftingFramework(_catalog, _authority, [procedure])
            .Resolve(_request with { ParticipantRevisions = revisions });
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
            {
            Assert.Equal(count, plan.ParticipantRevisions!.Count);
            Assert.Equal(count, plan.ParticipantEvidence!.Count);
            Assert.Equal(count + 1, plan.RoleAssignments!.Count);
        }
        else Assert.Empty(plan.Products);
    }

    [Theory]
    [InlineData(null, false, false, NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("tinkering", false, false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("default", false, false, NativeCraftingPlanStatus.Ineligible)]
    [InlineData("tinkering", true, false, NativeCraftingPlanStatus.Ineligible)]
    [InlineData("tinkering", true, true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("invalid", false, false, NativeCraftingPlanStatus.Unresolved)]
    public void OrdinaryCompetencyAlternativesAndCombinedRequirements(string? choice, bool combined, bool trainedSmith, NativeCraftingPlanStatus expected)
    {
        var actor = _authority.Context.Participants["character"] with {
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.tinkering"] = new(2, false), ["competency.smithing"] = new(trainedSmith ? 2 : 0, false) }
        };
        var requirements = new List<NativeCraftingRequirement> {
            new("trade", new("competency", "competency.smithing", "crafter", 2),
                new Dictionary<string, NativeCraftingRequirementOption> { ["tinkering"] = new("competency", "competency.tinkering", "crafter", 2) })
        };
        if (combined) requirements.Add(new("also-smith", new("competency", "competency.smithing", "crafter", 1)));
        Recipe("root-recipe", "manufacturing", requirements);
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = actor },
            QualificationChoices = choice is null ? [] : [new("root", "trade", choice, "verified-choice")]
        };
        var plan = Run(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, _ => Done([], [Product("final")])));
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.NeedsInput)
            Assert.Equal(new[] { "default", "tinkering" }, Assert.Single(plan.RequiredInputs).Options);
        if (expected == NativeCraftingPlanStatus.Resolved)
            Assert.Equal("verified-choice", Assert.Single(plan.Invocations).RequirementEvidence["trade/choice"]);
        else Assert.Empty(plan.Products);
    }

    [Fact]
    public void RecipeCanNotOmitOrOverrideMandatoryRequirement()
    {
        Recipe("root-recipe", "manufacturing");
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, _ => Done([], [Product("final")]));
        procedure = procedure with { Descriptor = procedure.Descriptor with {
            MandatoryRequirements = [new("mandatory", new("technique", "default", "crafter"))]
        }};
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, Run(procedure).Status);
        _authority.Recipes["root-recipe"] = _authority.Recipes["root-recipe"] with {
            Requirements = [new("mandatory", new("technique", "forge", "crafter"))]
        };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Run(procedure).Status);
    }

    [Theory]
    [InlineData("valid", NativeCraftingPlanStatus.Resolved)]
    [InlineData("stale-item", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unverified-spell", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate-spell", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("overdraw", NativeCraftingPlanStatus.Unresolved)]
    public void ItemModificationAndNativeResourceSpendingShareOnePlan(string mode, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "enchanting");
        var item = Product("existing") with { Properties = [new("original", Ref("property"), "original-source")] };
        var modified = item with { Properties = [item.Properties[0], new("new", Ref("effect"), "enchant-source")] };
        _authority.Context = _authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["item-occurrence"] = new("item-occurrence", item.Definition, 1) },
            ExistingItems = [new("item-occurrence", 8, item)],
            ResourcePools = [
                new("character", new("energy", 3, 3, "long-rest"), "energy-evidence"),
                new("character", new("slot-1", 2, 2, "long-rest", 1), "slot-evidence")
            ],
            SpellExpenditures = [new("cast-1", "character", "slot-1", 1, Ref("spell"), "cast-evidence")]
        };
        var plan = Run(Procedure("enchanting", NativeCraftingSubsystem.Enchanting, _ =>
        {
            var spends = new List<NativeCraftingPoolSpend> {
                new("energy-use", "character", "energy", mode == "overdraw" ? 4 : 2),
                new("cast-use", "character", "slot-1", 1, mode == "unverified-spell" ? null : "cast-1")
            };
            if (mode == "duplicate-spell") spends.Add(new("cast-use-again", "character", "slot-1", 1, "cast-1"));
            return Done([], []) with {
                ItemChanges = [new("modify-item", "item-occurrence", mode == "stale-item" ? 7 : 8, modified)],
                PoolSpends = spends
            };
        }));
        Assert.Equal(expected, plan.Status);
        Assert.Empty(plan.Products);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal("existing", Assert.Single(plan.ItemChanges!).Result.ProductId);
            Assert.Equal(2, Assert.Single(plan.ItemChanges!).Result.Properties.Count);
            Assert.Equal(1, plan.PoolChanges![0].Change.Current);
            Assert.Equal("cast-evidence", plan.PoolChanges[1].Spell!.EvidenceId);
        }
        else { Assert.Empty(plan.ItemChanges!); Assert.Empty(plan.PoolChanges!); }
    }

    [Fact]
    public void PersistentCompositionStoresChildProgressAndConsumesIntermediateOnce()
    {
        Recipe("root-recipe", "forging");
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, _ =>
            Done([new("child-resource", "ore", 1)], [Product("prepared", NativeCraftingProductKind.Intermediate)]) with {
                ComposedProgress = JsonSerializer.SerializeToElement(new { completedCheck = "child-check" })
            });
        child = child with { Descriptor = child.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent }
        }, Mode = _ => NativeCraftingExecutionKind.Persistent };
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (scope.Context.Activity is null)
            {
                var childStep = scope.Invoke(new("child", new(ProcedureId: "enchanting")));
                return Done([], []) with { ActivityUpdate = new("working", 1, childStep.ComposedProgress!.Value) };
            }
            Assert.Equal("child-check", scope.Context.Activity.Progress.GetProperty("completedCheck").GetString());
            Assert.Equal("prepared", Assert.Single(scope.Intermediates).Product.ProductId);
            return Done([], [Product("finished")]) with {
                IntermediateUses = [new("take-prepared", "child", "prepared", 1)],
                ActivityUpdate = new("complete", 1, JsonSerializer.SerializeToElement(new { }))
            };
        }, ["enchanting"]);
        root = root with { Descriptor = root.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working"), new("working", "complete")]
        }, Mode = _ => NativeCraftingExecutionKind.Persistent };
        _authority.Context = _authority.Context with { ActivityId = "forge" };
        var framework = new NativeCraftingFramework(_catalog, _authority, [root, child]);
        var request = _request with { ActivityId = "forge" };
        var first = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Empty(first.Products);
        Assert.Single(first.Resources);
        Assert.Equal("child", Assert.Single(first.NextActivity!.Intermediates).InvocationId);
        Assert.Equal("enchanting", Assert.Single(first.NextActivity.Intermediates).ProcedureId);
        Assert.Null(Assert.Single(first.NextActivity.Intermediates).Definition);
        _authority.Context = _authority.Context with { Activity = first.NextActivity,
            CommittedOperations = new HashSet<Guid> { request.OperationId } };
        var second = framework.Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        Assert.Empty(second.Resources);
        Assert.Equal("finished", Assert.Single(second.Products).ProductId);
        Assert.Empty(second.NextActivity!.Intermediates);
        var duplicate = root with { Handler = s => root.Handler(s) with {
            IntermediateUses = [new("take-prepared", "child", "prepared", 1), new("take-again", "child", "prepared", 1)]
        }};
        var rejected = new NativeCraftingFramework(_catalog, _authority, [duplicate, child])
            .Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, rejected.Status);
        Assert.Empty(rejected.Products);
    }


    [Theory]
    [InlineData(NativeCraftingParticipantQuantifier.Any, true)]
    [InlineData(NativeCraftingParticipantQuantifier.All, false)]
    public void IndividualQualificationsAreNotSummedAcrossCollaborators(NativeCraftingParticipantQuantifier quantifier, bool allowed)
    {
        var primary = _authority.Context.Participants["character"] with {
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(2, false) }
        };
        var helper = primary with { CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-evidence",
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(1, false) } };
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = primary, ["helper"] = helper },
            Roles = [new("crafter", "character"), new("crafter", "helper")]
        };
        Recipe("root-recipe", "manufacturing", [
            new("trade", new("competency", "competency.smithing", "crafter", 2, Quantifier: quantifier, MinimumParticipants: 2))
        ]);
        var plan = new NativeCraftingFramework(_catalog, _authority,
            [Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, _ => Done([], [Product("final")]))])
            .Resolve(_request with { ParticipantRevisions = [new("helper", 7)] });
        Assert.Equal(allowed ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Ineligible, plan.Status);
        Assert.Equal(allowed ? 1 : 0, plan.Products.Count);
    }

    [Fact]
    public void ExplicitTrustedRegistrationCanExtendButNotReplaceReservedRoutes()
    {
        var p = Procedure("future-native-procedure", NativeCraftingSubsystem.Cooking, _ => Done([], [Product("final")]));
        var request = _request with { Selection = new(ProcedureId: p.Descriptor.Id) };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, new NativeCraftingFramework(_catalog, _authority, [p]).Resolve(request).Status);
        var registered = new NativeCraftingFramework(_catalog, _authority, [p],
            [new(p.Descriptor.Id, NativeCraftingSubsystem.Cooking, false)]);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, registered.Resolve(request).Status);
        Assert.Throws<ArgumentException>(() => new NativeCraftingFramework(_catalog, _authority, [p],
            [new("salvaging", NativeCraftingSubsystem.Manufacturing, false)]));
    }


    [Theory]
    [InlineData("separate", NativeCraftingPlanStatus.Resolved)]
    [InlineData("unqualified-child", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("unassigned-contributor", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unassigned-input", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("stale", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unauthorized", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("bad-role-evidence", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("inherited", NativeCraftingPlanStatus.Resolved)]
    [InlineData("inheritance-denied", NativeCraftingPlanStatus.Unresolved)]
    public void ComposedInvocationsUseOnlyAuthorizedRoleScopes(string scenario, NativeCraftingPlanStatus expected)
    {
        var primary = _authority.Context.Participants["character"] with
        {
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(3, false) }
        };
        var helper = primary with { CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-evidence",
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> { ["competency.tinkering"] = new(3, false) } };
        var inherit = scenario is "inherited" or "inheritance-denied";
        var childActor = scenario == "unqualified-child" ? "character" : "helper";
        _authority.Context = _authority.Context with
        {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = primary, ["helper"] = helper },
            Roles = [new("crafter", "character"), new("crafter", "helper"), new("helper", "character")],
            InvocationRoles = [
                new("root", "crafter", NativeCraftingRoleScopeKind.Explicit, ["character"], "root-role"),
                new("child", "crafter", inherit ? NativeCraftingRoleScopeKind.Parent : NativeCraftingRoleScopeKind.Explicit,
                    inherit ? [] : [scenario == "unauthorized" ? "outsider" : childActor],
                    scenario == "bad-role-evidence" ? "" : "child-role")
            ],
            Contributions = scenario == "unassigned-contributor"
                ? [new("child", "perform", "crafter", "character", "wrong-performer")]
                : inherit ? [new("child", "perform", "crafter", "character", "child-performer")]
                : [new("child", "perform", "crafter", childActor, "child-performer")],
            Inputs = scenario == "unassigned-input"
                ? [new("child", "roll", "wrong-roll", NativeCraftingInputOrigin.VerifiedEvent,
                    JsonSerializer.SerializeToElement(15), "crafter", "character", "perform")]
                : []
        };
        Recipe("root-recipe", "manufacturing", [new("trade", new("competency", "competency.smithing", "crafter", 2))]);
        var childRequirement = inherit ? "competency.smithing" : "competency.tinkering";
        Recipe("child-recipe", "enchanting", [new("trade",
            new("competency", childRequirement, "crafter", 2, ContributionKey: "perform"))]);
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, scope =>
        {
            Assert.Equal(inherit ? "character" : "helper", Assert.Single(scope.ParticipantsForRole("crafter")).CharacterId);
            Assert.Equal(inherit ? "character" : "helper", Assert.Single(scope.Contributors("perform")).CharacterId);
            // This role has no override and deliberately remains activity-wide.
            Assert.Equal("character", Assert.Single(scope.ParticipantsForRole("helper")).CharacterId);
            return Done([], []);
        });
        child = child with { Descriptor = child.Descriptor with {
            ContributionKeys = new HashSet<string> { "perform" },
            InheritableParticipantRoles = scenario == "inheritance-denied" ? null : new HashSet<string> { "crafter" }
        }};
        var root = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            Assert.Equal("character", Assert.Single(scope.ParticipantsForRole("crafter")).CharacterId);
            scope.Invoke(new("child", new(Definition: Ref("child-recipe"))));
            return Done([], [Product("final")]);
        }, ["enchanting"]);
        var plan = new NativeCraftingFramework(_catalog, _authority, [root, child])
            .Resolve(_request with { ParticipantRevisions = [new("helper", scenario == "stale" ? 6 : 7)] });
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(2, plan.ParticipantRevisions!.Count);
            Assert.Equal(inherit ? "character" : "helper",
                Assert.Single(plan.RequirementOutcomes!.Where(o => o.InvocationId == "child")).ParticipantIds.Single());
            var binding = plan.Invocations.Single(i => i.InvocationId == "child");
            Assert.Equal("child-role", Assert.Single(binding.RoleScopes!).EvidenceId);
            Assert.Equal(inherit ? "character" : "helper",
                Assert.Single(binding.EffectiveRoles!.Where(x => x.Role == "crafter")).CharacterId);
        }
        else Assert.Empty(plan.Products);
    }

    [Theory]
    [InlineData(false, NativeCraftingPlanStatus.Ineligible)]
    [InlineData(true, NativeCraftingPlanStatus.Resolved)]
    public void ScopedCollectiveQualificationUsesActualContributors(bool includeHelper, NativeCraftingPlanStatus expected)
    {
        var primary = _authority.Context.Participants["character"];
        var helper = primary with { CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-evidence" };
        _authority.Context = _authority.Context with
        {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = primary, ["helper"] = helper },
            InvocationRoles = [new("root", "crafter", NativeCraftingRoleScopeKind.Explicit,
                ["character", "helper"], "team-evidence")],
            Contributions = includeHelper
                ? [new("root", "team", "crafter", "character", "primary-work"), new("root", "team", "crafter", "helper", "helper-work")]
                : [new("root", "team", "crafter", "character", "primary-work")]
        };
        Recipe("root-recipe", "manufacturing", [new("team",
            new("technique", "team", "crafter", Quantifier: NativeCraftingParticipantQuantifier.Collective,
                MinimumParticipants: 2, ContributionKey: "team"))]);
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, _ => Done([], [Product("final")]));
        procedure = procedure with
        {
            Descriptor = procedure.Descriptor with { ContributionKeys = new HashSet<string> { "team" } },
            RequirementEvaluator = (_, _, actors) => new(actors.Select(a => a.CharacterId).Distinct().Count() == 2, "collective-evidence")
        };
        var plan = new NativeCraftingFramework(_catalog, _authority, [procedure])
            .Resolve(_request with { ParticipantRevisions = [new("helper", 7)] });
        Assert.Equal(expected, plan.Status);
        Assert.Equal(includeHelper ? 2 : 1, Assert.Single(plan.RequirementOutcomes!).ParticipantIds.Count);
    }

    [Theory]
    [InlineData(NativeCraftingRequirementPhase.Initiation, "unmet", NativeCraftingPlanStatus.Ineligible)]
    [InlineData(NativeCraftingRequirementPhase.Execution, "unmet", NativeCraftingPlanStatus.Resolved)]
    [InlineData(NativeCraftingRequirementPhase.Execution, "unknown", NativeCraftingPlanStatus.Unresolved)]
    [InlineData(NativeCraftingRequirementPhase.Execution, "omitted", NativeCraftingPlanStatus.Unresolved)]
    [InlineData(NativeCraftingRequirementPhase.Execution, "duplicate", NativeCraftingPlanStatus.Unresolved)]
    [InlineData(NativeCraftingRequirementPhase.Stage, "unmet", NativeCraftingPlanStatus.Resolved)]
    [InlineData(NativeCraftingRequirementPhase.Completion, "unmet", NativeCraftingPlanStatus.Resolved)]
    public void TimedRequirementFailureIsDistinctFromUnresolvedEvidence(NativeCraftingRequirementPhase phase,
        string scenario, NativeCraftingPlanStatus expected)
    {
        var phaseKey = phase == NativeCraftingRequirementPhase.Stage ? "finish" : null;
        Recipe("root-recipe", "manufacturing", [new("fuel", new("technique", scenario == "unknown" ? "unknown" : "default", "crafter"),
            Phase: phase, PhaseKey: phaseKey)]);
        var ran = false;
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            ran = true;
            Assert.Equal(phase, Assert.Single(scope.Requirements).Phase);
            if (scenario != "omitted")
            {
                var outcome = scope.EvaluateRequirement("fuel", phase, "period-1", phaseKey);
                Assert.Equal(scenario == "unknown" ? (bool?)null : false, outcome.Satisfied);
                if (scenario == "duplicate") scope.EvaluateRequirement("fuel", phase, "period-1", phaseKey);
            }
            // A fixture's authored failure consumes a material without making an output.
            return Done([new("degraded-material", "ore", 1)], []) with { Outcome = "degraded" };
        });
        procedure = procedure with { Descriptor = procedure.Descriptor with
        {
            SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>>
            {
                ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution,
                    NativeCraftingRequirementPhase.Stage, NativeCraftingRequirementPhase.Completion }
            }
        }};
        var plan = Run(procedure);
        Assert.Equal(expected, plan.Status);
        Assert.Equal(phase != NativeCraftingRequirementPhase.Initiation, ran);
        if (scenario != "omitted")
        {
            var result = Assert.Single(plan.RequirementOutcomes!);
            Assert.Equal(scenario == "unknown" ? (bool?)null : false, result.Satisfied);
            Assert.Equal(phaseKey, result.PhaseKey);
        }
        Assert.Equal(expected == NativeCraftingPlanStatus.Resolved ? 1 : 0, plan.Resources.Count);
        Assert.Empty(plan.Products);
    }

    [Theory]
    [InlineData(false, NativeCraftingPlanStatus.Ineligible)]
    [InlineData(true, NativeCraftingPlanStatus.Unresolved)]
    public void RecipeCannotReclassifyMandatoryInitiationRequirement(bool sameId, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing", [new(sameId ? "inherent" : "extra",
            new("technique", "forge", "crafter"), Phase: NativeCraftingRequirementPhase.Execution)]);
        var procedure = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => throw new InvalidOperationException("mandatory gate bypassed"));
        procedure = procedure with { Descriptor = procedure.Descriptor with {
            MandatoryRequirements = [new("inherent", new("technique", "default", "crafter"))],
            SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution }
            }
        }};
        Assert.Equal(expected, Run(procedure).Status);
    }

    [Theory]
    [InlineData("complete", NativeCraftingPlanStatus.Resolved)]
    [InlineData("pending", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("overdraw", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("pool-overdraw", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate", NativeCraftingPlanStatus.Unresolved)]
    public void ProvisionalRootAndChildExpendituresAreVisibleWithoutMutatingAuthority(string scenario,
        NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "forging");
        _authority.Context = _authority.Context with
        {
            Holdings = new Dictionary<string, NativeCraftingHolding> {
                ["ore"] = new("ore", Ref("material"), 2), ["wood"] = new("wood", Ref("material"), 1) },
            ResourcePools = [new("character", new("energy", 4, 4, "long-rest"), "energy-evidence")]
        };
        var child = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (scope.Invocation.Id == "first")
            {
                Assert.Equal(1L, scope.RemainingHoldingQuantity("ore"));
                Assert.Equal(3, scope.RemainingResource("character", "energy")!.Current);
                return Done([new("child-ore", "ore", 1)], []) with { PoolSpends = [new("child-energy", "character", "energy", 2)] };
            }
            Assert.Equal(0L, scope.RemainingHoldingQuantity("ore"));
            Assert.Equal(1, scope.RemainingResource("character", "energy")!.Current);
            Assert.Equal(2L, scope.Context.Holdings["ore"].AvailableQuantity);
            Assert.Equal(4, Assert.Single(scope.Context.ResourcePools!).Resource.Current);
            var chosen = scope.RemainingHoldingQuantity("ore") >= 1 ? "ore" : "wood";
            return Done([new("alternative", scenario == "overdraw" ? "ore" : chosen, 1)], []) with {
                PoolSpends = [new("last-energy", "character", "energy", scenario == "pool-overdraw" ? 2 : 1)]
            };
        });
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            Assert.Null(scope.RemainingHoldingQuantity("unknown"));
            Assert.Null(scope.RemainingResource("character", "unknown"));
            Assert.True(scope.RecordExpenditures([new("root-ore", "ore", 1)], [new("root-energy", "character", "energy", 1)]));
            scope.Invoke(new("first", new(ProcedureId: "manufacturing")));
            scope.Invoke(new("second", new(ProcedureId: "manufacturing")));
            if (scenario == "pending")
                return new(NativeCraftingPlanStatus.NeedsInput, "roll", [], [], [new("roll", "check")]);
            return Done(scenario == "duplicate" ? [new("root-ore", "ore", 1)] : [], [Product("final")]);
        }, ["manufacturing"]);
        var plan = Run(root, child);
        Assert.Equal(expected, plan.Status);
        Assert.Equal(2L, _authority.Context.Holdings["ore"].AvailableQuantity);
        Assert.Equal(1L, _authority.Context.Holdings["wood"].AvailableQuantity);
        Assert.Equal(4, Assert.Single(_authority.Context.ResourcePools!).Resource.Current);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(new[] { "root-ore", "child-ore", "alternative" }, plan.Resources.Select(x => x.UseId));
            Assert.Equal("wood", plan.Resources.Last().HoldingId);
            Assert.Equal(new int?[] { 3, 1, 0 }, plan.PoolChanges!.Select(x => x.Change.Current));
        }
        else
        {
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.PoolChanges!);
            Assert.Empty(plan.Products);
            Assert.Null(plan.NextActivity);
        }
    }

    [Fact]
    public void TimedRequirementObservesPreviouslyRecordedExpenditure()
    {
        Recipe("root-recipe", "manufacturing", [new("fuel", new("technique", "fuel", "crafter"),
            Phase: NativeCraftingRequirementPhase.Execution, PhaseKey: "periodic")]);
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            Assert.True(scope.EvaluateRequirement("fuel", NativeCraftingRequirementPhase.Execution, "period-1", "periodic").Satisfied);
            Assert.True(scope.RecordExpenditures([new("fuel-1", "ore", 2)]));
            Assert.False(scope.EvaluateRequirement("fuel", NativeCraftingRequirementPhase.Execution, "period-2", "periodic").Satisfied);
            return Done([], []) with { Outcome = "fuel-exhausted" };
        });
        p = p with
        {
            Descriptor = p.Descriptor with { SupportedRequirementPhases =
                new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution }
                }},
            RequirementEvaluator = (scope, _, _) => new(scope.RemainingHoldingQuantity("ore") is > 0, "fuel-evidence")
        };
        var plan = Run(p);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(new bool?[] { true, false }, plan.RequirementOutcomes!.Select(o => o.Satisfied));
        Assert.Single(plan.Resources);
    }

    private NativeCraftingActivityState Activity(string lifecycle) =>
        new("activity", 0, "manufacturing", Ref("root-recipe"), lifecycle, 1,
            JsonSerializer.SerializeToElement(new { }), [], [], _request.RulesetId, _request.Fingerprint, _request.CharacterId);

    private void Recipe(string id, string procedure, IReadOnlyList<NativeCraftingRequirement>? requirements = null) =>
        _authority.Recipes.Add(id, new(Ref(id), procedure, requirements ?? [], new Dictionary<string, JsonElement>()));
    private NativeCraftingPlan Run(params INativeCraftingProcedure[] procedures) =>
        new NativeCraftingFramework(_catalog, _authority, procedures).Resolve(_request);
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "v1");
    private static NativeCraftingProduct Product(string id, NativeCraftingProductKind kind = NativeCraftingProductKind.Final) =>
        new(id, Ref("item"), 1, kind, [], []);
    private static NativeCraftingStep Done(IReadOnlyList<NativeCraftingResourceUse> resources,
        IReadOnlyList<NativeCraftingProduct> products) =>
        new(NativeCraftingPlanStatus.Resolved, "completed", resources, products, []);
    private static FixtureProcedure Procedure(string id, NativeCraftingSubsystem subsystem,
        Func<NativeCraftingScope, NativeCraftingStep> resolve, string[]? children = null) =>
        new(new(id, subsystem, new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate }, new HashSet<string> { "technique", "competency" },
            new HashSet<string>(), new HashSet<string> { "crafter", "helper" }, new HashSet<string> { "roll" },
            new HashSet<string> { "technique" }, new HashSet<string>(children ?? []), []), resolve);
    private sealed record FixtureProcedure(NativeCraftingProcedureDescriptor Descriptor,
        Func<NativeCraftingScope, NativeCraftingStep> Handler,
        Func<NativeCraftingScope, NativeCraftingExecutionKind?>? Mode = null,
        Func<NativeCraftingScope, NativeCraftingRequirementOption, IReadOnlyList<NativeCraftingParticipant>, NativeCraftingRequirementDecision>? RequirementEvaluator = null) : INativeCraftingProcedure
    {
        public NativeCraftingStep Resolve(NativeCraftingScope scope) => Handler(scope);
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
            Mode is null ? NativeCraftingExecutionKind.Immediate : Mode(scope);
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants) =>
            RequirementEvaluator is not null ? RequirementEvaluator(scope, requirement, participants) : requirement.SubjectId switch
            {
                "forge" => new(true, "verified-technique"),
                "default" => new(false, "verified-technique"),
                _ => new(null)
            };
    }
    private sealed class Authority(NativeCraftingVerifiedContext context) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public Dictionary<string, NativeCraftingRecipe> Recipes { get; } = new();
        public int DefinitionReads { get; private set; }
        public NativeCraftingReference? LastReference { get; private set; }
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference)
        {
            DefinitionReads++; LastReference = reference;
            return Recipes.TryGetValue(reference.DefinitionId, out var recipe) && recipe.Reference == reference ? recipe : null;
        }
    }
    public void Dispose() => Directory.Delete(_directory, true);
}
