using System.Text.Json;

namespace RulesCore.Mechanics;

/// <summary>Compiled configuration for a checked Manufacturing recipe. The
/// authority/host loads exact authorized rules and verified contextual facts;
/// a recipe or interaction cannot install executable policy.</summary>
public sealed record NativeManufacturingQuirkConfiguration(
    NativeCraftingQuirkPolicy Policy, IReadOnlyList<NativeCraftingQuirkRule> Rules,
    IReadOnlySet<NativeCraftingReference>? Eligible = null,
    IReadOnlySet<NativeCraftingReference>? Excluded = null,
    IReadOnlyDictionary<string, bool>? Conditions = null);

public sealed record NativeManufacturingDice(int First, int? Second = null,
    int? ManualAbilityModifier = null);

/// <summary>Immediate check execution; no independent progression or outcome
/// table. All check evidence is bound to exact performer, recipe, attempt,
/// ability, level, DC, mode and independently authorized modifiers.</summary>
internal static class NativeManufacturingChecks
{
    internal const string CheckKey = "manufacturing-check";
    internal const string PerformerKey = "manufacturing-performer";
    internal const string ModifierKey = "manufacturing-modifier";
    internal const string QuirkKey = "manufacturing-quirk";
    internal const string SecondaryKey = "manufacturing-quirk-secondary";
    internal const string Mechanic = "competency-check";
    internal static IReadOnlyDictionary<string, IReadOnlyList<NativeCraftingParameterRule>> Schemas { get; } =
        new Dictionary<string, IReadOnlyList<NativeCraftingParameterRule>> {
            [Mechanic] = [
                new("competency", JsonValueKind.String, Required: true, Validate: v => NativeCraftingQuirks.Id(v.GetString())),
                new("dc", JsonValueKind.Number, Required: true, Validate: v => v.TryGetInt32(out var n) && n is >= 1 and <= 100000),
                new("ability", JsonValueKind.String, Validate: v => Ability(v.GetString())),
                new("allowAbilityOverride", JsonValueKind.True, DefaultValue: JsonSerializer.SerializeToElement(false)),
                new("rollMode", JsonValueKind.String, DefaultValue: JsonSerializer.SerializeToElement("normal"),
                    Validate: v => Mode(v.GetString()) is not null),
                new("allowManual", JsonValueKind.True, DefaultValue: JsonSerializer.SerializeToElement(false)),
                new("allowPerformerChoice", JsonValueKind.True, DefaultValue: JsonSerializer.SerializeToElement(false)),
                new("minimumLevel", JsonValueKind.Number, DefaultValue: JsonSerializer.SerializeToElement(0),
                    Validate: v => v.TryGetInt32(out var n) && n >= 0 && n <= NativeCompetencyRankNames.MaximumLevel),
                new("allowOtherModifier", JsonValueKind.True, DefaultValue: JsonSerializer.SerializeToElement(false))
            ]
        };

    internal static bool Ability(string? a) => a is "strength" or "dexterity" or "constitution" or
        "intelligence" or "wisdom" or "charisma";
    private static NativeRollMode? Mode(string? s) => s switch {
        "normal" => NativeRollMode.Normal, "advantage" => NativeRollMode.Advantage,
        "disadvantage" => NativeRollMode.Disadvantage, "emphasis" => NativeRollMode.Emphasis, _ => null
    };

