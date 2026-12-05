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
        NativeCombatEventCommand checkpoint)
    {
        static TechniqueChildValidation Fail(string status, string reason) => new(status, Reason: reason);
        if (!NativeCombatActivityResolution.Valid(activity) ||
            commitment is not { Status: "resolved", Technique: { Status: "staged", Use: { } activation,
                Source: { } declared, Steps: { } steps }, Children: { } children } ||
            child is null || child.Step is null || source is null || checkpoint is null || children.Count != steps.Count ||
            children.Count is < 1 or > 3 || child.StepIndex < 0 || child.StepIndex >= children.Count ||
            children.Any(x => x is null || !ValidId(x.ChildEventId)) ||
            children.Select(x => x.ChildEventId).Distinct(StringComparer.Ordinal).Count() != children.Count ||
            children[child.StepIndex] != child || steps[child.StepIndex] != child.Step ||
            child.Step is null || child.ParentOperationId != activation.OperationId ||
            child.DeclarationEventId != activation.EventId || child.TraitId != activation.TraitId ||
            child.ActorId != activation.ActorId || child.ActorId != activity.ActorId ||
            child.HoldingId != activation.HoldingId || child.HoldingRevision != activation.HoldingRevision ||
            child.HoldingId != item.HoldingId || child.HoldingRevision != item.Revision ||
            child.Step.ProfileId != activation.ProfileId || child.Step.ProfileId != declared.ProfileId ||
            committedUses is null || !committedUses.Contains(activation) || settledChildEventIds is null ||
            activity.EncounterId != events.EncounterId ||
            checkpoint.EncounterId != events.EncounterId || checkpoint.ActivityId != child.ChildEventId ||
            checkpoint.Operation != NativeCombatEventOperation.Resolve ||
            checkpoint.Outcome != NativeCombatEventOutcome.Completed ||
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
            frame.Opening.Kind != NativeCombatEventKind.Activity || frame.Phase == NativeCombatEventPhase.After)
            return Fail("invalid-timing", "The exact unresolved constituent of the paid declaration must be current.");
        if (frame.NeedsReevaluation || parent.NeedsReevaluation)
            return Fail("reevaluation-required", "Reevaluate the interrupted technique or attack first.");
        if (source.EquipmentTypeId != declared.EquipmentTypeId || source.ProfileId != declared.ProfileId ||
            source.Ability != declared.Ability || source.DamageType != declared.DamageType ||
            source.HandsUsed != declared.HandsUsed || source.OperatingMode != declared.OperatingMode ||
            source.DistanceFeet is null || source.DistanceFeet < 0)
            return Fail("invalid-input", "Use the declared profile, grip, ability and damage choice with current distance.");
        var current = ResolveVerifiedItemAttackProfile(projection, item, source);
        if (current.Status != "resolved" || current.Profile is not { } profile)
            return Fail(current.Status, "Current attack profile is unavailable.");
        return new("resolved", profile);
    }
}
