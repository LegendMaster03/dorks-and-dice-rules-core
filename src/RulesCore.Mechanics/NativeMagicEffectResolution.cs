using System.Text.Json;
using RulesCore.Content;

namespace RulesCore.Mechanics;

/// <summary>Deterministic arithmetic for bounded authored effects. No random rolls,
/// spell acquisition, payment, direct state writes or ongoing effect execution.</summary>
public static class NativeMagicEffectResolution
{
    private const int Bound = 1_000_000;
    private static bool Id(string? s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160;

    public static int? Scale(NativeMagicValue value, NativeCompletedMagicCast cast, int minimumTier)
    {
        if (value is null || value.Base is < -Bound or > Bound ||
            value.PerActualTier is < -Bound or > Bound || minimumTier is < 0 or > 9 ||
            cast.ActualTier < minimumTier || cast.ActualTier > 9 ||
            cast.CharacterLevel is < 1 or > 1000 || cast.CasterLevel is < 1 or > 1000 ||
            cast.CastingAbilityModifier is < -Bound or > Bound ||
            value.Steps is { Count: > 32 }) return null;
        long result = value.Base + (long)value.PerActualTier * (cast.ActualTier - minimumTier);
        var keys = new HashSet<(NativeMagicScalingAxis, int)>();
        foreach (var step in value.Steps ?? [])
        {
            if (step is null || !Enum.IsDefined(step.Axis) || step.Add is < -Bound or > Bound ||
                step.At < (step.Axis == NativeMagicScalingAxis.ActualTier ? 0 : 1) ||
                step.At > (step.Axis == NativeMagicScalingAxis.ActualTier ? 9 : 1000) ||
                !keys.Add((step.Axis, step.At))) return null;
            int? level = step.Axis switch
            {
                NativeMagicScalingAxis.ActualTier => cast.ActualTier,
                NativeMagicScalingAxis.CharacterLevel => cast.CharacterLevel,
                NativeMagicScalingAxis.CasterLevel when Id(value.CasterLevelRationale) => cast.CasterLevel,
                _ => null
            };
            if (level is null) return null;
            if (level >= step.At) result += step.Add;
        }
        if (value.AddCastingAbility) result += cast.CastingAbilityModifier;
        return result is >= -Bound and <= Bound ? (int)result : null;
    }

    // Candidate definitions are not promoted by being listed. A trusted rule
    // review/owner authority must explicitly authorize their use.
    public static NativeMagicEffectResult Resolve(NativeCatalogSnapshot catalog,
        NativeCompletedMagicCast cast, IReadOnlyList<NativeMagicTarget> targets,
        INativeMagicEffectAuthority authority, INativeHealthAuthority healthAuthority)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(cast);
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(healthAuthority);
        var definition = NativeMagicEffectCandidates.Find(catalog, cast.SpellId, cast.DefinitionId);
        return definition is null ? new("unsupported", "effect-definition-unavailable") :
            ResolveDefinition(catalog, cast, definition, targets, authority, healthAuthority);
    }