    internal static string? ResolveAssociatedAbility(RulesCore.Content.NativeCatalogSnapshot catalog,
        NativeCraftingRecipeCheckDefinition check, string? activityAbility)
    {
        if (check.InputKey != CheckKey || check.Mechanic.Key != Mechanic) return null;
        var parameters = NativeCraftingRecipeParameters.Resolve(check.Mechanic.Parameters, null, Schemas[Mechanic]);
        if (!parameters.Resolved) return null;
        var values = parameters.Values;
        var competency = values["competency"].GetString()!;
        if (!catalog.TryGetById(competency, out var rule) || rule?.Category != "competency")
            return null;

        // An associated ability is a default only when exactly one is
        // available; multiple associated abilities require an explicit task
        // selection. An unassociated activity ability requires express policy.
        if (!rule.Definition.TryGetProperty("associatedAbilities", out var associated) ||
            associated.ValueKind != JsonValueKind.Array ||
            associated.EnumerateArray().Any(v => v.ValueKind != JsonValueKind.String || !Ability(v.GetString())))
            return null;
        var abilities = associated.EnumerateArray().Select(v => v.GetString()!).Distinct(StringComparer.Ordinal).ToArray();
        var allowOverride = values["allowAbilityOverride"].GetBoolean();
        if (activityAbility is not null && !allowOverride) return null;
        var authoredAbility = values.TryGetValue("ability", out var authored) ? authored.GetString() : null;
        var ability = activityAbility ?? authoredAbility ?? (abilities.Length == 1 ? abilities[0] : null);
        if (!Ability(ability) || (!abilities.Contains(ability!, StringComparer.Ordinal) && !allowOverride))
            return null;

        return ability;
    }

    internal sealed record Result(NativeCraftingPlanStatus Status, string Reason,
        NativeCraftingOutcome? Outcome = null, NativeCraftingInputBinding? Performer = null,
        IReadOnlyList<NativeCraftingInput>? Inputs = null);

    internal static Result Resolve(NativeCraftingScope scope, NativeCraftingRecipeDefinitionPolicy policy,
        NativeCraftingRecipeCheckDefinition check, string attempt, string? activityAbility, bool planning = false, IReadOnlyList<string>? cohort = null)
    {
        Result Fail(string reason) => new(NativeCraftingPlanStatus.Unresolved, reason);
        var parameters = policy.ResolveCheck(check);
        if (parameters is null || check.InputKey != CheckKey) return Fail("manufacturing-check-definition-unresolved");
        var values = parameters.Values;
        var competency = values["competency"].GetString()!;
        var ability = ResolveAssociatedAbility(scope.Catalog, check, activityAbility);
        if (ability is null) return Fail("manufacturing-ability-unresolved");

        var actors = scope.ParticipantsForRole(check.ParticipantRole);
        if (check.ContributionKey is { } contribution)
            actors = actors.Where(p => scope.Contributors(contribution).Any(c =>
                c.Role == check.ParticipantRole && c.CharacterId == p.CharacterId)).ToArray();
        if (cohort is not null) actors = actors.Where(p => cohort.Contains(p.CharacterId, StringComparer.Ordinal)).ToArray();
        if (actors.Count == 0) return Fail("manufacturing-check-performer-unresolved");
        var selectionEvent = (string?)null;
        NativeCraftingParticipant actor;
        if (actors.Count == 1) actor = actors[0];
        else
        {
            if (!values["allowPerformerChoice"].GetBoolean()) return Fail("manufacturing-check-performer-unresolved");
            var choiceOccurrence = attempt + "-performer";
            var choiceBinding = new NativeCraftingInputBinding(Context: new(MechanicalContext: JsonSerializer.SerializeToElement(new {
                recipe = scope.Recipe!.Reference, invocation = scope.Invocation.Id, attempt, check = check.Id,
                role = check.ParticipantRole, contribution = check.ContributionKey, competency, ability,
                candidates = actors.OrderBy(a => a.CharacterId, StringComparer.Ordinal)
                    .Select(a => new { a.CharacterId, a.StateRevision }).ToArray()
            })));
            var choice = planning ? scope.InspectInput(PerformerKey, choiceOccurrence, choiceBinding) :
                scope.GetInput(PerformerKey, choiceOccurrence, choiceBinding);
            if (choice is null)
            {
                if (scope.IsInputOccurrenceCommitted(PerformerKey, choiceOccurrence) ||
                    scope.InputOccurrences(PerformerKey).Any(i => i.OccurrenceId == choiceOccurrence))
                    return Fail("manufacturing-check-performer-choice-invalid");
                return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-check-performer-choice-required",
                    Inputs: [new(PerformerKey, "check-performer-choice", OccurrenceId: choiceOccurrence, Binding: choiceBinding)]);
            }
            if (choice.Origin != NativeCraftingInputOrigin.VerifiedChoice || !NativeCraftingQuirks.Id(choice.EventId) ||
                choice.Value.ValueKind != JsonValueKind.String ||
                actors.SingleOrDefault(a => a.CharacterId == choice.Value.GetString()) is not { } chosen)
                return Fail("manufacturing-check-performer-choice-invalid");
            actor = chosen;
            selectionEvent = choice.EventId;
        }
        var state = actor.Competencies.GetValueOrDefault(competency);
        if (state is { Ranks: < 0 or > 1000000 }) return Fail("manufacturing-competency-level-invalid");
        var level = NativeCompetencyRankNames.CapEffectiveLevel(state?.Ranks ?? 0);
        if (level < values["minimumLevel"].GetInt32())
            return new(NativeCraftingPlanStatus.Ineligible, "manufacturing-check-performer-level-insufficient");
        var projected = new NativeCharacterProjector(scope.Catalog).Project(actor.Character with {
            IncludeProvisionalAbilityValues = false, IncludeManualConditionBaselines = false
        });
        if (projected.Status == "invalid") return Fail("manufacturing-character-invalid");
        int? abilityModifier = projected.Values.TryGetValue("ability." + ability + ".modifier", out var numeric) &&
            numeric.Status == "resolved" ? numeric.Value : null;
        var allowManual = values["allowManual"].GetBoolean();
        if (abilityModifier is null && !allowManual) return Fail("manufacturing-ability-modifier-unresolved");

