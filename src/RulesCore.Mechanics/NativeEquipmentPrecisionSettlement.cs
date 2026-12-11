using RulesCore.Content;

namespace RulesCore.Mechanics;

// Exact pre-roll declaration receipt. Store alongside the existing mastery
// use, not in a second turn/attack budget or persistent equipment profile.
internal sealed record NativeEquipmentPrecisionGrant(NativeEquipmentMasteryUse Use,
    string EncounterId, string ProcedureId, string ProcedureSourceId, string TargetId,
    NativeEquipmentMasteryPhase Phase, NativeStandardEquipmentAttackRequest Selection,
    int Magnitude, int? InitialCriticalThreshold = null, string? TechniqueParentId = null);
internal sealed record NativeEquipmentPrecisionCommitmentRequest(string TraitId,
    NativeEquipmentMasteryContext Context, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, NativeCombatEventCommand Resolution,
    IReadOnlyList<NativeEquipmentPrecisionGrant> PriorGrants,
    IReadOnlyList<NativeEquipmentPrecisionGrant>? PriorTechniqueGrants = null,
    NativeEquipmentTechniqueCommitmentPlan? TechniqueCommitment = null,
    NativeEquipmentTechniqueChild? TechniqueChild = null);
internal sealed record NativeEquipmentPrecisionEvidence(IReadOnlyList<NativeEquipmentMasteryUse> CommittedUses,
    IReadOnlyList<NativeEquipmentPrecisionGrant> Grants);
internal sealed record NativeEquipmentPrecisionApplicationRequest(string ProcedureId,
    string TargetId, bool Maneuver, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, long ExpectedEventRevision,
    IReadOnlyList<NativeEquipmentMasteryUse> CommittedUses,
    IReadOnlyList<NativeEquipmentPrecisionGrant> Grants,
    NativeVerifiedCombatAttackRequest? Attack = null);

internal interface INativeEquipmentPrecisionAuthority : INativeCombatEventAuthority, INativeCombatAttackAuthority
{
    // Verify exact actual source, target, actor and declaration before
    // eligibility/roll, no observed dice, current logical refresh, complete
    // committed use and grant history (including maneuver grants and all
    // prior Long Tether declarations of the exact paid technique), and
    // other eligibility/resource obligations. Commit the use/grant with
    // its declaration event. No refund on later interruption.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeEquipmentPrecisionCommitmentRequest request);

    // Verify current selected procedure, complete exact committed grants,
    // no prior roll/eligibility settlement, live source and geometry,
    // actual other critical threshold (excluding Deadeye), attack payment,
    // dice, range effects, ammunition if applicable and all other source
    // requirements. Record the eligible procedure/roll once with its
    // adjusted input; later damage uses that same actual attack request.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeEquipmentPrecisionApplicationRequest request);
}
internal sealed record NativeEquipmentPrecisionCommitmentPlan(string Status,
    NativeCombatEventState? Events = null, NativeEquipmentPrecisionGrant? Grant = null,
    string? Reason = null);
internal sealed record NativeEquipmentPrecisionApplicationPlan(string Status,
    NativeStandardEquipmentAttackResult? BaseProfile = null, decimal? EffectiveReach = null,
    NativeVerifiedCombatAttackRequest? AttackRequest = null, NativeVerifiedCombatAttackResult? Attack = null,
    string? Reason = null);

public sealed partial class NativeEquipmentQualifications
{
    private const string DeadeyeTrait = "trait.equipment.deadeye";
    private const string LongTetherTrait = "trait.equipment.long-tether";
    private static bool SamePrecisionSelection(NativeStandardEquipmentAttackRequest a,
        NativeStandardEquipmentAttackRequest b) =>
        a.EquipmentTypeId == b.EquipmentTypeId && a.ProfileId == b.ProfileId &&
        a.Ability == b.Ability && a.DamageType == b.DamageType &&
        a.HandsUsed == b.HandsUsed && a.OperatingMode == b.OperatingMode;

    // Technique children share a paid parent and its source; the owner verifies
    // that this is the actual authorized constituent, not an invented attack.
    private static string? PrecisionTechniqueParent(NativeCombatEventState events, int childIndex)
    {
        if (childIndex <= 0 || events.Stack.Count <= childIndex) return null;
        var child = events.Stack[childIndex].Opening;
        var parent = events.Stack[childIndex - 1];
        return child.Kind == NativeCombatEventKind.Activity && child.ParentId == parent.Opening.ActivityId &&
            child.ActorId == parent.Opening.ActorId && child.SourceId == parent.Opening.SourceId &&
            child.SourceId.StartsWith("trait.equipment.", StringComparison.Ordinal) &&
            parent.Phase == NativeCombatEventPhase.During
                ? parent.Opening.ActivityId : null;
    }

