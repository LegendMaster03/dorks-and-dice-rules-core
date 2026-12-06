using RulesCore.Content;

namespace RulesCore.Mechanics;

// One actual ordinary projectile release, committed before hit settlement.
// Its receipt is retained by the existing event/inventory owner. Neither
// a missed attack nor a later rejected consequence repeats expenditure.
internal sealed record NativeProjectileTechniqueEvidence(NativeEquipmentTechniqueCommitmentPlan Commitment,
    NativeEquipmentTechniqueChild Child, IReadOnlyList<string> SettledChildEventIds,
    IReadOnlyList<NativeEquipmentMasteryUse> CommittedUses, NativeEquipmentTechniquePrefix? Prefix = null);

// A second target's delivery receipt identifies the already-expended
// projectile, never an additional ammunition debit.
internal sealed record NativeProjectileSharedDelivery(string PriorAttackEventId,
    Guid PhysicalOperationId, Guid ContinuationOperationId);
internal sealed record NativeProjectileContinuationRequest(NativeProjectileTechniqueEvidence Technique,
    NativeProjectileReleaseReceipt PriorRelease, NativeProjectileHitPlan PriorOutcome,
    decimal DistanceFeet, Guid ContinuationOperationId, long ExpectedActivityRevision,
    NativeCombatEventCommand Checkpoint);

internal sealed record NativeProjectileReleaseRequest(string TargetId,
    NativeStandardEquipmentAttackRequest Source, NativeEquipmentAmmunitionContext Ammunition,
    NativeCombatActivityCommand Commitment, NativeCombatEventCommand Checkpoint,
    NativeGrappleEquipmentUse Occupation, bool UseSpeedLoader = false, bool UseSteadyLoader = false,
    NativeProjectileTechniqueEvidence? Technique = null,
    NativeEquipmentPrecisionEvidence? Precision = null);
// The inventory owner releases exactly one physical weapon occurrence,
// splitting a stack if necessary. No landing, destruction or recovery rule
// is inferred. The owner commits this handoff with the paid attack.
internal sealed record NativeThrownWeaponRelease(Guid OperationId, string HoldingId,
    long ExpectedHoldingRevision, string ReleasedOccurrenceId);
internal sealed record NativeThrownReleaseRequest(string TargetId,
    NativeStandardEquipmentAttackRequest Source, NativeCombatActivityCommand Commitment,
    NativeCombatEventCommand Checkpoint, NativeGrappleEquipmentUse Occupation,
    NativeThrownWeaponRelease Weapon, NativeEntanglingEligibility? Entangling = null,
    NativeProjectileTechniqueEvidence? Technique = null,
    NativeEquipmentPrecisionEvidence? Precision = null,
    IReadOnlyList<NativeThrownFlurryContinuity>? FlurryHistory = null);

// Historical prior physical release, actual completed and closed child,
// and owner-verified subsequent custody/regrip transition. Not an action
// grant, automatic retrieval, landing rule, or permission to change source.
internal sealed record NativeThrownFlurryContinuity(NativeProjectileReleaseReceipt Release,
    NativeEquipmentCompletedChild Completed, string CustodyReceiptId, long NextHoldingRevision);

// Anatomy and scoped exceptions are independently verified by the owner.
// Size uses the canonical signed index, not a fixed set of named categories.
internal sealed record NativeEntanglingEligibility(string TargetSizeId, bool SuitableAnatomy,
    bool VerifiedSizeException = false);
internal sealed record NativeEntanglingRelease(int WielderSizeIndex, NativeEntanglingEligibility Eligibility);
internal sealed record NativeEntanglingBinding(string EncounterId, string AttackEventId, string WielderId,
    string TargetId, string ReleasedOccurrenceId, Guid ReleaseOperationId, int EscapeDc);
internal sealed record NativeEntanglingOutcomeRequest(NativeProjectileReleaseReceipt Release,
    long ExpectedActivityRevision, long ExpectedConditionRevision, NativeVerifiedCombatAttackRequest Attack,
    NativeCombatEventCommand Resolution, string? ConditionEventId = null);
internal sealed record NativeEntanglingOutcomePlan(string Status, NativeCombatEventState? Events = null,
    NativeVerifiedCombatAttackResult? Attack = null, NativeConditionOccurrencePlan? Conditions = null,
    NativeEntanglingBinding? Binding = null, Guid? ConsumedReleaseOperationId = null, string? Reason = null);

internal sealed record NativeProjectileReleaseReceipt(string EncounterId, string ActorId,
    string AttackEventId, string SourceId, string TargetId, string ReleaseEvidenceId,
    string ReleaseCommandId, string ProfileId, string Defense, string? DamageType,
    NativeEquipmentAmmunitionCandidate? Ammunition, decimal? NormalRangeFeet = null,
    NativeEquipmentTechniqueChild? Child = null, NativeProjectileSharedDelivery? SharedDelivery = null,
    NativeThrownWeaponRelease? ThrownWeapon = null, NativeEntanglingRelease? Entangling = null,
    NativeEquipmentPrecisionGrant? Precision = null,
    bool CloseQuartersCombatQualified = false, bool LongRange = false,
    NativeCombatWeaponQualification Qualification = NativeCombatWeaponQualification.Unknown,
    IReadOnlyList<NativeThrownFlurryContinuity>? FlurryHistory = null);
internal sealed record NativeProjectileReleasePlan(string Status,
    NativeCombatActivityState? Activity = null, NativeCombatEventState? Events = null,
    NativeProjectileReleaseReceipt? Receipt = null, string? Reason = null);
// Independently verified ordinary grouped damage (including any already
// resolved critical base composition) excludes the separately rolled
// Concentrated Shot dice. The ability contribution is supplied exactly once;
// neither a new critical formula nor another mitigation application is used.
internal sealed record NativeConcentratedShotDamage(int OrdinaryDamageBeforeAbility,
    int AppliedAbilityModifier, string DamageType, IReadOnlyList<int> SupplementalFaces,
    int? CriticalSupplementalDiceIndex = null);
internal sealed record NativeProjectileHitRequest(NativeProjectileReleaseReceipt Release,
    long ExpectedActivityRevision, NativeVerifiedCombatAttackRequest Attack,
    NativeCombatEventCommand Resolution, NativeCombatHealthSettlementRequest? Damage = null,
    NativeTechniqueAbilityDamage? AbilityDamage = null, NativeConcentratedShotDamage? ConcentratedDamage = null,
    string? HistoricalPrecisionRollReceiptId = null, string? HistoricalRangedRollReceiptId = null);
internal sealed record NativeProjectileHitPlan(string Status,
    NativeCombatEventState? Events = null, NativeVerifiedCombatAttackResult? Attack = null,
    NativeCombatHealthSettlementPlan? Damage = null, Guid? ConsumedReleaseOperationId = null,
    string? Reason = null, NativeEquipmentTechniqueChild? ConsumedChild = null);