        var dc = values["dc"].GetInt32();
        var mode = Mode(values["rollMode"].GetString())!.Value;
        var context = JsonSerializer.SerializeToElement(new {
            recipe = scope.Recipe!.Reference, attempt, check = check.Id, actor.StateRevision,
            competency, level, ability, abilityModifier, dc, mode = mode.ToString(), selectionEvent
        });
        var occurrence = attempt + "-check";
        var other = 0;
        if (values["allowOtherModifier"].GetBoolean())
        {
            var modifierBinding = NativeCraftingCheckEvidence.Binding(scope, check.ParticipantRole, actor.CharacterId, check.ContributionKey, context);
            if (modifierBinding is null) return Fail("manufacturing-modifier-binding-unresolved");
            var modifier = planning ? scope.InspectInput(ModifierKey, occurrence, modifierBinding) :
                scope.GetInput(ModifierKey, occurrence, modifierBinding);
            if (modifier is null)
            {
                if (scope.IsInputOccurrenceCommitted(ModifierKey, occurrence) ||
                    scope.InputOccurrences(ModifierKey).Any(i => i.OccurrenceId == occurrence))
                    return Fail("manufacturing-modifier-evidence-invalid");
                return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-modifier-required",
                    Inputs: [new(ModifierKey, "check-modifier", OccurrenceId: occurrence, Binding: modifierBinding)]);
            }
            if (modifier.Origin != NativeCraftingInputOrigin.VerifiedEvent ||
                modifier.Value.ValueKind != JsonValueKind.Number || !modifier.Value.TryGetInt32(out other) || other is < -100000 or > 100000)
                return Fail("manufacturing-modifier-evidence-invalid");
        }
        var rollContext = JsonSerializer.SerializeToElement(new { check = context, other, allowManual });
        var binding = NativeCraftingCheckEvidence.Binding(scope, check.ParticipantRole, actor.CharacterId, check.ContributionKey, rollContext);
        if (binding is null) return Fail("manufacturing-check-binding-unresolved");
        var roll = planning ? scope.InspectInput(CheckKey, occurrence, binding) :
            scope.GetInput(CheckKey, occurrence, binding);
        if (roll is null)
        {
            if (scope.IsInputOccurrenceCommitted(CheckKey, occurrence) ||
                scope.InputOccurrences(CheckKey).Any(i => i.OccurrenceId == occurrence))
                return Fail("manufacturing-check-evidence-invalid");
            return new(NativeCraftingPlanStatus.NeedsInput, "manufacturing-check-required",
                Inputs: [new(CheckKey, "check", OccurrenceId: occurrence, Binding: binding)]);
        }
        if (roll.Origin != NativeCraftingInputOrigin.VerifiedEvent &&
            !(allowManual && roll.Origin == NativeCraftingInputOrigin.ManualAdjudication) ||
            !NativeCraftingRecipeDefinitionCodec.TryRead<NativeManufacturingDice>(roll.Value, out var dice) ||
            dice is null)
            return Fail("manufacturing-check-evidence-invalid");
        // Manual adjudication may supply an unavailable ability, but never
        // replace a resolved native value or manufacture a competency level.
        if (dice.ManualAbilityModifier is int manual)
        {
            if (abilityModifier is not null || roll.Origin != NativeCraftingInputOrigin.ManualAdjudication ||
                !allowManual || manual is < -100000 or > 100000)
                return Fail("manufacturing-manual-ability-not-authorized");
            abilityModifier = manual;
        }
        if (abilityModifier is null || abilityModifier is < -100000 or > 100000)
            return Fail("manufacturing-ability-modifier-unresolved");

        var selected = NativeRolls.Resolve(mode, dice.First, dice.Second);
        if (selected.Status != "resolved" || selected.Selected is not int die)
            return Fail("manufacturing-roll-" + selected.Status);
        var outcome = NativeCraftingOutcomes.Resolve(checked(die + abilityModifier.Value + level + other),
            dc, NativeCraftingOutcomes.ProvisionalManufacturing);
        return outcome is null ? Fail("manufacturing-outcome-unresolved") :
            new(NativeCraftingPlanStatus.Resolved, "manufacturing-check-resolved", outcome, binding);
    }
    internal static NativeCraftingStep? ApplyQuality(NativeCraftingScope scope,
        List<NativeCraftingProduct> products, Result result, string attempt,
        Func<NativeCraftingScope, NativeManufacturingQuirkConfiguration?>? verifiedQuirkConfiguration)
    {
        NativeCraftingStep Fail(string issue) => new(NativeCraftingPlanStatus.Unresolved, issue, [], [], []);
        if (result.Status != NativeCraftingPlanStatus.Resolved || result.Outcome is not { } outcome ||
            outcome.Catastrophic || products.Count != 1)
            return Fail("manufacturing-quality-unresolved");
        if (outcome.Boons == 0 && outcome.Flaws == 0) return null;
        var configuration = verifiedQuirkConfiguration?.Invoke(scope);
        if (configuration is null || configuration.Policy is null ||
            configuration.Policy.ProcedureId != "manufacturing" || configuration.Policy.RequiresPotencyEvidence ||
            configuration.Policy.TotalBoonAllowance < outcome.Boons ||
            configuration.Policy.AbsoluteQuirkLimit < outcome.Boons + outcome.Flaws)
            return Fail("manufacturing-quirk-policy-unresolved");
        var quirks = NativeCraftingQuirks.Resolve(scope, products.Single(), outcome,
            configuration.Policy, configuration.Rules, attempt, QuirkKey, SecondaryKey,
            configuration.Eligible, configuration.Excluded, configuration.Conditions, performer: result.Performer);
        if (quirks.Status == NativeCraftingPlanStatus.NeedsInput)
            return new(quirks.Status, quirks.Reason, [], [], quirks.RequiredInputs);
        if (quirks.Status != NativeCraftingPlanStatus.Resolved || quirks.Product is null)
            return Fail(quirks.Reason);
        products[0] = quirks.Product;
        return null;
    }

}