    internal NativeEquipmentPrecisionCommitmentPlan PlanPrecisionCommitment(
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeEquipmentPrecisionCommitmentRequest request, INativeEquipmentPrecisionAuthority authority)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentPrecisionCommitmentPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            r.TraitId is not (DeadeyeTrait or LongTetherTrait) ||
            r.Context is not { } context || context.ActorId != actor.ActorId ||
            !ValidId(context.EventId) || !ValidId(context.TargetId) ||
            r.Source is null || r.Source.DistanceFeet is null or < 0 ||
            r.Resolution is not { } checkpoint || checkpoint.EncounterId != events.EncounterId ||
            checkpoint.ActivityId != context.EventId || checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed || !ValidId(checkpoint.CommandId) ||
            r.PriorGrants is null || r.PriorGrants.Count > 2 ||
            r.PriorGrants.Any(x => x is null || x.Use is null) ||
            r.PriorGrants.Select(x => x.Use.TraitId).Distinct(StringComparer.Ordinal).Count() != r.PriorGrants.Count)
            return Fail("invalid-input", "Exact pre-roll declaration, source and prior grants required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != checkpoint.ExpectedRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.Before } parent ||
            parent.Opening.ActorId != actor.ActorId || parent.Opening.Kind == NativeCombatEventKind.TriggeredEffect ||
            events.Stack[^1] is not { Phase: NativeCombatEventPhase.Before } child ||
            child.Opening.ActivityId != context.EventId || child.Opening.ActorId != actor.ActorId ||
            child.Opening.SourceId != r.TraitId || child.Opening.Kind != NativeCombatEventKind.TriggeredEffect ||
            child.Opening.ParentId != parent.Opening.ActivityId ||
            child.Opening.Timing != NativeCombatEventPhase.Before ||
            child.Opening.TriggerEvidenceId != parent.Opening.EvidenceId)
            return Fail("invalid-timing", "Declare on the exact unresolved Before window of the selected procedure.");
        if (child.NeedsReevaluation || parent.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted declaration first.");
        var procedure = parent.Opening.ActivityId;
        var techniqueParent = r.TraitId == LongTetherTrait
            ? PrecisionTechniqueParent(events, events.Stack.Count - 2) : null;
        if (techniqueParent is not null)
        {
            if (r.TechniqueCommitment is not { Status: "resolved", Technique: { Use: { } activation, Source: { } selection, Steps: { } steps }, Children: { } children } ||
                r.TechniqueChild is not { Step: { LongTetherSelected: true } step } selectedChild ||
                selectedChild.StepIndex < 0 || selectedChild.StepIndex >= children.Count ||
                children.Count != steps.Count || steps.Count(x => x.LongTetherSelected) != 1 ||
                children[selectedChild.StepIndex] != selectedChild || steps[selectedChild.StepIndex] != step ||
                selectedChild.DeclarationEventId != techniqueParent || activation.EventId != techniqueParent ||
                selectedChild.ParentOperationId != activation.OperationId || selectedChild.ChildEventId != procedure ||
                selectedChild.ActorId != actor.ActorId || selectedChild.TraitId != parent.Opening.SourceId ||
                selectedChild.HoldingId != item.HoldingId || selectedChild.HoldingRevision != item.Revision ||
                step.TargetId != context.TargetId || step.ProfileId != selection.ProfileId ||
                context.CommittedUses?.Contains(activation) != true || !SamePrecisionSelection(selection, r.Source) ||
                (context.Phase == NativeEquipmentMasteryPhase.BeforeManeuverEligibility) !=
                    (step.Kind is NativeEquipmentTechniqueStepKind.DisplacementContest or NativeEquipmentTechniqueStepKind.TripContest or NativeEquipmentTechniqueStepKind.WeaponGrappleContest))
                return Fail("invalid-input", "Exact paid technique and selected Long Tether constituent required.");
            if (r.PriorTechniqueGrants is null || r.PriorTechniqueGrants.Any(x =>
                x is null || x.Use is null || x.Use.TraitId != LongTetherTrait ||
                x.EncounterId != actor.EncounterId || x.TechniqueParentId != techniqueParent ||
                x.Use.ActorId != actor.ActorId || context.CommittedUses?.Contains(x.Use) != true))
                return Fail("mastery-usage-evidence-required", "Complete exact parent technique Long Tether history required.");
            if (r.PriorTechniqueGrants.Count != 0)
                return Fail("mastery-technique-reach-already-used", "Long Tether extends only one constituent of this technique.");
        }
        else if (r.PriorTechniqueGrants is not null || r.TechniqueCommitment is not null || r.TechniqueChild is not null)
            return Fail("invalid-input", "Technique history requires an exact constituent.");
        bool maneuver = context.Phase == NativeEquipmentMasteryPhase.BeforeManeuverEligibility;
        if (r.TraitId == DeadeyeTrait
                ? context.Phase != NativeEquipmentMasteryPhase.BeforeAttackRoll ||
                    context.ExistingCriticalThreshold is not (>= 2 and <= 20)
                : context.Phase is not (NativeEquipmentMasteryPhase.BeforeAttackEligibility or
                    NativeEquipmentMasteryPhase.BeforeManeuverEligibility) || context.ExistingCriticalThreshold is not null)
            return Fail("invalid-input", "Use the authored eligibility or pre-roll phase.");
        if (maneuver ? context.OriginatingAttackId is not null : context.OriginatingAttackId != procedure)
            return Fail("invalid-input", "Exact selected attack or maneuver identity required.");
        if (new[] { procedure, context.EventId, checkpoint.CommandId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            r.PriorGrants.Any(x => x.EncounterId != actor.EncounterId || x.ProcedureId != procedure ||
                x.ProcedureSourceId != parent.Opening.SourceId || x.TargetId != context.TargetId ||
                x.Use.ActorId != actor.ActorId || x.Use.HoldingId != item.HoldingId ||
                x.Use.HoldingRevision != item.Revision || context.CommittedUses?.Contains(x.Use) != true ||
                x.Use.EventId == context.EventId || x.Use.EventId == checkpoint.CommandId ||
                x.Selection is null || !SamePrecisionSelection(x.Selection, r.Source)))
            return Fail("invalid-input", "Prior grants and receipts must match this exact selected source and procedure.");
        if (!authority.Authorizes(catalog, actor, events, projection, item, r))
            return Fail("unauthorized", "Actual pre-roll entitlement, source or complete history not verified.");
        var staged = StageMastery(projection, item, r.Source, r.TraitId, context);
        if (staged.Status != "staged" || staged.Use is not { } use)
            return Fail(staged.Status, "Precision declaration rejected.");
        if (r.PriorGrants.Any(x => x.Use.TraitId == r.TraitId))
            return Fail("mastery-procedure-effect-already-used", "One exact extension or threshold declaration per procedure.");
        if (staged.Effect != (r.TraitId == DeadeyeTrait ? NativeEquipmentMasteryEffect.CriticalThreshold :
                NativeEquipmentMasteryEffect.ReachExtension) ||
            staged.Magnitude is not int magnitude || staged.TargetId != context.TargetId)
            return Fail("invalid-input", "Exact authored precision modifier required.");
        var completed = NativeCombatEventResolution.Plan(events, checkpoint, authority);
        if (completed.Status != "resolved" || completed.State is null)
            return Fail(completed.Status, completed.Reason ?? "Precision declaration rejected.");
        return new("resolved", completed.State, new(use, actor.EncounterId, procedure,
            parent.Opening.SourceId, context.TargetId!, context.Phase, r.Source, magnitude,
            context.ExistingCriticalThreshold, techniqueParent));
    }

    // Re-resolve the live source with exact procedure-scoped modifiers.
    // No permanent reach modification, attack payment, or critical damage.
    // The caller commits the actual eligibility/roll at the owning event.
    internal NativeEquipmentPrecisionApplicationPlan ApplyPrecision(
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeEquipmentPrecisionApplicationRequest request, INativeEquipmentPrecisionAuthority authority) =>
        ApplyPrecisionCore(actor, events, projection, item, request, authority);

    // Eligibility at payment does not require or invent dice. At the later
    // paid roll or outcome, use the same exact grant/profile validation in
    // the During window; only the actual timed roll receiver selects dice.
    private NativeEquipmentPrecisionApplicationPlan ApplyPrecisionCore(
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeEquipmentPrecisionApplicationRequest request, INativeEquipmentPrecisionAuthority authority,
        bool eligibilityOnly = false, bool committedWindow = false, bool resolveRoll = true)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authority);
        static NativeEquipmentPrecisionApplicationPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (!NativeCombatActivityResolution.Valid(actor) || actor.EncounterId != events.EncounterId ||
            !ValidId(r.ProcedureId) || !ValidId(r.TargetId) || r.Source is null || r.Source.DistanceFeet is null or < 0 ||
            r.CommittedUses is null || r.Grants is null || r.Grants.Count > 2 ||
            r.Grants.Any(x => x is null || x.Use is null || x.Selection is null) ||
            r.Grants.Select(x => x.Use.TraitId).Distinct(StringComparer.Ordinal).Count() != r.Grants.Count ||
            (eligibilityOnly ? r.Maneuver || r.Attack is not null : r.Maneuver != (r.Attack is null)))
            return Fail("invalid-input", "Exact selected procedure, current source and distinct committed grants required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != r.ExpectedEventRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { } frame ||
            frame.Phase != (committedWindow ? NativeCombatEventPhase.During : NativeCombatEventPhase.Before) ||
            frame.Opening.ActivityId != r.ProcedureId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.Kind == NativeCombatEventKind.TriggeredEffect)
            return Fail("invalid-timing", "Exact unresolved procedure Before window required.");
        if (frame.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted procedure first.");
        if (r.Attack is { } attack &&
            (attack.EncounterId != actor.EncounterId || attack.EventId != r.ProcedureId ||
             attack.SourceId != frame.Opening.SourceId || attack.AttackerId != actor.ActorId ||
             attack.DefenderId != r.TargetId || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
             attack.AttackerPosture != actor.DefensePosture || attack.CriticalThreatMinimum is < 2 or > 20 ||
             attack.RulesetId != catalog.RulesetId || attack.Fingerprint != catalog.Fingerprint))
            return Fail("invalid-input", "Exact verified base attack request required.");

        var expected = r.CommittedUses.Where(x => x is not null && x.ActorId == actor.ActorId &&
            x.OriginatingAttackId == r.ProcedureId && x.TraitId is DeadeyeTrait or LongTetherTrait).ToArray();
        if (!r.Maneuver && !expected.ToHashSet().SetEquals(r.Grants.Select(x => x.Use)))
            return Fail("invalid-input", "Every committed precision use for this attack requires its exact grant.");
        foreach (var grant in r.Grants)
        {
            var use = grant.Use;
            bool deadeye = use.TraitId == DeadeyeTrait;
            if (use.TraitId is not (DeadeyeTrait or LongTetherTrait) || grant.EncounterId != actor.EncounterId ||
                grant.ProcedureId != r.ProcedureId || grant.ProcedureSourceId != frame.Opening.SourceId ||
                grant.TargetId != r.TargetId || use.ActorId != actor.ActorId ||
                grant.TechniqueParentId != (deadeye ? null : PrecisionTechniqueParent(events, events.Stack.Count - 1)) ||
                use.HoldingId != item.HoldingId || use.HoldingRevision != item.Revision ||
                use.EventId == r.ProcedureId || use.OptionalAttackRider ||
                use.OncePerRefresh != deadeye || !r.CommittedUses.Contains(use) ||
                NativeEquipmentMasteryUsage.Check(use, r.CommittedUses.Where(x => x != use).ToArray()) != "available" ||
                !SamePrecisionSelection(grant.Selection, r.Source) ||
                (r.Maneuver ? deadeye || grant.Phase != NativeEquipmentMasteryPhase.BeforeManeuverEligibility ||
                    use.OriginatingAttackId is not null :
                    use.OriginatingAttackId != r.ProcedureId || grant.Phase != (deadeye
                        ? NativeEquipmentMasteryPhase.BeforeAttackRoll : NativeEquipmentMasteryPhase.BeforeAttackEligibility)) ||
                (deadeye ? grant.InitialCriticalThreshold is not (>= 2 and <= 20) ||
                    grant.Magnitude != NativeTraitAttackEffects.CriticalThreshold(catalog, DeadeyeTrait,
                        grant.InitialCriticalThreshold.Value) :
                    grant.InitialCriticalThreshold is not null || grant.Magnitude != NativeTraitSpatialEffects.ReachExtension(catalog)))
                return Fail("invalid-input", "Precision grant must match its exact committed use, source, target and procedure.");
        }
        if (!authority.Authorizes(catalog, actor, events, projection, item, r))
            return Fail("unauthorized", "Actual committed modifiers, source and current procedure not verified.");

        // Resolve without distance only to retrieve the normal profile.
        // Preserve all other checks and enforce the current distance below.
        var baseSource = r.Source with { DistanceFeet = null };
        var live = ResolveVerifiedItemAttackProfile(projection, item, baseSource);
        if (live.Status != "resolved" || live.Profile is not { } profile)
            return Fail(live.Status, "Current weapon profile unavailable.");
        if (r.Grants.Any(x => x.Use.ProfileId != profile.ProfileId ||
            profile.Training?.Traits.Traits.Any(t => t.TraitId == x.Use.TraitId && t.Status == "available") != true))
            return Fail("ineligible", "Exact declared profile and mastery must remain available.");
        bool tether = r.Grants.Any(x => x.Use.TraitId == LongTetherTrait);
        decimal? reach = profile.ReachFeet;
        if (tether)
        {
            if (profile.Delivery != "melee" || reach is not decimal normalReach)
                return Fail("invalid-input", "Long Tether extends only a selected melee source.");
            if (NativeTraitSpatialEffects.ReachExtension(catalog) is not int extension)
                return Fail("mastery-effect-unresolved", "Current canonical reach extension required.");
            try { reach = checked(normalReach + extension); }
            catch (OverflowException) { return Fail("invalid-input", "Extended reach exceeds numeric limits."); }
        }
        if (profile.Delivery == "melee")
        {
            if (reach is not decimal actualReach)
                return Fail("invalid-input", "Exact current reach required.");
            var within = NativeSpatialResolution.WithinReach(r.Source.DistanceFeet.Value, actualReach);
            if (within.Status != "resolved" || within.Eligible != true)
                return Fail(within.Status == "resolved" ? "out-of-range" : within.Status,
                    within.Reason ?? "Selected procedure is outside its actual reach.");
        }
        else
        {
            if (r.Maneuver)
                return Fail("adjudication-required", "This eligibility receiver requires a melee maneuver.");
            var ranged = ResolveVerifiedItemAttackProfile(projection, item, r.Source);
            if (ranged.Status != "resolved")
                return Fail(ranged.Status, "Current ranged profile unavailable.");
            profile = ranged.Profile!;
        }
        if (r.Maneuver || eligibilityOnly)
            return new("resolved", profile, reach);

        var baseAttack = r.Attack!;
        if (profile.EffectTraitId is not null || profile.DamageType is null ||
            baseAttack.AttackKind != (profile.Delivery == "melee" ? "melee" : "ranged") ||
            (profile.Defense == "normal" ? baseAttack.DefenseProfile != NativeDefenseProfile.Normal :
                profile.Defense != "touch" || baseAttack.DefenseProfile != NativeDefenseProfile.Touch))
            return Fail("adjudication-required", "Exact ordinary damaging attack profile and defense required.");
        var adjusted = baseAttack;
        if (r.Grants.Any(x => x.Use.TraitId == DeadeyeTrait))
        {
            if (NativeTraitAttackEffects.CriticalThreshold(catalog, DeadeyeTrait,
                    baseAttack.CriticalThreatMinimum) is not int threshold)
                return Fail("mastery-effect-unresolved", "Current canonical critical threshold required.");
            adjusted = baseAttack with { CriticalThreatMinimum = threshold };
        }
        if (!resolveRoll)
            return new("resolved", profile, reach, adjusted);
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, adjusted, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required"))
            return Fail(rolled.Status, rolled.Reason ?? "Verified attack unresolved.");
        return new(rolled.Status, profile, reach, adjusted, rolled, rolled.Reason);
    }
}