internal interface INativeEquipmentProjectileAuthority : INativeGrappleEquipmentAuthority,
    INativeCombatHealthSettlementAuthority, INativeCombatEventAuthority
{
    // Verify exact actual loaded state/supply and grip, complete current
    // occupation facts, logical refresh, ordinary attack entitlement,
    // selected source and target, range, cover and physical release
    // prerequisites; no observed hit/roll yet. Commit ammunition, activity,
    // event and unique release receipt atomically at the owning checkpoint.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeProjectileReleaseRequest request, NativeEquipmentAmmunitionCandidate ammunition);

    // Verify the actual committed first release and terminal child receipt,
    // exact remaining delivery geometry (including no intervening barrier),
    // complete technique history, actual projectile continuity and unique
    // second-target receipt. No additional item, hand or ammunition debit.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeProjectileContinuationRequest request);

    // Verify the actual committed, still-unconsumed release receipt (not a
    // staged candidate), current target/roll and source snapshot at release,
    // complete ranged modifiers, damage composition and dependent effects.
    // For Concentrated Shot verify the actual ordinary component, including
    // independently resolved critical composition when applicable, one governing
    // ability modifier, actual supplemental rolls and exact typed grouping.
    // No supplemental die may occur in the ordinary subtotal, critical chain,
    // maximization or other rider. Constituent rider/recursion exclusion applies.
    // The projectile has already left the source; do not require the item
    // still be held or consume ammunition/payment again. Commit the terminal
    // result and receipt consumption exactly once.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeProjectileHitRequest request);
}

internal interface INativeEquipmentThrownAuthority : INativeEquipmentProjectileAuthority
{
    // Verify the exact item, grip, target, geometry, physical release and
    // one available unit, including any necessary stack split and custody
    // transition. Commit the handoff, applicable slot or exact already-paid
    // child, event and receipt atomically.
    // Outcome authority must verify the actual release, not current grip.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeThrownReleaseRequest request);
}

// Verify the actual committed ordered release/closure/custody history,
// exact successor holding and currently occupied grip. No free recovery,
// regrip, new item or omitted cost is inferred by the planner.
internal interface INativeThrownFlurryAuthority : INativeEquipmentThrownAuthority
{
    bool AuthorizesFlurryContinuity(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeVerifiedEquipmentItem item, NativeThrownReleaseRequest request);
}

