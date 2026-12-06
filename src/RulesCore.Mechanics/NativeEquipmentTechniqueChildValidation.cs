namespace RulesCore.Mechanics;

public sealed partial class NativeEquipmentQualifications
{
    private sealed record TechniqueChildValidation(string Status,
        NativeStandardEquipmentAttackResult? Profile = null, string? Reason = null);

    private TechniqueChildValidation ValidateTechniqueChild(
        NativeCombatActivityState activity, NativeCombatEventState events,
        NativeEquipmentQualificationProjection projection, NativeVerifiedEquipmentItem item,
        NativeEquipmentTechniqueCommitmentPlan commitment, NativeEquipmentTechniqueChild child,
        IReadOnlyList<string> settledChildEventIds, IReadOnlyList<NativeEquipmentMasteryUse> committedUses,
        long expectedActivityRevision, NativeStandardEquipmentAttackRequest source,
        NativeCombatEventCommand checkpoint, bool projectileRelease = false,
        NativeEquipmentPrecisionEvidence? precision = null, INativeEquipmentPrecisionAuthority? precisionAuthority = null,
        bool preRoll = false)
    {
        var envelope = ValidateTechniqueChildEnvelope(activity, events, commitment, child,
            settledChildEventIds, committedUses, expectedActivityRevision, checkpoint, projectileRelease, preRoll);
        if (envelope.Status != "resolved") return envelope;
        static TechniqueChildValidation Fail(string status, string reason) => new(status, Reason: reason);
        var declared = commitment.Technique!.Source!;
        // A committed projectile expenditure can advance the same holding's
        // revision. Only the projectile owner may verify exact continuity
        // across that change; ordinary melee/contest receivers stay strict.
        if (child.HoldingId != item.HoldingId ||
            (projectileRelease ? item.Revision < child.HoldingRevision : child.HoldingRevision != item.Revision))
            return Fail("invalid-input", "Exact declared holding continuity required.");
        if (source is null || source.EquipmentTypeId != declared.EquipmentTypeId ||
            source.ProfileId != declared.ProfileId || source.Ability != declared.Ability ||
            source.DamageType != declared.DamageType || source.HandsUsed != declared.HandsUsed ||
            source.OperatingMode != declared.OperatingMode || source.DistanceFeet is null || source.DistanceFeet < 0)
            return Fail("invalid-input", "Use the declared profile, grip, ability and damage choice with current distance.");
        if (child.Step.LongTetherSelected)
        {
            if (projectileRelease || precisionAuthority is null ||
                precision is not { Grants: { Count: 1 } grants, CommittedUses: { } uses } ||
                grants[0]?.Use?.TraitId != LongTetherTrait ||
                !uses.SequenceEqual(committedUses))
                return Fail("invalid-input", "Exact committed selected Long Tether declaration required.");
            bool maneuver = child.Step.Kind is NativeEquipmentTechniqueStepKind.DisplacementContest or
                NativeEquipmentTechniqueStepKind.TripContest or NativeEquipmentTechniqueStepKind.WeaponGrappleContest;
            var applied = ApplyPrecisionCore(activity, events, projection, item,
                new(child.ChildEventId, child.Step.TargetId, maneuver, source,
                    expectedActivityRevision, checkpoint.ExpectedRevision, committedUses, grants),
                precisionAuthority, eligibilityOnly: !maneuver,
                committedWindow: events.Stack[^1].Phase == NativeCombatEventPhase.During);
            return applied.Status == "resolved" && applied.BaseProfile is { } extendedProfile
                ? new("resolved", extendedProfile)
                : Fail(applied.Status, applied.Reason ?? "Selected reach declaration rejected.");
        }
        if (precision is not null)
            return Fail("invalid-input", "No Long Tether selection for this constituent.");
        var current = ResolveVerifiedItemAttackProfile(projection, item, source);
        if (current.Status != "resolved" || current.Profile is not { } profile)
            return Fail(current.Status, "Current attack profile is unavailable.");
        return new("resolved", profile);
    }