internal sealed record NativePrecisionMeleeRollRequest(NativeMeleeCommitmentReceipt Receipt,
    NativeCombatTargetContext Target, long ExpectedTargetRevision, NativeStandardEquipmentAttackRequest Source,
    NativeGrappleEquipmentUse Occupation, NativeCombatTimedRollRequest Roll);
internal sealed record NativePrecisionMeleeRollPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatTimedRollPlan? Roll = null, NativeMeleeCommitmentReceipt? Receipt = null, string? Reason = null);
internal interface INativePrecisionMeleeRollAuthority : INativeEquipmentPrecisionAuthority,
    INativeCombatTimedRollAuthority, INativeCombatTargetMappingAuthority, INativeGrappleEquipmentAuthority
{
    // Verify the actual committed and unconsumed melee payment, its exact
    // committed precision grants, full current source and geometry, and
    // independent critical modifiers before Deadeye. Later outcome consumes
    // the delivery and uses this same historical adjusted roll.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, long mappingRevision,
        long effectRevision, NativePrecisionMeleeRollRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, long mappingRevision,
        long effectRevision, NativePrecisionMeleeRollRequest request, NativePrecisionMeleeRollPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativePrecisionMeleeRollPlan PlanPrecisionMeleeRoll(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeGrappleState grapples, long mappingRevision,
        long effectRevision, NativePrecisionMeleeRollRequest request, INativePrecisionMeleeRollAuthority authority)
    {
        static NativePrecisionMeleeRollPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.Receipt is not { Precision: { Grants: { Count: >= 1 and <= 2 } } precision, Source: { } declared } receipt ||
            r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } actorBinding, TargetCombatant: { } targetBinding } ||
            receipt.ActorId != actor.ActorId || receipt.EncounterId != events.EncounterId ||
            receipt.TargetId != target.ActorId || binding.TargetId != target.ActorId ||
            receipt.HoldingId != item.HoldingId || receipt.HoldingRevision != item.Revision ||
            r.Source is not { DistanceFeet: >= 0 } source || (source with { DistanceFeet = declared.DistanceFeet }) != declared ||
            !MeleeOccupationMatches(r.Occupation, actor, receipt.AttackEventId, item, source) ||
            r.Roll is not { Attack: { } attack, Save: null, Checkpoint: { } cp, Effects: { } effects } roll ||
            attack.EventId != receipt.AttackEventId || attack.SourceId != receipt.SourceId ||
            attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId ||
            attack.AttackerSizeId != actorBinding.SizeId || attack.DefenderSizeId != targetBinding.SizeId ||
            effects.HoldingId != item.HoldingId || !ValidId(receipt.CommandId) || !ValidId(receipt.EvidenceId))
            return Fail("invalid-input", "Exact committed precision melee source and roll required.");
        if (r.ExpectedTargetRevision != target.Revision || roll.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision || r.Occupation.ExpectedGrappleRevision != grapples.Revision)
            return Fail("stale-revision", "Current source, participants or event changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact mapped participants required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.Opening.ActivityId != receipt.AttackEventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != receipt.SourceId || frame.ProvisionalEvidenceId != receipt.EvidenceId)
            return Fail("invalid-timing", "Exact paid commitment before its first roll required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted attack first.");
        var prior = new HashSet<string>(StringComparer.Ordinal) { receipt.AttackEventId, receipt.CommandId,
            receipt.EvidenceId, frame.Opening.EvidenceId, item.HoldingId };
        if (frame.ReevaluationEvidenceId is { } reevaluation) prior.Add(reevaluation);
        foreach (var grant in precision.Grants)
        {
            if (grant?.Use is not { } use) return Fail("invalid-input", "Exact historical precision grants required.");
            prior.Add(use.EventId);
            prior.Add(use.OperationId.ToString("D"));
        }
        if (prior.Contains(roll.RollReceiptId) || prior.Contains(cp.CommandId))
            return Fail("duplicate-event", "Actual roll receipts cannot alias declaration or payment.");
        var prepared = ApplyPrecisionCore(actor, events, projection, item,
            new(receipt.AttackEventId, receipt.TargetId, false, source, actor.Revision, events.Revision,
                precision.CommittedUses, precision.Grants, attack), authority, committedWindow: true, resolveRoll: false);
        if (prepared.Status != "resolved" || prepared.BaseProfile is not { Delivery: "melee" } profile ||
            prepared.AttackRequest is not { } adjusted || profile.ProfileId != receipt.ProfileId ||
            profile.Defense != receipt.Defense || profile.DamageType != receipt.DamageType)
            return Fail(prepared.Status == "resolved" ? "invalid-input" : prepared.Status, "Exact precision-adjusted attack required.");
        if (NativeGrappleEquipmentSettlement.CheckUse(grapples, r.Occupation, authority).Status != "resolved")
            return Fail("unavailable", "Current equipment or limbs unavailable.");
        if (!authority.Authorizes(catalog, actor, target, events, projection, item, grapples, mappingRevision, effectRevision, r))
            return Fail("unauthorized", "Actual commitment, grant and complete roll evidence not verified.");
        var timed = NativeCombatTimedRoll.Plan(catalog, actor, events, effectRevision, roll with { Attack = adjusted }, authority);
        if (timed.Status != "ready-for-owner-commit" || timed.Envelope is not { } envelope)
            return Fail(timed.Status, timed.Reason ?? "Actual precision timed roll rejected.");
        var revisions = envelope.Revisions.Concat(new NativeCombatExecutionRevision[] {
            new("activity", target.ActorId, target.Revision, target.Revision),
            new("equipment-holding", item.HoldingId, item.Revision, item.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, grapples.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        }).ToArray();
        envelope = envelope with { Revisions = Array.AsReadOnly(revisions) };
        var candidate = new NativePrecisionMeleeRollPlan("ready-for-owner-commit", envelope, timed, receipt);
        return authority.CanReceiveAtomically(catalog, actor, target, events, projection, item, grapples,
            mappingRevision, effectRevision, r, candidate) ? candidate :
            Fail("owner-transaction-unavailable", "Actual precision roll and effect consumption require atomic receiving.");
    }
}