internal interface INativeEntanglingOutcomeAuthority : INativeCombatAttackAuthority,
    INativeCombatEventAuthority, INativeConditionOccurrenceAuthority
{
    // Verify the actual unconsumed release, source and original training,
    // current target/anatomy/geometry and size exception, dice and applicable
    // modifiers, condition immunity and exact released equipment occurrence.
    // Commit event, condition, custody binding and consumed receipt together.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeConditionOccurrenceSnapshot conditions,
        NativeEntanglingOutcomeRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    private static bool EntanglingSizeEligible(int wielder, NativeEntanglingEligibility eligibility) =>
        eligibility.SuitableAnatomy && NativeCombatSize.Index(eligibility.TargetSizeId) is int target &&
        (eligibility.VerifiedSizeException || (long)target - wielder <= 1);

    internal NativeEntanglingOutcomePlan PlanEntanglingOutcome(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeConditionOccurrenceSnapshot conditions,
        NativeEntanglingOutcomeRequest request, INativeEntanglingOutcomeAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEntanglingOutcomePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            conditions.ScopeId != actor.EncounterId || conditions.Roots is null ||
            r.Release is not { Entangling: { } control, ThrownWeapon: { } weapon } release ||
            release.Ammunition is not null || release.SharedDelivery is not null || release.Child is not null ||
            release.DamageType is not null || release.Defense != "touch" || release.ProfileId != "entangle" ||
            release.Precision is not null ||
            release.EncounterId != actor.EncounterId || release.ActorId != actor.ActorId ||
            !ValidId(release.AttackEventId) || !ValidId(release.SourceId) || !ValidId(release.TargetId) ||
            release.TargetId == actor.ActorId || !ValidId(release.ReleaseCommandId) ||
            !ValidId(release.ReleaseEvidenceId) || weapon.OperationId == Guid.Empty ||
            !ValidId(weapon.HoldingId) || weapon.ExpectedHoldingRevision < 0 || !ValidId(weapon.ReleasedOccurrenceId) ||
            control.Eligibility is null || !EntanglingSizeEligible(control.WielderSizeIndex, control.Eligibility) ||
            r.Attack is not { } attack || attack.EncounterId != actor.EncounterId ||
            attack.EventId != release.AttackEventId || attack.AttackerId != actor.ActorId ||
            attack.DefenderId != release.TargetId || attack.SourceId != release.SourceId ||
            attack.AttackKind != "ranged" || attack.DefenseProfile != NativeDefenseProfile.Touch ||
            attack.Training is not { Kind: NativeCombatAttackSourceKind.Weapon } || attack.OffensiveGrant is not null ||
            NativeCombatSize.Index(attack.AttackerSizeId) != control.WielderSizeIndex ||
            NativeCombatSize.Index(attack.DefenderSizeId) != NativeCombatSize.Index(control.Eligibility.TargetSizeId) ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != release.AttackEventId ||
            !ValidId(checkpoint.CommandId))
            return Fail("invalid-input", "Exact committed nondamaging Touch attack and applicable control evidence required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision ||
            conditions.Revision != r.ExpectedConditionRevision)
            return Fail("stale-revision", "Activity, event or condition state changed.");
        if (conditions.RulesetId != catalog.RulesetId || conditions.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native condition catalog required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.Opening.ActivityId != release.AttackEventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != release.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Only the exact released unresolved control attack can settle.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { release.AttackEventId, release.ReleaseCommandId, release.ReleaseEvidenceId,
            checkpoint.CommandId }.Any(x => !ids.Add(x)) ||
            r.ConditionEventId is not null && (!ValidId(r.ConditionEventId) || !ids.Add(r.ConditionEventId)))
            return Fail("invalid-input", "Distinct release, outcome and condition receipts required.");
        if (!authority.Authorizes(catalog, actor, events, conditions, r))
            return Fail("unauthorized", "Actual committed control release and consequences not verified.");
        if (release.Qualification == NativeCombatWeaponQualification.Unknown || attack.Training.WeaponQualification != release.Qualification)
            return Fail("qualification-required", "Use the actual released control weapon's verified training.");
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status != "resolved" || rolled.Attack?.Hit is not bool hit)
            return Fail(rolled.Status, rolled.Reason ?? "Control attack unresolved; exceptional critical behavior is not inferred.");
        if (hit != (r.ConditionEventId is not null))
            return Fail("invalid-input", "Only a successful control hit applies an exact condition occurrence.");
        NativeConditionOccurrencePlan? received = null;
        NativeEntanglingBinding? binding = null;
        if (hit)
        {
            if (rolled.Training?.ProficiencyModifier is not int pm || pm < 0 || pm > int.MaxValue - 10)
                return Fail("invalid-input", "Original verified proficiency modifier required.");
            received = NativeConditionOccurrenceResolution.Plan(catalog, conditions,
                new(r.ConditionEventId!, conditions.ScopeId, conditions.Revision,
                    [new NativeConditionOccurrenceChange(new(release.TargetId, "condition.entangled", release.AttackEventId), true)]),
                authority);
            if (received.Status != "resolved" || received.Snapshot is null)
                return Fail(received.Status, received.Reason ?? "Entangled receiving rejected.");
            binding = new(actor.EncounterId, release.AttackEventId, actor.ActorId, release.TargetId,
                weapon.ReleasedOccurrenceId, weapon.OperationId, 10 + pm);
        }
        var advanced = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return Fail(advanced.Status, advanced.Reason ?? "Control completion rejected.");
        return new("resolved", advanced.State, rolled, received, binding, weapon.OperationId);
    }

    internal NativeProjectileReleasePlan PlanThrownRelease(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, NativeThrownReleaseRequest request,
        INativeEquipmentThrownAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeProjectileReleasePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        bool constituent = r.Technique is not null;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || !ValidId(r.TargetId) || r.TargetId == actor.ActorId ||
            r.Source is not { DistanceFeet: >= 0 } source ||
            CategoryOf(source.EquipmentTypeId) != "weapon" ||
            r.Commitment is not { Kind: NativeCombatActivityKind.IndividualAttack } pay ||
            (constituent ? pay.Payment != NativeCombatPayment.None || pay.AttackSequenceId is not null ||
                r.Entangling is not null : pay.Payment != NativeCombatPayment.AttackSlot || !ValidId(pay.AttackSequenceId)) ||
            pay.EncounterId != actor.EncounterId ||
            pay.ActorId != actor.ActorId || pay.TurnId != actor.TurnId || !ValidId(pay.EventId) ||
            !ValidId(pay.SourceId) || pay.OffensiveProcedureId is not null || pay.OffensiveTargetId is not null ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != pay.EventId ||
            !ValidId(checkpoint.CommandId) || !ValidId(checkpoint.EvidenceId) ||
            new[] { pay.EventId, checkpoint.CommandId, checkpoint.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            r.Weapon is not { } weapon || weapon.OperationId == Guid.Empty ||
            !ValidId(weapon.HoldingId) || weapon.HoldingId != item.HoldingId ||
            weapon.ExpectedHoldingRevision < 0 || !ValidId(weapon.ReleasedOccurrenceId) ||
            r.Occupation is not { } occupation || occupation.EncounterId != actor.EncounterId ||
            occupation.EventId != pay.EventId || occupation.ActorId != actor.ActorId ||
            occupation.HoldingIds is null || !occupation.HoldingIds.Contains(item.HoldingId, StringComparer.Ordinal) ||
            occupation.LimbIds is null || occupation.LimbIds.Count < source.HandsUsed)
            return Fail("invalid-input", "Exact ordinary thrown attack and single physical release required.");
        if (actor.Revision != pay.ExpectedRevision || events.Revision != checkpoint.ExpectedRevision ||
            weapon.ExpectedHoldingRevision != item.Revision)
            return Fail("stale-revision", "Activity, event or holding state changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != pay.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != pay.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Release only in the exact unresolved Before window.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        NativeStandardEquipmentAttackResult profile;
        NativeEquipmentTechniqueChild? child = null;
        bool control = false;
        if (r.Technique is { } technique)
        {
            var checkedChild = ValidateTechniqueChild(actor, events, projection, item, technique.Commitment,
                technique.Child, technique.SettledChildEventIds, technique.CommittedUses, pay.ExpectedRevision,
                source, checkpoint, projectileRelease: true, prefix: technique.Prefix);
            if (checkedChild.Status != "resolved" || checkedChild.Profile is not { } current)
                return Fail(checkedChild.Status, checkedChild.Reason ?? "Constituent validation rejected.");
            child = technique.Child;
            bool flurry = child.TraitId == "trait.equipment.flurry";
            if (child.TraitId is not ("trait.equipment.hamstring" or "trait.equipment.reeling-blow" or "trait.equipment.flurry") ||
                child.ChildEventId != pay.EventId || child.TraitId != pay.SourceId ||
                (!flurry && (child.StepIndex != 0 || child.HoldingRevision != item.Revision ||
                    child.Step.OmitPositiveAbilityDamage || r.FlurryHistory is not null)) ||
                child.Step.TargetId != r.TargetId || child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack ||
                child.Step.SharesPriorProjectile || child.Step.IncomingDamageCap is not null ||
                technique.CommittedUses.Any(x => x.OperationId == weapon.OperationId))
                return Fail("invalid-input", "Exact paid damaging thrown child and distinct release operation required.");
            if (flurry)
            {
                if (current.Handling?.Handling != NativeEquipmentHandlingCategory.Light ||
                    child.Step.OmitPositiveAbilityDamage != (child.StepIndex > 0))
                    return Fail("ineligible", "Flurry requires the currently Light source and its declared ability treatment.");
                if (!ValidThrownFlurryHistory(child, weapon, r.FlurryHistory, events.Revision, technique.Commitment.Children))
                    return Fail("invalid-input", "Exact completed thrown Flurry prefix and successor custody required.");
                if (authority is not INativeThrownFlurryAuthority flurryAuthority ||
                    !flurryAuthority.AuthorizesFlurryContinuity(catalog, actor, events, item, r))
                    return Fail("unauthorized", "Actual Flurry release and custody continuity not verified.");
            }
            profile = current;
        }
        else
        {
            if (r.FlurryHistory is not null)
                return Fail("invalid-input", "Flurry history belongs only to an exact paid constituent.");
            var selected = ResolveVerifiedItemAttackProfile(projection, item, source);
            if (selected.Status is not ("resolved" or "control-effect-integration-pending") ||
                selected.Profile is not { } current)
                return Fail(selected.Status, "Current thrown profile unavailable.");
            profile = current;
            control = selected.Status == "control-effect-integration-pending";
        }
        if (profile.Delivery != "thrown" || profile.Ammunition is not null ||
            profile.ProfileId is not { } profileId ||
            (profile.DistanceBand != "normal" && (control || profile.DistanceBand != "long")) ||
            (control ? profile.EffectTraitId != "trait.equipment.entangling" || profileId != "entangle" ||
                profile.Defense != "touch" || profile.DamageType is not null || r.Entangling is null
                : profile.EffectTraitId is not null || profile.DamageType is null ||
                profile.Defense is not ("normal" or "touch") || r.Entangling is not null))
            return Fail("adjudication-required", "Only approved in-range damaging or normal-range Entangled Touch delivery is integrated.");
        if (r.Entangling is { } eligibility && !EntanglingSizeEligible(source.SizeIndex, eligibility))
            return Fail("ineligible", "Control target requires suitable anatomy and applicable size eligibility.");
        var precision = ValidateReleasedPrecision(actor, events, projection, item, source, r.TargetId,
            pay.EventId, profile, r.Precision, constituent || control, authority);
        if (precision.Status != "resolved") return Fail(precision.Status, "Exact eligible Deadeye declaration required.");
        if (precision.Grant?.Use.OperationId == weapon.OperationId)
            return Fail("duplicate-event", "Weapon release cannot reuse a mastery receipt.");
        var damageType = profile.DamageType;
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, r))
            return Fail("unauthorized", "Actual single weapon release and commitment not verified.");
        var committed = NativeCombatCommitmentResolution.Plan(actor, events, pay, checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Ordinary attack commitment rejected.");
        return new("resolved", committed.Activity, committed.Events,
            new(actor.EncounterId, actor.ActorId, pay.EventId, pay.SourceId, r.TargetId,
                checkpoint.EvidenceId!, checkpoint.CommandId, profileId, profile.Defense, damageType,
                null, profile.NormalRangeFeet, Child: child, ThrownWeapon: weapon,
                Entangling: r.Entangling is { } eligible ? new(source.SizeIndex, eligible) : null,
                Precision: precision.Grant, CloseQuartersCombatQualified: !control && HasCloseQuartersCombat(profile),
                LongRange: profile.DistanceBand == "long", Qualification: AttackQualification(profile),
                FlurryHistory: r.FlurryHistory is null ? null : Array.AsReadOnly(r.FlurryHistory.ToArray())));
    }

    // All prior children must be actually completed and closed, and the
    // custody owner must establish the exact intervening successor revision.
    // The same declared holding may contain a newly drawn unit or a recovered
    // unit only when the owner verifies the real physical transition.
    private static bool ValidThrownFlurryHistory(NativeEquipmentTechniqueChild child,
        NativeThrownWeaponRelease weapon, IReadOnlyList<NativeThrownFlurryContinuity>? history,
        long eventRevision, IReadOnlyList<NativeEquipmentTechniqueChild>? declared = null)
    {
        if (child.TraitId != "trait.equipment.flurry" || child.StepIndex is < 0 or > 2 ||
            child.HoldingId != weapon.HoldingId || child.HoldingRevision > weapon.ExpectedHoldingRevision ||
            child.Step.OmitPositiveAbilityDamage != (child.StepIndex > 0))
            return false;
        if (child.StepIndex == 0)
            return (history is null || history.Count == 0) && child.HoldingRevision == weapon.ExpectedHoldingRevision;
        if (history is null || history.Count != child.StepIndex) return false;
        var operationIds = new HashSet<Guid> { child.ParentOperationId, weapon.OperationId };
        if (operationIds.Count != 2) return false;
        var evidence = new HashSet<string>(StringComparer.Ordinal) { child.ChildEventId, child.DeclarationEventId };
        long expectedHolding = child.HoldingRevision;
        long lastEventRevision = -1;
        for (int i = 0; i < history.Count; i++)
        {
            if (history[i] is not { Release: { Child: { } priorChild, ThrownWeapon: { } prior } released,
                    Completed: { Projectile: { Status: "resolved", Events: { } terminal } result,
                        ClosedEvent: { Phase: NativeCombatEventPhase.After, Outcome: NativeCombatEventOutcome.Completed,
                            NeedsReevaluation: false } closed } completed } h ||
                priorChild.ParentOperationId != child.ParentOperationId || priorChild.DeclarationEventId != child.DeclarationEventId ||
                priorChild.ActorId != child.ActorId || priorChild.HoldingId != child.HoldingId ||
                priorChild.HoldingRevision != child.HoldingRevision || priorChild.TraitId != child.TraitId ||
                priorChild.StepIndex != i || declared is not null && (declared.Count <= i || declared[i] != priorChild) ||
                released.ActorId != child.ActorId || released.AttackEventId != priorChild.ChildEventId ||
                released.SourceId != child.TraitId || released.TargetId != priorChild.Step.TargetId ||
                released.ProfileId != child.Step.ProfileId || released.Ammunition is not null || released.SharedDelivery is not null ||
                prior.HoldingId != child.HoldingId || prior.ExpectedHoldingRevision != expectedHolding ||
                !ValidId(prior.ReleasedOccurrenceId) || prior.OperationId == Guid.Empty || !operationIds.Add(prior.OperationId) ||
                completed.Child != priorChild || result.ConsumedChild != priorChild || result.ConsumedReleaseOperationId != prior.OperationId ||
                terminal.EncounterId != released.EncounterId || terminal.Revision <= lastEventRevision || terminal.Revision >= eventRevision ||
                terminal.Stack?.LastOrDefault() != closed || closed.Opening.ActivityId != priorChild.ChildEventId ||
                closed.Opening.ParentId != child.DeclarationEventId || closed.Opening.ActorId != child.ActorId ||
                closed.Opening.SourceId != child.TraitId || h.NextHoldingRevision <= expectedHolding ||
                new[] { priorChild.ChildEventId, released.ReleaseEvidenceId, released.ReleaseCommandId,
                    completed.CloseCommandId, completed.CloseEvidenceId, h.CustodyReceiptId }
                    .Any(id => !ValidId(id) || !evidence.Add(id)))
                return false;
            expectedHolding = h.NextHoldingRevision;
            lastEventRevision = terminal.Revision;
        }
        return expectedHolding == weapon.ExpectedHoldingRevision;
    }

    internal NativeProjectileReleasePlan PlanProjectileRelease(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples,
        NativeProjectileReleaseRequest request, INativeEquipmentProjectileAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(grapples);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeProjectileReleasePlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        bool constituent = r.Technique is not null;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            actor.EncounterId != grapples.EncounterId || !ValidId(r.TargetId) || r.TargetId == actor.ActorId ||
            r.Source is not { DistanceFeet: >= 0 } ||
            r.Commitment is not { Kind: NativeCombatActivityKind.IndividualAttack } pay ||
            (constituent ? pay.Payment != NativeCombatPayment.None || pay.AttackSequenceId is not null ||
                r.UseSpeedLoader || r.UseSteadyLoader
                : pay.Payment != NativeCombatPayment.AttackSlot || !ValidId(pay.AttackSequenceId)) ||
            pay.EncounterId != actor.EncounterId || pay.ActorId != actor.ActorId ||
            pay.TurnId != actor.TurnId ||
            !ValidId(pay.EventId) || !ValidId(pay.SourceId) ||
            pay.OffensiveProcedureId is not null || pay.OffensiveTargetId is not null ||
            r.Checkpoint is not { Operation: NativeCombatEventOperation.Provisional } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != pay.EventId ||
            !ValidId(checkpoint.CommandId) || !ValidId(checkpoint.EvidenceId) ||
            new[] { pay.EventId, checkpoint.CommandId, checkpoint.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            r.Ammunition is not { } context || context.ActorId != actor.ActorId ||
            context.AttackEventId != pay.EventId ||
            r.Occupation is not { } occupation || occupation.EncounterId != actor.EncounterId ||
            occupation.EventId != pay.EventId || occupation.ActorId != actor.ActorId ||
            occupation.HoldingIds is null || !occupation.HoldingIds.Contains(item.HoldingId, StringComparer.Ordinal) ||
            occupation.LimbIds is null || occupation.LimbIds.Count < r.Source.HandsUsed)
            return Fail("invalid-input", "Exact ordinary paid projectile release and occupation evidence required.");
        if (actor.Revision != pay.ExpectedRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
            frame.Opening.ActivityId != pay.EventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != pay.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity)
            return Fail("invalid-timing", "Release only in the exact unresolved Before window.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack first.");

        NativeStandardEquipmentAttackResult profile;
        NativeEquipmentTechniqueChild? child = null;
        if (r.Technique is { } technique)
        {
            var checkedChild = ValidateTechniqueChild(actor, events, projection, item, technique.Commitment,
                technique.Child, technique.SettledChildEventIds, technique.CommittedUses, pay.ExpectedRevision,
                r.Source, checkpoint, projectileRelease: true, prefix: technique.Prefix);
            if (checkedChild.Status != "resolved" || checkedChild.Profile is not { } current)
                return Fail(checkedChild.Status, checkedChild.Reason ?? "Constituent validation rejected.");
            child = technique.Child;
            if (child.TraitId is not ("trait.equipment.hail-of-ammunition" or "trait.equipment.piercing-shot" or
                "trait.equipment.hamstring" or "trait.equipment.reeling-blow" or "trait.equipment.concentrated-shot" or
                "trait.equipment.suppressive-shot") ||
                child.ChildEventId != pay.EventId || child.TraitId != pay.SourceId ||
                child.Step.TargetId != r.TargetId || child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack ||
                child.Step.SharesPriorProjectile || child.Step.IncomingDamageCap is not null ||
                child.Step.OmitPositiveAbilityDamage)
                return Fail("adjudication-required", "Use the exact authorized independent projectile child.");
            if (child.TraitId == "trait.equipment.concentrated-shot" &&
                (child.StepIndex != 0 || technique.Commitment.Children is not { Count: 1 } ||
                 technique.Commitment.Technique?.OrdinaryAttackCommitment is not
                    { Verified: true, OpportunityIds: { Count: 2 } } ||
                 current.Dice is not { Count: > 0, Sides: > 0 } baseDice ||
                 child.Step.UnescalatedSupplementalDiceOnHit != baseDice ||
                 child.Step.SupplementalDamageType != current.DamageType))
                return Fail("invalid-input", "Exact paid single attack and current selected base dice required.");
            if (child.TraitId == "trait.equipment.suppressive-shot" &&
                (child.StepIndex != 0 || technique.Commitment.Children is not { Count: 1 } ||
                 technique.Commitment.Technique?.OrdinaryAttackCommitment is not
                    { Verified: true, OpportunityIds: { Count: 1 } }))
                return Fail("invalid-input", "Exact paid single ordinary suppression attack required.");
            if (child.TraitId != "trait.equipment.concentrated-shot" &&
                (child.Step.UnescalatedSupplementalDiceOnHit is not null || child.Step.SupplementalDamageType is not null))
                return Fail("invalid-input", "Unexpected supplemental component on this constituent.");
            if (technique.CommittedUses.Any(x => x.OperationId == context.OperationId))
                return Fail("invalid-ammunition-context", "Ammunition expenditure identity must be distinct from mastery receipts.");
            profile = current;
        }
        else
        {
            var selected = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
            if (selected.Status != "resolved" || selected.Profile is not { } current)
                return Fail(selected.Status, "Current projectile profile unavailable.");
            profile = current;
        }
        if (profile.Delivery != "projectile" || profile.Ammunition is null ||
            profile.EffectTraitId is not null || profile.ProfileId is not { } profileId ||
            profile.DamageType is not { } damageType || profile.Defense is not ("normal" or "touch"))
            return Fail("adjudication-required", "Use a specialized nonordinary delivery receiver.");
        if (profile.DistanceBand != "normal" && (profile.DistanceBand != "long" ||
            child?.TraitId is "trait.equipment.hail-of-ammunition" or "trait.equipment.piercing-shot" or "trait.equipment.suppressive-shot"))
            return Fail("adjudication-required", "Specialized delivery retains its normal-range restriction.");
        var precision = ValidateReleasedPrecision(actor, events, projection, item, r.Source, r.TargetId,
            pay.EventId, profile, r.Precision, constituent, authority);
        if (precision.Status != "resolved") return Fail(precision.Status, "Exact eligible Deadeye declaration required.");
        if (precision.Grant?.Use.OperationId == context.OperationId)
            return Fail("duplicate-event", "Ammunition release cannot reuse a mastery receipt.");
        var ammunition = StageAmmunition(projection, item, r.Source, context,
            r.UseSpeedLoader ? NativeEquipmentAmmunitionOperation.SpeedLoadAndFire :
                NativeEquipmentAmmunitionOperation.Fire, useSteadyLoader: r.UseSteadyLoader);
        if (ammunition.Status != "staged" || ammunition.Before is null || ammunition.After is null ||
            ammunition.ProjectilesExpended <= 0 || !ammunition.RequiresAttackCommitment ||
            ammunition.AttackEventId != pay.EventId || ammunition.ProfileId != profileId ||
            child?.TraitId == "trait.equipment.piercing-shot" && ammunition.ProjectilesExpended != 1)
            return Fail(ammunition.Status == "staged" ? "invalid-input" : ammunition.Status,
                "Exact ordinary projectile expenditure unavailable.");
        if (ammunition.SupplyBefore is { } supply &&
            !occupation.HoldingIds.Contains(supply.HoldingId, StringComparer.Ordinal))
            return Fail("invalid-input", "Include the actual ammunition supply in occupation evidence.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved")
            return Fail(available.Status, available.Reason ?? "Required equipment or limbs unavailable.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, grapples, r, ammunition))
            return Fail("unauthorized", "Actual source, release and complete expenditure not verified.");
        var committed = NativeCombatCommitmentResolution.Plan(actor, events, pay, checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Ordinary attack commitment rejected.");
        return new("resolved", committed.Activity, committed.Events,
            new(actor.EncounterId, actor.ActorId, pay.EventId, pay.SourceId, r.TargetId,
                checkpoint.EvidenceId!, checkpoint.CommandId, profileId, profile.Defense, damageType, ammunition,
                profile.NormalRangeFeet, child, Precision: precision.Grant,
                CloseQuartersCombatQualified: HasCloseQuartersCombat(profile), LongRange: profile.DistanceBand == "long",
                Qualification: AttackQualification(profile)));
    }


    internal NativeProjectileReleasePlan PlanProjectileContinuation(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeProjectileContinuationRequest request,
        INativeEquipmentProjectileAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeProjectileReleasePlan Fail(string status, string reason) => new(status, Reason: reason);
        const string trait = "trait.equipment.piercing-shot";
        var r = request;
        if (r.Technique is not { } technique || r.Checkpoint is not { } checkpoint ||
            r.PriorRelease is not { Child: { } first, Ammunition: { } spent } original ||
            r.PriorOutcome is not { Status: "resolved", ConsumedChild: { } consumed,
                Attack: { Attack: { Hit: bool } }, Events: { } priorEvents } outcome ||
            original.SharedDelivery is not null || original.ThrownWeapon is not null || original.Entangling is not null || original.EncounterId != actor.EncounterId ||
            original.ActorId != actor.ActorId || original.SourceId != trait ||
            spent.Status != "staged" || spent.ProjectilesExpended != 1 ||
            !spent.RequiresAttackCommitment || spent.OperationId == Guid.Empty ||
            spent.AttackEventId != original.AttackEventId || spent.ActorId != actor.ActorId ||
            spent.ProfileId != original.ProfileId || spent.Before is null || spent.After is null ||
            outcome.ConsumedReleaseOperationId != spent.OperationId || consumed != first ||
            priorEvents.EncounterId != actor.EncounterId ||
            priorEvents.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.After,
                Outcome: NativeCombatEventOutcome.Completed } firstFrame ||
            firstFrame.Opening.ActivityId != original.AttackEventId ||
            firstFrame.Opening.ActorId != actor.ActorId || firstFrame.Opening.SourceId != trait ||
            original.NormalRangeFeet is not decimal normal || normal <= 0 ||
            original.Defense is not ("normal" or "touch") || !ValidId(original.DamageType) ||
            r.DistanceFeet < 0 || r.DistanceFeet > normal ||
            r.ContinuationOperationId == Guid.Empty || r.ContinuationOperationId == spent.OperationId ||
            !ValidId(checkpoint.CommandId) || !ValidId(checkpoint.EvidenceId))
            return Fail("invalid-input", "Exact committed single projectile, first terminal receipt and normal-range continuation required.");
        var envelope = ValidateTechniqueChildEnvelope(actor, events, technique.Commitment, technique.Child,
            technique.SettledChildEventIds, technique.CommittedUses, r.ExpectedActivityRevision, checkpoint, true,
            prefix: technique.Prefix);
        if (envelope.Status != "resolved")
            return Fail(envelope.Status, envelope.Reason ?? "Constituent validation rejected.");
        var child = technique.Child;
        if (technique.Commitment.Children is not { Count: 2 } children || children[0] != first ||
            child.StepIndex != 1 || child.TraitId != trait || first.TraitId != trait ||
            first.StepIndex != 0 || first.Step.SharesPriorProjectile ||
            first.Step.Kind != NativeEquipmentTechniqueStepKind.Attack ||
            child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack ||
            !child.Step.SharesPriorProjectile || !child.Step.OmitPositiveAbilityDamage ||
            child.Step.IncomingDamageCap is not null || original.AttackEventId != first.ChildEventId ||
            original.TargetId != first.Step.TargetId || child.Step.TargetId == original.TargetId ||
            child.Step.ProfileId != original.ProfileId || first.Step.ProfileId != original.ProfileId ||
            technique.Commitment.Technique!.Source!.DamageType != original.DamageType ||
            technique.CommittedUses.Any(x => x.OperationId == r.ContinuationOperationId))
            return Fail("invalid-input", "Only the exact second aligned Piercing Shot target shares the original projectile.");
        if (new[] { child.DeclarationEventId, first.ChildEventId, child.ChildEventId, original.ReleaseCommandId,
            original.ReleaseEvidenceId, checkpoint.CommandId, checkpoint.EvidenceId }.Distinct(StringComparer.Ordinal).Count() != 7)
            return Fail("invalid-input", "Distinct delivery and continuation receipts required.");
        if (!authority.Authorizes(catalog, actor, events, r))
            return Fail("unauthorized", "Actual prior projectile, first outcome and unobstructed continuation not verified.");
        // Mark the separate attack attempt under the already paid parent.
        // The projectile is already in flight; do not stage ammunition again.
        var committed = NativeCombatCommitmentResolution.Plan(actor, events,
            new(child.ChildEventId, actor.Revision, actor.EncounterId, actor.ActorId,
                actor.TurnId, trait, NativeCombatActivityKind.IndividualAttack), checkpoint, authority, authority);
        if (committed.Status != "resolved" || committed.Activity is null || committed.Events is null)
            return Fail(committed.Status, committed.Reason ?? "Continuation commitment rejected.");
        return new("resolved", committed.Activity, committed.Events,
            new(actor.EncounterId, actor.ActorId, child.ChildEventId, trait, child.Step.TargetId,
                checkpoint.EvidenceId!, checkpoint.CommandId, original.ProfileId, original.Defense, original.DamageType,
                null, normal, child, new(first.ChildEventId, spent.OperationId, r.ContinuationOperationId),
                CloseQuartersCombatQualified: original.CloseQuartersCombatQualified, Qualification: original.Qualification));
    }

    private static NativeCombatWeaponQualification AttackQualification(NativeStandardEquipmentAttackResult profile) =>
        profile.Training?.Coverage.TrainingLevel is int level
            ? level >= 1 ? NativeCombatWeaponQualification.Proficient : NativeCombatWeaponQualification.Nonproficient
            : NativeCombatWeaponQualification.Unknown;

    private static bool HasCloseQuartersCombat(NativeStandardEquipmentAttackResult profile) =>
        profile.Training?.Traits.Traits.Any(t =>
            t.TraitId == "trait.equipment.close-quarters-combat" && t.Status == "available") == true;

    // The caller loads the actual paid release and independently verifies the
    // live geometry and any other source exceptions before the shared roll.
    // Do not use current equipment after release or alter a historical roll.
    internal static NativeVerifiedCombatAttackRequest? ComposeReleasedRangedPenalties(
        NativeProjectileReleaseReceipt release, NativeVerifiedCombatAttackRequest attack)
    {
        if (release.EncounterId != attack.EncounterId || release.ActorId != attack.AttackerId ||
            release.AttackEventId != attack.EventId || release.TargetId != attack.DefenderId ||
            release.SourceId != attack.SourceId || attack.AttackKind != "ranged" ||
            attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon || release.Entangling is not null)
            return null;
        var position = attack.PositionFacts ?? new NativeAttackPositionFacts();
        var penalties = position.RangedPenalties ?? new NativeRangedAttackPenaltyFacts();
        return attack with { PositionFacts = position with { RangedPenalties = penalties with {
            LongRange = release.LongRange,
            SuppressCloseRangePenalty = penalties.SuppressCloseRangePenalty ||
                release.CloseQuartersCombatQualified && penalties.HostileMeleeThreat
        } } };
    }

    internal NativeProjectileHitPlan VerifyProjectileHit(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeProjectileHitRequest request, INativeEquipmentProjectileAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(magic);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeProjectileHitPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || !NativeHealthResolution.Valid(health) ||
            !NativeMagicalPersistence.Valid(magic) || actor.EncounterId != events.EncounterId ||
            r.Release is not { } release || release.EncounterId != actor.EncounterId ||
            release.ActorId != actor.ActorId || !ValidId(release.AttackEventId) || !ValidId(release.SourceId) ||
            !ValidId(release.TargetId) || release.TargetId == actor.ActorId || !ValidId(release.ProfileId) ||
            !ValidId(release.ReleaseEvidenceId) || !ValidId(release.ReleaseCommandId) || !ValidId(release.DamageType) ||
            release.Defense is not ("normal" or "touch") || release.Entangling is not null ||
            (release.Child is { } child && (child.ChildEventId != release.AttackEventId ||
                child.ActorId != release.ActorId || child.TraitId != release.SourceId ||
                child.Step.TargetId != release.TargetId || child.Step.ProfileId != release.ProfileId ||
                child.Step.Kind != NativeEquipmentTechniqueStepKind.Attack ||
                child.Step.IncomingDamageCap is not null ||
                child.Step.SharesPriorProjectile != (release.SharedDelivery is not null))) ||
            r.Attack is not { } attack || attack.EncounterId != actor.EncounterId ||
            attack.EventId != release.AttackEventId || attack.AttackerId != actor.ActorId ||
            attack.DefenderId != release.TargetId || attack.SourceId != release.SourceId ||
            attack.AttackKind != "ranged" || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.OffensiveGrant is not null ||
            (release.Defense == "normal" ? attack.DefenseProfile != NativeDefenseProfile.Normal :
                attack.DefenseProfile != NativeDefenseProfile.Touch) ||
            r.Resolution is not { Operation: NativeCombatEventOperation.Resolve, Outcome: NativeCombatEventOutcome.Completed } checkpoint ||
            checkpoint.EncounterId != actor.EncounterId || checkpoint.ActivityId != release.AttackEventId ||
            !ValidId(checkpoint.CommandId))
            return Fail("invalid-input", "Exact committed projectile release and matching attack required.");
        if (release.Qualification == NativeCombatWeaponQualification.Unknown || attack.Training.WeaponQualification != release.Qualification)
            return Fail("qualification-required", "Use the actual released weapon's verified training.");
        // Receive the exact already-composed roll, never silently rewrite it
        // during damage settlement. Other independently verified exceptions
        // remain the shared attack authority's responsibility.
        var ranged = attack.PositionFacts?.RangedPenalties;
        if ((ranged?.LongRange ?? false) != release.LongRange ||
            release.CloseQuartersCombatQualified && ranged is { HostileMeleeThreat: true, SuppressCloseRangePenalty: false })
            return Fail("invalid-input", "Committed ranged roll must retain the release range and applicable mastery suppression.");
        bool concentrated = release.Child?.TraitId == "trait.equipment.concentrated-shot";
        if (concentrated)
        {
            if (release.Child is not { StepIndex: 0, Step: { OmitPositiveAbilityDamage: false,
                UnescalatedSupplementalDiceOnHit: { Count: > 0, Sides: > 0 }, SupplementalDamageType: { } type } } ||
                type != release.DamageType || release.SharedDelivery is not null || release.ThrownWeapon is not null)
                return Fail("invalid-input", "Exact single concentrated projectile and supplemental component required.");
        }
        else if (r.ConcentratedDamage is not null || release.Child?.Step.UnescalatedSupplementalDiceOnHit is not null ||
            release.Child?.Step.SupplementalDamageType is not null)
            return Fail("invalid-input", "Supplemental composition belongs only to Concentrated Shot.");
        Guid operationId;
        if (release.ThrownWeapon is { } thrown)
        {
            if (release.Ammunition is not null || release.SharedDelivery is not null ||
                (release.Child is { } thrownChild && (thrownChild.TraitId is not
                    ("trait.equipment.hamstring" or "trait.equipment.reeling-blow" or "trait.equipment.flurry") ||
                    (thrownChild.TraitId == "trait.equipment.flurry"
                        ? !ValidThrownFlurryHistory(thrownChild, thrown, release.FlurryHistory, events.Revision)
                        : thrownChild.StepIndex != 0 || thrownChild.Step.OmitPositiveAbilityDamage ||
                          thrownChild.HoldingId != thrown.HoldingId ||
                          thrownChild.HoldingRevision != thrown.ExpectedHoldingRevision || release.FlurryHistory is not null) ||
                    thrownChild.ParentOperationId == thrown.OperationId)) ||
                (release.Child is null && release.FlurryHistory is not null) ||
                thrown.OperationId == Guid.Empty || !ValidId(thrown.HoldingId) ||
                thrown.ExpectedHoldingRevision < 0 || !ValidId(thrown.ReleasedOccurrenceId))
                return Fail("invalid-input", "Thrown delivery requires exactly one physical weapon release and any exact authorized damaging child.");
            operationId = thrown.OperationId;
        }
        else if (release.SharedDelivery is { } shared)
        {
            if (release.FlurryHistory is not null || release.Ammunition is not null ||
                release.Child is not { TraitId: "trait.equipment.piercing-shot", StepIndex: 1,
                    Step: { SharesPriorProjectile: true, OmitPositiveAbilityDamage: true } } ||
                !ValidId(shared.PriorAttackEventId) || shared.PriorAttackEventId == release.AttackEventId ||
                shared.PhysicalOperationId == Guid.Empty || shared.ContinuationOperationId == Guid.Empty ||
                shared.PhysicalOperationId == shared.ContinuationOperationId)
                return Fail("invalid-input", "Exact separate second-target receipt required, without ammunition debit.");
            operationId = shared.ContinuationOperationId;
        }
        else
        {
            if (release.FlurryHistory is not null || release.Ammunition is not { Status: "staged", ProjectilesExpended: > 0,
                    RequiresAttackCommitment: true, Before: { }, After: { } } ammunition ||
                ammunition.OperationId == Guid.Empty || ammunition.ActorId != release.ActorId ||
                ammunition.AttackEventId != release.AttackEventId || ammunition.ProfileId != release.ProfileId)
                return Fail("invalid-input", "Exact committed ammunition release required.");
            operationId = ammunition.OperationId;
        }
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (magic.RulesetId != catalog.RulesetId || magic.Fingerprint != catalog.Fingerprint ||
            attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint)
            return Fail("ruleset-version-mismatch", "Current native catalog required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.Opening.ActivityId != release.AttackEventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != release.SourceId || frame.Opening.Kind != NativeCombatEventKind.Activity ||
            release.Child is { } constituentChild && frame.Opening.ParentId != constituentChild.DeclarationEventId)
            return Fail("invalid-timing", "Only the exact released unresolved projectile attack can settle.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate interrupted attack before outcome settlement.");
        bool requiresRangedHistory = release.LongRange ||
            release.CloseQuartersCombatQualified && ranged is { HostileMeleeThreat: true };
        if (r.HistoricalPrecisionRollReceiptId is not null && (release.Precision is null || r.HistoricalRangedRollReceiptId is not null) ||
            release.Precision is not null && r.HistoricalRangedRollReceiptId is not null)
            return Fail("invalid-input", "Use exactly the applicable historical roll receipt.");
        string? historicalRoll = release.Precision is not null
            ? r.HistoricalPrecisionRollReceiptId : r.HistoricalRangedRollReceiptId;
        if (release.Precision is not null || requiresRangedHistory || historicalRoll is not null)
        {
            if (release.Precision is not null && !ValidReleasedPrecision(release) ||
                authority is not INativeReleasedPrecisionAuthority precisionAuthority)
                return Fail("invalid-input", "Exact released weapon and historical roll authority required.");
            if (!ValidId(historicalRoll) || frame.ProvisionalEvidenceId != historicalRoll)
                return Fail("invalid-timing", "Exact historical released ranged roll required.");
            var history = precisionAuthority.LoadReleasedPrecisionRoll(catalog, actor, events, r);
            if (history is null) return Fail("unauthorized", "Actual committed released precision roll unavailable.");
            if (history is not { Status: "ready-for-owner-commit", Envelope: { } h,
                    Release: { } previous, Roll: { Status: "ready-for-owner-commit",
                        Events: { } old, CommittedAttack: { } adjusted } } ||
                previous != release || adjusted != attack || release.Precision is not null && attack.CriticalThreatMinimum > 19 ||
                old.EncounterId != events.EncounterId || old.Revision > events.Revision ||
                old.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } oldFrame ||
                oldFrame.Opening != frame.Opening || oldFrame.ProvisionalEvidenceId != historicalRoll ||
                h.RulesetId != catalog.RulesetId || h.Fingerprint != catalog.Fingerprint ||
                h.EncounterId != events.EncounterId || h.ActorId != actor.ActorId || h.TargetId != release.TargetId ||
                h.SourceId != release.SourceId || h.ActivityId != release.AttackEventId ||
                h.OperationId != historicalRoll || h.NewReceiptIds is not { Count: 2 } ||
                !h.NewReceiptIds.ToHashSet(StringComparer.Ordinal).SetEquals(new[] { h.OperationId, h.CheckpointId }) ||
                h.OperationId == h.CheckpointId ||
                h.NewReceiptIds.Any(id => !ValidId(id) || id == release.ReleaseCommandId || id == release.ReleaseEvidenceId ||
                    id == release.AttackEventId || id == operationId.ToString("D") ||
                    id == checkpoint.CommandId || id == checkpoint.EvidenceId || id == r.Damage?.Damage.EventId))
                return Fail("invalid-input", "Exact historical adjusted roll and distinct receipts required.");
        }
        // A later authorized provisional checkpoint may replace the release
        // evidence (e.g. before damage). The owner retains the actual release
        // receipt independently of the event's latest provisional evidence.
        var receipts = new HashSet<string>(StringComparer.Ordinal);
        if (new[] { release.AttackEventId, release.ReleaseCommandId, release.ReleaseEvidenceId,
                checkpoint.CommandId }.Any(x => !receipts.Add(x)))
            return Fail("invalid-input", "Distinct release and resolution receipts required.");
        if (!authority.Authorizes(catalog, actor, events, health, magic, r))
            return Fail("unauthorized", "Actual committed release and complete hit consequences not verified.");
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, attack, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required") || rolled.Attack?.Hit is not bool hit)
            return Fail(rolled.Status, rolled.Reason ?? "Attack unresolved.");
        if (hit)
        {
            if (r.Damage is not { Damage: { } d })
                return Fail("damage-required", "Receive exact verified hit damage.");
            if (d.Origin != NativeDamageOriginKind.Attack || d.Attack != attack ||
                !ValidId(d.EventId) || !receipts.Add(d.EventId))
                return Fail("invalid-input", "Damage must match the released attack and use a distinct receipt.");
            if (concentrated)
            {
                var dice = release.Child!.Step.UnescalatedSupplementalDiceOnHit!;
                if (r.AbilityDamage is not null || r.ConcentratedDamage is not { } composition ||
                    composition.OrdinaryDamageBeforeAbility < 0 ||
                    composition.AppliedAbilityModifier != attack.Training.AbilityModifier ||
                    composition.DamageType != release.DamageType ||
                    composition.SupplementalFaces is not { } faces || faces.Count != dice.Count ||
                    faces.Any(face => face < 1 || face > dice.Sides) ||
                    (long)composition.OrdinaryDamageBeforeAbility + composition.AppliedAbilityModifier +
                        faces.Sum(face => (long)face) != d.IncomingDamage)
                    return Fail("invalid-input", "Supply one separately rolled base dice set, exact ordinary component and one ability modifier.");
                if (rolled.Status == "critical-resolution-required")
                {
                    if (d.TypedCritical is not { Groups: { } groups } || d.DamageGroups is null ||
                        d.CriticalChain is null || composition.CriticalSupplementalDiceIndex is not int index)
                        return Fail("adjudication-required", "Receive the actual critical composition and exact once-only supplemental dice entry.");
                    if (groups.Any(g => g is null))
                        return Fail("invalid-input", "Exact typed critical groups required.");
                    var matched = groups.Where(g => g.DamageTypeId == release.DamageType).Take(2).ToArray();
                    if (matched.Length != 1 || matched[0].OnceDice is not { } once ||
                        index < 0 || index >= once.Count || once[index] is not { } extra ||
                        extra.Faces != dice.Sides || extra.Rolls is null || !extra.Rolls.SequenceEqual(faces))
                        return Fail("invalid-input", "Concentrated Shot dice must match the actual once-only typed critical entry.");
                }
                else if (composition.CriticalSupplementalDiceIndex is not null)
                    return Fail("invalid-input", "An ordinary hit has no critical supplemental entry.");
            }
            else if (release.Child?.Step.OmitPositiveAbilityDamage == true)
            {
                var omitted = ValidateOmittedAbilityDamage(rolled, attack, d, r.AbilityDamage, release.DamageType);
                if (omitted is not null)
                    return Fail(omitted, "Omit only positive governing ability damage on the second target in its exact typed composition.");
            }
            else if (r.AbilityDamage is not null)
                return Fail("invalid-input", "No omission-specific damage composition on this attack.");
        }
        else
        {
            if (rolled.Status != "resolved")
                return Fail("critical-resolution-required", "Critical failure requires separate settlement.");
            if (r.Damage is not null || r.AbilityDamage is not null || r.ConcentratedDamage is not null)
                return Fail("invalid-input", "A missed projectile does not authorize hit damage.");
        }
        return new("verified", Attack: rolled, ConsumedReleaseOperationId: operationId, ConsumedChild: release.Child);
    }

    internal NativeProjectileHitPlan PlanProjectileHit(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeHealthState health, NativeMagicLifecycleSnapshot magic,
        NativeProjectileHitRequest request, INativeEquipmentProjectileAuthority authority)
    {
        var verified = VerifyProjectileHit(actor, events, health, magic, request, authority);
        if (verified.Status != "verified") return verified;
        NativeCombatHealthSettlementPlan? damage = null;
        if (request.Damage is { } dr)
        {
            damage = NativeCombatHealthSettlement.PlanDamage(catalog, health, magic, dr, authority);
            if (damage.Status != "resolved" || damage.Health is null || damage.Magic is null)
                return new(damage.Status, Reason: damage.Reason ?? "Hit consequences unresolved.");
        }
        var advanced = NativeCombatEventResolution.Plan(events, request.Resolution, authority);
        if (advanced.Status != "resolved" || advanced.State is null)
            return new(advanced.Status, Reason: advanced.Reason ?? "Projectile completion rejected.");
        return new("resolved", advanced.State, verified.Attack, damage, verified.ConsumedReleaseOperationId,
            ConsumedChild: verified.ConsumedChild);
    }
}