    // Kept internal: a consumer can not substitute its own spell definition.
    internal static NativeMagicEffectResult ResolveDefinition(NativeCatalogSnapshot catalog,
        NativeCompletedMagicCast cast, NativeMagicDefinition definition,
        IReadOnlyList<NativeMagicTarget> targets, INativeMagicEffectAuthority authority,
        INativeHealthAuthority healthAuthority)
    {
        NativeMagicEffectResult Fail(string reason, string status = "unresolved") =>
            new(status, reason, cast.CastId, definition.DefinitionId,
                definition.SourceRelease, definition.SourcePage);
        if (catalog.RulesetId != cast.RulesetId || catalog.Fingerprint != cast.Fingerprint ||
            !Id(cast.CastId) || !Id(cast.CasterId) || !Id(cast.GrantId) || !Id(cast.SourceOccurrenceId) ||
            !Id(definition.DefinitionId) || !Id(definition.FormId) ||
            cast.SpellId != definition.SpellId || cast.DefinitionId != definition.DefinitionId ||
            cast.CharacterLevel is < 1 or > 1000 || cast.CasterLevel is < 1 or > 1000 ||
            cast.CastingAbilityModifier is < -Bound or > Bound ||
            cast.AttackBonus is < -Bound or > Bound || cast.BaseSaveDc is < 0 or > Bound ||
            definition.BaseTier is < 0 or > 9 || definition.MinimumActualTier is < 0 or > 9 ||
            definition.MaximumActualTier is < 0 or > 9 ||
            definition.MinimumActualTier > definition.MaximumActualTier ||
            (definition.BaseTier == 0 && (definition.MinimumActualTier != 0 || definition.MaximumActualTier != 0)) ||
            (definition.BaseTier > 0 && definition.MinimumActualTier == 0) ||
            (definition.MinimumActualTier < definition.BaseTier && !Id(definition.ReducedFormRationale)) ||
            cast.ActualTier < definition.MinimumActualTier || cast.ActualTier > definition.MaximumActualTier ||
            cast.AscendantLevels is < 0 or > 2 || cast.EffectiveTier != cast.ActualTier + cast.AscendantLevels ||
            cast.EffectiveTier > 9 || !Enum.IsDefined(definition.Delivery) ||
            !Enum.IsDefined(definition.TargetKind) || !Enum.IsDefined(definition.SaveSuccess) ||
            !Enum.IsDefined(cast.TargetAdjustment) ||
            definition.Components is null || definition.Components.Count is < 1 or > 32 ||
            (definition.Delivery == NativeMagicDelivery.Attack) != (definition.AttackProfile is not null) ||
            (definition.Delivery == NativeMagicDelivery.Save) != (definition.Save is not null) ||
            (definition.AttackProfile is { } profile && !Enum.IsDefined(profile)) ||
            (definition.Save is { } save && !Enum.IsDefined(save)) ||
            !MatchesSource(catalog, definition))
            return Fail("cast-or-definition-invalid");

        var maxTargets = Scale(definition.MaximumTargets, cast, definition.MinimumActualTier);
        if (cast.TargetAdjustment == NativeMagicTargetAdjustment.ExpandedTargeting)
        {
            if (cast.ActualTier >= definition.MaximumActualTier || maxTargets is null)
                return Fail("expanded-targeting-unavailable");
            var next = Scale(definition.MaximumTargets, cast with { ActualTier = cast.ActualTier + 1 },
                definition.MinimumActualTier);
            if (next != maxTargets + 1) return Fail("expanded-targeting-unavailable");
            maxTargets = next;
        }
        else if (cast.TargetAdjustment == NativeMagicTargetAdjustment.Twin)
        {
            // Authority verifies the original single-creature eligibility,
            // including Self-range and non-target collateral restrictions.
            if (maxTargets != 1 || definition.TargetKind != NativeMagicTargetKind.Creature)
                return Fail("twin-targeting-unavailable");
            maxTargets = 2;
        }
        if (maxTargets is null or < 1 or > 100 || targets is null ||
            targets.Count < 1 || targets.Count > maxTargets.Value ||
            targets.Any(t => t is null || !Id(t.TargetId) || t.Conditions is null ||
                t.Conditions.Count > 100 || t.ComponentRolls is null ||
                !Enum.IsDefined(t.Resistance) || !Enum.IsDefined(t.Kind) ||
                t.Kind != definition.TargetKind ||
                (definition.TargetKind == NativeMagicTargetKind.Self && t.TargetId != cast.CasterId) ||
                (t.Health is not null && t.Health.OwnerId != t.TargetId)) ||
            targets.Select(t => t.TargetId).Distinct(StringComparer.Ordinal).Count() != targets.Count)
            return Fail("target-scope-invalid");

        if (definition.Components.Any(c => c is null || !Id(c.Id) ||
            !Enum.IsDefined(c.Kind) || !Enum.IsDefined(c.Timing) || !Enum.IsDefined(c.Trigger) ||
            (c.Kind is NativeMagicOutcomeKind.ApplyCondition or NativeMagicOutcomeKind.RemoveCondition or NativeMagicOutcomeKind.GrantTrait
                ? c.Magnitude is not null || !Id(c.PropertyId)
                : c.Magnitude is null) ||
            (c.Kind == NativeMagicOutcomeKind.Modifier && (!Id(c.PropertyId) ||
                c.ModifierOperation is null || !Enum.IsDefined(c.ModifierOperation.Value))) ||
            (c.Kind == NativeMagicOutcomeKind.Damage && !Id(c.PropertyId)) ||
            (c.Timing == NativeMagicTiming.Persistent &&
                c.Kind is not (NativeMagicOutcomeKind.Modifier or NativeMagicOutcomeKind.ApplyCondition or NativeMagicOutcomeKind.GrantTrait)) ||
            (c.Kind == NativeMagicOutcomeKind.GrantTrait &&
                (c.Timing != NativeMagicTiming.Persistent || c.Trigger != NativeMagicTrigger.Full ||
                 c.ModifierOperation is not null ||
                 NativeMagicTraitDamageReceiving.ReadDefense(catalog, cast.SpellId, c.PropertyId!) is null)) ||
            (c.Kind is NativeMagicOutcomeKind.ApplyCondition or NativeMagicOutcomeKind.RemoveCondition &&
                (!catalog.TryGetById(c.PropertyId!, out var condition) || condition?.Category != "condition"))))
            return Fail("unsupported-effect-component");
        if (definition.Components.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != definition.Components.Count)
            return Fail("duplicate-effect-component");
        if (definition.Components.Any(c => c.Timing == NativeMagicTiming.Persistent) != (definition.Duration is not null))
            return Fail("persistent-duration-required");
        var seconds = definition.Duration is null ? 0 : Scale(definition.Duration.Seconds, cast, definition.MinimumActualTier);
        if (seconds is null or < 0 || (definition.Duration is not null && seconds == 0))
            return Fail("duration-invalid");
        if (cast.InitialAdjustment is { } adjustment &&
            (!Id(adjustment.TargetId) || !Id(adjustment.ComponentId) ||
             (!adjustment.Amplified && !adjustment.Maximized) ||
             (adjustment.Amplified && cast.ActualTier > 7) ||
             (adjustment.Maximized && cast.ActualTier > 6) ||
             !targets.Any(t => t.TargetId == adjustment.TargetId) ||
             !definition.Components.Any(c => c.Id == adjustment.ComponentId &&
                 c.Timing == NativeMagicTiming.Immediate &&
                 c.Kind is NativeMagicOutcomeKind.Damage or NativeMagicOutcomeKind.Heal)))
            return Fail("initial-adjustment-ineligible");
        if (!authority.Authorizes(catalog, cast, definition, targets))
            return Fail("completed-cast-or-rule-review-not-authorized", "unauthorized");

        var reroll = NativeSpellTraitRerolls.Prepare(catalog, cast, definition, targets, authority);
        if (reroll.Status != "resolved")
            return Fail(reroll.Reason ?? "spell-trait-reroll-unresolved", reroll.Status);
        var usedRerolls = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<NativeMagicTargetResult>();
        bool initialAdjustmentApplied = false;
        var persistent = new List<NativeMagicPersistentPlan>();
        foreach (var target in targets)
        {
            string outcome = "full";
            int? selected = null, total = null, defense = null;
            var resistance = definition.SubjectToMagicalResistance ? target.Resistance : NativeMagicResistance.None;
            if (resistance == NativeMagicResistance.Penetration)
            {
                if (target.Penetrated is null) return Fail("penetration-adjudication-required", "unsupported");
                if (target.Penetrated == false) outcome = "negated";
            }
            else if (target.Penetrated is not null) return Fail("unexpected-penetration-evidence");

            if (outcome == "full" && definition.Delivery != NativeMagicDelivery.Automatic)
            {
                if (target.DefenseRoll is not { } roll) return Fail("defense-roll-required");
                // The authority independently verifies the final roll mode, including
                // applicable condition, cover and resistance modifiers/cancellations.
                if (definition.Delivery == NativeMagicDelivery.Save && resistance == NativeMagicResistance.SaveAdvantage)
                {
                    var expected = target.SaveModeBeforeResistance switch
                    {
                        NativeRollMode.Normal or NativeRollMode.Advantage => NativeRollMode.Advantage,
                        NativeRollMode.Disadvantage => NativeRollMode.Normal,
                        _ => (NativeRollMode?)null
                    };
                    if (expected is null || roll.Mode != expected) return Fail("save-resistance-mode-unresolved");
                }
                else if (target.SaveModeBeforeResistance is not null)
                    return Fail("unexpected-save-resistance-mode");
                var resolved = NativeRolls.Resolve(roll.Mode, roll.First, roll.Second);
                if (resolved.Status != "resolved" || resolved.Selected is not int die)
                    return Fail("defense-roll-" + resolved.Status);
                selected = die;
                if (definition.Delivery == NativeMagicDelivery.Attack)
                {
                    if (target.ArmorContributions is null || target.ArmorContributions.Count > 32 ||
                        target.ArmorContributions.Any(p => p.Value is < -Bound or > Bound))
                        return Fail("armor-contributions-required");
                    var attackProfile = definition.AttackProfile!.Value;
                    if (target.FlatFooted) attackProfile = attackProfile switch
                    {
                        NativeDefenseProfile.Normal => NativeDefenseProfile.FlatFooted,
                        NativeDefenseProfile.Touch => NativeDefenseProfile.TouchFlatFooted,
                        _ => attackProfile
                    };
                    var ac = NativeConditionEffects.ArmorClass(catalog, target.Conditions,
                        attackProfile, target.ArmorContributions, target.ConditionFacts);
                    if (ac.Result.Status != "resolved" || ac.Result.Value is not int armor)
                        return Fail("armor-class-unresolved");
                    defense = armor;
                    total = die + cast.AttackBonus;
                    // No implicit critical-hit/fumble policy is selected here.
                    if (die is 1 or 20 && target.ExtremeAttackHit is null)
                        return Fail("extreme-attack-adjudication-required");
                    if (die is not (1 or 20) && target.ExtremeAttackHit is not null)
                        return Fail("unexpected-extreme-attack-adjudication");
                    outcome = (target.ExtremeAttackHit ?? (total >= defense)) ? "full" : "negated";
                }
                else
                {
                    if (target.SaveModifiers is null ||
                        !target.SaveModifiers.TryGetValue(definition.Save!.Value, out var modifier) ||
                        modifier is < -Bound or > Bound) return Fail("exact-save-modifier-required");
                    defense = cast.BaseSaveDc + cast.AscendantLevels;
                    total = die + modifier;
                    outcome = total < defense ? "full" : definition.SaveSuccess switch
                    {
                        NativeMagicSuccessEffect.Half => "partial",
                        NativeMagicSuccessEffect.Full => "full",
                        _ => "negated"
                    };
                }
            }
            else if (target.DefenseRoll is not null) return Fail("unexpected-defense-roll");

            if (target.CriticalExtraDice is { } critical &&
                (definition.Delivery != NativeMagicDelivery.Attack || outcome != "full" ||
                 critical.Count > definition.Components.Count || critical.Any(p => p.Value is < 1 or > 100 ||
                     !definition.Components.Any(c => c.Id == p.Key && c.Kind == NativeMagicOutcomeKind.Damage &&
                         c.Timing == NativeMagicTiming.Immediate))))
                return Fail("invalid-critical-dice");

            var outputs = new List<NativeMagicOutcome>();
            var ongoing = new List<NativeMagicComponent>();
            var consumedRolls = new HashSet<string>(StringComparer.Ordinal);
            var health = target.Health;
            foreach (var component in definition.Components)
            {
                if (outcome == "negated" ||
                    (component.Trigger == NativeMagicTrigger.Full && outcome != "full") ||
                    (component.Trigger == NativeMagicTrigger.Partial && outcome != "partial")) continue;
                int? amount = null;
                if (component.Magnitude is { } magnitude)
                {
                    var count = Scale(magnitude.Dice, cast, definition.MinimumActualTier);
                    var flat = Scale(magnitude.Flat, cast, definition.MinimumActualTier);
                    if (count is null or < 0 or > 100 || flat is null ||
                        magnitude.Faces is < 1 or > 1000) return Fail("magnitude-scaling-invalid");
                    if (component.Timing == NativeMagicTiming.Persistent)
                    {
                        if (outcome == "partial") return Fail("persistent-partial-effect-unsupported");
                        // Freeze initial parameters, not future dice rolls.
                        ongoing.Add(component with { Magnitude = new(new(count.Value), magnitude.Faces, new(flat.Value)) });
                        continue;
                    }
                    int dice = count.Value;
                    if (component.Kind == NativeMagicOutcomeKind.Damage)
                        dice += target.CriticalExtraDice?.GetValueOrDefault(component.Id) ?? 0;
                    if (dice > 100) return Fail("dice-count-invalid");
                    target.ComponentRolls.TryGetValue(component.Id, out var rolls);
                    var initial = cast.InitialAdjustment is { } choice && choice.TargetId == target.TargetId &&
                        choice.ComponentId == component.Id ? choice : null;
                    if (initial is not null && (dice == 0 || flat.Value != 0 || outcome != "full" ||
                        (target.CriticalExtraDice?.GetValueOrDefault(component.Id) ?? 0) != 0))
                        return Fail("initial-adjustment-composition-unresolved");
                    // A combined adjustment consumes one independently rolled result;
                    // maximization alone consumes no rolled dice.
                    int expectedDice = initial is { Maximized: true, Amplified: false } ? 0 : dice;
                    if (expectedDice == 0 && rolls is null) rolls = [];
                    if (rolls is null || rolls.Count != expectedDice ||
                        rolls.Any(d => NativeRolls.Resolve(NativeRollMode.Normal, d, sides: magnitude.Faces).Status != "resolved"))
                        return Fail("effect-rolls-invalid");
                    if (target.ComponentRolls.ContainsKey(component.Id)) consumedRolls.Add(component.Id);
                    var changes = (target.DamageRerolls ?? []).Where(r => r.ComponentId == component.Id).ToArray();
                    if (changes.Length > 0 && (component.Kind != NativeMagicOutcomeKind.Damage ||
                        component.PropertyId != "fire" || initial is not null))
                        return Fail("spell-damage-reroll-composition-unresolved");
                    var effectiveRolls = rolls.ToArray();
                    foreach (var change in changes)
                    {
                        if (change.DieIndex < 0 || change.DieIndex >= effectiveRolls.Length ||
                            effectiveRolls[change.DieIndex] != 1 || change.ReplacementFace < 1 ||
                            change.ReplacementFace > magnitude.Faces || !usedRerolls.Add(change.ReceiptId))
                            return Fail("spell-damage-reroll-invalid");
                        effectiveRolls[change.DieIndex] = change.ReplacementFace;
                    }
                    long sum = (long)effectiveRolls.Sum() + flat.Value;
                    if (initial is not null)
                    {
                        long rolled = effectiveRolls.Sum();
                        long maximum = (long)dice * magnitude.Faces;
                        sum = initial.Maximized ? maximum + (initial.Amplified ? rolled / 2 : 0) :
                            rolled + rolled / 2;
                        initialAdjustmentApplied = true;
                    }
                    if (sum is < -Bound or > Bound ||
                        (component.Kind != NativeMagicOutcomeKind.Modifier && sum < 0))
                        return Fail("effect-amount-invalid");
                    // Half applies only to an expressly authored damage component.
                    if (outcome == "partial" && component.Trigger == NativeMagicTrigger.AnyDelivered)
                    {
                        if (component.Kind != NativeMagicOutcomeKind.Damage)
                            return Fail("partial-effect-unsupported");
                        sum = NativeSaveDamageReceiving.Half(sum);
                    }
                    amount = (int)sum;
                }
                if (component.Timing == NativeMagicTiming.Persistent)
                {
                    if (outcome == "partial") return Fail("persistent-partial-effect-unsupported");
                    ongoing.Add(component);
                    continue;
                }
                NativeHealthCommand? command = null;
                NativeHealthResult? healthResult = null;
                if (component.Kind is NativeMagicOutcomeKind.Heal or NativeMagicOutcomeKind.TemporaryHitPoints)
                {
                    if (health is null || amount is null) return Fail("health-snapshot-required");
                    // Compact deterministic event identity, independently verified by the health authority.
                    var eventId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(
                            new[] { cast.CastId, target.TargetId, component.Id }))));
                    var temp = component.Kind == NativeMagicOutcomeKind.TemporaryHitPoints;
                    command = new(eventId, health.Revision, temp ? NativeHealthOperation.GrantTemporaryHitPoints :
                        NativeHealthOperation.Heal, amount.Value,
                        TemporaryGrantId: temp ? eventId : null, TemporaryChoice: temp ? target.TemporaryChoice : null);
                    healthResult = NativeHealthResolution.Apply(health, command, healthAuthority);
                    if (healthResult.Status != "resolved" || healthResult.State is null)
                        return Fail("health-" + healthResult.Status);
                    health = healthResult.State;
                }
                outputs.Add(new(target.TargetId, component.Id, component.Kind, amount, component.PropertyId,
                    component.ModifierOperation, command, healthResult));
            }
            if (target.ComponentRolls.Keys.Any(k => !consumedRolls.Contains(k)))
                return Fail("unexpected-effect-rolls");
            if (ongoing.Count > 0)
                persistent.Add(new(cast.CastId, definition.DefinitionId, cast.SpellId, cast.SourceOccurrenceId,
                    cast.CasterId, target.TargetId, cast.ActualTier, cast.EffectiveTier, seconds.Value,
                    definition.Duration!.Concentration, ongoing.AsReadOnly()));
            results.Add(new(target.TargetId, outcome, selected, total, defense, outputs.AsReadOnly()));
        }
        if (!usedRerolls.SetEquals(targets.SelectMany(t => t.DamageRerolls ?? []).Select(r => r.ReceiptId)))
            return Fail("unexpected-spell-damage-reroll");
        if (cast.InitialAdjustment is not null && !initialAdjustmentApplied)
            return Fail("initial-adjustment-target-not-resolved");
        return new("resolved", CastId: cast.CastId, DefinitionId: definition.DefinitionId,
            SourceRelease: definition.SourceRelease, SourcePage: definition.SourcePage,
            Targets: results.AsReadOnly(), Persistent: persistent.AsReadOnly(), DamageRerollEvidence: reroll.Evidence);
    }

    internal static bool MatchesSource(NativeCatalogSnapshot catalog, NativeMagicDefinition definition)
    {
        var facts = NativeSpellCompatibility.Read(catalog, definition.SpellId).Facts;
        if (facts is null || facts.Level != definition.BaseTier ||
            !catalog.TryGetById(definition.SpellId, out var entity) || entity is null ||
            !entity.Definition.TryGetProperty("source", out var source) ||
            source.ValueKind != JsonValueKind.Object ||
            !source.TryGetProperty("release", out var release) || release.ValueKind != JsonValueKind.String ||
            release.GetString() != definition.SourceRelease ||
            !source.TryGetProperty("pages", out var pages) || pages.ValueKind != JsonValueKind.Array)
            return false;
        return pages.EnumerateArray().Any(p => p.ValueKind == JsonValueKind.Number &&
            p.TryGetInt32(out var page) && page == definition.SourcePage);
    }
}