internal sealed record NativeReleasedPrecisionRollRequest(NativeProjectileReleaseReceipt Release,
    NativeCombatTargetContext Target, long ExpectedTargetRevision, NativeCombatTimedRollRequest Roll);
internal sealed record NativeReleasedPrecisionRollPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatTimedRollPlan? Roll = null, NativeProjectileReleaseReceipt? Release = null, string? Reason = null);
internal interface INativeReleasedPrecisionAuthority : INativeEquipmentPrecisionAuthority,
    INativeCombatTimedRollAuthority, INativeCombatTargetMappingAuthority
{
    // Verify actual historical release (not a currently held thrown weapon),
    // pre-release declaration, independent critical modifiers, range/cover,
    // complete source and effect history and original resource expenditure.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long effectRevision, NativeReleasedPrecisionRollRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long effectRevision, NativeReleasedPrecisionRollRequest request, NativeReleasedPrecisionRollPlan candidate);
    NativeReleasedPrecisionRollPlan? LoadReleasedPrecisionRoll(NativeCatalogSnapshot catalog,
        NativeCombatActivityState actor, NativeCombatEventState events, NativeProjectileHitRequest request);
}

public sealed partial class NativeEquipmentQualifications
{
    private (string Status, NativeEquipmentPrecisionGrant? Grant) ValidateReleasedPrecision(
        NativeCombatActivityState actor, NativeCombatEventState events, NativeEquipmentQualificationProjection projection,
        NativeVerifiedEquipmentItem item, NativeStandardEquipmentAttackRequest source, string targetId, string procedure,
        NativeStandardEquipmentAttackResult profile, NativeEquipmentPrecisionEvidence? precision, bool specialized,
        INativeEquipmentProjectileAuthority authority)
    {
        if (precision is null) return ("resolved", null);
        if (specialized || authority is not INativeReleasedPrecisionAuthority verifier ||
            precision.Grants is not { Count: 1 } || precision.Grants[0]?.Use?.TraitId != DeadeyeTrait)
            return ("invalid-input", null);
        var eligible = ApplyPrecisionCore(actor, events, projection, item,
            new(procedure, targetId, false, source, actor.Revision, events.Revision,
                precision.CommittedUses, precision.Grants), verifier, eligibilityOnly: true);
        if (eligible.Status != "resolved" || eligible.BaseProfile is not { } selected)
            return (eligible.Status, null);
        return selected.Delivery == profile.Delivery && selected.ProfileId == profile.ProfileId &&
            selected.Defense == profile.Defense && selected.DamageType == profile.DamageType &&
            selected.DistanceBand == profile.DistanceBand && selected.DistanceBand is ("normal" or "long")
            ? ("resolved", precision.Grants[0]) : ("invalid-input", null);
    }

