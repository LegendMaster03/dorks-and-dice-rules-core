using System.Text.Json;
using RulesCore.Content;
using RulesCore.Mechanics;
using Xunit;

namespace RulesCore.Mechanics.Tests;

public sealed class NativeManufacturingProcedureTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "manufacturing-" + Guid.NewGuid().ToString("N"));
    private readonly NativeCatalogSnapshot _catalog;
    private readonly NativeCraftingRequest _request;
    private readonly Authority _authority;
    private static NativeCraftingReference Ref(string id) => new(id, "fixture", "1");

    public NativeManufacturingProcedureTests()
    {
        var folder = Path.Combine(_directory, "first-party-001");
        Directory.CreateDirectory(Path.Combine(folder, "native"));
        File.WriteAllText(Path.Combine(folder, "manifest.json"),
            """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
        File.WriteAllText(Path.Combine(folder, "native", "competency.json"),
            """[{"id":"competency.smithing","name":"Smithing","kind":"competency","associatedAbilities":["strength"]},{"id":"competency.tinkering","name":"Tinkering","kind":"competency","associatedAbilities":["dexterity"]}]""");
        _catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(_directory, "first-party-001"));
        _request = new(_catalog.RulesetId, _catalog.Fingerprint, "character", 4, Guid.NewGuid(),
            new(Definition: Ref("recipe")));
        _authority = new(new(_request.RulesetId, _request.Fingerprint, "character", 4, "authority",
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = new("character", 4, new(_request.RulesetId, _request.Fingerprint,
                    new Dictionary<string,int>(), []),
                    new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.smithing"] = new(2, false), ["competency.tinkering"] = new(1, false)
                    }, "actor")
            },
            new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 3) },
            new HashSet<Guid>(), [new("crafter", "character")]),
            new(Ref("recipe"), "manufacturing", [], new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
                    new("ore", 2, new(Definitions: [Ref("material")]))
                }),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("finished", Ref("product"), 4, NativeCraftingProductKind.Final)
                })
            }));
    }

    private NativeManufacturingQuirkConfiguration? _quirkConfiguration;
    private IReadOnlyList<NativeCraftingRecipeKnowledgeEvidence>? _knowledge;
    private NativeManufacturingMaterialAuthority? _materialAuthority;

    private NativeCraftingPlan Resolve(NativeCraftingRequest? request = null) =>
        new NativeCraftingFramework(_catalog, _authority,
            [new NativeManufacturingProcedure(_ => _quirkConfiguration, (_, _) => _knowledge, _ => _materialAuthority)])
            .Resolve(request ?? _request);

    private void Select(long quantity = 2, string eventId = "allocation-event",
        NativeCraftingInputOrigin origin = NativeCraftingInputOrigin.VerifiedChoice,
        NativeCraftingRequest? request = null, long retained = 0)
    {
        var pending = Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        var input = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/" + NativeManufacturingProcedure.SelectionKey, input.Key);
        Assert.Empty(pending.Resources);
        Assert.Empty(pending.Products);
        _authority.Context = _authority.Context with { Inputs = [
            new("root", NativeManufacturingProcedure.SelectionKey, "selection-proof", origin,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                    new("ore", "selected-ore", "ore", quantity, RetainedQuantity: retained)
                }), OccurrenceId: input.OccurrenceId, EventId: eventId, Context: input.Binding!.Context)
        ] };
    }

    private void CheckedRecipe(int dc, string mode = "normal", bool allowManual = false,
        bool allowModifier = false, string? ability = null, bool allowOverride = false)
    {
        var first = _authority.Context.Participants["character"];
        _authority.Context = _authority.Context with { Participants =
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = first with { Character = first.Character with {
                    AbilityScores = new Dictionary<string,int> {
                        ["strength"] = 16, ["dexterity"] = 10, ["constitution"] = 10,
                        ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10
                    }
                } }
            } };
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("finished", Ref("product"), 1, NativeCraftingProductKind.Final)
        });
        var checkParameters = new Dictionary<string, JsonElement> {
            ["competency"] = JsonSerializer.SerializeToElement("competency.smithing"),
            ["dc"] = JsonSerializer.SerializeToElement(dc),
            ["rollMode"] = JsonSerializer.SerializeToElement(mode),
            ["allowManual"] = JsonSerializer.SerializeToElement(allowManual),
            ["allowOtherModifier"] = JsonSerializer.SerializeToElement(allowModifier),
            ["allowAbilityOverride"] = JsonSerializer.SerializeToElement(allowOverride)
        };
        if (ability is not null) checkParameters["ability"] = JsonSerializer.SerializeToElement(ability);
        values["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeCheckDefinition[] {
            new("quality", "manufacturing-check", "crafter", new("competency-check", checkParameters))
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        _quirkConfiguration = new(new("manufacturing-quality", "manufacturing", "physical", 3, 3),
            [new(new(Ref("boon"), [Ref("boon-effect")]), NativeCraftingQuirkKind.Boon, 1,
                new HashSet<string> { "physical" }, Repeatable: true),
             new(new(Ref("flaw"), [Ref("flaw-effect")]), NativeCraftingQuirkKind.Flaw, 1,
                new HashSet<string> { "physical" }, Repeatable: true)]);
    }

    private void Supply(NativeCraftingPlan pending, string key, JsonElement value, string eventId,
        NativeCraftingInputOrigin origin = NativeCraftingInputOrigin.VerifiedEvent)
    {
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.Products);
        Assert.Empty(pending.Resources);
        Assert.Empty(pending.InputEventUses!);
        var required = Assert.Single(pending.RequiredInputs);
        Assert.Equal("root/" + key, required.Key);
        var binding = required.Binding!;
        _authority.Context = _authority.Context with { Inputs = [
            .. (_authority.Context.Inputs ?? []),
            new("root", key, "proof-" + eventId, origin, value, binding.ParticipantRole,
                binding.CharacterId, binding.ContributionKey, required.OccurrenceId, eventId, binding.Context)
        ] };
    }

    [Theory]
    [InlineData(7, 3, 0, false)] // +13
    [InlineData(8, 2, 0, false)] // +12
    [InlineData(11, 2, 0, false)] // +9
    [InlineData(12, 1, 0, false)] // +8
    [InlineData(15, 1, 0, false)] // +5
    [InlineData(16, 0, 0, false)] // +4
    [InlineData(20, 0, 0, false)] // 0
    [InlineData(21, 0, 1, false)] // -1
    [InlineData(24, 0, 1, false)] // -4
    [InlineData(25, 0, 2, false)] // -5
    [InlineData(28, 0, 2, false)] // -8
    [InlineData(29, 0, 3, false)] // -9
    [InlineData(32, 0, 3, false)] // -12
    [InlineData(33, 0, 0, true)] // -13
    public void ActualCheckedProductionUsesNativeLevelAndEveryGraduatedBoundary(
        int dc, int boons, int flaws, bool catastrophic)
    {
        CheckedRecipe(dc);
        Select();
        // Native strength +3 and level +2; no separate proficiency.
        Supply(Resolve(), "manufacturing-check",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "check");
        for (var i = 0; i < boons + flaws; i++)
            Supply(Resolve(), "manufacturing-quirk", JsonSerializer.SerializeToElement(1), "quirk-" + i);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        if (catastrophic)
        {
            Assert.Empty(result.Products);
            Assert.Equal("manufacturing-catastrophic-failure", result.Outcome);
        }
        else
        {
            var product = Assert.Single(result.Products);
            Assert.Equal(boons, product.Quirks.Count(q => q.Definition == Ref("boon")));
            Assert.Equal(flaws, product.Quirks.Count(q => q.Definition == Ref("flaw")));
            Assert.All(product.Quirks, q => Assert.Equal("manufacturing", q.OriginKind));
            AssertProductionReceipt(product);
        }
    }

    [Theory]
    [InlineData("advantage", 5, 15)]
    [InlineData("disadvantage", 15, 5)]
    public void NativeRollModesAndIndependentModifierAreApplied(string mode, int first, int second)
    {
        // Advantage selects 15; disadvantage selects 5. Adjust DC so both
        // resolve exactly at zero with separately authorized +2.
        CheckedRecipe(mode == "advantage" ? 22 : 12, mode, allowModifier: true);
        Select();
        Supply(Resolve(), "manufacturing-modifier", JsonSerializer.SerializeToElement(2), "modifier");
        Supply(Resolve(), "manufacturing-check",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(first, second)), "check");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Empty(Assert.Single(result.Products).Quirks);
        Assert.Equal(3, result.InputEventUses!.Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ManualDiceMustBeAuthorizedAndCannotReplaceNativeAbility(bool allowManual, bool overrideAbility)
    {
        CheckedRecipe(20, allowManual: allowManual);
        Select();
        Supply(Resolve(), "manufacturing-check",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15,
                ManualAbilityModifier: overrideAbility ? 3 : null)), "manual-check",
            NativeCraftingInputOrigin.ManualAdjudication);
        var result = Resolve();
        Assert.Equal(allowManual && !overrideAbility ? NativeCraftingPlanStatus.Resolved :
            NativeCraftingPlanStatus.Unresolved, result.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActivityAbilityOverrideRequiresExplicitRecipeAuthorization(bool allowed)
    {
        CheckedRecipe(17, allowOverride: allowed);
        _authority.Context = _authority.Context with { Configuration =
            new Dictionary<string, JsonElement> { ["activity-ability"] = JsonSerializer.SerializeToElement("dexterity") }
        };
        Select();
        var pending = Resolve();
        if (!allowed)
        {
            Assert.Equal(NativeCraftingPlanStatus.Unresolved, pending.Status);
            Assert.Empty(pending.Resources);
            return;
        }
        Supply(pending, "manufacturing-check",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "override-check");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Empty(Assert.Single(result.Products).Quirks);
    }

    [Fact]
    public void MissingQuirkPolicyDoesNotTurnFlawedProductionIntoOrdinarySuccess()
    {
        CheckedRecipe(21);
        _quirkConfiguration = null;
        Select();
        Supply(Resolve(), "manufacturing-check",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "check");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Resources);
        Assert.Empty(result.Products);
    }

    [Theory]
    [InlineData("Common", true)]
    [InlineData("Uncommon", true)]
    [InlineData("Rare", false)]
    [InlineData("Very Rare", false)]
    [InlineData("Legendary", false)]
    [InlineData("Artifact", false)]
    public void RarityOnlyAppliesWhenExplicitlyAuthored(string rarity, bool eligible)
    {
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        parameters["rarity"] = JsonSerializer.SerializeToElement(rarity);
        _authority.Recipe = _authority.Recipe with { Parameters = parameters, Requirements = [
            new("rarity", new("magical-rarity", "competency.smithing", "crafter"))
        ] };
        if (eligible) Select();
        var result = Resolve();
        Assert.Equal(eligible ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Ineligible, result.Status);
    }

    [Fact]
    public void DeclaredRarityCannotBeBypassedByOmittingGate()
    {
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        parameters["rarity"] = JsonSerializer.SerializeToElement("Rare");
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
    }

    [Theory]
    [InlineData("unknown", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("absent", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("stale", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("known", NativeCraftingPlanStatus.Resolved)]
    public void KnowledgeRequiresExactVerifiedRevision(string mode, NativeCraftingPlanStatus expected)
    {
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("knowledge", new("recipe-knowledge", "recipe", "crafter"))
        ] };
        _knowledge = mode switch {
            "unknown" => null,
            "absent" => [],
            "stale" => [new("character", 4, Ref("recipe") with { Revision = "old" }, "known")],
            _ => [new("character", 4, Ref("recipe"), "known")]
        };
        if (mode == "known") Select();
        var result = Resolve();
        Assert.Equal(expected, result.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FacilityAccessRequiresBoundEvidence(bool accessible)
    {
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("facility", new("facility", "forge", "crafter"))
        ] };
        Supply(Resolve(), "manufacturing-qualification", JsonSerializer.SerializeToElement(accessible), "access");
        var result = Resolve();
        if (!accessible)
        {
            Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
            Assert.Empty(result.Resources);
            return;
        }
        Supply(result, NativeManufacturingProcedure.SelectionKey,
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                new("ore", "selected-ore", "ore", 2)
            }), "allocation", NativeCraftingInputOrigin.VerifiedChoice);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, Resolve().Status);
    }

    private void AssertProductionReceipt(NativeCraftingProduct product)
    {
        var receipt = Assert.Single(product.ProductionReceipts!);
        Assert.Equal(_request.OperationId, receipt.OperationId);
        Assert.Equal("root", receipt.InvocationId);
        Assert.Equal("manufacturing", receipt.ProcedureId);
        Assert.Equal(_authority.Recipe.Reference, receipt.Recipe);
        Assert.Equal(product.ProductId, receipt.ProducingProductId);
        Assert.Equal(product.Quirks.Select(q => q.OccurrenceId).Order(StringComparer.Ordinal),
            receipt.GeneratedOccurrenceIds);
        Assert.All(product.Quirks, q => Assert.Equal(receipt.ReceiptId, q.ProducerReceiptId));
        Assert.Null(receipt.Potency);
        Assert.Empty(product.ApplicableAllowanceReceiptIds!);
        var restored = JsonSerializer.Deserialize<NativeCraftingProduct>(JsonSerializer.Serialize(product))!;
        Assert.True(NativeCraftingProvenance.Valid(restored));
        Assert.Equal(receipt.ReceiptId, Assert.Single(restored.ProductionReceipts!).ReceiptId);
    }

    [Fact]
    public void ChecklessBatchUsesExactAllocationAndNoActivityOrQuirk()
    {
        Select();
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        var product = Assert.Single(result.Products);
        Assert.Equal(4L, product.Quantity);
        Assert.Equal(Ref("product"), product.Definition);
        Assert.Empty(product.Quirks);
        AssertProductionReceipt(product);
        Assert.Null(result.NextActivity);
        Assert.Equal(NativeCraftingCompletionKind.Invocation, Assert.Single(result.Invocations).Completion);
        Assert.Equal("allocation-event", Assert.Single(result.InputEventUses!).EventId);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void WrongQuantityHasNoCommittableConsequences(long quantity)
    {
        Select(quantity);
        var result = Resolve();
        Assert.NotEqual(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Empty(result.Resources);
        Assert.Empty(result.Products);
        Assert.Empty(result.InputEventUses!);
    }

    [Fact]
    public void PriorExclusiveEventAndUnverifiedSelectionFailClosed()
    {
        Select(origin: NativeCraftingInputOrigin.ManualAdjudication);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
        _authority.Context = _authority.Context with { Inputs = null };
        Select();
        _authority.Context = _authority.Context with {
            PriorInputEventUses = [new("allocation-event", true)]
        };
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
        Assert.Empty(result.Resources);
    }

    [Fact]
    public void CombinedCompetencyRequirementsUseEffectiveLevels()
    {
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("smith", new("competency", "competency.smithing", "crafter", MinimumRanks: 2)),
            new("tinker", new("competency", "competency.tinkering", "crafter", MinimumRanks: 1))
        ] };
        Select();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, Resolve().Status);
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("smith", new("competency", "competency.smithing", "crafter", MinimumRanks: 3))
        ] };
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
        Assert.Empty(result.Products);
    }

    [Fact]
    public void AlternativeCompetencyChoiceIsExplicit()
    {
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("method", new("competency", "competency.smithing", "crafter", MinimumRanks: 3),
                Alternatives: new Dictionary<string, NativeCraftingRequirementOption> {
                    ["tinker"] = new("competency", "competency.tinkering", "crafter", MinimumRanks: 1)
                })
        ] };
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, Resolve().Status);
        _authority.Context = _authority.Context with {
            QualificationChoices = [new("root", "method", "tinker", "choice-proof")]
        };
        Select();
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("tinker", Assert.Single(result.Invocations).QualificationChoices["method"]);
    }

    [Fact]
    public void MultipleParticipantsAreIndependentlyQualified()
    {
        var first = _authority.Context.Participants["character"];
        var second = first with {
            CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-proof",
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.smithing"] = new(2, false)
            }
        };
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = first, ["helper"] = second
            },
            Roles = [new("crafter", "character"), new("crafter", "helper")]
        };
        _authority.Recipe = _authority.Recipe with { Requirements = [
            new("workers", new("competency", "competency.smithing", "crafter", MinimumRanks: 2,
                Quantifier: NativeCraftingParticipantQuantifier.All, MinimumParticipants: 2))
        ] };
        var request = _request with { ParticipantRevisions = [new("helper", 7)] };
        Select(request: request);
        var result = Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2, Assert.Single(result.RequirementOutcomes!).ParticipantIds.Count);
        _authority.Context = _authority.Context with { Participants =
            new Dictionary<string, NativeCraftingParticipant> {
                ["character"] = first, ["helper"] = second with {
                    Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                        ["competency.smithing"] = new(1, false)
                    }
                }
            } };
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, Resolve(request).Status);
    }

    [Fact]
    public void RealManufacturingChildReturnsProvisionalIntermediateToParent()
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("finished", Ref("product"), 4, NativeCraftingProductKind.Intermediate)
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        _authority.ParentRecipe = new(Ref("parent"), "forging", [], new Dictionary<string, JsonElement>());
        var request = _request with { Selection = new(Definition: Ref("parent")) };
        var framework = new NativeCraftingFramework(_catalog, _authority,
            [new NativeManufacturingProcedure(), new ParentProcedure()]);
        var pending = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        Assert.Empty(pending.Products);
        Assert.Empty(pending.Resources);
        var input = Assert.Single(pending.RequiredInputs);
        _authority.Context = _authority.Context with { Inputs = [
            new("physical", NativeManufacturingProcedure.SelectionKey, "selection-proof",
                NativeCraftingInputOrigin.VerifiedChoice,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                    new("ore", "selected-ore", "ore", 2)
                }), OccurrenceId: input.OccurrenceId, EventId: "child-event", Context: input.Binding!.Context)
        ] };
        var result = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        Assert.Equal("parent-award", Assert.Single(result.Products).ProductId);
        Assert.Equal(4L, Assert.Single(result.Products).Quantity);
        Assert.Single(result.PublishedIntermediates!);
        Assert.Null(result.NextActivity);
    }

    [Fact]
    public void UnsupportedAuthoredMechanicAndActivityDoNotFallBackToCheckless()
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["checks"] = JsonSerializer.SerializeToElement(new[] { "unsupported" });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
        values.Remove("checks");
        _authority.Context = _authority.Context with { ActivityId = "activity" };
        var result = Resolve(_request with { ActivityId = "activity" });
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
        Assert.Empty(result.Resources);
    }

    private static readonly NativeCraftingReference Inherent = Ref("property.inherent");
    private void MaterialPropertyRecipe(bool transfer, bool applicableQualification = true)
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        var selector = new NativeCraftingMaterialSelector(Definitions: [Ref("material")],
            PropertyRequirements: [new(Inherent, NativeCraftingMaterialPropertyOrigin.Ordinary,
                applicableQualification ? NativeCraftingMaterialPropertyQualification.Applicable :
                    NativeCraftingMaterialPropertyQualification.Recorded)]);
        values["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
            new("ore", 1, selector)
        });
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("finished", Ref("product"), 1, NativeCraftingProductKind.Final)
        });
        if (transfer)
            values["ordinary-transfers"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingOrdinaryTransferRule[] {
                new("ore", "source-property", Inherent, "finished", "inherited-property")
            });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        _authority.Context = _authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 1) },
            ExistingItems = [new("ore", 1, new("ore", Ref("material"), 1, NativeCraftingProductKind.Final,
                [new("source-property", Inherent, "origin-occurrence", JsonSerializer.SerializeToElement(7))], []))]
        };
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public void ActualManufacturingSeparatesApplicabilityTransferPermissionAndDestinationEligibility(
        bool applicable, bool authorized, bool eligible)
    {
        MaterialPropertyRecipe(true);
        _materialAuthority = new(Applicable: (_, _, _) => applicable,
            AuthorizeOrdinaryTransfer: (_, _, _) => authorized,
            DestinationEligible: (_, _) => eligible);
        Select(1);
        var result = Resolve();
        if (!applicable || !authorized || !eligible)
        {
            Assert.NotEqual(NativeCraftingPlanStatus.Resolved, result.Status);
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            return;
        }
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        var property = Assert.Single(Assert.Single(result.Products).Properties);
        Assert.Equal("inherited-property", property.PropertyId);
        Assert.Equal(Inherent, property.Definition);
        Assert.Equal("origin-occurrence", property.SourceOccurrenceId);
        Assert.Equal(7, property.Value!.Value.GetInt32());
        Assert.Empty(Assert.Single(result.Products).Quirks);
        Assert.Equal(1L, Assert.Single(result.Resources).ConsumedQuantity);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void ActualManufacturingRequiresSeparateAuthorizationForBatchDerivation(
        bool deriveAttribute, bool authorized, bool expected)
    {
        MaterialPropertyRecipe(true);
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
            new("ore", 2, new(Definitions: [Ref("material")]))
        });
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("finished", Ref("product"), 3, NativeCraftingProductKind.Final)
        });
        values["ordinary-transfers"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingOrdinaryTransferRule[] {
            new("ore", "source-property", Inherent, "finished", "inherited-property", DeriveAttribute: deriveAttribute)
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        var old = Assert.Single(_authority.Context.ExistingItems!);
        _authority.Context = _authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", Ref("material"), 4) },
            ExistingItems = [old with { Product = old.Product with { Quantity = 4 } }]
        };
        _materialAuthority = new(Applicable: (_, _, _) => true,
            AuthorizeOrdinaryTransfer: (_, _, _) => true,
            AuthorizeOrdinaryDerivation: (material, _, output) => authorized &&
                material.Allocation.Quantity == 2 && output.Quantity == 3,
            DestinationEligible: (_, _) => true);
        if (deriveAttribute) Select(2);
        var result = Resolve();
        Assert.Equal(expected, result.Status == NativeCraftingPlanStatus.Resolved);
        if (!expected)
        {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            return;
        }
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        var batch = Assert.Single(result.Products);
        Assert.Equal(3L, batch.Quantity);
        var property = Assert.Single(batch.Properties);
        Assert.Equal("origin-occurrence", property.SourceOccurrenceId);
        Assert.Equal(7, property.Value!.Value.GetInt32());
        Assert.Empty(batch.Quirks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecordedPropertyQualificationDoesNotAuthorizeImplicitLoss(bool authorizeLoss)
    {
        MaterialPropertyRecipe(false, applicableQualification: false);
        _materialAuthority = new(AuthorizeOrdinaryLoss: (_, _) => authorizeLoss);
        Select(1);
        var result = Resolve();
        Assert.Equal(authorizeLoss ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved, result.Status);
        if (authorizeLoss) Assert.Empty(Assert.Single(result.Products).Properties);
        else Assert.Empty(result.Resources);
    }

    [Theory]
    [InlineData("missing", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("manual", NativeCraftingPlanStatus.Unresolved)]
    [InlineData("wrong", NativeCraftingPlanStatus.Ineligible)]
    [InlineData("verified", NativeCraftingPlanStatus.Resolved)]
    public void HarvestIdentityAloneDoesNotProveOccurrenceProvenance(string mode, NativeCraftingPlanStatus expected)
    {
        var material = Ref("item.harvest-component.bone");
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
            new("ore", 1, new(Definitions: [material], Categories: ["harvest-component"], ProvenanceIds: ["specific-creature"]))
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        _authority.Context = _authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["ore"] = new("ore", material, 1) }
        };
        if (mode != "missing")
            _materialAuthority = new(Facts: a => new(a.MaterialId, a.ProducerInvocationId, material, "material-proof",
                ["harvest-component"], mode switch {
                    "manual" => null, "wrong" => ["different-creature"], _ => ["specific-creature"]
                }));
        Select(1);
        var result = Resolve();
        Assert.Equal(expected, result.Status);
        if (mode != "verified") Assert.Empty(result.Resources);
    }

    [Fact]
    public void RetainedCompositionAndCapturedDynamicCreatorValuesUseExistingProperties()
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
            new("ore", 2, new(Definitions: [Ref("material")]), RetainedQuantity: 1)
        });
        var creatorParameters = new Dictionary<string, JsonElement> {
            ["competency"] = JsonSerializer.SerializeToElement("competency.smithing")
        };
        var dynamic = new NativeCraftingRecipePropertyDefinition("dynamic-level", Ref("property.dynamic"),
            new("creator-competency-level", creatorParameters), Dynamic: true);
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("finished", Ref("product"), 1, NativeCraftingProductKind.Final, [
                new("composition", Ref("property.composition"), new("retained-composition",
                    new Dictionary<string, JsonElement> { ["requirements"] = JsonSerializer.SerializeToElement(new[] { "ore" }) })),
                new("captured-level", Ref("property.captured"), new("creator-competency-level", creatorParameters)),
                dynamic
            ])
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        Select(2, retained: 1);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        var debit = Assert.Single(result.Resources);
        Assert.Equal(2L, debit.ConsumedQuantity);
        Assert.Equal(1L, debit.RetainedQuantity);
        var product = Assert.Single(result.Products);
        var composition = product.Properties.Single(p => p.PropertyId == "composition");
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingRetainedMaterial[]>(
            composition.Value!.Value, out var entries));
        var retained = Assert.Single(entries!);
        Assert.Equal(debit.UseId, retained.UseId);
        Assert.Equal("ore", retained.MaterialId);
        Assert.Equal(1L, retained.Quantity);
        Assert.Equal(Ref("material"), retained.Definition);
        Assert.Null(retained.FactsEvidenceId);
        Assert.Equal(2, product.Properties.Single(p => p.PropertyId == "captured-level").Value!.Value.GetInt32());
        var dynamicProperty = product.Properties.Single(p => p.PropertyId == dynamic.Id);
        var actor = _authority.Context.Participants["character"];
        Assert.Equal(2, NativeManufacturingProductDerivations.ResolveDynamicCreatorProperty(
            _catalog, dynamicProperty, dynamic, Ref("recipe"), actor)!.Value.GetInt32());
        var advanced = actor with { StateRevision = actor.StateRevision + 1,
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> { ["competency.smithing"] = new(4, false) } };
        Assert.Equal(4, NativeManufacturingProductDerivations.ResolveDynamicCreatorProperty(
            _catalog, dynamicProperty, dynamic, Ref("recipe"), advanced)!.Value.GetInt32());
        Assert.Null(NativeManufacturingProductDerivations.ResolveDynamicCreatorProperty(
            _catalog, dynamicProperty, dynamic, Ref("recipe"), advanced with { CharacterId = "impostor" }));
    }

    [Fact]
    public void UnassignedRetainedQuantityIsNotSilentlyLost()
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
            new("ore", 2, new(Definitions: [Ref("material")]), RetainedQuantity: 1)
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    [Fact]
    public void OutcomeDerivedPropertyUsesActualCheckMargin()
    {
        CheckedRecipe(20);
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("finished", Ref("product"), 1, NativeCraftingProductKind.Final, [
                new("margin", Ref("property.margin"), new("outcome-margin"))
            ])
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        Select();
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "check");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(0L, Assert.Single(Assert.Single(result.Products).Properties).Value!.Value.GetInt64());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CheckedInheritedPropertyIsRevalidatedAgainstGeneratedQuality(bool remainsEligible)
    {
        CheckedRecipe(15); // one boon
        MaterialPropertyRecipe(true);
        _materialAuthority = new(Applicable: (_, _, _) => true,
            AuthorizeOrdinaryTransfer: (_, _, _) => true,
            DestinationEligible: (_, destination) => remainsEligible || destination.Quirks.Count == 0);
        Select(1);
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "check");
        Supply(Resolve(), "manufacturing-quirk", JsonSerializer.SerializeToElement(1), "boon");
        var result = Resolve();
        Assert.Equal(remainsEligible ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved, result.Status);
        if (remainsEligible)
        {
            var product = Assert.Single(result.Products);
            Assert.Single(product.Quirks);
            Assert.Contains(product.Properties, p => p.PropertyId == "inherited-property" && p.SourceOccurrenceId == "origin-occurrence");
        }
        else
        {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            Assert.Empty(result.InputEventUses!);
        }
    }

    [Theory]
    [InlineData(3, NativeCraftingPlanStatus.Resolved)]
    [InlineData(1, NativeCraftingPlanStatus.Ineligible)]
    public void ImmediateAbstractCostUsesExactVerifiedPoolWithoutAnActivity(int available, NativeCraftingPlanStatus expected)
    {
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["pools"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipePoolRequirement[] {
            new("cost", "crafter", "copper", 2)
        });
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        _authority.Context = _authority.Context with { ResourcePools = [
            new("character", new("copper", 10, available, "none"), "copper-proof")
        ] };
        Select();
        Supply(Resolve(), NativeManufacturingProcedure.PoolSelectionKey,
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipePoolAllocation[] {
                new("cost", "debit", "character", 2)
            }), "pool-event", NativeCraftingInputOrigin.VerifiedChoice);
        var result = Resolve();
        Assert.Equal(expected, result.Status);
        Assert.Null(result.NextActivity);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(2, Assert.Single(result.PoolChanges!).Spend.Amount);
            Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
            Assert.Equal(4L, Assert.Single(result.Products).Quantity);
        }
        else
        {
            Assert.Empty(result.Products);
            Assert.Empty(result.Resources);
            Assert.Empty(result.PoolChanges!);
        }
    }

    private NativeCraftingProduct ReworkRecipe(int dc, bool destroy)
    {
        CheckedRecipe(dc);
        var targetDefinition = Ref("product");
        var old = new NativeCraftingQuirkOccurrence("old-physical", Ref("boon"), "manufacturing", "first-production",
            [new("old-effect", Ref("boon-effect"), "old-physical")]);
        var magical = new NativeCraftingQuirkOccurrence("enchantment", Ref("enchant"), "enchanting", "enchant-attempt",
            [new("magic-effect", Ref("magic-effect"), "enchantment")]);
        var inherent = new NativeCraftingProperty("material", Ref("inherent-material"), "material-source",
            JsonSerializer.SerializeToElement(3));
        var product = new NativeCraftingProduct("existing-item", targetDefinition, 1, NativeCraftingProductKind.Final,
            [inherent, .. old.Properties, .. magical.Properties], [old, magical]);
        _quirkConfiguration = _quirkConfiguration! with { Rules = [
            .. _quirkConfiguration.Rules,
            new(new(Ref("enchant"), [Ref("magic-effect")]), NativeCraftingQuirkKind.Boon, 1,
                new HashSet<string> { "magical" })
        ] };
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        parameters.Remove("products");
        parameters["rework"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingReworkDefinition(
            targetDefinition, [Ref("boon"), Ref("flaw")], destroy));
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
        var holdings = _authority.Context.Holdings.ToDictionary(p => p.Key, p => p.Value);
        holdings["target"] = new("target", targetDefinition, 1);
        _authority.Context = _authority.Context with { Holdings = holdings, ExistingItems = [new("target", 7, product)] };
        return product;
    }

    private void SelectRework(long revision)
    {
        Select();
        Supply(Resolve(), "manufacturing-rework-target",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingReworkSelection("target", revision)),
            "target-event", NativeCraftingInputOrigin.VerifiedChoice);
    }

    [Fact]
    public void ActualReworkingMayWorsenQualityWithoutAccumulatingOrReplacingEnchantments()
    {
        var original = ReworkRecipe(21, false);
        SelectRework(7);
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "check");
        Supply(Resolve(), "manufacturing-quirk", JsonSerializer.SerializeToElement(1), "flaw");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Empty(result.Products);
        var change = Assert.Single(result.ItemChanges!);
        Assert.Equal(7, change.ExpectedRevision);
        Assert.Equal("target", change.HoldingId);
        Assert.Equal(original.ProductId, change.Result.ProductId);
        Assert.DoesNotContain(change.Result.Quirks, q => q.OccurrenceId == "old-physical");
        Assert.DoesNotContain(change.Result.Properties, p => p.SourceOccurrenceId == "old-physical");
        Assert.Contains(change.Result.Quirks, q => q.OccurrenceId == "enchantment" && q.OriginKind == "enchanting");
        Assert.Contains(change.Result.Properties, p => p.PropertyId == "material" && p.SourceOccurrenceId == "material-source");
        Assert.Contains(change.Result.Properties, p => p.PropertyId == "magic-effect" && p.SourceOccurrenceId == "enchantment");
        Assert.Equal(Ref("flaw"), Assert.Single(change.Result.Quirks.Where(q => q.OriginKind == "manufacturing")).Definition);
        Assert.Equal("ore", Assert.Single(result.Resources).HoldingId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReworkingCatastropheDestroysTargetOnlyWhenAuthored(bool destroy)
    {
        ReworkRecipe(33, destroy);
        SelectRework(7);
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "check");
        var result = Resolve();
        Assert.Equal(destroy ? NativeCraftingPlanStatus.Resolved : NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Products);
        Assert.Empty(result.ItemChanges!);
        if (destroy) Assert.Contains(result.Resources, r => r.HoldingId == "target" && r.ConsumedQuantity == 1);
        else Assert.Empty(result.Resources);
    }

    [Fact]
    public void ReworkingRejectsStaleRevisionBeforeCheck()
    {
        ReworkRecipe(21, false);
        SelectRework(6);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, result.Status);
        Assert.Empty(result.Resources);
        Assert.Empty(result.ItemChanges!);
    }

    private void RelicRecipe(bool consume, bool magical = false, string provenance = "site-a")
    {
        var fragment = Ref(magical ? "magic-fragment" : "relic-fragment");
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        values["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
            new("fragments", 2, new(Definitions: [fragment], ProvenanceIds: ["site-a"]))
        });
        values["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("restored", Ref("relic"), 1, NativeCraftingProductKind.Final)
        });
        values["relic"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingRelicDefinition(
            "site-a", magical, 2, [fragment], "method", "knowledge", "facility", ConsumeFragmentsOnFailure: consume));
        if (magical) values["rarity"] = JsonSerializer.SerializeToElement("Uncommon");
        var gates = new List<NativeCraftingRequirement> {
            new("method", new("competency", "competency.smithing", "crafter", MinimumRanks: 1)),
            new("knowledge", new("recipe-knowledge", "recipe", "crafter")),
            new("facility", new("facility", "workshop", "crafter"))
        };
        if (magical) gates.Add(new("rarity", new("magical-rarity", "competency.smithing", "crafter")));
        _authority.Recipe = _authority.Recipe with { Parameters = values, Requirements = gates };
        _authority.Context = _authority.Context with {
            Holdings = new Dictionary<string, NativeCraftingHolding> { ["fragment"] = new("fragment", fragment, 3) }
        };
        _knowledge = [new("character", 4, Ref("recipe"), "knowledge-proof")];
        _materialAuthority = new(Facts: a => new(a.MaterialId, a.ProducerInvocationId, fragment, "provenance-proof",
            ProvenanceIds: [provenance]));
        Supply(Resolve(), "manufacturing-qualification", JsonSerializer.SerializeToElement(true), "workshop-access");
        Supply(Resolve(), NativeManufacturingProcedure.SelectionKey,
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                new("fragments", "allocation", "fragment", 2)
            }), "fragments-selected", NativeCraftingInputOrigin.VerifiedChoice);
    }

    [Theory]
    [InlineData(false, 0, 14, false)]
    [InlineData(false, 0, 14, true)]
    [InlineData(true, 1, 15, false)]
    public void OrdinaryRelicUsesVerifiedHistoryAndAuthoredFailureDisposition(
        bool previouslyFailed, int additional, int check, bool consume)
    {
        RelicRecipe(consume);
        Supply(Resolve(), "manufacturing-relic-history",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingRelicHistory(previouslyFailed, additional)),
            "history-proof");
        Supply(Resolve(), "manufacturing-relic-history-check", JsonSerializer.SerializeToElement(check), "history-check");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        if (check >= 15)
        {
            Assert.Equal(Ref("relic"), Assert.Single(result.Products).Definition);
            Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
            Assert.Empty(Assert.Single(result.Products).Quirks);
        }
        else
        {
            Assert.Equal("manufacturing-relic-history-failed", result.Outcome);
            Assert.Empty(result.Products);
            if (consume) Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
            else Assert.Empty(result.Resources);
            Assert.Contains(result.InputEventUses!, e => e.EventId == "history-check");
        }
    }

    [Fact]
    public void FailedRelicAttemptCannotRetryWithOnlyOldFragments()
    {
        RelicRecipe(false);
        Supply(Resolve(), "manufacturing-relic-history",
            NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingRelicHistory(true, 0)), "history-proof");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
        Assert.Empty(result.RequiredInputs);
        Assert.Empty(result.Resources);
        Assert.Empty(result.Products);
    }

    [Fact]
    public void WrongRelicOriginCannotQualifyEvenWhenDefinitionMatches()
    {
        RelicRecipe(false, provenance: "other-site");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, result.Status);
        Assert.Empty(result.Products);
        Assert.Empty(result.Resources);
    }

    [Fact]
    public void MagicalRelicUsesExplicitRarityAndMatchingFragmentsWithoutHistoryRoll()
    {
        RelicRecipe(false, magical: true);
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(Ref("relic"), Assert.Single(result.Products).Definition);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        Assert.DoesNotContain(result.ConsumedInputs!, i => i.Key == "manufacturing-relic-history-check");
    }

    private void CheckedBatch(bool explicitMapping, bool sameOutput = false)
    {
        CheckedRecipe(15);
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(parameters["checks"], out var checks));
        var first = Assert.Single(checks!);
        parameters["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeCheckDefinition[] {
            first with { Id = "first" }, first with { Id = "second" }
        });
        parameters["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
            new("one", Ref("product"), 1, NativeCraftingProductKind.Final),
            new("two", Ref("product"), 1, NativeCraftingProductKind.Final)
        });
        if (explicitMapping)
            parameters["check-destinations"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingCheckDestination[] {
                new("first", "one"), new("second", sameOutput ? "one" : "two")
            });
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExplicitMappedChecksProduceDistinctOccurrencesWithoutDuplicatingMaterialCosts(bool sameOutput)
    {
        CheckedBatch(true, sameOutput);
        Select();
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "first-check");
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "second-check");
        Supply(Resolve(), "manufacturing-quirk", JsonSerializer.SerializeToElement(1), "first-quality");
        Supply(Resolve(), "manufacturing-quirk", JsonSerializer.SerializeToElement(1), "second-quality");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
        Assert.Equal(2, result.Products.Count);
        Assert.All(result.Products, p => Assert.Equal(1L, p.Quantity));
        Assert.Equal(2, result.Products.Select(p => p.ProductId).Distinct().Count());
        Assert.Equal(2, result.Products.SelectMany(p => p.Quirks).Select(q => q.OccurrenceId).Distinct().Count());
        Assert.Equal(sameOutput ? 2 : 1, result.Products[0].Quirks.Count);
        Assert.Equal(sameOutput ? 0 : 1, result.Products[1].Quirks.Count);
    }

    [Fact]
    public void CheckedBatchCannotInferDestinationMapping()
    {
        CheckedBatch(false);
        Assert.Equal(NativeCraftingPlanStatus.Unresolved, Resolve().Status);
    }

    [Fact]
    public void CatastropheAbortsWholeExplicitCheckedBatch()
    {
        CheckedBatch(true);
        Select();
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "first-check");
        // DC 15, native modifier +5: a natural 1 has margin -9,
        // so author a higher DC for the second check before binding evidence.
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(parameters["checks"], out var checks));
        var second = checks![1];
        var mechanics = second.Mechanic.Parameters!.ToDictionary(p => p.Key, p => p.Value);
        mechanics["dc"] = JsonSerializer.SerializeToElement(33);
        checks[1] = second with { Mechanic = second.Mechanic with { Parameters = mechanics } };
        parameters["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(checks);
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
        Supply(Resolve(), "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "second-check");
        var result = Resolve();
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("manufacturing-catastrophic-failure", result.Outcome);
        Assert.Empty(result.Products);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
    }

    [Theory]
    [InlineData(2, NativeCraftingPlanStatus.Resolved)]
    [InlineData(1, NativeCraftingPlanStatus.Ineligible)]
    public void MappedCollaborativeChecksUseSeparateVerifiedPerformersAndQualifications(int helperLevel, NativeCraftingPlanStatus expected)
    {
        CheckedBatch(true);
        var values = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(values["checks"], out var checks));
        values["checks"] = NativeCraftingRecipeDefinitionCodec.Encode(checks!.Select(c => {
            var parameters = c.Mechanic.Parameters!.ToDictionary(p => p.Key, p => p.Value);
            parameters["allowPerformerChoice"] = JsonSerializer.SerializeToElement(true);
            parameters["minimumLevel"] = JsonSerializer.SerializeToElement(2);
            return c with { Mechanic = c.Mechanic with { Parameters = parameters } };
        }).ToArray());
        _authority.Recipe = _authority.Recipe with { Parameters = values };
        var first = _authority.Context.Participants["character"];
        var second = first with {
            CharacterId = "helper", StateRevision = 7, EvidenceId = "helper-proof",
            Character = first.Character with { AbilityScores = new Dictionary<string,int> {
                ["strength"] = 10, ["dexterity"] = 10, ["constitution"] = 10,
                ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 10
            } },
            Competencies = new Dictionary<string, NativeCompetencyTrainingState> {
                ["competency.smithing"] = new(helperLevel, false)
            }
        };
        _authority.Context = _authority.Context with {
            Participants = new Dictionary<string, NativeCraftingParticipant> { ["character"] = first, ["helper"] = second },
            Roles = [new("crafter", "character"), new("crafter", "helper")]
        };
        var request = _request with { ParticipantRevisions = [new("helper", 7)] };
        Select(request: request);
        Supply(Resolve(request), "manufacturing-performer", JsonSerializer.SerializeToElement("character"), "first-performer", NativeCraftingInputOrigin.VerifiedChoice);
        var firstCheck = Resolve(request);
        Assert.Equal("character", Assert.Single(firstCheck.RequiredInputs).Binding!.CharacterId);
        Supply(firstCheck, "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "first-check");
        Supply(Resolve(request), "manufacturing-performer", JsonSerializer.SerializeToElement("helper"), "second-performer", NativeCraftingInputOrigin.VerifiedChoice);
        var secondCheck = Resolve(request);
        if (expected == NativeCraftingPlanStatus.Ineligible)
        {
            Assert.Equal(expected, secondCheck.Status);
            Assert.Empty(secondCheck.Products);
            Assert.Empty(secondCheck.Resources);
            return;
        }
        Assert.Equal("helper", Assert.Single(secondCheck.RequiredInputs).Binding!.CharacterId);
        Supply(secondCheck, "manufacturing-check", NativeCraftingRecipeDefinitionCodec.Encode(new NativeManufacturingDice(15)), "second-check");
        Supply(Resolve(request), "manufacturing-quirk", JsonSerializer.SerializeToElement(1), "first-quality");
        var result = Resolve(request);
        Assert.Equal(expected, result.Status);
        Assert.Single(result.Products[0].Quirks);
        Assert.Empty(result.Products[1].Quirks);
        Assert.Equal(2L, Assert.Single(result.Resources).ConsumedQuantity);
    }

    [Fact]
    public void CanonicalInventoryDefinitionsSurviveActualManufacturingAndProjection()
    {
        NativeCatalogSnapshot? catalog = null;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var root = Path.Combine(folder.FullName, "data", "rulesets");
            if (File.Exists(Path.Combine(root, "first-party-001", "native", "items", "mundane-equipment.json")))
            {
                catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
                break;
            }
        }
        Assert.NotNull(catalog);
        NativeCraftingReference Canonical(string id)
        {
            Assert.True(catalog.TryGetById(id, out var entity));
            return new(id, entity!.RulesetId, catalog.Fingerprint);
        }
        var iron = Canonical("item.iron");
        var spike = Canonical("item.iron-spike");
        var tools = Canonical("baseitem.smith-s-tools");
        var constructIron = Canonical("construct-material.iron");
        var activated = Canonical("crafting-material.activated-medium");
        var harvested = Canonical("item.harvest-component.bone");
        // Synthetic compatibility recipe, not an approved production quantity.
        var recipe = new NativeCraftingRecipe(new("fixture.spike", catalog.RulesetId, catalog.Fingerprint),
            "manufacturing", [], new Dictionary<string, JsonElement> {
                ["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
                    new("iron", 1, new(Definitions: [iron])),
                    new("tools", 1, new(Definitions: [tools]), Reusable: true)
                }),
                ["products"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingRecipeProductDefinition[] {
                    new("spikes", spike, 2, NativeCraftingProductKind.Final)
                })
            });
        var request = new NativeCraftingRequest(catalog.RulesetId, catalog.Fingerprint, "character", 4, Guid.NewGuid(),
            new(Definition: recipe.Reference));
        var actor = new NativeCraftingParticipant("character", 4,
            new(catalog.RulesetId, catalog.Fingerprint, new Dictionary<string,int>(), []),
            new Dictionary<string, NativeCompetencyTrainingState>(), "actor");
        var authority = new Authority(new(catalog.RulesetId, catalog.Fingerprint, "character", 4, "authority",
            new Dictionary<string, NativeCraftingParticipant> { ["character"] = actor },
            new Dictionary<string, NativeCraftingHolding> {
                ["iron"] = new("iron", iron, 1), ["tools"] = new("tools", tools, 1),
                ["construct-iron"] = new("construct-iron", constructIron, 1)
            }, new HashSet<Guid>(), [new("crafter", "character")]), recipe);
        var framework = new NativeCraftingFramework(catalog, authority, [new NativeManufacturingProcedure()]);
        var pending = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.NeedsInput, pending.Status);
        var required = Assert.Single(pending.RequiredInputs);
        authority.Context = authority.Context with { Inputs = [
            new("root", NativeManufacturingProcedure.SelectionKey, "allocation-proof", NativeCraftingInputOrigin.VerifiedChoice,
                NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                    new("iron", "iron-use", "iron", 1), new("tools", "tool-use", "tools", 1)
                }), OccurrenceId: required.OccurrenceId, EventId: "allocation", Context: required.Binding!.Context)
        ] };
        var result = framework.Resolve(request);
        Assert.Equal(NativeCraftingPlanStatus.Resolved, result.Status);
        Assert.Equal("iron", Assert.Single(result.Resources).HoldingId);
        var product = Assert.Single(result.Products);
        Assert.Equal(spike, product.Definition);
        Assert.Equal(2L, product.Quantity);
        var inventory = NativeInventoryResolver.Project(catalog, [
            new(product.ProductId, product.Definition.DefinitionId, (int)product.Quantity, true, false, false),
            new("tools", tools.DefinitionId, 1, true, false, false)
        ]);
        Assert.Equal(9m, inventory.CarriedWeightPounds);
        Assert.Equal("gear", inventory.Items[0].InventoryCategory);
        var materials = NativeInventoryResolver.Project(catalog, [
            new("construct", constructIron.DefinitionId, 1, true, false, false),
            new("activated", activated.DefinitionId, 1, true, false, false),
            new("harvested", harvested.DefinitionId, 1, true, false, false)
        ]);
        Assert.Null(materials.CarriedWeightPounds);
        Assert.Equal("material", materials.Items[0].InventoryCategory);
        Assert.Equal("material", materials.Items[1].InventoryCategory);
        Assert.Equal("harvest-component", materials.Items[2].InventoryCategory);
        Assert.All(materials.Items, item => Assert.Null(item.UnitWeightPounds));
        // A Construct recipe unit is not the ordinary one-pound iron item.
        authority.Context = authority.Context with { Inputs = [
            authority.Context.Inputs![0] with { Value = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialAllocation[] {
                new("iron", "iron-use", "construct-iron", 1), new("tools", "tool-use", "tools", 1)
            }) }
        ] };
        Assert.Equal(NativeCraftingPlanStatus.Ineligible, framework.Resolve(request).Status);
    }

    [Fact]
    public void ParentFacingAssociatedAbilityUsesSameAuthoredSelectionPolicy()
    {
        CheckedRecipe(20);
        Assert.True(NativeCraftingRecipeDefinitionCodec.TryRead<NativeCraftingRecipeCheckDefinition[]>(
            _authority.Recipe.Parameters["checks"], out var checks));
        var check = Assert.Single(checks!);
        Assert.Equal("strength", NativeManufacturingProcedure.ResolveAssociatedAbility(_catalog, check));
        Assert.Null(NativeManufacturingProcedure.ResolveAssociatedAbility(_catalog, check, "dexterity"));
        var values = check.Mechanic.Parameters!.ToDictionary(p => p.Key, p => p.Value);
        values["allowAbilityOverride"] = JsonSerializer.SerializeToElement(true);
        var authorized = check with { Mechanic = check.Mechanic with { Parameters = values } };
        Assert.Equal("dexterity", NativeManufacturingProcedure.ResolveAssociatedAbility(_catalog, authorized, "dexterity"));
        Assert.Null(NativeManufacturingProcedure.ResolveAssociatedAbility(_catalog, authorized, "invalid"));
    }

    [Theory]
    [InlineData("alternate", false, NativeCraftingPlanStatus.Resolved)]
    [InlineData("default", false, NativeCraftingPlanStatus.Ineligible)]
    [InlineData("alternate", true, NativeCraftingPlanStatus.Unresolved)]
    public void ExplicitAlternativeMaterialsAndDuplicateUseIdsAreConserved(string option, bool duplicate,
        NativeCraftingPlanStatus expected)
    {
        var parameters = _authority.Recipe.Parameters.ToDictionary(p => p.Key, p => p.Value);
        var alternative = Ref("alternative-material");
        parameters["materials"] = NativeCraftingRecipeDefinitionCodec.Encode(new NativeCraftingMaterialRequirement[] {
            new("ore", 2, new(Definitions: [Ref("material")]), Alternatives:
                new Dictionary<string, NativeCraftingMaterialSelector> { ["alternate"] = new(Definitions: [alternative]) })
        });
        _authority.Recipe = _authority.Recipe with { Parameters = parameters };
        var holdings = _authority.Context.Holdings.ToDictionary(p => p.Key, p => p.Value);
        holdings["alternative"] = new("alternative", alternative, 2);
        _authority.Context = _authority.Context with { Holdings = holdings };
        var allocations = new NativeCraftingMaterialAllocation[] {
            new("ore", "first", "alternative", 1, OptionId: option),
            new("ore", duplicate ? "first" : "second", "alternative", 1, OptionId: option)
        };
        Supply(Resolve(), NativeManufacturingProcedure.SelectionKey,
            NativeCraftingRecipeDefinitionCodec.Encode(allocations), "alternative-selection",
            NativeCraftingInputOrigin.VerifiedChoice);
        var result = Resolve();
        Assert.Equal(expected, result.Status);
        if (expected == NativeCraftingPlanStatus.Resolved)
        {
            Assert.Equal(2L, result.Resources.Sum(r => r.ConsumedQuantity));
            Assert.All(result.Resources, r => Assert.Equal("alternative", r.HoldingId));
            Assert.Equal(2, result.Resources.Select(r => r.UseId).Distinct().Count());
            Assert.Equal(4L, Assert.Single(result.Products).Quantity);
        }
        else
        {
            Assert.Empty(result.Resources);
            Assert.Empty(result.Products);
            Assert.Empty(result.InputEventUses!);
        }
    }

    public void Dispose() => Directory.Delete(_directory, true);

    private sealed class ParentProcedure : INativeCraftingProcedure
    {
        public NativeCraftingProcedureDescriptor Descriptor { get; } = new("forging", NativeCraftingSubsystem.Manufacturing,
            new HashSet<NativeCraftingExecutionKind> { NativeCraftingExecutionKind.Immediate },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "crafter" },
            new HashSet<string>(), new HashSet<string>(), new HashSet<string> { "manufacturing" }, []);
        public NativeCraftingExecutionKind? DetermineExecution(NativeCraftingScope scope) => NativeCraftingExecutionKind.Immediate;
        public IReadOnlyList<NativeCraftingRequirementCheckpoint>? PlanRequirements(NativeCraftingScope scope) => [];
        public NativeCraftingRequirementDecision EvaluateRequirement(NativeCraftingScope scope,
            NativeCraftingRequirementOption requirement, IReadOnlyList<NativeCraftingParticipant> participants,
            NativeCraftingRequirementOccurrenceContext occurrence) => new(null);
        public NativeCraftingStep Resolve(NativeCraftingScope scope)
        {
            var child = scope.Invoke(new("physical", new(Definition: Ref("recipe"))));
            if (child.Status != NativeCraftingPlanStatus.Resolved) return child;
            var product = Assert.Single(child.Products);
            Assert.Equal(NativeCraftingProductKind.Intermediate, product.Kind);
            return new(NativeCraftingPlanStatus.Resolved, "completed", [], [], [],
                Completion: NativeCraftingCompletionKind.Invocation,
                IntermediateTransfers: [new("publish-child", "physical", product.ProductId, product.Quantity, "parent-award")]);
        }
    }

    private sealed class Authority(NativeCraftingVerifiedContext context, NativeCraftingRecipe recipe) : INativeCraftingAuthority
    {
        public NativeCraftingVerifiedContext Context { get; set; } = context;
        public NativeCraftingRecipe Recipe { get; set; } = recipe;
        public NativeCraftingRecipe? ParentRecipe { get; set; }
        public NativeCraftingVerifiedContext? Load(NativeCraftingRequest request) => Context;
        public NativeCraftingRecipe? GetRecipe(NativeCraftingVerifiedContext context, NativeCraftingReference reference) =>
            Recipe.Reference == reference ? Recipe : ParentRecipe?.Reference == reference ? ParentRecipe : null;
    }
}
