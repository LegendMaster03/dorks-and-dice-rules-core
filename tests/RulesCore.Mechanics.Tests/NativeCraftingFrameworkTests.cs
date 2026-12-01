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
                        new[] { check is null ? new NativeCraftingInput("roll", "check") : null,
                            choice is null ? new NativeCraftingInput("stage-choice", "choice") : null }
                            .OfType<NativeCraftingInput>().ToArray());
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
                Completion = NativeCraftingCompletionKind.Activity,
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
            Transitions = [new(null, "working"), new("working", "complete")],
            CompletionLifecycleStates = new HashSet<string> { "complete" }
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
            Completion = NativeCraftingCompletionKind.Activity, ActivityUpdate = new("complete", 1, JsonSerializer.SerializeToElement(new { })) } };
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
                Completion = NativeCraftingCompletionKind.Invocation,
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
                Completion = NativeCraftingCompletionKind.Activity,
                IntermediateUses = [new("take-prepared", "child", "prepared", 1)],
                ActivityUpdate = new("complete", 1, JsonSerializer.SerializeToElement(new { }))
            };
        }, ["enchanting"]);
        root = root with { Descriptor = root.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working"), new("working", "complete")],
            CompletionLifecycleStates = new HashSet<string> { "complete" }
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
                Assert.Single(plan.RequirementOutcomes!, o => o.InvocationId == "child").ParticipantIds.Single());
            var binding = plan.Invocations.Single(i => i.InvocationId == "child");
            Assert.Equal("child-role", Assert.Single(binding.RoleScopes!).EvidenceId);
            Assert.Equal(inherit ? "character" : "helper",
                Assert.Single(binding.EffectiveRoles!, x => x.Role == "crafter").CharacterId);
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
            return Done([new("degraded-material", "ore", 1)], []) with { Outcome = "degraded", Completion = NativeCraftingCompletionKind.Operation };
        });
        procedure = procedure with { Descriptor = procedure.Descriptor with
        {
            SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>>
            {
                ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution,
                    NativeCraftingRequirementPhase.Stage, NativeCraftingRequirementPhase.Completion }
            }
        }, RequirementPlanner = _ => [new(phase, "period-1", phaseKey,
            phase == NativeCraftingRequirementPhase.Completion ? NativeCraftingCompletionKind.Invocation : null)] };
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
            RequirementEvaluator = (scope, _, _) => new(scope.RemainingHoldingQuantity("ore") is > 0, "fuel-evidence"),
            RequirementPlanner = _ => [
                new(NativeCraftingRequirementPhase.Execution, "period-1", "periodic"),
                new(NativeCraftingRequirementPhase.Execution, "period-2", "periodic")
            ]
        };
        var plan = Run(p);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
        Assert.Equal(new bool?[] { true, false }, plan.RequirementOutcomes!.Select(o => o.Satisfied));
        Assert.Single(plan.Resources);
    }


    [Theory]
    [InlineData(1, "complete", NativeCraftingPlanStatus.Resolved)]
    [InlineData(3, "complete", NativeCraftingPlanStatus.Resolved)]
    [InlineData(5, "pending", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData(3, "duplicate-occurrence", NativeCraftingPlanStatus.Unresolved)]
    [InlineData(3, "duplicate-event", NativeCraftingPlanStatus.Unresolved)]
    [InlineData(3, "wrong-performer", NativeCraftingPlanStatus.Unresolved)]
    [InlineData(3, "reusable-evidence", NativeCraftingPlanStatus.Resolved)]
    [InlineData(3, "prior-exclusive-event", NativeCraftingPlanStatus.Unresolved)]
    [InlineData(3, "prior-nonexclusive-event", NativeCraftingPlanStatus.Unresolved)]
    public void RecipeDefinedRepeatedInputsUseOneKeyAndExactPerformers(int count, string scenario,
        NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing");
        _authority.Recipes["root-recipe"] = _authority.Recipes["root-recipe"] with
        {
            Parameters = new Dictionary<string, JsonElement> { ["check-count"] = JsonSerializer.SerializeToElement(count) }
        };
        var primary = _authority.Context.Participants["character"];
        var helper = primary with { CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-evidence" };
        string Actor(int i) => i % 2 == 0 ? "character" : "helper";
        var supplied = scenario == "pending" ? 1 : count;
        var inputs = Enumerable.Range(0, supplied).Select(i =>
            new NativeCraftingVerifiedInput("root", "roll", "proof-" + i, NativeCraftingInputOrigin.VerifiedEvent,
                JsonSerializer.SerializeToElement(10 + i), "crafter",
                scenario == "wrong-performer" && i == 1 ? "character" : Actor(i), "work",
                OccurrenceId: "check-" + (scenario == "duplicate-occurrence" && i == 1 ? 0 : i),
                EventId: scenario is "duplicate-event" or "reusable-evidence" ? "shared-event" : "event-" + i)).ToArray();
        _authority.Context = _authority.Context with
        {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = primary, ["helper"] = helper },
            Roles = [new("crafter", "character"), new("crafter", "helper")],
            Contributions = [new("root", "work", "crafter", "character", "primary-work"),
                new("root", "work", "crafter", "helper", "helper-work")],
            Inputs = inputs,
            PriorInputEventUses = scenario is "prior-exclusive-event" or "prior-nonexclusive-event"
                ? [new("event-0", scenario == "prior-exclusive-event")] : []
        };
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var n = scope.Recipe!.Parameters["check-count"].GetInt32();
            Assert.Equal(supplied, scope.InputOccurrences("roll").Count);
            var outstanding = new List<NativeCraftingInput>();
            for (var i = 0; i < n; i++)
            {
                var binding = new NativeCraftingInputBinding("crafter", Actor(i), "work");
                var occurrence = "check-" + i;
                var input = scope.GetInput("roll", occurrence, binding);
                if (input is null)
                    outstanding.Add(new("roll", "check", OccurrenceId: occurrence, Binding: binding));
                else
                    Assert.Equal(10 + i, NativeRolls.Resolve(NativeRollMode.Normal, input.Value.GetInt32()).Selected);
            }
            return outstanding.Count > 0
                ? new(NativeCraftingPlanStatus.NeedsInput, "checks", [], [], outstanding)
                : Done([], [Product("finished")]);
        });
        p = p with { Descriptor = p.Descriptor with
        {
            ParameterKeys = new HashSet<string> { "check-count" },
            ContributionKeys = new HashSet<string> { "work" },
            ReusableEvidenceInputKeys = scenario == "reusable-evidence" ? new HashSet<string> { "roll" } : null
        }};
        var plan = new NativeCraftingFramework(_catalog, _authority, [p])
            .Resolve(_request with { ParticipantRevisions = [new("helper", 7)] });
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(count, plan.ConsumedInputs!.Count);
            Assert.Equal(scenario == "reusable-evidence" ? 1 : count, plan.InputEventUses!.Count);
            Assert.All(plan.InputEventUses, use => Assert.Equal(scenario != "reusable-evidence", use.Exclusive));
            Assert.Equal(Enumerable.Range(0, count).Select(Actor), plan.ConsumedInputs.Select(i => i.CharacterId));
        }
        else
        {
            Assert.Empty(plan.ConsumedInputs ?? []);
            Assert.Empty(plan.InputEventUses ?? []);
            Assert.Empty(plan.Products);
            if (expected == NativeCraftingPlanStatus.NeedsInput)
            {
                Assert.Equal(count - supplied, plan.RequiredInputs.Count);
                Assert.All(plan.RequiredInputs, i => Assert.Equal("root/roll", i.Key));
                Assert.Equal("helper", plan.RequiredInputs[0].Binding!.CharacterId);
                Assert.Equal("check-1", plan.RequiredInputs[0].OccurrenceId);
            }
        }
    }

    [Theory]
    [InlineData("new-occurrence", NativeCraftingPlanStatus.Resolved)]
    [InlineData("same-occurrence", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("same-event", NativeCraftingPlanStatus.Unresolved)]
    public void CommittedInputsCannotBeReusedOnResumption(string scenario, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing");
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var resumed = scope.Context.Activity is not null;
            if (resumed)
            {
                Assert.True(scope.IsInputOccurrenceCommitted("roll", "first"));
                Assert.DoesNotContain(scope.InputOccurrences("roll"), i => i.OccurrenceId == "first");
            }
            var id = resumed && scenario != "same-occurrence" ? "second" : "first";
            var input = scope.GetInput("roll", id);
            if (input is null) return new(NativeCraftingPlanStatus.Unresolved, "check-unavailable", [], [], []);
            Assert.Equal(input, scope.GetInput("roll", id)); // repeated read of the same occurrence is idempotent
            return Done([], []) with { ActivityUpdate = new(resumed ? "complete" : "working", 1,
                JsonSerializer.SerializeToElement(new { check = input.OccurrenceId })) };
        });
        p = p with { Descriptor = p.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working"), new("working", "complete")]
        }, Mode = _ => NativeCraftingExecutionKind.Persistent };
        var firstInput = new NativeCraftingVerifiedInput("root", "roll", "proof-1", NativeCraftingInputOrigin.VerifiedEvent,
            JsonSerializer.SerializeToElement(15), OccurrenceId: "first", EventId: "event-1");
        _authority.Context = _authority.Context with { ActivityId = "activity", Inputs = [firstInput] };
        var framework = new NativeCraftingFramework(_catalog, _authority, [p]);
        var request = _request with { ActivityId = "activity" };
        var first = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Single(first.ConsumedInputs!);
        var nextInput = firstInput with { OccurrenceId = "second", EvidenceId = "proof-2",
            EventId = scenario == "same-event" ? "event-1" : "event-2" };
        _authority.Context = _authority.Context with { Activity = first.NextActivity,
            Inputs = [firstInput, nextInput], CommittedOperations = new HashSet<Guid> { request.OperationId } };
        var next = framework.Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
        Assert.Equal(expected, next.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
            Assert.Equal("second", Assert.Single(next.ConsumedInputs!).OccurrenceId);
        else
        {
            Assert.Empty(next.ConsumedInputs!);
            Assert.Null(next.NextActivity);
        }
    }

    [Theory]
    [InlineData("complete", NativeCraftingPlanStatus.Resolved)]
    [InlineData("missing", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("confirmed-unmet", NativeCraftingPlanStatus.Resolved)]
    [InlineData("omitted", NativeCraftingPlanStatus.Unresolved)]
    public void RecurringRequirementsReceiveExactOccurrenceAndEvidence(string scenario, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing", [new("spell", new("technique", "spell", "crafter"),
            Phase: NativeCraftingRequirementPhase.Execution, PhaseKey: "working-day")]);
        var ids = new[] { "day-1", "day-2", "day-3" };
        _authority.Context = _authority.Context with
        {
            Inputs = ids.Where(id => scenario != "missing" || id != "day-2").Select(id =>
                new NativeCraftingVerifiedInput("root", "roll", "proof-" + id, NativeCraftingInputOrigin.VerifiedEvent,
                    JsonSerializer.SerializeToElement(scenario != "confirmed-unmet" || id != "day-2"),
                    "crafter", "character", OccurrenceId: id, EventId: "cast-" + id,
                    Context: new("spell", id, "working-day"))).ToArray()
        };
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var unmet = false;
            foreach (var id in ids.Where(id => scenario != "omitted" || id != "day-2"))
            {
                var outcome = scope.EvaluateRequirement("spell", NativeCraftingRequirementPhase.Execution, id, "working-day");
                unmet |= outcome.Satisfied == false;
            }
            return unmet ? Done([new("spoiled-material", "ore", 1)], []) : Done([], [Product("finished")]);
        });
        p = p with
        {
            Descriptor = p.Descriptor with { SupportedRequirementPhases =
                new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution }
                }},
            RequirementPlanner = _ => ids.Select(id => new NativeCraftingRequirementCheckpoint(
                NativeCraftingRequirementPhase.Execution, id, "working-day")).ToArray(),
            OccurrenceEvaluator = (_, occurrence) =>
            {
                Assert.Equal("spell", occurrence.RequirementId);
                Assert.Equal("working-day", occurrence.PhaseKey);
                Assert.Equal(NativeCraftingRequirementPhase.Execution, occurrence.Phase);
                var input = occurrence.Inputs.SingleOrDefault();
                if (input is null) return new(null);
                Assert.Equal("cast-" + occurrence.OccurrenceId, input.EventId);
                Assert.Equal("character", input.CharacterId);
                return new(input.Value.GetBoolean(), input.EvidenceId);
            }
        };
        var plan = Run(p);
        Assert.Equal(expected, plan.Status);
        Assert.Equal(scenario == "omitted" ? 2 : 3, plan.RequirementOutcomes!.Count);
        if (scenario == "missing") Assert.Null(plan.RequirementOutcomes.Single(o => o.OccurrenceId == "day-2").Satisfied);
        if (scenario == "confirmed-unmet")
        {
            Assert.False(plan.RequirementOutcomes.Single(o => o.OccurrenceId == "day-2").Satisfied);
            Assert.Single(plan.Resources);
            Assert.Empty(plan.Products);
        }
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.ConsumedInputs!);
        }
    }

    [Theory]
    [InlineData("progress", NativeCraftingPlanStatus.Resolved)]
    [InlineData("missing-checkpoint", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("omitted-check", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("complete", NativeCraftingPlanStatus.Resolved)]
    [InlineData("reuse-receipt", NativeCraftingPlanStatus.Resolved)]
    public void TimedApplicabilityAllowsFutureStageAndGuardsCompletion(string scenario, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing", [
            new("stage", new("technique", "forge", "crafter"), Phase: NativeCraftingRequirementPhase.Stage, PhaseKey: "finish"),
            new("final", new("technique", "forge", "crafter"), Phase: NativeCraftingRequirementPhase.Completion)
        ]);
        var checks = 0;
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var complete = scenario != "progress" && (scenario != "reuse-receipt" || scope.Context.Activity is not null);
            if (scenario is "complete" or "reuse-receipt")
                scope.EvaluateRequirement("stage", NativeCraftingRequirementPhase.Stage, "stage-1", "finish");
            if (complete && scenario is "complete" or "reuse-receipt")
            {
                var result = scope.EvaluateRequirement("final", NativeCraftingRequirementPhase.Completion, "final-1");
                Assert.True(result.Satisfied);
            }
            return Done([], complete ? [Product("finished")] : []) with {
                Completion = complete ? NativeCraftingCompletionKind.Activity : NativeCraftingCompletionKind.Operation,
                ActivityUpdate = new(
                complete ? "complete" : "working", 1, JsonSerializer.SerializeToElement(new { })) };
        });
        p = p with
        {
            Mode = _ => NativeCraftingExecutionKind.Persistent,
            Descriptor = p.Descriptor with
            {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
                Transitions = [new(null, "working"), new(null, "complete"), new("working", "complete")],
                CompletionLifecycleStates = new HashSet<string> { "complete" },
                SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> {
                        NativeCraftingRequirementPhase.Stage, NativeCraftingRequirementPhase.Completion }
                }
            },
            RequirementPlanner = scope => scenario switch
            {
                "progress" or "missing-checkpoint" => [],
                "reuse-receipt" when scope.Context.Activity is null => [new(NativeCraftingRequirementPhase.Stage, "stage-1", "finish")],
                _ => [new(NativeCraftingRequirementPhase.Stage, "stage-1", "finish"),
                    new(NativeCraftingRequirementPhase.Completion, "final-1", CompletionBoundary: NativeCraftingCompletionKind.Activity)]
            },
            OccurrenceEvaluator = (_, occurrence) => { checks++; return new(true, "proof-" + occurrence.OccurrenceId); }
        };
        _authority.Context = _authority.Context with { ActivityId = "activity" };
        var request = _request with { ActivityId = "activity" };
        var framework = new NativeCraftingFramework(_catalog, _authority, [p]);
        var plan = framework.Resolve(request);
        Assert.Equal(expected, plan.Status);
        if (scenario == "reuse-receipt")
        {
            Assert.Equal(1, checks);
            Assert.Single(plan.NextActivity!.RequirementReceipts!);
            _authority.Context = _authority.Context with { Activity = plan.NextActivity,
                CommittedOperations = new HashSet<Guid> { request.OperationId } };
            var resumed = framework.Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
            Assert.Equal(NativeCraftingPlanStatus.Resolved, resumed.Status);
            Assert.Equal(2, checks); // stage receipt reused; only completion evaluated anew
            Assert.True(resumed.RequirementOutcomes!.Single(o => o.RequirementId == "stage").PreviouslyCommitted);
            Assert.Equal(2, resumed.NextActivity!.RequirementReceipts!.Count);
        }
        else if (expected == NativeCraftingPlanStatus.Unresolved)
        {
            Assert.Null(plan.NextActivity);
            Assert.Empty(plan.Products);
        }
    }

    [Theory]
    [InlineData("complete", NativeCraftingPlanStatus.Resolved)]
    [InlineData("overdraw", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("pending", NativeCraftingPlanStatus.NeedsInput)]
    public void OrderedIntermediateExpenditureIsVisibleToLaterChildren(string scenario, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "forging");
        var producer = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing,
            _ => Done([], [Product("blank", NativeCraftingProductKind.Intermediate) with { Quantity = 3 }]));
        var consumer = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, scope =>
        {
            var item = Assert.Single(scope.Intermediates);
            Assert.Equal(2L, item.Product.Quantity);
            Assert.Equal("producer", item.InvocationId);
            Assert.Equal("manufacturing", item.ProcedureId);
            return Done([], []) with { IntermediateUses = [
                new(scenario == "duplicate" ? "early" : "late", "producer", "blank",
                    scenario == "overdraw" ? 3 : 2)
            ] };
        });
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            scope.Invoke(new("producer", new(ProcedureId: "manufacturing")));
            Assert.True(scope.RecordExpenditures(intermediateUses: [new("early", "producer", "blank", 1)]));
            scope.Invoke(new("consumer", new(ProcedureId: "enchanting")));
            if (scenario == "pending")
                return new(NativeCraftingPlanStatus.NeedsInput, "check", [], [], [new("roll", "check")]);
            return Done([], [Product("final")]);
        }, ["manufacturing", "enchanting"]);
        var plan = Run(root, producer, consumer);
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
            Assert.Equal(new long[] { 1, 2 }, plan.IntermediateUses!.Select(u => u.Quantity));
        else
        {
            Assert.Empty(plan.IntermediateUses!);
            Assert.Empty(plan.Products);
            Assert.Null(plan.NextActivity);
        }
    }

    [Fact]
    public void OrderedIntermediateConsumptionPersistsWithoutReapplyingOnResume()
    {
        Recipe("root-recipe", "manufacturing");
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (scope.Context.Activity is null)
                return Done([], [Product("blank", NativeCraftingProductKind.Intermediate) with { Quantity = 3 }]) with
                { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
            if (scope.Context.Activity.Revision == 0)
            {
                Assert.True(scope.RecordExpenditures(intermediateUses: [new("first-use", "root", "blank", 1)]));
                Assert.Equal(2L, Assert.Single(scope.Intermediates).Product.Quantity);
                return Done([], []) with { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
            }
            Assert.Equal(2L, Assert.Single(scope.Intermediates).Product.Quantity);
            scope.RecordExpenditures(intermediateUses: [new("first-use", "root", "blank", 1)]);
            return Done([], []) with { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
        });
        p = p with { Descriptor = p.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working"), new("working", "working")]
        }, Mode = _ => NativeCraftingExecutionKind.Persistent };
        _authority.Context = _authority.Context with { ActivityId = "activity" };
        var request = _request with { ActivityId = "activity" };
        var framework = new NativeCraftingFramework(_catalog, _authority, [p]);
        var first = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        _authority.Context = _authority.Context with { Activity = first.NextActivity };
        var second = framework.Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        Assert.Equal(2L, Assert.Single(second.NextActivity!.Intermediates).Product.Quantity);
        _authority.Context = _authority.Context with { Activity = second.NextActivity };
        var replay = framework.Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 1 });
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, replay.Status);
        Assert.Empty(replay.IntermediateUses!);
        Assert.Null(replay.NextActivity);
    }


    [Theory]
    [InlineData("immediate-product", true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("immediate-product", false, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("immediate-item", true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("immediate-item", false, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("persistent-ambiguous", true, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("persistent-contradictory", true, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("persistent-complete", true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("persistent-batch", true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("persistent-batch", false, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("persistent-batch-activity-only", false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("persistent-batch-unauthorized", true, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("persistent-wrong-checkpoint", true, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("immediate-operation-gate", false, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("immediate-operation-gate", true, NativeCraftingPlanStatus.Resolved)]
    [InlineData("immediate-impossible-gate", false, NativeCraftingPlanStatus.Unresolved)]
    [InlineData("persistent-impossible-gate", false, NativeCraftingPlanStatus.Unresolved)]
    public void CompletionBoundariesProtectOutputsAndItemTransformations(string scenario, bool evaluate,
        NativeCraftingPlanStatus expected)
    {
        var persistent = scenario.StartsWith("persistent", StringComparison.Ordinal);
        var batch = scenario.Contains("batch", StringComparison.Ordinal);
        var item = scenario == "immediate-item";
        var boundary = batch ? NativeCraftingCompletionKind.Batch :
            persistent ? NativeCraftingCompletionKind.Activity : NativeCraftingCompletionKind.Invocation;
        Recipe("root-recipe", "manufacturing", [new("final", new("technique", "forge", "crafter"),
            Phase: NativeCraftingRequirementPhase.Completion,
            CompletionBoundary: scenario is "persistent-batch-activity-only" or "immediate-impossible-gate" ? NativeCraftingCompletionKind.Activity :
                scenario == "persistent-impossible-gate" ? NativeCraftingCompletionKind.Invocation :
                scenario == "immediate-operation-gate" ? NativeCraftingCompletionKind.Operation : null)]);
        var original = Product("existing");
        _authority.Context = _authority.Context with
        {
            ActivityId = persistent ? "activity" : null,
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["existing"] = new("existing", original.Definition, 1) },
            ExistingItems = [new("existing", 1, original)]
        };
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (evaluate) Assert.True(scope.EvaluateRequirement("final", NativeCraftingRequirementPhase.Completion, "finish").Satisfied);
            return Done([], item ? [] : [Product("output")]) with
            {
                ItemChanges = item ? [new("change", "existing", 1, original with {
                    Properties = [new("property", Ref("effect"), "finish")] })] : null,
                Completion = scenario == "persistent-ambiguous" ? null : boundary,
                ActivityUpdate = persistent ? new(batch || scenario == "persistent-contradictory" ||
                    scenario == "persistent-ambiguous" ? "working" : "complete", 1, JsonSerializer.SerializeToElement(new { })) : null
            };
        });
        p = p with { Mode = _ => persistent ? NativeCraftingExecutionKind.Persistent : NativeCraftingExecutionKind.Immediate,
            Descriptor = p.Descriptor with
            {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
                Transitions = [new(null, "working"), new(null, "complete")],
                CompletionLifecycleStates = new HashSet<string> { "complete" },
                AllowsPartialBatchOutputs = batch && scenario != "persistent-batch-unauthorized",
                SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Completion } }
            },
            RequirementPlanner = _ => evaluate ? [new(NativeCraftingRequirementPhase.Completion, "finish",
                CompletionBoundary: scenario == "persistent-wrong-checkpoint" ? NativeCraftingCompletionKind.Batch :
                    scenario == "immediate-operation-gate" ? NativeCraftingCompletionKind.Operation : boundary)] : [] };
        var plan = new NativeCraftingFramework(_catalog, _authority, [p]).Resolve(_request with {
            ActivityId = persistent ? "activity" : null });
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(boundary, Assert.Single(plan.Invocations).Completion);
            Assert.Equal(item ? 1 : 0, plan.ItemChanges!.Count);
            Assert.Equal(item ? 0 : 1, plan.Products.Count);
            if (batch) Assert.Equal("working", plan.NextActivity!.Lifecycle);
        }
        else
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.ItemChanges!);
            Assert.Null(plan.NextActivity);
        }
    }

    [Theory]
    [InlineData("complete", NativeCraftingPlanStatus.Resolved)]
    [InlineData("omitted", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("ambiguous", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("independent-activity", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("failure", NativeCraftingPlanStatus.Unresolved)]
    public void PersistentChildCompletionIsExplicitAndRootOwned(string scenario, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing");
        Recipe("child-recipe", "enchanting", [new("finish", new("technique", "forge", "crafter"),
            Phase: NativeCraftingRequirementPhase.Completion)]);
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, scope =>
        {
            if (scenario == "failure") return new(NativeCraftingPlanStatus.Unresolved, "failed", [], [], []);
            if (scenario != "omitted") scope.EvaluateRequirement("finish", NativeCraftingRequirementPhase.Completion, "finish");
            return Done([], []) with
            {
                Completion = scenario == "ambiguous" ? null : scenario == "independent-activity"
                    ? NativeCraftingCompletionKind.Activity : NativeCraftingCompletionKind.Invocation,
                ComposedProgress = JsonSerializer.SerializeToElement(new { finished = true })
            };
        });
        child = child with { Mode = _ => NativeCraftingExecutionKind.Persistent, Descriptor = child.Descriptor with
        {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Completion } }
        }, RequirementPlanner = _ => scenario == "omitted" ? [] :
            [new(NativeCraftingRequirementPhase.Completion, "finish", CompletionBoundary: NativeCraftingCompletionKind.Invocation)] };
        var root = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            scope.RecordExpenditures([new("root-use", "ore", 1)]);
            var result = scope.Invoke(new("child", new(Definition: Ref("child-recipe"))));
            if (scenario == "complete") Assert.Equal(NativeCraftingCompletionKind.Invocation, result.Completion);
            return Done([], []) with { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
        }, ["enchanting"]);
        root = root with { Mode = _ => NativeCraftingExecutionKind.Persistent, Descriptor = root.Descriptor with
        {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new(null, "working")]
        }};
        _authority.Context = _authority.Context with { ActivityId = "activity" };
        var plan = new NativeCraftingFramework(_catalog, _authority, [root, child]).Resolve(_request with { ActivityId = "activity" });
        Assert.Equal(expected, plan.Status);
        Assert.Empty(plan.Products);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Single(plan.Resources);
            Assert.Equal("working", plan.NextActivity!.Lifecycle);
        }
        else { Assert.Empty(plan.Resources); Assert.Null(plan.NextActivity); }
    }

    [Theory]
    [InlineData("root")]
    [InlineData("child")]
    [InlineData("late-child")]
    [InlineData("wrong-source")]
    [InlineData("wrong-invocation")]
    [InlineData("missing-root-receipt")]
    [InlineData("recurring-replay")]
    public void InitiationReceiptsAreOncePerInvocationAndRecurringQualificationsRemainLive(string scenario)
    {
        var childMode = scenario is "child" or "late-child" or "wrong-source" or "wrong-invocation";
        Recipe("root-recipe", "manufacturing", childMode ? [] : [
            new("ritual", new("technique", "ritual", "crafter")),
            new("training", new("competency", "competency.smithing", "crafter", 1), Phase: NativeCraftingRequirementPhase.Execution)
        ]);
        Recipe("child-recipe", "enchanting", [
            new("ritual", new("technique", "ritual", "crafter")),
            new("training", new("competency", "competency.smithing", "crafter", 1), Phase: NativeCraftingRequirementPhase.Execution)
        ]);
        Recipe("other-child-recipe", "enchanting", _authority.Recipes["child-recipe"].Requirements);
        var ritualCalls = 0;
        var role = _authority.Context.Participants["character"] with {
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(1, false) }
        };
        var owner = childMode ? "child" : "root";
        var ritual = new NativeCraftingVerifiedInput(owner, "roll", "ritual-proof", NativeCraftingInputOrigin.VerifiedEvent,
            JsonSerializer.SerializeToElement(true), "crafter", "character", OccurrenceId: "ritual", EventId: "ritual-event",
            Context: new("ritual", "gate"));
        _authority.Context = _authority.Context with { ActivityId = "activity",
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = role },
            Inputs = scenario == "late-child" ? [] : [ritual] };
        NativeCraftingStep Work(NativeCraftingScope scope, bool child)
        {
            var revision = scope.Context.Activity?.Revision ?? -1;
            var gate = Assert.Single(scope.InitiationOutcomes);
            if (!gate.PreviouslyCommitted)
                Assert.True(scope.RecordExpenditures([new("ritual-use", "ore", 1)]));
            var occurrence = scenario == "recurring-replay" ? "session" : "session-" + revision;
            var qualification = scope.EvaluateRequirement("training", NativeCraftingRequirementPhase.Execution, occurrence);
            if (qualification.Satisfied == false)
                Assert.True(scope.RecordExpenditures([new("failed-session", "ore", 1)]));
            return Done([], []) with { Outcome = qualification.Satisfied == false ? "degraded" : "working",
                Completion = NativeCraftingCompletionKind.Operation,
                ActivityUpdate = child ? null : new("working", 1, JsonSerializer.SerializeToElement(new { })),
                ComposedProgress = child ? JsonSerializer.SerializeToElement(new { }) : null };
        }
        FixtureProcedure Config(FixtureProcedure p, bool child) => p with
        {
            Mode = _ => NativeCraftingExecutionKind.Persistent,
            Descriptor = p.Descriptor with {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
                Transitions = child ? [] : [new(null, "working"), new("working", "working")],
                SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["competency"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution } }
            },
            RequirementPlanner = scope => [new(NativeCraftingRequirementPhase.Execution,
                scenario == "recurring-replay" ? "session" : "session-" + (scope.Context.Activity?.Revision ?? -1))],
            OccurrenceEvaluator = (_, occurrence) =>
            {
                ritualCalls++;
                var input = occurrence.Inputs.SingleOrDefault();
                return input is null ? new(null) : new(input.Value.GetBoolean(), input.EvidenceId);
            }
        };
        var child = Config(Procedure("enchanting", NativeCraftingSubsystem.Enchanting, s => Work(s, true)), true);
        var root = Config(Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, s =>
        {
            if (!childMode) return Work(s, false);
            if (scenario != "late-child" || s.Context.Activity is not null)
                s.Invoke(new(scenario == "wrong-invocation" && s.Context.Activity is not null ? "other-child" : "child",
                    new(Definition: Ref(scenario == "wrong-source" && s.Context.Activity is not null ? "other-child-recipe" : "child-recipe"))));
            return Done([], []) with { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
        }, ["enchanting"]), false);
        var framework = new NativeCraftingFramework(_catalog, _authority, [root, child]);
        var request = _request with { ActivityId = "activity" };
        var first = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
        Assert.Equal(scenario == "late-child" ? 0 : 1, first.ConsumedInputs!.Count);
        var snapshot = first.NextActivity!;
        if (scenario == "missing-root-receipt") snapshot = snapshot with {
            RequirementReceipts = snapshot.RequirementReceipts!.Where(r => r.Outcome.Phase != NativeCraftingRequirementPhase.Initiation).ToArray() };
        _authority.Context = _authority.Context with {
            Activity = snapshot, Inputs = scenario == "late-child" ? [ritual] : [],
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = role with {
                Competencies = new Dictionary<string, NativeCompetencyTrainingState>() } },
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 2) }
        };
        var second = framework.Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
        if (scenario is "wrong-source" or "wrong-invocation" or "missing-root-receipt" or "recurring-replay")
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, second.Status);
            Assert.Empty(second.Resources);
            Assert.Empty(second.ConsumedInputs!);
            Assert.Null(second.NextActivity);
            return;
        }
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        Assert.Equal(1, ritualCalls);
        Assert.Equal(scenario != "late-child", second.RequirementOutcomes!.Single(o => o.RequirementId == "ritual").PreviouslyCommitted);
        Assert.False(second.RequirementOutcomes!.Single(o => o.RequirementId == "training").Satisfied);
        Assert.Equal(scenario == "late-child" ? 2 : 1, second.Resources.Count);
        Assert.Equal("failed-session", second.Resources.Last().UseId);
        Assert.Equal(scenario == "late-child" ? 1 : 0, second.ConsumedInputs!.Count);
    }

    [Theory]
    [InlineData("inspect-only", NativeCraftingPlanStatus.Resolved, 0)]
    [InlineData("claim", NativeCraftingPlanStatus.Resolved, 1)]
    [InlineData("mode-claim", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("planner-claim", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("planner-expenditure", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("planner-composition", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("planner-evaluate", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("resolve-inspect", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("planner-unresolved", NativeCraftingPlanStatus.Unresolved, 0)]
    [InlineData("resolve-unresolved", NativeCraftingPlanStatus.Unresolved, 0)]
    public void PlanningInspectionCannotClaimOrExpendEvidence(string scenario, NativeCraftingPlanStatus expected, int consumed)
    {
        Recipe("root-recipe", "manufacturing", [new("continuous", new("technique", "forge", "crafter"),
            Phase: NativeCraftingRequirementPhase.Execution)]);
        _authority.Context = _authority.Context with { Inputs = [
            new("root", "roll", "proof", NativeCraftingInputOrigin.VerifiedEvent, JsonSerializer.SerializeToElement(15),
                "crafter", "character", OccurrenceId: "check", EventId: "event") ] };
        var binding = new NativeCraftingInputBinding("crafter", "character");
        var p = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            Assert.True(scope.EvaluateRequirement("continuous", NativeCraftingRequirementPhase.Execution, "session").Satisfied);
            if (scenario == "resolve-inspect") Assert.Null(scope.InspectInput("roll", "check", binding));
            if (scenario is "claim" or "resolve-unresolved")
            {
                var evidence = scope.GetInput("roll", "check", binding);
                Assert.Equal(15, evidence!.Value.GetInt32());
                Assert.Equal(evidence, scope.GetInput("roll", "check", binding));
            }
            return scenario == "resolve-unresolved" ? new(NativeCraftingPlanStatus.Unresolved, "unresolved", [], [], [])
                : Done([], [Product("output")]);
        });
        p = p with {
            Mode = scope => {
                Assert.Equal(15, scope.InspectInput("roll", "check", binding)!.Value.GetInt32());
                if (scenario == "mode-claim") Assert.Null(scope.GetInput("roll", "check", binding));
                return NativeCraftingExecutionKind.Immediate;
            },
            Descriptor = p.Descriptor with { SupportedRequirementPhases =
                new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution } } },
            RequirementPlanner = scope => {
                Assert.Equal(15, scope.InspectInput("roll", "check", binding)!.Value.GetInt32());
                if (scenario == "planner-claim") Assert.Null(scope.GetInput("roll", "check", binding));
                if (scenario == "planner-expenditure") Assert.False(scope.RecordExpenditures([new("bad", "ore", 1)]));
                if (scenario == "planner-composition") Assert.Equal(NativeCraftingPlanStatus.Unresolved,
                    scope.Invoke(new("child", new(ProcedureId: "enchanting"))).Status);
                if (scenario == "planner-evaluate") Assert.Null(scope.EvaluateRequirement("continuous",
                    NativeCraftingRequirementPhase.Execution, "session").Satisfied);
                return scenario == "planner-unresolved" ? null : [new(NativeCraftingRequirementPhase.Execution, "session")];
            }
        };
        var plan = Run(p);
        Assert.Equal(expected, plan.Status);
        Assert.Equal(consumed, plan.ConsumedInputs!.Count);
        Assert.Equal(consumed, plan.InputEventUses!.Count);
        Assert.Empty(plan.Resources);
        if (expected != NativeCraftingPlanStatus.Resolved) Assert.Empty(plan.Products);
    }


    [Theory]
    [InlineData("progress", NativeCraftingPlanStatus.Resolved)]
    [InlineData("release", NativeCraftingPlanStatus.Resolved)]
    [InlineData("missing-root-check", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("batch", NativeCraftingPlanStatus.Resolved)]
    [InlineData("unauthorized-batch", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("nested", NativeCraftingPlanStatus.Resolved)]
    [InlineData("child-release", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("pending", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("unresolved", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("resume", NativeCraftingPlanStatus.Resolved)]
    [InlineData("stale-resume", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("consume-staged", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate-change", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate-release", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("unknown-release", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("operation-release", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("terminal-unreleased", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("immediate-unreleased", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("immediate-release", NativeCraftingPlanStatus.Resolved)]
    public void ComposedItemChangesRequireExplicitRootPublication(string scenario, NativeCraftingPlanStatus expected)
    {
        var immediate = scenario.StartsWith("immediate", StringComparison.Ordinal);
        var nested = scenario is "nested" or "child-release";
        var batch = scenario is "batch" or "unauthorized-batch";
        var resume = scenario is "resume" or "stale-resume";
        var original = Product("existing");
        var changed = original with { Properties = [new("enchantment", Ref("effect"), "child-result")] };
        var change = new NativeCraftingItemChange("transform", "existing", 8, changed);
        Recipe("root-recipe", "forging", [new("finish", new("technique", "forge", "crafter"),
            Phase: NativeCraftingRequirementPhase.Completion)]);
        Recipe("child-recipe", "enchanting");
        _authority.Context = _authority.Context with
        {
            ActivityId = immediate ? null : "activity",
            ExistingItems = [new("existing", 8, original)],
            Holdings = new Dictionary<string, NativeCraftingHolding> {
                ["existing"] = new("existing", original.Definition, 1), ["ore"] = new("ore", Ref("material"), 2) }
        };
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, _ =>
            Done([new("child-cost", "ore", 1)], []) with { ItemChanges = [change] });
        var middle = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            var result = scope.Invoke(new("leaf", new(Definition: Ref("child-recipe"))));
            if (result.Status == NativeCraftingPlanStatus.Resolved)
                Assert.Equal(change, Assert.Single(scope.StagedItemChanges).Change);
            return Done([], []) with {
                Completion = NativeCraftingCompletionKind.Invocation,
                ReleaseItemChangeIds = scenario == "child-release" ? ["transform"] : null
            };
        }, ["enchanting"]);
        var boundary = immediate ? NativeCraftingCompletionKind.Invocation :
            batch ? NativeCraftingCompletionKind.Batch : NativeCraftingCompletionKind.Activity;
        bool Releasing(NativeCraftingScope scope) =>
            scenario is not ("progress" or "pending" or "unresolved" or "terminal-unreleased" or "immediate-unreleased") &&
            (!resume || scope.Context.Activity is not null);
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (scope.Context.Activity is null)
            {
                var result = nested ? scope.Invoke(new("middle", new(ProcedureId: "manufacturing"))) :
                    scope.Invoke(new("leaf", new(Definition: Ref("child-recipe"))));
                if (result.Status != NativeCraftingPlanStatus.Resolved) return result;
            }
            Assert.Equal(0L, scope.RemainingHoldingQuantity("existing"));
            var staged = Assert.Single(scope.StagedItemChanges);
            Assert.Equal("leaf", staged.InvocationId);
            Assert.Equal(nested ? "middle" : "root", staged.ParentInvocationId);
            Assert.Equal(Ref("child-recipe"), staged.Definition);
            Assert.Equal("enchanting", staged.ProcedureId);
            Assert.Equal(change, staged.Change);
            if (scenario == "pending") return new(NativeCraftingPlanStatus.NeedsInput, "check", [], [], [new("roll", "check")]);
            if (scenario == "unresolved") return new(NativeCraftingPlanStatus.Unresolved, "unavailable", [], [], []);
            var releasing = Releasing(scope);
            var terminal = scenario == "terminal-unreleased" || releasing && !batch && !immediate;
            if ((releasing || terminal) && scenario is not ("missing-root-check" or "operation-release"))
                Assert.True(scope.EvaluateRequirement("finish", NativeCraftingRequirementPhase.Completion, "release").Satisfied);
            return Done(scenario == "consume-staged" ? [new("consume-item", "existing", 1)] : [], []) with
            {
                ItemChanges = scenario == "duplicate-change" ? [change with { ChangeId = "duplicate" }] : null,
                ReleaseItemChangeIds = releasing ? scenario == "duplicate-release" ? ["transform", "transform"] :
                    scenario == "unknown-release" ? ["unknown"] : ["transform"] : null,
                Completion = scenario == "operation-release" ? NativeCraftingCompletionKind.Operation :
                    terminal ? NativeCraftingCompletionKind.Activity :
                    releasing ? boundary : NativeCraftingCompletionKind.Operation,
                ActivityUpdate = immediate ? null : new(terminal ? "complete" : "working", 1,
                    JsonSerializer.SerializeToElement(new { }))
            };
        }, ["manufacturing", "enchanting"]);
        root = root with
        {
            Mode = _ => immediate ? NativeCraftingExecutionKind.Immediate : NativeCraftingExecutionKind.Persistent,
            Descriptor = root.Descriptor with
            {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
                Transitions = [new(null, "working"), new(null, "complete"), new("working", "complete")],
                CompletionLifecycleStates = new HashSet<string> { "complete" },
                AllowsPartialBatchOutputs = scenario == "batch",
                SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Completion } }
            },
            RequirementPlanner = scope => (Releasing(scope) || scenario == "terminal-unreleased") &&
                scenario is not ("missing-root-check" or "unauthorized-batch" or "operation-release") ? [new(NativeCraftingRequirementPhase.Completion, "release",
                    CompletionBoundary: boundary)] : []
        };
        // Unauthorized batch is checked at boundary validation, not by the fixture
        // attempting to evaluate an unplanned checkpoint.
        if (scenario == "unauthorized-batch")
        {
            root = root with { RequirementPlanner = _ => [], Handler = scope =>
            {
                scope.Invoke(new("leaf", new(Definition: Ref("child-recipe"))));
                return Done([], []) with { ReleaseItemChangeIds = ["transform"], Completion = NativeCraftingCompletionKind.Batch,
                    ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
            }};
        }
        var framework = new NativeCraftingFramework(_catalog, _authority, [root, middle, child]);
        var request = _request with { ActivityId = immediate ? null : "activity" };
        var first = framework.Resolve(request);
        if (resume)
        {
            Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Status);
            Assert.Empty(first.ItemChanges!);
            Assert.Single(first.Resources);
            Assert.Equal(change, Assert.Single(first.NextActivity!.StagedItemChanges!).Change);
            _authority.Context = _authority.Context with { Activity = first.NextActivity,
                ExistingItems = [new("existing", scenario == "stale-resume" ? 9 : 8, original)],
                Holdings = new Dictionary<string, NativeCraftingHolding> {
                    ["existing"] = new("existing", original.Definition, 1), ["ore"] = new("ore", Ref("material"), 1) },
                CommittedOperations = new HashSet<Guid> { request.OperationId } };
            var nextRequest = request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 };
            var next = framework.Resolve(nextRequest);
            Assert.Equal(expected, next.Status);
            Assert.Empty(next.Resources);
            if (expected == NativeCraftingPlanStatus.Resolved)
            {
                Assert.Equal(change, Assert.Single(next.ItemChanges!));
                Assert.Equal("leaf", Assert.Single(next.PublishedComposedItemChanges!).InvocationId);
                Assert.Empty(next.NextActivity!.StagedItemChanges!);
                _authority.Context = _authority.Context with { Activity = next.NextActivity,
                    ExistingItems = [new("existing", 9, changed)],
                    CommittedOperations = new HashSet<Guid> { request.OperationId, nextRequest.OperationId } };
                var replay = framework.Resolve(nextRequest);
                Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, replay.Status);
                Assert.Empty(replay.ItemChanges ?? []);
                // Fresh operation ID cannot publish the already-released occurrence.
                var retry = root with { Handler = _ => Done([], []) with { Completion = NativeCraftingCompletionKind.Activity,
                    ReleaseItemChangeIds = ["transform"], ActivityUpdate = new("complete", 1, JsonSerializer.SerializeToElement(new { })) } };
                var rejected = new NativeCraftingFramework(_catalog, _authority, [retry, middle, child])
                    .Resolve(nextRequest with { OperationId = Guid.NewGuid(), ActivityRevision = 1 });
                Assert.Equal(NativeCraftingPlanStatus.Unresolved, rejected.Status);
                Assert.Empty(rejected.ItemChanges ?? []);
            }
            else { Assert.Empty(next.ItemChanges ?? []); Assert.Null(next.NextActivity); }
            return;
        }
        Assert.Equal(expected, first.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(first.ItemChanges ?? []);
            Assert.Empty(first.PublishedComposedItemChanges ?? []);
            Assert.Empty(first.Resources);
            Assert.Null(first.NextActivity);
        }
        else if (scenario == "progress")
        {
            Assert.Empty(first.ItemChanges!);
            Assert.Empty(first.PublishedComposedItemChanges!);
            Assert.Equal(change, Assert.Single(first.NextActivity!.StagedItemChanges!).Change);
            Assert.Single(first.Resources);
        }
        else
        {
            Assert.Equal(change, Assert.Single(first.ItemChanges!));
            Assert.Equal(nested ? "middle" : "root", Assert.Single(first.PublishedComposedItemChanges!).ParentInvocationId);
            Assert.Single(first.Resources);
            if (!immediate) Assert.Empty(first.NextActivity!.StagedItemChanges!);
            if (batch) Assert.Equal("working", first.NextActivity!.Lifecycle);
        }
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("wrong-actor")]
    [InlineData("anonymous-contributor")]
    [InlineData("wrong-occurrence")]
    [InlineData("wrong-context")]
    [InlineData("partial")]
    [InlineData("failed")]
    [InlineData("unresolved")]
    [InlineData("invalid-request")]
    [InlineData("duplicate-request")]
    [InlineData("unsupported-request")]
    [InlineData("false-with-request")]
    [InlineData("child")]
    public void InitiationCanDiscoverExactMissingEvidenceWithoutCommitting(string scenario)
    {
        var childMode = scenario == "child";
        var owner = childMode ? "child" : "root";
        var procedureId = childMode ? "enchanting" : "manufacturing";
        var requirements = new NativeCraftingRequirement[] {
            new("ritual", new("technique", "ritual", "crafter", ContributionKey: "perform"))
        };
        Recipe("root-recipe", "manufacturing", childMode ? [] : requirements);
        if (childMode) Recipe("child-recipe", procedureId, requirements);
        var context = new NativeCraftingInputContext("ritual", "gate", MechanicalContext: JsonSerializer.SerializeToElement(new { dc = 12 }));
        var binding = new NativeCraftingInputBinding("crafter", "character", "perform", context);
        var evidence = new NativeCraftingVerifiedInput(owner, "roll", "proof", NativeCraftingInputOrigin.VerifiedEvent,
            JsonSerializer.SerializeToElement(scenario != "failed" ? 15 : 8), "crafter", "character", "perform",
            OccurrenceId: "ritual-roll", EventId: "ritual-event", Context: context);
        var request = new NativeCraftingInput("roll", "check", OccurrenceId: "ritual-roll", Binding: binding);
        var secondEvidence = evidence with { OccurrenceId = "ritual-confirmation", EvidenceId = "confirmation-proof", EventId = "confirmation-event" };
        var secondInput = request with { OccurrenceId = "ritual-confirmation" };
        _authority.Context = _authority.Context with { ActivityId = "activity",
            Contributions = [new(owner, "perform", "crafter", "character", "work-proof")],
            Inputs = scenario switch
            {
                "wrong-actor" => [evidence with { CharacterId = "other" }],
                "anonymous-contributor" => [evidence with { CharacterId = null, ParticipantRole = null, ContributionKey = null }],
                "wrong-occurrence" => [evidence with { Context = context with { RequirementOccurrenceId = "other-gate" } }],
                "partial" => [evidence],
                "wrong-context" => [evidence with { Context = context with { MechanicalContext = JsonSerializer.SerializeToElement(new { dc = 1 }) } }],
                "failed" => [evidence],
                _ => []
            } };
        var evaluations = 0;
        var executions = 0;
        var ritual = Procedure(procedureId, childMode ? NativeCraftingSubsystem.Enchanting : NativeCraftingSubsystem.Manufacturing, scope =>
        {
            executions++;
            var gate = Assert.Single(scope.InitiationOutcomes);
            if (!gate.PreviouslyCommitted)
                Assert.True(scope.RecordExpenditures([new("ritual-cost", "ore", 1)]));
            return Done([], []) with { Completion = NativeCraftingCompletionKind.Operation,
                ActivityUpdate = childMode ? null : new("working", 1, JsonSerializer.SerializeToElement(new { })),
                ComposedProgress = childMode ? JsonSerializer.SerializeToElement(new { }) : null };
        });
        ritual = ritual with
        {
            Mode = _ => NativeCraftingExecutionKind.Persistent,
            Descriptor = ritual.Descriptor with
            {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
                ContributionKeys = new HashSet<string> { "perform" },
                Transitions = childMode ? [] : [new(null, "working"), new("working", "working")]
            },
            OccurrenceEvaluator = (_, occurrence) =>
            {
                evaluations++;
                if (scenario == "unresolved") return new(null);
                if (scenario == "invalid-request") return new(null, RequiredInputs: [request with {
                    Binding = binding with { Context = context with { RequirementOccurrenceId = "different" } } }]);
                if (scenario == "duplicate-request") return new(null, RequiredInputs: [request, request]);
                if (scenario == "unsupported-request") return new(null, RequiredInputs: [request with { Key = "unsupported" }]);
                if (scenario == "false-with-request") return new(false, "failed-proof", [request]);
                var input = occurrence.Inputs.SingleOrDefault(i => i.OccurrenceId == request.OccurrenceId);
                if (input is null) return new(null, RequiredInputs: [request]);
                if (scenario == "partial" && !occurrence.Inputs.Any(i => i.OccurrenceId == secondInput.OccurrenceId))
                    return new(null, RequiredInputs: [secondInput]);
                if (input.Context?.MechanicalContext?.GetProperty("dc").GetInt32() != 12)
                    return new(null, RequiredInputs: [request]); // existing mismatched occurrence cannot be requested as missing
                return new(input.Value.GetInt32() >= 12, input.EvidenceId);
            }
        };
        var root = ritual;
        if (childMode)
        {
            root = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
            {
                if (scope.Context.Activity is null)
                    scope.RecordExpenditures([new("root-cost", "ore", 1)]);
                scope.Invoke(new("child", new(Definition: Ref("child-recipe"))));
                return Done([], []) with { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
            }, ["enchanting"]);
            root = root with { Mode = _ => NativeCraftingExecutionKind.Persistent, Descriptor = root.Descriptor with
            {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
                Transitions = [new(null, "working"), new("working", "working")]
            }};
        }
        var framework = new NativeCraftingFramework(_catalog, _authority, childMode ? [root, ritual] : [root]);
        var operation = _request with { ActivityId = "activity" };
        var first = framework.Resolve(operation);
        var pending = scenario is "pending" or "child" or "partial";
        Assert.Equal(pending ? NativeCraftingPlanStatus.NeedsInput :
            scenario == "failed" ? NativeCraftingPlanStatus.Ineligible : NativeCraftingPlanStatus.Unresolved, first.Status);
        Assert.Equal(0, executions);
        Assert.Empty(first.Resources);
        Assert.Empty(first.Products);
        Assert.Empty(first.ItemChanges ?? []);
        Assert.Empty(first.ConsumedInputs ?? []);
        Assert.Null(first.NextActivity);
        if (!pending)
        {
            Assert.Empty(first.RequiredInputs);
            return;
        }
        var required = Assert.Single(first.RequiredInputs);
        Assert.Equal(owner + "/roll", required.Key);
        Assert.Equal(owner, required.InvocationId);
        Assert.Equal(scenario == "partial" ? secondInput.OccurrenceId : request.OccurrenceId, required.OccurrenceId);
        Assert.Equal(binding, required.Binding);
        Assert.Equal("ritual", required.Binding!.Context!.RequirementId);
        _authority.Context = _authority.Context with { Inputs = scenario == "partial" ? [evidence, secondEvidence] : [evidence] };
        var second = framework.Resolve(operation);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, second.Status);
        Assert.Equal(childMode ? 2 : 1, second.Resources.Count);
        Assert.Equal(scenario == "partial" ? 2 : 1, second.ConsumedInputs!.Count);
        Assert.Single(second.NextActivity!.RequirementReceipts!);
        Assert.Equal(1, executions);
        _authority.Context = _authority.Context with { Activity = second.NextActivity, Inputs = [],
            CommittedOperations = new HashSet<Guid> { operation.OperationId } };
        var third = framework.Resolve(operation with { OperationId = Guid.NewGuid(), ActivityRevision = 0 });
        Assert.Equal(NativeCraftingPlanStatus.Resolved, third.Status);
        Assert.Equal(2, evaluations);
        Assert.Equal(2, executions);
        Assert.True(Assert.Single(third.RequirementOutcomes!).PreviouslyCommitted);
        Assert.Empty(third.Resources);
        Assert.Empty(third.ConsumedInputs!);
    }


    [Theory]
    [InlineData("discard", NativeCraftingPlanStatus.Resolved)]
    [InlineData("destroy", NativeCraftingPlanStatus.Resolved)]
    [InlineData("catastrophic", NativeCraftingPlanStatus.Resolved)]
    [InlineData("abandon", NativeCraftingPlanStatus.Resolved)]
    [InlineData("stale-abandon", NativeCraftingPlanStatus.Resolved)]
    [InlineData("missing-item-abandon", NativeCraftingPlanStatus.Resolved)]
    [InlineData("duplicate-discard", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("release-and-discard", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("child-discard", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("stale-release", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("stale-retain", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("pending", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("unresolved", NativeCraftingPlanStatus.Unresolved)]
    public void StagedTransformationDispositionPreservesOriginalAndCommittedWork(string scenario, NativeCraftingPlanStatus expected)
    {
        var persistent = scenario is "abandon" or "stale-abandon" or "missing-item-abandon" or "stale-release" or "stale-retain";
        Recipe("root-recipe", "forging", scenario == "catastrophic" ?
            [new("finish-check", new("technique", "default", "crafter"), Phase: NativeCraftingRequirementPhase.Completion)] : []);
        Recipe("child-recipe", "enchanting");
        var original = Product("original");
        var transformed = original with { Properties = [new("enchantment", Ref("effect"), "child")] };
        var change = new NativeCraftingItemChange("transform", "existing", 8, transformed);
        _authority.Context = _authority.Context with {
            ActivityId = persistent ? "activity" : null,
            ExistingItems = [new("existing", 8, original)],
            Holdings = new Dictionary<string, NativeCraftingHolding> {
                ["existing"] = new("existing", original.Definition, 1), ["ore"] = new("ore", Ref("material"), 2) }
        };
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, _ =>
            Done([new("child-cost", "ore", 1)], []) with { ItemChanges = [change],
                DiscardItemChangeIds = scenario == "child-discard" ? ["transform"] : null });
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (scope.Context.Activity is null)
            {
                var result = scope.Invoke(new("child", new(Definition: Ref("child-recipe"))));
                if (result.Status != NativeCraftingPlanStatus.Resolved) return result;
                if (persistent) return Done([], []) with { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
            }
            Assert.Equal(change, Assert.Single(scope.StagedItemChanges).Change);
            if (scenario == "pending") return new(NativeCraftingPlanStatus.NeedsInput, "missing", [], [], [new("roll", "check")]);
            if (scenario == "unresolved") return new(NativeCraftingPlanStatus.Unresolved, "unavailable", [], [], []);
            if (scenario == "catastrophic")
                Assert.False(scope.EvaluateRequirement("finish-check", NativeCraftingRequirementPhase.Completion, "failure").Satisfied);
            var releasing = scenario is "stale-release" or "release-and-discard";
            var retaining = scenario == "stale-retain";
            return Done(scenario is "destroy" or "catastrophic" ? [new("destroy-original", "existing", 1)] : [], []) with
            {
                Outcome = scenario == "catastrophic" ? "catastrophic-failure" : "abandoned",
                DiscardItemChangeIds = retaining || scenario == "stale-release" ? null :
                    scenario == "duplicate-discard" ? ["transform", "transform"] : ["transform"],
                ReleaseItemChangeIds = releasing ? ["transform"] : null,
                Completion = persistent ? retaining ? NativeCraftingCompletionKind.Operation : NativeCraftingCompletionKind.Activity :
                    NativeCraftingCompletionKind.Invocation,
                ActivityUpdate = persistent ? new(retaining ? "working" : "abandoned", 1, JsonSerializer.SerializeToElement(new { })) : null
            };
        }, ["enchanting"]);
        root = root with { Mode = _ => persistent ? NativeCraftingExecutionKind.Persistent : NativeCraftingExecutionKind.Immediate,
            Descriptor = root.Descriptor with {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
                Transitions = [new(null, "working"), new("working", "working"), new("working", "abandoned")],
                CompletionLifecycleStates = new HashSet<string> { "abandoned" },
                SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Completion } }
            }, RequirementPlanner = _ => scenario == "catastrophic" ?
                [new(NativeCraftingRequirementPhase.Completion, "failure", CompletionBoundary: NativeCraftingCompletionKind.Invocation)] : [] };
        var framework = new NativeCraftingFramework(_catalog, _authority, [root, child]);
        var request = _request with { ActivityId = persistent ? "activity" : null };
        var plan = framework.Resolve(request);
        if (persistent)
        {
            Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
            Assert.Single(plan.Resources);
            Assert.Empty(plan.ItemChanges!);
            Assert.Single(plan.NextActivity!.StagedItemChanges!);
            var missing = scenario == "missing-item-abandon";
            _authority.Context = _authority.Context with { Activity = plan.NextActivity,
                ExistingItems = missing ? [] : [new("existing", scenario.StartsWith("stale", StringComparison.Ordinal) ? 9 : 8, original)],
                Holdings = missing ? new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 1) } :
                    new Dictionary<string, NativeCraftingHolding> { ["existing"] = new("existing", original.Definition, 1), ["ore"] = new("ore", Ref("material"), 1) },
                CommittedOperations = new HashSet<Guid> { request.OperationId } };
            request = request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 };
            plan = framework.Resolve(request);
        }
        Assert.Equal(expected, plan.Status);
        Assert.Empty(plan.ItemChanges ?? []);
        Assert.Empty(plan.PublishedComposedItemChanges ?? []);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(plan.DiscardedComposedItemChanges ?? []);
            Assert.Empty(plan.Resources);
            Assert.Null(plan.NextActivity);
            return;
        }
        Assert.Equal(change, Assert.Single(plan.DiscardedComposedItemChanges!).Change);
        if (scenario == "catastrophic") Assert.False(Assert.Single(plan.RequirementOutcomes!).Satisfied);
        Assert.Equal(persistent ? 0 : scenario is "destroy" or "catastrophic" ? 2 : 1, plan.Resources.Count);
        Assert.Equal(scenario is "destroy" or "catastrophic", plan.Resources.Any(u => u.HoldingId == "existing"));
        if (persistent)
        {
            Assert.Empty(plan.NextActivity!.StagedItemChanges!);
            Assert.Contains("child-cost", plan.NextActivity.CommittedConsequenceIds);
            Assert.Contains("transform", plan.NextActivity.CommittedConsequenceIds);
            Assert.Contains(plan.NextActivity.CommittedConsequenceIds, id => id.StartsWith("item-discard:", StringComparison.Ordinal));
            _authority.Context = _authority.Context with { Activity = plan.NextActivity,
                CommittedOperations = new HashSet<Guid> { request.OperationId } };
            Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, framework.Resolve(request).Status);
            // Fresh operation cannot regenerate or publish a discarded occurrence.
            foreach (var replay in new[] { "discard", "publish", "regenerate" })
            {
                var retry = root with { Handler = scope =>
                {
                    if (replay == "regenerate") scope.Invoke(new("child", new(Definition: Ref("child-recipe"))));
                    return Done([], []) with { Completion = NativeCraftingCompletionKind.Activity,
                        ReleaseItemChangeIds = replay == "publish" ? ["transform"] : null,
                        DiscardItemChangeIds = replay == "discard" ? ["transform"] : null,
                        ActivityUpdate = new("abandoned", 1, JsonSerializer.SerializeToElement(new { })) };
                }, Descriptor = root.Descriptor with { Transitions = [new("abandoned", "abandoned")] } };
                var rejected = new NativeCraftingFramework(_catalog, _authority, [retry, child])
                    .Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 1 });
                Assert.Equal(NativeCraftingPlanStatus.Unresolved, rejected.Status);
                Assert.Empty(rejected.ItemChanges ?? []);
                Assert.Empty(rejected.DiscardedComposedItemChanges ?? []);
                Assert.Empty(rejected.Resources);
            }
        }
    }

    [Theory]
    [InlineData("immediate-transfer", NativeCraftingPlanStatus.Resolved)]
    [InlineData("retain", NativeCraftingPlanStatus.Resolved)]
    [InlineData("resume-transfer", NativeCraftingPlanStatus.Resolved)]
    [InlineData("failure-transfer", NativeCraftingPlanStatus.Resolved)]
    [InlineData("partial-batch", NativeCraftingPlanStatus.Resolved)]
    [InlineData("partial-quirk-batch", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("partial-allowance-batch", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("mixed-quirk-batch", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("consume", NativeCraftingPlanStatus.Resolved)]
    [InlineData("mixed", NativeCraftingPlanStatus.Resolved)]
    [InlineData("terminal-stranded", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("immediate-stranded", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("duplicate-transfer", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("overdraw", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("copy", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("copy-after-consume", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("pending", NativeCraftingPlanStatus.NeedsInput)]
    [InlineData("unresolved", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("child-transfer", NativeCraftingPlanStatus.Unresolved)]
    public void IntermediateDispositionAccountsForAllStockWithoutDuplicateAwards(string scenario, NativeCraftingPlanStatus expected)
    {
        var immediate = scenario.StartsWith("immediate", StringComparison.Ordinal);
        var resume = scenario is "resume-transfer" or "failure-transfer";
        var transfer = scenario is "immediate-transfer" or "resume-transfer" or "failure-transfer" or "partial-batch" or "partial-quirk-batch" or "partial-allowance-batch" or "mixed" or "mixed-quirk-batch" or "duplicate-transfer" or "overdraw";
        var batch = scenario is "partial-batch" or "partial-quirk-batch" or "partial-allowance-batch";
        Recipe("root-recipe", "forging", scenario == "failure-transfer" ?
            [new("finish-check", new("technique", "default", "crafter"), Phase: NativeCraftingRequirementPhase.Completion)] : []);
        Recipe("child-recipe", "enchanting");
        var blank = Product("blank", NativeCraftingProductKind.Intermediate) with { Quantity = 3,
            Properties = [new("quality", Ref("effect"), "child")],
            Quirks = scenario is "partial-batch" or "mixed" or "partial-allowance-batch" ? [] :
                [new("quirk-occurrence", Ref("quirk"), "check", "child", [])] };
        var child = Procedure("enchanting", NativeCraftingSubsystem.Enchanting, scope =>
        {
            var output = blank;
            if (scenario == "partial-allowance-batch")
            {
                var potency = NativeCraftingPotency.Evaluate(new(Ref("essence"), "ore", 1),
                    1, [new(0, 0), new(1, 1)])!;
                var recorded = NativeCraftingQuirks.Resolve(scope, blank, NativeCraftingOutcomes.Checkless(),
                    new("fixture-policy", "enchanting", "pool", 1, 1), [],
                    "attempt", "unused-roll", "unused-secondary", potency: potency);
                Assert.Equal(NativeCraftingPlanStatus.Resolved, recorded.Status);
                output = Assert.IsType<NativeCraftingProduct>(recorded.Product);
                Assert.Empty(output.Quirks);
                Assert.Single(output.ApplicableAllowanceReceiptIds!);
            }
            return Done([new("child-cost", "ore", 1)], [output]) with {
                IntermediateTransfers = scenario == "child-transfer" ? [new("child-release", "child", "blank", 3, "award")] : null };
        });
        var root = Procedure("forging", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            if (scope.Context.Activity is null)
            {
                var result = scope.Invoke(new("child", new(Definition: Ref("child-recipe"))));
                if (result.Status != NativeCraftingPlanStatus.Resolved) return result;
                if (resume) return Done([], []) with { ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
            }
            Assert.Equal(3, Assert.Single(scope.Intermediates).Product.Quantity);
            if (scenario == "pending") return new(NativeCraftingPlanStatus.NeedsInput, "missing", [], [], [new("roll", "check")]);
            if (scenario == "unresolved") return new(NativeCraftingPlanStatus.Unresolved, "unavailable", [], [], []);
            if (scenario == "failure-transfer")
                Assert.False(scope.EvaluateRequirement("finish-check", NativeCraftingRequirementPhase.Completion, "failure").Satisfied);
            var retaining = scenario == "retain" || batch || scenario == "copy";
            var quantity = batch || scenario is "mixed" or "mixed-quirk-batch" ? 1 : scenario == "overdraw" ? 4 : 3;
            var move = new NativeCraftingIntermediateTransfer("move", "child", "blank", quantity, "award");
            return Done([], scenario is "copy" or "copy-after-consume" ? [blank with { Kind = NativeCraftingProductKind.Final }] : []) with
            {
                Outcome = scenario == "failure-transfer" ? "failed-production" : "completed",
                IntermediateUses = scenario is "consume" or "copy-after-consume" ? [new("destroy", "child", "blank", 3)] :
                    scenario is "mixed" or "mixed-quirk-batch" ? [new("destroy-part", "child", "blank", 2)] : null,
                IntermediateTransfers = transfer ? scenario == "duplicate-transfer" ? [move, move with { OutputProductId = "award-2" }] : [move] : null,
                Completion = immediate ? NativeCraftingCompletionKind.Invocation :
                    retaining ? batch || scenario == "copy" ? NativeCraftingCompletionKind.Batch : NativeCraftingCompletionKind.Operation :
                        NativeCraftingCompletionKind.Activity,
                ActivityUpdate = immediate ? null : new(retaining ? "working" : "closed", 1, JsonSerializer.SerializeToElement(new { }))
            };
        }, ["enchanting"]);
        root = root with { Mode = _ => immediate ? NativeCraftingExecutionKind.Immediate : NativeCraftingExecutionKind.Persistent,
            Descriptor = root.Descriptor with {
                SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate, NativeCraftingExecutionKind.Persistent },
                Transitions = [new(null, "working"), new(null, "closed"), new("working", "closed")],
                CompletionLifecycleStates = new HashSet<string> { "closed" },
                AllowsPartialBatchOutputs = batch || scenario == "copy",
                SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                    ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Completion } }
            }, RequirementPlanner = scope => scenario == "failure-transfer" && scope.Context.Activity is not null ?
                [new(NativeCraftingRequirementPhase.Completion, "failure", CompletionBoundary: NativeCraftingCompletionKind.Activity)] : [] };
        _authority.Context = _authority.Context with { ActivityId = immediate ? null : "activity" };
        var request = _request with { ActivityId = immediate ? null : "activity" };
        var framework = new NativeCraftingFramework(_catalog, _authority, [root, child]);
        var plan = framework.Resolve(request);
        if (resume)
        {
            Assert.Equal(NativeCraftingPlanStatus.Resolved, plan.Status);
            Assert.Single(plan.Resources);
            Assert.Empty(plan.Products);
            _authority.Context = _authority.Context with { Activity = plan.NextActivity,
                CommittedOperations = new HashSet<Guid> { request.OperationId } };
            request = request with { OperationId = Guid.NewGuid(), ActivityRevision = 0 };
            plan = framework.Resolve(request);
        }
        Assert.Equal(expected, plan.Status);
        if (expected != NativeCraftingPlanStatus.Resolved)
        {
            Assert.Empty(plan.Products);
            Assert.Empty(plan.Resources);
            Assert.Empty(plan.IntermediateUses ?? []);
            Assert.Empty(plan.PublishedIntermediates ?? []);
            Assert.Null(plan.NextActivity);
            return;
        }
        Assert.Equal(resume ? 0 : 1, plan.Resources.Count);
        if (scenario == "failure-transfer") Assert.False(Assert.Single(plan.RequirementOutcomes!).Satisfied);
        if (transfer)
        {
            var published = Assert.Single(plan.PublishedIntermediates!);
            var award = Assert.Single(plan.Products);
            Assert.Equal(award, published.Product);
            Assert.Equal("award", award.ProductId);
            Assert.Equal(NativeCraftingProductKind.Final, award.Kind);
            Assert.Equal(blank.Definition, award.Definition);
            Assert.Equal(blank.Properties, award.Properties);
            Assert.Equal(blank.Quirks, award.Quirks);
            Assert.Equal("child", published.Source.InvocationId);
            Assert.Equal(Ref("child-recipe"), published.Source.Definition);
            Assert.Equal(batch || scenario == "mixed" ? 1 : 3, award.Quantity);
            Assert.Equal(award.Quantity, plan.IntermediateUses!.Single(u => u.UseId == "move").Quantity);
        }
        else Assert.Empty(plan.Products);
        if (!immediate)
        {
            if (scenario == "retain" || batch)
                Assert.Equal(batch ? 2 : 3, Assert.Single(plan.NextActivity!.Intermediates).Product.Quantity);
            else Assert.Empty(plan.NextActivity!.Intermediates);
        }
        if (resume)
        {
            _authority.Context = _authority.Context with { Activity = plan.NextActivity,
                CommittedOperations = new HashSet<Guid> { request.OperationId } };
            var replay = framework.Resolve(request);
            Assert.Equal(NativeCraftingPlanStatus.AlreadyCommitted, replay.Status);
            Assert.Empty(replay.Products);
            var retry = root with { Handler = _ => Done([], []) with {
                IntermediateTransfers = [new("move-again", "child", "blank", 3, "award-2")],
                Completion = NativeCraftingCompletionKind.Activity,
                ActivityUpdate = new("closed", 1, JsonSerializer.SerializeToElement(new { })) },
                Descriptor = root.Descriptor with { Transitions = [new("closed", "closed")] } };
            var rejected = new NativeCraftingFramework(_catalog, _authority, [retry, child])
                .Resolve(request with { OperationId = Guid.NewGuid(), ActivityRevision = 1 });
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, rejected.Status);
            Assert.Empty(rejected.Products);
        }
    }

    [Theory]
    [InlineData(4094, NativeCraftingPlanStatus.Resolved)]
    [InlineData(4095, NativeCraftingPlanStatus.Unresolved)]
    [InlineData(4096, NativeCraftingPlanStatus.Unresolved)]
    [InlineData(4097, NativeCraftingPlanStatus.Unresolved)]
    public void ConsequenceLedgerCapacityFailsAtomically(int count, NativeCraftingPlanStatus expected)
    {
        Recipe("root-recipe", "manufacturing");
        _authority.Context = _authority.Context with { ActivityId = "activity", Activity = Activity("working") with {
            CommittedConsequenceIds = Enumerable.Range(0, count).Select(i => "prior-" + i).ToArray() } };
        var root = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, _ =>
            Done([new("first-use", "ore", 1), new("second-use", "ore", 1)], []) with {
                ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) });
        root = root with { Mode = _ => NativeCraftingExecutionKind.Persistent, Descriptor = root.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new("working", "working")] } };
        var plan = new NativeCraftingFramework(_catalog, _authority, [root]).Resolve(_request with { ActivityId = "activity", ActivityRevision = 0 });
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(4096, plan.NextActivity!.CommittedConsequenceIds.Count);
            Assert.Equal(2, plan.Resources.Count);
        }
        else
        {
            Assert.Equal("persistent-ledger-limit", plan.Outcome);
            Assert.Empty(plan.Resources);
            Assert.Null(plan.NextActivity);
        }
    }


    [Theory]
    [InlineData(4095, NativeCraftingPlanStatus.Resolved)]
    [InlineData(4096, NativeCraftingPlanStatus.Unresolved)]
    [InlineData(4097, NativeCraftingPlanStatus.Unresolved)]
    public void RequirementReceiptCapacityFailsAtomically(int count, NativeCraftingPlanStatus expected)
    {
        var option = new NativeCraftingRequirementOption("technique", "forge", "crafter");
        Recipe("root-recipe", "manufacturing", [new("periodic", option,
            Phase: NativeCraftingRequirementPhase.Execution, PhaseKey: "session")]);
        var receipts = Enumerable.Range(0, count).Select(i => new NativeCraftingRequirementReceipt(
            "manufacturing", Ref("root-recipe"),
            new("root", "periodic", NativeCraftingRequirementPhase.Execution, "prior-" + i, "session",
                option, ["character"], true, "verified-technique"))).ToArray();
        _authority.Context = _authority.Context with { ActivityId = "activity", Activity = Activity("working") with {
            RequirementReceipts = receipts } };
        var root = Procedure("manufacturing", NativeCraftingSubsystem.Manufacturing, scope =>
        {
            scope.EvaluateRequirement("periodic", NativeCraftingRequirementPhase.Execution, "current", "session");
            return Done([new("session-cost", "ore", 1)], []) with {
                ActivityUpdate = new("working", 1, JsonSerializer.SerializeToElement(new { })) };
        });
        root = root with { Mode = _ => NativeCraftingExecutionKind.Persistent, Descriptor = root.Descriptor with {
            SupportedExecutions = new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Persistent },
            Transitions = [new("working", "working")],
            SupportedRequirementPhases = new Dictionary<string, IReadOnlySet<NativeCraftingRequirementPhase>> {
                ["technique"] = new HashSet<NativeCraftingRequirementPhase> { NativeCraftingRequirementPhase.Execution } }
            }, RequirementPlanner = _ => [new(NativeCraftingRequirementPhase.Execution, "current", "session")] };
        var plan = new NativeCraftingFramework(_catalog, _authority, [root]).Resolve(_request with { ActivityId = "activity", ActivityRevision = 0 });
        Assert.Equal(expected, plan.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(4096, plan.NextActivity!.RequirementReceipts!.Count);
            Assert.Single(plan.Resources);
        }
        else
        {
            Assert.Equal(count > 4096 ? "persistent-ledger-limit" : "requirement-receipt-limit", plan.Outcome);
            Assert.Empty(plan.Resources);
            Assert.Null(plan.NextActivity);
        }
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
        Func<NativeCraftingScope, NativeCraftingRequirementOption, IReadOnlyList<NativeCraftingParticipant>, NativeCraftingRequirementDecision>? RequirementEvaluator = null,
        Func<NativeCraftingScope, IReadOnlyList<NativeCraftingRequirementCheckpoint>?>? RequirementPlanner = null,
        Func<NativeCraftingScope, NativeCraftingRequirementOccurrenceContext, NativeCraftingRequirementDecision>? OccurrenceEvaluator = null) : INativeCraftingProcedure
    {
        public NativeCraftingStep Resolve(NativeCraftingScope scope) => Handler(scope);
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) =>
            Mode is null ? NativeCraftingExecutionKind.Immediate : Mode(scope);
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) =>
            RequirementPlanner?.Invoke(scope);
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) =>
            OccurrenceEvaluator is not null ? OccurrenceEvaluator(scope, occurrence) :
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