    private bool ValidReleasedPrecision(NativeProjectileReleaseReceipt release)
    {
        if (release.Precision is not { Use: { } use } grant || release.Child is not null ||
            release.SharedDelivery is not null || release.Entangling is not null || !ValidId(release.DamageType))
            return false;
        string? holding = release.ThrownWeapon?.HoldingId ?? release.Ammunition?.Before?.HoldingId;
        long? revision = release.ThrownWeapon?.ExpectedHoldingRevision ?? release.Ammunition?.Before?.HoldingRevision;
        Guid? operation = release.ThrownWeapon?.OperationId ?? release.Ammunition?.OperationId;
        return (release.ThrownWeapon is null) != (release.Ammunition is null) &&
            operation is { } id && id != Guid.Empty && id != use.OperationId &&
            grant.EncounterId == release.EncounterId && grant.ProcedureId == release.AttackEventId &&
            grant.ProcedureSourceId == release.SourceId && grant.TargetId == release.TargetId &&
            grant.Phase == NativeEquipmentMasteryPhase.BeforeAttackRoll && grant.InitialCriticalThreshold is >= 2 and <= 20 &&
            grant.Magnitude == NativeTraitAttackEffects.CriticalThreshold(catalog, DeadeyeTrait,
                grant.InitialCriticalThreshold.Value) && grant.Selection is not null &&
            use.TraitId == DeadeyeTrait && use.ActorId == release.ActorId && use.OriginatingAttackId == release.AttackEventId &&
            use.ProfileId == release.ProfileId && use.HoldingId == holding && use.HoldingRevision == revision &&
            use.OncePerRefresh && !use.OptionalAttackRider && use.OperationId != Guid.Empty &&
            ValidId(use.EventId) && use.EventId != release.AttackEventId;
    }

