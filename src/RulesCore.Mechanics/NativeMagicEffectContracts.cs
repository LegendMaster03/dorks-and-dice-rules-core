using RulesCore.Content;

namespace RulesCore.Mechanics;

// Detached, server-side effect planning only. These records are not client authorization.
public enum NativeMagicDelivery { Automatic, Attack, Save }
public enum NativeMagicOutcomeKind { Damage, Heal, TemporaryHitPoints, ApplyCondition, RemoveCondition, Modifier, GrantTrait }
public enum NativeMagicTiming { Immediate, Persistent }
public enum NativeMagicScalingAxis { ActualTier, CharacterLevel, CasterLevel }
public enum NativeMagicResistance { None, Penetration, SaveAdvantage }
public enum NativeMagicTargetKind { Creature, Self, Object }
public enum NativeMagicSave { Strength, Dexterity, Constitution, Intelligence, Wisdom, Charisma, Fortitude, Reflex, Will }
public enum NativeMagicSuccessEffect { None, Half, Full }
public enum NativeMagicTrigger { Full, Partial, AnyDelivered }
public enum NativeMagicModifierOperation { Add, Set }
public enum NativeMagicTargetAdjustment { None, ExpandedTargeting, Twin }
// One expressly authorized initial result; never an attack, save, or recurring roll.
public sealed record NativeMagicInitialAdjustment(string TargetId, string ComponentId,
    bool Amplified, bool Maximized);

// Bounded additive formulas and absolute step increments, not executable expressions.
// Threshold increments are cumulative. Caster-level dependencies require an authored rationale.
public sealed record NativeMagicStep(NativeMagicScalingAxis Axis, int At, int Add);
public sealed record NativeMagicValue(int Base, int PerActualTier = 0,
    IReadOnlyList<NativeMagicStep>? Steps = null, bool AddCastingAbility = false,
    string? CasterLevelRationale = null);
public sealed record NativeMagicMagnitude(NativeMagicValue Dice, int Faces, NativeMagicValue Flat);
public sealed record NativeMagicComponent(string Id, NativeMagicOutcomeKind Kind,
    NativeMagicTiming Timing, NativeMagicTrigger Trigger, NativeMagicMagnitude? Magnitude = null,
    string? PropertyId = null, NativeMagicModifierOperation? ModifierOperation = null);
public sealed record NativeMagicDuration(NativeMagicValue Seconds, bool Concentration);
public sealed record NativeMagicDefinition(string DefinitionId, string SpellId, string FormId,
    string SourceRelease, int SourcePage, int BaseTier, int MinimumActualTier,
    int MaximumActualTier, NativeMagicDelivery Delivery, NativeMagicTargetKind TargetKind,
    NativeMagicValue MaximumTargets, IReadOnlyList<NativeMagicComponent> Components,
    NativeDefenseProfile? AttackProfile = null, NativeMagicSave? Save = null,
    NativeMagicSuccessEffect SaveSuccess = NativeMagicSuccessEffect.None,
    NativeMagicDuration? Duration = null, bool IgnorePartialCoverForSave = false,
    string? ReducedFormRationale = null, string? ScopeLimitation = null,
    bool SubjectToMagicalResistance = true);

// B owns construction of this completed-cast context. The effective tier is
// never the axis for ordinary scaling. BaseSaveDc excludes Ascendant's bonus.
public sealed record NativeCompletedMagicCast(string RulesetId, string Fingerprint,
    string CastId, string CasterId, string GrantId, string SourceOccurrenceId,
    string SpellId, string DefinitionId, int ActualTier, int EffectiveTier,
    int CharacterLevel, int? CasterLevel, int CastingAbilityModifier,
    int AttackBonus, int BaseSaveDc, int AscendantLevels = 0,
    NativeMagicTargetAdjustment TargetAdjustment = NativeMagicTargetAdjustment.None,
    NativeMagicInitialAdjustment? InitialAdjustment = null);
public sealed record NativeMagicRoll(NativeRollMode Mode, int First, int? Second = null);
public sealed record NativeMagicTarget(string TargetId, NativeMagicTargetKind Kind,
    NativeHealthState? Health, bool FlatFooted,
    IReadOnlyDictionary<string, int>? ArmorContributions,
    IReadOnlyList<string> Conditions, NativeEffectContext? ConditionFacts,
    NativeMagicRoll? DefenseRoll, IReadOnlyDictionary<NativeMagicSave, int>? SaveModifiers,
    NativeMagicResistance Resistance,
    IReadOnlyDictionary<string, IReadOnlyList<int>> ComponentRolls,
    NativeTemporaryHitPointChoice? TemporaryChoice = null,
    bool? Penetrated = null, bool? ExtremeAttackHit = null,
    IReadOnlyDictionary<string, int>? CriticalExtraDice = null,
    NativeRollMode? SaveModeBeforeResistance = null,
    IReadOnlyList<NativeSpellDamageReroll>? DamageRerolls = null);

// Trusted integration boundary. Must verify completed cast, exact effect definition,
// target eligibility/range/geometry, rolls, effective statistics, resistance mode,
// condition context, and rule review. Never implement an allow-all production adapter.
public interface INativeMagicEffectAuthority
{
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCompletedMagicCast cast,
        NativeMagicDefinition definition, IReadOnlyList<NativeMagicTarget> targets);
}

// Damage is pre-mitigation; no native damage-to-health operation exists at baseline.
// Conditions and modifiers are proposed changes, not applied state.
public sealed record NativeMagicOutcome(string TargetId, string ComponentId,
    NativeMagicOutcomeKind Kind, int? Amount, string? PropertyId,
    NativeMagicModifierOperation? ModifierOperation = null,
    NativeHealthCommand? HealthCommand = null, NativeHealthResult? HealthResult = null);
public sealed record NativeMagicPersistentPlan(string CastId, string DefinitionId,
    string SpellId, string SourceOccurrenceId, string CasterId, string TargetId,
    int ActualTier, int EffectiveTier, int DurationSeconds, bool Concentration,
    IReadOnlyList<NativeMagicComponent> Components);
public sealed record NativeMagicTargetResult(string TargetId, string DeliveryOutcome,
    int? SelectedRoll, int? Total, int? Defense,
    IReadOnlyList<NativeMagicOutcome> Outcomes);
public sealed record NativeMagicEffectResult(string Status, string? Reason = null,
    string? CastId = null, string? DefinitionId = null, string? SourceRelease = null,
    int? SourcePage = null, IReadOnlyList<NativeMagicTargetResult>? Targets = null,
    IReadOnlyList<NativeMagicPersistentPlan>? Persistent = null,
    NativeSpellDamageRerollEvidence? DamageRerollEvidence = null);