    private static TechniqueChildValidation ValidateTechniqueChildEnvelope(
        NativeCombatActivityState activity, NativeCombatEventState events,
        NativeEquipmentTechniqueCommitmentPlan commitment, NativeEquipmentTechniqueChild child,
        IReadOnlyList<string> settledChildEventIds, IReadOnlyList<NativeEquipmentMasteryUse> committedUses,
        long expectedActivityRevision, NativeCombatEventCommand checkpoint, bool projectileRelease, bool preRoll = false)
    {
        static TechniqueChildValidation Fail(string status, string reason) => new(status, Reason: reason);
        if (!NativeCombatActivityResolution.Valid(activity) ||
            commitment is not { Status: "resolved", Technique: { Status: "staged", Use: { } activation,
                Source: { } declared, Steps: { } steps }, Children: { } children } ||
            child is null || child.Step is null || checkpoint is null || children.Count != steps.Count ||
            children.Count is < 1 or > 3 || steps.Count(x => x.LongTetherSelected) > 1 || child.StepIndex < 0 || child.StepIndex >= children.Count ||
            children.Any(x => x is null || !ValidId(x.ChildEventId)) ||
            children.Select(x => x.ChildEventId).Distinct(StringComparer.Ordinal).Count() != children.Count ||
            children[child.StepIndex] != child || steps[child.StepIndex] != child.Step ||
            child.Step is null || child.ParentOperationId != activation.OperationId ||
            child.DeclarationEventId != activation.EventId || child.TraitId != activation.TraitId ||
            child.ActorId != activation.ActorId || child.ActorId != activity.ActorId ||
            child.HoldingId != activation.HoldingId || child.HoldingRevision != activation.HoldingRevision ||
            child.Step.ProfileId != activation.ProfileId || child.Step.ProfileId != declared.ProfileId ||
            committedUses is null || !committedUses.Contains(activation) || settledChildEventIds is null ||
            activity.EncounterId != events.EncounterId ||
            checkpoint.EncounterId != events.EncounterId || checkpoint.ActivityId != child.ChildEventId ||
            (projectileRelease || preRoll
                ? checkpoint.Operation != NativeCombatEventOperation.Provisional || checkpoint.Outcome is not null
                : checkpoint.Operation != NativeCombatEventOperation.Resolve || checkpoint.Outcome != NativeCombatEventOutcome.Completed) ||
            !ValidId(checkpoint.CommandId) || checkpoint.CommandId == child.DeclarationEventId ||
            children.Any(x => x.ChildEventId == checkpoint.CommandId))
            return Fail("invalid-input", "Exact committed technique, child, holding and completion checkpoint required.");
        if (!settledChildEventIds.SequenceEqual(children.Take(child.StepIndex).Select(x => x.ChildEventId),
            StringComparer.Ordinal))
            return Fail("invalid-child-order", "Every earlier constituent must be settled exactly once; this child must be unconsumed.");
        if (activity.Revision != expectedActivityRevision || checkpoint.ExpectedRevision != events.Revision)
            return Fail("stale-revision", "Activity or event state changed.");
        if (events.Stack is not { Count: >= 2 } ||
            events.Stack[^2] is not { Phase: NativeCombatEventPhase.During } parent ||
            parent.Opening.ActivityId != child.DeclarationEventId ||
            parent.Opening.ActorId != child.ActorId || parent.Opening.SourceId != child.TraitId ||
            events.Stack[^1] is not { } frame || frame.Opening.ActivityId != child.ChildEventId ||
            frame.Opening.ActorId != child.ActorId || frame.Opening.SourceId != child.TraitId ||
            frame.Opening.ParentId != child.DeclarationEventId ||
            frame.Opening.Kind != NativeCombatEventKind.Activity ||
            (projectileRelease || preRoll ? frame.Phase != NativeCombatEventPhase.Before : frame.Phase == NativeCombatEventPhase.After))
            return Fail("invalid-timing", "The exact unresolved constituent of the paid declaration must be current.");
        if (frame.NeedsReevaluation || parent.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted technique or attack first.");
        return new("resolved");
    }
}