    internal NativeReleasedPrecisionRollPlan PlanReleasedPrecisionRoll(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long effectRevision, NativeReleasedPrecisionRollRequest request, INativeReleasedPrecisionAuthority authority)
        => request.Release?.Precision is not null
            ? PlanReleasedRangedRoll(actor, target, events, mappingRevision, effectRevision, request, authority)
            : new("invalid-input", Reason: "Exact released Deadeye declaration required.");

    private static bool TryReleasedRollSource(NativeProjectileReleaseReceipt release, out string holding, out Guid operation)
    {
        holding = "";
        operation = Guid.Empty;
        if (release.ThrownWeapon is { } thrown && release.Ammunition is null && release.SharedDelivery is null)
        {
            holding = thrown.HoldingId;
            operation = thrown.OperationId;
        }
        else if (release.SharedDelivery is { } shared && release.ThrownWeapon is null &&
            release.Ammunition is null && release.Child is { Step: { SharesPriorProjectile: true } } child)
        {
            holding = child.HoldingId;
            operation = shared.ContinuationOperationId;
        }
        else if (release.Ammunition is { Status: "staged", Before: { } before, After: { },
            RequiresAttackCommitment: true, ProjectilesExpended: > 0 } ammo &&
            release.ThrownWeapon is null && release.SharedDelivery is null &&
            ammo.ActorId == release.ActorId && ammo.AttackEventId == release.AttackEventId && ammo.ProfileId == release.ProfileId)
        {
            holding = before.HoldingId;
            operation = ammo.OperationId;
        }
        return ValidId(holding) && operation != Guid.Empty;
    }

