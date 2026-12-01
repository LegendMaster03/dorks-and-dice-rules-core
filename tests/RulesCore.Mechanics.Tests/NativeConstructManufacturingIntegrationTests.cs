using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeConstructManufacturingIntegrationTests
{
    private const string Component = "construct-component.external-casing";
    private const string Wood = "construct-material.wood";
    // Explicit verified policy fixture. The canonical recipe does not yet
    // author a general gameplay check or a composition property definition.
    private static readonly NativeCraftingReference Composition =
        new("property.retained-composition", "verified-test-policy", "1");

    private static NativeCatalogSnapshot Catalog()
    {
        for (var location = new DirectoryInfo(AppContext.BaseDirectory);
             location is not null; location = location.Parent)
        {
            var root = Path.Combine(location.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "rules", "creature-origination.json")))
                return NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        }
        throw new InvalidOperationException("First-party native catalog missing.");
    }

    private static NativeConstructManufacturingPolicy Policy(
        NativeConstructManufacturingRecipeCompiler compiler, string recipeId) =>
        new(compiler.ReferenceFor(recipeId)!, "manufacturing", true, Composition);

    [Fact]
    public void CanonicalCasingExecutesWithExactMaterialAndProductionReceipt()
    {
        var catalog = Catalog();
        var compiler = new NativeConstructManufacturingRecipeCompiler(catalog);
        var policy = Policy(compiler, "crafting-recipe.construct-component.external-casing");
        var compiled = Assert.IsType<NativeConstructManufacturingDefinition>(
            compiler.Compile(Component, null, new Dictionary<string, string> { ["casing"] = Wood },
                policy).Definition);
        var material = compiler.ReferenceFor(Wood)!;
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint,
            "character", 4, Guid.NewGuid(), new(Definition: compiled.Recipe.Reference));
        var authority = new Authority(new(request.RulesetId, request.Fingerprint,
            request.CharacterId, request.StateRevision, "verified-fixture",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4,
                    new(request.RulesetId, request.Fingerprint, new Dictionary<string, int>(), []),
                    new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.woodworking"] = new(1, false)
                    }, "verified-actor")
            },
            new Dictionary<string, NativeCraftingHolding> { ["wood"] = new("wood", material, 4) },
            new HashSet<Guid>(), [new("crafter", "character")]), compiled.Recipe);
        var executor = new NativeConstructManufacturingExecutor(catalog);
        var materialSlots = new Dictionary<string, string> { ["casing"] = Wood };
        NativeConstructManufacturingExecutionResult Execute() => executor.Resolve(request,
            new ExecutionAuthority(new(authority.Context, Component, null, materialSlots, policy)));
        NativeCraftingPlan Resolve() => Execute().Plan;

        var savedContext = authority.Context;
        var actor = savedContext.Participants["character"];
        authority.Context = savedContext with { Participants = new Dictionary<string, NativeCraftingParticipant> {
            ["character"] = actor with { Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.woodworking"] = new(0, false)
            } }
        } };
        var unqualified = Resolve();
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, unqualified.Status);
        Assert.Empty(unqualified.Resources);
        Assert.Empty(unqualified.Products);
        authority.Context = savedContext;
        var pending = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.Products);
        Assert.Empty(pending.Resources);
        var input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/" + NativeManufacturingProcedure.SelectionKey, input.Key);
        authority.Context = authority.Context with { Inputs = [
            new("root", NativeManufacturingProcedure.SelectionKey, "verified-allocation",
                NativeCraftingInputOrigin.VerifiedChoice,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                    new("material-0", "wood-use", "wood", 4, RetainedQuantity: 4)
                }), OccurrenceId: input.OccurrenceId, EventId: "allocation-event",
                Context: input.Binding!.Context)
        ] };

        var allocated = authority.Context;
        authority.Context = allocated with { Holdings = new Dictionary<string, NativeCraftingHolding> {
            ["wood"] = new("wood", material, 3)
        } };
        var insufficient = Resolve();
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, insufficient.Status);
        Assert.Empty(insufficient.Resources);
        Assert.Empty(insufficient.Products);
        authority.Context = allocated;
        var execution = Execute();
        Assert.NotNull(execution.CompilationId);
        var result = execution.Plan;
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        var debit = Assert.Single(result.Resources);
        Assert.Equal("wood", debit.HoldingId);
        Assert.Equal(4L, debit.ConsumedQuantity);
        Assert.Equal(4L, debit.RetainedQuantity);
        var product = Assert.Single(result.Products);
        Assert.Equal(compiled.Component, product.Definition);
        Assert.Equal(1L, product.Quantity);
        var property = Assert.Single(product.Properties);
        Assert.Equal(Composition, property.Definition);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingRetainedMaterial[]>(
            property.Value!.Value, out var retained));
        var entry = Assert.Single(retained!);
        Assert.Equal(material, entry.Definition);
        Assert.Equal(4L, entry.Quantity);
        var receipt = Assert.Single(product.ProductionReceipts!);
        Assert.Equal(policy.Recipe, receipt.Recipe);
        Assert.Equal(request.OperationId, receipt.OperationId);
        Assert.True(NativeCraftingProvenance.Valid(product));
        // No origin or installation service is invoked.
        Assert.Null(result.NextActivity);
        VerifyInstallation(catalog, policy, product, execution.CompilationId!);
    }

    private static void VerifyInstallation(NativeCatalogSnapshot catalog,
        NativeConstructManufacturingPolicy policy, NativeCraftingProduct product, string compilationId)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "data", "reference",
            "construct-basic-starting-build-20261120.json"))) root = root.Parent;
        Assert.NotNull(root);
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName,
            "data", "reference", "construct-basic-starting-build-20261120.json")));
        var assembly = System.Text.Json.JsonSerializer.Deserialize<NativeConstructAssemblyRequest>(
            json.RootElement.GetProperty("assembly").GetRawText(),
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var service = new NativeConstructOriginConstructionService(catalog);
        var proposal = new NativeOriginProposal("starting-body", NativeOriginIntent.Custom,
            new("rule.creature-origination", "construct-assembly"), [], [], []);
        var draft = service.Evaluate(new(new(proposal), assembly));
        proposal = proposal with { Manifestations = draft.Origin.EvaluatedProposal.Candidates
            .Select((candidate, i) => new NativeOriginManifestation("starting-grant-" + i,
                candidate.Id, SelectedValue: candidate.Identity.Kind == NativeOriginCharacteristicKind.Intrinsic
                    ? candidate.OfferedValue : null)).ToArray() };
        var existing = service.Evaluate(new(new(proposal), assembly));
        Assert.True(existing.IsMechanicallyAuthorized);
        var target = assembly with { InitialConstruction = false, InitialAllowance = null,
            Components = [.. assembly.Components, new("casing-new", Component,
                new Dictionary<string, string> { ["casing"] = Wood })] };
        var revisions = new NativeConstructInstallationRevisions(4, 7, 3, 12, 2);
        var request = new NativeConstructInstallationRequest(catalog.RulesetId, catalog.Fingerprint,
            "character", revisions, "installation-event", target, proposal with { Id = "new-body" },
            [new("casing-new", "acquisition", "casing-holding", 8, product.ProductId)]);
        var acquisition = new NativeConstructAcquiredComponent("acquisition",
            new("casing-holding", 8, product), Component, null,
            new Dictionary<string, string> { ["casing"] = Wood }, policy, CompilationId: compilationId);
        var verified = new NativeConstructInstallationAuthorization(request, revisions, existing,
            existing.Origin.Profile!, [acquisition], new HashSet<string>(), new HashSet<string>(),
            new HashSet<string>(), "installation-proof");
        var authority = new InstallationAuthority(verified);
        var planner = new NativeConstructInstallationPlanner(catalog);
        var result = planner.Plan(request, authority);
        Assert.True(result.CanApply, result.Issue);
        var debit = Assert.Single(result.Debits);
        Assert.Equal(product.ProductId, debit.ProductId);
        Assert.Equal(1L, debit.Quantity);
        Assert.Equal("casing-new", Assert.Single(result.Modification!.AddedInstanceIds));
        Assert.Equal(existing.Origin.Profile!.Underlying.InherentGrants.Select(x => x.Id).Order(),
            result.Modification.Target!.Origin.Profile!.Underlying.InherentGrants.Select(x => x.Id).Order());

        void Reject(NativeConstructInstallationAuthorization? auth)
        {
            authority.Authorization = auth;
            var denied = planner.Plan(request, authority);
            Assert.False(denied.CanApply);
            Assert.Empty(denied.Debits);
            Assert.Null(denied.Modification);
        }
        Reject(null);
        Reject(verified with { CurrentRevisions = revisions with { Inventory = 13 } });
        Reject(verified with { ConsumedAcquisitionIds = new HashSet<string> { "acquisition" } });
        Reject(verified with { InstalledProductIds = new HashSet<string> { product.ProductId } });
        Reject(verified with { CommittedInstallationEventIds = new HashSet<string> { request.EventId } });
        Reject(verified with { Acquisitions = [acquisition with { Item = acquisition.Item with {
            Product = product with { ProductionReceipts = [] } } }] });
        Reject(verified with { Acquisitions = [acquisition with { Item = acquisition.Item with {
            Product = product with { Properties = [] } } }] });
        Reject(verified with { Acquisitions = [acquisition with { VariantId = "small" }] });
        Reject(verified with { Acquisitions = [acquisition with { CompilationId = null }] });
        Reject(verified with { Acquisitions = [acquisition with { CompilationId = "different-compilation" }] });
        var allowanceReuse = request with { TargetAssembly = target with { InitialAllowance = 200 } };
        authority.Authorization = verified with { AuthorizedRequest = allowanceReuse };
        Assert.False(planner.Plan(allowanceReuse, authority).CanApply);
        var incompatible = request with { TargetAssembly = target with {
            Components = target.Components.Select(x => x.InstanceId == "casing-new"
                ? x with { ParentInstanceId = "missing-parent" } : x).ToArray()
        } };
        authority.Authorization = verified with { AuthorizedRequest = incompatible };
        var deniedIncompatible = planner.Plan(incompatible, authority);
        Assert.False(deniedIncompatible.CanApply);
        Assert.Empty(deniedIncompatible.Debits);
        // Separate external acquisition evidence is not a fabricated
        // production receipt. It must independently bind the exact product.
        var external = acquisition with {
            Policy = null, CompilationId = null,
            Item = acquisition.Item with { Product = product with { ProductionReceipts = [] } },
            ExternalEvidence = new("verified-purchase", new("purchase.fixture", "fixture", "1"),
                product.ProductId, product.Definition, Composition)
        };
        authority.Authorization = verified with { Acquisitions = [external] };
        var bought = planner.Plan(request, authority);
        Assert.True(bought.CanApply, bought.Issue);
        Assert.Equal("verified-purchase", Assert.Single(bought.Debits).AcquisitionEvidenceId);
        Assert.Null(Assert.Single(bought.Debits).ProductionReceiptId);
        Reject(verified with { Acquisitions = [external with {
            ExternalEvidence = external.ExternalEvidence! with { ProductId = "another-product" }
        }] });
        Reject(verified with { Acquisitions = [external with { Item = external.Item with {
            Product = external.Item.Product with { Properties = [] }
        } }] });

        // A second independently approved event can retire the installed
        // occurrence, not reissue it as inventory or grant a salvage credit.
        var retirement = new NativeConstructInstallationRetirement("casing-new", "component",
            product.ProductId, product.Definition, "retirement-proof");
        var nextRevisions = revisions with { Character = 5, Origin = 8, Inventory = 13 };
        var remove = request with {
            Revisions = nextRevisions, EventId = "retirement-event",
            TargetAssembly = assembly with { InitialConstruction = false, InitialAllowance = null },
            TargetProposal = proposal with { Id = "retired-body" },
            Selections = [], Retirements = [retirement]
        };
        var installed = result.Modification.Target!;
        var removeAuth = new NativeConstructInstallationAuthorization(remove, nextRevisions, installed,
            installed.Origin.Profile!, [], new HashSet<string> { "acquisition" },
            new HashSet<string> { product.ProductId }, new HashSet<string> { request.EventId }, "remove-proof");
        authority.Authorization = removeAuth;
        Assert.False(planner.Plan(remove, authority).CanApply);
        authority.Authorization = removeAuth with { VerifiedRetirements = [retirement] };
        var retired = planner.Plan(remove, authority);
        Assert.True(retired.CanApply, retired.Issue);
        Assert.Empty(retired.Debits);
        Assert.Equal(retirement, Assert.Single(retired.Retirements!));
        Assert.Equal("casing-new", Assert.Single(retired.Modification!.RemovedInstanceIds));
        Assert.Equal(existing.Origin.Profile!.Underlying.InherentGrants.Select(x => x.Id).Order(),
            retired.Modification.Target!.Origin.Profile!.Underlying.InherentGrants.Select(x => x.Id).Order());

        // A design is a distinct acquired option, not the existing frame.
        // The source migration snapshot retains the existing mechanical
        // engine's deprivation history through the same modification planner.
        const string designId = "construct-design.reinforced-frame";
        var compiler = new NativeConstructManufacturingRecipeCompiler(catalog);
        var designPolicy = Policy(compiler, "crafting-recipe." + designId) with { AdditionalQualifications = [
            new("workshop-access", new("facility", "verified-workshop", "crafter"))
        ] };
        var (design, designCompilationId) = ProduceDesign(catalog, designPolicy);
        var designAcquisition = new NativeConstructAcquiredComponent("design-acquisition",
            new("design-holding", 1, design), designId, null, null, designPolicy,
            CompilationId: designCompilationId);
        var source = new NativeConstructSourceLedgerState(
            new Dictionary<string, NativeConstructSourceState> {
                ["generator"] = new("construct-power-source.mechanical-engine")
            }, [], 2);
        var designRequest = request with {
            EventId = "design-installation",
            TargetProposal = proposal with { Id = "design-body" },
            TargetAssembly = assembly with { InitialConstruction = false, InitialAllowance = null,
                Components = assembly.Components.Select(x => x.InstanceId == "frame"
                    ? x with { DesignId = designId } : x).ToArray() },
            Selections = [new("frame", "design-acquisition", "design-holding", 1,
                design.ProductId, "design")],
            SourceMigration = new(source, source)
        };
        var designAuth = verified with { AuthorizedRequest = designRequest, Acquisitions = [designAcquisition] };
        authority.Authorization = designAuth;
        var designResult = planner.Plan(designRequest, authority);
        Assert.True(designResult.CanApply, designResult.Issue);
        Assert.Equal("design", Assert.Single(designResult.Debits).SlotId);
        Assert.Empty(designResult.Modification!.AddedInstanceIds);
        Assert.Equal("frame", Assert.Single(designResult.Modification.ChangedInstanceIds));
        Assert.Equal(2, designResult.Modification.SourceMigration!.After.ConsecutiveDaysWithoutFullMechanicalRation);
        Assert.Empty(designResult.Modification.SourceMigration.RetiredSourceInstanceIds);
        Assert.Empty(designResult.Modification.SourceMigration.IncomingSourceInstanceIds);
        var erased = designRequest with { SourceMigration = new(source,
            source with { ConsecutiveDaysWithoutFullMechanicalRation = 0 }) };
        authority.Authorization = designAuth with { AuthorizedRequest = erased };
        Assert.False(planner.Plan(erased, authority).CanApply);
    }

    private static (NativeCraftingProduct Product, string CompilationId) ProduceDesign(NativeCatalogSnapshot catalog,
        NativeConstructManufacturingPolicy policy)
    {
        var compiler = new NativeConstructManufacturingRecipeCompiler(catalog);
        // The fixture's verified policy requires a facility; the catalog
        // itself does not universally author such a requirement.
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint,
            "character", 4, Guid.NewGuid(), new(Definition: policy.Recipe));
        var context = new NativeCraftingVerifiedContext(request.RulesetId, request.Fingerprint,
            request.CharacterId, request.StateRevision, "verified-fixture",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4,
                    new(request.RulesetId, request.Fingerprint, new Dictionary<string, int>(), []),
                    new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.smithing"] = new(2, false)
                    }, "verified-actor")
            },
            new Dictionary<string, NativeCraftingHolding> {
                ["steel"] = new("steel", compiler.ReferenceFor("construct-material.steel")!, 2)
            }, new HashSet<Guid>(), [new("crafter", "character")]);
        var authority = new ExecutionAuthority(new(context, "construct-design.reinforced-frame", null, null, policy));
        var executor = new NativeConstructManufacturingExecutor(catalog);
        NativeCraftingPlan Resolve() => executor.Resolve(request, authority).Plan;
        void Supply(string key, System.Text.Json.JsonElement value, NativeCraftingInputOrigin origin)
        {
            var pending = Resolve();
            Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
            Assert.Empty(pending.Resources);
            var input = Assert.Single(pending.RequiredInputs);
            Assert.Equal("root/" + key, input.Key);
            var current = authority.Authorization.Context;
            authority.Authorization = authority.Authorization with { Context = current with { Inputs = [
                .. (current.Inputs ?? []),
                new("root", key, "proof-" + Guid.NewGuid().ToString("N"), origin, value, input.Binding!.ParticipantRole, input.Binding.CharacterId,
                    input.Binding.ContributionKey, OccurrenceId: input.OccurrenceId,
                    EventId: Guid.NewGuid().ToString("N"), Context: input.Binding.Context)
            ] } };
        }
        var initial = authority.Authorization;
        Supply("manufacturing-qualification", NativeCraftingRecipeDefinitionCodec.Encode(false),
            NativeCraftingInputOrigin.VerifiedEvent);
        var denied = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, denied.Status);
        Assert.Empty(denied.Products);
        Assert.Empty(denied.Resources);
        authority.Authorization = initial;
        Supply("manufacturing-qualification", NativeCraftingRecipeDefinitionCodec.Encode(true),
            NativeCraftingInputOrigin.VerifiedEvent);
        Supply(NativeManufacturingProcedure.SelectionKey,
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                new("material-0", "steel-use", "steel", 2, RetainedQuantity: 2)
            }), NativeCraftingInputOrigin.VerifiedChoice);
        var execution = executor.Resolve(request, authority);
        var completed = execution.Plan;
        Assert.Equal(NativeCraftingPlanStatus.Resolved, completed.Status);
        Assert.Equal(2L, Assert.Single(completed.Resources).RetainedQuantity);
        Assert.NotNull(execution.CompilationId);
        return (Assert.Single(completed.Products), execution.CompilationId!);
    }

    [Theory]
    [InlineData("construct-design.reinforced-frame")]
    [InlineData("construct-enhancement.reinforced-mount")]
    [InlineData("construct-power-source.mechanical-engine")]
    public void IndependentOptionRecipeCompilesWithoutInventedComponentSlots(string definitionId)
    {
        var compiler = new NativeConstructManufacturingRecipeCompiler(Catalog());
        var policy = Policy(compiler, "crafting-recipe." + definitionId);
        var result = compiler.Compile(definitionId, null, null, policy);
        var compiled = Assert.IsType<NativeConstructManufacturingDefinition>(result.Definition);
        Assert.Equal(compiler.ReferenceFor(definitionId), compiled.Component);
        Assert.Empty(compiled.MaterialSlots);
        Assert.Null(compiler.Compile(definitionId, null,
            new Dictionary<string, string> { ["frame"] = Wood }, policy).Definition);
        Assert.Null(compiler.Compile(definitionId, null, null, policy with { ProcedureId = "forging" }).Definition);
    }

    private sealed class InstallationAuthority(NativeConstructInstallationAuthorization authorization)
        : INativeConstructInstallationAuthority
    {
        public NativeConstructInstallationAuthorization? Authorization { get; set; } = authorization;
        public NativeConstructInstallationAuthorization? Load(NativeConstructInstallationRequest request) => Authorization;
    }

    [Fact]
    public void SelectedVariantAndPolicyAreExactAndUnsupportedRoutesFailClosed()
    {
        var compiler = new NativeConstructManufacturingRecipeCompiler(Catalog());
        var slots = new Dictionary<string, string> { ["casing"] = Wood };
        var policy = Policy(compiler, "crafting-recipe.construct-component.external-casing.small");
        var compiled = Assert.IsType<NativeConstructManufacturingDefinition>(
            compiler.Compile(Component, "small", slots, policy).Definition);
        Assert.Equal("small", compiled.ConstructionVariantId);
        Assert.Equal(policy.Recipe, compiled.Recipe.Reference);
        Assert.Null(compiler.Compile(Component, "medium", slots, policy).Definition);
        Assert.Null(compiler.Compile(Component, "small", slots, policy with {
            ProcedureId = "forging" }).Definition);
        Assert.Null(compiler.Compile(Component, "small", slots, policy with {
            ChecklessAuthorized = false }).Definition);
        Assert.Null(compiler.Compile(Component, "small", slots, policy with {
            RetainedCompositionProperty = null }).Definition);
        Assert.Null(compiler.Compile(Component, "small", new Dictionary<string, string>(), policy).Definition);
        Assert.Null(compiler.Compile(Component, "small", new Dictionary<string, string> {
            ["casing"] = "crafting-material.alchemical-reagent" }, policy).Definition);
    }

    [Fact]
    public void MultiStageRecipeDoesNotSilentlyBecomeImmediateProduction()
    {
        var compiler = new NativeConstructManufacturingRecipeCompiler(Catalog());
        var policy = Policy(compiler, "crafting-recipe.construct-component.alchemical-actuator");
        var result = compiler.Compile("construct-component.alchemical-actuator", null,
            new Dictionary<string, string> { ["actuator"] = "construct-material.steel" }, policy);
        Assert.Null(result.Definition);
        Assert.Equal("construct-production-stage-policy-unresolved", result.Issue);
    }

    [Fact]
    public void CanonicalActuatorConsumesOnlyItsOwnIntermediateAndPinsConfiguration()
    {
        var catalog = Catalog();
        var compiler = new NativeConstructManufacturingRecipeCompiler(catalog);
        var policy = Policy(compiler, "crafting-recipe.construct-component.alchemical-actuator")
            with { InstantStagesAuthorized = true };
        const string component = "construct-component.alchemical-actuator";
        const string steel = "construct-material.steel";
        var slots = new Dictionary<string, string> { ["actuator"] = steel };
        var reagent = compiler.ReferenceFor("crafting-material.alchemical-reagent")!;
        var medium = compiler.ReferenceFor("crafting-material.activated-medium")!;
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint,
            "character", 4, Guid.NewGuid(), new(Definition: policy.Recipe), ActivityId: "actuator-activity");
        var context = new NativeCraftingVerifiedContext(request.RulesetId, request.Fingerprint,
            request.CharacterId, request.StateRevision, "verified-fixture",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4,
                    new(request.RulesetId, request.Fingerprint, new Dictionary<string, int>(), []),
                    new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.alchemy"] = new(2, false)
                    }, "verified-actor")
            },
            new Dictionary<string, NativeCraftingHolding> {
                ["reagent"] = new("reagent", reagent, 2),
                ["steel"] = new("steel", compiler.ReferenceFor(steel)!, 3),
                ["external-medium"] = new("external-medium", medium, 1)
            }, new HashSet<Guid>(), [new("crafter", "character")], ActivityId: request.ActivityId);
        var authority = new ExecutionAuthority(new(context, component, null, slots, policy));
        var executor = new NativeConstructManufacturingExecutor(catalog);
        NativeConstructManufacturingExecutionResult Resolve() => executor.Resolve(request, authority);
        void Supply(string key, System.Text.Json.JsonElement value, NativeCraftingInputOrigin origin)
        {
            var pending = Resolve().Plan;
            Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
            Assert.Empty(pending.Resources);
            Assert.Empty(pending.Products);
            var input = Assert.Single(pending.RequiredInputs);
            Assert.Equal("root/" + key, input.Key);
            var current = authority.Authorization.Context;
            authority.Authorization = authority.Authorization with { Context = current with { Inputs = [
                .. (current.Inputs ?? []),
                new("root", key, "proof-" + Guid.NewGuid().ToString("N"), origin, value, input.Binding!.ParticipantRole, input.Binding.CharacterId,
                    input.Binding.ContributionKey, OccurrenceId: input.OccurrenceId,
                    EventId: Guid.NewGuid().ToString("N"), Context: input.Binding.Context)
            ] } };
        }
        void Window(string stage) => Supply("manufacturing-work-window",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingWorkWindow(stage, 0, 0)),
            NativeCraftingInputOrigin.VerifiedEvent);
        void Allocate(params NativeCraftingMaterialAllocation[] materials) =>
            Supply("manufacturing-stage-allocations",
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingStageAllocations(materials, [])),
                NativeCraftingInputOrigin.VerifiedChoice);

        Window("prepare-medium");
        Allocate(new NativeCraftingMaterialAllocation("material-0", "reagent-first", "reagent", 1));
        var first = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, first.Plan.Status);
        Assert.NotNull(first.CompilationId);
        Assert.Empty(first.Plan.Products);
        var next = Assert.IsType<NativeCraftingActivityState>(first.Plan.NextActivity);
        var intermediate = Assert.Single(next.Intermediates);
        Assert.Equal(medium, intermediate.Product.Definition);
        var holdings = context.Holdings.ToDictionary(x => x.Key, x => x.Value);
        holdings["reagent"] = holdings["reagent"] with { AvailableQuantity = 1 };
        authority.Authorization = authority.Authorization with {
            SavedCompilationId = first.CompilationId,
            Context = context with { Activity = next, Holdings = holdings,
                CommittedOperations = new HashSet<Guid> { request.OperationId },
                PriorInputEventUses = first.Plan.InputEventUses }
        };
        request = request with { ActivityRevision = next.Revision, OperationId = Guid.NewGuid() };

        var saved = authority.Authorization;
        authority.Authorization = saved with { MaterialSlots = new Dictionary<string, string> {
            ["actuator"] = "construct-material.wood"
        } };
        Assert.Equal("construct-production-compilation-mismatch", Resolve().Plan.Outcome);
        authority.Authorization = saved;

        Window("assemble");
        var beforeAllocation = authority.Authorization;
        Allocate(new("material-0", "steel-use", "steel", 3, RetainedQuantity: 3),
            new("material-1", "medium-use", "external-medium", 1),
            new("material-2", "reagent-second", "reagent", 1));
        var rejected = Resolve().Plan;
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, rejected.Status);
        Assert.Empty(rejected.Resources);
        Assert.Empty(rejected.Products);
        Assert.Null(rejected.NextActivity);
        authority.Authorization = beforeAllocation;

        Allocate(new("material-0", "steel-use", "steel", 3, RetainedQuantity: 3),
            new("material-1", "medium-use", intermediate.Product.ProductId, 1, ProducerInvocationId: "root"),
            new("material-2", "reagent-second", "reagent", 1));
        var final = Resolve().Plan;
        Assert.Equal(NativeCraftingPlanStatus.Resolved, final.Status);
        Assert.Equal("completed", final.NextActivity!.Lifecycle);
        Assert.Empty(final.NextActivity.Intermediates);
        Assert.Equal(intermediate.Product.ProductId, Assert.Single(final.IntermediateUses!).ProductId);
        Assert.Equal(3L, final.Resources.Single(r => r.HoldingId == "steel").RetainedQuantity);
        Assert.Equal(1L, final.Resources.Single(r => r.HoldingId == "reagent").ConsumedQuantity);
        Assert.Equal(compiler.ReferenceFor(component), Assert.Single(final.Products).Definition);
    }

    private sealed class ExecutionAuthority(NativeConstructManufacturingAuthorization authorization)
        : INativeConstructManufacturingAuthority
    {
        public NativeConstructManufacturingAuthorization Authorization { get; set; } = authorization;
        public NativeConstructManufacturingAuthorization? Load(NativeCraftingRequest request) => Authorization;
    }

    private sealed class Authority(NativeCraftingVerifiedContext context, NativeCraftingRecipe recipe)
        : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context,
            NativeCraftingReference reference) => recipe.Reference == reference ? recipe : null;
    }
}
