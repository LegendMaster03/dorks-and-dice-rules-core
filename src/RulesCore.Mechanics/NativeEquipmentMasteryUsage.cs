namespace RulesCore.Mechanics;

// Use records are committed by the authoritative event/turn owner. This is a
// source-specific receipt check, not a new turn clock, resource or state store.
internal sealed record NativeEquipmentMasteryUse(
    Guid OperationId, string ActorId, string TurnRefreshId, string TraitId,
    string EventId, string HoldingId, long HoldingRevision,
    string? OriginatingAttackId = null, bool OptionalAttackRider = false,
    bool OncePerRefresh = false, string? ProfileId = null,
    Guid? ParentActivationOperationId = null, int? ConstituentStepIndex = null);

internal static class NativeEquipmentMasteryUsage
{
    internal static string Check(NativeEquipmentMasteryUse use,
        IReadOnlyList<NativeEquipmentMasteryUse>? committed)
    {
        if (committed is null || !Valid(use) || committed.Any(x => !Valid(x)) ||
            committed.Select(x => x.OperationId).Distinct().Count() != committed.Count)
            return "mastery-usage-evidence-required";
        if (committed.Any(x => x.OperationId == use.OperationId))
            return "mastery-operation-replayed";
        var actorUses = committed.Where(x => x.ActorId == use.ActorId);
        if (use.OncePerRefresh && actorUses.Any(x =>
            x.TurnRefreshId == use.TurnRefreshId && x.TraitId == use.TraitId))
            return "mastery-refresh-use-exhausted";
        if (use.OptionalAttackRider && actorUses.Any(x =>
            x.OptionalAttackRider && x.OriginatingAttackId == use.OriginatingAttackId))
            return "mastery-attack-rider-already-used";
        // A committed attack is not a second activation just because its
        // effect event ID changes. Follow-ups also bind the actual parent
        // declaration and step, so changing the child event cannot replay it.
        if (use.OriginatingAttackId is not null && actorUses.Any(x =>
            x.TraitId == use.TraitId && x.OriginatingAttackId == use.OriginatingAttackId))
            return "mastery-attack-effect-already-used";
        if (use.ParentActivationOperationId is { } parent && actorUses.Any(x =>
            x.ParentActivationOperationId == parent && x.ConstituentStepIndex == use.ConstituentStepIndex))
            return "mastery-technique-step-already-used";
        // Even unrestricted traits may not be activated twice for the exact
        // same source event. No separate per-holding refresh allowance.
        if (actorUses.Any(x => x.EventId == use.EventId && x.TraitId == use.TraitId))
            return "mastery-event-already-used";
        return "available";
    }

    private static bool Valid(NativeEquipmentMasteryUse? x) =>
        x is not null && x.OperationId != Guid.Empty && Id(x.ActorId) &&
        Id(x.TurnRefreshId) && Id(x.TraitId) && Id(x.EventId) && Id(x.HoldingId) &&
        x.HoldingRevision >= 0 && (x.OriginatingAttackId is null || Id(x.OriginatingAttackId)) &&
        (!x.OptionalAttackRider || (Id(x.OriginatingAttackId) && x.OncePerRefresh)) &&
        (x.ProfileId is null || Id(x.ProfileId)) &&
        (x.ParentActivationOperationId is null
            ? x.ConstituentStepIndex is null
            : x.ParentActivationOperationId != Guid.Empty && x.ParentActivationOperationId != x.OperationId &&
                x.ConstituentStepIndex is >= 0 && Id(x.OriginatingAttackId) &&
                !x.OptionalAttackRider && !x.OncePerRefresh);

    private static bool Id(string? value) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= 160 && value == value.Trim();
}