    // Use the same historical owner transaction for ordinary ranged attacks.
    // The precision-specific entry remains available for existing callers.
    internal NativeReleasedPrecisionRollPlan PlanReleasedRangedRoll(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, long mappingRevision,
        long effectRevision, NativeReleasedPrecisionRollRequest request, INativeReleasedPrecisionAuthority authority)
    {
        static NativeReleasedPrecisionRollPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.Release is not { } release || release.Entangling is not null ||
            !ValidId(release.DamageType) || !ValidId(release.ReleaseCommandId) || !ValidId(release.ReleaseEvidenceId) ||
            (release.Precision is not null && !ValidReleasedPrecision(release)) ||
            !TryReleasedRollSource(release, out var holding, out var operation) ||
            r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } actorBinding, TargetCombatant: { } targetBinding } ||
            release.EncounterId != events.EncounterId || release.ActorId != actor.ActorId ||
            release.TargetId != target.ActorId || binding.TargetId != target.ActorId ||
            r.Roll is not { Attack: { } attack, Save: null, Checkpoint: { } cp, Effects: { } effects } roll ||
            attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId ||
            attack.EventId != release.AttackEventId || attack.SourceId != release.SourceId ||
            attack.AttackerSizeId != actorBinding.SizeId || attack.DefenderSizeId != targetBinding.SizeId ||
            attack.AttackKind != "ranged" || attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon ||
            attack.AttackerPosture != actor.DefensePosture || attack.OffensiveGrant is not null ||
            attack.CriticalThreatMinimum is < 2 or > 20 ||
            (release.Defense == "normal" ? attack.DefenseProfile != NativeDefenseProfile.Normal :
                release.Defense != "touch" || attack.DefenseProfile != NativeDefenseProfile.Touch) ||
            effects.HoldingId != holding)
            return Fail("invalid-input", "Exact released weapon source and actual ranged roll required.");
        if (release.Qualification == NativeCombatWeaponQualification.Unknown || attack.Training.WeaponQualification != release.Qualification)
            return Fail("qualification-required", "Use the actual released weapon's verified training.");
        if (r.ExpectedTargetRevision != target.Revision || roll.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current participants or event changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact mapped ranged target required.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.During } frame ||
            frame.Opening.ActivityId != release.AttackEventId || frame.Opening.ActorId != actor.ActorId ||
            frame.Opening.SourceId != release.SourceId || frame.ProvisionalEvidenceId != release.ReleaseEvidenceId)
            return Fail("invalid-timing", "Actual committed release before its first roll required.");
        if (frame.NeedsReevaluation) return Fail("reevaluation-required", "Reevaluate interrupted released attack first.");
        var prior = new HashSet<string>(StringComparer.Ordinal) { release.AttackEventId, release.ReleaseCommandId,
            release.ReleaseEvidenceId, frame.Opening.EvidenceId, holding, operation.ToString("D") };
        if (release.Precision is { } precision)
        {
            prior.Add(precision.Use.EventId);
            prior.Add(precision.Use.OperationId.ToString("D"));
        }
        if (release.Child is { } child)
        {
            prior.Add(child.DeclarationEventId);
            prior.Add(child.ParentOperationId.ToString("D"));
        }
        if (release.SharedDelivery is { } shared)
        {
            prior.Add(shared.PriorAttackEventId);
            prior.Add(shared.PhysicalOperationId.ToString("D"));
        }
        if (release.ThrownWeapon is { } thrown) prior.Add(thrown.ReleasedOccurrenceId);
        if (frame.ReevaluationEvidenceId is { } reevaluation) prior.Add(reevaluation);
        if (prior.Contains(roll.RollReceiptId) || prior.Contains(cp.CommandId))
            return Fail("duplicate-event", "Actual roll receipts cannot alias declaration or release.");
        if (!authority.Authorizes(catalog, actor, target, events, mappingRevision, effectRevision, r))
            return Fail("unauthorized", "Actual released source, declared modifier and complete roll facts not verified.");
        var composed = ComposeReleasedRangedPenalties(release, attack);
        if (composed is null) return Fail("invalid-input", "Exact released ranged penalty scope required.");
        var adjusted = composed;
        if (release.Precision is not null)
        {
            if (NativeTraitAttackEffects.CriticalThreshold(catalog, DeadeyeTrait,
                    attack.CriticalThreatMinimum) is not int threshold)
                return Fail("mastery-effect-unresolved", "Current canonical critical threshold required.");
            adjusted = composed with { CriticalThreatMinimum = threshold };
        }
        var timed = NativeCombatTimedRoll.Plan(catalog, actor, events, effectRevision, roll with { Attack = adjusted }, authority);
        if (timed.Status != "ready-for-owner-commit" || timed.Envelope is not { } envelope)
            return Fail(timed.Status, timed.Reason ?? "Released precision timed roll rejected.");
        // The source holding is historical, not a current grip dependency.
        var revisions = envelope.Revisions.Concat(new NativeCombatExecutionRevision[] {
            new("activity", target.ActorId, target.Revision, target.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        }).ToArray();
        envelope = envelope with { Revisions = Array.AsReadOnly(revisions) };
        var candidate = new NativeReleasedPrecisionRollPlan("ready-for-owner-commit", envelope, timed, release);
        return authority.CanReceiveAtomically(catalog, actor, target, events, mappingRevision, effectRevision, r, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Actual released precision roll requires atomic receiving.");
    }
}

internal sealed record NativeManeuverPrecisionSource(NativeEquipmentQualificationProjection Projection,
    NativeVerifiedEquipmentItem Item, NativeStandardEquipmentAttackRequest Source,
    NativeEquipmentPrecisionEvidence Precision, NativeGrappleEquipmentUse Occupation);
internal sealed record NativeManeuverPrecisionContactRequest(NativeCombatTargetContext Target,
    long ExpectedTargetRevision, string AttackSequenceId, NativeManeuverPrecisionSource Source,
    NativeCombatTimedRollRequest Roll);
internal sealed record NativeManeuverPrecisionContactPlan(string Status, NativeCombatExecutionEnvelope? Envelope = null,
    NativeCombatTimedRollPlan? Contact = null, NativeEquipmentPrecisionGrant? Grant = null,
    string? AttackSequenceId = null, string? Reason = null);
internal interface INativeManeuverPrecisionAuthority : INativeEquipmentPrecisionAuthority,
    INativeGrappleEquipmentAuthority, INativeCombatTimedRollAuthority, INativeCombatTargetMappingAuthority
{
    // Verify the actual weapon-mediated ordinary Trip entitlement, including
    // complete original declaration history, live geometry and occupation.
    // The contact is not a damaging ordinary attack or a second payment.
    bool Authorizes(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeGrappleState grapples,
        long mappingRevision, long effectRevision, NativeManeuverPrecisionContactRequest request);
    bool CanReceiveAtomically(NativeCatalogSnapshot catalog, NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeGrappleState grapples,
        long mappingRevision, long effectRevision, NativeManeuverPrecisionContactRequest request,
        NativeManeuverPrecisionContactPlan candidate);
}

