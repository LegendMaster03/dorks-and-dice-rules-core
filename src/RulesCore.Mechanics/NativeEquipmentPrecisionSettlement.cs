using RulesCore.Content;

namespace RulesCore.Mechanics;

// Exact pre-roll declaration receipt. Store alongside the existing mastery
// use, not in a second turn/attack budget or persistent equipment profile.
internal sealed record NativeEquipmentPrecisionGrant(NativeEquipmentMasteryUse Use,
    string EncounterId, string ProcedureId, string ProcedureSourceId, string TargetId,
    NativeEquipmentMasteryPhase Phase, NativeStandardEquipmentAttackRequest Selection,
    int Magnitude, int? InitialCriticalThreshold = null);
internal sealed record NativeEquipmentPrecisionCommitmentRequest(string TraitId,
    NativeEquipmentMasteryContext Context, NativeStandardEquipmentAttackRequest Source,
    long ExpectedActivityRevision, NativeCombatEventCommand Resolution,
    IReadOnlyList<NativeEquipmentPrecisionGrant> PriorGrants);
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
    // committed use and grant history (including maneuver grants), and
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
            context.ExistingCriticalThreshold));
    }

    // Re-resolve the live source with exact procedure-scoped modifiers.
    // No permanent reach modification, attack payment, or critical damage.
    // The caller commits the actual eligibility/roll at the owning event.
    internal NativeEquipmentPrecisionApplicationPlan ApplyPrecision(
        NativeCombatActivityState actor, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeEquipmentPrecisionApplicationRequest request, INativeEquipmentPrecisionAuthority authority)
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
            r.Maneuver != (r.Attack is null))
            return Fail("invalid-input", "Exact selected procedure, current source and distinct committed grants required.");
        if (actor.Revision != r.ExpectedActivityRevision || events.Revision != r.ExpectedEventRevision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack?.LastOrDefault() is not { Phase: NativeCombatEventPhase.Before } frame ||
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
                    grant.Magnitude != Math.Min(19, grant.InitialCriticalThreshold.Value) :
                    grant.InitialCriticalThreshold is not null || grant.Magnitude != 5))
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
            try { reach = checked(normalReach + 5); }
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
        if (r.Maneuver)
            return new("resolved", profile, reach);

        var baseAttack = r.Attack!;
        if (profile.EffectTraitId is not null || profile.DamageType is null ||
            baseAttack.AttackKind != (profile.Delivery == "melee" ? "melee" : "ranged") ||
            (profile.Defense == "normal" ? baseAttack.DefenseProfile != NativeDefenseProfile.Normal :
                profile.Defense != "touch" || baseAttack.DefenseProfile != NativeDefenseProfile.Touch))
            return Fail("adjudication-required", "Exact ordinary damaging attack profile and defense required.");
        var adjusted = r.Grants.Any(x => x.Use.TraitId == DeadeyeTrait)
            ? baseAttack with { CriticalThreatMinimum = Math.Min(19, baseAttack.CriticalThreatMinimum) }
            : baseAttack;
        var rolled = NativeVerifiedCombatAttack.Resolve(catalog, adjusted, authority);
        if (rolled.Status is not ("resolved" or "critical-resolution-required"))
            return Fail(rolled.Status, rolled.Reason ?? "Verified attack unresolved.");
        return new(rolled.Status, profile, reach, adjusted, rolled, rolled.Reason);
    }
}