public sealed partial class NativeEquipmentQualifications
{
    internal NativeEquipmentPrecisionApplicationPlan VerifyManeuverPrecision(NativeCombatActivityState actor,
        NativeCombatEventState events, NativeGrappleState grapples, string procedure, string target,
        NativeManeuverPrecisionSource source, INativeManeuverPrecisionAuthority authority, bool committedWindow)
    {
        static NativeEquipmentPrecisionApplicationPlan Fail(string status, string reason) => new(status, Reason: reason);
        if (source is not { Precision: { Grants: { Count: 1 } } precision,
                Item: { } item, Source: { } selected, Occupation: { } occupation } ||
            precision.Grants[0]?.Use?.TraitId != LongTetherTrait ||
            occupation.EncounterId != actor.EncounterId || occupation.ActorId != actor.ActorId ||
            occupation.EventId != procedure || occupation.HoldingIds?.Contains(item.HoldingId, StringComparer.Ordinal) != true ||
            occupation.LimbIds is null || occupation.LimbIds.Count < selected.HandsUsed)
            return Fail("invalid-input", "Exact declared melee maneuver source and occupation required.");
        var available = NativeGrappleEquipmentSettlement.CheckUse(grapples, occupation, authority);
        if (available.Status != "resolved") return Fail(available.Status, available.Reason ?? "Maneuver source unavailable.");
        return ApplyPrecisionCore(actor, events, source.Projection, item,
            new(procedure, target, true, selected, actor.Revision, events.Revision,
                precision.CommittedUses, precision.Grants), authority, committedWindow: committedWindow);
    }

    internal NativeManeuverPrecisionContactPlan PlanManeuverPrecisionContact(NativeCombatActivityState actor,
        NativeCombatActivityState target, NativeCombatEventState events, NativeGrappleState grapples,
        long mappingRevision, long effectRevision, NativeManeuverPrecisionContactRequest request,
        INativeManeuverPrecisionAuthority authority)
    {
        static NativeManeuverPrecisionContactPlan Fail(string status, string reason) => new(status, Reason: reason);
        var r = request;
        if (r.Target is not { Target: { Kind: NativeCombatTargetKind.Creature } binding,
                Actor: { } actorBinding, TargetCombatant: { } targetBinding } ||
            binding.TargetId != target.ActorId || actor.ActorId == target.ActorId ||
            r.Source is not { Item: { } item } ||
            r.Roll is not { Attack: { } attack, Save: null, Checkpoint: { } cp, Effects: { } effects } roll ||
            attack.AttackerId != actor.ActorId || attack.DefenderId != target.ActorId ||
            attack.AttackerSizeId != actorBinding.SizeId || attack.DefenderSizeId != targetBinding.SizeId ||
            attack.AttackKind != "melee" || attack.DefenseProfile is not (NativeDefenseProfile.Touch or NativeDefenseProfile.TouchFlatFooted) ||
            attack.Training?.Kind != NativeCombatAttackSourceKind.Weapon || attack.OffensiveGrant is not null ||
            effects.HoldingId != item.HoldingId || !ValidId(r.AttackSequenceId) ||
            !actor.AttackSequences.Any(x => x.Id == r.AttackSequenceId && x.Remaining > 0))
            return Fail("invalid-input", "Exact eligible weapon-mediated contact and available attack opportunity required.");
        if (r.ExpectedTargetRevision != target.Revision || roll.ExpectedActivityRevision != actor.Revision ||
            cp.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Current participants or event changed.");
        var mapped = NativeCombatTargetExecution.Validate(catalog, r.Target, actor, target, events, mappingRevision, authority);
        if (mapped is not null) return Fail(mapped, "Exact mapped contact participants required.");
        var eligible = VerifyManeuverPrecision(actor, events, grapples, attack.EventId, target.ActorId, r.Source, authority, false);
        if (eligible.Status != "resolved") return Fail(eligible.Status, eligible.Reason ?? "Maneuver reach rejected.");
        var grant = r.Source.Precision.Grants[0];
        var prior = new HashSet<string>(StringComparer.Ordinal) { attack.EventId, grant.Use.EventId,
            grant.Use.OperationId.ToString("D"), item.HoldingId, r.AttackSequenceId };
        var frame = events.Stack[^1];
        prior.Add(frame.Opening.EvidenceId);
        if (frame.ReevaluationEvidenceId is { } reevaluation) prior.Add(reevaluation);
        if (prior.Contains(roll.RollReceiptId) || prior.Contains(cp.CommandId))
            return Fail("duplicate-event", "Contact receipts cannot alias declaration or attack opportunity.");
        if (!authority.Authorizes(catalog, actor, target, events, grapples, mappingRevision, effectRevision, r))
            return Fail("unauthorized", "Actual weapon-mediated Trip and complete contact evidence not verified.");
        var timed = NativeCombatTimedRoll.Plan(catalog, actor, events, effectRevision, roll, authority);
        if (timed.Status != "ready-for-owner-commit" || timed.Envelope is not { } envelope)
            return Fail(timed.Status, timed.Reason ?? "Actual maneuver contact rejected.");
        var revisions = envelope.Revisions.Concat(new NativeCombatExecutionRevision[] {
            new("activity", target.ActorId, target.Revision, target.Revision),
            new("equipment-holding", item.HoldingId, item.Revision, item.Revision),
            new("grapples", grapples.EncounterId, grapples.Revision, grapples.Revision),
            new("target-mapping", r.Target.MappingOwnerId, mappingRevision, mappingRevision)
        }).ToArray();
        envelope = envelope with { Revisions = Array.AsReadOnly(revisions) };
        var candidate = new NativeManeuverPrecisionContactPlan("ready-for-owner-commit", envelope, timed, grant, r.AttackSequenceId);
        return authority.CanReceiveAtomically(catalog, actor, target, events, grapples, mappingRevision, effectRevision, r, candidate)
            ? candidate : Fail("owner-transaction-unavailable", "Actual scoped maneuver contact requires atomic receiving.");
    }
}
